using System.Reflection;
using UnityEngine;
using Hammer = KingdomThreeIslands.Adapters.FiveIslandHammer;
using Host = Rulers.ItemBasedRulerAbility;

const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
typeof(Hammer).GetField("thread", flags)!.SetValue(null, Environment.CurrentManagedThreadId);
int checks = 0;
bool current = true;
void Check(bool value)
{
    if (!value) throw new InvalidDataException($"Failed assertion {checks + 1}");
    checks++;
}
bool Cast(Host h) => Hammer.TryActivate(h, h.player, h.controllerInput, () => current, _ => { });
static Hammer Bridge(Host h) => h.animator.gameObject.GetComponent<Hammer>()!;
Host Start()
{
    current = true;
    Managers._Inst = new();
    Pool.Registry.Clear();
    return new(Managers._Inst.kingdom.playerOne);
}

var a = Start();
var b = new Host(Managers._Inst.kingdom.playerTwo);
Check(Cast(a) && Cast(b) && !Cast(a));
Check(Managers._Inst.pools.created == 1 && Pool.Registry.ContainsKey(((ThorItem)a.CurrentItem)._lightningStrikePrefab.gameObject));
Bridge(b).LateUpdate();
Bridge(b).OnAnimUseItem();
Check(b.uses == 1 && a.uses == 0);
Bridge(a).OnAnimUseItem();
Bridge(a).LateUpdate();
Check(a.uses == 1 && b.uses == 1);
a._isAbilityAnimationRunning = false;
Check(!Cast(a) && a.CurrentItem.remaining == 8);
a.CurrentItem.remaining = 0;
a.nextActivationTime = 20;
Check(!Cast(a) && a.nextActivationTime == 20);
Time.timeSinceLevelLoad = 20;
Check(Cast(a));
Bridge(a).LateUpdate();
Check(a.uses == 2);

foreach (Action<Host> invalidate in new Action<Host>[] {
    h => current = false, h => h.controllerInput = new(), h => h.player.steed = new(),
    h => h.player.model++, h => h.player.steed.activeRider = new(), h => h.CurrentItem = null!,
    h => h.CurrentItem._player = Managers._Inst.kingdom.playerTwo,
    h => h.player.equippedItemOfPower = ItemOfPower.ItemType.None, h => h.isActiveAndEnabled = false,
    h => h._channelingStarted = true, h => h._isAbilityAnimationRunning = false,
    h => Managers._Inst.kingdom.playerTwo.isActiveAndEnabled = false, h => Time.frameCount++,
    h => Bridge(h).OnDisable(), h => Pool.Registry.Clear()
})
{
    var host = Start();
    Check(Cast(host));
    invalidate(host);
    Bridge(host).LateUpdate();
    Bridge(host).OnAnimUseItem();
    Check(host.uses == 0);
}

foreach (Action<Host> reject in new Action<Host>[] {
    h => current = false, h => h.gameObject.name = "Native", h => h.transform.parent = null,
    h => h.cancel = true, h => h.ready = false, h => h.CurrentItem.ready = false,
    h => h.nextActivationTime = float.NaN, h => h.CurrentItem.remaining = float.NaN,
    h => h._channelingStarted = true, h => h.CurrentItem = new ItemOfPower(),
    h => ((ThorItem)h.CurrentItem)._lightningStrikePrefab = new(),
    h => Managers._Inst.pools.isActiveAndEnabled = false
})
{
    var host = Start();
    reject(host);
    Check(!Cast(host) && host.activations == 0 && Bridge(host) == null);
}

var immediate = Start();
immediate.duringActivate = () =>
{
    typeof(Hammer).GetMethod("Consumed", flags)!.Invoke(null, [immediate]);
    immediate.OnAnimUseItem();
};
Check(Cast(immediate));
Bridge(immediate).LateUpdate();
Check(immediate.uses == 1);

var error = Start();
error.duringActivate = () => throw new InvalidOperationException();
Check(!Cast(error));
Bridge(error).LateUpdate();
Check(error.uses == 0);
error.duringActivate = null;
error._isAbilityAnimationRunning = false;
error.duringEvent = () => throw new InvalidOperationException();
Check(Cast(error));
Bridge(error).OnAnimUseItem();
Bridge(error).LateUpdate();
Check(error.uses == 1);
Console.WriteLine($"Hammer runtime PASS ({checks} assertions)");
