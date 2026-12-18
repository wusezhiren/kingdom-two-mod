using UnityEngine;
using State = KingdomThreeIslands.Adapters.FiveIslandRaCargo;
using static KingdomThreeIslands.Adapters.FiveIslandRaCargo.Place;
using static CargoType;

int count = 0;
void Check(bool value, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
{
    if (!value) throw new Exception($"Ra cargo assertion at {line}");
    count++;
}

var t = new State(Ground(-8), Ground(3), Ground(10));
Check(t.Valid && !t.AllDelivered);
var pickup = new State(Ground(3), Carried(1), Ground(10));
var drop = new State(Ground(3), Ground(18), Ground(10));
var delivered = new State(Ground(3), Delivered(2), Ground(10));
Check(t.AllowsMove(pickup, MirrorOfRa, Ground(-8), Carried(1)));
Check(pickup.AllowsMove(drop, MirrorOfRa, Carried(1), Ground(18)));
Check(pickup.AllowsMove(delivered, MirrorOfRa, Carried(1), Delivered(2)));
Check(!delivered.AllowsMove(pickup, MirrorOfRa, Delivered(2), Carried(1)));
Check(!pickup.AllowsMove(pickup, MirrorOfRa, Carried(1), Carried(1)));
Check(!pickup.AllowsMove(pickup with { Second = Carried(2) }, MirrorOfRa, Carried(1), Carried(2)));
Check(!t.AllowsMove(delivered, MirrorOfRa, Ground(-8), Delivered(2)));
Check(!t.AllowsMove(pickup, MirrorOfRa, Ground(3), Carried(1)));
Check(!t.AllowsMove(pickup, MirrorOfRa, Ground(-8), Carried(2)));
Check(!t.AllowsMove(pickup, StatueOfRa, Ground(-8), Carried(1)));
Check(!t.AllowsMove(pickup, (CargoType)100, Ground(-8), Carried(1)));
Check(!t.AllowsMove(null, MirrorOfRa, Ground(-8), Carried(1)));
Check(!t.AllowsMove(pickup with { Statue = Carried(2) }, MirrorOfRa, Ground(-8), Carried(1)));
Check(!pickup.AllowsMove(delivered with { Second = Delivered(3) }, MirrorOfRa, Carried(1), Delivered(3)));
Check(!(pickup with { Statue = Carried(1) }).Valid);
Check(!(pickup with { First = Ground(10) }).Valid);
Check(!(pickup with { Second = Carried(3) }).Valid);
Check(!(pickup with { Second = Carried(0) }).Valid);
Check(!(pickup with { Second = Delivered(0) }).Valid);
Check(!(pickup with { Statue = Delivered(2) }).Valid);
Check(!(pickup with { Statue = default }).Valid);
Check(!(pickup with { First = Ground(float.NaN) }).Valid);
Check(!(pickup with { Statue = Ground(float.PositiveInfinity) }).Valid);
Check(!new State(Ground(0), Ground(-0f), Ground(4)).Valid);
Check(!new State(Ground(-1), Ground(-2), Ground(4)).Valid);
var equipped = delivered with { Statue = Carried(2) };
Check(delivered.AllowsMove(equipped, StatueOfRa, Ground(10), Carried(2)));
Check(equipped.AllowsMove(delivered, StatueOfRa, Carried(2), Ground(10)));
Check(equipped.AllowsMove(delivered with { Statue = Delivered(3) }, StatueOfRa, Carried(2), Delivered(3)));

// Enumerate both mirror placements, carried slots, and all delivery orders.
var m = new[] { Ground(-8), Ground(3), Carried(1), Carried(2), Delivered(1), Delivered(2) };
var s = new[] { Ground(10), Carried(1), Carried(2), Delivered(3) };
int accepted = 0;
foreach (var a in m)
foreach (var b in m)
foreach (var c in s)
{
    var sample = new State(a, b, c);
    var f = new Fixture(sample);
    bool valid = Array.IndexOf(m, a) < Array.IndexOf(m, b) && c != a && c != b;
    Check(sample.Valid == valid);
    if (!valid) continue;
    accepted++;
    Check(f.Read() == sample);
    Check(sample.AllDelivered == (a == Delivered(1) && b == Delivered(2) && c == Delivered(3)));
    Check(f.Read() == sample && f.Ground.All(g => g.gameObject.GetComponent<PayableComponent>()!.forceBlockPayment));
}
Check(accepted == 50);
// A complete delivery does not imply sunlight or reward collection. These
// components belong to the separate native quest and reward checks.
var full = new State(Delivered(1), Delivered(2), Delivered(3));
var noon = new Fixture(full);
var root = noon.Project.gameObject;
var block = root.Child().Add<LevelBlock>();
block.groupOne = LevelBlockGroup.RaSite;
var sun = root.Add<TimeWindowPlacementActivator>();
sun.inverted = false;
var reward = root.Child().Add<ItemOfPowerReward>();
reward._collected = false;
var row = GlobalSaveData._loaded.campaigns[0].questStates[12];
QuestManager.started = true;
QuestManager.complete = row.completed = false;
QuestManager.step = row.questState = 1;
Check(noon.Read() == full && !reward._collected && !row.completed && !QuestManager.complete &&
    row.questState == 1 && QuestManager.step == 1 && QuestManager.started && !sun.inverted &&
    block.groupOne == LevelBlockGroup.RaSite);
QuestManager.complete = row.completed = true;
QuestManager.step = row.questState = 3;
Check(noon.Read() == full && !reward._collected && row.completed && QuestManager.complete &&
    row.questState == 3 && QuestManager.step == 3);
void Reject(Action<Fixture> corrupt, State? sample = null)
{
    var test = new Fixture(sample ?? t);
    corrupt(test);
    Check(test.Read() == null);
}
Reject(f => f.Guard = () => false);
Reject(f => f.Guard = () => throw new Exception());
int reads = 0;
Reject(f => f.Guard = () => ++reads == 1);
Reject(f => f.Guard = () => { GlobalSaveData._loaded._currentCampaign = 1; return true; });
Reject(f => f.Guard = () => { GlobalSaveData._loaded._currentChallenge = 1; return true; });
Reject(f => f.Guard = () => { GlobalSaveData._loaded.campaigns[0].maxIslands = 4; return true; });
Reject(f => f.Guard = () => { GlobalSaveData._loaded.campaigns[0].currentLand = 1; return true; });
Reject(f => f.Guard = () => { GlobalSaveData._loaded = new(); return true; });
Reject(f => GlobalSaveData._loaded.campaigns[5] = GlobalSaveData._loaded.campaigns[0]);
Reject(f => NetworkBigBoss.IsOnline = true);
Reject(f => IslandSaveData.isSavingGame = true);
Reject(f => IslandSaveData.poppingObjectsToScene = true);
Reject(f => Level.isGenerating = true);
Reject(f => f.Project.gameObject.activeSelf = false);
Reject(f => f.Project._quesTarget = QuestType.Bata);
Reject(f => f.Project._completeQuest = true);
Reject(f => f.Project.IsPlaced = true);
Reject(f => f.Project._collectors[0].IsPlaced = true);
Reject(f => f.Project._collectors[1] = f.Project._collectors[0]);
Reject(f => f.Project._collectors[1]._expectedCargo = new(MirrorOfRa));
Reject(f => f.Project._collectors[0]._expectedCargo.ID = 6);
Reject(f => f.Project._collectors[2]._expectedCargo.ID = 7);
Reject(f => f.Project._collectors[0]._expectedCargo._usesVariants = true);
Reject(f => f.Project._collectors[2]._expectedCargo._usesVariants = true);
Reject(f => f.Players[0].CargoCarrier.ReportedId = 11, pickup);
Reject(f => f.Players[0].CargoCarrier.ReportedType = StatueOfRa, pickup);
Reject(f => f.Project._collectors[1].gameObject.GetComponent<PersistentId>()!._persistentId = 1);
Reject(f => f.Project.IsPlaced = false, new(Delivered(1), Delivered(2), Delivered(3)));
Reject(f => f.Ground.RemoveAt(0));
Reject(f => f.Ground.Add(f.Ground[0]));
Reject(f => f.Ground[0]._cargoData = new(MirrorOfRa));
Reject(f => f.Ground[0]._cargoData = null!);
Reject(f => f.Ground[0].gameObject.scene = new(2));
Reject(f => f.Ground[0].gameObject.activeSelf = false);
Reject(f => f.Ground[0].gameObject.GetComponent<Persistent>()!.mode = PersistMode.RestoreExisting);
Reject(f => f.Ground[0].gameObject.GetComponent<Persistent>()!.path += "other");
Reject(f => IslandSaveData.registeredPersistents.Clear());
Reject(f => f.Players[0].CargoCarrier.CargoData = f.Ground[0]._cargoData);
Reject(f => f.Players[0].CargoCarrier.CargoData = new(MirrorOfRa), pickup);
Reject(f => f.Players[0].playerId = 1, pickup);
Reject(f => f.Players[0].hasLocalAuthority = false, pickup);
Reject(f => f.Players[0].gameObject.activeSelf = false, pickup);
Reject(f => f.Players[0].CargoCarrier = null!, pickup);
Reject(f => f.Players[0].gameObject.scene = new(2), pickup);
Console.WriteLine($"PASS {count} FreeRa cargo checks, including {accepted} distinct scenes");

internal sealed class Fixture
{
    private const string Root = "Prefabs/Buildings and Interactive/egypt/Quests/RaLand/";
    private readonly GameObject world = new(sceneId: 1);
    private readonly Level level;
    private readonly Dictionary<PlayerCargo, float> positions = [];
    public readonly PlayerCargoCollectionProject Project;
    public readonly List<PlayerCargo> Ground = [];
    public readonly Player[] Players;
    public Func<bool> Guard = () => true;

    public Fixture(State state)
    {
        GlobalSaveData._loaded = new();
        IslandSaveData.registeredPersistents.Clear();
        IslandSaveData.isSavingGame = IslandSaveData.poppingObjectsToScene = false;
        NetworkBigBoss.IsOnline = Level.isGenerating = false;
        level = Managers._Inst._level = world.Add<Level>();
        Players = [world.Child().Add<Player>(), world.Child().Add<Player>()];
        Players[1].playerId = 1;
        Managers._Inst.kingdom.playerOne = Players[0];
        Managers._Inst.kingdom.playerTwo = Players[1];
        var mirror = new CargoData(MirrorOfRa);
        var statue = new CargoData(StatueOfRa);
        GameObject Make(string path)
        {
            var obj = world.Child();
            var p = obj.Add<Persistent>();
            p.path = Root + path;
            IslandSaveData.registeredPersistents.Add(p);
            return obj;
        }
        Project = Make("RaSiteObject").Add<PlayerCargoCollectionProject>();
        for (int i = 0; i < 3; i++)
        {
            var slot = Project.gameObject.Child().Add<PlayerCargoCollector>();
            slot.gameObject.Add<PersistentId>()._persistentId = i + 1;
            slot._expectedCargo = i == 2 ? statue : mirror;
            Project._collectors.Add(slot);
        }
        void Piece(State.Place place, CargoData data)
        {
            switch (place.Kind)
            {
                case State.Kind.Ground:
                    var piece = Make(data == mirror ? "MirrorOfRaObject" : "StatueOfRaObject").Add<PlayerCargo>();
                    piece._cargoData = data;
                    piece.gameObject.Add<PayableComponent>()._owner = piece;
                    positions.Add(piece, BitConverter.Int32BitsToSingle(place.Value));
                    Ground.Insert(0, piece);
                    break;
                case State.Kind.Carried:
                    Players[place.Value - 1].CargoCarrier.CargoData = data;
                    break;
                case State.Kind.Delivered:
                    Project._collectors[place.Value - 1].IsPlaced = true;
                    break;
            }
        }
        Piece(state.First, mirror);
        Piece(state.Second, mirror);
        Piece(state.Statue, statue);
        Project.IsPlaced = Project._collectors.All(s => s.IsPlaced);
    }

    public State? Read()
    {
        T[] Here<T>() where T : Component => world.GetComponentsInChildren<T>(true);
        bool ok = State.Observe(level, Project, Guard, () => new(Here<PlayerCargoCollectionProject>(),
            Here<PlayerCargoCollector>(), Ground.ToArray(), Here<Persistent>(), c => positions[c]), out var state);
        if (ok != (state != null)) throw new InvalidOperationException();
        return state;
    }
}
