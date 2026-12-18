using UnityEngine;
using Assets.Scripts.Rulers;
using Rewired;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;
using P = KingdomThreeIslands.Adapters.FiveIslandPlayer;

int checks = 0;
void Require(bool ok, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
{
    if (!ok) throw new InvalidOperationException($"Failed {checks} line {line}");
    checks++;
}

var owner = new V.Context(V.ModeId, Guid.NewGuid(), 1, 42, "selected");
var voyage = V.Start(owner, 1, new(V.Technology.Wood, "selected"));
var world = Managers._Inst;
var one = world.kingdom.playerOne;
var two = world.kingdom.playerTwo;
var keyboard = ReInput.players.inputs[1];
var pad = ReInput.players.inputs[0];
world.game._currentControllable = one;
world.game._secondaryControllable = two;
world.game._rewired = keyboard;
world.game._secondRewired = pad;
keyboard.controllers.hasKeyboard = true;
var stick = new Stick();
pad.controllers.Joysticks.Add(stick);
var map = stick.mapping;
bool valid = true;
using var session = new P(voyage, () => valid, _ => { });
Require(session.Activate() && !session.Activate());

(MiriamRulerAbility Ruler, SteedAbility Mount, Rulers.ItemBasedRulerAbility Item) Equip(Player p)
{
    var q = new MiriamRulerAbility { player = p };
    var w = new SteedAbility { _steed = p.steed, _rider = p };
    var e = new Rulers.ItemBasedRulerAbility { player = p, _rider = p._activeRider, CurrentItem = new() { _player = p } };
    p.steed.Rider = p;
    p.steed.activeRider = p._activeRider;
    q.controllerInput = e.controllerInput = p == one ? keyboard : pad;
    p.steed.steedAbilities = [w];
    p._activeRider.children = [q, e];
    p.children = [q, e];
    return (q, w, e);
}
var a = Equip(one);
var b = Equip(two);
void Tick(params KeyCode[] keys)
{
    Time.frameCount++;
    Input.keys = keys;
    P.Receive(one, keyboard);
    P.Receive(two, pad);
}
Tick(KeyCode.Q);
Require(session.Requests == 0);
Tick();
map.leftTrigger.value = .7f;
map.rightTrigger.value = 1;
Tick(KeyCode.Q, KeyCode.E, KeyCode.LeftShift);
Require(a.Ruler.calls == 1 && a.Item.calls == 0 && b.Mount.calls == 1 && session.Requests == 2);
P.Receive(one, keyboard);
map.leftTrigger.value = .45f;
Tick(KeyCode.Q);
map.leftTrigger.value = .95f;
Tick(KeyCode.Q);
Require(session.Requests == 2);
map.leftTrigger.value = .2f;
Tick();
map.leftBumper.value = true;
Tick(KeyCode.W);
Require(a.Mount.calls == 1 && b.Ruler.calls == 1 && session.Requests == 4);
map.leftBumper.value = false;
Tick();
map.rightBumper.value = true;
Tick(KeyCode.E);
Require(a.Item.calls == 1 && b.Item.calls == 1 && session.Requests == 6);
Require(session.Hint(1).Contains("LB") && session.Hint(0).Contains("Q"));
map.rightBumper.value = false;
Tick();
foreach (var (disable, restore) in new (Action, Action)[] {
    (() => Application.isFocused = false, () => Application.isFocused = true),
    (() => Time.timeScale = 0, () => Time.timeScale = 1),
    (() => valid = false, () => valid = true),
    (() => one.hasLocalAuthority = false, () => one.hasLocalAuthority = true),
    (() => world.game._secondRewired = keyboard, () => world.game._secondRewired = pad),
    (() => world.game._rewired = pad, () => world.game._rewired = keyboard),
    (() => world.game._currentControllable = null, () => world.game._currentControllable = one),
    (() => world.game._secondaryControllable = one, () => world.game._secondaryControllable = two),
    (() => one.steed.activeRider = two._activeRider, () => one.steed.activeRider = one._activeRider),
    (() => NetworkBigBoss.IsOnline = true, () => NetworkBigBoss.IsOnline = false),
    (() => NetworkBigBoss.IsClientPresent = true, () => NetworkBigBoss.IsClientPresent = false),
    (() => pad.controllers.hasKeyboard = true, () => pad.controllers.hasKeyboard = false),
    (() => world.game.blocked = true, () => world.game.blocked = false),
    (() => world.game.currentLand++, () => world.game.currentLand--),
    (() => BiomeHolder.inst.BiomeIndex++, () => BiomeHolder.inst.BiomeIndex--),
    (() => one.hasCrown = false, () => one.hasCrown = true),
    (() => one.IsPetrified = true, () => one.IsPetrified = false),
    (() => one.TunnelInput = true, () => one.TunnelInput = false),
    (() => one.isOnBoat = true, () => one.isOnBoat = false)
})
{
    int requests = session.Requests;
    disable();
    Tick(KeyCode.Q);
    restore();
    Tick(KeyCode.Q);
    Require(session.Requests == requests);
    Tick();
    Tick(KeyCode.Q);
    Require(session.Requests == requests + 1);
    Tick();
}
foreach (var (key, disable, restore) in new (KeyCode, Action, Action)[] {
    (KeyCode.Q, () => a.Ruler.nextActivationTime = 12, () => a.Ruler.nextActivationTime = 0),
    (KeyCode.Q, () => a.Ruler.allowed = false, () => a.Ruler.allowed = true),
    (KeyCode.Q, () => a.Ruler.controllerInput = pad, () => a.Ruler.controllerInput = keyboard),
    (KeyCode.Q, () => a.Ruler.controllerInput = null, () => a.Ruler.controllerInput = keyboard),
    (KeyCode.Q, () => one._activeRider.children.Remove(a.Ruler), () => one._activeRider.children.Add(a.Ruler)),
    (KeyCode.E, () => a.Item.controllerInput = null, () => a.Item.controllerInput = keyboard),
    (KeyCode.Q, () => a.Ruler.player = two, () => a.Ruler.player = one),
    (KeyCode.Q, () => one.model = MonarchType.King, () => one.model = MonarchType.Miriam),
    (KeyCode.W, () => a.Mount.IsAutomaticAbility = true, () => a.Mount.IsAutomaticAbility = false),
    (KeyCode.W, () => a.Mount.IsAbilityReady = false, () => a.Mount.IsAbilityReady = true),
    (KeyCode.W, () => a.Mount._rider = two, () => a.Mount._rider = one),
    (KeyCode.W, () => one.steed.Stamina = 1, () => one.steed.Stamina = 10),
    (KeyCode.E, () => a.Item.CurrentItem.remaining = 1, () => a.Item.CurrentItem.remaining = 0),
    (KeyCode.E, () => a.Item.CurrentItem._player = two, () => a.Item.CurrentItem._player = one),
    (KeyCode.E, () => one.equippedItemOfPower = ItemOfPower.ItemType.None, () => one.equippedItemOfPower = ItemOfPower.ItemType.ThorItem)
})
{
    int requests = session.Requests;
    disable();
    Tick(key);
    restore();
    Tick(key);
    Require(session.Requests == requests);
    Tick();
}
int swapped = session.Requests;
world.game._currentControllable = two;
world.game._secondaryControllable = one;
int aBinds = a.Ruler.binds, bBinds = b.Ruler.binds;
void Swapped(params KeyCode[] keys)
{
    Time.frameCount++;
    Input.keys = keys;
    P.Receive(two, keyboard);
    P.Receive(one, pad);
}
map.leftBumper.value = true;
Swapped(KeyCode.W);
Require(session.Requests == swapped);
Require(a.Ruler.binds == aBinds + 1 && b.Ruler.binds == bBinds + 1 &&
    a.Ruler.controllerInput == pad && b.Ruler.controllerInput == keyboard);
map.leftBumper.value = false;
Swapped();
int beforeQ = a.Ruler.calls, beforeW = b.Mount.calls;
map.leftBumper.value = true;
Swapped(KeyCode.W);
Require(a.Ruler.calls == beforeQ + 1 && b.Mount.calls == beforeW + 1 && session.Requests == swapped + 2);
map.leftBumper.value = false;
world.game._currentControllable = one;
world.game._secondaryControllable = two;
Tick();
Require(a.Ruler.controllerInput == keyboard && b.Ruler.controllerInput == pad);
int initial = session.Requests;
keyboard.controllers.Joysticks.Add(stick);
map.rightBumper.value = true;
Tick();
keyboard.controllers.Joysticks.Clear();
Tick();
Require(session.Requests == initial);
map.rightBumper.value = false;
Tick();
stick.isConnected = false;
map.leftBumper.value = true;
Tick();
stick.isConnected = true;
Tick();
Require(session.Requests == initial);
map.leftBumper.value = false;
Require(!session.TryMiriamDrill(one) && !session.TryMiriamDrill(two));
two.isActiveAndEnabled = false;
Tick();
Require(!session.TryMiriamDrill(two));
a.Ruler.simulate = true;
int pools = world.pools.created;
Tick(KeyCode.Q);
Require(a.Ruler.effects == 1 && a.Ruler.torchObject == one._activeRider.torch);
Require(a.Ruler._recoverEventBroadcaster != null && b.Ruler.torchObject != a.Ruler.torchObject);
a.Ruler.animator.runtimeAnimatorController = a.Ruler.altAnimator;
a.Ruler.torchAnimator.runtimeAnimatorController = a.Ruler.altTorchAnimator;
float deadline = a.Ruler.nextActivationTime;
Tick();
Time.time = deadline - 1;
Tick(KeyCode.Q);
Require(a.Ruler.effects == 1 && a.Ruler.indicatorsStopped == 0 && a.Ruler.nextActivationTime == deadline);
Tick();
Time.time = deadline + 1;
Tick(KeyCode.Q);
Require(a.Ruler.effects == 1 && a.Ruler.indicatorsStopped == 0);
Tick();
Time.time = deadline + 2;
Tick(KeyCode.Q);
Require(a.Ruler.effects == 2 && a.Ruler.indicatorsStopped == 1 && a.Ruler.nextActivationTime == Time.time + 8);
Require(a.Ruler.animator.runtimeAnimatorController == a.Ruler.originalAnimation &&
    a.Ruler.torchAnimator.runtimeAnimatorController == a.Ruler.originalTorchAnimation);
Require(world.pools.created == pools && b.Ruler.indicatorsStopped == 0);
Tick();
Pool.Registry.Clear();
Time.time += 12;
a.Ruler.isCooldownAnimationOver = true;
Tick(KeyCode.Q);
Require(a.Ruler.effects == 3 && a.Ruler.indicatorsStopped == 1 && world.pools.created == pools + 1);
Tick();
initial = session.Requests;
a.Ruler.cancel = true;
a.Ruler.nextActivationTime = 1000;
Require(!session.TryMiriamDrill(one) && a.Ruler.cancels == 0);
Tick(KeyCode.Q);
Require(a.Ruler.cancels == 1);
Tick();
a.Ruler.cancel = false;
Require(!session.TryMiriamDrill(one));
Time.time = 1002;
Require(session.TryMiriamDrill(one) && !session.TryMiriamDrill(one));
Time.time += 10;
Require(session.TryMiriamDrill(one) && a.Ruler.effects == 5 && a.Ruler.cancels == 1);
session.Dispose();
Tick(KeyCode.E);
Require(session.Requests == initial + 3 && !session.Activate() && !session.TryMiriamDrill(one));
Console.WriteLine($"{checks} player runtime checks passed");
