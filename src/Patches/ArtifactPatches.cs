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

    // equippedItemOfPower 的 setter 会再次进入 ItemAbility.SetItem 的 Harmony 补丁。
    // 记录装备时必须截断这条回环，否则 Pay/奖励发放会递归到 Stack overflow。
    [ThreadStatic] private static bool _recordingEquipment;
    private static float _nextArtifactTickAt;
    private static int _artifactTickScene = -1;
    private static readonly Dictionary<int, float> ArtifactStuckSince = new();
    private static readonly HashSet<string> ArtifactProbeLogs = new();
    private static readonly Dictionary<ItemType, ItemOfPower> ResourceArtifacts = new();
    private static bool _resourceArtifactsScanned;

    private static ArtifactRosterModel? ClassicRoster => CampaignPatches.IsClassicBiomeActive() &&
        RuntimeServices.Campaign is { IsClassicCampaign: true } campaign ? campaign.Artifacts : null;

    internal static void EnsurePlayerOneArtifactReady(Player? player, bool createHost = false)
    {
        if (!AbilityPatches.IsPlayerOne(player)) return;
        EnsureArtifactReady(player, createHost);
    }

    internal static void EnsureArtifactReady(Player? player, bool createHost = false)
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
        if (ClassicRoster is not { } roster || !AbilityPatches.IsManagedLocalPlayer(player)) return;
        var rider = player!._activeRider;
        if (!InteropAccessor.IsAlive(rider)) return;

        var isPlayerOne = AbilityPatches.IsPlayerOne(player);
        if (isPlayerOne) RestoreProgress(roster);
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

        var item = isPlayerOne ? roster.ActiveItem : SavedRulerItem(player!);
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

    private static ItemType SavedRulerItem(Player player)
    {
        var save = CampaignSaveData.current;
        if (!InteropAccessor.IsAlive(save)) return ItemType.None;
        var appearance = AbilityPatches.IsPlayerTwo(player) ? save!.player2Appearance : save!.player1Appearance;
        return appearance.rulerItem;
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
        foreach (var type in ArtifactRosterModel.AllArtifacts) PrewarmItem(FindArtifactPrefab(type));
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
        foreach (var type in ArtifactRosterModel.AllArtifacts)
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
        var holder = BiomeHolder.inst;
        var all = InteropAccessor.IsAlive(holder) ? holder!.biomeData : null;
        var index = BiomeHolder.NorselandsBiomeIndex;
        return InteropAccessor.IsAlive(all) && index >= 0 && index < all!.Length ? all[index] : null;
    }

    private static ItemOfPower? FindArtifactPrefab(ItemType type)
    {
        var holder = BiomeHolder.inst;
        var biomes = InteropAccessor.IsAlive(holder) ? holder!.biomeData : null;
        if (InteropAccessor.IsAlive(biomes))
        {
            foreach (var biome in biomes!)
            {
                var assets = InteropAccessor.IsAlive(biome) ? biome.biomeSpecificAssets : null;
                var items = InteropAccessor.IsAlive(assets) ? assets!.itemsOfPower : null;
                if (!InteropAccessor.IsAlive(items)) continue;
                foreach (var item in items!)
                    if (ClassicBlockInjector.IsTemplateSource(item) && item.itemType == type) return item;
            }
        }
        var loaded = Resources.FindObjectsOfTypeAll<ItemOfPower>()
            .FirstOrDefault(item => ClassicBlockInjector.IsTemplateSource(item) && item.itemType == type);
        if (InteropAccessor.IsAlive(loaded)) return loaded;
        var path = type switch
        {
            ItemType.ThorItem => "Prefabs/ItemsOfPower/ThorItem",
            ItemType.HeimdalItem => "Prefabs/ItemsOfPower/HeimdalItem",
            ItemType.HelItem => "Prefabs/ItemsOfPower/HelsHead",
            _ => null
        };
        if (path is not null)
        {
            var prefab = ClassicBlockInjector.LoadResource(path);
            var target = InteropAccessor.IsAlive(prefab) ? prefab!.GetComponentInChildren<ItemOfPower>(true) : null;
            if (ClassicBlockInjector.IsTemplateSource(target) && target!.itemType == type) return target;
        }
        return LoadArtifactFromResources(type);
    }

    private static ItemOfPower? LoadArtifactFromResources(ItemType type)
    {
        if (ResourceArtifacts.TryGetValue(type, out var cached) && ClassicBlockInjector.IsTemplateSource(cached))
            return cached;
        if (!_resourceArtifactsScanned)
        {
            _resourceArtifactsScanned = true;
            foreach (var folder in new[]
                     {
                         "Prefabs/ItemsOfPower", "Prefabs/ItemsOfPower/greece", "Prefabs/ItemsOfPower/egypt",
                         "Prefabs/ItemsOfPower/Egypt", "ItemsOfPower"
                     })
            {
                try
                {
                    foreach (var item in Resources.LoadAll<ItemOfPower>(folder))
                    {
                        if (!ClassicBlockInjector.IsTemplateSource(item)) continue;
                        if (!ResourceArtifacts.ContainsKey(item.itemType)) ResourceArtifacts[item.itemType] = item;
                    }
                    foreach (var root in Resources.LoadAll<GameObject>(folder))
                    {
                        if (!InteropAccessor.IsAlive(root)) continue;
                        foreach (var item in root.GetComponentsInChildren<ItemOfPower>(true))
                        {
                            if (!ClassicBlockInjector.IsTemplateSource(item)) continue;
                            if (!ResourceArtifacts.ContainsKey(item.itemType)) ResourceArtifacts[item.itemType] = item;
                        }
                    }
                }
                catch (Exception exception)
                {
                    RuntimeServices.Interop?.WarnOnce("ArtifactPatches.LoadAll." + folder,
                        $"Could not load artifact resources from {folder} ({exception.GetType().Name}).");
                }
            }
        }
        if (ResourceArtifacts.TryGetValue(type, out cached) && ClassicBlockInjector.IsTemplateSource(cached))
            return cached;

        var assetName = type switch
        {
            ItemType.LokiItem => "LokiStaff",
            ItemType.StaffOfRa => "StaffofRa",
            ItemType.BookOfTheDead => "BookoftheDead",
            ItemType.FlailOfAnubus => "FlailofAnubis",
            ItemType.ScepterOfKhonsu => "ScepterofKhonsu",
            _ => type.ToString()
        };
        foreach (var path in new[]
                 {
                     "Prefabs/ItemsOfPower/" + assetName, "Prefabs/ItemsOfPower/greece/" + assetName,
                     "Prefabs/ItemsOfPower/egypt/" + assetName, "Prefabs/ItemsOfPower/" + type, assetName
                 })
        {
            var prefab = ClassicBlockInjector.LoadResource(path);
            var item = InteropAccessor.IsAlive(prefab) ? prefab!.GetComponentInChildren<ItemOfPower>(true) : null;
            if (!ClassicBlockInjector.IsTemplateSource(item) || item!.itemType != type) continue;
            ResourceArtifacts[type] = item;
            RuntimeServices.Log?.LogInfo($"[ArtifactSelfTest] loaded prefab type={type} path={path} name={item.name}");
            return item;
        }
        return null;
    }

    internal static bool IsArtifactUnlocked(ItemType type)
    {
        var save = CampaignSaveData.current;
        return InteropAccessor.IsAlive(save) && InteropAccessor.IsAlive(save.itemOfPowerStatuses) &&
            (int)type < save.itemOfPowerStatuses.Length && save.GetRulerItemStatus(type).lockState == Player.LockState.Unlocked;
    }

    private static void RestoreProgress(ArtifactRosterModel roster)
    {
        var save = CampaignSaveData.current;
        if (!InteropAccessor.IsAlive(save)) return;
        var statuses = save!.itemOfPowerStatuses;
        if (InteropAccessor.IsAlive(statuses))
        {
            foreach (var item in ArtifactRosterModel.AllArtifacts)
                if ((int)item < statuses.Length && save.GetRulerItemStatus(item).lockState == Player.LockState.Unlocked)
                    roster.MarkUnlocked(item);
        }
        var equipped = save.player1Appearance.rulerItem;
        if (roster.HasUnlocked(equipped)) roster.SetActive(equipped);
    }

    private static void RecordEquipment(ArtifactRosterModel roster, Player player, ItemType item)
    {
        if (AbilityPatches.IsPlayerOne(player)) roster.SetActive(item);
        if (!_recordingEquipment && player.equippedItemOfPower != item)
        {
            _recordingEquipment = true;
            try
            {
                player.equippedItemOfPower = item;
            }
            finally
            {
                _recordingEquipment = false;
            }
        }
        var save = CampaignSaveData.current;
        if (!InteropAccessor.IsAlive(save)) return;
        var playerTwo = AbilityPatches.IsPlayerTwo(player);
        var appearance = playerTwo ? save!.player2Appearance : save!.player1Appearance;
        appearance.rulerItem = item;
        if (playerTwo) save.player2Appearance = appearance;
        else save.player1Appearance = appearance;
    }

    private static ItemAbility? FindHost(Player player)
    {
        var host = player.transform.Find(ArtifactRosterModel.ClassicAbilityHostName);
        return InteropAccessor.IsAlive(host) ? host!.GetComponent<ItemAbility>() : null;
    }

    private static bool HasEquipped(ItemAbility ability, ItemType item) =>
        ability.CurrentItemType == item && InteropAccessor.IsAlive(ability.CurrentItem) && ability.CurrentItem.itemType == item;

    [HarmonyPatch]
    private static class ClassicLokiRpcPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (var name in new[] { "SendTransform", "SendTransformTarget", "SendRevert", "SendCamReset" })
                if (RulerPatches.FindOptionalTarget(typeof(LokiStaff), name) is { } method) yield return method;
        }

        private static bool Prefix(LokiStaff __instance)
        {
            if (ClassicRoster is null) return true;
            var player = __instance.GetComponentInParent<Player>();
            return !AbilityPatches.IsManagedLocalPlayer(player);
        }
    }

    [HarmonyPatch(typeof(LokiStaff), nameof(LokiStaff.OnEnable))]
    private static class ClassicLokiEnablePatch
    {
        private static void Prefix(LokiStaff __instance, out Transform? __state)
        {
            __state = null;
            if (ClassicRoster is null) return;
            var player = __instance.GetComponentInParent<Player>();
            if (!AbilityPatches.IsManagedLocalPlayer(player) || !InteropAccessor.IsAlive(player!.steed)) return;
            var holder = __instance.transform.parent;
            var host = FindHost(player);
            if (!InteropAccessor.IsAlive(host) ||
                !InteropAccessor.SameNativeObject(host!._itemOfPowerHolder, holder.gameObject)) return;

            __state = holder;
            __instance.transform.SetParent(player.steed.transform, false);
        }

        private static Exception? Finalizer(LokiStaff __instance, Transform? __state, Exception? __exception)
        {
            if (InteropAccessor.IsAlive(__state)) __instance.transform.SetParent(__state, false);
            return __exception;
        }
    }

    private static void EquipLocal(ItemAbility ability, Player player, ItemType item)
    {
        if (item == ItemType.LokiItem)
        {
            AttachPrefab(ability, player, item);
            AbilityPatches.BindRuler(ability);
            return;
        }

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

        var wasActive = holder!.gameObject.activeSelf;
        holder.gameObject.SetActive(false);
        ItemOfPower? instance = null;
        try
        {
            ClearItems(ability);
            instance = UnityEngine.Object.Instantiate(prefab!, holder.transform, false);
            instance._player = player;
            ability._itemOfPower = instance;
            ability.CurrentItemType = item;
            instance.gameObject.SetActive(true);
        }
        finally
        {
            if (wasActive && InteropAccessor.IsAlive(holder)) holder.gameObject.SetActive(true);
        }
        if (!InteropAccessor.IsAlive(instance)) return;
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

    /// <summary>
    /// Keep the sandbox artifact host coherent after ruler and mount swaps, and recover an
    /// animation/channel flag that can otherwise leave the artifact permanently unusable.
    /// </summary>
    internal static void TickSandboxArtifacts()
    {
        if (!RuntimeServices.IsInGameplay || !CampaignPatches.IsClassicBiomeActive() || !RulerPatches.IsSandboxContext())
        {
            ResetArtifactTick(int.MinValue);
            return;
        }

        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;
        if (scene != _artifactTickScene) ResetArtifactTick(scene);
        if (Time.unscaledTime < _nextArtifactTickAt) return;
        _nextArtifactTickAt = Time.unscaledTime + 2f;

        var player = AbilityPatches.FindPlayerOne();
        if (!InteropAccessor.IsAlive(player)) return;
        var roster = ClassicRoster;
        var host = FindHost(player!);
        var activeItem = roster?.ActiveItem ?? ItemType.None;
        if (!InteropAccessor.IsAlive(host) || (activeItem != ItemType.None &&
            (!InteropAccessor.IsAlive(host!.CurrentItem) || host.CurrentItemType != activeItem)))
        {
            EnsurePlayerOneArtifactReady(player, createHost: true);
            host = FindHost(player!);
        }
        if (!InteropAccessor.IsAlive(host)) return;

        var currentType = ItemType.None;
        var currentItemType = ItemType.None;
        var running = false;
        var channeling = false;
        var cooldown = 0f;
        var remaining = 0f;
        var canCancel = false;
        var failure = string.Empty;
        try
        {
            currentType = host!.CurrentItemType;
            var item = host.CurrentItem;
            currentItemType = InteropAccessor.IsAlive(item) ? item.itemType : ItemType.None;
            running = host._isAbilityAnimationRunning;
            channeling = host._channelingStarted;
            cooldown = InteropAccessor.IsAlive(item) && item.ItemCooldown > 0f ? item.ItemCooldown : 0f;
            if (InteropAccessor.IsAlive(item))
            {
                var itemRemaining = item.CooldownRemaining();
                remaining = itemRemaining >= 0f ? itemRemaining : Math.Max(0f, item._nextActivationTime - Time.timeSinceLevelLoad);
            }
            canCancel = host.CanCancel();
        }
        catch (Exception exception)
        {
            failure = exception.GetType().Name + ":" + exception.Message;
        }

        if (currentType != ItemType.None && currentItemType != currentType)
            LogArtifactDefect(host!, $"item-mismatch current={currentType} actual={currentItemType} active={activeItem}");

        var id = host!.GetInstanceID();
        if (running || channeling)
        {
            if (!ArtifactStuckSince.TryGetValue(id, out var since)) ArtifactStuckSince[id] = Time.unscaledTime;
            else if (Time.unscaledTime - since > 12f)
            {
                RuntimeServices.Log?.LogWarning(
                    $"[ArtifactSelfTest] defect stuck item={currentType} running={running} channeling={channeling} " +
                    $"seconds={Time.unscaledTime - since:0.0} canCancel={canCancel}");
                try { host.CancelRulerAbility(); }
                catch (Exception exception)
                {
                    RuntimeServices.Log?.LogWarning(
                        $"[ArtifactSelfTest] cancel failed reason={exception.GetType().Name}:{exception.Message}");
                }
                if (host._isAbilityAnimationRunning) host._isAbilityAnimationRunning = false;
                if (host._channelingStarted) host._channelingStarted = false;
                ArtifactStuckSince[id] = Time.unscaledTime;
            }
        }
        else ArtifactStuckSince.Remove(id);

        var signature = $"{id}|{currentType}|{currentItemType}|{running}|{channeling}|{remaining > 0.001f}|{canCancel}|{failure}";
        if (!ArtifactProbeLogs.Add(signature)) return;
        RuntimeServices.Log?.LogInfo(
            $"[ArtifactSelfTest] host item={currentType} actual={currentItemType} running={running} " +
            $"channeling={channeling} cooldown={cooldown:0.###} remaining={remaining:0.###} " +
            $"canCancel={canCancel} failure={(string.IsNullOrEmpty(failure) ? "none" : failure)}");

        if (scene == _artifactTickScene && ArtifactProbeLogs.Add($"prefabs|{scene}"))
        {
            var missing = new List<ItemType>();
            foreach (var type in ArtifactRosterModel.AllArtifacts)
                if (!InteropAccessor.IsAlive(FindArtifactPrefab(type))) missing.Add(type);
            RuntimeServices.Log?.LogInfo(
                $"[ArtifactSelfTest] prefabs available={ArtifactRosterModel.AllArtifacts.Length - missing.Count}/" +
                $"{ArtifactRosterModel.AllArtifacts.Length} missing=[{string.Join(",", missing)}]");
            foreach (var item in Resources.FindObjectsOfTypeAll<ItemOfPower>())
            {
                if (!InteropAccessor.IsAlive(item)) continue;
                RuntimeServices.Log?.LogInfo(
                    $"[ArtifactSelfTest] loaded name={item.name} type={item.itemType} " +
                    $"scene={(item.gameObject.scene.IsValid() ? item.gameObject.scene.name : "prefab")} " +
                    $"template={ClassicBlockInjector.IsTemplateSource(item)} active={item.gameObject.activeInHierarchy}");
            }
        }
    }

    private static void LogArtifactDefect(ItemAbility ability, string detail)
    {
        var key = $"{ability.GetInstanceID()}|{detail}";
        if (!ArtifactProbeLogs.Add(key)) return;
        RuntimeServices.Log?.LogError($"[ArtifactSelfTest] defect host={ability.gameObject.name} {detail}");
    }

    private static void ResetArtifactTick(int scene)
    {
        _artifactTickScene = scene;
        _nextArtifactTickAt = 0f;
        ArtifactStuckSince.Clear();
        ArtifactProbeLogs.Clear();
    }

    /// <summary>同一组地块参与岛屿重建，已领取的奖励交由原版存档和交互门禁恢复。</summary>
    [HarmonyPatch(typeof(LevelLayout), nameof(LevelLayout.Generate), typeof(LevelConfig))]
    private static class ArtifactLayoutPatch
    {
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(LevelLayout __instance, LevelConfig __0)
        {
            if (!ClassicBlockInjector.TryGetGenerationIsland(__instance, __0, out var island)) return;
            ClassicBlockInjector.PlaceGenerated(__instance, __0, island, ClassicBlockInjector.ArtifactForIsland(island),
                LevelBlockSide.Right);
            if (ClassicBlockInjector.IsSandboxIsland(island))
            {
                ClassicBlockInjector.PlaceGenerated(__instance, __0, island, ClassicBlockKind.HeimdalItem, LevelBlockSide.Right);
                ClassicBlockInjector.PlaceGenerated(__instance, __0, island, ClassicBlockKind.HelItem, LevelBlockSide.Right);
            }
            // 测试岛切换商店交给原版 ShopPlanner，扩建城墙后才由城堡队列原生摆放。
            if (!ClassicBlockInjector.IsSandboxIsland(island))
                ClassicBlockInjector.PlaceGenerated(__instance, __0, island, ClassicBlockKind.ChangeItemOfPowerShop,
                    LevelBlockSide.Left);
        }
    }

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
            if (ClassicRoster is not { } roster || !ClassicItems.Contains(item) ||
                !AbilityPatches.IsManagedLocalPlayer(__0)) return;
            roster.MarkUnlocked(item);
            var save = CampaignSaveData.current;
            if (InteropAccessor.IsAlive(save)) save!.SetRulerItemLockState(item, Player.LockState.Unlocked);
            RecordEquipment(roster, __0, item);
            if (AbilityPatches.IsPlayerOne(__0)) EnsurePlayerOneArtifactReady(__0);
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

        private static bool Prefix(ItemAbility __instance, ItemType __0)
        {
            if (__0 != ItemType.LokiItem || AbilityPatches.IsCoopTransitioning) return true;
            try
            {
                var player = AbilityPatches.ResolveRulerPlayer(__instance);
                if (!AbilityPatches.IsManagedLocalPlayer(player) || !InteropAccessor.IsAlive(player) ||
                    !InteropAccessor.SameNativeObject(FindHost(player!), __instance) ||
                    !InteropAccessor.IsAlive(__instance._itemOfPowerHolder) ||
                    !InteropAccessor.IsAlive(FindArtifactPrefab(__0))) return true;

                AttachPrefab(__instance, player!, __0);
                if (!HasEquipped(__instance, __0)) return true;
                RuntimeServices.Log?.LogInfo(
                    $"[ArtifactPatches] intercepted native Loki equip player={(AbilityPatches.IsPlayerTwo(player) ? "P2" : "P1")}");
                return false;
            }
            catch (Exception exception)
            {
                RuntimeServices.Interop?.WarnOnce("LokiItem.SetRulerItemLocal", exception.GetType().Name);
                return true;
            }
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

            if (AbilityPatches.IsPlayerTwo(player))
            {
                if (__0 != ItemType.None && Array.IndexOf(ArtifactRosterModel.AllArtifacts, __0) >= 0)
                {
                    roster.MarkUnlocked(__0);
                    var save = CampaignSaveData.current;
                    if (InteropAccessor.IsAlive(save) &&
                        save!.GetRulerItemStatus(__0).lockState != Player.LockState.Unlocked)
                        save.SetRulerItemLockState(__0, Player.LockState.Unlocked);
                }
                RecordEquipment(roster, player!, __0);
                return;
            }

            if (!AbilityPatches.IsPlayerOne(player)) return;

            if (__0 == ItemType.None)
            {
                if (!InteropAccessor.SameNativeObject(FindHost(player!), __instance) || __instance.CurrentItemType != ItemType.None) return;
                ClearItems(__instance);
                RecordEquipment(roster, player!, ItemType.None);
            }
            else
            {
                if (Array.IndexOf(ArtifactRosterModel.AllArtifacts, __0) < 0) return;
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
        private sealed class ItemShopPayState
        {
            internal ItemType Item = ItemType.None;
            internal Player? Player;
        }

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

        [HarmonyPatch(nameof(ChangeItemOfPowerShop.CanSelect), typeof(Player))]
        [HarmonyPostfix]
        private static void AfterCanSelect(ChangeItemOfPowerShop __instance, Player __0, ref bool __result)
        {
            if (__result || ClassicRoster is not { } roster ||
                !AbilityPatches.IsManagedLocalPlayer(__0) || !InteropAccessor.IsAlive(__instance) ||
                !__instance.gameObject.activeInHierarchy || !__0.hasCrown) return;

            RefreshChoices(__instance);
            var selected = SelectedItem(__instance);
            if (!roster.HasUnlocked(selected) || selected != __0.equippedItemOfPower) return;
            var distance = Vector2.Distance(__0.transform.position, __instance.transform.position);
            if (distance > __instance.playerPayDistance) return;
            __result = true;
        }

        [HarmonyPatch(nameof(ChangeItemOfPowerShop.CanPay), typeof(Player))]
        [HarmonyPrefix]
        private static bool BeforeCanPay(ChangeItemOfPowerShop __instance, Player __0, ref bool __result)
        {
            if (ClassicRoster is not { } roster) return true;
            RefreshChoices(__instance);
            var selected = SelectedItem(__instance);
            if (!AbilityPatches.IsManagedLocalPlayer(__0) || !roster.HasUnlocked(selected))
            {
                __result = false;
                return false;
            }

            // Paying to re-equip the artifact that is already active spends the full price
            // without changing anything. Let the native gate reject that case and only
            // short-circuit the parts of native CanPay that depend on the vanilla roster.
            var equipped = ItemType.None;
            try { equipped = __0.equippedItemOfPower; } catch (Exception) { }
            if (selected == equipped)
            {
                __result = false;
                return false;
            }
            return true;
        }

        [HarmonyPatch(nameof(ChangeItemOfPowerShop.Pay))]
        [HarmonyPrefix]
        private static bool BeforePay(ChangeItemOfPowerShop __instance, out ItemShopPayState __state)
        {
            __state = new ItemShopPayState();
            if (ClassicRoster is not { } roster) return true;
            var player = __instance.interactingPlayer;
            var selected = SelectedItem(__instance);
            if (!AbilityPatches.IsManagedLocalPlayer(player))
            {
                RuntimeServices.Log?.LogWarning($"[ArtifactPatches] artifact pay skipped selected={selected} reason=not-managed-player");
                return false;
            }
            if (!roster.HasUnlocked(selected))
            {
                RuntimeServices.Log?.LogWarning($"[ArtifactPatches] artifact pay skipped selected={selected} reason=not-unlocked");
                return false;
            }
            if (selected == player!.equippedItemOfPower)
            {
                RuntimeServices.Log?.LogInfo($"[ArtifactPatches] artifact pay skipped selected={selected} reason=already-equipped");
                return false;
            }
            EnsureArtifactReady(player, createHost: true);
            __state.Item = selected;
            __state.Player = player;
            return true;
        }

        [HarmonyPatch(nameof(ChangeItemOfPowerShop.Pay))]
        [HarmonyPostfix]
        private static void AfterPay(ItemShopPayState __state)
        {
            if (__state.Item == ItemType.None || ClassicRoster is not { } roster) return;
            var player = __state.Player;
            if (!InteropAccessor.IsAlive(player)) return;
            EnsureArtifactReady(player, createHost: true);
            if (FindHost(player!) is not { } ability || !InteropAccessor.IsAlive(ability))
            {
                RuntimeServices.Log?.LogWarning(
                    $"[ArtifactPatches] artifact {__state.Item} equipped record only player={(AbilityPatches.IsPlayerTwo(player) ? "P2" : "P1")} reason=no-host");
                RecordEquipment(roster, player!, __state.Item);
                return;
            }
            if (!HasEquipped(ability, __state.Item)) EquipLocal(ability, player!, __state.Item);
            if (HasEquipped(ability, __state.Item))
            {
                RecordEquipment(roster, player!, __state.Item);
                RuntimeServices.Log?.LogInfo(
                    $"[ArtifactPatches] {(AbilityPatches.IsPlayerTwo(player) ? "player2" : "player1")} equipped {__state.Item} through the artifact shop");
            }
            else
            {
                RuntimeServices.Log?.LogWarning(
                    $"[ArtifactPatches] artifact {__state.Item} equip failed player={(AbilityPatches.IsPlayerTwo(player) ? "P2" : "P1")} current={ability.CurrentItemType}");
            }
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
            var choices = new List<(ItemType Item, SpriteRenderer Sprite)>();
            foreach (var data in shop.ItemsToShow)
            {
                if (!InteropAccessor.IsAlive(data) || !roster.HasUnlocked(data.ItemType) ||
                    !InteropAccessor.IsAlive(data.SpriteRenderer) || choices.Exists(choice => choice.Item == data.ItemType)) continue;
                choices.Add((data.ItemType, data.SpriteRenderer));
            }
            // Put the empty artifact slot last so the shop never opens on a paid no-op.
            if (InteropAccessor.IsAlive(shop.itemNone)) choices.Add((ItemType.None, shop.itemNone));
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
            var selectedIndex = items.IndexOf(selected);
            if (selectedIndex < 0) selectedIndex = 0;
            if (selected == ItemType.None && items.Count > 1) selectedIndex = 0;
            shop.currentItemIndex = Math.Max(0, selectedIndex);
            RuntimeServices.Log?.LogInfo(
                $"[ArtifactPatches] shop choices={string.Join(",", choices.Select(choice => choice.Item))} unlocked={roster.UnlockedItems.Count}");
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
