#if BLOCK_RESTORE_DRILL_ONLY
using KingdomThreeIslands.Campaigns;
using UnityEngine;
using ObjectData = IslandSaveData.ObjectData;
using PillarState = CerberusPuzzlePillar.CerberusPuzzlePillarState;
using PuzzleData = CerberusPuzzleControllerSaveData;
using PuzzleState = CerberusPuzzleController.CerberusPuzzleControllerState;

namespace KingdomThreeIslands.Core;

internal sealed partial class IslandSceneDrill
{
    // Only standing, closed regular gates. Do not run Awake, spawn waves, or enter the rebuild sequence.
    private Action<ObjectData> PrepareGate(Persistent child, int index, ObjectData? saved)
    {
        stage = "gate-bind";
        var gate = child.GetComponents<Portal>().Single();
        var damage = child.GetComponents<Damageable>().Single();
        if (saved == null && index == 0) log.LogInfo($"Inactive gate queueBound={gate._spawnQueue != null} damageBound={gate._damageable != null} animatorBound={gate._animator != null}");
        if (gate.type != Portal.Type.Regular || child.gameObject.activeInHierarchy || !damage.useHitPoints ||
            index < 0 || damage.initialHitPoints <= 0 || gate._spawnQueue is { Count: > 0 } ||
            gate._damageable != null && gate._damageable != damage) throw new InvalidDataException();
        // Distinguish same-prefab neighbours even if records are accidentally joined in list order.
        int hp = damage.initialHitPoints - index % damage.initialHitPoints;
        gate._damageable = damage;
        gate._animator ??= child.GetComponent<Animator>();
        gate._animSync ??= child.GetComponent<AnimationSync>();
        gate._spawnQueue ??= new();
        // 停用副本不会经由 Awake 缓存碎片列表。仅关联副本自身，不运行重建或网络逻辑。
        gate._allChunks ??= child.GetComponentsInChildren<Debris>(true).ToArray();
        gate._chunksToRebuild ??= new();
        gate.closeTrees ??= new();
        if (gate.debris != null)
            foreach (var group in gate.debris)
            {
                if (group == null || !group.transform.IsChildOf(child.transform)) throw new InvalidDataException();
                group._allDebris ??= group.GetComponentsInChildren<Debris>(true).ToArray();
            }
        if (index == 0 || saved != null && index == 5)
            log.LogInfo($"Inactive gate bindings animator={gate._animator != null} sync={gate._animSync != null} chunks={gate._allChunks.Length} trees={gate.closeTrees.Count} restoring={saved != null}");
        if (gate._damageable != damage || gate._spawnQueue.Count != 0 ||
            gate._animator != null && !gate._animator.transform.IsChildOf(child.transform) ||
            gate._animSync != null && !gate._animSync.transform.IsChildOf(child.transform)) throw new InvalidDataException();

        if (saved == null)
        {
            gate._state_k__BackingField = Portal.State.Closed;
            gate._holdOpen = false;
            gate._rebuildTimeRemaining = 0;
            damage._hitPoints = hp;
            damage._isInvulnerable = damage.isInvulnerableInitially;
        }
        else
        {
            var portalData = Part<PortalData>(saved, nameof(Portal));
            var damageData = Part<DamageableData>(saved, nameof(Damageable));
            if (portalData.state != Portal.State.Closed || portalData.spawnQueue is not { Length: 0 } ||
                portalData.holdOpen || portalData.rebuildTimeRemaining != 0) throw new InvalidDataException();
            // 已关闭的停用副本不具备 Open → Close 过渡需要的运行时对象。
            // 保留 holdOpen 与生命值哨兵，原生 ApplyData 不生效仍会失败。
            gate._state_k__BackingField = Portal.State.Closed;
            gate._holdOpen = true;
            damage._hitPoints = hp + 1;
            damage._isInvulnerable = !damage.isInvulnerableInitially;
            stage = "gate-damage-apply";
            damage.Persistent_IBehaviour_ApplyData(damageData);
            stage = "gate-portal-apply";
            try { gate.Persistent_IBehaviour_ApplyData(portalData); }
            catch
            {
                log.LogInfo($"Inactive gate apply closed={gate.state == Portal.State.Closed} released={!gate._holdOpen} queueEmpty={gate._spawnQueue?.Count == 0} audioBound={gate._loopEmitter != null} soundAsset={gate.loopSound != null} headerBound={gate.parentHeaderRef != null}");
                throw;
            }
        }
        stage = "gate-portal-retrieve";
        var portal = gate.Persistent_IBehaviour_RetrieveData().Cast<PortalData>();
        stage = "gate-damage-retrieve";
        var health = damage.Persistent_IBehaviour_RetrieveData().Cast<DamageableData>();
        stage = "gate-state";
        if (gate.type != Portal.Type.Regular || gate.state != Portal.State.Closed || gate._spawnQueue.Count != 0 ||
            gate._holdOpen || gate._rebuildTimeRemaining != 0 || portal.state != gate.state || portal.holdOpen ||
            portal.rebuildTimeRemaining != 0 || portal.spawnQueue is not { Length: 0 }) throw new InvalidDataException();
        stage = "gate-health";
        if (damage._hitPoints != hp || damage._isInvulnerable != damage.isInvulnerableInitially ||
            health.hitPoints != damage._hitPoints || health.invulnerable != damage._isInvulnerable)
            throw new InvalidDataException();
        if (saved != null)
        {
            SameData(Part<PortalData>(saved, nameof(Portal)), portal);
            SameData(Part<DamageableData>(saved, nameof(Damageable)), health);
        }
        return obj => {
            stage = "gate-portal-record";
            SameData(portal, Part<PortalData>(obj, nameof(Portal)));
            stage = "gate-damage-record";
            SameData(health, Part<DamageableData>(obj, nameof(Damageable)));
        };
    }

    private static BlockInventory.Cerberus ReadPuzzle(PuzzleData state)
    {
        if (state.State != PuzzleState.NotSolved || state.PillarData?.Count != 3) throw new InvalidDataException();
        int mask = 0;
        for (int i = 0; i < state.PillarData.Count; i++)
            mask |= state.PillarData[i].State switch {
                PillarState.WaitingForItem => 0, PillarState.ItemAcquired => 1 << i, _ => throw new InvalidDataException()
            };
        if (mask == 7 || state.LootTrollSpawnAttempts < 0 || state.SpawnedLootTrolls < 0)
            throw new InvalidDataException();
        return new(mask, state.LootTrollSpawnAttempts, state.SpawnedLootTrolls, state.LastDayLootWasSpawned);
    }

    private Action<ObjectData> PreparePuzzle(Persistent child, Persistent template, ObjectData? saved,
        BlockInventory.Offer? initialOffer = null)
    {
        stage = "puzzle-bind";
        var spawn = child.GetComponents<SteedSpawn>().Single();
        var puzzle = child.GetComponents<CerberusPuzzleController>().Single();
        var pillars = child.GetComponentsInChildren<CerberusPuzzlePillar>(true);
        var expected = template.GetComponentsInChildren<CerberusPuzzlePillar>(true);
        if (saved == null) log.LogInfo($"Inactive puzzle pillars={pillars.Length} shardsBound={puzzle.puzzleShards != null} payableBound={puzzle._payable != null}");
        if (child.gameObject.activeInHierarchy || spawn.steeds.Single().steedType != SteedType.Cerberus ||
            puzzle._payable != null && puzzle._payable != spawn || pillars.Length != 3 || pillars.Length != expected.Length ||
            puzzle.puzzleShards is { Count: > 0 } existing && existing.Count != pillars.Length)
            throw new InvalidDataException();
        puzzle._payable = spawn;
        var shards = new Il2CppSystem.Collections.Generic.List<IPuzzleShard>();
        for (int i = 0; i < pillars.Length; i++)
        {
            stage = $"puzzle-pillar-{i}-bind";
            var pillar = pillars[i];
            // The native list is positional. Verify each sibling path against the trusted block before linking.
            var node = pillar.transform;
            var source = expected[i].transform;
            while (node != child.transform)
            {
                if (node == null || source == null || source == template.transform || node.GetSiblingIndex() != source.GetSiblingIndex())
                    throw new InvalidDataException();
                node = node.parent;
                source = source.parent;
            }
            if (source != template.transform || pillar.gameObject.activeInHierarchy ||
                pillar.GetComponentInParent<PuzzleController>(true) != puzzle ||
                pillar.puzzleController != null && pillar.puzzleController != puzzle ||
                puzzle.puzzleShards is { Count: > 0 } list && list[i].Pointer != pillar.Pointer)
                throw new InvalidDataException();
            stage = $"puzzle-pillar-{i}-payable";
            var payable = pillar.GetComponents<PayableComponent>().Single();
            if (pillar._payableComponent != null && pillar._payableComponent != payable ||
                payable._owner != null && payable._owner.Pointer != pillar.Pointer ||
                pillar._token != null && !pillar._token.transform.IsChildOf(child.transform)) throw new InvalidDataException();
            stage = $"puzzle-pillar-{i}-link";
            pillar._payableComponent = payable;
            payable._owner = pillar.Cast<IPayableComponentOwner>();
            pillar.puzzleController = puzzle;
            shards.Add(pillar.Cast<IPuzzleShard>());
            if (shards[i].Pointer != pillar.Pointer || shards[i].puzzleController != puzzle || payable._owner.Pointer != pillar.Pointer)
                throw new InvalidDataException();
        }
        stage = "puzzle-shards";
        puzzle.puzzleShards = shards;
        // Distinct pillar state tests the native list order without ever solving the puzzle.
        const PillarState first = PillarState.ItemAcquired;
        if (saved == null)
        {
            if (initialOffer is { } price)
            {
                stage = "puzzle-steed-initial";
                spawn.Persistent_IBehaviour_ApplyData(new SteedSpawnData { price = price.Price,
                    needsGems = price.NeedsGems, currency = (CurrencyType)price.Currency });
            }
            pillars[0]._state = first;
            puzzle._State_k__BackingField = (int)PuzzleState.NotSolved;
            puzzle._lootTrollSpawnAttempts = 2;
        }
        else
        {
            var steed = Part<SteedSpawnData>(saved, nameof(SteedSpawn));
            var state = Part<PuzzleData>(saved, nameof(CerberusPuzzleController));
            if (ReadPuzzle(state) is not { AcquiredMask: 1, Attempts: 2 })
                throw new InvalidDataException();
            spawn.price = steed.price + 1;
            pillars[0]._state = PillarState.WaitingForItem;
            puzzle._State_k__BackingField = (int)PuzzleState.NotStarted;
            puzzle._lootTrollSpawnAttempts = 0;
            stage = "puzzle-steed-apply";
            spawn.Persistent_IBehaviour_ApplyData(steed);
            stage = "puzzle-controller-apply";
            puzzle.ApplyData(state);
        }
        stage = "puzzle-steed-retrieve";
        var offer = spawn.Persistent_IBehaviour_RetrieveData().Cast<SteedSpawnData>();
        stage = "puzzle-controller-retrieve";
        var data = puzzle.RetrieveData().Cast<PuzzleData>();
        stage = "puzzle-state";
        if (spawn.price != offer.price || spawn.steeds.Single().steedType != SteedType.Cerberus ||
            puzzle._payable != spawn || puzzle.puzzleShards.Count != pillars.Length || data.PillarData.Count != pillars.Length ||
            data.State != PuzzleState.NotSolved || (int)data.State != puzzle.State ||
            puzzle._lootTrollSpawnAttempts != 2 || data.LootTrollSpawnAttempts != puzzle._lootTrollSpawnAttempts ||
            data.LastDayLootWasSpawned != puzzle._lastDayLootWasSpawned || data.SpawnedLootTrolls != puzzle._spawnedLootTrolls)
            throw new InvalidDataException();
        for (int i = 0; i < pillars.Length; i++)
        {
            stage = $"puzzle-pillar-{i}-retrieve";
            var pillar = pillars[i];
            if (puzzle.puzzleShards[i].Pointer != pillar.Pointer || pillar.puzzleController != puzzle ||
                pillar._state != (i == 0 ? first : PillarState.WaitingForItem) || data.PillarData[i].State != pillar._state ||
                pillar.RetrieveData().Cast<CerberusPuzzlePillarSaveData>().State != pillar._state)
                throw new InvalidDataException();
        }
        if (saved != null)
        {
            SameData(Part<SteedSpawnData>(saved, nameof(SteedSpawn)), offer);
            SameData(Part<PuzzleData>(saved, nameof(CerberusPuzzleController)), data);
        }
        return obj => {
            stage = "puzzle-steed-record";
            SameData(offer, Part<SteedSpawnData>(obj, nameof(SteedSpawn)));
            stage = "puzzle-controller-record";
            SameData(data, Part<PuzzleData>(obj, nameof(CerberusPuzzleController)));
            var router = Part<PersistentMultiRouterSaveData>(obj, nameof(PersistentMultiRouter));
            if (saved != null) SameData(Part<PersistentMultiRouterSaveData>(saved, nameof(PersistentMultiRouter)), router);
        };
    }
}
#endif
