using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using KingdomThreeIslands.Models;
using Source = KingdomThreeIslands.Models.FirstSlotSaveResultSource;
using Splice = KingdomThreeIslands.Models.FirstSlotSpliceVerifier;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;
using static Fixture;

if (args.Length != 0)
{
    bool ok = args switch
    {
        ["--detached", var round, var digest] => DetachedTests.Run(round, digest),
        ["--creation", var round, var digest] => CreationTests.Run(round, digest),
        _ => false
    };
    if (!ok)
    {
        Console.Error.WriteLine("Isolated readback check failed");
        Environment.ExitCode = 1;
    }
    return;
}

InventoryTests.Run();
int checks = 0;
void Check(bool ok, string label)
{
    if (!ok) throw new InvalidOperationException(label);
    checks++;
}
void Reject(string label, Action<Fixture> mutate)
{
    var test = new Fixture();
    mutate(test);
    Check(test.Run() == null, label);
    Check(test.Finish() == null, "rejected result cannot be replayed");
}

int replacements = 0;
foreach (int second in new[] { 2, 3 })
foreach (int island in new[] { 1, second, 5 - second, 4, 5 })
foreach (bool progress in new[] { false, true })
for (int d = 0; d < 5; d++)
{
    var test = new Fixture(island, d, progress, second);
    Check(FirstSlotAutosave.ValidDonor(Bytes(test.Before), Bytes(test.Output), test.Id, island - 1,
        test.Selected.FirstDigest, Convert.FromHexString(test.Selected.PreviousProgress),
        Convert.FromHexString(test.Selected.CurrentProgress)), "standalone donor validation");
    var merged = test.Run();
    Check(merged != null && merged.SequenceEqual(Bytes(test.Expected)), "exact replacement within latest document");
    var original = SHA256.HashData(Bytes(test.OriginalEntry));
    var saved = SHA256.HashData(Bytes(test.NewEntry));
    Check(!Splice.Verify(Bytes(test.Latest), Bytes(test.Output), 0, 10, original, saved), "reject whole native output");
    Check(Splice.Verify(Bytes(test.Latest), merged, 0, 10, original, saved) &&
        Splice.Verify(merged, Bytes(test.Latest), 0, 10, saved, original) &&
        Splice.ReplaceEntry(merged, 0, 10, saved, Bytes(test.OriginalEntry))!.SequenceEqual(Bytes(test.Latest)), "exact reverse");
    Check(test.Finish() == null && test.Run() == null, "consume operation once");
    replacements++;
}

Reject("wrong operation", f => f.Job = f.Job with { Call = f.Job.Call with { OperationId = Guid.NewGuid() } });
Reject("wrong root", f => f.Job = f.Job with { Call = f.Job.Call with { Global = 42 } });
Reject("wrong agent", f => f.Job = f.Job with { Agent = 42 });
Reject("callback only", f => f.ResultSource = Source.GameCallback);
Reject("failed task", f => f.Status = TaskStatus.Faulted);
Reject("ambiguous flags", f => f.Flags = 0x288);
Reject("missing payload binding", f => f.Frozen = []);
Reject("wrong payload binding", f => f.Frozen = SHA256.HashData(Bytes(f.Before)));
Reject("no current context", f => f.Current = null);
Reject("missing mapping", f => f.Current = f.Selected = f.Selected with { Request = f.Selected.Request with
    { Panel = f.Selected.Request.Panel with { Mapping = null } } });
Reject("wrong environment", f => f.Current = f.Selected = f.Selected with { Campaign = f.Id with { EnvironmentId = "elsewhere" } });
Reject("wrong generation", f => f.Current = f.Selected = f.Selected with { Campaign = f.Id with { Generation = Guid.NewGuid() } });
Reject("wrong binding", f => f.Current = f.Selected with { Request = f.Selected.Request with
    { Panel = f.Selected.Request.Panel with { SelectionRevision = 401 } } });
Reject("network", f => f.Current = f.Selected = f.Selected with { Request = f.Selected.Request with { OrdinaryLocal = false } });
Reject("wrong land", f => f.Current = f.Selected = f.Selected with { Request = f.Selected.Request with
    { Save = f.Selected.Request.Save with { Land = 1 } } });
Reject("wrong create operation", f => f.Current = f.Selected = f.Selected with { Campaign = f.Id with { OperationId = f.Job.Call.OperationId } });
Reject("wrong old entry", f => f.Current = f.Selected = f.Selected with { FirstDigest = Digest(Bytes(f.NewEntry)) });
Reject("wrong old progress", f => f.Current = f.Selected = f.Selected with { PreviousProgress = Digest(Bytes("stale")) });
Reject("wrong expected progress", f => f.Current = f.Selected = f.Selected with { CurrentProgress = Digest(Bytes("stale")) });
Reject("bad digest", f => f.Current = f.Selected = f.Selected with { FirstDigest = new string('X', 64) });

var f = new Fixture();
f.Start();
f.Adapter.Invalidate();
f.Complete();
Check(f.Finish() == null, "menu switch away and back");
f = new();
f.Start();
f.Job = f.Job with { Task = 778 };
f.Complete();
Check(f.Finish() == null, "crossed tasks");
f = new();
f.Start();
f.Complete();
f.Complete();
Check(f.Finish() == null, "duplicate completion");
f = new();
f.Begin();
f.Adapter.SaveEntered(f.Job.Call);
f.Adapter.SaveReturned(f.Job.Call);
f.Dispatch();
f.Complete();
Check(f.Finish() == null, "dispatch after return must not bypass strict trace");
f = new();
f.Start();
f.Before += " ";
f.Complete();
Check(f.Finish() == null, "input changed after begin");
f = new();
f.Start();
f.Output += " ";
f.Complete();
Check(f.Finish() == null, "output changed after dispatch");
f = new();
f.Start();
f.Complete();
f.Current = f.Selected with { Campaign = f.Id with { Generation = Guid.NewGuid() } };
Check(f.Finish() == null, "different generation at finish");
f = new();
f.Start();
f.Complete();
int reads = 0;
f.DuringRead = () => { if (++reads == 2) f.Adapter.Invalidate(); };
Check(f.Finish() == null && reads == 2, "invalidation during final recheck");
f = new();
f.Start();
f.Complete();
reads = 0;
f.DuringRead = () => { if (++reads == 2) f.Complete(); };
Check(f.Finish() == null && reads == 2, "duplicate callback during final recheck");
f = new();
f.Start();
Task.Run(() => f.Complete()).GetAwaiter().GetResult();
Check(f.Finish()?.SequenceEqual(Bytes(f.Expected)) == true, "task and callback on worker");
f = new();
f.Start();
f.Complete();
reads = 0;
f.DuringRead = () => { if (++reads == 2) throw new InvalidOperationException(); };
Check(f.Finish() == null && reads == 2, "failed final recheck");

foreach (int count in new[] { 9, 11 })
{
    Reject("wrong original count", x => x.Before = Global(x.OriginalEntry, "before", count));
    Reject("wrong donor count", x => x.Output = Global(x.NewEntry, "output", count));
    Reject("wrong latest count", x => x.Latest = Global(x.OriginalEntry, "latest", count));
}
foreach (var (key, invalid) in new[]
{
    ("\"_currentCampaign\":0", "\"_currentCampaign\":1"),
    ("\"_currentChallenge\":0", "\"_currentChallenge\":2"),
    ("\"_currentCampaign\":0", "\"_currentCampaign\":0,\"currentCampaign\":0"),
    ("\"challengeId\":0,", "\"challengeId\":0,\"challengeId\":0,"),
    ("9001", "9000")
})
{
    Reject("wrong donor selection or identity", x => x.Output = x.Output.Replace(key, invalid));
    Reject("wrong latest selection or identity", x => x.Latest = x.Latest.Replace(key, invalid));
    Reject("wrong source selection or identity", x => x.Before = x.Before.Replace(key, invalid));
}
foreach (var (key, invalid) in new[]
{
    ("\"challengeId\":0", "\"challengeId\":1"), ("\"currentLand\":0", "\"currentLand\":3"),
    ("\"difficultyLevel\":2", "\"difficultyLevel\":4"), ("\"maxIslands\":5", "\"maxIslands\":4"),
    ("\"playTimeDays\":51", "\"playTimeDays\":40"), ("\"playTimeDays\":7", "\"playTimeDays\":2"),
    ("\"savedWithRevisions\":[35]", "\"savedWithRevisions\":[]"), ("\"saved\"", "\"\""),
    ("\"visitedIslands\":[0]", "\"visitedIslands\":[0,1]"), ("9000", "8000"), ("KTI5/2/", "unknown/")
})
{
    Reject("untrusted or incomplete donor", x => x.Output = Global(x.NewEntry.Replace(key, invalid), "output"));
}
Reject("other campaign marker", x =>
{
    var other = x.Id with { Generation = Guid.NewGuid() };
    x.Output = Global(Entry(x.Voyage, other, "saved"), "output");
    x.Current = x.Selected = x.Selected with { CurrentProgress = Digest(FiveIslandProgressDocument.Encode(other, x.Voyage)) };
});
Reject("other sibling identity in donor", x => x.Output = x.Output.Replace("9005", "9876"));
Reject("latest first entry drift", x => x.Latest = x.Latest.Replace("original", "other"));
Reject("latest first entry formatting drift", x => x.Latest = x.Latest.Replace("\"original\"", " \"original\""));
Reject("same world, time only", x => x.Output = Global(x.OriginalEntry.Replace("Days\":7", "Days\":8"), "output"));
Reject("same world, formatting only", x => x.Output = JsonSerializer.Serialize(JsonDocument.Parse(x.Before).RootElement,
    new JsonSerializerOptions { WriteIndented = true }));
f = new(3);
f.Output = Global(f.OriginalEntry.Replace("away", "other"), "output");
Check(f.Run() == null, "other island changed alone");
f = new(5);
f.Output = Global(f.NewEntry.Replace("away", "other"), "output");
Check(f.Run() == null, "current island and another visited island changed together");

void RejectIslandChange(int current, string label, Action<JsonArray> change)
{
    var test = new Fixture(current);
    var row = JsonNode.Parse(test.NewEntry)!.AsObject();
    change(row["_islands"]!.AsArray());
    test.Output = Global(row.ToJsonString(), "output");
    Check(!FirstSlotAutosave.ValidDonor(Bytes(test.Before), Bytes(test.Output), test.Id, current - 1,
        test.Selected.FirstDigest, Convert.FromHexString(test.Selected.PreviousProgress),
        Convert.FromHexString(test.Selected.CurrentProgress)), "standalone rejection of " + label);
    Check(test.Run() == null, label);
}
for (int i = 0; i < 4; i++)
{
    RejectIslandChange(5, "another island's world changed", a => a[i]!["objects"]![0]!["componentData2"]![0]!["data"] = "foreign");
    RejectIslandChange(5, "another island's clock changed", a => a[i]!["playTimeDays"] = 9);
    RejectIslandChange(5, "another island's revisions changed", a => a[i]!["savedWithRevisions"]![0] = 36);
    RejectIslandChange(5, "unknown property added to another island", a => a[i]!["extra"] = true);
    RejectIslandChange(5, "another visited island removed", a => a[i] = null);
}
RejectIslandChange(3, "unvisited island removed from array", a => a.RemoveAt(4));
RejectIslandChange(3, "unvisited island filled with world objects", a => a[1] = JsonNode.Parse(a[2]!.ToJsonString()));
RejectIslandChange(3, "unvisited null replaced by Unity default", a => a[1] = JsonSerializer.SerializeToNode(new
{
    land = 0, playTimeDays = 0, lastPlayedTimeDays = 0, _islandTimePlayed = 0, biome = 0, lastPlayedReign = -1,
    repopGrassHack = false, _levelEdges = new { min = 0, max = 0 }, savedWithRevisions = Array.Empty<int>(), objects = Array.Empty<object>()
}));
RejectIslandChange(4, "current biome changed", a => a[3]!["biome"] = 6);
RejectIslandChange(4, "current biome removed", a => a[3]!.AsObject().Remove("biome"));
Reject("campaign biome changed", x => x.Output = Global(x.NewEntry.Replace("\"biomeIndex\":2", "\"biomeIndex\":6"), "output"));
Reject("campaign reign changed", x => x.Output = Global(x.NewEntry.Replace("\"reign\":4", "\"reign\":5"), "output"));

// 使用合法编码及匹配的新进度摘要，避免用格式错误掩盖跨岛变动。
void ChangeProgress(Fixture test, V voyage, FiveIslandResumeIdentity.Identity identity)
{
    test.Output = Global(Entry(voyage, identity, "saved"), "output");
    test.Current = test.Selected = test.Selected with { CurrentProgress = Digest(FiveIslandProgressDocument.Encode(identity, voyage)) };
}
foreach (int index in new[] { 0, 1, 3, 4 })
{
    f = new(3);
    var data = f.Voyage.Capture();
    data.Islands[index] = data.Islands[index] with { State = "foreign progress" };
    ChangeProgress(f, V.Restore(f.Id.Owner, data), f.Id);
    Check(f.Run() == null, "progress-only change to a visited or unvisited island");
}
f = new(5);
var reordered = f.Voyage.Capture();
reordered.Islands[1] = reordered.Islands[1] with { FirstVisit = 3 };
reordered.Islands[2] = reordered.Islands[2] with { FirstVisit = 2 };
ChangeProgress(f, V.Restore(f.Id.Owner, reordered), f.Id);
Check(f.Run() == null, "order of prior island visits changed");
f = new(1);
ChangeProgress(f, f.Voyage.Sail(f.Id.Owner, 1, 3, true, V.Outcome.Arrived)
    .Sail(f.Id.Owner, 3, 1, true, V.Outcome.Arrived), f.Id);
Check(f.Run() == null, "same current land after an unobserved trip");
foreach (string field in new[] { "run", "seed", "environment", "generation", "operation", "backup", "difficulty" })
{
    f = new(5);
    var id = f.Id;
    var other = field switch
    {
        "run" => id with { Owner = id.Owner with { RunId = Guid.NewGuid() } },
        "seed" => id with { Owner = id.Owner with { Seed = id.Owner.Seed + 1 } },
        "environment" => id with { EnvironmentId = "another" },
        "generation" => id with { Generation = Guid.NewGuid() },
        "operation" => id with { OperationId = Guid.NewGuid() },
        "backup" => id with { BackupId = Guid.NewGuid() },
        "difficulty" => id with { Difficulty = 1 },
        _ => throw new InvalidOperationException()
    };
    ChangeProgress(f, V.Restore(other.Owner, f.Voyage.Capture() with { Owner = other.Owner }), other);
    Check(f.Run() == null, "foreign campaign identity " + field);
}
Console.WriteLine($"PASS: {checks} strict autosave checks, {replacements} same-island replacements, replay rejection and exact reverse");
AsyncTests.Run();
