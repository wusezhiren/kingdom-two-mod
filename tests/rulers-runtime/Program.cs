using V = KingdomThreeIslands.Models.FiveIslandVoyage;
using R = KingdomThreeIslands.Adapters.FiveIslandRulers;
int checks = 0;
void Check(bool ok, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
{
    if (!ok) throw new InvalidOperationException($"Failed {checks} line {line}");
    checks++;
}
var owner = new V.Context(V.ModeId, Guid.NewGuid(), 1, 4, "selected");
var voyage = V.Start(owner, 1, new(V.Technology.Wood, "selected"));
var p1 = Managers._Inst.kingdom.playerOne;
var p2 = Managers._Inst.kingdom.playerTwo;
var root = GlobalSaveData._loaded;
var campaign = root.campaigns[0];
bool verified = false;
var r = new R(voyage, () => verified);
Check(!r.TryStart(p1));
verified = true;
foreach (var (disable, restore) in new (Action, Action)[] {
    (() => p1.hasLocalAuthority = false, () => p1.hasLocalAuthority = true),
    (() => p1.hasCrown = false, () => p1.hasCrown = true),
    (() => p1.steed.Rider = p2, () => p1.steed.Rider = p1),
    (() => Managers._Inst.game.currentLand++, () => Managers._Inst.game.currentLand--),
    (() => NetworkBigBoss.IsOnline = true, () => NetworkBigBoss.IsOnline = false),
    (() => NetworkBigBoss.IsClientPresent = true, () => NetworkBigBoss.IsClientPresent = false),
    (() => BiomeHolder.inst.enabled = false, () => BiomeHolder.inst.enabled = true),
    (() => RiderData.blocked = true, () => RiderData.blocked = false),
    (() => IslandSaveData.isSavingGame = true, () => IslandSaveData.isSavingGame = false),
    (() => IslandSaveData.poppingObjectsToScene = true, () => IslandSaveData.poppingObjectsToScene = false),
    (() => p1.fail = true, () => p1.fail = false)
})
{
    disable();
    Check(!r.TryStart(p1));
    restore();
    Check(p1.model == MonarchType.King && p1.steed._steedRiders.Count == 1 &&
        p1.steed._riderObjectPairs.Count == 1 && p1.steed.activeRider == p1._activeRider);
}
Check(r.TryStart(p1) && r.TryStart(p2));
Check(!r.TryStart(p1) && !r.TryStart(p2));
Check(p1._activeRider != p2._activeRider && p1._activeRider.skill.player == p1 && p2._activeRider.skill.player == p2);
Check(RiderData.Inst.last!.skill.player == null && campaign.player1Appearance.model == MonarchType.King);
Check(!r.TrySelected(p1, root.campaigns[1]));
campaign.player1Appearance = new(MonarchType.Gebel);
Check(!r.TrySelected(p1, campaign));
campaign.status = new(Player.LockState.Locked);
Check(!r.TrySelected(p1, campaign));
campaign.status = new(Player.LockState.Unlocked);
root._currentCampaign = 1;
Check(!r.TrySelected(p1, campaign));
root._currentCampaign = 0;
root._currentChallenge = 2;
Check(!r.TrySelected(p1, campaign));
root._currentChallenge = 0;
foreach (var model in new[] { MonarchType.Gebel, MonarchType.Alfred, MonarchType.Zangetsu, MonarchType.Miriam })
{
    campaign.player1Appearance = new(model);
    Check(r.TrySelected(p1, campaign) && p1.model == model && p2.model == MonarchType.Miriam);
    Check(p1._activeRider.skill.player == p1 && p1._activeRider.skill.controllerInput == p1);
    if (model == MonarchType.Gebel) Check(((GebelRulerAbility)p1._activeRider.skill).steed == p1.steed);
}
Check(p1.steed._steedRiders.Count == 5 && p2.steed._steedRiders.Count == 2);
int host = KingdomThreeIslands.Core.ProfileDrill.TestHost(voyage);
Console.WriteLine($"{checks} ruler runtime checks and {host} player host checks passed");
