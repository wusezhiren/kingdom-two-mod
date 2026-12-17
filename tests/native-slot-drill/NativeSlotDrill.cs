using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Il2CppInterop.Runtime;
using UnityEngine;
using KingdomThreeIslands.Models;
using static KingdomThreeIslands.Adapters.CampaignProgressAdapter;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;
using Splice = KingdomThreeIslands.Models.FirstSlotSpliceVerifier;

namespace KingdomThreeIslands.Core;

// Opt-in build only. The isolated writer receives a round ID and detached bytes only.
internal static partial class NativeSlotDrill
{
    private const int Count = 10;
    private static bool attempted;

    internal static string Run(int difficulty, Func<bool> currentChoice, out NativeCopyWrite? pending, out GlobalSaveData? restart)
    {
        pending = null;
        restart = null;
        const string label = "Synthetic native slot drill: ";
        if (attempted) return label + "already attempted";
        attempted = true;
        string stage = "construct";
        try
        {
            if ((uint)difficulty > 4 || !currentChoice()) throw new InvalidOperationException();
            var loaded = GlobalSaveData._loaded;
            if (loaded == null) return label + "unavailable";
            var live = loaded.Pointer;
            var liveList = loaded.campaigns;
            if (liveList == null || liveList.Count != Count) return label + "unexpected roster";
            var liveIds = Enumerable.Range(0, Count).Select(i => liveList[i]?.Pointer ?? IntPtr.Zero).ToArray();
            var input = JsonSerializer.Serialize(new {
                campaigns = Enumerable.Range(1, Count).Select(day => new { playTimeDays = day, challengeId = 0 }),
                challenges = new[] { new { playTimeDays = 81, challengeId = 1 } },
                _currentCampaign = 3, _currentChallenge = 0
            });
            stage = "decode";
            var detached = Decode(input);
            stage = "lookup";
            Check(detached, live, liveList.Pointer, liveIds, 1);
            stage = "baseline";
            byte[] before = Encode(detached);
            var oldHash = HashEntry(before);
            stage = "detached first";
            if (!detached.TryGetCampaign(0, 0, out var first) || first == null ||
                liveIds.Contains(first.Pointer) || detached.campaigns[0].Pointer != first.Pointer)
                throw new InvalidDataException();
            first.playTimeDays = 51;
            stage = "serialize";
            byte[] after = Encode(detached);
            stage = "compare";
            if (!Splice.Verify(before, after, 0, Count, oldHash, HashEntry(after))) throw new InvalidDataException();
            stage = "game compression";
            var bytes = RoundTrip(after);
            stage = "readback";
            var again = Decode(Encoding.UTF8.GetString(bytes));
            Check(again, live, liveList.Pointer, liveIds, 51);
            if (again.Pointer == detached.Pointer || !Encode(again).AsSpan().SequenceEqual(after)) throw new InvalidDataException();
            stage = "native progress";
            var fixture = CheckProgress(again, live, liveList.Pointer, liveIds, difficulty);
            int stops = CheckCrossings(input, live, liveList.Pointer, liveIds, ref stage);
            if (stops != 100 || !currentChoice()) throw new InvalidOperationException();
            var snapshot = SnapshotDrill(loaded, liveIds, fixture, currentChoice, ref stage, out var write, out var readback);
            stage = "live isolation";
            if (GlobalSaveData._loaded?.Pointer != live || loaded.campaigns?.Pointer != liveList.Pointer ||
                liveList.Count != Count || liveIds.Where((ptr, i) => (liveList[i]?.Pointer ?? IntPtr.Zero) != ptr).Any())
                throw new InvalidDataException();
            if (!currentChoice()) throw new InvalidOperationException();
            pending = write;
            restart = readback;
            return label + $"PASS lookup=10/10 firstOnly=true gzip=true readback=10/10 liveRefsStable=true progress=5/5 selectedDifficulty={difficulty} " + snapshot + $" routeStops={stops} worldPayload=headersOnly";
        }
        catch (Exception e) { return label + $"FAIL stage={stage} error={e.GetType().Name}"; }
    }

    // Probe the string field on synthetic, ordinary records only. Real campaign compatibility is a separate check.
    private sealed record Fixture(GlobalSaveData Synthetic, FiveIslandResumeIdentity.Identity Owner, V Voyage);

    private sealed record CreationScope(IntPtr Receiver, IntPtr List, IntPtr Previous, Guid Operation, Guid Backup)
    {
        internal IntPtr Created;
        internal int Calls;
    }
    [ThreadStatic] private static CreationScope? creating;

    internal static bool ObserveDetachedCreate(GlobalSaveData receiver, int slot, int challenge, CampaignSaveData result)
    {
        if (creating is not { } scope) return false;
        try
        {
            if (++scope.Calls != 1 || slot != 0 || challenge != 0 || receiver.Pointer != scope.Receiver ||
                GlobalSaveData._loaded.Pointer == scope.Receiver || receiver.campaigns.Pointer != scope.List ||
                receiver.campaigns.Count != Count || result == null || result.Pointer == scope.Previous ||
                receiver.campaigns[0]?.Pointer != result.Pointer) return false;
            scope.Created = result.Pointer;
            return true;
        }
        catch (Exception) { return false; }
    }

    private static CampaignSaveData CreateDetached(GlobalSaveData data, FiveIslandResumeIdentity.Identity identity, IntPtr[] liveIds)
    {
        var live = GlobalSaveData._loaded;
        var list = data.campaigns;
        if (creating != null || data.Pointer == live.Pointer || list.Pointer == live.campaigns.Pointer ||
            list.Count != Count || data._currentChallenge != 0 || identity.NativeSlot != 0 ||
            !FiveIslandResumeIdentity.Valid(identity)) throw new InvalidOperationException();
        var before = Enumerable.Range(0, Count).Select(i => list[i].Pointer).ToArray();
        if (before.Distinct().Count() != Count || before.Intersect(liveIds).Any()) throw new InvalidDataException();
        var scope = new CreationScope(data.Pointer, list.Pointer, before[0], identity.OperationId, identity.BackupId);
        CampaignSaveData created;
        try
        {
            creating = scope;
            created = data.CreateNewCampaign(identity.NativeSlot, 0);
        }
        finally { creating = null; }
        if (scope.Calls != 1 || scope.Created == IntPtr.Zero || created?.Pointer != scope.Created ||
            scope.Operation != identity.OperationId || scope.Backup != identity.BackupId ||
            list.Pointer != data.campaigns.Pointer || list.Count != Count || list[0].Pointer != scope.Created ||
            liveIds.Contains(scope.Created) || before.Contains(scope.Created) || created.challengeId != 0 ||
            !data.TryGetCampaign(0, 0, out var found) || found?.Pointer != scope.Created ||
            Enumerable.Range(1, Count - 1).Any(i => list[i].Pointer != before[i])) throw new InvalidDataException();
        return created;
    }

    // 仅在独立合成战役上用原版接口登记新岛；返航保留原有记录。
    private static void AddHeader(CampaignSaveData item, V voyage, int land)
    {
        var header = JsonSerializer.Serialize(new { land, playTimeDays = (double)voyage.At(land + 1).FirstVisit });
        var island = JsonUtility.FromJson(header, Il2CppType.Of<IslandSaveData>()).Cast<IslandSaveData>();
        item.SetIsland(island, land);
        if (item.GetIsland(land)?.Pointer != island.Pointer) throw new InvalidDataException();
    }

    // 只验证原生序列化与首访、返航、结算标志，尚无可运行的场景对象。
    private static void SeedIslandHeaders(CampaignSaveData item, V voyage)
    {
        if (item._islands is { Count: > 0 }) throw new InvalidDataException();
        item._islands = new Il2CppSystem.Collections.Generic.List<IslandSaveData>();
        foreach (var land in FiveIslandNativeProgress.Project(voyage).Visited) AddHeader(item, voyage, land);
        CheckIslandHeaders(item, voyage);
    }

    private static void CheckIslandHeaders(CampaignSaveData row, V voyage)
    {
        var list = row._islands;
        if (list == null || list.Count is < 1 or > V.Count || row.currentLand != voyage.Current - 1) throw new InvalidDataException();
        var records = new FiveIslandNativeProgress.IslandRecord?[list.Count];
        for (int i = 0; i < records.Length; i++)
        {
            var island = list[i];
            if (island == null) continue;
            if (!voyage.At(i + 1).Visited)
            {
                using var blank = JsonDocument.Parse(JsonUtility.ToJson(island, false));
                if (!FiveIslandNativeProgress.IsEmptyIsland(blank.RootElement)) throw new InvalidDataException();
                continue;
            }
            records[i] = new(island.land, island.playTimeDays);
            if (island.playTimeDays != voyage.At(i + 1).FirstVisit) throw new InvalidDataException();
        }
        if (!FiveIslandNativeProgress.MatchesEmbedded(voyage, row.playTimeDays, row.currentLand, records) ||
            row.CurrentIsland?.Pointer != list[row.currentLand].Pointer || row.GetIsland(row.currentLand)?.Pointer != list[row.currentLand].Pointer)
            throw new InvalidDataException();
    }

    private static int CheckCrossings(string input, IntPtr live, IntPtr list, IntPtr[] ids, ref string stage)
    {
        int stops = 0;
        for (int d = 0; d < 5; d++)
        foreach (int second in new[] { 2, 3 })
        {
            var data = Decode(input);
            Check(data, live, list, ids, 1);
            data._currentCampaign = 0;
            var row = data.campaigns[0];
            row._islands = new Il2CppSystem.Collections.Generic.List<IslandSaveData>();
            var owner = new V.Context(V.ModeId, Guid.NewGuid(), 1, 31, "native-route");
            var id = new FiveIslandResumeIdentity.Identity(owner, d, 0, "fixture", 0,
                Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
            var voyage = V.Start(owner, 1, new(V.Technology.Wood, owner.CursedBaseline));
            var route = new[] { 1, second, 1, 5 - second, second, 4, 5, 1, 5 - second, second };
            for (int i = 0; i < route.Length; i++)
            {
                int destination = route[i];
                stage = $"route {second} stop {i + 1} arrival";
                bool first = i == 0 || !voyage.At(destination).Visited;
                if (i > 0) voyage = voyage.Sail(owner, voyage.Current, destination, true, V.Outcome.Arrived);
                if (i == 4) voyage = voyage.RecordPurchase(owner, V.Technology.Stone);
                if (i == 5) voyage = voyage.RecordPurchase(owner, V.Technology.Iron);
                if (i >= 5) voyage = voyage.ObserveIsland(owner, destination, "secured", true);
                if (voyage.ReadyToSettle != (i == route.Length - 1)) throw new InvalidDataException();
                if (voyage.ReadyToSettle) voyage = voyage.Settle(owner, V.CampaignVerdict.Completed);
                ApplyProgress(row, id, voyage);
                if (first) AddHeader(row, voyage, destination - 1);
                stage = $"route {second} stop {i + 1} encode";
                var digest = SHA256.HashData(FiveIslandProgressDocument.Encode(id, voyage));
                var packed = RoundTrip(Encode(data));
                if (FiveIslandNativeProgress.InspectEmbedded(packed, id, digest) != FiveIslandNativeProgress.EmbeddedState.HeadersOnly)
                    throw new InvalidDataException();
                stage = $"route {second} stop {i + 1} decode";
                data = Decode(Encoding.UTF8.GetString(packed));
                Check(data, live, list, ids, 1, active: 0);
                row = data.campaigns[0];
                voyage = FiveIslandNativeProgress.Restore(new(1, 0, row.challengeId, (int)row.difficultyLevel,
                    row.currentLand, row.maxIslands), id, row.customChallengeSettingsString, digest) ?? throw new InvalidDataException();
                CheckMenu(row, voyage);
                CheckIslandHeaders(row, voyage);
                if (voyage.Completed != (i == route.Length - 1) || voyage.ReadyToSettle ||
                    voyage.FurthestUnlocked != (i < 3 ? 3 : i < 5 ? 4 : 5) ||
                    (i >= 1 && voyage.At(second).Facility != V.Technology.Stone)) throw new InvalidDataException();
                stops++;
            }
        }
        return stops;
    }
    private static Fixture CheckProgress(GlobalSaveData synthetic, IntPtr live, IntPtr list, IntPtr[] ids, int difficulty)
    {
        Fixture? selected = null;
        for (int d = 0; d < 5; d++)
        {
            Check(synthetic, live, list, ids, 51);
            var owner = new V.Context(V.ModeId, Guid.NewGuid(), 1, 31, "native-fixture");
            var identity = new FiveIslandResumeIdentity.Identity(owner, d, 0, "fixture", 0,
                Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
            var voyage = V.Start(owner, 1, new(V.Technology.Wood, owner.CursedBaseline))
                .Sail(owner, 1, 3, true, V.Outcome.Arrived).RecordPurchase(owner, V.Technology.Stone)
                .Sail(owner, 3, 1, true, V.Outcome.Arrived).Sail(owner, 1, 2, true, V.Outcome.Arrived);
            if (V.OpenBonus(ref voyage, owner, 2) != 3 || !V.CollectBonus(ref voyage, owner, 2, 1))
                throw new InvalidDataException();
            var digest = SHA256.HashData(FiveIslandProgressDocument.Encode(identity, voyage));
            var before = Encode(synthetic);
            var item = synthetic.campaigns[0];
            ApplyProgress(item, identity, voyage);
            static FiveIslandNativeProgress.Location Location(CampaignSaveData c) =>
                new(1, 0, c.challengeId, (int)c.difficultyLevel, c.currentLand, c.maxIslands);
            var after = RoundTrip(Encode(synthetic));
            if (!Splice.Verify(before, after, 0, Count, HashEntry(before), HashEntry(after))) throw new InvalidDataException();
            synthetic = Decode(Encoding.UTF8.GetString(after));
            Check(synthetic, live, list, ids, 51);
            var restored = synthetic.campaigns[0];
            CheckMenu(restored, voyage);
            var result = FiveIslandNativeProgress.Restore(Location(restored), identity,
                restored.customChallengeSettingsString, digest);
            if (result == null || !result.At(2).Mixed || result.At(3).Facility != V.Technology.Stone ||
                !result.PendingDrops(2).SequenceEqual(new[] { 0, 2 })) throw new InvalidDataException();
            if (d == difficulty) selected = new(Decode(Encoding.UTF8.GetString(after)), identity, result);
        }
        return selected ?? throw new InvalidDataException();
    }

    private static byte[] RoundTrip(byte[] after)
    {
        byte[] compressed = Util.CompressData(Encoding.UTF8.GetString(after));
        var bytes = Inflate(compressed, after.Length);
        if (!after.AsSpan().SequenceEqual(bytes)) throw new InvalidDataException();
        return bytes;
    }

    private static byte[] Inflate(byte[] compressed, int length)
    {
        if (length is <= 0 or > Splice.MaxBytes) throw new InvalidDataException();
        using var gzip = new GZipStream(new MemoryStream(compressed), CompressionMode.Decompress);
        var bytes = new byte[length];
        int offset = 0;
        while (offset < length)
        {
            int n = gzip.Read(bytes, offset, length - offset);
            if (n == 0) throw new EndOfStreamException();
            offset += n;
        }
        if (gzip.ReadByte() != -1) throw new InvalidDataException();
        return bytes;
    }

    // The launch script supplies only a round ID and SHA-256. No arbitrary paths or live save reads.
    private static string SnapshotDrill(GlobalSaveData live, IntPtr[] liveIds, Fixture fixture, Func<bool> currentChoice, ref string stage,
        out NativeCopyWrite? write, out GlobalSaveData? readback)
    {
        write = null;
        readback = null;
        stage = "snapshot binding";
        var directory = Path.Combine(Path.GetTempPath(), "opencode", "ktc-native-slots-1216");
        var request = new FileInfo(Path.Combine(directory, "active-copy.txt"));
        if (!request.Exists) return "snapshot=off";
        if (request.Length is not (99 or 197) || request.LinkTarget != null ||
            Math.Abs((DateTime.UtcNow - request.LastWriteTimeUtc).TotalMinutes) > 6) throw new InvalidDataException();
        var command = Encoding.ASCII.GetString(ReadDetached(request.FullName, 197));
        if (command.Length != request.Length || !(command.Length == 99 && command.StartsWith("W ", StringComparison.Ordinal) ||
            command.Length == 197 && command.StartsWith("R ", StringComparison.Ordinal))) throw new InvalidDataException();
        var binding = command[2..].Split(' ');
        if (binding.Length != (request.Length == 99 ? 2 : 4) || !Guid.TryParseExact(binding[0], "N", out var id) || id == Guid.Empty || binding[1].Length != 64)
            throw new InvalidDataException();
        var path = Path.Combine(directory, $"round-{id:N}",
            "before", "saves", "Release", "global-v35");
        byte[] compressed = ReadDetached(path, 16 << 20);
        if (compressed.Length < 18 || !SHA256.HashData(compressed).AsSpan().SequenceEqual(Convert.FromHexString(binding[1])))
            throw new InvalidDataException();
        stage = "snapshot inflate";
        var original = Inflate(compressed, System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(compressed.AsSpan(^4)));
        var hash = HashEntry(original);
        stage = "snapshot decode";
        var copy = Decode(new UTF8Encoding(false, true).GetString(original));
        stage = "snapshot lookup";
        var first = CheckCopy(copy, live, liveIds);
        if (binding.Length == 4)
        {
            stage = "restart";
            readback = CheckRestart(directory, id, binding[2], binding[3], compressed, original, live, liveIds, fixture.Owner.Difficulty, ref stage);
            return "snapshot=PASS uniqueOrder=10/10 restart=PASS source=previousRound restored=2 advanced=4 iron=true fifthOpen=true duplicateBonus=false embeddedIslands=3 currentIsland=2";
        }
        stage = "snapshot baseline";
        var baseline = Encode(copy);
        bool exact = baseline.AsSpan().SequenceEqual(original);
        var differences = CompareScopes(original, baseline);
        stage = "snapshot first";
        double marker = first.playTimeDays == 51 ? 52 : 51;
        first.playTimeDays = marker;
        var changed = Encode(copy);
        stage = "snapshot compare";
        if (!Splice.Verify(baseline, changed, 0, Count, HashEntry(baseline), HashEntry(changed)) ||
            !Splice.TryReadEntry(changed, 0, Count, out var replacement)) throw new InvalidDataException();
        stage = "snapshot splice";
        var candidate = Splice.ReplaceEntry(original, 0, Count, hash, replacement) ?? throw new InvalidDataException();
        stage = "snapshot compress";
        var restored = RoundTrip(candidate);
        stage = "snapshot readback";
        var decoded = Decode(Encoding.UTF8.GetString(restored));
        if (decoded.Pointer == copy.Pointer || CheckCopy(decoded, live, liveIds).playTimeDays != marker ||
            !Encode(decoded).AsSpan().SequenceEqual(changed)) throw new InvalidDataException();
        stage = "sandbox plan";
        var revision = Patches.CampaignProbePatches.SelectionRevision;
        var liveList = live.campaigns.Pointer;
        var liveVersion = live.campaigns._version;
        bool StillSelected() => currentChoice() && Patches.CampaignProbePatches.SelectionRevision == revision &&
            GlobalSaveData._loaded?.Pointer == live.Pointer && live._currentCampaign == 0 && live._currentChallenge == 0 &&
            live.campaigns.Pointer == liveList && live.campaigns._version == liveVersion && CheckCopy(copy, live, liveIds).Pointer == first.Pointer;
        NativeCopyWrite.Candidate Prepare(Guid backupId)
        {
            var identity = fixture.Owner with { BackupId = backupId };
            var digest = SHA256.HashData(FiveIslandProgressDocument.Encode(identity, fixture.Voyage));
            Check(fixture.Synthetic, live.Pointer, liveList, liveIds, 51);
            var beforeCreate = Encode(fixture.Synthetic);
            var item = CreateDetached(fixture.Synthetic, identity, liveIds);
            item.playTimeDays = 51;
            ApplyProgress(item, identity, fixture.Voyage);
            SeedIslandHeaders(item, fixture.Voyage);
            Check(fixture.Synthetic, live.Pointer, liveList, liveIds, 51);
            var encoded = Encode(fixture.Synthetic);
            if (!Splice.Verify(beforeCreate, encoded, 0, Count, HashEntry(beforeCreate), HashEntry(encoded)) ||
                !Splice.TryReadEntry(encoded, 0, Count, out var entry)) throw new InvalidDataException();
            var entryHash = SHA256.HashData(entry);
            var staged = Splice.ReplaceEntry(original, 0, Count, hash, entry) ?? throw new InvalidDataException();
            byte[] packed = Util.CompressData(Encoding.UTF8.GetString(staged));
            if (!Inflate(packed, staged.Length).AsSpan().SequenceEqual(staged)) throw new InvalidDataException();
            var size = staged.Length;
            return new(identity, digest, packed, disk =>
            {
                var read = Inflate(disk, size);
                if (!Splice.Verify(original, read, 0, Count, hash, entryHash) ||
                    FiveIslandNativeProgress.InspectEmbedded(read, identity, digest) != FiveIslandNativeProgress.EmbeddedState.HeadersOnly) return false;
                var doc = Decode(Encoding.UTF8.GetString(read));
                if (doc.Pointer == live.Pointer || doc.campaigns.Count != Count ||
                    !doc.TryGetCampaign(0, 0, out var row) || row == null || row.Pointer != doc.campaigns[0].Pointer ||
                    liveIds.Contains(row.Pointer)) return false;
                var result = FiveIslandNativeProgress.Restore(new(1, 0, row.challengeId, (int)row.difficultyLevel,
                    row.currentLand, row.maxIslands), identity, row.customChallengeSettingsString, digest);
                if (result != null) { CheckMenu(row, result); CheckIslandHeaders(row, result); }
                return result is { Current: 2, VisitedCount: 3 } && result.PendingDrops(2).SequenceEqual(new[] { 0, 2 });
            });
        }
        write = new NativeCopyWrite(id, fixture.Owner, hash, compressed, StillSelected, Prepare);
        return $"snapshot=PASS uniqueOrder=10/10 nativeExact={exact} spliceFirstOnly=true readbackStable=true {differences}";
    }

    private static string CompareScopes(byte[] original, byte[] encoded)
    {
        // Compare raw sections without materializing a second DOM or logging field values.
        static (byte[][] slots, byte[] other) Fingerprints(byte[] bytes)
        {
            var slots = new List<byte[]>();
            using var other = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var r = new Utf8JsonReader(bytes, new JsonReaderOptions { MaxDepth = 128 });
            int previous = 0;
            while (r.Read())
            {
                if (r.CurrentDepth != 1 || r.TokenType != JsonTokenType.PropertyName || !r.ValueTextEquals("campaigns")) continue;
                if (!r.Read() || r.TokenType != JsonTokenType.StartArray) throw new InvalidDataException();
                other.AppendData(bytes.AsSpan(0, (int)r.BytesConsumed));
                while (r.Read() && r.TokenType != JsonTokenType.EndArray)
                {
                    int start = (int)r.TokenStartIndex;
                    r.Skip();
                    slots.Add(SHA256.HashData(bytes.AsSpan(start, (int)r.BytesConsumed - start)));
                }
                previous = (int)r.TokenStartIndex;
            }
            if (slots.Count != Count) throw new InvalidDataException();
            other.AppendData(bytes.AsSpan(previous));
            return (slots.ToArray(), other.GetHashAndReset());
        }
        var a = Fingerprints(original);
        var b = Fingerprints(encoded);
        int changed = Enumerable.Range(1, Count - 1).Count(i => !a.slots[i].SequenceEqual(b.slots[i]));
        return $"nativeTailDifferences={changed} nativeOutsideExact={a.other.SequenceEqual(b.other)}";
    }

    private static CampaignSaveData CheckCopy(GlobalSaveData copy, GlobalSaveData live, IntPtr[] liveIds)
    {
        if (copy.Pointer == live.Pointer || copy.campaigns.Pointer == live.campaigns.Pointer ||
            copy.campaigns.Count != Count || live.campaigns.Count != Count) throw new InvalidDataException();
        var seen = new HashSet<SlotPairing.Row>();
        static SlotPairing.Row Key(CampaignSaveData row) => new(row.realStartDateTime, row.biomeIndex, row.challengeId);
        for (int i = 0; i < Count; i++)
        {
            if (!copy.TryGetCampaign(i, 0, out var row) || row == null || liveIds.Contains(row.Pointer) ||
                copy.campaigns[i]?.Pointer != row.Pointer || !seen.Add(Key(row)) ||
                live.campaigns[i]?.Pointer != liveIds[i] || Key(row) != Key(live.campaigns[i]))
                throw new InvalidDataException();
        }
        return copy.campaigns[0];
    }

    private static GlobalSaveData Decode(string json) => JsonUtility.FromJson(json,
        Il2CppType.Of<GlobalSaveData>()).Cast<GlobalSaveData>();

    private static byte[] Encode(GlobalSaveData data) => Encoding.UTF8.GetBytes(JsonUtility.ToJson(data, false));

    private static byte[] HashEntry(byte[] json) => Splice.TryReadEntry(json, 0, Count, out var item)
        ? SHA256.HashData(item) : throw new InvalidDataException();

    private static void Check(GlobalSaveData data, IntPtr live, IntPtr list, IntPtr[] liveIds, int first, int active = 3)
    {
        if (data.Pointer == live || data.campaigns.Pointer == list || data.campaigns.Count != Count ||
            data.challenges.Count != 1 || data.challenges[0].playTimeDays != 81 || data._currentCampaign != active || data._currentChallenge != 0)
            throw new InvalidDataException();
        for (int i = 0; i < Count; i++)
        {
            var item = data.campaigns[i];
            if (item == null || liveIds.Contains(item.Pointer) || item.playTimeDays != (i == 0 ? first : i + 1) ||
                !data.TryGetCampaign(i, 0, out var row) || row?.Pointer != item.Pointer)
                throw new InvalidDataException();
        }
    }
}
