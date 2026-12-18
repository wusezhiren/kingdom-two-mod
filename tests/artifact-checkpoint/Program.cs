using System.Text.Json;
using System.Text.Json.Nodes;
using KingdomThreeIslands.Core;

var proof = new ArtifactEvidence(ArtifactEvidence.Observe("hammer", -14.75f, 0),
    ArtifactEvidence.Observe("staff", 18.125f, 1));
var restored = JsonSerializer.Deserialize<ArtifactEvidence>(JsonSerializer.Serialize(proof));
if (restored != proof) throw new InvalidOperationException();
var checks = 0;
void Check(bool ok)
{
    if (!ok) throw new InvalidOperationException("Unexpected artifact lookup");
    checks++;
}
Check(proof.Identify(null) == null && proof.Identify("") == null);
Check(proof.Identify("Hammer") == null);
Check(proof.Identify("hammer") == true && proof.Identify("staff") == false);
Check(proof.Matches(true, "hammer", "hammer", -14.75f, 0, "a", "", true));
Check(proof.Matches(false, "staff", "staff", 18.125f, 1, "b", null, true));
Check(!proof.Matches(false, "staff", "hammer", 18.125f, 1, "b", null, true));
Check(!proof.Matches(true, "staff", "staff", 18.125f, 1, "b", null, true));
Check(!proof.Matches(false, "staff", "staff", MathF.BitIncrement(18.125f), 1, "b", null, true));
Check(!proof.Matches(false, "staff", "staff", float.NaN, 1, "b", null, true));
Check(!proof.Matches(false, "staff", "staff", 18.125f, 0, "b", null, true));
Check(!proof.Matches(false, "staff", "staff", 18.125f, 2, "b", null, true));
Check(!proof.Matches(false, "staff", "staff", 18.125f, 1, " ", null, true));
Check(!proof.Matches(false, "staff", "staff", 18.125f, 1, "b", "c", true));
Check(!proof.Matches(false, "staff", "staff", 18.125f, 1, "b", null, false));
Console.WriteLine($"PASS {checks} artifact template lookup checks");
var table = new Dictionary<string, object>();
var template = new object();
var other = new object();
ArtifactTemplateBinding<object> Lease() => new("known", template, key => table.GetValueOrDefault(key),
    table.Add, table.Remove, ReferenceEquals);
checks = 0;
table.Add("unrelated", other);
using (var first = Lease())
{
    first.Begin();
    Check(first.Added && table["known"] == template);
    using (var nested = Lease())
    {
        nested.Begin();
        Check(!nested.Added && table.Count == 2);
    }
    Check(table["known"] == template);
    try { first.Begin(); throw new InvalidDataException(); }
    catch (InvalidOperationException) { Check(first.Added); }
}
Check(table.Count == 1 && table["unrelated"] == other);
try
{
    using var scope = Lease();
    scope.Begin();
    throw new IOException();
}
catch (IOException) { Check(table.Count == 1); }
table.Add("known", other);
try { using var scope = Lease(); scope.Begin(); throw new InvalidOperationException(); }
catch (InvalidDataException) { Check(table["known"] == other); }
table.Remove("known");
var replaced = Lease();
replaced.Begin();
table["known"] = other;
try { replaced.Dispose(); throw new InvalidOperationException(); }
catch (InvalidDataException) { Check(table["known"] == other); }
replaced.Dispose();
Check(table["known"] == other && table["unrelated"] == other);
Console.WriteLine($"PASS {checks} scoped artifact template binding checks");
var rejected = 0;
void Test(Action<JsonObject, JsonArray, JsonArray>? edit = null)
{
    var states = Enumerable.Range(0, 13).Select(i => new { lockState = i == 9 ? 1 : 0 }).ToArray();
    var objects = new object[] {
        new { mode = 0, uniqueID = "a", prefabPath = "hammer", localPosition = new { x = -14.75f },
            componentData2 = new[] { new { type = "ThorPuzzleSaveData", data = "{\"state\":0}" } } },
        new { mode = 0, uniqueID = "b", prefabPath = "staff", localPosition = new { x = 18.125f },
            parentObject = new { linkedObjectID = "" }, componentData2 = Array.Empty<object>() },
        new { uniqueID = "c", prefabPath = "other" }
    };
    var row = JsonSerializer.SerializeToNode(new { itemOfPowerStatuses = states, _islands = new[] {
        new { land = 0, objects } } })!.AsObject();
    edit?.Invoke(row, row["_islands"]![0]!["objects"]!.AsArray(), row["itemOfPowerStatuses"]!.AsArray());
    try { restored.Validate(JsonSerializer.SerializeToElement(row)); }
    catch (Exception e) when (edit != null && e is InvalidDataException or KeyNotFoundException or InvalidOperationException)
    {
        rejected++;
        return;
    }
    if (edit != null) throw new InvalidOperationException("Invalid synthetic pair was accepted");
}
Test();
Test((_, entries, _) => entries.RemoveAt(0));
Test((_, entries, _) => entries.RemoveAt(1));
Test((_, entries, _) => entries.Add(entries[0]!.DeepClone()));
Test((_, entries, _) => entries[2]!["uniqueID"] = "a");
Test((_, entries, _) => entries[0]!["prefabPath"] = "other");
Test((_, entries, _) => entries[0]!["uniqueID"] = "");
Test((_, entries, _) => entries[0]!["mode"] = 1);
Test((_, entries, _) => entries[1]!["parentObject"]!["linkedObjectID"] = "c");
Test((_, entries, _) => entries[1]!["localPosition"]!["x"] = 18.126f);
Test((_, entries, _) => entries[0]!["componentData2"]![0]!["data"] = "{\"state\":2}");
Test((_, entries, _) => entries[0]!["componentData2"]![0]!["data"] = "{\"state\":2,\"state\":0}");
Test((_, _, statuses) => statuses[1]!["lockState"] = 2);
Test((_, _, statuses) => statuses[9]!["lockState"] = 2);
Test((row, _, _) => row["_islands"]![0]!["land"] = 1);
Console.WriteLine($"PASS synthetic artifact receipt round trip and {rejected} rejection cases");

var raProof = proof with
{
    Ra = ArtifactEvidence.Observe(ArtifactEvidence.SitePath, 18.125f, 1),
    RaCargo = new(ArtifactEvidence.Observe(ArtifactEvidence.MirrorPath, -30f, 0),
        ArtifactEvidence.Observe(ArtifactEvidence.MirrorPath, 30f, 0),
        ArtifactEvidence.Observe(ArtifactEvidence.StatuePath, 42f, 0))
};
Check(raProof.Intact() && !proof.Intact());
Check(raProof.FindCargo(ArtifactEvidence.MirrorPath, -30) == raProof.RaCargo.Left);
Check(raProof.FindCargo(ArtifactEvidence.MirrorPath, 30) == raProof.RaCargo.Right);
Check(raProof.FindCargo(ArtifactEvidence.StatuePath, 30) == null);
Check(JsonSerializer.Deserialize<ArtifactEvidence>(JsonSerializer.Serialize(raProof)) == raProof);
var pieces = new JsonArray();
foreach (var (path, x) in new (string, float)[] { ("hammer", -14.75f), (ArtifactEvidence.SitePath, 18.125f),
    (ArtifactEvidence.MirrorPath, 30), (ArtifactEvidence.StatuePath, 42), (ArtifactEvidence.MirrorPath, -30) })
    pieces.Add(JsonSerializer.SerializeToNode(new { mode = 0, uniqueID = "key" + pieces.Count,
        prefabPath = path, localPosition = new { x }, componentData2 = Array.Empty<object>() }));
var fixture = JsonSerializer.SerializeToNode(new {
    itemOfPowerStatuses = Enumerable.Range(0, 10).Select(i => new { lockState = i == 9 ? 1 : 0 }),
    _islands = new[] { new { land = 0, objects = pieces } }
})!;
ArtifactEvidence.ValidateReceipt(raProof, JsonSerializer.SerializeToElement(fixture));
int badCargo = 0;
foreach (var mutate in new Action<JsonArray>[] {
    a => a.RemoveAt(2), a => a.Add(a[4]!.DeepClone()), a => a[2]!["uniqueID"] = "key4",
    a => a[3]!["mode"] = 1, a => a[2]!["localPosition"]!["x"] = 31,
    a => a[2]!["parentObject"] = new JsonObject { ["linkedObjectID"] = "key1" },
    a => a[2]!["prefabPath"] = ArtifactEvidence.StatuePath,
    a => a[4]!["localPosition"]!["x"] = 30,
    a => a.Add(new JsonObject { ["prefabPath"] = "Prefabs/Buildings and Interactive/egypt/Quests/Quest_Egypt_Reward_StaffOfRa" })
})
{
    var copy = fixture.DeepClone();
    mutate(copy["_islands"]![0]!["objects"]!.AsArray());
    try { ArtifactEvidence.ValidateReceipt(raProof, JsonSerializer.SerializeToElement(copy)); }
    catch (InvalidDataException) { badCargo++; continue; }
    throw new InvalidOperationException("Invalid cargo accepted");
}
Console.WriteLine($"PASS FreeRa static receipt and {badCargo} invalid cargo cases");
