using System.Text.Json;
using Proof = KingdomThreeIslands.Core.ArtifactEvidence;
using Evidence = KingdomThreeIslands.Core.ThorPuzzleEvidence;
using Pillar = KingdomThreeIslands.Core.ThorPuzzleEvidence.Pillar;

int checks = 0;
void Require(bool accepted, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
{
    if (!accepted) throw new InvalidOperationException($"Synthetic puzzle check failed at line {line}");
    checks++;
}
void Refuse(Action invalid)
{
    try { invalid(); }
    catch (InvalidDataException) { checks++; return; }
    throw new InvalidOperationException($"Unexpected acceptance at check {checks + 1}");
}
static string Native(int state, params int[] signs) => JsonSerializer.Serialize(new
{
    pillarsData = signs.Select(CurrentSignIndex => new { CurrentSignIndex }),
    state
});
static JsonElement Parts(params string[] data) => JsonSerializer.SerializeToElement(
    data.Select(value => new { type = "ThorPuzzleSaveData", data = value }));

foreach (var state in new[] { 0, 1 })
{
    var saved = Native(state, 1, 3, 1);
    var read = Evidence.FromComponents(Parts(saved))!;
    Require(read.State == state && read.HasPillars && read.Signs.SequenceEqual(new[] { 1, 3, 1 }));
    Pillar[] seen = [new(3, 4), new(1, 3), new(1, 2)];
    Require(read.Matches(state, [1, 3, 1], seen));
    Require(!read.Matches(2, [1, 3, 1], seen));
    Require(!read.Matches(1 - state, [1, 3, 1], seen));
    Require(!read.Matches(state, [3, 1, 1], seen));
    Require(!read.Matches(state, [1, 3], seen));
    Require(!read.Matches(state, [1, 3, 1], seen.AsSpan(1)));
    Require(!read.Matches(state, [1, 3, 1], [new(1, 2), new(3, 3), new(1, 2)]));
    Require(!read.Matches(state, [1, 3, 1], [new(1, 2), new(3, 4), new(3, 4)]));
    Require(!read.Matches(state, [1, 3, 1], [new(1, 2), new(3, 4), new(-1, 2)]));
    var legacy = Evidence.Read(Native(state, 1, 3, 1), true);
    Require(legacy.Matches(state, read.Signs, seen));
}
// Generated shapes are test inputs only. The game supplies its own counts.
var random = new Random(12018);
for (int count = 1; count <= 80; count++)
{
    var scene = Enumerable.Range(0, count).Select(_ => random.Next(1, 97))
        .Select(size => new Pillar(random.Next(size), size)).ToArray();
    var signs = scene.Select(p => p.Index).ToArray();
    var evidence = Evidence.Read(Native(0, signs));
    Array.Reverse(scene);
    Require(evidence.Matches(0, signs, scene));
    var i = random.Next(count);
    scene[i] = scene[i] with { StateCount = scene[i].Index };
    Require(!evidence.Matches(0, signs, scene));
}
var old = Evidence.FromComponents(Parts("""{"state":1}"""), true)!;
Require(old.State == 1 && !old.HasPillars && !old.Matches(1, [], []));
Require(Evidence.FromComponents(Parts(), true) == null);
Refuse(() => Evidence.Read("""{"state":0}"""));
Refuse(() => Evidence.FromComponents(Parts()));
Refuse(() => Evidence.FromComponents(Parts(Native(0, 0), Native(0, 0)), true));
Refuse(() => Evidence.FromComponents(JsonSerializer.SerializeToElement(new { })));
Refuse(() => Evidence.FromComponents(JsonSerializer.SerializeToElement(new[] { new { type = "ThorPuzzleSaveData", data = 0 } })));
foreach (var bad in new[]
{
    "", "null", "[0]", "{", "{}", Native(2, 0), Native(-1, 0), Native(3, 0), Native(0, -1),
    """{"State":0}""", """{"state":"0"}""", """{"state":0.0}""", """{"state":1,"state":0}""",
    """{"state":0,"pillarsData":[]}""", """{"state":0,"pillarsData":null}""",
    """{"state":0,"pillarsData":[null]}""", """{"state":0,"pillarsData":[{}]}""",
    """{"state":0,"pillarsData":[{"currentSignIndex":0}]}""",
    """{"state":0,"pillarsData":[{"CurrentSignIndex":0,"CurrentSignIndex":1}]}""",
    """{"state":0,"pillarsData":[{"CurrentSignIndex":"0"}]}""",
    """{"state":0,"pillarsData":[{"CurrentSignIndex":2147483648}]}""",
    """{"state":0,"pillarsData":[{"CurrentSignIndex":0,"other":1}]}""",
    """{"state":0,"pillarsData":[{"CurrentSignIndex":0}],"pillarsData":[{"CurrentSignIndex":0}]}""",
    """{"state":0,"unknown":0}"""
})
{
    Refuse(() => Evidence.Read(bad));
    Refuse(() => Evidence.Read(bad, true));
}
var initial = new Proof(Proof.Observe("hammer", -12, 0), Proof.Observe("staff", 12, 1));
Require(Proof.OwnerCanBeRecorded(1, 0, 0) && Proof.OwnerCanBeRecorded(1, 1, 0));
Require(Proof.OwnerCanBeRecorded(2, 0, 0) && Proof.OwnerCanBeRecorded(2, 0, 1));
Require(!Proof.OwnerCanBeRecorded(1, 9, 0) && !Proof.OwnerCanBeRecorded(1, 0, 1));
Require(!Proof.OwnerCanBeRecorded(2, 0, 9) && !Proof.OwnerCanBeRecorded(2, 1, 0));
Require(!Proof.OwnerCanBeRecorded(1, 0, 9) && !Proof.OwnerCanBeRecorded(2, 9, 0));
Require(Proof.OwnerRecorded(1, 1, 0) && Proof.OwnerRecorded(2, 0, 1));
Require(!Proof.OwnerRecorded(1, 0, 0) && !Proof.OwnerRecorded(2, 1, 0));
Require(!JsonSerializer.Serialize(initial).Contains("ThorPlayer", StringComparison.Ordinal));
var solved = Evidence.Live(1, [1, 2, 0]);
var taken = Evidence.Read(Native(2, 1, 2, 0), claimed: true);
Require(taken.Matches(2, solved.Signs, [new(1, 3), new(2, 3), new(0, 3)]));
Require(taken.Follows(solved) && taken.Follows(taken) && !solved.Follows(taken));
Require(!Evidence.Live(2, [2, 1, 0]).Follows(taken));
Require(!Evidence.Live(0, [1, 2, 0]).Follows(solved));
Refuse(() => Evidence.FromComponents(Parts(), true, true));
Refuse(() => Evidence.FromComponents(Parts("""{"state":2}"""), true, true));
Refuse(() => Evidence.Read(Native(1, 1, 2, 0), claimed: true));
Refuse(() => Evidence.Read(Native(2, 1, -1, 0), claimed: true));
Refuse(() => initial.Claim(0, solved, taken, 2, 1, 0));
Refuse(() => initial.Claim(1, solved, taken, 0, 1, 0));
Refuse(() => initial.Claim(1, solved, taken, 2, 0, 1));
Refuse(() => initial.Claim(2, solved, taken, 2, 1, 1));
Refuse(() => initial.Claim(1, Evidence.Live(0, [1, 2, 0]), taken, 2, 1, 0));
Refuse(() => initial.Claim(1, solved, Evidence.Live(2, [1, 0, 2]), 2, 1, 0));
static JsonElement Campaign(int p1, int p2, string? puzzle, int hammerLock = 2, int staffLock = 1,
    bool duplicate = false)
{
    var items = Enumerable.Range(0, 13).Select(i =>
        new { lockState = i == 1 ? hammerLock : i == 9 ? staffLock : 0 });
    var objects = new object[] {
        new { uniqueID = "h", mode = 0, prefabPath = "hammer", localPosition = new { x = -12f },
            componentData2 = puzzle == null ? Parts() : Parts(puzzle) },
        new { uniqueID = "s", mode = 0, prefabPath = "staff", localPosition = new { x = 12f },
            componentData2 = Parts() },
        new { uniqueID = "x", componentData2 = duplicate ? Parts(Native(2, 1, 2, 0)) : Parts() }
    };
    return JsonSerializer.SerializeToElement(new {
        player1Appearance = new { rulerItem = p1 }, player2Appearance = new { rulerItem = p2 },
        itemOfPowerStatuses = items, _islands = new[] { new { land = 0, objects } }
    });
}
var savedTaken = Native(2, 1, 2, 0);
var savedSolved = Native(1, 1, 2, 0);
Require(Proof.ValidateReceipt(initial, Campaign(0, 0, savedSolved, 0))?.State == 1);
Require(Proof.ValidateReceipt(null, Campaign(0, 0, null, 1)) == null);
Refuse(() => Proof.ValidateReceipt(null, Campaign(0, 0, savedTaken, 0)));
Refuse(() => Proof.ValidateReceipt(null, Campaign(0, 0, savedSolved)));
Refuse(() => Proof.ValidateReceipt(null, Campaign(1, 0, null, 1)));
Refuse(() => initial.Validate(Campaign(1, 0, savedSolved, 0)));
Refuse(() => initial.Validate(Campaign(0, 0, savedTaken, 0)));
Refuse(() => initial.Validate(Campaign(0, 0, savedSolved, 0, duplicate: true)));
Refuse(() => Proof.ValidateReceipt(null, Campaign(0, 0, savedSolved, 0, duplicate: true)));
foreach (int player in new[] { 1, 2 })
{
    int one = player == 1 ? 1 : 0;
    int two = 1 - one;
    var claimed = initial.Claim(player, solved, taken, 2, one, two);
    var restored = JsonSerializer.Deserialize<Proof>(JsonSerializer.Serialize(claimed))!;
    Require(restored == claimed && restored.ThorPlayer == player && restored.Ra == initial.Ra &&
        restored.Thor == (initial.Thor with { Lock = 2 }) && initial.Thor.Lock == 0);
    Require(restored.Matches(true, "hammer", "hammer", -12, 2, "h", "", true));
    Require(!initial.Matches(true, "hammer", "hammer", -12, 2, "h", "", true));
    Require(!restored.Matches(false, "staff", "staff", 12, 2, "s", "", true));
    Require(Proof.ValidateReceipt(restored, Campaign(one, two, savedTaken))?.SamePuzzle(taken) == true);
    Refuse(() => restored.Claim(player, solved, taken, 2, one, two));
    Refuse(() => restored.Validate(Campaign(two, one, savedTaken)));
    Refuse(() => restored.Validate(Campaign(one, two, null)));
    Refuse(() => restored.Validate(Campaign(one, two, savedTaken, 1)));
    Refuse(() => restored.Validate(Campaign(one, two, savedTaken, 2, 2)));
    Refuse(() => restored.Validate(Campaign(one, two, savedTaken, duplicate: true)));
    Refuse(() => restored.Validate(Campaign(one, two, savedSolved)));
    Refuse(() => restored.Validate(Campaign(one, two, """{"state":2}""")));
    Refuse(() => (restored with { ThorPlayer = null }).Validate(Campaign(one, two, savedTaken)));
    Refuse(() => (restored with { ThorPlayer = 3 }).Validate(Campaign(one, two, savedTaken)));
}
Console.WriteLine($"PASS {checks} synthetic Thor checks, ordered signs, legacy records, claim and restore");
