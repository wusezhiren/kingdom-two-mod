using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;
using KingdomThreeIslands.Campaigns;
using KingdomThreeIslands.Core;
using KingdomThreeIslands.Models;
using Candidate = KingdomThreeIslands.Models.FirstSlotAsyncCandidate;
using Identity = KingdomThreeIslands.Models.FiveIslandResumeIdentity.Identity;
using Policy = KingdomThreeIslands.Models.FirstSlotWritePolicy;
using Native = KingdomThreeIslands.Models.FiveIslandNativeProgress;
using Splice = KingdomThreeIslands.Models.FirstSlotSpliceVerifier;
using static Fixture;

// Only the detached five-island export is accepted. No game directory, player saves or output files.
internal static class DetachedTests
{
    private sealed record Package(int Version, Guid Round, int Pid, Identity Id, byte[] Digest, byte[] Packed);
    internal static bool Run(string name, string digest)
    {
        string stage = "input";
        try
        {
            if (!Guid.TryParseExact(name, "N", out var round) || round == Guid.Empty) return false;
            var path = Path.Combine(Path.GetTempPath(), "opencode", "ktc-menu-trial-1217", $"round-{round:N}", "world-fixture.json");
            var file = new FileInfo(path);
            for (var dir = file.Directory; dir != null; dir = dir.Parent)
                if (!dir.Exists || dir.Attributes.HasFlag(FileAttributes.ReparsePoint)) return false;
            if (file.LinkTarget != null || file.Length is <= 0 or > 2 << 20) return false;
            var bytes = File.ReadAllBytes(path);
            if (Digest(bytes) != digest) return false;
            var packet = JsonSerializer.Deserialize<Package>(bytes);
            if (packet is not { Version: 1, Pid: > 0, Digest.Length: 32,
                Id: { NativeSlot: 0, Difficulty: 2, EnvironmentId: "detached-world" } id } ||
                packet.Round != round || !FiveIslandResumeIdentity.Valid(id)) return false;
            using var gzip = new GZipStream(new MemoryStream(packet.Packed), CompressionMode.Decompress);
            var buffer = new byte[2 << 20];
            int n = 0, read;
            while (n < buffer.Length && (read = gzip.Read(buffer, n, buffer.Length - n)) > 0) n += read;
            stage = "world";
            if (n == buffer.Length || !FiveIslandWorldInventory.Valid(buffer[..n], id, packet.Digest))
                throw new InvalidDataException();
            var root = JsonNode.Parse(buffer.AsSpan(0, n))!;
            var rows = root["campaigns"]!.AsArray();
            if (rows.Count != 10) throw new InvalidDataException();
            // NewRoster creates placeholder siblings without distinct dates. Assign test keys in memory only.
            for (int i = 1; i < 10; i++) rows[i]!["realStartDateTime"] = 50000 + i;
            var first = rows[0]!;
            var land = first["currentLand"]!.GetValue<int>();
            var game = Native.Restore(new(1, 0, 0, id.Difficulty, land, 5), id,
                first["customChallengeSettingsString"]!.GetValue<string>(), packet.Digest);
            if (land != 4 || game?.VisitedCount != 5) throw new InvalidDataException();
            stage = "binding";
            var objects = first["_islands"]![land]!["objects"]!.AsArray();
            var links = JsonSerializer.Deserialize<BlockInventory.Link[]>(game.At(5).State)!;
            var refs = objects.Select(o => new BlockInventory.ObjectRef(o!["uniqueID"]!.GetValue<string>(),
                o["prefabPath"]!.GetValue<string>(), o["localPosition"]!["x"]!.GetValue<float>())).ToArray();
            if (!BlockInventory.TryBind(links, refs, out var primaries) ||
                primaries.Count(p => p.Site.Item == "core.portal") != 4) throw new InvalidDataException();
            var before = Bytes(root.ToJsonString());
            var original = first.ToJsonString();
            stage = "inventory";
            if (!FiveIslandWorldInventory.Valid(before, id, packet.Digest)) throw new InvalidDataException();
            for (int i = 0; i < game.VisitedCount; i++)
            {
                var entries = first["_islands"]![i]!["objects"]!.AsArray();
                var position = entries[0]!["localPosition"]!;
                var x = position["x"]!;
                position["x"] = x.GetValue<float>() + 1;
                if (FiveIslandWorldInventory.Valid(Bytes(root.ToJsonString()), id, packet.Digest))
                    throw new InvalidDataException();
                position["x"] = x;
            }
            if (!Bytes(root.ToJsonString()).AsSpan().SequenceEqual(before)) throw new InvalidDataException();
            // Simulate a concurrent update to a different slot and a shared field.
            rows[7]!["playTimeDays"] = 17;
            root["testShared"] = 1;
            var latest = Bytes(root.ToJsonString());
            stage = "damage";
            var gate = objects[Array.FindIndex(primaries, p => p.Site.Item == "core.portal")]!;
            var part = gate["componentData2"]!.AsArray().Single(c => c!["type"]!.GetValue<string>() == "DamageableData")!;
            var data = JsonNode.Parse(part["data"]!.GetValue<string>())!;
            var hp = data["hitPoints"]!.GetValue<float>();
            if (!(hp > 1)) throw new InvalidDataException();
            data["hitPoints"] = hp - 1;
            part["data"] = data.ToJsonString();
            var expected = Bytes(root.ToJsonString());
            root["testShared"] = 2;
            rows[7]!["playTimeDays"] = 77;
            byte[] packed;
            using (var output = new MemoryStream())
            {
                using (var zip = new GZipStream(output, CompressionLevel.Fastest, true)) zip.Write(Bytes(root.ToJsonString()));
                packed = output.ToArray();
            }
            stage = "async";
            var merged = SimulateSave(id, land, packet.Digest, packet.Digest, before, packed, latest);
            if (!merged.SequenceEqual(expected) || !FiveIslandWorldInventory.Valid(merged, id, packet.Digest) ||
                !Splice.TryReadEntry(merged, 0, 10, out var entry) ||
                Splice.ReplaceEntry(merged, 0, 10, System.Security.Cryptography.SHA256.HashData(entry), Bytes(original))
                    ?.SequenceEqual(latest) != true) throw new InvalidDataException();
            Console.WriteLine("PASS detached Unity world: five island inventories, position drift rejected on each, bound gate damage, latest siblings and shared update, exact reverse");
            return true;
        }
        catch (Exception) { Console.Error.WriteLine($"Rejected at {stage}"); return false; }
    }

    // Only the in-memory task and callback are simulated. The candidate must verify both progress digests.
    internal static byte[] SimulateSave(Identity id, int land, byte[] previous, byte[] next,
        byte[] before, byte[] packed, byte[] latest)
    {
        if (!Splice.TryReadEntry(before, 0, 10, out var original)) throw new InvalidDataException();
        var fixture = new Fixture(land + 1);
        var request = new Policy.Binding(Guid.NewGuid(), new(), new());
        var mapping = new Policy.VerifiedUiSlotMapping(1, 0, new("offline", id.EnvironmentId, Policy.EvidencePurpose.SlotMapping, request));
        var selected = new Candidate.Active(id, mapping, request, true, 4, new(18, 90, 91, fixture.Selected.Request.Save),
            Digest(original.ToArray()), Convert.ToHexString(previous), Convert.ToHexString(next));
        var candidate = new Candidate(() => selected);
        if (!candidate.Begin(selected, new(0, land, 0), before, 100) || !candidate.Enter(1, 40) || !candidate.Returned(1) ||
            !candidate.Forwarded(new(1, 40, 41, 42, 41, 42, 43, 43)) || !candidate.Dispatch(90, 91, 43, 44, packed) ||
            !candidate.Leave() || !candidate.Wrapper(41, 72)) throw new InvalidDataException();
        var merged = candidate.Finish(200, 44, TaskStatus.RanToCompletion, 72, packed, latest);
        if (merged == null || candidate.Finish(201, 44, TaskStatus.RanToCompletion, 72, packed, latest) != null)
            throw new InvalidDataException();
        return merged;
    }
}
