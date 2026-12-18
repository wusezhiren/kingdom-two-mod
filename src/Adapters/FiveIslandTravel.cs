using System.Security.Cryptography;
using System.Text.Json;
using KingdomThreeIslands.Models;
using Identity = KingdomThreeIslands.Models.FiveIslandResumeIdentity.Identity;
using Native = KingdomThreeIslands.Models.FiveIslandNativeProgress;
using Site = KingdomThreeIslands.Models.FiveIslandLayout.Site;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;

namespace KingdomThreeIslands.Adapters;

// One authenticated, isolated UI1 session. The host owns the session lease, native save
// barrier and persistence receipts. Neither Preview nor Digest proves a save succeeded.
internal sealed class FiveIslandTravel
{
    private readonly Identity id;
    private readonly Func<bool> verified;
    private readonly int thread = Environment.CurrentManagedThreadId;
    private IntPtr root, row, sailingGame, purchase, targetIsland, confirmingMenu;
    private int confirmingLand;
    private CliffPortalState? destroying;
    private Level? caveLevel;
    private bool settling;
    private string marker;
    private int? selected;
    private int? boatLand;
    private double earliest;
    private Level? destination;
    private bool loaded, popped, released, zeroClockAllowed;
    private byte[] digest;
    internal V Current { get; private set; }
    internal byte[] Digest => (byte[])digest.Clone();
    internal V? Preview { get; private set; }
    internal FiveIslandGeneration? Generation { get; private set; }
    internal string Stage { get; private set; } = "idle";
    internal bool Returning => Preview != null && Current.At(Preview.Current).Visited;
    private int[]? returnGems;
    internal int[]? ReturnGems => (int[]?)returnGems?.Clone();
    internal V.ReturnInterval? LastReturn { get; private set; }
    internal bool Pending => selected.HasValue || sailingGame != IntPtr.Zero || purchase != IntPtr.Zero;

    internal FiveIslandTravel(Identity identity, V voyage, Func<bool> verified, bool fresh = false)
    {
        id = identity;
        this.verified = verified ?? throw new ArgumentNullException(nameof(verified));
        if (!voyage.Completed) voyage.RequireActiveIsland(id.Owner, voyage.Current);
        if (voyage.VisitedCount > 1 && voyage.ArrivalDay == null) throw new InvalidDataException();
        // Only the start selector's empty first island can be live before the native
        // clock advances. A restart, arrival or rewind to zero is never a fresh start.
        zeroClockAllowed = fresh && voyage is { Current: 1, VisitedCount: 1, ArrivalDay: null, Completed: false } &&
            voyage.At(1) == new V.Island(1, false, "");
        if (fresh && !zeroClockAllowed) throw new InvalidDataException();
        Current = voyage;
        marker = Marker(voyage);
        digest = SHA256.HashData(FiveIslandProgressDocument.Encode(id, voyage));
    }

    private string Marker(V value) => Native.Encode(new(1, 0, 0, id.Difficulty, value.Current - 1, V.Count), id, value);

    private CampaignSaveData Bound(int land)
    {
        if (thread != Environment.CurrentManagedThreadId || !verified() || ProgramDirector.reloadingAfterLoadFailure ||
            NetworkBigBoss._inst?._clientCampaignStub != null || NetworkBigBoss._inst?._clientGlobalStub != null)
            throw new InvalidOperationException();
        var data = GlobalSaveData._loaded;
        if (data == null || data.Pointer == IntPtr.Zero || data._currentCampaign != 0 || data._currentChallenge != 0 ||
            data.campaigns?.Count != 10 || !data.TryGetCampaign(0, 0, out var item) || item == null ||
            item.Pointer == IntPtr.Zero || item.Pointer != data.campaigns[0]?.Pointer ||
            item.challengeId != 0 || item.maxIslands != V.Count || item.currentLand != land ||
            item.biomeIndex != BiomeHolder.OakAndBirchBiomeIndex || (int)item.difficultyLevel != id.Difficulty ||
            CampaignSaveData.newReignForIslandPostLoss || Managers._Inst?.game?.currentLand != land ||
            !double.IsFinite(item.playTimeDays) || item.playTimeDays < 0 || item.playTimeDays < Current.ArrivalDay ||
            item.playTimeDays == 0 && (!zeroClockAllowed || land != 0) ||
            root != IntPtr.Zero && (root != data.Pointer || row != item.Pointer)) throw new InvalidDataException();
        for (int i = 1; i < 10; i++)
            if (data.campaigns[i]?.Pointer == item.Pointer) throw new InvalidDataException();
        if (item.playTimeDays > 0) zeroClockAllowed = false;
        return item;
    }

    private CampaignSaveData Check(int land)
    {
        var item = Bound(land);
        if (item.customChallengeSettingsString != marker) throw new InvalidDataException();
        root = GlobalSaveData._loaded.Pointer;
        row = item.Pointer;
        return item;
    }

    internal bool MatchesSession()
    {
        if (thread != Environment.CurrentManagedThreadId || Pending) return false;
        try { return Check(Current.Current - 1).Pointer == row; }
        catch (Exception) { return false; }
    }

    private CampaignSaveData Source(Game game)
    {
        var item = Check(Current.Current - 1);
        if (game == null || Managers._Inst.game.Pointer != game.Pointer || game.Pointer == IntPtr.Zero ||
            game.state is not (Game.State.Playing or Game.State.Menu or Game.State.SailingAway) ||
            ProgramDirector.state != ProgramDirector.State.RunningGame ||
            Managers._Inst.kingdom?.playerOne?.hasLocalAuthority != true || Level.isGenerating ||
            IslandSaveData.poppingObjectsToScene || IslandSaveData.isSavingGame ||
            purchase != IntPtr.Zero) throw new InvalidOperationException();
        CampaignProgressAdapter.CheckMenu(item, Current);
        return item;
    }

    private static int Focus(MapTimelineMenu menu, bool closing = false)
    {
        if (menu == null || !closing && (!menu.isActiveAndEnabled || !menu.currentOptions.userCanSelectLand) ||
            menu.lands?.Count != V.Count || menu.focusedLand is < 0 or >= V.Count ||
            menu.focusedLand != menu.targetFocusedLand) throw new InvalidDataException();
        for (int i = 0; i < V.Count; i++)
            if (menu.lands[i]?._landIndex != i) throw new InvalidDataException();
        return menu.focusedLand;
    }

    // Query only in the five-island sailing picker, never for the read-only map or another campaign.
    internal bool CanConfirm(MapTimelineMenu menu)
    {
        try
        {
            if (thread != Environment.CurrentManagedThreadId) return false;
            confirmingMenu = IntPtr.Zero;
            if (selected.HasValue || Current.Completed) return false;
            Source(Managers._Inst.game);
            int land = Focus(menu);
            if (!Current.CanSail(land + 1) || boatLand is int direct && direct != land ||
                menu.isAnimating || !menu.HasScrolledTargetLand ||
                menu.CurrentState is not (MapTimelineMenu.State.ShowingMapOnly or MapTimelineMenu.State.ShowingWithTimeline))
                return false;
            confirmingLand = land;
            confirmingMenu = menu.Pointer;
            return confirmingMenu != IntPtr.Zero;
        }
        catch (Exception) { return false; }
    }

    // OnButtonConfirm postfix. A moving cursor, map inspection or a click alone cannot depart.
    internal bool ObserveSelection(MapTimelineMenu menu)
    {
        if (thread != Environment.CurrentManagedThreadId || Preview != null) return false;
        try
        {
            var game = Managers._Inst.game;
            Source(game);
            // The native confirmation may finish closing in this very invocation.
            // Require the same prefix, focus and native result even when disabled.
            int land = Focus(menu, menu.CurrentState is MapTimelineMenu.State.Closing or MapTimelineMenu.State.Closed);
            if (confirmingMenu == IntPtr.Zero || menu.Pointer != confirmingMenu || confirmingLand != land ||
                selected.HasValue || menu.landResult != land || !Current.CanSail(land + 1) ||
                menu.CurrentState == MapTimelineMenu.State.Opening)
                return Reject("selection");
            confirmingMenu = IntPtr.Zero;
            selected = land;
            Stage = "selected";
            return sailingGame == IntPtr.Zero || Depart(game, land);
        }
        catch (Exception) { return Reject("selection"); }
    }

    // The native boat signal and picker result can arrive in either order.
    internal bool Sailing(Game game, SailAwayGroup group, int? nativeLand = null)
    {
        if (thread != Environment.CurrentManagedThreadId) return false;
        // An already accepted crossing owns the save barrier until arrival.
        // Recheck the binding without letting a duplicate callback clear the crossing.
        if (Preview != null)
        {
            try
            {
                if (group != SailAwayGroup.Boats || game == null || game.Pointer != sailingGame ||
                    game != Managers._Inst.game || nativeLand.HasValue && nativeLand != selected ||
                    game.currentLand != Current.Current - 1 && game.currentLand != Preview.Current - 1) return false;
                return Check(game.currentLand).playTimeDays >= earliest;
            }
            catch (Exception) { return false; }
        }
        try
        {
            Source(game);
            if (Current.Completed || group != SailAwayGroup.Boats ||
                nativeLand is int direct && (direct is < 0 or >= V.Count || !Current.CanSail(direct + 1) ||
                selected.HasValue && selected != direct)) return Reject("boat");
            if (sailingGame != IntPtr.Zero && (sailingGame != game.Pointer ||
                boatLand.HasValue && nativeLand.HasValue && boatLand != nativeLand)) return Reject("boat-mismatch");
            boatLand ??= nativeLand;
            sailingGame = game.Pointer;
            Stage = "boat";
            return selected is not int land || Depart(game, land);
        }
        catch (Exception) { return Reject("boat"); }
    }

    // Optional extra check for the nullable Game.SailAway index or the source-side land-change prefix.
    internal bool Depart(Game game, int nativeLand)
    {
        if (thread != Environment.CurrentManagedThreadId) return false;
        try
        {
            var item = Source(game);
            if (selected != nativeLand || boatLand is int direct && direct != nativeLand ||
                sailingGame != game.Pointer || !Current.CanSail(nativeLand + 1))
                return Reject("departure");
            if (Preview != null) return Preview.Current == nativeLand + 1;
            if (Current.At(nativeLand + 1).AwaySince is double left)
            {
                var previous = item._islands[nativeLand];
                if (previous == null || previous.Pointer == IntPtr.Zero || previous.land != nativeLand || previous.isNew ||
                    previous.lastPlayedTimeDays != left) return Reject("return-world");
                // The chest receipt and restore callback must refer to this exact world.
                targetIsland = previous.Pointer;
                returnGems = StoredGems(previous);
            }
            earliest = item.playTimeDays;
            LastReturn = null;
            destroying = null;
            caveLevel = null;
            // This clock is for generation only. Arrival uses the source island's serialized departure.
            Preview = Current.SailAt(id.Owner, Current.Current, nativeLand + 1, true, V.Outcome.Arrived,
                earliest, earliest, out _);
            Stage = Returning ? "returning" : "departed";
            return true;
        }
        catch (Exception) { return Reject("departure"); }
    }

    // Read before TryPopObjectsToScene can consume the serialized components.
    // Keep duplicate amounts so two identical boxes cannot be mistaken for one.
    private static int[] StoredGems(IslandSaveData island)
    {
        if (island.objects is not { Count: > 0 } objects || island.savedWithRevisions is not { Count: > 0 })
            throw new InvalidDataException();
        var amounts = new List<int>();
        foreach (var obj in objects)
        {
            if (obj.prefabPath?.Contains("GemChest", StringComparison.Ordinal) != true) continue;
            string? serialized = null;
            foreach (var component in obj.componentData2)
            {
                if (component.name != "Chest") continue;
                if (serialized != null || string.IsNullOrEmpty(component.data)) throw new InvalidDataException();
                serialized = component.data;
            }
            using var json = JsonDocument.Parse(serialized ?? throw new InvalidDataException());
            int amount = json.RootElement.EnumerateObject().Single(p => p.NameEquals("coins")).Value.GetInt32();
            if (amount < 0) throw new InvalidDataException();
            if (amount > 0) amounts.Add(amount);
        }
        amounts.Sort();
        if (island.land == 0 && amounts is not ([] or [3])) throw new InvalidDataException();
        return amounts.ToArray();
    }

    private CampaignSaveData Target(Level level)
    {
        if (Preview == null || level == null || level != Managers._Inst?._level ||
            destination != null && destination != level) throw new InvalidOperationException();
        var item = Check(Preview.Current - 1);
        if (item.playTimeDays < earliest || item._islands?.Count is null or > V.Count)
            throw new InvalidDataException();
        if (targetIsland != IntPtr.Zero && item._islands[Preview.Current - 1]?.Pointer != targetIsland)
            throw new InvalidDataException();
        return item;
    }

    // Unity can rehydrate the gap in 1 -> 3 as an empty, zero-indexed object.
    // Match Native.IsEmptyIsland exactly. The game must supply the actual land
    // index before arrival, and we never relabel or replace an island ourselves.
    private bool EmptySecondIsland(int land, IslandSaveData island) =>
        land == 1 && !Current.At(2).Visited && Current.At(3).Visited &&
        island.land == 0 && island.playTimeDays == 0 && island.lastPlayedTimeDays == 0 &&
        island._islandTimePlayed == 0 && island.biome == 0 && island.lastPlayedReign == -1 &&
        !island.repopGrassHack && island._levelEdges.min == 0 && island._levelEdges.max == 0 &&
        island.savedWithRevisions is { Count: 0 } && island.objects is { Count: 0 };

    internal bool Prepare(Level level, ref LevelConfig config)
    {
        if (thread != Environment.CurrentManagedThreadId || Preview == null) return false;
        try
        {
            var item = Target(level);
            if (Returning || Generation != null || ProgramDirector.state != ProgramDirector.State.BuildingLevel)
                return Reject("generation");
            int land = Preview.Current - 1;
            var island = land < item._islands.Count ? item._islands[land] : null;
            if (island != null && (!island.isNew || island.objects is { Count: > 0 } ||
                island.land != land && !EmptySecondIsland(land, island)))
                return Reject("existing-island");
            targetIsland = island?.Pointer ?? IntPtr.Zero;
            destination = level;
            Generation = new(Preview, () => Target(level).Pointer == row);
            return Generation.TryPrepare(level, ref config) || Reject("config-" + Generation.Stage);
        }
        catch (Exception) { return Reject("generation"); }
    }

    internal bool CheckLayout(LevelLayout layout, LevelConfig config)
    {
        if (thread != Environment.CurrentManagedThreadId || Preview == null) return false;
        return Generation?.CheckLayout(layout, config) == true || Reject("layout");
    }

    internal void ReleaseConfig()
    {
        if (thread != Environment.CurrentManagedThreadId || Generation == null || released) return;
        Generation.Dispose();
        released = true;
    }

    internal bool IsReturningToFirst(CampaignSaveData first)
    {
        if (thread != Environment.CurrentManagedThreadId || !Returning || Preview?.Current != 1 ||
            Stage != "returning" || popped) return false;
        try
        {
            return first != null && Target(Managers._Inst._level).Pointer == first.Pointer &&
                first._islands[0].lastPlayedTimeDays == Current.At(1).AwaySince;
        }
        catch (Exception) { return false; }
    }

    // TryPopObjectsToScene postfix for the actual destination world, never a client stub.
    internal bool ObservePop(IslandSaveData island, bool success)
    {
        if (thread != Environment.CurrentManagedThreadId || Preview == null) return false;
        try
        {
            var level = Managers._Inst._level;
            var item = Target(level);
            int land = Preview.Current - 1;
            if (!Returning || popped || !success || island == null || island.isNew || island.land != land ||
                island.Pointer != item._islands[land]?.Pointer || island.lastPlayedTimeDays != Current.At(land + 1).AwaySince)
                return Reject("restore");
            destination = level;
            popped = true;
            Stage = "restored";
            return true;
        }
        catch (Exception) { return Reject("restore"); }
    }

    internal bool Loaded(Level level, bool fromSave)
    {
        if (thread != Environment.CurrentManagedThreadId || Preview == null) return false;
        try
        {
            Target(level);
            if (loaded || destination == null || fromSave != Returning ||
                (Returning ? !popped : Generation?.Accepted != true)) return Reject("load");
            Stage = "loaded";
            return loaded = true;
        }
        catch (Exception) { return Reject("load"); }
    }

    private static bool Playable()
    {
        var managers = Managers._Inst;
        var player = managers?.kingdom?.playerOne;
        return player != null && player.isActiveAndEnabled && player.hasLocalAuthority &&
            managers!.game.state == Game.State.Playing && managers.game.InPlayableState &&
            managers.game.IsPlayerControllable(player) && ProgramDirector.state == ProgramDirector.State.RunningGame &&
            !Level.isGenerating && !IslandSaveData.poppingObjectsToScene && !IslandSaveData.isSavingGame;
    }

    // Poll after Level.OnLevelLoaded. A scene transition or intro is not yet an arrival.
    internal bool Arrive(Level level)
    {
        if (thread != Environment.CurrentManagedThreadId || Preview == null || !loaded) return false;
        try
        {
            var item = Target(level);
            if (!Playable() || !Returning && !released) return false;
            if (item._islands[Preview.Current - 1]?.land != Preview.Current - 1) return Reject("destination");
            var source = item._islands[Current.Current - 1];
            if (source == null || source.land != Current.Current - 1 || source.isNew ||
                source.lastPlayedTimeDays < earliest) return Reject("departure-clock");
            var arrived = Current.SailAt(id.Owner, Current.Current, Preview.Current, true, V.Outcome.Arrived,
                source.lastPlayedTimeDays, item.playTimeDays, out var interval);
            foreach (int n in Enumerable.Range(1, V.Count))
            {
                if (arrived.At(n).AwaySince is not double left) continue;
                var island = item._islands[n - 1];
                if (island == null || island.land != n - 1 || island.isNew || island.lastPlayedTimeDays != left)
                    return Reject("island-clock");
            }
            Publish(arrived);
            LastReturn = interval;
            Clear("arrived");
            return true;
        }
        catch (Exception) { return Reject("arrival"); }
    }

    private static V.Technology Technology(TechnologyAge age) => age switch
    {
        TechnologyAge.Wood => V.Technology.Wood,
        TechnologyAge.Stone => V.Technology.Stone,
        TechnologyAge.Iron => V.Technology.Iron,
        _ => throw new InvalidDataException()
    };

    // Prefix/postfix around the native upgrade. Merely reaching the site never buys a technology.
    internal bool BeginPurchase(EraUpgradeBuilding building)
    {
        if (thread != Environment.CurrentManagedThreadId || Pending || Current.Completed) return false;
        try
        {
            var item = Source(Managers._Inst.game);
            if (!Playable() || building == null || !building.isActiveAndEnabled || building.Pointer == IntPtr.Zero ||
                building.gameObject.scene != Managers._Inst._level.gameObject.scene ||
                Current.At(Current.Current).Facility != Technology(building.techAge) ||
                (int)Technology(building.techAge) != (int)Technology(item.furthestUnlockedTech) + 1) return false;
            purchase = building.Pointer;
            Stage = "purchasing";
            return true;
        }
        catch (Exception) { return false; }
    }

    internal bool RecordPurchase(EraUpgradeBuilding building)
    {
        if (thread != Environment.CurrentManagedThreadId || purchase == IntPtr.Zero) return false;
        try
        {
            var item = Check(Current.Current - 1);
            if (!Playable() || building == null || !building.isActiveAndEnabled || building.Pointer != purchase ||
                building.gameObject.scene != Managers._Inst._level.gameObject.scene ||
                item.furthestUnlockedTech != building.techAge) return Reject("purchase");
            var next = Current.RecordPurchase(id.Owner, Technology(building.techAge));
            CampaignProgressAdapter.CheckMenu(item, next);
            Publish(next);
            Clear("purchased");
            return true;
        }
        catch (Exception) { return Reject("purchase"); }
    }

    // No world events while loading, travelling, or replaying a restored object's data.
    private CampaignSaveData World()
    {
        var item = Check(Current.Current - 1);
        if (Pending || ProgramDirector.state != ProgramDirector.State.RunningGame || Level.isGenerating ||
            IslandSaveData.poppingObjectsToScene || IslandSaveData.isSavingGame ||
            Managers._Inst._level == null || Managers._Inst.kingdom?.playerOne?.hasLocalAuthority != true ||
            Managers._Inst.game.state is not (Game.State.Playing or Game.State.Menu or Game.State.GreedDefeat))
            throw new InvalidOperationException();
        return item;
    }

    // The world tick batches lighthouse and collectible changes into one progress receipt.
    internal bool ObserveTower()
    {
        if (thread != Environment.CurrentManagedThreadId || Current.Completed || Pending) return false;
        try
        {
            if (!Playable()) return false;
            var item = World();
            CampaignProgressAdapter.CheckMenu(item, Current);
            var tower = Managers._Inst.kingdom.lighthouse;
            V.LighthouseTier? tier = tower == null ? V.LighthouseTier.None : null;
            if (tower != null && tower.isActiveAndEnabled && tower.gameObject.scene == Managers._Inst._level.gameObject.scene)
                tier = tower.techAge switch
                {
                    TechnologyAge.Wood => V.LighthouseTier.Wood,
                    TechnologyAge.Stone => V.LighthouseTier.Stone,
                    TechnologyAge.Iron => V.LighthouseTier.Iron,
                    _ => null
                };
            int n = Current.Current;
            var old = Current.At(n);
            var next = Current;
            if (tier.HasValue && (old.AwaitingLighthouse || old.LighthouseTech != tier &&
                (tier != V.LighthouseTier.None || old.Lighthouse || old.LighthouseTech != null)))
                next = next.ObserveLighthouse(id.Owner, n, tier.Value);
            var reign = item.currentReign;
            if (reign != null && reign.isCurrent && reign.currentLand == n - 1 &&
                reign.landData is { Count: <= V.Count } lands && lands.Count >= n && lands[n - 1] is { } src)
            {
                var unlocked = new MapSites(item).Read(n, src, old.Unlocked);
                if (unlocked != old.Unlocked) next = next.ObserveMap(id.Owner, n, unlocked);
            }
            if (next == Current) return false;
            Publish(next);
            return true;
        }
        catch (Exception) { return false; }
    }

    // Only the classic cliff's own DestroyCave call can open this window. Dock and
    // regular portals, temporary crumbling, bomb payment and premature explosions do not.
    internal bool BeginCave(CliffPortalState cliff)
    {
        if (thread != Environment.CurrentManagedThreadId || Pending || Current.Completed ||
            Current.At(Current.Current).ObjectiveMet) return false;
        try
        {
            World();
            var managers = Managers._Inst;
            if (managers.game.state != Game.State.Playing || cliff == null || !cliff.isActiveAndEnabled ||
                cliff.gameObject.scene != managers._level.gameObject.scene ||
                cliff._portal == null || cliff._portal.type != Portal.Type.Cliff ||
                managers.caveHelper?.GetData(cliff.Side)?.state != cliff ||
                cliff.CurrentState is CliffPortalState.State.PrematureDetonation or CliffPortalState.State.BombDestroyedBeforeCave
                    or CliffPortalState.State.ExitCavePrematurely or CliffPortalState.State.RestoreSavedState) return false;
            destroying = cliff;
            caveLevel = managers._level;
            return true;
        }
        catch (Exception) { return false; }
    }

    internal bool CheckCave(CampaignSaveData? secured = null, int land = -1)
    {
        if (thread != Environment.CurrentManagedThreadId || destroying == null || Current.Completed || Pending) return false;
        try
        {
            var item = World();
            if (caveLevel == null || caveLevel != Managers._Inst._level ||
                secured != null && (item.Pointer != secured.Pointer || land != Current.Current - 1)) return false;
            var data = Managers._Inst.caveHelper.GetData(destroying.Side);
            var old = Current.At(Current.Current);
            if (data == null || data.state != destroying || old.ObjectiveMet ||
                !data.IsDestroyed && !item.GetSecuredIsland(Current.Current - 1)) return false;
            var next = Current.ObserveIsland(id.Owner, Current.Current, old.State, true);
            for (int i = 0; i < V.Count; i++)
                if (i != Current.Current - 1 && item.GetSecuredIsland(i) != Current.At(i + 1).ObjectiveMet) return false;
            Publish(next);
            destroying = null;
            caveLevel = null;
            return true;
        }
        catch (Exception) { return false; }
    }

    // Defer the native ending while another island is unfinished, leaving cliff exit,
    // reward spawning and continuation entirely in the game's own branch.
    internal bool ShouldDefer(CliffPortalState cliff)
    {
        if (thread != Environment.CurrentManagedThreadId || Pending || Current.Completed) return false;
        try
        {
            World();
            if (cliff == null || cliff._portal == null || cliff._portal.type != Portal.Type.Cliff ||
                cliff.gameObject.scene != Managers._Inst._level.gameObject.scene ||
                Managers._Inst.caveHelper?.GetData(cliff.Side)?.state != cliff) return false;
            return Enumerable.Range(1, V.Count).Any(i => i != Current.Current && !Current.At(i).ObjectiveMet);
        }
        catch (Exception) { return false; }
    }

    // Null leaves other game modes and unknown sessions completely untouched. The native
    // ending still supplies the verdict. Five flags alone never invoke DefeatGreed.
    internal bool? BeginEnding(Game game)
    {
        if (thread != Environment.CurrentManagedThreadId) return null;
        try
        {
            var item = World();
            if (game == null || game != Managers._Inst.game) return null;
            CheckCave();
            if (settling || !Current.ReadyToSettle) return false;
            CampaignProgressAdapter.CheckMenu(item, Current);
            settling = true;
            return true;
        }
        catch (Exception) { return null; }
    }

    internal bool EndEnding(Game game, bool succeeded)
    {
        if (thread != Environment.CurrentManagedThreadId || !settling) return false;
        settling = false;
        try
        {
            if (!succeeded || !Current.ReadyToSettle || game == null || game != Managers._Inst.game) return false;
            CampaignProgressAdapter.CheckMenu(World(), Current);
            Publish(Current.Settle(id.Owner, V.CampaignVerdict.Completed));
            Stage = "completed";
            return true;
        }
        catch (Exception) { return false; }
    }

    // Opening the sailing picker can follow the initial boat signal. Its map
    // still belongs to the source until the destination is actually selected.
    private CampaignSaveData MapSource()
    {
        if (Preview != null || selected.HasValue || purchase != IntPtr.Zero) throw new InvalidOperationException();
        return Source(Managers._Inst.game);
    }

    // Current-reign icon arrays are indexed by native type. Only a real placement or
    // an earlier verified unlock can put a site on the map. CoinLocked means the gem
    // gate has been paid, independently of later coin payments and current location.
    private sealed class MapSites(CampaignSaveData item)
    {
        private static T[] Copy<T>(IEnumerable<T>? source, int count)
        {
            var values = source?.ToArray() ?? Array.Empty<T>();
            if (values.Length < count) Array.Resize(ref values, count);
            return values;
        }

        private readonly Statue.DeityStatus[] statues = Copy(item.deityStatuses, (int)Statue.Deity.Total);
        private readonly Hermit.HermitStatus[] hermits = Copy(item.hermitStatuses, (int)Hermit.HermitType.Total);
        private readonly SteedStatus[] mounts = Copy(item.steedStatuses, (int)SteedType.Total);

        internal void Apply(CampaignSaveData.ReignInfo map)
        {
            map.deityStatuses = statues;
            map.hermitStatuses = hermits;
            map.steedStatuses = mounts;
        }

        internal Site Read(int n, CampaignSaveData.LandMapData? src, Site known,
            CampaignSaveData.LandMapData? snapshot = null)
        {
            List<Statue.Deity>? altars = snapshot == null ? null : new();
            List<Hermit.HermitType>? cabins = snapshot == null ? null : new();
            List<SteedType>? spawns = snapshot == null ? null : new();
            Site unlocked = known;
            foreach (var site in FiveIslandLayout.Collectibles(n))
            {
                var marker = (Site)site.Marker;
                bool recorded = (known & marker) != 0;
                void Altar(Statue.Deity type)
                {
                    if (!recorded && src?.statue?.Contains(type) != true) return;
                    altars?.Add(type);
                    ref var status = ref statues[(int)type];
                    if (status is Statue.DeityStatus.CoinLocked or Statue.DeityStatus.Activated) unlocked |= marker;
                    else status = recorded ? Statue.DeityStatus.CoinLocked : Statue.DeityStatus.GemLocked;
                }
                void Cabin(Hermit.HermitType type)
                {
                    if (!recorded && src?.hermit?.Contains(type) != true) return;
                    cabins?.Add(type);
                    ref var position = ref hermits[(int)type].position;
                    if (position is Hermit.HermitPosition.CoinLocked or Hermit.HermitPosition.Roaming or
                        Hermit.HermitPosition.PickedUp or Hermit.HermitPosition.Passenger or Hermit.HermitPosition.Stolen)
                        unlocked |= marker;
                    else position = recorded ? Hermit.HermitPosition.CoinLocked : Hermit.HermitPosition.GemLocked;
                }
                void Mount(SteedType type)
                {
                    if (!recorded && src?.steedSpawns?.Contains(type) != true) return;
                    spawns?.Add(type);
                    ref var position = ref mounts[(int)type].position;
                    if (position is SteedPosition.CoinLocked or SteedPosition.Roaming or SteedPosition.Ridden)
                        unlocked |= marker;
                    else position = recorded ? SteedPosition.CoinLocked : SteedPosition.GemLocked;
                }
                switch (site.Default.Id)
                {
                    case "core.archer": Altar(Statue.Deity.Archer); break;
                    case "core.builder": Altar(Statue.Deity.Worker); break;
                    case "core.farmer": Altar(Statue.Deity.Farmer); break;
                    case "core.knight": Altar(Statue.Deity.Knight); break;
                    case "core.stable": Cabin(Hermit.HermitType.Horse); break;
                    case "core.ballista": Cabin(Hermit.HermitType.Ballista); break;
                    case "core.baker": Cabin(Hermit.HermitType.Baker); break;
                    case "extras.fire": Cabin(Hermit.HermitType.Fire); break;
                    case "core.knight-hermit": Cabin(Hermit.HermitType.Knight); break;
                    case "core.horn": Cabin(Hermit.HermitType.Horn); break;
                    case "core.griffin": Mount(SteedType.P1Griffin); break;
                    case "extras.cat-cart": Mount(SteedType.CatCart); break;
                    case "core.lizard": Mount(SteedType.Lizard); break;
                    case "extras.day-night": Mount(SteedType.DayNight); break;
                    case "extras.sleipnir": Mount(SteedType.Sleipnir); break;
                    case "extras.cerberus": Mount(SteedType.Cerberus); break;
                }
            }
            if (snapshot != null)
            {
                snapshot.statue = altars!.ToArray();
                snapshot.hermit = cabins!.ToArray();
                snapshot.steedSpawns = spawns!.ToArray();
            }
            return unlocked;
        }
    }

    // Supply a detached current-reign projection to the map. Never update the stored
    // list or fill in the empty slot between 1 and 3 with a fabricated visited island.
    internal bool ProjectMap(ref CampaignSaveData.ReignInfo reign)
    {
        if (thread != Environment.CurrentManagedThreadId) return false;
        try
        {
            var item = MapSource();
            if (reign == null || !reign.isCurrent || reign.currentLand != item.currentLand ||
                item.currentReign?.Pointer != reign.Pointer ||
                reign.landData?.Count is null or > V.Count) return false;
            var copy = new CampaignSaveData.ReignInfo(reign)
            {
                isCurrent = true, currentLand = item.currentLand, furthestUnlockedLand = item.furthestUnlockedLand,
                furthestUnlockedTech = item.furthestUnlockedTech,
                landData = new Il2CppSystem.Collections.Generic.List<CampaignSaveData.LandMapData>()
            };
            var sites = new MapSites(item);
            int length = Math.Max(reign.landData.Count, Enumerable.Range(1, V.Count).Last(n => Current.At(n).Visited));
            for (int i = 0; i < length; i++)
            {
                var island = Current.At(i + 1);
                if (!island.Visited) { copy.landData.Add(null!); continue; }
                var src = i < reign.landData.Count ? reign.landData[i] : null;
                var snapshot = new CampaignSaveData.LandMapData
                {
                    gems = src?.gems ?? 0, portals = src?.portals ?? 0,
                    keepTech = src?.keepTech ?? TechnologyAge.None, hasDog = src?.hasDog == true,
                    lastPlayedTimeDays = island.AwaySince ?? src?.lastPlayedTimeDays ?? item.playTimeDays,
                    caveDestroyed = island.ObjectiveMet,
                    lighthouseTech = island.AwaitingLighthouse ? TechnologyAge.None : island.LighthouseTech switch
                    {
                        V.LighthouseTier.Wood => TechnologyAge.Wood,
                        V.LighthouseTier.Stone => TechnologyAge.Stone, V.LighthouseTier.Iron => TechnologyAge.Iron,
                        _ => TechnologyAge.None
                    },
                    technologyUpgrade = island.Facility switch
                    {
                        V.Technology.Stone => TechnologyAge.Stone, V.Technology.Iron => TechnologyAge.Iron,
                        _ => TechnologyAge.None
                    }
                };
                sites.Read(i + 1, src, island.Unlocked, snapshot);
                copy.landData.Add(snapshot);
            }
            sites.Apply(copy);
            if (MapSource().currentReign?.Pointer != reign.Pointer) return false;
            reign = copy;
            return true;
        }
        catch (Exception) { return false; }
    }

    private void Publish(V next)
    {
        string updated = Marker(next);
        byte[] hash = SHA256.HashData(FiveIslandProgressDocument.Encode(id, next));
        int land = next.Current - 1;
        var item = Check(land);
        if (Technology(item.furthestUnlockedTech) != next.Capture().Progress.Purchased ||
            IslandSaveData.isSavingGame) throw new InvalidDataException();
        var furthest = item.furthestUnlockedLand;
        var visited = item.visitedIslands;
        var secured = item.securedIslands;
        try
        {
            CampaignProgressAdapter.ApplyProgress(item, id, next);
            if (Bound(land).customChallengeSettingsString != updated) throw new InvalidDataException();
            CampaignProgressAdapter.CheckMenu(item, next);
        }
        catch
        {
            // Roll back only under the same active lease and binding. A lost lease blocks all writes.
            if (Bound(land).Pointer == item.Pointer)
            {
                item.furthestUnlockedLand = furthest;
                item.visitedIslands = visited;
                item.securedIslands = secured;
                item.customChallengeSettingsString = marker;
            }
            throw;
        }
        marker = updated;
        digest = hash;
        Current = next;
    }

    internal void Cancel()
    {
        if (thread == Environment.CurrentManagedThreadId) Clear("cancelled");
    }

    private bool Reject(string reason)
    {
        Clear("rejected-" + reason);
        return false;
    }

    private void Clear(string stage)
    {
        ReleaseConfig();
        Generation = null;
        Preview = null;
        destination = null;
        selected = boatLand = null;
        returnGems = null;
        destroying = null;
        caveLevel = null;
        settling = false;
        sailingGame = purchase = confirmingMenu = targetIsland = IntPtr.Zero;
        loaded = popped = released = false;
        Stage = stage;
    }
}
