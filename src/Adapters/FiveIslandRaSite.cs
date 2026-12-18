using UnityEngine;
using UnityEngine.SceneManagement;
using Item = ItemOfPower.ItemType;
using Project = PlayerCargoCollectionProject;

namespace KingdomThreeIslands.Adapters;

// FreeRa is a three-delivery project with its own sun trigger and hidden reward.
// The stand-alone Staff_Of_Ra block has none of those prerequisites. Never add
// that stand alongside this site, activate the reward or advance a quest here.
internal sealed partial class FiveIslandRaSite : IDisposable
{
    private const string Blocks = "Prefabs/BlockPrefabs/egypt/quests/RaLand/";
    private const string Objects = "Prefabs/Buildings and Interactive/egypt/Quests/";
    private const string SitePath = Objects + "RaLand/RaSiteObject";
    private const string MirrorPath = Objects + "RaLand/MirrorOfRaObject";
    private const string StatuePath = Objects + "RaLand/StatueOfRaObject";
    private const string RewardPath = Objects + "Quest_Egypt_Reward_StaffOfRa";
    private const QuestType Quest = QuestType.FreeRa;
    private const Item Staff = Item.StaffOfRa;
    // Recorded on both RaSite block and reconstruction prefab in build 27444405.
    private const int DeliveriesDone = 1, Completed = 3;

    internal sealed record Templates(GameObject Site, GameObject Mirror, GameObject Statue);
    private sealed record Wiring(Project Project, PlayerCargoCollector[] Slots,
        QuestStepTrigger Sun, ItemOfPowerReward Reward, PayableComponent Payment);

    private static void Require([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool value)
    {
        if (!value) throw new InvalidDataException("Unexpected FreeRa binding");
    }

    private static T One<T>(GameObject root) where T : Component => root.GetComponents<T>().Single();
    private static T Below<T>(GameObject root) where T : Component =>
        root.GetComponentsInChildren<T>(true).Single();

    private static Persistent Identity(GameObject root, string path)
    {
        var p = One<Persistent>(root);
        Require(p != null && p.persistObject && p.mode == PersistMode.CreateObject && p.path == path);
        return p;
    }

    private static GameObject Block<T>(string name, LevelBlockGroup group) where T : Component
    {
        var source = Resources.Load<GameObject>(Blocks + name);
        if (source == null || source.scene.IsValid() || One<LevelBlock>(source).groupOne != group)
            throw new InvalidDataException("Missing FreeRa block");
        var child = Below<T>(source).gameObject;
        Require(child != source && child.activeSelf && !child.scene.IsValid() &&
            child.transform.IsChildOf(source.transform) && child.GetComponent<QuestLocationTag>() != null);
        return child;
    }

    // The host checks Egypt entitlement before reading resources. Return the
    // measured gameplay children, never the forest tiles, spawners or whole blocks.
    internal static Templates Load()
    {
        var site = Block<Project>("RaSite", LevelBlockGroup.RaSite);
        var mirror = Block<PlayerCargo>("Mirror_Of_Ra_Blocks_Egypt", LevelBlockGroup.MirrorOfRa);
        var statue = Block<PlayerCargo>("Statue_Of_Ra_Blocks_Egypt", LevelBlockGroup.StatueOfRa);
        var wire = Inspect(site, true);
        Require(Cargo(mirror, wire) == CargoType.MirrorOfRa && Cargo(statue, wire) == CargoType.StatueOfRa);
        // PlayerCargoData supplies the drop prefab. Persistent uses the dedicated
        // reconstruction prefab. Both paths must recover the same project and cargo.
        var restored = Resources.Load<GameObject>(SitePath);
        Require(restored != null && !restored.scene.IsValid());
        var replay = Inspect(restored, true);
        foreach (var item in new[] { mirror, statue })
        {
            var data = One<PlayerCargo>(item)._cargoData;
            var drop = data._cargoPrefab;
            Require(drop != null && !drop!.gameObject.scene.IsValid() && drop._cargoData == data &&
                Cargo(drop.gameObject, replay) == data._cargoType &&
                Resources.Load<GameObject>(data._cargoType == CargoType.MirrorOfRa ? MirrorPath : StatuePath) == drop.gameObject);
        }
        return new(site, mirror, statue);
    }

    private static CargoType Cargo(GameObject go, Wiring wire)
    {
        var cargo = Below<PlayerCargo>(go);
        var data = cargo._cargoData;
        var type = data._cargoType;
        Require(cargo.gameObject == go && type is CargoType.MirrorOfRa or CargoType.StatueOfRa &&
            wire.Slots.Any(c => c._expectedCargo == data) && Below<Payable>(go) == One<PayableComponent>(go) &&
            Below<Persistent>(go) == Identity(go, type == CargoType.MirrorOfRa ? MirrorPath : StatuePath));
        return type;
    }

    private static Wiring Inspect(GameObject site, bool template)
    {
        Identity(site, SitePath);
        var project = Below<Project>(site);
        Require(project.gameObject == site && project._completionType == Project.CollectionCompletionType.Quest &&
            project._quesTarget == Quest && project._gotoQuestStage == DeliveriesDone && !project._completeQuest &&
            project._collectors.Count == 3 && site.GetComponentsInChildren<PlayerCargoCollector>(true).Length == 3 &&
            One<PersistentMultiRouter>(site) != null && One<RaSiteUpdateLandData>(site) != null);
        var slots = new PlayerCargoCollector[3];
        for (int i = 0; i < slots.Length; i++)
        {
            var slot = slots[i] = project._collectors[i];
            Require(slot.transform.IsChildOf(site.transform) &&
                One<PersistentId>(slot.gameObject)._persistentId == i + 1 &&
                slot._expectedCargo._cargoType == (i < 2 ? CargoType.MirrorOfRa : CargoType.StatueOfRa) &&
                slot._collectionCollider != null && slot._collectionCollider.gameObject == slot.gameObject &&
                slot._payable != null && slot._payable == One<PayableComponent>(slot.gameObject));
        }
        Require(slots[0]._expectedCargo == slots[1]._expectedCargo);

        var sun = Below<QuestStepTrigger>(site);
        var gate = One<TimeWindowPlacementActivator>(site);
        var clock = One<TimeWindowTrigger>(site);
        Require(sun._questTarget == Quest && sun._questStep == Completed && sun._completesQuest &&
            sun._triggerOnEnable && sun._triggerCollider2D != null && sun._triggerCollider2D.gameObject == sun.gameObject &&
            gate._placementSource == project && !gate.inverted && gate._targets.Count == 1 &&
            gate._targets[0]._mode == ActivationTarget.ActivationMode.GameObject &&
            gate._targets[0]._gameObject == sun.gameObject &&
            clock.startTime == 12f && clock.endTime == 14.5f && clock._triggerableComponents.Count == 5);
        int matches = 0;
        foreach (var target in clock._triggerableComponents)
        {
            Require(target != null && (target!.gameObject == site || target.transform.IsChildOf(site.transform)));
            if (target == gate) matches++;
        }
        Require(matches == 1);

        var reward = Below<ItemOfPowerReward>(site);
        var safety = Below<QuestRewardFailSafe>(site);
        var enabler = One<QuestStepEnabler>(safety.gameObject);
        Require(safety._rewardTiedToQuest == Quest && safety._requireQuestCompletion &&
            safety._rewardTiedToQuestStep == Completed && safety._exactlyEqual && safety._rewardToCheck == Staff &&
            reward._rewardType == Staff && reward.transform.parent == safety.transform &&
            enabler._triggerOnlyByEvent && enabler._entries.Count == 1);
        var entry = enabler._entries[0];
        Require(entry.Quest == Quest && entry.Step == Completed && entry.ExactlyEqual && !entry.Invert &&
            entry.Targets.Count == 1 && entry.Targets[0] == reward.gameObject &&
            site.GetComponentsInChildren<Payable>(true).Length == 4 &&
            site.GetComponentsInChildren<Persistent>(true).Length == 2 &&
            (!template || !reward._collected && !sun.gameObject.activeSelf && !reward.gameObject.activeSelf));
        Identity(reward.gameObject, RewardPath);
        return new(project, slots, sun, reward, One<PayableComponent>(reward.gameObject));
    }

    private readonly int thread = Environment.CurrentManagedThreadId;
    private readonly Level level;
    private readonly Wiring wire;
    private readonly Func<bool> verified;
    private readonly Dictionary<IntPtr, (PayableComponent Payment, Component Owner)> controls = new();
    private readonly IntPtr root, first;
    private bool disposed, prerequisitesOpen, rewardOpen, preparing;
    private bool Moving { get; set; }

    private FiveIslandRaSite(Level level, Wiring wire, Func<bool> verified)
    {
        this.level = level;
        this.wire = wire;
        this.verified = verified;
        root = GlobalSaveData._loaded.Pointer;
        first = GlobalSaveData._loaded.campaigns[0].Pointer;
    }

    private CampaignSaveData Session()
    {
        if (disposed || Environment.CurrentManagedThreadId != thread || !verified() || disposed)
            throw new InvalidOperationException();
        var data = GlobalSaveData._loaded;
        var m = Managers._Inst;
        if (data == null || data.Pointer != root || root == IntPtr.Zero || first == IntPtr.Zero ||
            data._currentCampaign != 0 || data._currentChallenge != 0 || data.campaigns.Count != 10 ||
            data.campaigns[0]?.Pointer != first || !data.TryGetCampaign(0, 0, out var row) || row?.Pointer != first ||
            row.challengeId != 0 || row.maxIslands != 5 || row.currentLand != 0 ||
            row.biomeIndex != BiomeHolder.OakAndBirchBiomeIndex || CampaignSaveData.newReignForIslandPostLoss ||
            m == null || m._level != level || level == null || !level.isActiveAndEnabled ||
            m.game.currentLand != 0 || m.game.state != Game.State.Playing || !m.game.InPlayableState ||
            ProgramDirector.state != ProgramDirector.State.RunningGame || ProgramDirector.reloadingAfterLoadFailure ||
            NetworkBigBoss.IsOnline || NetworkBigBoss.IsClientPresent || Level.isGenerating ||
            IslandSaveData.poppingObjectsToScene || IslandSaveData.isSavingGame ||
            level.gameObject.scene.handle == 0 || level.gameObject.scene.handle != SceneManager.GetActiveScene().handle)
            throw new InvalidOperationException();
        for (int i = 1; i < data.campaigns.Count; i++) Require(data.campaigns[i]?.Pointer != first);
        return row;
    }

    private bool Here(GameObject obj) => obj != null && obj.activeInHierarchy &&
        obj.scene.handle == level.gameObject.scene.handle && obj.transform.parent == level.transform &&
        obj.GetComponent<Persistent>() is { } p && p.cachedPersistentParent == null &&
        IslandSaveData.registeredPersistents.Contains(p);

    // Bind only the host's authenticated, initially payment-blocked clones.
    // The caller supplies distinct clones for the two mirrors, never two refs to one.
    internal static FiveIslandRaSite Bind(Level level, GameObject site, IReadOnlyList<GameObject> cargo,
        Func<bool> verified)
    {
        Require(verified() && level != null && site != null);
        var wire = Inspect(site, false);
        var bound = new FiveIslandRaSite(level, wire, verified);
        bound.Session();
        Require(bound.Here(site) && wire.Project.isActiveAndEnabled);
        void Add(PayableComponent payment, Component owner)
        {
            Require(payment.Pointer != IntPtr.Zero && payment.forceBlockPayment &&
                bound.controls.TryAdd(payment.Pointer, (payment, owner)));
        }
        Add(wire.Payment, wire.Reward);
        foreach (var slot in wire.Slots) Add(slot._payable, slot);
        int mirrors = 0, statues = 0;
        foreach (var go in cargo)
        {
            Require(bound.Here(go));
            if (Cargo(go, wire) == CargoType.MirrorOfRa) mirrors++;
            else statues++;
            Add(One<PayableComponent>(go), One<PlayerCargo>(go));
        }
        foreach (var slot in wire.Slots)
        {
            if (!slot.IsPlaced) continue;
            if (slot._expectedCargo._cargoType == CargoType.MirrorOfRa) mirrors++;
            else statues++;
        }
        foreach (var player in new[] { Managers._Inst.kingdom.playerOne, Managers._Inst.kingdom.playerTwo })
        {
            if (player == null || !player.isActiveAndEnabled || player.CargoCarrier == null ||
                !player.CargoCarrier.IsCarryingCargo) continue;
            var held = player.CargoCarrier.CargoData;
            if (held == wire.Slots[0]._expectedCargo) mirrors++;
            if (held == wire.Slots[2]._expectedCargo) statues++;
        }
        Require(mirrors == 2 && statues == 1);
        bound.Session();
        return bound;
    }

    // A restored scene may have zero to three ground pieces. The host must
    // already have blocked the new native payables and authenticated the state
    // from a checkpoint or a verified drop. Never recreate an absent piece.
    internal static FiveIslandRaSite BindRestored(Level level, GameObject site, IReadOnlyList<GameObject> cargo,
        FiveIslandRaCargo expected, Func<bool> verified)
    {
        Require(expected?.Valid == true && cargo != null && cargo.Count <= 3);
        var bound = Bind(level, site, cargo, verified);
        var wire = bound.wire;
        Require(FiveIslandRaCargo.TryRead(level, wire.Project, bound.SameSite, out var actual) &&
            actual == expected && bound.NativeStateMatches(actual));
        // A matching position alone cannot identify the payable of a dropped
        // mirror. Match the native owners bound above to the current hierarchy.
        var pieces = level.gameObject.GetComponentsInChildren<PlayerCargo>(true)
            .Where(c => c._cargoData?._cargoType is CargoType.MirrorOfRa or CargoType.StatueOfRa).ToArray();
        Require(pieces.Length + wire.Slots.Length + 1 == bound.controls.Count &&
            pieces.All(c => bound.Here(c.gameObject) &&
                bound.IsControl(One<PayableComponent>(c.gameObject))) &&
            bound.controls.Values.All(pair => pair.Payment.forceBlockPayment &&
                (pair.Payment == wire.Payment || pair.Payment._owner?.Pointer == pair.Owner.Pointer)));
        bound.confirmedCargo = actual;
        return bound;
    }

    internal bool IsControl(Payable p) => !disposed && Environment.CurrentManagedThreadId == thread && p != null &&
        controls.TryGetValue(p.Pointer, out var known) && known.Payment == p;

    private bool CompletedNatively(CampaignSaveData row)
    {
        if (!wire.Project.IsPlaced || !wire.Slots.All(s => s.IsPlaced) ||
            !wire.Reward.isActiveAndEnabled || wire.Reward._collected ||
            wire.Reward._rewardType != Staff || wire.Sun._questTarget != Quest ||
            !QuestManager.GetQuestStarted(Quest) || !QuestManager.GetQuestCompleted(Quest) ||
            QuestManager.GetQuestStep(Quest) != Completed || row.questStates == null ||
            row.questStates.Length <= (int)Quest || row.questStates[(int)Quest] is not
                { completed: true, questState: Completed } ||
            row.itemOfPowerStatuses == null || row.itemOfPowerStatuses.Length <= (int)Staff) return false;
        var state = row.itemOfPowerStatuses[(int)Staff].lockState;
        if (state is not (Player.LockState.Locked or Player.LockState.Restricted) ||
            row.GetRulerItemStatus(Staff).lockState != state) return false;
        var current = Inspect(wire.Project.gameObject, false);
        return current.Project == wire.Project && current.Payment == wire.Payment &&
            current.Reward == wire.Reward && current.Sun == wire.Sun &&
            current.Slots.SequenceEqual(wire.Slots);
    }

    private bool Connected(PayableComponent p, Component owner) =>
        p != null && owner != null && p.isActiveAndEnabled && p._owner?.Pointer == owner.Pointer &&
        p.gameObject == owner.gameObject && p.gameObject.scene.handle == level.gameObject.scene.handle &&
        (p.transform.IsChildOf(wire.Project.transform) || Here(p.gameObject));

    private bool Local(Player player, int index)
    {
        var m = Managers._Inst;
        var kingdom = m.kingdom;
        return player != null && player.isActiveAndEnabled && player.hasLocalAuthority && player.hasCrown &&
            index is 0 or 1 && player.playerId == index &&
            (index == 0 ? kingdom.playerOne : kingdom.playerTwo) == player &&
            (index == 0 ? kingdom.playerTwo : kingdom.playerOne) != player &&
            player.gameObject.scene.handle == level.gameObject.scene.handle && m.game.IsPlayerControllable(player);
    }

    // Prefix guard only. Returning true means run the native method with the
    // original player, price and lock checks. Never assign true to __result.
    internal bool Allows(Payable payment, Player player, Func<Player, bool> equipmentReady) =>
        !checkingPayment && CanUse(payment, player, equipmentReady);

    private bool CanUse(Payable payment, Player player, Func<Player, bool> equipmentReady)
    {
        try
        {
            if (!IsControl(payment) || preparing || Moving || player == null) return false;
            var row = Session();
            var (p, owner) = controls[payment.Pointer];
            int index = player.playerId;
            if (!Here(wire.Project.gameObject) || !Connected(p, owner) || !Local(player, index)) return false;
            if (p == wire.Payment)
            {
                if (!CompletedNatively(row)) return false;
                preparing = true;
                try
                {
                    return equipmentReady(player) && CompletedNatively(Session()) && Here(wire.Project.gameObject) &&
                        Connected(p, owner) && Local(player, index);
                }
                finally { preparing = false; }
            }
            if (QuestManager.GetQuestCompleted(Quest) || wire.Project.IsPlaced || player.CargoCarrier == null)
                return false;
            foreach (var slot in wire.Slots)
                if (slot._payable == p) return !slot.IsPlaced && player.CargoCarrier.IsCarryingCargo &&
                    player.CargoCarrier.CargoData == slot._expectedCargo;
            return !player.CargoCarrier.IsCarryingCargo;
        }
        catch (Exception) { return false; }
    }

    // Call only after installing the per-player guard. A release removes this
    // trial's temporary block. Native owners still handle payment and delivery.
    internal bool ReleasePrerequisites()
    {
        try
        {
            Session();
            if (checkingPayment || Moving || preparing || prerequisitesOpen || !Here(wire.Project.gameObject) ||
                QuestManager.GetQuestCompleted(Quest) || wire.Project.IsPlaced)
                return false;
            foreach (var (p, owner) in controls.Values)
                if (p != wire.Payment && !Connected(p, owner)) return false;
            Session();
            try
            {
                foreach (var (p, _) in controls.Values)
                    if (p != wire.Payment) p.forceBlockPayment = false;
                return prerequisitesOpen = true;
            }
            catch
            {
                Dispose();
                throw;
            }
        }
        catch (Exception) { return false; }
    }

    internal bool ReleaseReward(Player player, Func<Player, bool> equipmentReady)
    {
        if (rewardOpen || !Allows(wire.Payment, player, equipmentReady)) return false;
        wire.Payment.forceBlockPayment = false;
        return rewardOpen = true;
    }

    public void Dispose()
    {
        if (disposed) return;
        if (Environment.CurrentManagedThreadId != thread) throw new InvalidOperationException();
        disposed = true;
        foreach (var (p, _) in controls.Values)
            if (p != null) p.forceBlockPayment = true;
        controls.Clear();
    }
}
