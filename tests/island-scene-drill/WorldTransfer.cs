#if BLOCK_RESTORE_DRILL_ONLY
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Il2CppInterop.Runtime;
using KingdomThreeIslands.Adapters;
using KingdomThreeIslands.Campaigns;
using KingdomThreeIslands.Models;
using UnityEngine;
using B = KingdomThreeIslands.Campaigns.PlacementPlanner;
using Identity = KingdomThreeIslands.Models.FiveIslandResumeIdentity.Identity;
using Progress = KingdomThreeIslands.Models.FiveIslandNativeProgress;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;

namespace KingdomThreeIslands.Core;

internal sealed partial class IslandSceneDrill
{
    // Transfer synthetic data only. The launcher pins the entire export after process one exits.
    private sealed record WorldTransfer(string FileName, Guid Round, string? Expected)
    {
        private const int Limit = 2 << 20;
        private sealed record Package(int Version, Guid Round, int Pid, Identity Id, byte[] Digest, byte[] Packed);
        internal bool Reading => Expected != null;

        internal static WorldTransfer? Open()
        {
            var root = Path.Combine(Path.GetTempPath(), "opencode", "ktc-menu-trial-1217");
            var command = new FileInfo(Path.Combine(root, "world-transfer.txt"));
            if (!command.Exists) return null;
            if (command.LinkTarget != null || command.Length is not (34 or 99) ||
                Math.Abs((DateTime.UtcNow - command.LastWriteTimeUtc).TotalMinutes) > 6) throw new IOException();
            var fields = File.ReadAllText(command.FullName, Encoding.ASCII).Split(' ');
            if (fields is not ["W", _] and not ["R", _, { Length: 64 }] ||
                !Guid.TryParseExact(fields[1], "N", out var round) || round == Guid.Empty) throw new InvalidDataException();
            var parent = new DirectoryInfo(Path.Combine(root, $"round-{round:N}"));
            for (var dir = parent; dir != null; dir = dir.Parent)
                if (!dir.Exists || (dir.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException();
            return new(Path.Combine(parent.FullName, "world-fixture.json"), round, fields.Length == 3 ? fields[2] : null);
        }

        internal void Save(GlobalSaveData roster, Identity identity, V game)
        {
            if (Reading || roster.Pointer == GlobalSaveData._loaded?.Pointer || roster.campaigns.Count != 10 ||
                identity.EnvironmentId != "detached-world") throw new InvalidOperationException();
            byte[] packed = Util.CompressData(JsonUtility.ToJson(roster, false));
            var digest = SHA256.HashData(FiveIslandProgressDocument.Encode(identity, game));
            var package = new Package(1, Round, Environment.ProcessId, identity, digest, packed);
            var bytes = JsonSerializer.SerializeToUtf8Bytes(package);
            if (bytes.Length > Limit) throw new InvalidDataException();
            using var output = new FileStream(FileName, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            output.Write(bytes);
            output.Flush(true);
        }

        internal (GlobalSaveData Roster, Identity Identity, V Game) Load()
        {
            var file = new FileInfo(FileName);
            if (!Reading || !file.Exists || file.LinkTarget != null || file.Length is <= 0 or > Limit) throw new IOException();
            var bytes = File.ReadAllBytes(FileName);
            if (Convert.ToHexString(SHA256.HashData(bytes)) != Expected) throw new InvalidDataException();
            var package = JsonSerializer.Deserialize<Package>(bytes);
            if (package is not { Version: 1, Pid: > 0, Digest.Length: 32, Packed.Length: > 0,
                Id: { NativeSlot: 0, Difficulty: 2, EnvironmentId: "detached-world" } id } ||
                package.Pid == Environment.ProcessId || package.Round != Round || !FiveIslandResumeIdentity.Valid(id) ||
                !JsonSerializer.SerializeToUtf8Bytes(package).SequenceEqual(bytes)) throw new InvalidDataException();
            using var gzip = new GZipStream(new MemoryStream(package.Packed), CompressionMode.Decompress);
            var buffer = new byte[Limit];
            int size = 0, n;
            while (size < Limit && (n = gzip.Read(buffer, size, Limit - size)) != 0) size += n;
            if (size == Limit || Progress.InspectEmbedded(buffer[..size], id, package.Digest) != Progress.EmbeddedState.WorldData)
                throw new InvalidDataException();
            var roster = JsonUtility.FromJson(new UTF8Encoding(false, true).GetString(buffer, 0, size),
                Il2CppType.Of<GlobalSaveData>()).Cast<GlobalSaveData>();
            if (roster.Pointer == GlobalSaveData._loaded?.Pointer || roster.campaigns.Count != 10 ||
                roster.campaigns.Pointer == GlobalSaveData._loaded?.campaigns?.Pointer || roster._currentCampaign != 0 ||
                roster._currentChallenge != 0 || roster.challenges.Count != 1 || roster.challenges[0].playTimeDays != 81)
                throw new InvalidDataException();
            for (int i = 0; i < 10; i++)
                if (!roster.TryGetCampaign(i, 0, out var row) || row.Pointer != roster.campaigns[i].Pointer ||
                    row.playTimeDays != i + 1) throw new InvalidDataException();
            var item = roster.campaigns[0];
            var game = Progress.Restore(new(1, 0, item.challengeId, (int)item.difficultyLevel, item.currentLand,
                item.maxIslands), id, item.customChallengeSettingsString, package.Digest) ?? throw new InvalidDataException();
            CampaignProgressAdapter.CheckMenu(item, game);
            return (roster, id, game);
        }
    }

    private void ResumeWorld(WorldTransfer transfer, B.Span edges, B.Span[] obstacles)
    {
        stage = "world-resume";
        var (roster, id, game) = transfer.Load();
        var owner = id.Owner;
        if (game.Current != 5 || game.VisitedCount != V.Count || game.Completed || game.At(3).Facility != V.Technology.Stone ||
            game.At(4).Facility != V.Technology.Iron || game.At(2).FirstVisit != 3) throw new InvalidDataException();
        int rebuilt = 0, picked = 0, gates = 0, retired = 0;
        foreach (int island in new[] { 5, 3, 4, 2, 1 })
        {
            stage = "world-resume-island";
            var before = Encoding.UTF8.GetBytes(JsonUtility.ToJson(roster, false));
            if (game.Current != island) game = game.Sail(owner, game.Current, island, true, V.Outcome.Arrived);
            var layout = RouteLayout(game, island);
            var data = roster.campaigns[0].GetIsland(island - 1);
            if (data == null || data.land != island - 1 || !data.ValidateSavedWithRevisions() ||
                !game.At(island).BonusReleased || game.At(island).CollectedMask != 2 || V.OpenBonus(ref game, owner, island) != 0)
                throw new InvalidDataException();
            var rows = ReadPrimaries(game, island, data);
            retired += RetiredGates(game, island, 3);
            gates += rows.Count(Gate);
            rebuilt += CloneBlocks(game, owner, layout, MeasurePrimaries(layout, out _), rows, edges, obstacles, data).Count;
            foreach (int index in game.PendingDrops(island).ToArray())
            {
                if (!V.CollectBonus(ref game, owner, island, index)) throw new InvalidDataException();
                picked++;
            }
            if (island is 3 or 4) game = game.RecordPurchase(owner, game.At(island).Facility!.Value);
            // Synthetic objective observations exercise fifth-first completion without clearing a live cave.
            game = game.ObserveIsland(owner, island, game.At(island).State, true);
            if (game.ReadyToSettle != (island == 1)) throw new InvalidDataException();
            if (game.ReadyToSettle) game = game.Settle(owner, V.CampaignVerdict.Completed);
            ReloadRoster(ref roster, ref game, id, before);
            if (game.Completed != (island == 1) || game.ReadyToSettle || game.PendingDrops(island).Any())
                throw new InvalidDataException();
        }
        if (rebuilt != 45 || gates != 10 || retired != 8 || picked != 14 || game.Capture().Progress.Purchased != V.Technology.Iron ||
            !game.Completed || game.CanSail(5)) throw new InvalidDataException();
        log.LogInfo($"Gate restart PASS retired={retired} rebuilt={gates}");
        log.LogInfo($"World restart PASS islands=5 rebuilt={rebuilt} picked={picked} repeat=0 simulatedCompletion=true isolated=true");
    }
}
#endif
