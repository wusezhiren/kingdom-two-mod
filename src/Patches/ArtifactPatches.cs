using System.Reflection;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using KingdomThreeIslands.Core;
using KingdomThreeIslands.Models;
using UnityEngine;
using ItemType = ItemOfPower.ItemType;
using ItemAbility = Rulers.ItemBasedRulerAbility;

namespace KingdomThreeIslands.Patches;

/// <summary>接入经典战役的神器宿主、地块与原生存档进度。</summary>
internal static class ArtifactPatches
{
    private static readonly ItemType[] ClassicItems = { ItemType.ThorItem, ItemType.HeimdalItem, ItemType.HelItem };
    private static readonly Dictionary<ItemType, LevelBlock> RewardTemplates = new();
    private static LevelBlock? _shopTemplate;
    private static GameObject? _templateContainer;

    private static ArtifactRosterModel? ClassicRoster => CampaignPatches.IsClassicBiomeActive() &&
        RuntimeServices.Campaign is { IsClassicCampaign: true } campaign ? campaign.Artifacts : null;

    internal static void EnsurePlayerOneArtifactReady(Player? player, bool createHost = false)
    {
        if (AbilityPatches.IsCoopTransitioning) return;
        try
        {
            EnsureArtifactHost(player, createHost);
        }
        catch (Exception exception)
        {
            RuntimeServices.Interop?.WarnOnce("ItemBasedRulerAbility.PrepareClassicHost", $"Could not prepare the classic artifact ({exception.GetType().Name}).");
        }
    }

    private static void EnsureArtifactHost(Player? player, bool createHost)
    {
        if (ClassicRoster is not { } roster || !AbilityPatches.IsPlayerOne(player)) return;
        var rider = player!._activeRider;
        if (!InteropAccessor.IsAlive(rider)) return;

        RestoreProgress(roster);
        var host = player.transform.Find(ArtifactRosterModel.ClassicAbilityHostName);
        var hasHost = InteropAccessor.IsAlive(host);
        if (!hasHost && !createHost && roster.ActiveItem == ItemType.None) return;

        var biome = BiomeHolder.inst;
        if (biome.BiomeIndex != BiomeHolder.OakAndBirchBiomeIndex) return;
        var assets = biome.curBiomeAssets;
        if (InteropAccessor.IsAlive(assets)) EnsureArtifactPrefabs(assets);
        if (!hasHost)
        {
            var hostObject = new GameObject(ArtifactRosterModel.ClassicAbilityHostName);
            hostObject.SetActive(false);
            host = hostObject.transform;
            host.SetParent(player.transform, false);
        }

        var holder = host!.Find("ItemOfPowerHolder");
        if (!InteropAccessor.IsAlive(holder))
        {
            holder = new GameObject("ItemOfPowerHolder").transform;
            holder.SetParent(host, false);
        }

        var ability = host.GetComponent<ItemAbility>();
        if (!InteropAccessor.IsAlive(ability)) ability = host.gameObject.AddComponent<ItemAbility>();
        UpdateHostReferences();
        if (!host.gameObject.activeSelf)
        {
            host.gameObject.SetActive(true);
            // 原版初始化可能重设引用，启用后按当前君主模型校准。
            UpdateHostReferences();
        }

        var item = roster.ActiveItem;
        if (item != ItemType.None || createHost) AttachAnimationBridge(ability);
        if (ability.CurrentItemType != item || (item != ItemType.None && !HasEquipped(ability, item)))
            EquipLocal(ability, player, item);
        else if (item != ItemType.None &&
            (RuntimeServices.Abilities?.GetHandler(AbilitySlotType.ArtifactE) is not GameAbilitySlotHandler handler ||
            !InteropAccessor.SameNativeObject(handler.Owner, ability)))
            AbilityPatches.BindRuler(ability);

        void UpdateHostReferences()
        {
            ability.player = player;
            ability._rider = rider;
            ability._animator_k__BackingField = rider.Animator;
            ability._itemOfPowerHolder = holder.gameObject;
        }
    }

    private static bool IsClassicHost(ItemAbility ability) =>
        InteropAccessor.IsAlive(ability) && ability.gameObject.name == ArtifactRosterModel.ClassicAbilityHostName;

    private static ArtifactAnimEventBridge? AttachAnimationBridge(ItemAbility ability)
    {
        var animator = ability.animator;
        if (!InteropAccessor.IsAlive(animator)) return null;
        var bridge = animator.gameObject.GetComponent<ArtifactAnimEventBridge>();
        return InteropAccessor.IsAlive(bridge) ? bridge : animator.gameObject.AddComponent<ArtifactAnimEventBridge>();
    }

    [HarmonyPatch(typeof(ItemAbility), nameof(ItemAbility.OnP2JoinLeave), typeof(bool))]
    private static class ArtifactP2JoinLeavePatch
    {
        private static bool Prefix(ItemAbility __instance) => !IsClassicHost(__instance);
    }

    [HarmonyPatch(typeof(ItemAbility), nameof(ItemAbility.Activate))]
    private static class ArtifactActivatePatch
    {
        private static void Prefix(ItemAbility __instance, out ArtifactAnimEventBridge? __state)
        {
            __state = null;
            if (AbilityPatches.IsCoopTransitioning) return;
            try
            {
                if (!IsClassicHost(__instance) || !CampaignPatches.IsClassicBiomeActive() ||
                    !AbilityPatches.IsPlayerOne(__instance.player)) return;
                var bridge = AttachAnimationBridge(__instance);
                if (InteropAccessor.IsAlive(bridge) && bridge!.BeginActivation(__instance)) __state = bridge;
            }
            catch (Exception exception)
            {
                RuntimeServices.Interop?.WarnOnce("ItemBasedRulerAbility.Activate.PrepareEvent", $"Could not prepare the classic artifact animation event ({exception.GetType().Name}).");
            }
        }

        private static void Postfix(ArtifactAnimEventBridge? __state)
        {
            if (InteropAccessor.IsAlive(__state)) __state!.CompleteActivation();
        }

        private static void Finalizer(ItemAbility __instance, ArtifactAnimEventBridge? __state, Exception? __exception)
        {
            if (__exception is not null && InteropAccessor.IsAlive(__state)) __state!.MarkDispatched(__instance);
        }
    }

    [HarmonyPatch(typeof(ItemAbility), nameof(ItemAbility.OnAnimUseItem))]
    private static class ArtifactAnimUseItemPatch
    {
        private static void Prefix(ItemAbility __instance)
        {
            try
            {
                if (!IsClassicHost(__instance) || !InteropAccessor.IsAlive(__instance.animator)) return;
                var bridge = __instance.animator.GetComponent<ArtifactAnimEventBridge>();
                if (InteropAccessor.IsAlive(bridge)) bridge.MarkDispatched(__instance);
            }
            catch (Exception exception)
            {
                RuntimeServices.Interop?.WarnOnce("ItemBasedRulerAbility.OnAnimUseItem.TrackEvent", $"Could not track the classic artifact animation event ({exception.GetType().Name}).");
            }
        }
    }

    internal static void PrewarmClassicItems()
    {
        foreach (var type in ClassicItems) PrewarmItem(FindArtifactPrefab(type));
    }

    private static void PrewarmItem(ItemOfPower? item)
    {
        try
        {
            if (!CampaignPatches.IsClassicBiomeActive() || !InteropAccessor.IsAlive(item)) return;
            if (item!.TryCast<ThorItem>() is { } thor)
            {
                PrewarmPrefabReference(thor._lightningStrikePrefab);
                return;
            }
            if (item.itemType is not (ItemType.HeimdalItem or ItemType.HelItem)) return;

            // 按实际原生类型找生成的包装器，赫尔神器的枚举名与组件类名不同。
            var nativeTypeName = item.GetIl2CppType().FullName.Replace('/', '+');
            var wrapperType = typeof(ItemOfPower).Assembly.GetType(nativeTypeName);
            if (wrapperType is null || !typeof(ItemOfPower).IsAssignableFrom(wrapperType)) return;
            var nativeItem = wrapperType.IsInstanceOfType(item) ? item : Activator.CreateInstance(wrapperType, item.Pointer);

            // 生成的包装器以属性暴露原版字段，跳过场景组件与基础类的动画引用。
            for (var type = wrapperType; type is not null && type != typeof(ItemOfPower); type = type.BaseType)
            {
                foreach (var member in type.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
                {
                    if (member.GetMethod is null || member.GetIndexParameters().Length != 0) continue;
                    var fieldType = member.PropertyType;
                    if (typeof(GameObject).IsAssignableFrom(fieldType) || typeof(Component).IsAssignableFrom(fieldType))
                        PrewarmPrefabReference(member.GetValue(nativeItem));
                    else if (typeof(IEnumerable<UnityEngine.Object>).IsAssignableFrom(fieldType) &&
                        member.GetValue(nativeItem) is IEnumerable<UnityEngine.Object> references)
                        foreach (var reference in references) PrewarmPrefabReference(reference);
                }
            }
        }
        catch (Exception exception)
        {
            RuntimeServices.Interop?.WarnOnce("ItemOfPower.PrewarmEffects", $"Could not read the classic artifact effects ({exception.GetType().Name}).");
        }
    }

    private static void PrewarmPrefabReference(object? value)
    {
        var prefab = value is Component component && InteropAccessor.IsAlive(component) ? component.gameObject : value as GameObject;
        if (InteropAccessor.IsAlive(prefab) && !prefab!.scene.IsValid()) ClassicVfxPoolHelper.EnsurePool(prefab);
    }

    private static void EnsureArtifactPrefabs(BiomeSpecificAssets assets)
    {
        var items = assets.itemsOfPower;
        if (!InteropAccessor.IsAlive(items)) assets.itemsOfPower = items = new();
        var pairs = assets._itemOfPowerPairs;
        foreach (var type in ClassicItems)
        {
            ItemOfPower? prefab = null;
            foreach (var candidate in items)
            {
                if (!InteropAccessor.IsAlive(candidate) || candidate.itemType != type) continue;
                prefab = candidate;
                break;
            }
            if (!InteropAccessor.IsAlive(prefab))
            {
                prefab = FindArtifactPrefab(type);
                if (!InteropAccessor.IsAlive(prefab)) continue;
                items.Add(prefab!);
            }
            if (InteropAccessor.IsAlive(pairs) && (!pairs.ContainsKey(type) || !InteropAccessor.IsAlive(pairs[type])))
                pairs[type] = prefab!;
        }
        if (!InteropAccessor.IsAlive(pairs) && items.Count > 0) assets.InitializeRulerItemPairs();
    }

    private static BiomeData? FindNorseBiome()
    {
        var all = BiomeHolder.inst.biomeData;
        var index = BiomeHolder.NorselandsBiomeIndex;
        return InteropAccessor.IsAlive(all) && index >= 0 && index < all.Length ? all[index] : null;
    }

    private static ItemOfPower? FindArtifactPrefab(ItemType type)
    {
        var biome = FindNorseBiome();
        var assets = InteropAccessor.IsAlive(biome) ? biome!.biomeSpecificAssets : null;
        var items = InteropAccessor.IsAlive(assets) ? assets!.itemsOfPower : null;
        if (InteropAccessor.IsAlive(items))
        {
            foreach (var item in items!)
                if (IsPrefab(item) && item.itemType == type) return item;
        }
        return Resources.FindObjectsOfTypeAll<ItemOfPower>().FirstOrDefault(item => IsPrefab(item) && item.itemType == type);
    }

    private static void RestoreProgress(ArtifactRosterModel roster)
    {
        var save = CampaignSaveData.current;
        if (!InteropAccessor.IsAlive(save)) return;
        var statuses = save!.itemOfPowerStatuses;
        if (InteropAccessor.IsAlive(statuses))
        {
            foreach (var item in ClassicItems)
                if ((int)item < statuses.Length && save.GetRulerItemStatus(item).lockState == Player.LockState.Unlocked)
                    roster.MarkUnlocked(item);
        }
        var equipped = save.player1Appearance.rulerItem;
        if (roster.HasUnlocked(equipped)) roster.SetActive(equipped);
    }

    private static void RecordEquipment(ArtifactRosterModel roster, Player player, ItemType item)
    {
        roster.SetActive(item);
        player.equippedItemOfPower = item;
        var save = CampaignSaveData.current;
        if (!InteropAccessor.IsAlive(save)) return;
        var appearance = save!.player1Appearance;
        appearance.rulerItem = item;
        save.player1Appearance = appearance;
    }

    private static ItemAbility? FindHost(Player player)
    {
        var host = player.transform.Find(ArtifactRosterModel.ClassicAbilityHostName);
        return InteropAccessor.IsAlive(host) ? host!.GetComponent<ItemAbility>() : null;
    }

    private static bool HasEquipped(ItemAbility ability, ItemType item) =>
        ability.CurrentItemType == item && InteropAccessor.IsAlive(ability.CurrentItem) && ability.CurrentItem.itemType == item;

    private static void EquipLocal(ItemAbility ability, Player player, ItemType item)
    {
        try
        {
            ability.SetRulerItemLocal(item);
        }
        catch (Exception exception)
        {
            RuntimeServices.Interop?.WarnOnce("ItemBasedRulerAbility.SetRulerItemLocal", exception.Message);
            if (item == ItemType.None)
            {
                ClearItems(ability);
                ability.CurrentItemType = ItemType.None;
            }
        }
        if (item != ItemType.None && !HasEquipped(ability, item)) AttachPrefab(ability, player, item);
        else PrewarmItem(ability.CurrentItem);
        AbilityPatches.BindRuler(ability);
    }

    private static void AttachPrefab(ItemAbility ability, Player player, ItemType item)
    {
        var holder = ability._itemOfPowerHolder;
        var prefab = FindArtifactPrefab(item);
        if (!InteropAccessor.IsAlive(holder) || !InteropAccessor.IsAlive(prefab))
        {
            RuntimeServices.Interop?.WarnOnce("ItemOfPower." + item, "The original artifact prefab or its holder is missing.");
            return;
        }

        ClearItems(ability);
        var instance = UnityEngine.Object.Instantiate(prefab!, holder.transform, false);
        instance._player = player;
        ability._itemOfPower = instance;
        ability.CurrentItemType = item;
        instance.gameObject.SetActive(true);
        PrewarmItem(instance);
    }

    private static void ClearItems(ItemAbility ability)
    {
        var holder = ability._itemOfPowerHolder;
        if (!InteropAccessor.IsAlive(holder)) return;
        foreach (var oldItem in holder.GetComponentsInChildren<ItemOfPower>(true))
        {
            if (!InteropAccessor.IsAlive(oldItem)) continue;
            oldItem.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(oldItem.gameObject);
        }
        ability._itemOfPower = null;
    }

    /// <summary>同一组地块参与岛屿重建，已领取的奖励交由原版存档和交互门禁恢复。</summary>
    [HarmonyPatch(typeof(LevelLayout), nameof(LevelLayout.Generate), typeof(LevelConfig))]
    private static class ArtifactLayoutPatch
    {
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(LevelLayout __instance, LevelConfig __0)
        {
            if (!CampaignPatches.IsClassicBiomeActive() || !InteropAccessor.IsAlive(__instance) ||
                !InteropAccessor.IsAlive(__0) || !InteropAccessor.IsAlive(__instance.layout)) return;
            var type = ArtifactRosterModel.GetClassicIslandArtifact(SteedPoolLayoutPatch.ResolveIslandIndex(__0) + 1);
            if (type == ItemType.None) return;

            var reward = GetTemplate(type);
            var shop = GetTemplate(ItemType.None);
            // 地块列表可能来自生态资源，副本仅供当前布局使用。
            var blocks = new Il2CppSystem.Collections.Generic.List<LevelBlock>();
            if (InteropAccessor.IsAlive(__instance.blocks))
                foreach (var block in __instance.blocks) blocks.Add(block);

            AddPlacement(reward, type, LevelBlockSide.Right);
            AddPlacement(shop, ItemType.None, LevelBlockSide.Left);
            __instance.blocks = blocks;

            void AddPlacement(LevelBlock? template, ItemType match, LevelBlockSide preferred)
            {
                if (!InteropAccessor.IsAlive(template)) return;
                if (!Enumerable.Range(0, blocks.Count).Any(i => InteropAccessor.SameNativeObject(blocks[i], template)))
                    blocks.Add(template!);
                foreach (var placed in __instance.layout)
                {
                    if (InteropAccessor.IsAlive(placed) && InteropAccessor.IsAlive(placed.block) && FindTarget(placed.block, match) is not null)
                        return;
                }
                var other = preferred == LevelBlockSide.Left ? LevelBlockSide.Right : LevelBlockSide.Left;
                if (!TryPlace(preferred) && !TryPlace(other))
                    RuntimeServices.Log?.LogWarning($"Could not place the classic artifact block for {match} on either side.");

                bool TryPlace(LevelBlockSide side)
                {
                    var count = __instance.layout.Count;
                    try
                    {
                        __instance.AddBlock(__0, template, false, new Il2CppSystem.Nullable<LevelBlockSide>(side));
                    }
                    catch (Exception exception)
                    {
                        RuntimeServices.Interop?.WarnOnce("LevelLayout.AddBlock." + match, exception.Message);
                    }
                    return __instance.layout.Count > count;
                }
            }
        }
    }

    private static LevelBlock? GetTemplate(ItemType item)
    {
        var isShop = item == ItemType.None;
        var cached = isShop ? _shopTemplate : RewardTemplates.GetValueOrDefault(item);
        if (InteropAccessor.IsAlive(cached)) return cached;

        var original = FindOriginal(item);
        if (!IsPrefab(original))
        {
            RuntimeServices.Interop?.WarnOnce("ArtifactBlock." + item, "No original artifact block or shop prefab was found.");
            return null;
        }

        if (!InteropAccessor.IsAlive(_templateContainer))
        {
            _templateContainer = new GameObject("KingdomThreeIslandsArtifactTemplates");
            _templateContainer.hideFlags = HideFlags.HideInHierarchy;
            _templateContainer.SetActive(false);
            UnityEngine.Object.DontDestroyOnLoad(_templateContainer);
        }

        var sourceBlock = original!.GetComponentInParent<LevelBlock>(true);
        var clone = UnityEngine.Object.Instantiate(IsPrefab(sourceBlock) ? sourceBlock.gameObject : original.gameObject,
            _templateContainer!.transform, false);
        var block = clone.GetComponent<LevelBlock>();
        if (!InteropAccessor.IsAlive(block))
        {
            var wrapper = new GameObject(clone.name + "Block");
            wrapper.transform.SetParent(_templateContainer.transform, false);
            clone.transform.SetParent(wrapper.transform, false);
            clone.transform.localPosition = Vector3.zero;
            block = wrapper.AddComponent<LevelBlock>();
            block.groupOne = LevelBlockGroup.Statues;
        }

        clone.SetActive(true);
        if (isShop) ClassicVfxPoolHelper.PrewarmStatue(block);
        block.ComputeDimensions();
        const float scale = 0.8f;
        var visuals = new List<Transform>();
        foreach (var renderer in clone.GetComponentsInChildren<Renderer>(true))
        {
            if (!InteropAccessor.IsAlive(renderer) || InteropAccessor.SameNativeObject(renderer.transform, block.transform) ||
                renderer.transform.childCount != 0 || InteropAccessor.IsAlive(renderer.GetComponent<Collider2D>()) ||
                InteropAccessor.IsAlive(renderer.GetComponent<Collider>()) || InteropAccessor.IsAlive(renderer.GetComponent<Payable>()) ||
                visuals.Any(other => InteropAccessor.SameNativeObject(other, renderer.transform))) continue;
            visuals.Add(renderer.transform);
            renderer.transform.localScale = Vector3.Scale(renderer.transform.localScale, new Vector3(scale, scale, 1f));
        }
        block._left *= scale;
        block._right *= scale;
        block._width = Mathf.Max(2, Mathf.RoundToInt(block._width * scale));
        block._dimensionsComputed = true;

        if (isShop) _shopTemplate = block;
        else RewardTemplates[item] = block;
        return block;
    }

    private static Component? FindOriginal(ItemType item)
    {
        var biome = FindNorseBiome();
        var groups = new HashSet<LevelBlockGroup>();
        if (InteropAccessor.IsAlive(biome) && InteropAccessor.IsAlive(biome!.levelConfigs))
        {
            foreach (var config in biome.levelConfigs)
            {
                if (!InteropAccessor.IsAlive(config) || !InteropAccessor.IsAlive(config.groupCounts)) continue;
                foreach (var count in config.groupCounts)
                    if (InteropAccessor.IsAlive(count) && count.count.max > 0) groups.Add(count.group);
            }
        }

        var blocks = Resources.FindObjectsOfTypeAll<LevelBlock>().Where(IsPrefab).ToArray();
        var candidates = blocks.Where(block =>
            groups.Contains(block.groupOne) || groups.Contains(block.groupTwo) || groups.Contains(block.groupThree)).ToArray();
        var target = candidates.Select(block => FindTarget(block, item, includePuzzle: false)).FirstOrDefault(IsPrefab) ??
            candidates.Select(block => FindTarget(block, item)).FirstOrDefault(IsPrefab);
        if (IsPrefab(target)) return target;

        if (item == ItemType.None)
        {
            var assets = InteropAccessor.IsAlive(biome) ? biome!.biomeSpecificAssets : null;
            if (InteropAccessor.IsAlive(assets))
            {
                if (InteropAccessor.IsAlive(assets!.uniqueShopPrefabs))
                    foreach (var shop in assets.uniqueShopPrefabs)
                        if (IsPrefab(shop) && FindTarget(shop, item) is { } match) return match;
                if (InteropAccessor.IsAlive(assets.uniquePrefabMasterCopies))
                    foreach (var copy in assets.uniquePrefabMasterCopies)
                        if (IsPrefab(copy) && FindTarget(copy, item) is { } match) return match;
            }
            return blocks.Select(block => FindTarget(block, item)).FirstOrDefault(IsPrefab) ??
                Resources.FindObjectsOfTypeAll<ChangeItemOfPowerShop>().FirstOrDefault(IsPrefab);
        }
        return blocks.Select(block => FindTarget(block, item, includePuzzle: false)).FirstOrDefault(IsPrefab) ??
            blocks.Select(block => FindTarget(block, item)).FirstOrDefault(IsPrefab) ??
            Resources.FindObjectsOfTypeAll<ItemOfPowerReward>().FirstOrDefault(reward => IsPrefab(reward) && reward._rewardType == item);
    }

    private static Component? FindTarget(Component root, ItemType item, bool includePuzzle = true)
    {
        if (item == ItemType.None)
        {
            var shop = root.GetComponentInChildren<ChangeItemOfPowerShop>(true);
            return InteropAccessor.IsAlive(shop) ? shop : null;
        }
        foreach (var reward in root.GetComponentsInChildren<ItemOfPowerReward>(true))
            if (InteropAccessor.IsAlive(reward) && reward._rewardType == item) return reward;
        if (!includePuzzle) return null;
        Component? puzzle = item switch
        {
            ItemType.ThorItem => root.GetComponentInChildren<ThorPuzzleHammer>(true),
            ItemType.HeimdalItem => root.GetComponentInChildren<HeimdallPuzzleHorn>(true),
            _ => null
        };
        if (item == ItemType.ThorItem && !InteropAccessor.IsAlive(puzzle))
            puzzle = root.GetComponentInChildren<ThorPuzzleController>(true);
        return InteropAccessor.IsAlive(puzzle) ? puzzle : null;
    }

    private static bool IsPrefab(Component? component) =>
        InteropAccessor.IsAlive(component) && !component!.gameObject.scene.IsValid();

    /// <summary>经典战役校验君主外观时保留存档中的三种神器。</summary>
    [HarmonyPatch]
    private static class ArtifactAppearancePatch
    {
        private static MethodBase? TargetMethod() => RulerPatches.FindOptionalTarget(typeof(CampaignSaveData),
            "CheckAndModifyRulerApperance", typeof(CampaignSaveData.PlayerAppearance).MakeByRefType());
        private static bool Prepare() => TargetMethod() is not null;

        private static void Prefix(ref CampaignSaveData.PlayerAppearance __0, out ItemType __state) => __state = __0.rulerItem;

        private static void Postfix(CampaignSaveData __instance, ref CampaignSaveData.PlayerAppearance __0, ItemType __state)
        {
            if (!InteropAccessor.IsAlive(__instance) || __instance.BiomeIndex != BiomeHolder.OakAndBirchBiomeIndex ||
                !ClassicItems.Contains(__state)) return;
            var configured = RuntimeServices.Config?.PreferredBiomeIndexOverride.Value ?? -1;
            if (configured < 0 || configured == __instance.BiomeIndex) __0.rulerItem = __state;
        }
    }

    /// <summary>保留原版奖励发放与谜题回调，并将经典进度写回活动存档。</summary>
    [HarmonyPatch(typeof(ItemOfPowerReward))]
    private static class ItemOfPowerRewardPatch
    {
        [HarmonyPatch(nameof(ItemOfPowerReward.RewardItemToPlayer), typeof(Player))]
        [HarmonyPrefix]
        private static void BeforeReward(Player __0) => EnsurePlayerOneArtifactReady(__0, createHost: true);

        [HarmonyPatch(nameof(ItemOfPowerReward.RewardItemToPlayer), typeof(Player))]
        [HarmonyPostfix]
        private static void AfterReward(ItemOfPowerReward __instance, Player __0)
        {
            var item = __instance._rewardType;
            if (ClassicRoster is not { } roster || !ClassicItems.Contains(item) || !AbilityPatches.IsPlayerOne(__0)) return;
            roster.MarkUnlocked(item);
            var save = CampaignSaveData.current;
            if (InteropAccessor.IsAlive(save)) save!.SetRulerItemLockState(item, Player.LockState.Unlocked);
            RecordEquipment(roster, __0, item);
            EnsurePlayerOneArtifactReady(__0);
        }

        [HarmonyPatch(nameof(ItemOfPowerReward.CanPay), typeof(Player))]
        [HarmonyPostfix]
        private static void AfterCanPay(ItemOfPowerReward __instance, Player __0, ref bool __result)
        {
            if (__result && ClassicRoster is { } roster && AbilityPatches.IsPlayerOne(__0) &&
                roster.HasUnlocked(__instance._rewardType)) __result = false;
        }
    }

    /// <summary>原版装备路径成功后更新一号玩家的装备和技能槽。</summary>
    [HarmonyPatch]
    private static class ItemBasedRulerAbilitySetItemPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            var type = typeof(ItemAbility);
            if (RulerPatches.FindOptionalTarget(type, nameof(ItemAbility.SetItem), typeof(ItemType)) is { } set) yield return set;
            if (RulerPatches.FindOptionalTarget(type, nameof(ItemAbility.SetRulerItemLocal), typeof(ItemType)) is { } local) yield return local;
            if (RulerPatches.FindOptionalTarget(type, nameof(ItemAbility.SetRulerItemForLoaderPlayer), typeof(ItemType), typeof(Color)) is { } loader)
                yield return loader;
        }

        private static void Postfix(ItemAbility __instance, ItemType __0)
        {
            if (AbilityPatches.IsCoopTransitioning) return;
            try
            {
                SyncEquippedItem(__instance, __0);
            }
            catch (Exception exception)
            {
                RuntimeServices.Interop?.WarnOnce("ItemBasedRulerAbility.SetItem", $"Could not sync the classic artifact ({exception.GetType().Name}).");
            }
        }

        private static void SyncEquippedItem(ItemAbility __instance, ItemType __0)
        {
            if (ClassicRoster is not { } roster) return;
            var player = AbilityPatches.ResolveRulerPlayer(__instance);
            if (!AbilityPatches.IsPlayerOne(player)) return;

            if (__0 == ItemType.None)
            {
                if (!InteropAccessor.SameNativeObject(FindHost(player!), __instance) || __instance.CurrentItemType != ItemType.None) return;
                ClearItems(__instance);
                RecordEquipment(roster, player!, ItemType.None);
            }
            else
            {
                if (!ClassicItems.Contains(__0)) return;
                if (!HasEquipped(__instance, __0) && InteropAccessor.SameNativeObject(FindHost(player!), __instance))
                    AttachPrefab(__instance, player!, __0);
                if (!HasEquipped(__instance, __0)) return;
                roster.MarkUnlocked(__0);
                var save = CampaignSaveData.current;
                if (InteropAccessor.IsAlive(save) && save!.GetRulerItemStatus(__0).lockState != Player.LockState.Unlocked)
                    save.SetRulerItemLockState(__0, Player.LockState.Unlocked);
                RecordEquipment(roster, player!, __0);
            }
            PrewarmItem(__instance.CurrentItem);
            AbilityPatches.BindRuler(__instance);
        }
    }

    /// <summary>同步力量之石的原生轮播候选并限制金币购买目标。</summary>
    [HarmonyPatch(typeof(ChangeItemOfPowerShop))]
    private static class ChangeItemOfPowerShopPatch
    {
        [HarmonyPatch(nameof(ChangeItemOfPowerShop.Awake))]
        [HarmonyPostfix]
        private static void AfterAwake(ChangeItemOfPowerShop __instance)
        {
            if (CampaignPatches.IsClassicBiomeActive()) ClassicVfxPoolHelper.EnsurePool(__instance.swapItemEffect);
            RefreshChoices(__instance);
        }

        [HarmonyPatch(nameof(ChangeItemOfPowerShop.UpdateShrineVisuals))]
        [HarmonyPrefix]
        private static void BeforeVisuals(ChangeItemOfPowerShop __instance) => RefreshChoices(__instance);

        [HarmonyPatch(nameof(ChangeItemOfPowerShop.CanPay), typeof(Player))]
        [HarmonyPrefix]
        private static bool BeforeCanPay(ChangeItemOfPowerShop __instance, Player __0, ref bool __result)
        {
            if (ClassicRoster is not { } roster) return true;
            RefreshChoices(__instance);
            if (AbilityPatches.IsPlayerOne(__0) && roster.HasUnlocked(SelectedItem(__instance))) return true;
            __result = false;
            return false;
        }

        [HarmonyPatch(nameof(ChangeItemOfPowerShop.Pay))]
        [HarmonyPrefix]
        private static bool BeforePay(ChangeItemOfPowerShop __instance, out ItemType __state)
        {
            __state = ItemType.None;
            if (ClassicRoster is not { } roster) return true;
            var player = __instance.interactingPlayer;
            var selected = SelectedItem(__instance);
            if (!AbilityPatches.IsPlayerOne(player) || !roster.HasUnlocked(selected)) return false;
            EnsurePlayerOneArtifactReady(player, createHost: true);
            __state = selected;
            return true;
        }

        [HarmonyPatch(nameof(ChangeItemOfPowerShop.Pay))]
        [HarmonyPostfix]
        private static void AfterPay(ItemType __state)
        {
            if (__state == ItemType.None || ClassicRoster is not { } roster) return;
            var player = AbilityPatches.FindPlayerOne();
            if (!InteropAccessor.IsAlive(player) || FindHost(player!) is not { } ability || !InteropAccessor.IsAlive(ability)) return;
            if (!HasEquipped(ability, __state)) EquipLocal(ability, player!, __state);
            if (HasEquipped(ability, __state)) RecordEquipment(roster, player!, __state);
        }

        private static ItemType SelectedItem(ChangeItemOfPowerShop shop)
        {
            var items = shop._allItemsOfPower;
            var index = shop.currentItemIndex;
            return InteropAccessor.IsAlive(items) && index >= 0 && index < items.Count ? items[index] : ItemType.None;
        }

        private static void RefreshChoices(ChangeItemOfPowerShop shop)
        {
            if (ClassicRoster is not { } roster || !InteropAccessor.IsAlive(shop.ItemsToShow) ||
                !InteropAccessor.IsAlive(shop._allItemsOfPower) || !InteropAccessor.IsAlive(shop._allSpriteRenderers)) return;

            RestoreProgress(roster);
            var selected = SelectedItem(shop);
            // 原版轮播使用两个并行列表，空位为未解锁时提供安全的显示索引。
            var choices = new List<(ItemType Item, SpriteRenderer Sprite)> { (ItemType.None, shop.itemNone) };
            foreach (var data in shop.ItemsToShow)
            {
                if (!InteropAccessor.IsAlive(data) || !roster.HasUnlocked(data.ItemType) ||
                    !InteropAccessor.IsAlive(data.SpriteRenderer) || choices.Exists(choice => choice.Item == data.ItemType)) continue;
                choices.Add((data.ItemType, data.SpriteRenderer));
            }
            if (choices.Count == shop._allItemsOfPower.Count &&
                Enumerable.Range(0, choices.Count).All(i => choices[i].Item == shop._allItemsOfPower[i])) return;
            var items = new Il2CppSystem.Collections.Generic.List<ItemType>();
            var sprites = new Il2CppSystem.Collections.Generic.List<SpriteRenderer>();
            foreach (var choice in choices)
            {
                items.Add(choice.Item);
                sprites.Add(choice.Sprite);
            }
            foreach (var data in shop.ItemsToShow)
                if (InteropAccessor.IsAlive(data) && InteropAccessor.IsAlive(data.SpriteRenderer))
                    data.SpriteRenderer.enabled = items.Contains(data.ItemType);
            shop._allItemsOfPower = items;
            shop._allSpriteRenderers = sprites;
            shop.currentItemIndex = Math.Max(0, items.IndexOf(selected));
        }
    }
}

/// <summary>在当前一号玩家动画器上接收神器施法事件。</summary>
public sealed class ArtifactAnimEventBridge : MonoBehaviour
{
    private ItemAbility? _ability;
    private ItemOfPower? _item;
    private int _coopRevision;
    private bool _fallbackPending;

    /// <summary>构造 IL2CPP 注入实例。</summary>
    public ArtifactAnimEventBridge(IntPtr ptr) : base(ptr) { }

    internal static void Register() => ClassInjector.RegisterTypeInIl2Cpp<ArtifactAnimEventBridge>();

    internal bool BeginActivation(ItemAbility ability)
    {
        var item = ability.CurrentItem;
        if (!InteropAccessor.IsAlive(item) || ability._isAbilityAnimationRunning || ability._channelingStarted) return false;
        ClearActivation();
        _ability = ability;
        _item = item;
        _coopRevision = AbilityPatches.CoopRevision;
        return true;
    }

    internal void CompleteActivation()
    {
        try
        {
            // 原版对无动画神器可能立即发动，只有原版正在等待动画时才安排补发。
            if (InteropAccessor.IsAlive(_ability) && _ability!._isAbilityAnimationRunning) _fallbackPending = true;
            else ClearActivation();
        }
        catch (Exception exception)
        {
            ClearActivation();
            RuntimeServices.Interop?.WarnOnce("ArtifactAnimEventBridge.CompleteActivation", $"Could not schedule the classic artifact effect ({exception.GetType().Name}).");
        }
    }

    internal void MarkDispatched(ItemAbility ability)
    {
        if (InteropAccessor.SameNativeObject(_ability, ability)) ClearActivation();
    }

    /// <summary>将当前神器施法的动画事件送往独立宿主。</summary>
    public void OnAnimUseItem() => Dispatch();

    /// <summary>在本帧动画事件阶段结束后补发缺失的神器事件。</summary>
    public void LateUpdate()
    {
        if (_fallbackPending) Dispatch();
    }

    /// <summary>换模型或坐骑时丢弃旧动画器的待发事件。</summary>
    public void OnDisable() => ClearActivation();

    private void Dispatch()
    {
        var ability = _ability;
        var item = _item;
        ClearActivation();
        try
        {
            if (AbilityPatches.IsCoopTransitioning || _coopRevision != AbilityPatches.CoopRevision ||
                !CampaignPatches.IsClassicBiomeActive() || !InteropAccessor.IsAlive(ability) ||
                !InteropAccessor.IsAlive(item) || !ability!.isActiveAndEnabled || !ability._isAbilityAnimationRunning ||
                !InteropAccessor.SameNativeObject(ability.CurrentItem, item)) return;

            var player = ability.player;
            if (!AbilityPatches.IsPlayerOne(player)) return;
            var rider = player!._activeRider;
            if (!InteropAccessor.IsAlive(rider) || !InteropAccessor.IsAlive(rider.Animator) ||
                !InteropAccessor.SameNativeObject(rider.Animator.gameObject, gameObject)) return;

            // 复用原版事件消费逻辑，保留即时触发、引导、冷却与动画收尾的分支。
            ability.OnAnimUseItem();
        }
        catch (Exception exception)
        {
            RuntimeServices.Interop?.WarnOnce("ArtifactAnimEventBridge.OnAnimUseItem", $"Could not dispatch the classic artifact effect ({exception.GetType().Name}).");
        }
    }

    private void ClearActivation()
    {
        _ability = null;
        _item = null;
        _fallbackPending = false;
    }
}
