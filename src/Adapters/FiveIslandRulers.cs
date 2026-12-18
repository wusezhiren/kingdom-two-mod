using UnityEngine;
using Object = UnityEngine.Object;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;

namespace KingdomThreeIslands.Adapters;

// Host verifies the dedicated session and either fresh start or a completed native
// selection. This adapter never edits a campaign, unlock table, shop or shared asset.
internal sealed class FiveIslandRulers(V voyage, Func<bool> verified)
{
    private readonly int thread = Environment.CurrentManagedThreadId;
    private readonly bool[] started = new bool[2];
    private readonly record struct Binding(IntPtr Player, IntPtr Steed, IntPtr Rider, MonarchType Current,
        MonarchType Selected, bool Unlocked);
    private readonly Binding?[] observed = new Binding?[2];
    private readonly int[] attempts = new int[2], next = new int[2];
    private bool busy;
    internal string Stage { get; private set; } = "idle";
    internal bool TryStart(Player player) => Apply(player, null);
    internal bool TrySelected(Player player, CampaignSaveData campaign) =>
        campaign != null && Apply(player, campaign);

    internal void Forget(int index)
    {
        observed[index] = null;
        attempts[index] = next[index] = 0;
    }

    // No changes on steady frames. A changed steed, recovered crown or new player
    // instance needs its own native rider. Retry transient setup only a few times.
    internal void Observe(Player p, CampaignSaveData campaign, Action<string> trace)
    {
        if (thread != Environment.CurrentManagedThreadId || busy || p == null || p.playerId is not (0 or 1)) return;
        int index = p.playerId;
        if (!p.hasCrown || p.steed == null || p._activeRider == null)
        {
            Forget(index);
            return;
        }
        if (p.isOnBoat || p.isInteractingWithTeleporter || p.IsPetrified || p.TunnelInput) return;
        MonarchType selected = index == 0 ? campaign.player1Appearance.model : campaign.player2Appearance.model;
        bool unlocked = selected is MonarchType.Gebel or MonarchType.Alfred or MonarchType.Zangetsu &&
            campaign.GetRulerStatus(selected).lockState == Player.LockState.Unlocked;
        Binding Read() => new(p.Pointer, p.steed.Pointer, p._activeRider.Pointer, p.model, selected, unlocked);
        var key = Read();
        if (observed[index] != key)
        {
            Forget(index);
            observed[index] = key;
        }
        if (attempts[index] >= 3 || Time.frameCount < next[index] || !verified()) return;
        attempts[index]++;
        next[index] = Time.frameCount + 30;
        bool applied = TrySelected(p, campaign);
        if (applied)
        {
            observed[index] = Read();
            attempts[index] = 3;
        }
        trace($"ruler selected={applied} stage={Stage} player={index + 1}");
    }

    private bool Apply(Player p, CampaignSaveData? campaign)
    {
        if (busy || thread != Environment.CurrentManagedThreadId) return false;
        busy = true;
        try
        {
            Stage = "session";
            voyage.RequireActiveIsland(voyage.Capture().Owner, voyage.Current);
            if (p == null || p.playerId is not (0 or 1)) return false;
            int id = p.playerId;
            var world = Managers._Inst;
            var steed = p.steed;
            bool Current() => verified() && world == Managers._Inst && world.game.currentLand == voyage.Current - 1 &&
                world.game.InPlayableState && world.game.state == Game.State.Playing &&
                !NetworkBigBoss.IsOnline && !NetworkBigBoss.IsClientPresent && !Level.isGenerating &&
                !IslandSaveData.isSavingGame && !IslandSaveData.poppingObjectsToScene &&
                !ProgramDirector.reloadingAfterLoadFailure && BiomeHolder.inst.BiomeIndex == BiomeHolder.OakAndBirchBiomeIndex &&
                p != null && p.isActiveAndEnabled && p.hasLocalAuthority && p.hasCrown && p.playerId == id &&
                (id == 0 ? world.kingdom.playerOne : world.kingdom.playerTwo) == p &&
                p.steed == steed && steed != null && steed.isActiveAndEnabled && steed.Rider == p &&
                p.gameObject.scene.handle == world._level.gameObject.scene.handle &&
                steed.gameObject.scene.handle == p.gameObject.scene.handle;
            if (!Current()) return false;
            Stage = "eligibility";
            MonarchType model = MonarchType.Miriam;
            if (campaign == null)
            {
                if (started[id] || voyage.Current != 1 || voyage.VisitedCount != 1 ||
                    voyage.At(1) != new V.Island(1, false, "")) return false;
            }
            else
            {
                var root = GlobalSaveData._loaded;
                if (root == null || root._currentCampaign != 0 || root._currentChallenge != 0 ||
                    root.campaigns.Count != 10 || root.campaigns[0].Pointer != campaign.Pointer ||
                    campaign.challengeId != 0 || campaign.currentLand != voyage.Current - 1) return false;
                model = id == 0 ? campaign.player1Appearance.model : campaign.player2Appearance.model;
                // Classic skins are the native placeholders for the dedicated starting
                // monarch. Rebind only these on restart; never replace a locked choice.
                if (model is MonarchType.King or MonarchType.Queen or MonarchType.Prince or
                    MonarchType.Princess or MonarchType.Hooded) model = MonarchType.Miriam;
                if (model is not (MonarchType.Miriam or MonarchType.Gebel or MonarchType.Alfred or MonarchType.Zangetsu) ||
                    model != MonarchType.Miriam && campaign.GetRulerStatus(model).lockState != Player.LockState.Unlocked)
                    return false;
            }
            Stage = "access";
            if (!BiomeHolder.inst.IsBiomeEnabledForCampaign(BiomeHolder.DeadlandsBiomeIndex) ||
                RiderData.TryGetRiderDLC(model, out _)) return false;
            Stage = "rider";
            var pairs = steed._riderObjectPairs;
            var riders = steed._steedRiders;
            var old = p._activeRider;
            var previous = p.model;
            if (old == null || old != steed.activeRider || old.riderModel != previous ||
                pairs == null || riders == null || steed.riderAnchor == null) return false;
            GameObject? staging = null;
            Rider? copy = null;
            bool changed = false, registered = false, listed = false;
            try
            {
                Rider rider;
                if (pairs.TryGetValue(model, out var visual))
                {
                    rider = visual.GetComponent<Rider>();
                    if (rider == null || !riders.Contains(rider) || !rider.transform.IsChildOf(steed.transform)) return false;
                }
                else
                {
                    foreach (var other in riders)
                        if (other != null && other.riderModel == model) return false;
                    Stage = "prefab";
                    var prefab = RiderData.Inst.GetRiderPrefab(model);
                    if (prefab == null || prefab.gameObject.scene.IsValid() || prefab.riderModel != model) return false;
                    staging = new GameObject("FiveIslandRider");
                    staging.SetActive(false);
                    copy = rider = Object.Instantiate(prefab, staging.transform, false);
                    rider.gameObject.SetActive(false);
                    rider.transform.SetParent(steed.riderAnchor, false);
                }
                Stage = "ability";
                if (rider.riderModel != model || rider != old && rider.gameObject.activeSelf) return false;
                var ability = rider.GetComponentsInChildren<RulerAbility>(true)
                    .Single(a => a.GetIl2CppType().Name == model + "RulerAbility");
                var animator = rider.Animator ?? rider.GetComponentInChildren<Animator>(true);
                if (animator == null || ability.player != null && ability.player != p || !Current()) return false;
                if (copy != null)
                {
                    riders.Add(rider);
                    listed = true;
                    pairs.Add(model, rider.gameObject);
                    registered = true;
                }
                Stage = "bind";
                ability.player = p;
                ability.animator = animator;
                if (ability.TryCast<GebelRulerAbility>() is { } gebel) gebel.steed = steed;
                ability.UpdateControllerInput();
                if (old != rider)
                {
                    Stage = "select";
                    changed = true;
                    p.model = model;
                    p._activeRider = rider;
                    steed.SetActiveRiderVisual(model);
                    p.SetupPlayerModel();
                    p.ResetAnimRefs();
                }
                Stage = "check";
                if (!Current() || p.model != model || p._activeRider != rider || steed.activeRider != rider ||
                    !rider.gameObject.activeInHierarchy || !ability.isActiveAndEnabled || ability.player != p ||
                    ability.controllerInput == null) return false;
                if (ability.TryCast<Assets.Scripts.Rulers.MiriamRulerAbility>() is { } miriam)
                {
                    Stage = "ice";
                    if (!FiveIslandPlayerEffects.Prepare(miriam, rider))
                    {
                        Stage += "-" + FiveIslandPlayerEffects.Stage;
                        return false;
                    }
                }
                started[id] = true;
                Stage = "ready";
                return true;
            }
            finally
            {
                if (Stage != "ready")
                {
                    if (changed && p != null && steed != null && steed.Rider == p && old != null)
                    {
                        p.model = previous;
                        p._activeRider = old;
                        steed.SetActiveRiderVisual(previous);
                        p.ResetAnimRefs();
                    }
                    if (registered) pairs.Remove(model);
                    if (listed) riders.Remove(copy!);
                    if (copy != null) Object.Destroy(copy.gameObject);
                }
                if (staging != null) Object.Destroy(staging);
            }
        }
        catch (Exception e)
        {
            if (Stage == "ice") Stage += "-" + FiveIslandPlayerEffects.Stage + "-" + e.GetType().Name;
            return false;
        }
        finally { busy = false; }
    }
}
