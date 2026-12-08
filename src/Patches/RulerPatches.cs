using System.Reflection;
using HarmonyLib;
using KingdomThreeIslands.Core;
using KingdomThreeIslands.Models;
using UnityEngine;
using UnityEngine.SceneManagement;
using Biomes = BiomeHolder.Biomes;

namespace KingdomThreeIslands.Patches;

/// <summary>同步君主存档、外观和一号玩家的角色技能。</summary>
internal static class RulerPatches
{
    private static readonly MonarchType[] ClassicRiderModels = { MonarchType.Miriam, MonarchType.Gebel, MonarchType.Zangetsu };

    internal static bool IsApplyingRuler { get; private set; }

    internal static bool EnsurePlayerOneRulerReady(Player? player)
    {
        if (!CampaignPatches.IsClassicBiomeActive() || RuntimeServices.Campaign is not { IsClassicCampaign: true } campaign ||
            !AbilityPatches.IsPlayerOne(player)) return false;
        var save = CampaignSaveData.current;
        if (InteropAccessor.IsAlive(save))
        {
            try
            {
                if (save!.GetRulerStatus(MonarchType.Miriam).lockState != Player.LockState.Unlocked)
                    save.SetRulerLockState(MonarchType.Miriam, Player.LockState.Unlocked, false);
            }
            catch (Exception exception)
            {
                RuntimeServices.Interop?.WarnOnce("CampaignSaveData.UnlockMiriam", exception.Message);
            }
        }

        if (!RulerRosterModel.Contains(player!.model))
        {
            IsApplyingRuler = true;
            try
            {
                if (InteropAccessor.IsAlive(save)) save!.SetPlayerAppearance(MonarchType.Miriam, 0);
                player.model = MonarchType.Miriam;
                player.SetupPlayerModel();
            }
            catch (Exception exception)
            {
                RuntimeServices.Interop?.WarnOnce("Player.SetupPlayerModel.Miriam", exception.Message);
            }
            finally
            {
                IsApplyingRuler = false;
            }
        }
        if (!InteropAccessor.IsAlive(player)) return false;
        var steed = player.steed;
        EnsureClassicSteedRiders(steed);
        EnsureActiveRiderVisual(steed, player.model);
        campaign.Rulers.TrySyncFromMonarchType(player.model);
        var bound = BindPlayerOneAbility(player, player.model);
        if (bound) ArtifactPatches.EnsurePlayerOneArtifactReady(player);
        return bound;
    }

    private static void RebindPlayerOneRuler(Player? player)
    {
        if (!CampaignPatches.IsClassicBiomeActive() || RuntimeServices.Campaign is not { IsClassicCampaign: true } campaign ||
            IsApplyingRuler || !RuntimeServices.IsInGameplay ||
            RuntimeServices.GameplaySceneHandle != SceneManager.GetActiveScene().handle || !AbilityPatches.IsPlayerOne(player))
            return;

        var steed = player!.steed;
        EnsureClassicSteedRiders(steed);
        EnsureActiveRiderVisual(steed, player.model);
        campaign.Rulers.TrySyncFromMonarchType(player.model);
        BindPlayerOneAbility(player, player.model);
        ArtifactPatches.EnsurePlayerOneArtifactReady(player);
    }

    private static void EnsureClassicSteedRiders(Steed? steed)
    {
        if (!CampaignPatches.IsClassicBiomeActive() || !InteropAccessor.IsAlive(steed)) return;
        var pairs = steed!._riderObjectPairs;
        var riders = steed._steedRiders;
        if (!InteropAccessor.IsAlive(pairs) || !InteropAccessor.IsAlive(riders)) return;

        var data = RiderData.Inst;
        var anchor = steed.riderAnchor;
        if (!InteropAccessor.IsAlive(anchor)) anchor = steed.transform;
        foreach (var model in ClassicRiderModels)
        {
            var pairedObject = pairs.ContainsKey(model) ? pairs[model] : null;
            Rider? rider = null;
            foreach (var candidate in riders)
            {
                if (!InteropAccessor.IsAlive(candidate) || candidate.riderModel != model) continue;
                rider = candidate;
                break;
            }

            if (InteropAccessor.IsAlive(pairedObject))
            {
                if (!InteropAccessor.IsAlive(rider))
                {
                    rider = pairedObject!.GetComponent<Rider>();
                    if (InteropAccessor.IsAlive(rider)) riders.Add(rider!);
                }
                continue;
            }

            if (!InteropAccessor.IsAlive(rider))
            {
                if (!InteropAccessor.IsAlive(data)) continue;
                var prefab = data!.GetRiderPrefab(model);
                if (!InteropAccessor.IsAlive(prefab)) continue;
                rider = UnityEngine.Object.Instantiate(prefab, anchor, false);
                rider.gameObject.SetActive(false);
                riders.Add(rider);
            }
            pairs[model] = rider!.gameObject;
        }
    }

    private static void EnsureActiveRiderVisual(Steed? steed, MonarchType model)
    {
        if (!InteropAccessor.IsAlive(steed)) return;
        var rider = steed!.activeRider;
        if (InteropAccessor.IsAlive(rider) && rider!.riderModel == model && rider.gameObject.activeSelf) return;
        TrySetRiderVisual(steed, model);
    }

    private static void TrySetRiderVisual(Steed steed, MonarchType model)
    {
        var pairs = steed._riderObjectPairs;
        if (InteropAccessor.IsAlive(pairs) && pairs.ContainsKey(model) && InteropAccessor.IsAlive(pairs[model]))
            steed.SetActiveRiderVisual(model);
    }

    private static bool BindPlayerOneAbility(Player player, MonarchType model)
    {
        var slots = RuntimeServices.Abilities;
        var steed = player.steed;
        if (slots is null || !InteropAccessor.IsAlive(steed) || !InteropAccessor.SameNativeObject(steed.Rider, player) ||
            !RulerRosterModel.Contains(model)) return false;

        var nativeName = model + "RulerAbility";
        RulerAbility? inactiveMatch = null;
        var ability = FindOnRider(player._activeRider) ?? FindOnRider(steed!.activeRider);
        var riders = steed!._steedRiders;
        if (ability is null && InteropAccessor.IsAlive(riders))
        {
            foreach (var rider in riders)
            {
                ability = FindOnRider(rider);
                if (ability is not null) break;
            }
        }
        ability ??= FindActiveAbility(steed.GetComponentsInChildren<RulerAbility>(true)) ??
            FindActiveAbility(player.GetComponentsInChildren<RulerAbility>(true)) ?? inactiveMatch;
        if (!InteropAccessor.IsAlive(ability)) return false;

        ability!.player = player;
        if (ability.TryCast<GebelRulerAbility>() is { } gebel) gebel.steed = steed;
        if (!ability.isActiveAndEnabled) TrySetRiderVisual(steed, model);
        if (!ability.isActiveAndEnabled) return false;

        // 使用原版流程从游戏玩家解析对应的 Rewired 输入玩家。
        ability.UpdateControllerInput();
        AbilityPatches.BindRuler(ability);
        return slots.GetHandler(AbilitySlotType.CharacterQ) is GameAbilitySlotHandler handler &&
            InteropAccessor.SameNativeObject(handler.Owner, ability);

        RulerAbility? FindOnRider(Rider? rider) => InteropAccessor.IsAlive(rider)
            ? FindActiveAbility(rider!.GetComponentsInChildren<RulerAbility>(true)) : null;

        RulerAbility? FindActiveAbility(IEnumerable<RulerAbility> abilities)
        {
            if (!InteropAccessor.IsAlive(abilities)) return null;
            foreach (var candidate in abilities)
            {
                if (!InteropAccessor.IsAlive(candidate) || candidate.TryCast<Rulers.ItemBasedRulerAbility>() is not null ||
                    InteropAccessor.GetNativeTypeName(candidate) != nativeName) continue;
                if (candidate.isActiveAndEnabled) return candidate;
                inactiveMatch ??= candidate;
            }
            return null;
        }
    }

    internal static MethodBase? FindOptionalTarget(Type type, string name, params Type[] parameters)
    {
        var method = AccessTools.DeclaredMethod(type, name, parameters);
        if (method is null)
            RuntimeServices.Interop?.WarnOnce(type.Name + "." + name, "Skipping the optional ruler hook.");
        return method;
    }

    /// <summary>原版坐骑初始化后补齐经典战役的君主骑手。</summary>
    [HarmonyPatch(typeof(Steed), nameof(Steed.InitializeBiomeSpecificRulers))]
    private static class SteedInitializeRulersPatch
    {
        private static void Postfix(Steed __instance)
        {
            if (!CampaignPatches.IsClassicBiomeActive()) return;
            EnsureClassicSteedRiders(__instance);
        }
    }

    /// <summary>一号玩家换马后同步经典君主外观和技能。</summary>
    [HarmonyPatch(typeof(Steed), nameof(Steed.SetMode), typeof(SteedMode), typeof(Player))]
    private static class SteedSetModePatch
    {
        private static void Postfix(Steed __instance, Player __1)
        {
            if (!CampaignPatches.IsClassicBiomeActive() || !InteropAccessor.IsAlive(__instance)) return;
            EnsureClassicSteedRiders(__instance);
            if (!InteropAccessor.SameNativeObject(__instance.Rider, __1) || !AbilityPatches.IsPlayerOne(__1) ||
                !RulerRosterModel.Contains(__1.model)) return;
            EnsureActiveRiderVisual(__instance, __1.model);
            if (InteropAccessor.SameNativeObject(__1.steed, __instance)) RebindPlayerOneRuler(__1);
        }
    }

    /// <summary>经典战役保留三位君主的原生皮肤。</summary>
    [HarmonyPatch(typeof(RiderData), nameof(RiderData.GetSkinFallbackModel), typeof(Biomes), typeof(MonarchType))]
    private static class RiderDataSkinFallbackPatch
    {
        private static void Postfix(Biomes __0, MonarchType __1, ref MonarchType __result)
        {
            if (!CampaignPatches.IsClassicBiomeActive() || __0 != Biomes.OakAndBirch || !RulerRosterModel.Contains(__1)) return;
            __result = __1;
        }
    }

    /// <summary>重建玩家模型后重新绑定角色能力。</summary>
    [HarmonyPatch]
    private static class PlayerSetupModelPatch
    {
        private static bool Prepare() => TargetMethod() is not null;
        private static MethodBase? TargetMethod() => FindOptionalTarget(typeof(Player), "SetupPlayerModel");
        private static void Postfix(Player __instance) => RebindPlayerOneRuler(__instance);
    }

    /// <summary>在神龛交易后同步一号玩家的君主。</summary>
    [HarmonyPatch]
    private static class ChangeRulerShopPayPatch
    {
        private static bool Prepare() => TargetMethod() is not null;
        private static MethodBase? TargetMethod() => FindOptionalTarget(typeof(ChangeRulerShop), "Pay");
        private static void Postfix()
        {
            if (RuntimeServices.Campaign is { IsClassicCampaign: true }) RebindPlayerOneRuler(AbilityPatches.FindPlayerOne());
        }
    }

    /// <summary>保留三位君主在经典战役中的存档外观。</summary>
    [HarmonyPatch]
    private static class CampaignCheckRulerAppearancePatch
    {
        private static bool Prepare() => TargetMethod() is not null;
        private static MethodBase? TargetMethod() => FindOptionalTarget(typeof(CampaignSaveData),
            "CheckAndModifyRulerApperance", typeof(CampaignSaveData.PlayerAppearance).MakeByRefType());

        private static void Prefix(ref CampaignSaveData.PlayerAppearance __0, out MonarchType __state) => __state = __0.model;

        private static void Postfix(CampaignSaveData __instance, ref CampaignSaveData.PlayerAppearance __0, MonarchType __state)
        {
            var holder = BiomeHolder.inst;
            if (!InteropAccessor.IsAlive(holder) || RuntimeServices.Config?.EnableMod.Value != true ||
                !InteropAccessor.IsAlive(__instance) || !RulerRosterModel.Contains(__state))
                return;

            var biome = __instance.BiomeIndex;
            if (biome != BiomeHolder.OakAndBirchBiomeIndex) return;
            var configured = RuntimeServices.Config.PreferredBiomeIndexOverride.Value;
            if (configured < 0 || configured == biome) __0.model = __state;
        }
    }

    /// <summary>将原版君主解救雕像与金币切换商店加入经典战役的后续岛屿。</summary>
    [HarmonyPatch(typeof(LevelLayout), nameof(LevelLayout.Generate), typeof(LevelConfig))]
    private static class RulerStatueLayoutPatch
    {
        private const float StatueScale = 0.8f;
        private static GameObject? _templateContainer;
        private static LevelBlock? _unlockTemplate;
        private static LevelBlock? _changeTemplate;

        [HarmonyPriority(Priority.Last)]
        private static void Postfix(LevelLayout __instance, LevelConfig __0)
        {
            if (!CampaignPatches.IsClassicBiomeActive() || !InteropAccessor.IsAlive(__instance) ||
                !InteropAccessor.IsAlive(__0) || !InteropAccessor.IsAlive(__instance.layout)) return;

            var holder = BiomeHolder.inst;
            var island = SteedPoolLayoutPatch.ResolveIslandIndex(__0);
            if (island is not (1 or 2)) return;

            CampaignPatches.SyncFromActiveSave();
            var biomes = holder.biomeData;
            var deadlandsIndex = BiomeHolder.DeadlandsBiomeIndex;
            var deadlands = InteropAccessor.IsAlive(biomes) && deadlandsIndex >= 0 && deadlandsIndex < biomes.Length
                ? biomes[deadlandsIndex]
                : null;

            AddStatue<UnlockNewRulerStatue>(__instance, __0, deadlands, ref _unlockTemplate, LevelBlockSide.Right);
            AddStatue<ChangeRulerShop>(__instance, __0, deadlands, ref _changeTemplate, LevelBlockSide.Left);
        }

        private static void AddStatue<T>(LevelLayout layout, LevelConfig config, BiomeData? deadlands, ref LevelBlock? template,
            LevelBlockSide preferredSide) where T : Component
        {
            var placements = layout.layout;
            for (var i = 0; i < placements.Count; i++)
            {
                var placement = placements[i];
                if (InteropAccessor.IsAlive(placement) && InteropAccessor.IsAlive(placement.block) &&
                    InteropAccessor.IsAlive(placement.block.GetComponentInChildren<T>(true))) return;
            }

            if (!InteropAccessor.IsAlive(template))
            {
                var original = FindOriginal<T>(deadlands);
                if (!InteropAccessor.IsAlive(original))
                {
                    RuntimeServices.Interop?.WarnOnce(typeof(T).Name + ".Prefab", "No original ruler statue prefab was found.");
                    return;
                }

                template = CreateTemplate(original!);
            }

            var otherSide = preferredSide == LevelBlockSide.Left ? LevelBlockSide.Right : LevelBlockSide.Left;
            if (!TryAddStatue(layout, config, template!, preferredSide) && !TryAddStatue(layout, config, template!, otherSide))
                RuntimeServices.Log?.LogWarning($"Could not place {typeof(T).Name} on either side of the classic campaign layout.");
        }

        private static T? FindOriginal<T>(BiomeData? deadlands) where T : Component
        {
            if (InteropAccessor.IsAlive(deadlands))
            {
                // 岛屿配置只记录地块组，因此用 Dead Lands 的地块组筛选已载入的地块。
                var configs = deadlands!.levelConfigs;
                var groups = new HashSet<LevelBlockGroup>();
                if (InteropAccessor.IsAlive(configs))
                {
                    for (var i = 0; i < configs.Length; i++)
                    {
                        var config = configs[i];
                        var counts = InteropAccessor.IsAlive(config) ? config.groupCounts : null;
                        if (!InteropAccessor.IsAlive(counts)) continue;
                        for (var j = 0; j < counts!.Count; j++)
                        {
                            var count = counts[j];
                            if (InteropAccessor.IsAlive(count) && count.count.max > 0) groups.Add(count.group);
                        }
                    }
                }

                var blocks = Resources.FindObjectsOfTypeAll<LevelBlock>();
                if (groups.Count > 0 && InteropAccessor.IsAlive(blocks))
                {
                    for (var i = 0; i < blocks.Length; i++)
                    {
                        var block = blocks[i];
                        if (!IsPrefab(block) || !(groups.Contains(block.groupOne) || groups.Contains(block.groupTwo) ||
                            groups.Contains(block.groupThree))) continue;
                        var target = block.GetComponentInChildren<T>(true);
                        if (IsPrefab(target)) return target;
                    }
                }

                var assets = deadlands.biomeSpecificAssets;
                if (InteropAccessor.IsAlive(assets))
                {
                    var shops = assets.uniqueShopPrefabs;
                    if (InteropAccessor.IsAlive(shops))
                    {
                        for (var i = 0; i < shops.Count; i++)
                        {
                            var target = FindInPrefab<T>(shops[i]);
                            if (target is not null) return target;
                        }
                    }

                    var copies = assets.uniquePrefabMasterCopies;
                    if (InteropAccessor.IsAlive(copies))
                    {
                        for (var i = 0; i < copies.Count; i++)
                        {
                            var target = FindInPrefab<T>(copies[i]);
                            if (target is not null) return target;
                        }
                    }
                }
            }

            return Resources.FindObjectsOfTypeAll<T>().FirstOrDefault(IsPrefab);
        }

        private static T? FindInPrefab<T>(Component? source) where T : Component
        {
            if (!IsPrefab(source)) return null;
            var target = source!.GetComponentInChildren<T>(true);
            return IsPrefab(target) ? target : null;
        }

        private static bool IsPrefab(Component? component) => InteropAccessor.IsAlive(component) &&
            InteropAccessor.IsAlive(component!.gameObject) && !component.gameObject.scene.IsValid();

        private static LevelBlock CreateTemplate(Component original)
        {
            if (!InteropAccessor.IsAlive(_templateContainer))
            {
                _templateContainer = new GameObject("KingdomThreeIslandsRulerTemplates");
                _templateContainer.hideFlags = HideFlags.HideInHierarchy;
                _templateContainer.SetActive(false);
                UnityEngine.Object.DontDestroyOnLoad(_templateContainer);
            }

            var parent = _templateContainer!.transform;
            var originalBlock = original.GetComponentInParent<LevelBlock>(true);

            LevelBlock block;
            if (InteropAccessor.IsAlive(originalBlock))
            {
                var clone = UnityEngine.Object.Instantiate(originalBlock!.gameObject, parent, false);
                clone.SetActive(true);
                block = clone.GetComponent<LevelBlock>();
            }
            else
            {
                // 独立的金币商店需要地块外壳，原版组件保留在子物体上。
                var wrapper = new GameObject(original.gameObject.name + "Block");
                wrapper.transform.SetParent(parent, false);
                var clone = UnityEngine.Object.Instantiate(original.gameObject, wrapper.transform, false);
                clone.transform.localPosition = Vector3.zero;
                clone.SetActive(true);
                block = wrapper.AddComponent<LevelBlock>();
                block.groupOne = original is UnlockNewRulerStatue ? LevelBlockGroup.UnlockNewRulerStatue : LevelBlockGroup.Statues;
            }

            block.ComputeDimensions();
            block.transform.localScale = new Vector3(StatueScale, StatueScale, 1f);
            block._left *= StatueScale;
            block._right *= StatueScale;
            block._width = Mathf.Max(2, Mathf.RoundToInt(block._width * StatueScale));
            block._dimensionsComputed = true;
            return block;
        }

        private static bool TryAddStatue(LevelLayout layout, LevelConfig config, LevelBlock block, LevelBlockSide side)
        {
            var count = layout.layout.Count;
            layout.AddBlock(config, block, false, new Il2CppSystem.Nullable<LevelBlockSide>(side));
            return layout.layout.Count > count;
        }
    }

    /// <summary>按经典战役岛屿选择原版解救雕像对应的君主。</summary>
    [HarmonyPatch(typeof(UnlockNewRulerStatue), nameof(UnlockNewRulerStatue.SetRuler), typeof(int))]
    private static class UnlockNewRulerStatueSetRulerPatch
    {
        private static void Prefix(UnlockNewRulerStatue __instance, ref int __0)
        {
            if (!CampaignPatches.IsClassicBiomeActive()) return;
            CampaignPatches.SyncFromActiveSave();
            if (RuntimeServices.Campaign is not { IsClassicCampaign: true } campaign) return;
            if (campaign.CurrentIslandIndex == 1) __0 = __instance.GebelLevelIndex;
            else if (campaign.CurrentIslandIndex == 2) __0 = __instance.ZangetsuLevelIndex;
        }
    }

    /// <summary>原版解救雕像付费后重新绑定一号玩家的原生能力。</summary>
    [HarmonyPatch(typeof(UnlockNewRulerStatue), nameof(UnlockNewRulerStatue.Pay))]
    private static class UnlockNewRulerStatuePayPatch
    {
        private static void Postfix()
        {
            if (RuntimeServices.Campaign is { IsClassicCampaign: true }) RebindPlayerOneRuler(AbilityPatches.FindPlayerOne());
        }
    }

    /// <summary>经典战役金币切换商店仅保留三位可购买君主。</summary>
    [HarmonyPatch(typeof(ChangeRulerShop), nameof(ChangeRulerShop.Awake))]
    private static class ChangeRulerShopSetupPatch
    {
        private static void Postfix(ChangeRulerShop __instance)
        {
            if (RuntimeServices.Campaign is not { IsClassicCampaign: true } || !InteropAccessor.IsAlive(__instance)) return;
            var models = __instance.allRulerModels;
            var portraits = __instance.allRulerPortraits;
            if (!InteropAccessor.IsAlive(models) || !InteropAccessor.IsAlive(portraits)) return;
            var keptModels = new Il2CppSystem.Collections.Generic.List<MonarchType>();
            var keptPortraits = new Il2CppSystem.Collections.Generic.List<Sprite>();
            var currentIndex = 0;
            var count = Math.Min(models.Count, portraits.Count);
            for (var i = 0; i < count; i++)
            {
                if (!RulerRosterModel.Contains(models[i]) || !InteropAccessor.IsAlive(portraits[i])) continue;
                if (i == __instance.currentPortraitIndex) currentIndex = keptModels.Count;
                keptModels.Add(models[i]);
                keptPortraits.Add(portraits[i]);
            }
            if (keptModels.Count == 0)
            {
                __instance.gameObject.SetActive(false);
                return;
            }
            if (keptModels.Count == models.Count && keptPortraits.Count == portraits.Count) return;
            __instance.allRulerModels = keptModels;
            __instance.allRulerPortraits = keptPortraits;
            __instance.currentPortraitIndex = currentIndex;
        }
    }
}
