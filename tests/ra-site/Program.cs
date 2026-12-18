using UnityEngine;
using Ra = KingdomThreeIslands.Adapters.FiveIslandRaSite;
using State = KingdomThreeIslands.Adapters.FiveIslandRaCargo;
using static KingdomThreeIslands.Adapters.FiveIslandRaCargo.Place;

int checks = 0;
void Check(bool pass, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
{
    if (!pass) throw new InvalidDataException($"Failed at line {line}");
    checks++;
}
void Reject(Action attempt)
{
    try { attempt(); }
    catch (InvalidDataException) { checks++; return; }
    catch (InvalidOperationException) { checks++; return; }
    throw new Exception("Accepted invalid binding");
}
const string blocks = "Prefabs/BlockPrefabs/egypt/quests/RaLand/";
const string objects = "Prefabs/Buildings and Interactive/egypt/Quests/";
var mirror = new CargoData(CargoType.MirrorOfRa);
var statue = new CargoData(CargoType.StatueOfRa);
GameObject Block(string name, LevelBlockGroup type)
{
    var block = Resources.All[blocks + name] = new();
    block.Add<LevelBlock>().groupOne = type;
    return block.Child().Child();
}
void Root(GameObject obj, string path)
{
    obj.Add<QuestLocationTag>();
    var p = obj.Add<Persistent>();
    p.path = objects + "RaLand/" + path;
    if (obj.scene.IsValid()) IslandSaveData.registeredPersistents.Add(p);
}
GameObject Cargo(GameObject obj, CargoData data)
{
    Root(obj, data == mirror ? "MirrorOfRaObject" : "StatueOfRaObject");
    var item = obj.Add<PlayerCargo>();
    item._cargoData = data;
    obj.Add<PayableComponent>()._owner = item;
    return obj;
}
GameObject Site(GameObject site)
{
    Root(site, "RaSiteObject");
    site.Add<RaSiteUpdateLandData>();
    site.Add<PersistentMultiRouter>();
    var project = site.Add<PlayerCargoCollectionProject>();
    for (int i = 0; i < 3; i++)
    {
        var child = site.Child().Child();
        child.Add<PersistentId>()._persistentId = i + 1;
        var slot = child.Add<PlayerCargoCollector>();
        slot._collectionCollider = child.Add<Collider>();
        slot._expectedCargo = i < 2 ? mirror : statue;
        slot._payable = child.Add<PayableComponent>();
        slot._payable._owner = slot;
        project._collectors.Add(slot);
    }
    var clock = site.Add<TimeWindowTrigger>();
    for (int i = 0; i < 4; i++) clock._triggerableComponents.Add(site.Child().Add<TimeWindowPlacementActivator>());
    var gate = site.Add<TimeWindowPlacementActivator>();
    gate._placementSource = project;
    clock._triggerableComponents.Add(gate);
    var sun = site.Child().Add<QuestStepTrigger>();
    sun.gameObject.activeSelf = false;
    sun._triggerCollider2D = sun.gameObject.Add<Collider>();
    gate._targets.Add(new() { _gameObject = sun.gameObject });
    var enable = site.Child();
    enable.Add<QuestRewardFailSafe>();
    var reward = enable.Child();
    reward.activeSelf = false;
    reward.Add<Persistent>().path = objects + "Quest_Egypt_Reward_StaffOfRa";
    reward.Add<PayableComponent>()._owner = reward.Add<ItemOfPowerReward>();
    enable.Add<QuestStepEnabler>()._entries.Add(new() { Targets = [reward] });
    return site;
}
T In<T>(GameObject obj) where T : Component => obj.GetComponentsInChildren<T>(true).Single();
var mirrorBlock = Cargo(Block("Mirror_Of_Ra_Blocks_Egypt", LevelBlockGroup.MirrorOfRa), mirror);
var statueBlock = Cargo(Block("Statue_Of_Ra_Blocks_Egypt", LevelBlockGroup.StatueOfRa), statue);
foreach (var data in new[] { mirror, statue })
{
    var prefab = Cargo(new(), data);
    Resources.All[In<Persistent>(prefab).path] = prefab;
    data._cargoPrefab = In<PlayerCargo>(prefab);
}
var replay = Resources.All[objects + "RaLand/RaSiteObject"] = Site(new());
foreach (var error in new[] { "project", "complete", "trigger", "phase", "sun", "gate", "clock", "mirror",
    "duplicate", "hidden", "enabler", "fallback", "payment", "time", "identity", "extra" })
{
    var sample = Site(Block("RaSite", LevelBlockGroup.RaSite));
    var project = In<PlayerCargoCollectionProject>(sample);
    switch (error)
    {
        case "project": project._quesTarget = QuestType.Bata; break;
        case "complete": project._completeQuest = true; break;
        case "trigger": In<QuestStepTrigger>(sample)._triggerOnEnable = false; break;
        case "phase": In<QuestStepTrigger>(sample)._questStep = 1; break;
        case "sun": In<QuestStepTrigger>(sample).gameObject.activeSelf = true; break;
        case "gate": sample.GetComponent<TimeWindowPlacementActivator>()!.inverted = true; break;
        case "clock": In<TimeWindowTrigger>(sample)._triggerableComponents.RemoveAt(4); break;
        case "mirror": project._collectors[1]._expectedCargo = statue; break;
        case "duplicate": project._collectors[1] = project._collectors[0]; break;
        case "hidden": In<ItemOfPowerReward>(sample).gameObject.activeSelf = true; break;
        case "enabler": In<QuestStepEnabler>(sample)._entries[0].Step = 1; break;
        case "fallback": In<QuestRewardFailSafe>(sample)._requireQuestCompletion = false; break;
        case "payment": project._collectors[0]._payable = project._collectors[1]._payable; break;
        case "time": In<TimeWindowTrigger>(sample).endTime = 13; break;
        case "identity": sample.GetComponent<Persistent>()!.path += "other"; break;
        case "extra": sample.Add<PayableComponent>(); break;
    }
    Reject(() => Ra.Load());
}
var siteBlock = Site(Block("RaSite", LevelBlockGroup.RaSite));
Check(Ra.Load() == new Ra.Templates(siteBlock, mirrorBlock, statueBlock));
In<QuestStepEnabler>(replay)._entries[0].Invert = true;
Reject(() => Ra.Load());
In<QuestStepEnabler>(replay)._entries[0].Invert = false;
mirror._cargoPrefab._cargoData = statue;
Reject(() => Ra.Load());
mirror._cargoPrefab._cargoData = mirror;
Check(Ra.Load() == new Ra.Templates(siteBlock, mirrorBlock, statueBlock));

var root = new GameObject(sceneId: 1);
var m = Managers._Inst;
var level = m._level = root.Add<Level>();
var p1 = m.kingdom.playerOne = root.Child().Add<Player>();
var p2 = m.kingdom.playerTwo = root.Child().Add<Player>();
p2.playerId = 1;
var dataRoot = GlobalSaveData._loaded;
var row = dataRoot.campaigns[0];
var siteLive = Site(root.Child());
var live = In<PlayerCargoCollectionProject>(siteLive);
var cargo = new[] { Cargo(root.Child(), mirror), Cargo(root.Child(), mirror), Cargo(root.Child(), statue) };
var reward = In<ItemOfPowerReward>(siteLive);
var claim = In<PayableComponent>(reward.gameObject);
var pickup = In<PayableComponent>(cargo[0]);
var delivery = live._collectors[0]._payable;
bool verified = false;
Ra Bind() => Ra.Bind(level, siteLive, cargo, () => verified);
Reject(() => Bind());
verified = true;
Reject(() => Ra.Bind(level, siteLive, [cargo[0], cargo[1]], () => true));
Reject(() => Ra.Bind(level, siteLive, [cargo[0], cargo[0], cargo[2]], () => true));
claim.forceBlockPayment = false;
Reject(() => Bind());
claim.forceBlockPayment = true;
dataRoot.campaigns[2] = row;
Reject(() => Bind());
dataRoot.campaigns[2] = new();
using var bound = Bind();
bool Ready(Player p) => p == p1;
bool Allowed(Payable pay) => bound.Allows(pay, p1, Ready);
Check(bound.IsControl(claim) && bound.IsControl(pickup) && bound.IsControl(delivery));
Check(!bound.IsControl(In<PayableComponent>(mirrorBlock)) && !Allowed(In<PayableComponent>(mirrorBlock)));
Check(!Task.Run(() => Allowed(pickup)).Result);
Check(!Allowed(claim) && !bound.ReleaseReward(p1, Ready));
pickup._owner = live;
Check(!bound.ReleasePrerequisites() && delivery.forceBlockPayment && !Allowed(pickup));
pickup._owner = In<PlayerCargo>(cargo[0]);
Check(bound.ReleasePrerequisites() && !pickup.forceBlockPayment && !delivery.forceBlockPayment && claim.forceBlockPayment);
Check(!bound.ReleasePrerequisites());
Check(Allowed(pickup) && !Allowed(delivery) && bound.Allows(pickup, p2, Ready));
p1.CargoCarrier.CargoData = statue;
Check(!Allowed(pickup) && !Allowed(delivery) && Allowed(live._collectors[2]._payable));
p1.CargoCarrier.CargoData = mirror;
Check(Allowed(delivery) && !Allowed(live._collectors[2]._payable));
live._collectors[0].IsPlaced = true;
Check(!Allowed(delivery) && Allowed(live._collectors[1]._payable));
bound.Dispose();
Check(!Allowed(delivery) && delivery.forceBlockPayment && pickup.forceBlockPayment);
// One mirror placed, one carried, one statue on the ground.
using var resumed = Ra.Bind(level, siteLive, [cargo[2]], () => verified);
Check(resumed.ReleasePrerequisites() && !resumed.IsControl(pickup));
Check(!resumed.ReleaseReward(p1, Ready) && claim.forceBlockPayment);
bool CanClaim() => resumed.Allows(claim, p1, Ready);
QuestManager.started = true;
QuestManager.step = 1;
foreach (var slot in live._collectors) slot.IsPlaced = true;
live.IsPlaced = true;
p1.CargoCarrier.CargoData = null;
Check(!CanClaim() && !resumed.ReleasePrerequisites());
reward.gameObject.activeSelf = true;
Check(!CanClaim());
QuestManager.step = 3;
QuestManager.complete = true;
Check(!CanClaim());
row.questStates[12].completed = true;
row.questStates[12].questState = 3;
Check(CanClaim() && !resumed.Allows(claim, p2, Ready));
Check(!resumed.ReleaseReward(p1, _ => CanClaim()));
Check(!resumed.ReleaseReward(p1, _ => { p1.hasCrown = false; return true; }));
p1.hasCrown = true;
Check(!resumed.ReleaseReward(p1, _ => { In<QuestStepEnabler>(siteLive)._entries[0].Invert = true; return true; }));
In<QuestStepEnabler>(siteLive)._entries[0].Invert = false;
Check(!resumed.ReleaseReward(p1, _ => false) && claim.forceBlockPayment);
Check(!resumed.ReleaseReward(p1, _ => { verified = false; return true; }) && claim.forceBlockPayment);
verified = true;
Check(!resumed.ReleaseReward(p1, _ => throw new Exception()));
foreach (var error in new[] { "slot", "scene", "island", "guard", "online", "saving", "loading", "menu",
    "player", "collected", "progress", "complete", "delivered", "unlocked", "disconnected" })
{
    switch (error)
    {
        case "slot": dataRoot._currentCampaign = 2; break;
        case "scene": level.gameObject.scene = new(3); break;
        case "island": row.currentLand = 1; break;
        case "guard": verified = false; break;
        case "online": NetworkBigBoss.IsOnline = true; break;
        case "saving": IslandSaveData.isSavingGame = true; break;
        case "loading": IslandSaveData.poppingObjectsToScene = true; break;
        case "menu": m.game.state = Game.State.Menu; break;
        case "player": p1.hasLocalAuthority = false; break;
        case "collected": reward._collected = true; break;
        case "progress": row.questStates[12].questState = 1; break;
        case "complete": QuestManager.complete = false; break;
        case "delivered": live._collectors[2].IsPlaced = false; break;
        case "unlocked": row.itemOfPowerStatuses[9].lockState = Player.LockState.Unlocked; break;
        case "disconnected": claim._owner = live; break;
    }
    Check(!resumed.ReleaseReward(p1, Ready) && claim.forceBlockPayment);
    dataRoot._currentCampaign = row.currentLand = 0;
    level.gameObject.scene = new(1);
    NetworkBigBoss.IsOnline = IslandSaveData.isSavingGame = IslandSaveData.poppingObjectsToScene = reward._collected = false;
    m.game.state = Game.State.Playing;
    row.questStates[12].questState = 3;
    verified = p1.hasLocalAuthority = QuestManager.complete = live._collectors[2].IsPlaced = true;
    row.itemOfPowerStatuses[9].lockState = Player.LockState.Restricted;
    claim._owner = reward;
}
Check(resumed.ReleaseReward(p1, Ready) && !claim.forceBlockPayment && !reward._collected);
Check(!resumed.ReleaseReward(p1, Ready));
reward._collected = true;
Check(!CanClaim());
resumed.Dispose();
Check(claim.forceBlockPayment && !resumed.IsControl(claim));
Check(dataRoot.campaigns.Skip(1).All(x => x.questStates.All(s => !s.completed && s.questState == 0) &&
    x.itemOfPowerStatuses.All(i => i.lockState == Player.LockState.Restricted)));
// The native side is simulated by removing a world object and setting the
// carrier/slot. The adapter must never do that work on the player's behalf.
foreach (var mode in new[] { "ok", "other-player", "other-mirror", "other-slot", "unrelated",
    "saving", "slot", "replacement", "guard", "replay", "moved", "disposed", "selection",
    "saved-carrier", "saved-collector" })
{
    GlobalSaveData._loaded = new();
    IslandSaveData.registeredPersistents.Clear();
    IslandSaveData.isSavingGame = QuestManager.complete = QuestManager.started = false;
    QuestManager.step = 0;
    verified = true;
    var world = new GameObject(sceneId: 1);
    var sceneLevel = m._level = world.Add<Level>();
    var a = m.kingdom.playerOne = world.Child().Add<Player>();
    var b = m.kingdom.playerTwo = world.Child().Add<Player>();
    b.playerId = 1;
    var altar = Site(world.Child());
    var project = In<PlayerCargoCollectionProject>(altar);
    var slots = project._collectors;
    var pieces = new[] { Cargo(world.Child(), mirror), Cargo(world.Child(), mirror), Cargo(world.Child(), statue) };
    for (int i = 0; i < 3; ++i) pieces[i].transform.localPosition = (i * 8 - 6, 0);
    var payments = pieces.Select(In<PayableComponent>).ToArray();
    var hidden = In<ItemOfPowerReward>(altar);
    var staff = In<PayableComponent>(hidden.gameObject);
    var initial = new State(Ground(-6), Ground(2), Ground(10));
    Ra? retry = null;
    bool retried = false, accepted = false, selectedAgain = false;
    using var session = Ra.Bind(sceneLevel, altar, pieces, () =>
    {
        if (retry != null && !retried)
        {
            retried = true;
            selectedAgain = retry.Allows(payments[1], b, Ready);
            accepted = retry.TryBeginMove(payments[1], b, initial);
        }
        return verified;
    });
    Check(!session.TryBeginMove(payments[0], a, initial));
    Check(session.ReleasePrerequisites());
    Check(!session.TryBeginMove(staff, a, initial) && !session.TryBeginMove(slots[0]._payable, a, initial));
    Check(!session.TryBeginMove(payments[0], a, initial with { First = Ground(-7) }));
    Check(!session.TryFinishMove(out _));
    Check(!session.CheckpointBlocked);
    if (mode == "selection")
    {
        payments[0].forceBlockPayment = true;
        Check(!session.TryBeginMove(payments[0], a, initial));
        continue;
    }
    retry = session;
    Check(session.TryBeginMove(payments[0], a, initial) && retried && !accepted && !selectedAgain);
    Check(!session.TryReadConfirmed(out _));
    Check(session.CheckpointBlocked);
    Check(!session.TryBeginMove(payments[1], b, initial) && !session.Allows(payments[1], b, Ready));
    if (mode != "replay")
    {
        world.DestroyChild(pieces[mode == "other-mirror" ? 1 : 0]);
        (mode == "other-player" ? b : a).CargoCarrier.CargoData = mirror;
    }
    switch (mode)
    {
        case "saved-carrier": a.SavedOverride = new PlayerIslandData(0, 11, 2); break;
        case "slot": GlobalSaveData._loaded._currentCampaign = 1; break;
        case "guard": verified = false; break;
        case "disposed": session.Dispose(); break;
        case "saving": IslandSaveData.isSavingGame = true; break;
        case "replacement":
            m.kingdom.playerOne = world.Child().Add<Player>();
            m.kingdom.playerOne.CargoCarrier.CargoData = mirror;
            break;
        case "moved": pieces[2].transform.localPosition = (11, 0); break;
        case "unrelated":
            world.DestroyChild(pieces[2]);
            b.CargoCarrier.CargoData = statue;
            break;
    }
    if (mode is not ("other-slot" or "ok" or "saved-collector"))
    {
        Check(!session.TryFinishMove(out var bad) && bad == null);
        Check(!session.TryReadConfirmed(out _));
        Check(session.CheckpointBlocked);
        verified = true;
        IslandSaveData.isSavingGame = false;
        GlobalSaveData._loaded._currentCampaign = 0;
        Check(!session.TryFinishMove(out _) && !session.Allows(payments[1], b, Ready));
        continue;
    }
    Check(session.TryFinishMove(out var carried) && carried == new State(Ground(2), Carried(1), Ground(10)));
    Check(session.TryReadConfirmed(out var latest) && latest == carried);
    Check(!session.CheckpointBlocked);
    Check(!session.TryFinishMove(out _) && !session.TryBeginMove(slots[0]._payable, a, initial));
    Check(!session.TryBeginMove(slots[2]._payable, a, carried!) && !session.TryBeginMove(slots[1]._payable, b, carried!));
    a.SavedOverride = new PlayerIslandData(1, 12, 2);
    Check(!session.TryBeginMove(slots[1]._payable, a, carried!) && !session.CheckpointBlocked);
    a.SavedOverride = null;
    Check(session.TryBeginMove(slots[1]._payable, a, carried!));
    Check(session.CheckpointBlocked);
    a.CargoCarrier.CargoData = null;
    slots[mode == "other-slot" ? 0 : 1].IsPlaced = true;
    if (mode == "saved-collector")
        slots[1].SavedOverride = new PlayerCargoCollectorSaveData(PlayerCargoCollector.State.Uncollected);
    if (mode is "other-slot" or "saved-collector")
    {
        Check(!session.TryFinishMove(out _) && session.CheckpointBlocked);
        continue;
    }
    Check(session.TryFinishMove(out var delivered) && delivered == new State(Ground(2), Delivered(2), Ground(10)));
    Check(session.TryBeginMove(payments[2], b, delivered!));
    world.DestroyChild(pieces[2]);
    b.CargoCarrier.CargoData = statue;
    Check(session.TryFinishMove(out var second) && second == delivered! with { Statue = Carried(2) });
    Check(session.TryBeginMove(payments[1], a, second!));
    world.DestroyChild(pieces[1]);
    a.CargoCarrier.CargoData = mirror;
    Check(session.TryFinishMove(out var both) && both == new State(Carried(1), Delivered(2), Carried(2)));
    Check(session.TryBeginMove(slots[2]._payable, b, both!));
    slots[2].IsPlaced = true;
    b.CargoCarrier.CargoData = null;
    Check(session.TryFinishMove(out var third) && third == both! with { Statue = Delivered(3) });
    Check(session.TryBeginMove(slots[0]._payable, a, third!));
    slots[0].IsPlaced = project.IsPlaced = true;
    a.CargoCarrier.CargoData = null;
    Check(session.TryFinishMove(out var done) && done.AllDelivered);
    Check(session.TryReadConfirmed(out var finished) && finished == done);
    Check(!session.CheckpointBlocked);
    Check(!session.ReleaseReward(a, _ => true) && !hidden._collected && staff.forceBlockPayment &&
        !hidden.gameObject.activeSelf && !QuestManager.complete && QuestManager.step == 0);
}
// Restart with every valid combination of carriers, deliveries, and dropped
// positions. Neither the receipt nor the caller's list may replace scene data.
var mirrors = new[] { Ground(-9), Ground(4), Carried(1), Carried(2), Delivered(1), Delivered(2) };
int restored = 0;
foreach (var x in mirrors)
foreach (var y in mirrors)
foreach (var z in new[] { Ground(12), Carried(1), Carried(2), Delivered(3) })
{
    var expected = new State(x, y, z);
    if (!expected.Valid) continue;
    restored++;
    GlobalSaveData._loaded = new();
    IslandSaveData.registeredPersistents.Clear();
    var world = new GameObject(sceneId: 1);
    var active = m._level = world.Add<Level>();
    var a = m.kingdom.playerOne = world.Child().Add<Player>();
    var b = m.kingdom.playerTwo = world.Child().Add<Player>();
    b.playerId = 1;
    var altar = Site(world.Child());
    var project = In<PlayerCargoCollectionProject>(altar);
    var ground = new List<GameObject>();
    void Place(State.Place place, CargoData data)
    {
        switch (place.Kind)
        {
            case State.Kind.Ground:
                var piece = Cargo(world.Child(), data);
                piece.transform.localPosition = (BitConverter.Int32BitsToSingle(place.Value), 0);
                ground.Add(piece);
                break;
            case State.Kind.Carried:
                (place.Value == 1 ? a : b).CargoCarrier.CargoData = data;
                break;
            case State.Kind.Delivered:
                project._collectors[place.Value - 1].IsPlaced = true;
                break;
        }
    }
    Place(x, mirror);
    Place(y, mirror);
    Place(z, statue);
    project.IsPlaced = expected.AllDelivered;
    ground.Reverse();
    var payments = world.GetComponentsInChildren<Payable>(true);
    using var loaded = Ra.BindRestored(active, altar, ground, expected, () => true);
    Check(loaded.TryReadConfirmed(out var restoredState) && restoredState == expected);
    Check(payments.Length == ground.Count + 4 && payments.All(p => loaded.IsControl(p) && p.forceBlockPayment));
    Check(!loaded.ReleaseReward(a, _ => true) && !loaded.CheckpointBlocked &&
        !In<ItemOfPowerReward>(altar).gameObject.activeSelf);
    loaded.Dispose();
    Reject(() => Ra.BindRestored(active, altar, ground, expected, () => false));
    if (ground.Count > 0)
    {
        Reject(() => Ra.BindRestored(active, altar, ground.Skip(1).ToArray(), expected, () => true));
        ground[0].transform.localPosition = (99, 0);
        Reject(() => Ra.BindRestored(active, altar, ground, expected, () => true));
    }
    Check(payments.All(p => p.forceBlockPayment));
}
Check(restored == 50);
{
    var world = new GameObject(sceneId: 1);
    var active = m._level = world.Add<Level>();
    var a = m.kingdom.playerOne = world.Child().Add<Player>();
    m.kingdom.playerTwo = world.Child().Add<Player>();
    m.kingdom.playerTwo.playerId = 1;
    var altar = Site(world.Child());
    var slots = In<PlayerCargoCollectionProject>(altar)._collectors;
    slots[0].IsPlaced = true;
    a.CargoCarrier.CargoData = mirror;
    var piece = Cargo(world.Child(), statue);
    piece.transform.localPosition = (12, 0);
    var prior = new State(Carried(1), Delivered(1), Ground(12));
    Ra Restore(State state) => Ra.BindRestored(active, altar, [piece], state, () => true);
    foreach (var wrong in new SaveComponent[] { new PlayerIslandData(1, 12, 2),
        new PlayerIslandData(0, 6, 2), new PlayerIslandData(0, 12, 1), new PlayerCargoCollectorSaveData(31) })
    {
        a.SavedOverride = wrong;
        Reject(() => Restore(prior));
    }
    a.SavedOverride = null;
    slots[0].SavedOverride = new PlayerCargoCollectorSaveData(PlayerCargoCollector.State.Uncollected);
    Reject(() => Restore(prior));
    slots[0].SavedOverride = null;
    slots[1].SavedOverride = new PlayerCargoCollectorSaveData(PlayerCargoCollector.State.Collected);
    Reject(() => Restore(prior));
    slots[1].SavedOverride = null;
    PlayerCargoCollector.State.Collected = PlayerCargoCollector.State.Uncollected;
    Reject(() => Restore(prior));
    PlayerCargoCollector.State.Collected = 31;
    Reject(() => Restore(prior with { First = Carried(2) }));
    Reject(() => Restore(prior with { Second = Delivered(2) }));
    Reject(() => Restore(prior with { Statue = Ground(float.NaN) }));
    a.hasLocalAuthority = false;
    Reject(() => Restore(prior));
    a.hasLocalAuthority = true;
    var payment = In<PayableComponent>(piece);
    payment.forceBlockPayment = false;
    Reject(() => Restore(prior));
    Check(!payment.forceBlockPayment);
    payment.forceBlockPayment = true;
    payment._owner = slots[1];
    Reject(() => Restore(prior));
    payment._owner = In<PlayerCargo>(piece);
    using var old = Restore(prior);
    Check(old.ReleasePrerequisites());
    slots[0].IsPlaced = false;
    slots[1].IsPlaced = true;
    Check(!old.TryReadConfirmed(out _));
    Check(!old.TryBeginMove(slots[0]._payable, a, prior with { Second = Delivered(2) }));
    slots[0].IsPlaced = true;
    slots[1].IsPlaced = false;
    Check(old.TryReadConfirmed(out var recovered) && recovered == prior);
    old.Dispose();
    Check(!old.TryReadConfirmed(out _));
    a.CargoCarrier.CargoData = null;
    var dropped = Cargo(world.Child(), mirror);
    dropped.transform.localPosition = (-13, 0);
    var next = prior with { First = Ground(-13) };
    Check(prior.AllowsMove(next, CargoType.MirrorOfRa, Carried(1), Ground(-13)));
    Reject(() => Restore(prior));
    Reject(() => Ra.BindRestored(active, altar, [dropped, piece], prior, () => true));
    // A registered but detached duplicate can have the same coordinates.
    var stale = Cargo(new GameObject(world), mirror);
    stale.transform.localPosition = (-13, 0);
    Reject(() => Ra.BindRestored(active, altar, [stale, piece], next, () => true));
    using var rebound = Ra.BindRestored(active, altar, [dropped, piece], next, () => true);
    var newPayment = In<PayableComponent>(dropped);
    Check(!old.IsControl(newPayment) && rebound.IsControl(newPayment) && newPayment.forceBlockPayment);
    Check(rebound.ReleasePrerequisites() && rebound.TryBeginMove(newPayment, a, next));
    world.DestroyChild(dropped);
    a.CargoCarrier.CargoData = mirror;
    Check(rebound.TryFinishMove(out var held) && held == prior);
}
Console.WriteLine($"PASS {checks} FreeRa template, pickup, delivery, reward and isolation checks, {restored} restored layouts");
