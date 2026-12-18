#if PRIVATE_BLOCK_DRILL
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using KingdomThreeIslands.Adapters;
using KingdomThreeIslands.Models;
using Identity = KingdomThreeIslands.Models.FiveIslandResumeIdentity.Identity;
using Splice = KingdomThreeIslands.Models.FirstSlotSpliceVerifier;
using Progress = KingdomThreeIslands.Models.FiveIslandNativeProgress;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;

namespace KingdomThreeIslands.Core;

internal static partial class ProfileDrill
{
    internal static bool ImportActive(string parent, byte[] before, out byte[] result)
    {
        result = before;
        var command = new FileInfo(Path.Combine(parent, "active-resume.txt"));
        if (!command.Exists) return false;
        if (command.LinkTarget != null || command.Length != 97 || activeStart != null ||
            Math.Abs((DateTime.UtcNow - command.LastWriteTimeUtc).TotalMinutes) > 5 ||
            File.Exists(Path.Combine(parent, "active-start.txt"))) throw new IOException();
        var parts = File.ReadAllText(command.FullName).Split(' ');
        if (parts is not [_, { Length: 64 }] || !Guid.TryParseExact(parts[0], "N", out var prior) ||
            prior == Guid.Empty || new DirectoryInfo(parent).Name == $"round-{prior:N}") throw new InvalidDataException();
        var source = Path.Combine(Directory.GetParent(parent)!.FullName, $"round-{prior:N}");
        activeStart = ActiveStart.Import(source, parts[1], before, out result);
        return true;
    }

    private sealed partial class ActiveStart
    {
        private bool restarting;
        private int ResumeLand { get; set; }
        private bool checkpointCompleted;
        private int lastPublished;
        private int[]?[] checkpointGems = new int[V.Count][];
        private bool ExpectedGemChestUnopened => checkpointGems[0] is { Length: > 0 };
        private string? inheritedBackup;
        private static string Receipt(int sequence) => FormattableString.Invariant($"active-receipt-{sequence:D8}.json");
        private static string FileName(int sequence) => FormattableString.Invariant($"active-checkpoint-{sequence:D8}.gz");

        // Never infer an empty island from a missing world. InspectEmbedded validates the
        // complete visited set, including gaps, against the authenticated voyage.
        private static int[]?[] ReadGems(ReadOnlySpan<byte> entry, V current)
        {
            using var parsed = JsonDocument.Parse(entry.ToArray(), new JsonDocumentOptions { MaxDepth = 128 });
            var islands = parsed.RootElement.GetProperty("_islands");
            var result = new int[V.Count][];
            for (int i = 0; i < V.Count; i++)
            {
                if (!current.At(i + 1).Visited) continue;
                var boxes = new List<int>();
                foreach (var obj in islands[i].GetProperty("objects").EnumerateArray())
                {
                    if (!obj.TryGetProperty("prefabPath", out var path) ||
                        path.GetString()?.Contains("GemChest", StringComparison.Ordinal) != true) continue;
                    var chest = obj.GetProperty("componentData2").EnumerateArray()
                        .Single(c => c.GetProperty("name").GetString() == "Chest");
                    using var data = JsonDocument.Parse(chest.GetProperty("data").GetString()!);
                    int amount = data.RootElement.EnumerateObject().Single(p => p.NameEquals("coins")).Value.GetInt32();
                    if (amount < 0) throw new InvalidDataException();
                    if (amount != 0) boxes.Add(amount);
                }
                boxes.Sort();
                result[i] = boxes.ToArray();
            }
            if (result[0] is not ([] or [3])) throw new InvalidDataException();
            return result;
        }

        // Sorted multisets. Equal-valued native chests need separate matches.
        private static bool NoRefill(int[]?[] before, int[]?[] after)
        {
            for (int i = 0; i < V.Count; i++)
            {
                if (before[i] is not { } previous) continue;
                if (after[i] is not { } next) return false;
                int cursor = 0;
                foreach (int amount in next)
                {
                    while (cursor < previous.Length && previous[cursor] < amount) cursor++;
                    if (cursor >= previous.Length || previous[cursor++] != amount) return false;
                }
            }
            return true;
        }

        private bool SceneGems(int land, int[]? expected, IntPtr? observedLevel = null)
        {
            var active = Managers._Inst?._level;
            if (expected == null || active == null || active.Pointer != (observedLevel ?? level) ||
                Managers._Inst?.game?.currentLand != land || Guard().campaigns[0].currentLand != land) return false;
            int scene = active.gameObject.scene.handle;
            if (scene == 0 || UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle != scene) return false;
            var boxes = new List<int>();
            foreach (var chest in UnityEngine.Object.FindObjectsByType<Chest>(UnityEngine.FindObjectsInactive.Exclude,
                UnityEngine.FindObjectsSortMode.None))
            {
                if (chest.gameObject.scene.handle != scene || chest.currencyType != CurrencyType.Gems ||
                    chest._wasTriggered || chest.currencyAmount == 0) continue;
                var renderer = chest._spriteFX?._renderer;
                if (!chest.isActiveAndEnabled || chest._collider?.isActiveAndEnabled != true ||
                    renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy ||
                    renderer.sprite == null || chest.currencyAmount < 0) return false;
                boxes.Add(chest.currencyAmount);
            }
            boxes.Sort();
            return boxes.SequenceEqual(expected) &&
                (!observedLevel.HasValue || CheckArtifactReturn(land, observedLevel.Value));
        }

        private bool CheckRestoredGems() => restarting && voyage?.Current == ResumeLand + 1 &&
            SessionBound() && SceneGems(ResumeLand, checkpointGems[ResumeLand]) && CheckArtifactReturn(ResumeLand, level);
        private static bool GemChest(ReadOnlySpan<byte> entry)
        {
            using var parsed = JsonDocument.Parse(entry.ToArray(), new JsonDocumentOptions { MaxDepth = 128 });
            var row = parsed.RootElement;
            if (row.GetProperty("currentLand").GetInt32() != 0 ||
                row.GetProperty("_islands").GetArrayLength() != 1) throw new InvalidDataException();
            var objects = row.GetProperty("_islands")[0].GetProperty("objects");
            if (objects.GetArrayLength() <= 8) throw new InvalidDataException();
            var boxes = objects.EnumerateArray().Where(o => o.TryGetProperty("prefabPath", out var path) &&
                path.GetString()?.Contains("GemChest", StringComparison.Ordinal) == true).ToArray();
            if (boxes.Length == 0) return false;
            var chest = boxes.Single().GetProperty("componentData2").EnumerateArray()
                .Single(c => c.GetProperty("name").GetString() == "Chest");
            using var data = JsonDocument.Parse(chest.GetProperty("data").GetString()!);
            return data.RootElement.GetProperty("coins").GetInt32() switch
            {
                3 => true, 0 => false, _ => throw new InvalidDataException()
            };
        }
        private static bool ReceiptMatches(FileInfo file, string expected)
        {
            try
            {
                using var locked = FirstSlotFileBackup.Open(file.FullName);
                return locked.Length is > 0 and <= 16384 && Hash(File.ReadAllBytes(file.FullName)) == expected;
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                return false;
            }
        }

        internal static ActiveStart Import(string source, string expected, byte[] before, out byte[] result)
        {
            ProfileFixture.CheckFolder(source);
            var file = new DirectoryInfo(source).EnumerateFiles("active-receipt*.json")
                .Single(f => ReceiptMatches(f, expected));
            using var locked = FirstSlotFileBackup.Open(file.FullName);
            var bytes = File.ReadAllBytes(file.FullName);
            if (Hash(bytes) != expected) throw new InvalidDataException();
            var record = JsonSerializer.Deserialize<Checkpoint>(bytes);
            if (record is not { Version: 1 or 2 or 3 or 4, ProgressDigest.Length: 32,
                Campaign: { NativeSlot: 0, Difficulty: >= 0 and <= 4, EnvironmentId: "private-active" } campaign } ||
                !bytes.SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(record)) ||
                !FiveIslandResumeIdentity.Valid(campaign) || campaign.Owner.CursedBaseline != Rules(campaign.Difficulty) ||
                !Splice.TryReadEntry(before, 0, 10, out var old)) throw new InvalidDataException();
            if (record.Version >= 3 ? record.Sequence is not (>= 1 and <= 99999999) ||
                file.Name != Receipt(record.Sequence.Value) || record.Unopened == null :
                file.Name != "active-receipt.json" || record.Sequence != null || record.Unopened != null)
                throw new InvalidDataException();
            if (record.Version < 4 && (record.Land != null || record.Gems != null || record.Completed != null ||
                record.Artifacts != null))
                throw new InvalidDataException();
            string originalPath = Path.Combine(source, "active-backup", ProfileFixture.Global);
            var prior = ProfileFixture.Input(originalPath, record.BackupHash);
            if (!Splice.TryReadEntry(prior, 0, 10, out var original) || !old.SequenceEqual(original)) throw new InvalidDataException();
            result = Splice.ReplaceEntry(before, 0, 10, SHA256.HashData(old), Validate(source, record, out var puzzle))
                ?? throw new InvalidDataException();
            if (Progress.InspectEmbedded(result, campaign, record.ProgressDigest) != Progress.EmbeddedState.WorldData)
                throw new InvalidDataException();
            return new() { restarting = true, id = campaign, progressDigest = record.ProgressDigest, step = 4,
#if THOR_PAYMENT_TEST
                replayCast = expected == "20D6149967F1D56D82EB3C9F1FF2BEBC1659F415F4DFE20F87E46ED0F2502989" &&
                    record.Artifacts?.ThorPlayer == 1 && record.Sequence == 2 &&
                    new DirectoryInfo(source).Name == "round-0bd6a0ab3cba485dac7e2eacffe396f5",
#endif
                inheritedBackup = originalPath, inheritedHash = record.BackupHash,
                ResumeLand = record.Land ?? 0, checkpointCompleted = record.Completed ?? false,
                placedArtifacts = record.Artifacts, storedPuzzle = puzzle,
                checkpointGems = record.Gems ?? [record.Unopened == false ? [] : [3], null, null, null, null] };
        }

        internal void Loaded(Level active)
        {
            stage = "reload";
            if (!restarting || level != IntPtr.Zero || writes != 0 || id == null || progressDigest == null ||
                Generation != null || !fixture.Restore || Managers._Inst?._level != active) throw new InvalidDataException();
            var first = Guard().campaigns[0];
            voyage = Progress.Restore(new(1, 0, first.challengeId, (int)first.difficultyLevel, first.currentLand,
                first.maxIslands), id, first.customChallengeSettingsString, progressDigest) ?? throw new InvalidDataException();
            CampaignProgressAdapter.CheckMenu(first, voyage);
            if (voyage.Current != ResumeLand + 1 || voyage.Completed != checkpointCompleted || voyage.ReadyToSettle ||
                voyage.VisitedCount != checkpointGems.Count(g => g != null) ||
                first.biomeIndex != BiomeHolder.OakAndBirchBiomeIndex)
                throw new InvalidDataException();
            row = first.Pointer;
            level = active.Pointer;
            Note("active restored identity=true generated=false firstOnly=true");
        }
        private byte[]? progressDigest;
        private string? inheritedHash;
        private const string Frozen = "active-checkpoint.gz";
        private sealed record Checkpoint(int Version, Identity Campaign, byte[] ProgressDigest,
            string BackupHash, string NativeHash,
            [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Round = null,
            [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? FirstHash = null,
            [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Sequence = null,
            [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? Unopened = null,
            [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Land = null,
            [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int[]?[]? Gems = null,
            [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? Completed = null,
            [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ArtifactEvidence? Artifacts = null);
        private static string Hash(byte[] data) => Convert.ToHexString(SHA256.HashData(data));

        // Only the first entry is ever imported. Never promote the whole native output.
        private static byte[] Validate(string root, Checkpoint record, out ThorPuzzleEvidence? puzzle)
        {
            puzzle = null;
            var before = ProfileFixture.Input(Path.Combine(root, "active-backup", ProfileFixture.Global), record.BackupHash);
            string path;
            if (record is { Version: 1, Round: null, FirstHash: null })
                path = Path.Combine(root, "output", ProfileFixture.Global);
            else if (record is { Version: 2 or 3 or 4, FirstHash.Length: 64 } &&
                Guid.TryParseExact(record.Round, "N", out var round) && round != Guid.Empty &&
                record.Round == round.ToString("N") && new DirectoryInfo(root).Name == $"round-{round:N}")
                path = Path.Combine(root, record.Version == 2 ? Frozen : FileName(record.Sequence!.Value));
            else throw new InvalidDataException();
            using var locked = FirstSlotFileBackup.Open(path);
            var native = ProfileFixture.Input(path, record.NativeHash);
            if (!Splice.TryReadEntry(before, 0, 10, out var old) ||
                !Splice.TryReadEntry(native, 0, 10, out var first) ||
                record.Version >= 2 && Hash(first.ToArray()) != record.FirstHash ||
                record.Version == 3 && GemChest(first) != record.Unopened) throw new InvalidDataException();
            var candidate = Splice.ReplaceEntry(before, 0, 10, SHA256.HashData(old), first);
            if (candidate == null || Progress.InspectEmbedded(candidate, record.Campaign, record.ProgressDigest)
                != Progress.EmbeddedState.WorldData) throw new InvalidDataException();
            using var parsed = JsonDocument.Parse(first.ToArray(), new JsonDocumentOptions { MaxDepth = 128 });
            var current = Progress.Restore(new(1, 0, 0, record.Campaign.Difficulty, record.Land ?? 0, V.Count),
                record.Campaign, parsed.RootElement.GetProperty("customChallengeSettingsString").GetString(),
                record.ProgressDigest) ?? throw new InvalidDataException();
            if (record.Version == 4)
            {
                if (record.Land == null || record.Gems is not { Length: V.Count } expected ||
                    current.Completed != record.Completed || current.ReadyToSettle ||
                    current.VisitedCount > 1 && current.ArrivalDay == null) throw new InvalidDataException();
                var actual = ReadGems(first, current);
                puzzle = ArtifactEvidence.ValidateReceipt(record.Artifacts, parsed.RootElement);
                if (record.Unopened != (actual[0]!.Length > 0) || !NoRefill(expected, actual) || !NoRefill(actual, expected))
                    throw new InvalidDataException();
            }
            else if (current.VisitedCount != 1 || current.Completed) throw new InvalidDataException();
            return first.ToArray();
        }

        internal void Capture(byte[] dispatchedBytes, int sequence)
        {
            try
            {
                stage = "checkpoint-world";
                if (id == null || Travel is not { Pending: false } trip || !trip.MatchesSession() ||
                    writes != sequence || sequence <= lastPublished || sequence > 99999999 || !SessionBound() || step != 5)
                    throw new InvalidDataException();
                var current = trip.Current;
                var digest = trip.Digest;
                int land = current.Current - 1;
                if (current.ReadyToSettle || checkpointCompleted && !current.Completed ||
                    !restarting && current.VisitedCount == 1 && (Generation?.Accepted != true || chests?.Accepted != true))
                    throw new InvalidDataException();
                CampaignProgressAdapter.CheckMenu(Guard().campaigns[0], current);
                var root = Directory.GetParent(fixture.Folder)!.FullName;
                var folder = new DirectoryInfo(root).Name;
                if (!folder.StartsWith("round-", StringComparison.Ordinal) ||
                    !Guid.TryParseExact(folder[6..], "N", out var round) || round == Guid.Empty ||
                    folder != $"round-{round:N}" || !FiveIslandResumeIdentity.Valid(id) ||
                    id is not { NativeSlot: 0, Difficulty: >= 0 and <= 4, EnvironmentId: "private-active" } ||
                    id.Owner.CursedBaseline != Rules(id.Difficulty) || digest.Length != 32 || dispatchedBytes.Length is < 18 or > 16 << 20) throw new InvalidDataException();
                stage = "checkpoint-freeze";
                ProfileFixture.CheckFolder(root);
                var frozen = dispatchedBytes.ToArray();
                var nativeHash = Hash(frozen);
                var output = ProfileFixture.Input(Path.Combine(root, "output", ProfileFixture.Global), nativeHash);
                if (!Splice.TryReadEntry(output, 0, 10, out var first)) throw new InvalidDataException();
                var gems = ReadGems(first, current);
                bool unopened = gems[0]!.Length > 0;
                if (!NoRefill(checkpointGems, gems) || !SceneGems(land, gems[land]))
                    throw new InvalidDataException();
                stage = "artifact-checkpoint";
                CheckArtifactCapture(land);
                var backupHash = restarting ? inheritedHash! : Hash(fixture.Packed);
                if (restarting && lastPublished == 0)
                {
                    string archive = Path.Combine(root, "active-backup");
                    if (Directory.Exists(archive)) throw new IOException();
                    Directory.CreateDirectory(archive);
                    ProfileFixture.CheckFolder(archive);
                    using var original = FirstSlotFileBackup.Open(inheritedBackup!);
                    if (original.Length is < 18 or > 16 << 20) throw new InvalidDataException();
                    using var copy = new FileStream(Path.Combine(archive, ProfileFixture.Global),
                        FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    original.CopyTo(copy);
                    copy.Flush(true);
                }
                var record = new Checkpoint(4, id, digest.ToArray(), backupHash, nativeHash,
                    round.ToString("N"), Hash(first.ToArray()), sequence, unopened, land, gems, current.Completed, placedArtifacts);
                using (var saved = new FileStream(Path.Combine(root, FileName(sequence)), FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    saved.Write(frozen);
                    saved.Flush(true);
                }
                stage = "checkpoint-splice";
                Validate(root, record, out var savedPuzzle);
                CheckThorContinuity(savedPuzzle);
                if (land == 0 && placedArtifacts != null) VerifyPuzzle(savedPuzzle, level);
                stage = "checkpoint-publish";
                string receipt = Path.Combine(root, Receipt(sequence));
                var encoded = JsonSerializer.SerializeToUtf8Bytes(record);
                if (encoded.Length > 16384) throw new InvalidDataException();
                using (var stream = new FileStream(receipt + ".tmp", FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(encoded);
                    stream.Flush(true);
                }
                if (writes != sequence || !SessionBound() || Guard().campaigns[0].Pointer != row ||
                    trip.Pending || trip.Current != current || !trip.MatchesSession() || !SceneGems(land, gems[land]) ||
                    CurrentWorld() != baseline || !File.ReadAllBytes(receipt + ".tmp").SequenceEqual(encoded))
                    throw new InvalidOperationException();
                CheckArtifactCapture(land);
                File.Move(receipt + ".tmp", receipt);
                storedPuzzle = savedPuzzle;
                lastPublished = sequence;
                checkpointGems = gems;
                checkpointCompleted = current.Completed;
                if (record.Artifacts != null) Note($"active artifact pair archived=true sequence={sequence}");
                Note($"active checkpoint PASS embedded=true firstOnly=true live=false sequence={sequence} unopened={unopened}");
            }
            catch (Exception error)
            {
                Note($"failed checkpoint={error.GetType().Name} stage={stage}");
                throw;
            }
        }
    }
}
#endif
