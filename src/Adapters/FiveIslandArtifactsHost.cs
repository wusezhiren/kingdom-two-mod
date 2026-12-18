using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using Ability = Rulers.ItemBasedRulerAbility;
using Item = ItemOfPower.ItemType;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;

namespace KingdomThreeIslands.Adapters;

// One lifetime per authenticated arrival. The owner supplies the same live session
// guard as the controls and the result of the native DLC check for this session.
internal sealed class FiveIslandArtifactsHost(V voyage, Func<bool> verified, Func<DlcType, bool> installed) : IDisposable
{
    private sealed record Host(Player Player, GameObject Root, GameObject Holder, Ability Ability)
    {
        internal readonly Dictionary<Item, Lookup> Prepared = new();
    }
    private sealed record Lookup(FiveIslandArtifactsHost Session, Host Host, CampaignSaveData First,
        Level Level, Rider Rider, IntPtr Input, Item Item, ItemOfPower Source);
    [ThreadStatic] private static FiveIslandArtifactsHost? active;
    [ThreadStatic] private static Lookup? lookup;
    private readonly Host?[] owned = new Host?[2];
    private readonly int thread = Environment.CurrentManagedThreadId;
    private bool disposed, busy;
    internal string Stage { get; private set; } = "idle";

    // Preflight only. A successful result is NOT proof of quest completion or
    // permission to collect. Payment, reward and lock state stay entirely native.
    internal bool Prepare(Player p, CampaignSaveData first, Item reward) =>
        voyage.Current == 1 && Supported(reward) && Bind(p, first, reward);

    // A saved appearance alone must never be able to grant or select an item.
    internal bool Observe(Player p, CampaignSaveData first) => Bind(p, first, Item.None);

    // The classic player getter can stay empty until its ability has an item.
    // Only the owner of an authenticated, completed puzzle may rebuild that host.
    internal bool RestoreRecordedThor(Player p, CampaignSaveData first, Func<bool> completed) =>
        p != null && p.equippedItemOfPower == Item.None && completed != null &&
        Bind(p, first, Item.None, completed);

    private static bool Supported(Item type) => type is Item.ThorItem or Item.StaffOfRa;

    internal static void Install(Harmony hooks)
    {
        var equip = AccessTools.DeclaredMethod(typeof(Ability), nameof(Ability.SetRulerItemLocal), [typeof(Item)]);
        var resolve = AccessTools.DeclaredMethod(typeof(BiomeSpecificAssets),
            nameof(BiomeSpecificAssets.GetItemOfPowerByType), [typeof(Item)]);
        if (equip?.MetadataToken != 0x0600AF96 || resolve?.MetadataToken != 0x06001005 ||
            equip.Module.ModuleVersionId != new Guid("d964f0cf-e7b4-4161-8518-7b10090e5858") ||
            resolve.Module != equip.Module || equip.IsStatic || resolve.IsStatic || equip.ReturnType != typeof(void) ||
            resolve.ReturnType != typeof(ItemOfPower) || Harmony.GetPatchInfo(equip)?.Owners.Count > 0 ||
            Harmony.GetPatchInfo(resolve)?.Owners.Count > 0) throw new NotSupportedException();
        hooks.Patch(equip, prefix: new HarmonyMethod(typeof(FiveIslandArtifactsHost), nameof(BeginEquip)),
            finalizer: new HarmonyMethod(typeof(FiveIslandArtifactsHost), nameof(EndEquip)));
        hooks.Patch(resolve, postfix: new HarmonyMethod(typeof(FiveIslandArtifactsHost), nameof(Resolve)));
    }

    // The native setter can call back into another character's setter. Suppress the
    // outer lookup until the inner call returns, including exceptional exits.
    private static void BeginEquip(Ability __instance, Item __0, out Lookup? __state)
    {
        __state = lookup;
        lookup = null;
        if (active == null || !Supported(__0)) return;
        try
        {
            foreach (var host in active.owned)
                if (host != null && host.Ability == __instance && host.Prepared.TryGetValue(__0, out var match) &&
                    match.Session.CanResolve(match)) { lookup = match; break; }
        }
        catch (Exception) { lookup = null; }
    }

    private static void EndEquip(Lookup? __state) => lookup = __state;

    private static void Resolve(BiomeSpecificAssets __instance, Item __0, ref ItemOfPower? __result)
    {
        if (lookup is not { } match || match.Item != __0 || __result != null) return;
        try
        {
            if (__instance != null && __instance == BiomeHolder.inst.curBiomeAssets &&
                match.Session.CanResolve(match) && Source(__0) == match.Source)
                __result = match.Source;
        }
        catch (Exception) { }
    }

    private bool CanResolve(Lookup match)
    {
        if (busy || disposed || active != this || voyage.Current != 1 ||
            !installed(match.Item == Item.ThorItem ? DlcType.NorseLands : DlcType.Egypt)) return false;
        var h = match.Host;
        var a = h.Ability;
        var p = h.Player;
        if (p == null || p.playerId is not (0 or 1) || !ReferenceEquals(owned[p.playerId], h) ||
            !h.Prepared.TryGetValue(match.Item, out var current) || !ReferenceEquals(match, current) ||
            !Current(p, match.First, match.Level, match.Rider, p.playerId) ||
            InputFor(p)?.Pointer != match.Input || a == null || a != Find(p, match.Rider) ||
            h.Root.transform.parent != p.transform || h.Holder.transform.parent != h.Root.transform ||
            h.Holder.GetComponentsInChildren<ItemOfPower>(true).Length != 0 ||
            !a.isActiveAndEnabled || a.player != p || a._rider != match.Rider || a.animator != match.Rider.Animator ||
            a.controllerInput?.Pointer != match.Input || a._itemOfPowerHolder != h.Holder || a.CurrentItem != null ||
            a.CurrentItemType != Item.None && a.CurrentItemType != match.Item) return false;
        // Native setter ordering may expose either side of the same transition.
        var selected = p.playerId == 0 ? match.First.player1Appearance.rulerItem : match.First.player2Appearance.rulerItem;
        var statuses = match.First.itemOfPowerStatuses;
        return (selected == Item.None || selected == match.Item) &&
            (p.equippedItemOfPower == Item.None || p.equippedItemOfPower == match.Item) &&
            statuses != null && statuses.Length > (int)match.Item &&
            statuses[(int)match.Item].lockState is Player.LockState.Restricted or Player.LockState.Locked or Player.LockState.Unlocked &&
            statuses[(int)match.Item].lockState == match.First.GetRulerItemStatus(match.Item).lockState &&
            match.Source != null;
    }

    private static bool Matches(CampaignSaveData first, Player p, Item expected, bool prepare)
    {
        if (!Supported(expected) || first.itemOfPowerStatuses == null ||
            first.itemOfPowerStatuses.Length <= (int)expected) return false;
        var state = first.itemOfPowerStatuses[(int)expected].lockState;
        var selected = p.playerId == 0 ? first.player1Appearance.rulerItem : first.player2Appearance.rulerItem;
        return state == first.GetRulerItemStatus(expected).lockState && selected == p.equippedItemOfPower &&
            (prepare ? selected == Item.None && state is Player.LockState.Restricted or Player.LockState.Locked
                     : selected == expected && state == Player.LockState.Unlocked);
    }

    private bool Current(Player p, CampaignSaveData first, Level level, Rider rider, int index)
    {
        if (disposed || !verified() || disposed || first == null || p == null || level == null || rider == null)
            return false;
        var root = GlobalSaveData._loaded;
        var m = Managers._Inst;
        if (root == null || root._currentCampaign != 0 || root._currentChallenge != 0 ||
            root.campaigns.Count != 10 || root.campaigns[0].Pointer != first.Pointer ||
            first.Pointer == IntPtr.Zero || first.challengeId != 0 || first.maxIslands != V.Count ||
            first.currentLand != voyage.Current - 1 || first.biomeIndex != BiomeHolder.OakAndBirchBiomeIndex ||
            m == null || m._level != level || !level.isActiveAndEnabled || m.game.currentLand != first.currentLand ||
            m.game.state != Game.State.Playing || !m.game.InPlayableState || !m.game.IsPlayerControllable(p) ||
            ProgramDirector.state != ProgramDirector.State.RunningGame || ProgramDirector.reloadingAfterLoadFailure ||
            NetworkBigBoss.IsOnline || NetworkBigBoss.IsClientPresent || Level.isGenerating ||
            IslandSaveData.isSavingGame || IslandSaveData._currentlySavingIsland != null ||
            IslandSaveData.poppingObjectsToScene || BiomeHolder.inst.BiomeIndex != first.biomeIndex) return false;
        for (int i = 1; i < root.campaigns.Count; i++)
            if (root.campaigns[i]?.Pointer == first.Pointer) return false;
        int scene = level.gameObject.scene.handle;
        var other = index == 0 ? m.kingdom.playerTwo : m.kingdom.playerOne;
        return scene != 0 && SceneManager.GetActiveScene().handle == scene &&
            p.playerId == index && (index == 0 ? m.kingdom.playerOne : m.kingdom.playerTwo) == p &&
            p != other && p.isActiveAndEnabled && p.hasLocalAuthority && p.hasCrown &&
            !p.isOnBoat && !p.isInteractingWithTeleporter && !p.TunnelInput && !p.IsPetrified &&
            p.gameObject.scene.handle == scene && p.steed != null && p.steed.isActiveAndEnabled &&
            p.steed.gameObject.scene.handle == scene && p.steed.Rider == p && p.steed.activeRider == rider &&
            p._activeRider == rider && rider.riderModel == p.model && rider.gameObject.scene.handle == scene &&
            rider.gameObject.activeInHierarchy && rider.Animator != null && rider.Animator.isActiveAndEnabled &&
            (other == null || !other.isActiveAndEnabled || other.steed != p.steed && other._activeRider != rider);
    }

    private static Rewired.Player? InputFor(Player p)
    {
        var game = Managers._Inst.game;
        bool primary = game._currentControllable?.Pointer == p.Pointer;
        if (primary == (game._secondaryControllable?.Pointer == p.Pointer)) return null;
        var input = primary ? game._rewired : game._secondRewired;
        var peer = primary ? game._secondRewired : game._rewired;
        if (input == null || input.Pointer == IntPtr.Zero ||
            peer != null && (peer.Pointer == input.Pointer || peer.id == input.id) ||
            !Rewired.ReInput.isReady || Rewired.ReInput.players.GetPlayer(input.id)?.Pointer != input.Pointer)
            return null;
        return input;
    }

    // Read only the official source for the requested DLC. Never initialize or
    // append to the active biome's item list or _itemOfPowerPairs.
    private static ItemOfPower? Source(Item type)
    {
        int biome = type == Item.ThorItem ? BiomeHolder.NorselandsBiomeIndex : BiomeHolder.EgyptBiomeIndex;
        var biomes = BiomeHolder.inst.biomeData;
        var items = biomes != null && biome >= 0 && biome < biomes.Length
            ? biomes[biome]?.biomeSpecificAssets?.itemsOfPower : null;
        ItemOfPower? source = null;
        if (items != null)
            foreach (var item in items)
            {
                if (item == null || item.itemType != type) continue;
                if (source != null) return null;
                source = item;
            }
        if (source == null)
        {
            string path = type == Item.ThorItem ? "ThorItem" : "egypt/StaffofRa";
            source = Resources.Load<GameObject>("Prefabs/ItemsOfPower/" + path)?.GetComponent<ItemOfPower>();
        }
        if (source == null || source.gameObject.scene.IsValid() || source.itemType != type || source._player != null ||
            source.GetComponentsInChildren<ItemOfPower>(true).Length != 1 ||
            source.GetComponentsInChildren<Persistent>(true).Length != 0 ||
            source.GetComponentsInChildren<Payable>(true).Length != 0 ||
            (type == Item.ThorItem ? source.TryCast<ThorItem>() == null : source.TryCast<StaffOfRa>() == null))
            return null;
        return source;
    }

    private static Ability? Find(Player p, Rider rider)
    {
        Ability? found = null;
        // Other, inactive steed skins have their own native item abilities.
        // Only the current rider and active player hosts can handle this input.
        foreach (var candidate in p.GetComponentsInChildren<Ability>(false)
                     .Concat(rider.GetComponentsInChildren<Ability>(true)))
        {
            if (candidate == null || found != null && found != candidate) throw new InvalidDataException();
            found = candidate;
        }
        return found;
    }

    private static bool Bound(Ability a, Player p, Rider rider, Rewired.Player input, Item selected)
    {
        if (a == null || !a.isActiveAndEnabled || a.player != p || a._rider != rider ||
            a.animator != rider.Animator || a.controllerInput?.Pointer != input.Pointer ||
            a._itemOfPowerHolder == null || !a._itemOfPowerHolder.activeInHierarchy ||
            !a._itemOfPowerHolder.transform.IsChildOf(a.transform) || a.CurrentItemType != selected)
            return false;
        var items = a._itemOfPowerHolder.GetComponentsInChildren<ItemOfPower>(true);
        return selected == Item.None ? a.CurrentItem == null && items.Length == 0 :
            items.Length == 1 && a.CurrentItem != null && items[0] == a.CurrentItem &&
            a.CurrentItem.isActiveAndEnabled && a.CurrentItem.itemType == selected && a.CurrentItem._player == p;
    }

    private bool Bind(Player p, CampaignSaveData first, Item reward, Func<bool>? completed = null)
    {
        if (disposed || busy || Environment.CurrentManagedThreadId != thread) return false;
        busy = true;
        GameObject? staging = null;
        int attaching = -1;
        try
        {
            Stage = "session";
            voyage.RequireActiveIsland(voyage.Capture().Owner, voyage.Current);
            if (p == null || p.playerId is not (0 or 1)) return false;
            int index = p.playerId;
            // A rejected recheck must revoke the old lookup even if the transient
            // failure disappears before the next native equipment callback.
            if (owned[index] is { } prior && prior.Player == p && reward != Item.None)
                prior.Prepared.Remove(reward);
            var level = Managers._Inst._level;
            var rider = p._activeRider;
            if (!Current(p, first, level, rider, index)) return false;
            Stage = "selection";
            bool prepare = reward != Item.None;
            if (prepare && active != null && active != this) return false;
            Item expected = prepare ? reward : completed != null ? Item.ThorItem : p.equippedItemOfPower;
            Item selected = prepare ? Item.None : expected;
            bool Selection()
            {
                if (completed == null) return Matches(first, p, expected, prepare);
                var statuses = first.itemOfPowerStatuses;
                return completed() && p.equippedItemOfPower is Item.None or Item.ThorItem &&
                    first.player1Appearance.rulerItem == (index == 0 ? Item.ThorItem : Item.None) &&
                    first.player2Appearance.rulerItem == (index == 1 ? Item.ThorItem : Item.None) &&
                    statuses != null && statuses.Length > (int)Item.ThorItem &&
                    statuses[(int)Item.ThorItem].lockState == Player.LockState.Unlocked &&
                    first.GetRulerItemStatus(Item.ThorItem).lockState == Player.LockState.Unlocked;
            }
            if (!Selection()) return false;
            Stage = "access";
            var dlc = expected == Item.ThorItem ? DlcType.NorseLands : DlcType.Egypt;
            var input = InputFor(p);
            if (input == null || !installed(dlc)) return false;
            bool Valid() => installed(dlc) && Current(p, first, level, rider, index) &&
                InputFor(p)?.Pointer == input.Pointer && Selection();
            Stage = "template";
            var source = Source(expected);
            if (source == null || !Valid()) return false;
            Stage = "host";
            var previous = owned[index];
            var a = Find(p, rider);
            Stage = "owner";
            if (previous != null && previous.Root != null &&
                (previous.Player != p || previous.Root.transform.parent != p.transform ||
                    previous.Ability != a || a == null || a._itemOfPowerHolder != previous.Holder ||
                    previous.Holder.transform.parent != previous.Root.transform)) return false;
            if (a != null && previous?.Ability != a)
            {
                Stage = "existing";
                // An existing native host is never rewritten, disabled or destroyed.
                if (prepare || !Bound(a, p, rider, input, selected) || !Valid()) return false;
                Stage = "native";
                return true;
            }
            if (a == null)
            {
                Stage = "create";
                var torch = rider.torch;
                if (torch == null || !torch.transform.IsChildOf(rider.transform) ||
                    torch.scene.handle != rider.gameObject.scene.handle) return false;
                staging = new GameObject("FiveIslandArtifactHost");
                staging.SetActive(false);
                staging.transform.SetParent(p.transform, false);
                var holder = new GameObject("ItemOfPowerHolder");
                holder.transform.SetParent(staging.transform, false);
                a = staging.AddComponent<Ability>();
                a._itemOfPowerHolder = holder;
                a.player = p;
                a._rider = rider;
                a.animator = rider.Animator;
                // The native OnEnable calls SetupRulerTorch before the host is
                // indexed. Provide this rider's torch before activating our clone.
                a.torchObject = torch;
                if (staging.scene.handle != level.gameObject.scene.handle || !Valid()) return false;
                Stage = "enable";
                staging.SetActive(true);
                if (!Valid() || a.player != null && a.player != p || a.CurrentItem != null ||
                    a.CurrentItemType != Item.None) return false;
                // OnEnable can reset these references to the default rider.
                a._itemOfPowerHolder = holder;
                previous = new(p, staging, holder, a);
            }
            if (staging != null || a._rider != rider || a.animator != rider.Animator ||
                a.controllerInput?.Pointer != input.Pointer)
            {
                Stage = "input";
                if (a._channelingStarted || a._isAbilityAnimationRunning || a.player != null && a.player != p)
                    return false;
                a.player = p;
                a._rider = rider;
                a.animator = rider.Animator;
                if (rider.torch == null || !rider.torch.transform.IsChildOf(rider.transform)) return false;
                if (a.torchObject != rider.torch) a.SetupRulerTorch(rider.torch);
                a.UpdateControllerInput();
            }
            Stage = "readback";
            if (!Valid() || Find(p, rider) != a) return false;
            if (!prepare && a.CurrentItem == null)
            {
                Stage = "holder";
                if (!Bound(a, p, rider, input, Item.None) || a._channelingStarted ||
                    a._isAbilityAnimationRunning) return false;
                if (staging == null) attaching = index;
                var holder = a._itemOfPowerHolder;
                holder.SetActive(false);
                try
                {
                    var clone = Object.Instantiate(source, holder.transform, false);
                    clone._player = p;
                    a._itemOfPower = clone;
                    a.CurrentItemType = selected;
                    clone.gameObject.SetActive(true);
                }
                finally { holder.SetActive(true); }
            }
            Stage = "bound";
            if (!Bound(a, p, rider, input, selected) || !Valid() || previous == null || Find(p, rider) != a)
                return false;
            if (prepare)
            {
                if (active != null && active != this) return false;
                active = this;
                previous.Prepared[expected] = new(this, previous, first, level, rider, input.Pointer, expected, source);
            }
            else previous.Prepared.Clear();
            owned[index] = previous;
            staging = null;
            attaching = -1;
            Stage = prepare ? "empty" : "equipped";
            return true;
        }
        catch (Exception e) { Stage += "-" + e.GetType().Name; return false; }
        finally
        {
            try
            {
                if (staging != null) Release(staging);
                if (attaching >= 0) Forget(attaching);
            }
            finally { busy = false; }
        }
    }

    private static void Release(GameObject root)
    {
        try { root.SetActive(false); }
        finally { Object.Destroy(root); }
    }

    internal void Forget(int index)
    {
        if (Environment.CurrentManagedThreadId != thread) throw new InvalidOperationException();
        var host = owned[index];
        owned[index] = null;
        if (active == this && owned[0] == null && owned[1] == null) active = null;
        if (host != null && host.Root != null) Release(host.Root);
    }

    public void Dispose()
    {
        if (disposed) return;
        if (Environment.CurrentManagedThreadId != thread) throw new InvalidOperationException();
        disposed = true;
        try { Forget(0); }
        finally { Forget(1); }
    }
}
