using KingdomThreeIslands.Adapters;
using KingdomThreeIslands.Core;
using UnityEngine;
using B = KingdomThreeIslands.Campaigns.PlacementPlanner;
using Object = UnityEngine.Object;

var level = new Level();
var kingdom = Managers._Inst.kingdom;
var fire = kingdom._campfire;
var castle = kingdom._castle_k__BackingField;
kingdom._campfireWorldPosition = 100;
fire.transform.position = castle.transform.position = new(100);
castle.gameObject.activeInHierarchy = false;
var tower = new Tower { level = 1 };
tower.transform.position = new(180);
tower.Bodies.Add(new() { bounds = (new(160), new(186), new(26)) });
tower.Bodies.Add(new() { bounds = (new(110), new(250), new(140)) });
tower.Bodies.Add(new() { bounds = (new(145), new(185), new(40)), isTrigger = true });
tower.Bodies.Add(new() { bounds = (new(170), new(200), new(30)), enabled = false });
tower.Bodies.Add(level._groundCollider);
var wall = new Wall { level = 0 };
var foreign = new Cabin();
foreign.gameObject.scene = new(4);
var tree = new ForestItem();
tree.transform.position = new(-80);
Object.All.AddRange([fire, castle, tower, wall, foreign, tree]);

ActiveIslandSurvey.Survey Read() => ActiveIslandSurvey.Read(level, level.Sample, level.Local);
static void Check(bool pass, string label)
{
    if (!pass) throw new Exception(label);
}
void Expect(string prefix, LevelWindow.Sample? sample = null, B.Span? edges = null)
{
    var notes = new List<string>();
    ProfileIslandPlan.Check(level, sample ?? level.Sample, edges ?? level.Local, notes.Add);
    bool fits = prefix.StartsWith("survey PASS", StringComparison.Ordinal);
    bool shortfall = prefix.StartsWith("survey blocked stage=capacity", StringComparison.Ordinal);
    Check(notes.Count == (fits ? 2 : shortfall ? 3 : 1) && notes[0].StartsWith(prefix, StringComparison.Ordinal) &&
        notes.All(n => n.EndsWith("readOnly=true", StringComparison.Ordinal)), string.Join(" ", notes));
    if (fits) Check(notes[1] == "start layout PASS attempts=1 originalBounds=true planned=10 rebuilt=10 readOnly=true", "original bounds");
    if (shortfall) Check(notes[1].StartsWith("start layout unavailable attempts=64 originalBounds=true extraLeft=", StringComparison.Ordinal) &&
        notes[2] == "start layout PASS attempts=64 originalBounds=false planned=10 rebuilt=10 readOnly=true", "advice only");
}

var before = Read();
Check(before.Center == 10 && before.Anchor == fire.GetInstanceID() && before.Obstacles.Length == 3 &&
    before.Obstacles.Single(o => o.Id == tower.GetInstanceID()).Local == new B.Span(40, 53) &&
    before.Obstacles.Any(o => o.Id == tree.GetInstanceID()), "centering, scene, construction state, physical footprint");
Check(before.Describe(new(39, 50)) == "window=29.00..40.00 count=1 types=[Tower=1] first=[Tower@30.00..43.00]",
    "show only obstacle types and distances from camp");
Check(before.Describe(new(38, 39.5f)).Contains("count=0") && before.Describe(new(38, 39.51f)).Contains("count=1"),
    "diagnostic includes exact planner padding");
var background = new ForestItem();
background.transform.position = new(-45);
var metadata = new ScatteredObject();
background.Attached.Add(metadata);
Object.All.Add(background);
Check(!before.SameAs(Read()), "unknown forest layer");
background.Attached.Add(new Parallax2DChild());
Check(!before.SameAs(Read()), "missing layer data");
foreach (var layer in Enum.GetValues<ContentLayers>())
{
    metadata.data = new(layer);
    Check(before.SameAs(Read()) == (layer != ContentLayers.GameLayer), "foreground and background separation");
}
metadata.data = new(ContentLayers.BackgroundNearLayer);
background.controlsForestSize = true;
Check(!before.SameAs(Read()), "forest boundary");
background.controlsForestSize = false;
var payable = new Payable();
payable.gameObject.activeInHierarchy = false;
background.Attached.Add(payable);
Check(!before.SameAs(Read()), "inactive payable remains protected");
background.Attached.Remove(payable);
background.Bodies.Add(new() { isTrigger = true });
Check(!before.SameAs(Read()), "trigger remains protected");
background.Bodies.Clear();
background.Attached.RemoveAll(c => c is Parallax2DChild);
Check(!before.SameAs(Read()), "unchecked background");
Object.All.Remove(background);

// A 44-unit reserve can contain several light shafts without any actual ground object.
// Use the fixture's nontrivial origin and scale, and recheck with a late tree.
var opening = new B.Span(74, 118);
var shafts = Enumerable.Range(0, 6).Select(i => {
    var shaft = new ForestItem();
    shaft.transform.position = new(level.Sample.Origin + (77 + i * 7) * level.Sample.Scale);
    shaft.Attached.AddRange([new Parallax2DChild(), new ScatteredObject
        { data = new(ContentLayers.BackgroundNearLayer) }]);
    return shaft;
}).ToArray();
Object.All.AddRange(shafts);
Check(before.SameAs(Read()) && Read().Describe(opening).Contains("count=0"), "clear despite parallax");
var lateTree = new ForestItem { controlsForestSize = true };
lateTree.transform.position = shafts[2].transform.position;
Object.All.Add(lateTree);
Check(Read().Describe(opening) ==
    "window=64.00..108.00 count=1 types=[ForestEdge=1] first=[ForestEdge@80.40..81.60]",
    "late tree still obstructs the opening");
Object.All.Remove(lateTree);
foreach (var shaft in shafts) Object.All.Remove(shaft);
Object.All.Reverse();
Check(before.SameAs(Read()), "enumeration order");
const string pass = "survey PASS island=1 measured=10 planned=10 rebuilt=10";
const string blocked = "survey blocked stage=capture";
Expect(pass);
Check(before.SameAs(Read()), "no displacement");
Expect(blocked, level.Sample with { Ground = 9 });
Expect(blocked, edges: new(-200, 210));
LevelBlockReader.DuringRead = () => tree.transform.position = new(-81);
Expect("survey blocked stage=stability");
LevelBlockReader.DuringRead = null;
LevelBlockReader.Width = 0;
Expect("survey blocked stage=templates");
LevelBlockReader.Width = 56;
Expect("survey blocked stage=capacity measured=10 extraLeft=");
LevelBlockReader.Width = 10;
fire.gameObject.activeInHierarchy = false;
Expect(blocked);
castle.gameObject.activeInHierarchy = true;
Expect(pass);
kingdom._campfireWorldPosition = 150;
Expect(blocked);
kingdom._campfireWorldPosition = 100;
wall.level = 1;
wall.transform.position = new(float.NaN);
Expect(blocked);
Console.WriteLine("PASS: active survey projections, center, obstacles, drift rejection, 10 sites, rebuild and capacity");
