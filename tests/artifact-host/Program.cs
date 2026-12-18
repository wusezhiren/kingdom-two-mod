using System.Reflection;
using UnityEngine;
using Object = UnityEngine.Object;
using Ability = Rulers.ItemBasedRulerAbility;
using Item = ItemOfPower.ItemType;
using Host = KingdomThreeIslands.Adapters.FiveIslandArtifactsHost;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;

int checks = 0;
void Check(bool ok, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
{
    if (!ok) throw new InvalidOperationException($"Check {checks} failed at line {line}");
    checks++;
}
var owner = new V.Context(V.ModeId, Guid.NewGuid(), 1, 1, "selected");
var voyage = V.Start(owner, 1, new(V.Technology.Wood, "selected"));
var root = GlobalSaveData._loaded;
var first = root.campaigns[0];
var game = Managers._Inst.game;
var p1 = Managers._Inst.kingdom.playerOne;
var p2 = Managers._Inst.kingdom.playerTwo;
var norse = BiomeHolder.inst.biomeData[1].biomeSpecificAssets;
var classic = BiomeHolder.inst.curBiomeAssets;
var thor = new GameObject("hammer") { scene = new(0) }.AddComponent<ThorItem>();
thor.itemType = Item.ThorItem;
norse.itemsOfPower.Add(thor);
var ra = new GameObject("staff") { scene = new(0) }.AddComponent<StaffOfRa>();
ra.itemType = Item.StaffOfRa;
Resources.files.Add("Prefabs/ItemsOfPower/egypt/StaffofRa", ra.gameObject);
var status = first.itemOfPowerStatuses;
status[1] = new(Player.LockState.Locked);
var before = status.ToArray();
var later = root.campaigns[1];
bool verified = false, egypt = false;
using var host = new Host(voyage, () => verified, d => d == DlcType.NorseLands || egypt);
bool Prepare() => host.Prepare(p1, first, Item.ThorItem);
Ability[] Hosts(Player p) => p.GetComponentsInChildren<Ability>(true);
Check(!Prepare() && !host.Observe(p1, first));
verified = true;
Check(!host.Prepare(p1, first, Item.StaffOfRa));
Check(!host.Prepare(p1, root.campaigns[1], Item.ThorItem));
Check(!host.Prepare(p1, first, Item.HelItem) && !host.Prepare(p1, first, Item.None));
Check(!Task.Run(Prepare).GetAwaiter().GetResult());
foreach (var (block, restore) in new (Action, Action)[] {
    (() => root._currentCampaign = 1, () => root._currentCampaign = 0),
    (() => root._currentChallenge = 1, () => root._currentChallenge = 0),
    (() => root.campaigns[1] = first, () => root.campaigns[1] = later),
    (() => first.maxIslands = 3, () => first.maxIslands = 5),
    (() => first.challengeId = 1, () => first.challengeId = 0),
    (() => first.currentLand = 1, () => first.currentLand = 0),
    (() => first.biomeIndex = 1, () => first.biomeIndex = 0),
    (() => first.itemOfPowerStatuses = [], () => first.itemOfPowerStatuses = status),
    (() => first.overrideStatus = new(Player.LockState.Restricted), () => first.overrideStatus = null),
    (() => first.player1Appearance = new(Item.ThorItem), () => first.player1Appearance = default),
    (() => status[1] = new(Player.LockState.Unlocked), () => status[1] = before[1]),
    (() => p1.equippedItemOfPower = Item.ThorItem, () => p1.equippedItemOfPower = Item.None),
    (() => p1.hasLocalAuthority = false, () => p1.hasLocalAuthority = true),
    (() => p1.hasCrown = false, () => p1.hasCrown = true),
    (() => p1.steed.Rider = p2, () => p1.steed.Rider = p1),
    (() => p1._activeRider = p2._activeRider, () => p1._activeRider = p1.steed.activeRider),
    (() => game._rewired = game._secondRewired, () => game._rewired = Rewired.ReInput.players.all[0]),
    (() => game._secondaryControllable = p1, () => game._secondaryControllable = p2),
    (() => game.state = Game.State.Paused, () => game.state = Game.State.Playing),
    (() => NetworkBigBoss.IsOnline = true, () => NetworkBigBoss.IsOnline = false),
    (() => NetworkBigBoss.IsClientPresent = true, () => NetworkBigBoss.IsClientPresent = false),
    (() => IslandSaveData.isSavingGame = true, () => IslandSaveData.isSavingGame = false),
    (() => IslandSaveData._currentlySavingIsland = new(), () => IslandSaveData._currentlySavingIsland = null),
    (() => IslandSaveData.poppingObjectsToScene = true, () => IslandSaveData.poppingObjectsToScene = false),
    (() => p1.gameObject.scene = new(2), () => p1.gameObject.scene = new(1)),
    (() => thor.gameObject.scene = new(1), () => thor.gameObject.scene = new(0)),
    (() => thor._player = p1, () => thor._player = null),
    (() => norse.itemsOfPower.Add(thor), () => norse.itemsOfPower.RemoveAt(1)),
    (() => norse.itemsOfPower.Clear(), () => norse.itemsOfPower.Add(thor)),
    (() => GameObject.Enabled = _ => verified = false, () => { GameObject.Enabled = null; verified = true; })
})
{
    block();
    Check(!Prepare() && Hosts(p1).Length == 0 && Object.clones == 0);
    restore();
}
egypt = true;
var unused = new GameObject("inactive skin");
unused.transform.SetParent(p1.transform, false);
unused.SetActive(false);
var inactiveAbility = unused.AddComponent<Ability>();
Check(Prepare() && inactiveAbility.player == null && !inactiveAbility.isActiveAndEnabled);
unused.SetActive(true);
Check(!Prepare() && inactiveAbility.player == null);
unused.SetActive(false);
Object.Destroy(unused);
Check(Prepare() && Prepare() && host.Prepare(p1, first, Item.StaffOfRa));
Check(host.Prepare(p2, first, Item.StaffOfRa));
var a = Hosts(p1).Single();
var b = Hosts(p2).Single();
Check(a.torchObject == p1._activeRider.torch && b.torchObject == p2._activeRider.torch);
Check(a != b && a.CurrentItem == null && b.CurrentItem == null && a.CurrentItemType == Item.None &&
    b.CurrentItemType == Item.None && a.controllerInput == game._rewired && b.controllerInput == game._secondRewired);
Check(!host.Observe(p1, first) && !host.Observe(p2, first) && Object.clones == 0 &&
    status.SequenceEqual(before) && first.player1Appearance == default && first.player2Appearance == default);

// Simulate Harmony's prefix/postfix/finalizer chain. No call to either native
// setter, a payable, quest completion or unlock method is present in the harness.
MethodInfo Hook(string name) => typeof(Host).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static)!;
void Equip(Ability ability, Item item, Action body)
{
    object?[] args = [ability, item, null];
    Hook("BeginEquip").Invoke(null, args);
    try { body(); }
    finally { Hook("EndEquip").Invoke(null, [args[2]]); }
}
ItemOfPower? Resolve(Item item, BiomeSpecificAssets? assets = null, ItemOfPower? found = null)
{
    object?[] args = [assets ?? classic, item, found];
    Hook("Resolve").Invoke(null, args);
    return args[2] as ItemOfPower;
}
Check(Resolve(Item.ThorItem) == null);
Equip(a, Item.ThorItem, () =>
{
    Check(Resolve(Item.ThorItem) == thor && Resolve(Item.StaffOfRa) == null);
    Check(Resolve(Item.ThorItem, norse) == null && Resolve(Item.ThorItem, classic, ra) == ra);
    Check(Task.Run(() => Resolve(Item.ThorItem)).GetAwaiter().GetResult() == null);
    Equip(b, Item.ThorItem, () => Check(Resolve(Item.ThorItem) == null));
    try
    {
        Equip(b, Item.StaffOfRa, () =>
        {
            Check(Resolve(Item.StaffOfRa) == ra && Resolve(Item.ThorItem) == null);
            egypt = false;
            Check(Resolve(Item.StaffOfRa) == null);
            egypt = true;
            throw new IOException();
        });
    }
    catch (IOException) { }
    Check(Resolve(Item.ThorItem) == thor);
    verified = false;
    Check(Resolve(Item.ThorItem) == null);
    verified = true;
    game.currentLand = 1;
    Check(Resolve(Item.ThorItem) == null);
    game.currentLand = 0;
});
Check(Resolve(Item.ThorItem) == null && classic.itemsOfPower.Count == 0 && norse.itemsOfPower.Single() == thor);
Check(Object.clones == 0 && Hosts(p1).Single() == a && Hosts(p2).Single() == b);
verified = false;
Check(!Prepare());
verified = true;
Equip(a, Item.ThorItem, () => Check(Resolve(Item.ThorItem) == null));
Equip(a, Item.StaffOfRa, () => Check(Resolve(Item.StaffOfRa) == ra));
Check(Prepare());
Equip(a, Item.ThorItem, () =>
{
    Check(Resolve(Item.ThorItem) == thor);
    host.Forget(0);
    Check(Resolve(Item.ThorItem) == null && Hosts(p1).Length == 0);
});
Check(Prepare());
a = Hosts(p1).Single();

// Only the synthetic game supplies the confirmed selection and unlock.
first.player1Appearance = new(Item.ThorItem);
p1.equippedItemOfPower = Item.ThorItem;
Check(!host.Observe(p1, first) && a.CurrentItem == null && Object.clones == 0);
status[1] = new(Player.LockState.Unlocked);
first.overrideStatus = new(Player.LockState.Locked);
Check(!host.Observe(p1, first) && Object.clones == 0);
first.overrideStatus = null;
Check(host.Observe(p1, first) && a.CurrentItem != thor && a.CurrentItem?._player == p1 &&
    a.CurrentItem.itemType == Item.ThorItem && a.CurrentItemType == Item.ThorItem && thor._player == null);
a.cooldown = 77;
var equipped = a.CurrentItem;
p1.ChangeSteed();
a._channelingStarted = true;
Check(!host.Observe(p1, first) && a._rider != p1._activeRider);
a._channelingStarted = false;
Check(host.Observe(p1, first) && a.cooldown == 77 && a._rider == p1._activeRider &&
    a.CurrentItem == equipped && Object.clones == 1 && b.CurrentItem == null);
Check(a.torchObject == p1._activeRider.torch && a.torchObject != b.torchObject);
Check(!host.Prepare(p1, first, Item.StaffOfRa) && !host.Observe(p2, first));
status[9] = new(Player.LockState.Unlocked);
first.player2Appearance = new(Item.StaffOfRa);
p2.equippedItemOfPower = Item.StaffOfRa;
GameObject.Enabled = o => { if (o.name == "ItemOfPowerHolder") verified = false; };
Check(!host.Observe(p2, first) && Hosts(p2).Length == 0 && Hosts(p1).Single() == a);
GameObject.Enabled = null;
verified = true;
Check(host.Observe(p2, first) && Hosts(p2).Single().CurrentItem?._player == p2 && ra._player == null);
host.Forget(1);
Check(Hosts(p2).Length == 0 && Hosts(p1).Single() == a);
host.Dispose();
Check(!host.Observe(p1, first) && Hosts(p1).Length == 0 && Hosts(p2).Length == 0);
using (var reload = new Host(voyage, () => verified, _ => true))
{
    p1.equippedItemOfPower = Item.None;
    Check(!reload.RestoreRecordedThor(p1, first, () => true)); // conflicting second appearance
    first.player2Appearance = default;
    p2.equippedItemOfPower = Item.None;
    Check(!reload.RestoreRecordedThor(p1, first, () => false));
    status[1] = new(Player.LockState.Locked);
    Check(!reload.RestoreRecordedThor(p1, first, () => true));
    status[1] = new(Player.LockState.Unlocked);
    first.overrideStatus = new(Player.LockState.Restricted);
    Check(!reload.RestoreRecordedThor(p1, first, () => true));
    first.overrideStatus = null;
    bool proven = true;
    GameObject.Enabled = o => { if (o.name == "ItemOfPowerHolder") proven = false; };
    Check(!reload.RestoreRecordedThor(p1, first, () => proven) && Hosts(p1).Length == 0);
    GameObject.Enabled = null;
    Check(reload.RestoreRecordedThor(p1, first, () => true));
    var held = Hosts(p1).Single().CurrentItem;
    Check(held?._player == p1 && p1.equippedItemOfPower == Item.None && Hosts(p2).Length == 0);
    p1.equippedItemOfPower = Item.ThorItem;
    Check(!reload.RestoreRecordedThor(p1, first, () => true) &&
        reload.Observe(p1, first) && Hosts(p1).Single().CurrentItem == held);
}
var second = voyage.Sail(owner, 1, 2, true, V.Outcome.Arrived);
first.currentLand = game.currentLand = 1;
using var next = new Host(second, () => true, _ => true);
Check(!next.Prepare(p1, first, Item.ThorItem) && next.Observe(p1, first));
var existing = Hosts(p1).Single();
using var other = new Host(second, () => true, _ => true);
Check(other.Observe(p1, first) && other.Stage == "native" && Hosts(p1).Single() == existing);
var extra = p1._activeRider.gameObject.AddComponent<Ability>();
Check(!other.Observe(p1, first) && extra.player == null);
other.Dispose();
Check(Hosts(p1).Single() == existing && existing.isActiveAndEnabled && extra.isActiveAndEnabled);
next.Dispose();
Check(Hosts(p1).Length == 0 && extra.isActiveAndEnabled && root.campaigns.Skip(1).All(c =>
    c.player1Appearance == default && c.player2Appearance == default && c.itemOfPowerStatuses.All(s => s == default)));
Console.WriteLine($"artifact host checks={checks}");
