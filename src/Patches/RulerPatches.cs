using System.Reflection;
using HarmonyLib;
using Assets.Scripts.Rulers;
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

    private static GameObject? _templateContainer;
    private static RulerAbility? _playerTwoAbility;
    private static int _playerTwoAbilityCoopRevision;

    internal static bool EnsurePlayerOneRulerReady(Player? player) =>
        AbilityPatches.IsPlayerOne(player) && ApplyClassicRuler(player!, selectDefault: true, playerTwo: false);

    internal static void EnsurePlayerTwoRulerReady(Player? p2)
    {
        if (!CampaignPatches.IsClassicBiomeActive() || !AbilityPatches.IsPlayerTwo(p2)) return;
        var rider = p2!._activeRider;
        var steed = p2.steed;
        if (_playerTwoAbilityCoopRevision == AbilityPatches.CoopRevision &&
            InteropAccessor.IsAlive(_playerTwoAbility) && _playerTwoAbility!.isActiveAndEnabled &&
            InteropAccessor.SameNativeObject(_playerTwoAbility.player, p2) && InteropAccessor.IsAlive(rider) &&
            rider.riderModel == p2.model && InteropAccessor.IsAlive(steed) &&
            InteropAccessor.SameNativeObject(steed.Rider, p2) && InteropAccessor.SameNativeObject(steed.activeRider, rider) &&
            _playerTwoAbility.transform.IsChildOf(rider.transform))
        {
            AbilityPatches.RecoverStuckRulerCooldown(_playerTwoAbility);
            return;
        }
        RebindPlayerTwoRuler(p2);
    }

    private static void RebindPlayerOneRuler(Player? player)
    {
        if (!AbilityPatches.IsPlayerOne(player) || !RuntimeServices.IsInGameplay ||
            RuntimeServices.GameplaySceneHandle != SceneManager.GetActiveScene().handle) return;

        ApplyClassicRuler(player!, selectDefault: false, playerTwo: false);
    }

    internal static void RebindPlayerTwoRuler(Player? p2)
    {
        if (IsApplyingRuler || !RuntimeServices.IsInGameplay ||
            RuntimeServices.GameplaySceneHandle != SceneManager.GetActiveScene().handle ||
            !CampaignPatches.IsClassicBiomeActive() || !AbilityPatches.IsPlayerTwo(p2)) return;
        _playerTwoAbility = null;
        ApplyClassicRuler(p2!, selectDefault: true, playerTwo: true);
    }

    private static void RebindLocalRuler(Player? player)
    {
        if (AbilityPatches.IsCoopTransitioning || !CampaignPatches.IsClassicBiomeActive()) return;
        if (AbilityPatches.IsPlayerTwo(player)) RebindPlayerTwoRuler(player);
        else RebindPlayerOneRuler(player);
    }

    private static bool ApplyClassicRuler(Player player, bool selectDefault, bool playerTwo)
    {
        if (AbilityPatches.IsCoopTransitioning || IsApplyingRuler) return false;
        IsApplyingRuler = true;
        try
        {
            if (!CampaignPatches.IsClassicBiomeActive() || RuntimeServices.Campaign is not { IsClassicCampaign: true } campaign)
                return false;

            var steed = player.steed;
            if (!InteropAccessor.IsAlive(steed) || !InteropAccessor.SameNativeObject(steed.Rider, player)) return false;
            EnsureClassicSteedRiders(steed);

            var save = CampaignSaveData.current;
            if (selectDefault && !playerTwo && InteropAccessor.IsAlive(save))
            {
                try
                {
                    if (save!.GetRulerStatus(MonarchType.Miriam).lockState != Player.LockState.Unlocked)
                        save.SetRulerLockState(MonarchType.Miriam, Player.LockState.Unlocked, false);
                }
                catch (Exception exception)
                {
                    RuntimeServices.Interop?.WarnOnce("CampaignSaveData.UnlockMiriam", $"Could not unlock Miriam ({exception.GetType().Name}).");
                }
            }

            if (selectDefault && !RulerRosterModel.Contains(player.model))
            {
                var pairs = steed._riderObjectPairs;
                if (!InteropAccessor.IsAlive(pairs) || !pairs.TryGetValue(MonarchType.Miriam, out var defaultRider) ||
                    !InteropAccessor.IsAlive(defaultRider)) return false;

                if (InteropAccessor.IsAlive(save)) save!.SetPlayerAppearance(MonarchType.Miriam, playerTwo ? 1 : 0);
                player.model = MonarchType.Miriam;
                player.SetupPlayerModel();
            }

            if (!RulerRosterModel.Contains(player.model)) return false;
            var activeRider = player._activeRider;
            var repairRefs = !InteropAccessor.IsAlive(activeRider) || activeRider.riderModel != player.model;
            var pairsForModel = steed._riderObjectPairs;
            if (InteropAccessor.IsAlive(pairsForModel) && pairsForModel.TryGetValue(player.model, out var visual) &&
                InteropAccessor.IsAlive(visual))
                PrepareRiderAbilities(visual.GetComponent<Rider>(), player, steed);
            EnsureActiveRiderVisual(steed, player.model);
            var steedRider = steed.activeRider;
            if (!InteropAccessor.IsAlive(steedRider) || steedRider.riderModel != player.model) return false;
            if (repairRefs || !InteropAccessor.SameNativeObject(player._activeRider, steedRider))
            {
                player._activeRider = steedRider;
                player.ResetAnimRefs();
            }

            if (!playerTwo) campaign.Rulers.TrySyncFromMonarchType(player.model);
            var ability = PrepareActiveAbility(player, steed, player.model);
            if (ability is null) return false;
            if (playerTwo)
            {
                _playerTwoAbility = ability;
                _playerTwoAbilityCoopRevision = AbilityPatches.CoopRevision;
                return true;
            }

            AbilityPatches.BindRuler(ability);
            var bound = RuntimeServices.Abilities?.GetHandler(AbilitySlotType.CharacterQ) is GameAbilitySlotHandler handler &&
                InteropAccessor.SameNativeObject(handler.Owner, ability);
            if (bound) ArtifactPatches.EnsurePlayerOneArtifactReady(player);
            return bound;
        }
        catch (Exception exception)
        {
            RuntimeServices.Interop?.WarnOnce("Player.RebindClassicRuler", $"Could not update the classic ruler ({exception.GetType().Name}).");
            return false;
        }
        finally
        {
            IsApplyingRuler = false;
        }
    }

    private static Transform GetTemplateContainer()
    {
        if (!InteropAccessor.IsAlive(_templateContainer))
        {
            _templateContainer = new GameObject("KingdomThreeIslandsRulerTemplates");
            _templateContainer.hideFlags = HideFlags.HideInHierarchy;
            _templateContainer.SetActive(false);
            UnityEngine.Object.DontDestroyOnLoad(_templateContainer);
        }
        return _templateContainer!.transform;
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
                rider = UnityEngine.Object.Instantiate(prefab, GetTemplateContainer(), false);
                rider.gameObject.SetActive(false);
                rider.transform.SetParent(anchor, false);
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
        if (!InteropAccessor.IsAlive(pairs) || !pairs.TryGetValue(model, out var visual) || !InteropAccessor.IsAlive(visual)) return;
        steed.SetActiveRiderVisual(model);
    }

    private static void PrepareRiderAbilities(Rider? rider, Player? player, Steed steed)
    {
        if (!InteropAccessor.IsAlive(rider) || !InteropAccessor.IsAlive(player)) return;
        foreach (var ability in rider!.GetComponentsInChildren<RulerAbility>(true))
        {
            if (!InteropAccessor.IsAlive(ability)) continue;
            ability.player = player;
            if (ability.TryCast<GebelRulerAbility>() is { } gebel) gebel.steed = steed;
        }
    }

    private static RulerAbility? PrepareActiveAbility(Player player, Steed steed, MonarchType model)
    {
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
        if (!InteropAccessor.IsAlive(ability)) return null;

        ability!.player = player;
        if (ability.TryCast<GebelRulerAbility>() is { } gebel) gebel.steed = steed;
        if (!ability.isActiveAndEnabled) TrySetRiderVisual(steed, model);
        if (!ability.isActiveAndEnabled) return null;

        var activeRider = player._activeRider;
        if (InteropAccessor.IsAlive(activeRider))
        {
            if (!InteropAccessor.IsAlive(ability.animator) && InteropAccessor.IsAlive(activeRider.Animator))
                ability.animator = activeRider.Animator;
            if (!InteropAccessor.IsAlive(ability.torchObject) && InteropAccessor.IsAlive(activeRider.torch))
                ability.SetupRulerTorch(activeRider.torch);
        }
        if (ability.TryCast<MiriamRulerAbility>() is { } miriam) ClassicVfxPoolHelper.EnsurePool(miriam.icePillar);

        // 使用原版流程从游戏玩家解析对应的 Rewired 输入玩家。
        ability.UpdateControllerInput();
        AbilityPatches.RecoverStuckRulerCooldown(ability);
        return ability;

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
            if (AbilityPatches.IsCoopTransitioning) return;
            try
            {
                if (CampaignPatches.IsClassicBiomeActive() && AbilityPatches.IsManagedLocalPlayer(__instance.Rider))
                    EnsureClassicSteedRiders(__instance);
            }
            catch (Exception exception)
            {
                RuntimeServices.Interop?.WarnOnce("Steed.InitializeBiomeSpecificRulers", $"Could not prepare classic riders ({exception.GetType().Name}).");
            }
        }
    }

    /// <summary>在原版与插件共用的骑手激活入口预置能力引用。</summary>
    [HarmonyPatch(typeof(Steed), nameof(Steed.SetActiveRiderVisual), typeof(MonarchType))]
    private static class SteedActivateRiderPatch
    {
        private static void Prefix(Steed __instance, MonarchType __0)
        {
            if (AbilityPatches.IsCoopTransitioning) return;
            try
            {
                if (!CampaignPatches.IsClassicBiomeActive() || !RulerRosterModel.Contains(__0) ||
                    !AbilityPatches.IsManagedLocalPlayer(__instance.Rider)) return;
                var pairs = __instance._riderObjectPairs;
                if (InteropAccessor.IsAlive(pairs) && pairs.TryGetValue(__0, out var visual) && InteropAccessor.IsAlive(visual))
                    PrepareRiderAbilities(visual.GetComponent<Rider>(), __instance.Rider, __instance);
            }
            catch (Exception exception)
            {
                RuntimeServices.Interop?.WarnOnce("Steed.SetActiveRiderVisual", $"Could not prepare the ruler ability ({exception.GetType().Name}).");
            }
        }
    }

    /// <summary>本地玩家换马后同步经典君主外观和技能。</summary>
    [HarmonyPatch(typeof(Steed), nameof(Steed.SetMode), typeof(SteedMode), typeof(Player))]
    private static class SteedSetModePatch
    {
        private static void Prefix(Steed __instance, Player __1)
        {
            if (AbilityPatches.IsCoopTransitioning || IsApplyingRuler) return;
            try
            {
                if (!CampaignPatches.IsClassicBiomeActive() || !AbilityPatches.IsManagedLocalPlayer(__1)) return;
                EnsureClassicSteedRiders(__instance);
                var pairs = __instance._riderObjectPairs;
                if (RulerRosterModel.Contains(__1.model) && InteropAccessor.IsAlive(pairs) &&
                    pairs.TryGetValue(__1.model, out var visual) && InteropAccessor.IsAlive(visual))
                    PrepareRiderAbilities(visual.GetComponent<Rider>(), __1, __instance);
            }
            catch (Exception exception)
            {
                RuntimeServices.Interop?.WarnOnce("Steed.SetMode.Prepare", $"Could not prepare the classic riders ({exception.GetType().Name}).");
            }
        }

        private static void Postfix(Steed __instance, Player __1)
        {
            if (AbilityPatches.IsCoopTransitioning || IsApplyingRuler) return;
            try
            {
                if (!CampaignPatches.IsClassicBiomeActive() || !InteropAccessor.IsAlive(__instance) ||
                    !AbilityPatches.IsManagedLocalPlayer(__1) || !InteropAccessor.SameNativeObject(__instance.Rider, __1)) return;
                if (InteropAccessor.SameNativeObject(__1.steed, __instance) && RuntimeServices.IsInGameplay)
                    RebindLocalRuler(__1);
                else
                    EnsureClassicSteedRiders(__instance);
            }
            catch (Exception exception)
            {
                RuntimeServices.Interop?.WarnOnce("Steed.SetMode", $"Could not update the classic rider ({exception.GetType().Name}).");
            }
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
        private static void Postfix(Player __instance)
        {
            if (AbilityPatches.IsCoopTransitioning) return;
            try
            {
                RebindLocalRuler(__instance);
            }
            catch (Exception exception)
            {
                RuntimeServices.Interop?.WarnOnce("Player.SetupPlayerModel", $"Could not rebind the classic rider ({exception.GetType().Name}).");
            }
        }
    }

    /// <summary>在神龛交易后同步付费玩家的君主。</summary>
    [HarmonyPatch]
    private static class ChangeRulerShopPayPatch
    {
        private static bool Prepare() => TargetMethod() is not null;
        private static MethodBase? TargetMethod() => FindOptionalTarget(typeof(ChangeRulerShop), "Pay");
        private static void Prefix(ChangeRulerShop __instance, out Player? __state) => __state = CapturePayingPlayer(__instance);
        private static void Postfix(Player? __state) => RebindLocalRuler(__state);
    }

    private static Player? CapturePayingPlayer(Payable payable) =>
        !AbilityPatches.IsCoopTransitioning && CampaignPatches.IsClassicBiomeActive() ? payable.interactingPlayer : null;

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
            var parent = GetTemplateContainer();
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

            ClassicVfxPoolHelper.PrewarmStatue(block);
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
            ClassicVfxPoolHelper.EnsurePool(__instance.swapRulerEffect);
            ClassicVfxPoolHelper.EnsurePool(__instance.swapRulerEffectPlayer);
            CampaignPatches.SyncFromActiveSave();
            if (RuntimeServices.Campaign is not { IsClassicCampaign: true } campaign) return;
            if (campaign.CurrentIslandIndex == 1) __0 = __instance.GebelLevelIndex;
            else if (campaign.CurrentIslandIndex == 2) __0 = __instance.ZangetsuLevelIndex;
        }
    }

    /// <summary>原版解救雕像付费后重新绑定付费玩家的原生能力。</summary>
    [HarmonyPatch(typeof(UnlockNewRulerStatue), nameof(UnlockNewRulerStatue.Pay))]
    private static class UnlockNewRulerStatuePayPatch
    {
        private static void Prefix(UnlockNewRulerStatue __instance, out Player? __state) => __state = CapturePayingPlayer(__instance);
        private static void Postfix(Player? __state) => RebindLocalRuler(__state);
    }

    /// <summary>经典战役金币切换商店仅保留三位可购买君主。</summary>
    [HarmonyPatch(typeof(ChangeRulerShop), nameof(ChangeRulerShop.Awake))]
    private static class ChangeRulerShopSetupPatch
    {
        private static void Postfix(ChangeRulerShop __instance)
        {
            if (!CampaignPatches.IsClassicBiomeActive() || RuntimeServices.Campaign is not { IsClassicCampaign: true } ||
                !InteropAccessor.IsAlive(__instance)) return;
            ClassicVfxPoolHelper.EnsurePool(__instance.swapRulerEffect);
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

/// <summary>为经典战役当前运行实例补齐跨生态的特效池。</summary>
internal static class ClassicVfxPoolHelper
{
    private static PoolManager? _manager;
    private static int _managerSceneHandle = -1;

    internal static void EnsurePool(GameObject? prefab)
    {
        try
        {
            if (InteropAccessor.IsAlive(prefab) && CampaignPatches.IsClassicBiomeActive() &&
                !InteropAccessor.IsAlive(Pool.GetPoolFromPrefabAsset(prefab)))
                FindPoolManager()?.CreatePoolFor(prefab);
        }
        catch (Exception exception)
        {
            RuntimeServices.Interop?.WarnOnce("PoolManager.CreatePoolFor", $"Could not prewarm a classic effect pool ({exception.GetType().Name}).");
        }
    }

    internal static void PrewarmStatue(LevelBlock block)
    {
        var changeRuler = block.GetComponentInChildren<ChangeRulerShop>(true);
        if (InteropAccessor.IsAlive(changeRuler)) EnsurePool(changeRuler.swapRulerEffect);
        var unlockRuler = block.GetComponentInChildren<UnlockNewRulerStatue>(true);
        if (InteropAccessor.IsAlive(unlockRuler))
        {
            EnsurePool(unlockRuler.swapRulerEffect);
            EnsurePool(unlockRuler.swapRulerEffectPlayer);
        }
        var changeItem = block.GetComponentInChildren<ChangeItemOfPowerShop>(true);
        if (InteropAccessor.IsAlive(changeItem)) EnsurePool(changeItem.swapItemEffect);
    }

    private static PoolManager? FindPoolManager()
    {
        var sceneHandle = SceneManager.GetActiveScene().handle;
        if (_managerSceneHandle != sceneHandle || !InteropAccessor.IsAlive(_manager) || !_manager!.gameObject.activeInHierarchy)
        {
            _managerSceneHandle = sceneHandle;
            _manager = UnityEngine.Object.FindObjectOfType<PoolManager>();
        }
        return InteropAccessor.IsAlive(_manager) ? _manager : null;
    }

    [HarmonyPatch(typeof(PoolManager), nameof(PoolManager.InitPools))]
    private static class InitPoolsPatch
    {
        private static void Postfix(PoolManager __instance)
        {
            try
            {
                if (!CampaignPatches.IsClassicBiomeActive() || !InteropAccessor.IsAlive(__instance)) return;
                _manager = __instance;
                _managerSceneHandle = SceneManager.GetActiveScene().handle;

                var data = RiderData.Inst;
                if (InteropAccessor.IsAlive(data))
                {
                    var rider = data.GetRiderPrefab(MonarchType.Miriam);
                    if (InteropAccessor.IsAlive(rider))
                    {
                        var miriam = rider.GetComponentInChildren<MiriamRulerAbility>(true);
                        if (InteropAccessor.IsAlive(miriam)) EnsurePool(miriam.icePillar);
                    }
                }
                ArtifactPatches.PrewarmClassicItems();
                foreach (var shop in UnityEngine.Object.FindObjectsOfType<ChangeRulerShop>()) EnsurePool(shop.swapRulerEffect);
                foreach (var statue in UnityEngine.Object.FindObjectsOfType<UnlockNewRulerStatue>())
                {
                    EnsurePool(statue.swapRulerEffect);
                    EnsurePool(statue.swapRulerEffectPlayer);
                }
                foreach (var shop in UnityEngine.Object.FindObjectsOfType<ChangeItemOfPowerShop>()) EnsurePool(shop.swapItemEffect);
            }
            catch (Exception exception)
            {
                RuntimeServices.Interop?.WarnOnce("PoolManager.InitPools", $"Could not prewarm the classic effect pools ({exception.GetType().Name}).");
            }
        }
    }

    [HarmonyPatch(typeof(Pool), nameof(Pool.SpawnGO), typeof(GameObject), typeof(Vector3), typeof(Quaternion),
        typeof(Transform), typeof(bool), typeof(bool), typeof(bool))]
    private static class SpawnGoPatch
    {
        private static void Prefix(GameObject __0, ref bool __4, ref bool __5)
        {
            try
            {
                if (!CampaignPatches.IsClassicBiomeActive() || !InteropAccessor.IsAlive(__0) ||
                    InteropAccessor.IsAlive(Pool.GetPoolFromPrefabAsset(__0))) return;

                __5 = true;
                // 场景管理器尚未就绪时允许原版直接实例化。
                if (!InteropAccessor.IsAlive(FindPoolManager())) __4 = true;
            }
            catch (Exception exception)
            {
                RuntimeServices.Interop?.WarnOnce("Pool.SpawnGO", $"Could not enable classic effect spawning ({exception.GetType().Name}).");
            }
        }
    }
}
