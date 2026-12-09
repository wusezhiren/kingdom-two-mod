using System.Reflection;
using HarmonyLib;
using Assets.Scripts.Rulers;
using KingdomThreeIslands.Core;
using KingdomThreeIslands.Models;
using UnityEngine;
using UnityEngine.SceneManagement;
using Biomes = BiomeHolder.Biomes;
using ItemType = ItemOfPower.ItemType;

namespace KingdomThreeIslands.Patches;

/// <summary>同步君主存档、外观和一号玩家的角色技能。</summary>
internal static class RulerPatches
{
    private static readonly MonarchType[] ClassicRiderModels = { MonarchType.Miriam, MonarchType.Gebel, MonarchType.Zangetsu };

    internal static bool IsApplyingRuler { get; private set; }

    private static GameObject? _templateContainer;
    private static RulerAbility? _playerTwoAbility;
    private static int _playerTwoAbilityCoopRevision;
    private static int _playerTwoSceneHandle = -1;
    private static bool _playerTwoInputReady;
    private static float _nextPlayerTwoRebindRetry;

    private static void ResetPlayerTwoContext()
    {
        var scene = SceneManager.GetActiveScene().handle;
        var revision = AbilityPatches.CoopRevision;
        if (_playerTwoAbilityCoopRevision == revision && _playerTwoSceneHandle == scene) return;
        _playerTwoAbilityCoopRevision = revision;
        _playerTwoSceneHandle = scene;
        _playerTwoAbility = null;
        _playerTwoInputReady = false;
        _nextPlayerTwoRebindRetry = 0f;
    }

    internal static RulerAbility? GetPlayerTwoAbility(Player? p2)
    {
        if (!InteropAccessor.IsAlive(p2) || !p2!.gameObject.activeInHierarchy || AbilityPatches.IsCoopTransitioning)
            return null;
        var activeRider = p2._activeRider;
        var steed = p2.steed;
        var steedRider = InteropAccessor.IsAlive(steed) && InteropAccessor.SameNativeObject(steed.Rider, p2)
            ? steed.activeRider : null;
        if (_playerTwoAbilityCoopRevision == AbilityPatches.CoopRevision &&
            _playerTwoSceneHandle == SceneManager.GetActiveScene().handle &&
            InteropAccessor.IsAlive(_playerTwoAbility) && _playerTwoAbility!.isActiveAndEnabled &&
            InteropAccessor.SameNativeObject(_playerTwoAbility.player, p2) &&
            InteropAccessor.IsAlive(activeRider) && _playerTwoAbility.transform.IsChildOf(activeRider.transform))
            return _playerTwoAbility;
        return FindAbility(activeRider) ?? FindAbility(steedRider);

        RulerAbility? FindAbility(Rider? rider)
        {
            if (!InteropAccessor.IsAlive(rider) || !rider!.gameObject.activeInHierarchy) return null;
            foreach (var ability in rider.GetComponentsInChildren<RulerAbility>(true))
            {
                if (!InteropAccessor.IsAlive(ability) || !ability.isActiveAndEnabled ||
                    (InteropAccessor.IsAlive(ability.player) && !InteropAccessor.SameNativeObject(ability.player, p2)) ||
                    (ability.TryCast<Rulers.ItemBasedRulerAbility>() is { } item && item.CurrentItemType == ItemType.None))
                    continue;
                return ability;
            }
            return null;
        }
    }

    internal static bool EnsurePlayerOneRulerReady(Player? player) =>
        AbilityPatches.IsPlayerOne(player) && ApplyClassicRuler(player!, selectDefault: true, playerTwo: false);

    internal static void EnsurePlayerTwoRulerReady(Player? p2)
    {
        if (!CampaignPatches.IsClassicBiomeActive() || !AbilityPatches.IsPlayerTwo(p2)) return;
        ResetPlayerTwoContext();
        var rider = p2!._activeRider;
        var steed = p2.steed;
        if (_playerTwoAbilityCoopRevision == AbilityPatches.CoopRevision &&
            InteropAccessor.IsAlive(_playerTwoAbility) && _playerTwoAbility!.isActiveAndEnabled &&
            InteropAccessor.SameNativeObject(_playerTwoAbility.player, p2) && InteropAccessor.IsAlive(rider) &&
            rider.riderModel == p2.model && InteropAccessor.IsAlive(steed) &&
            InteropAccessor.SameNativeObject(steed.Rider, p2) && InteropAccessor.SameNativeObject(steed.activeRider, rider) &&
            _playerTwoAbility.transform.IsChildOf(rider.transform))
        {
            if (!_playerTwoInputReady && Time.unscaledTime >= _nextPlayerTwoRebindRetry)
            {
                _nextPlayerTwoRebindRetry = Time.unscaledTime + 0.5f;
                _playerTwoInputReady = TryRunStep("UpdateControllerInput", _playerTwoAbility.UpdateControllerInput);
            }
            TryRunStep("RecoverStuckRulerCooldown", () => AbilityPatches.RecoverStuckRulerCooldown(_playerTwoAbility));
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
        ResetPlayerTwoContext();
        if (Time.unscaledTime < _nextPlayerTwoRebindRetry) return;
        _playerTwoAbility = null;
        _playerTwoInputReady = false;
        if (!ApplyClassicRuler(p2!, selectDefault: true, playerTwo: true) || !_playerTwoInputReady)
            _nextPlayerTwoRebindRetry = Time.unscaledTime + 0.5f;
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
        var step = "ValidatePlayer";
        IsApplyingRuler = true;
        try
        {
            if (!CampaignPatches.IsClassicBiomeActive() || RuntimeServices.Campaign is not { IsClassicCampaign: true } campaign)
                return false;

            if (!InteropAccessor.IsAlive(player) || !player.gameObject.activeInHierarchy) return false;
            var steed = player.steed;
            if (!InteropAccessor.IsAlive(steed) || !steed.gameObject.activeInHierarchy ||
                !InteropAccessor.SameNativeObject(steed.Rider, player)) return false;
            TryRunStep("EnsureSteedRiders", () => EnsureClassicSteedRiders(steed));
            step = "SelectModel";
            var previousRider = player._activeRider;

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

                if (InteropAccessor.IsAlive(save))
                    TryRunStep("SetPlayerAppearance", () => save!.SetPlayerAppearance(MonarchType.Miriam, playerTwo ? 1 : 0));
                player.model = MonarchType.Miriam;
                TryRunStep("PrepareRiderAbilities", () =>
                {
                    var target = PrepareTargetRider(steed, player, MonarchType.Miriam);
                    if (InteropAccessor.IsAlive(target)) player._activeRider = target;
                });
                TryRunStep("SetupPlayerModel", player.SetupPlayerModel);
            }

            if (!RulerRosterModel.Contains(player.model)) return false;
            TryRunStep("SetActiveRiderVisual", () => EnsureActiveRiderVisual(steed, player, player.model));
            step = "PrepareActiveAbility";
            var steedRider = steed.activeRider;
            if (InteropAccessor.IsAlive(steedRider) && steedRider.riderModel == player.model &&
                (!InteropAccessor.SameNativeObject(previousRider, steedRider) ||
                 !InteropAccessor.SameNativeObject(player._activeRider, steedRider)))
            {
                player._activeRider = steedRider;
                TryRunStep("ResetAnimRefs", player.ResetAnimRefs);
            }

            if (!playerTwo) campaign.Rulers.TrySyncFromMonarchType(player.model);
            var ability = PrepareActiveAbility(player, steed, player.model, out var inputReady);
            if (ability is null)
            {
                RuntimeServices.Interop?.WarnOnce("Player.RebindClassicRuler.PrepareActiveAbility",
                    "The active classic ruler ability is unavailable.");
                return false;
            }
            if (playerTwo)
            {
                _playerTwoAbility = ability;
                _playerTwoInputReady = inputReady;
                return true;
            }

            step = "BindRuler";
            AbilityPatches.BindRuler(ability);
            var bound = RuntimeServices.Abilities?.GetHandler(AbilitySlotType.CharacterQ) is GameAbilitySlotHandler handler &&
                InteropAccessor.SameNativeObject(handler.Owner, ability);
            if (bound) TryRunStep("EnsureArtifact", () => ArtifactPatches.EnsurePlayerOneArtifactReady(player));
            else RuntimeServices.Interop?.WarnOnce("Player.RebindClassicRuler.BindRuler",
                "The Q slot owner does not match the active ruler ability.");
            return bound;
        }
        catch (Exception exception)
        {
            WarnStep(step, exception);
            return false;
        }
        finally
        {
            IsApplyingRuler = false;
        }
    }

    private static bool TryRunStep(string step, Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception exception)
        {
            WarnStep(step, exception);
            return false;
        }
    }

    private static void WarnStep(string step, Exception exception) =>
        RuntimeServices.Interop?.WarnOnce("Player.RebindClassicRuler." + step,
            $"Player.RebindClassicRuler.{step} ({exception.GetType().Name}): {ClassicBlockInjector.Ascii(exception.Message)}");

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
            TryRunStep("EnsureSteedRiders." + model, () =>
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
                    return;
                }

                if (!InteropAccessor.IsAlive(rider))
                {
                    if (!InteropAccessor.IsAlive(data)) return;
                    var prefab = data!.GetRiderPrefab(model);
                    if (!InteropAccessor.IsAlive(prefab)) return;
                    rider = UnityEngine.Object.Instantiate(prefab, GetTemplateContainer(), false);
                    rider.gameObject.SetActive(false);
                    rider.transform.SetParent(anchor, false);
                    riders.Add(rider);
                }
                pairs[model] = rider!.gameObject;
            });
        }
    }

    private static Rider? PrepareTargetRider(Steed steed, Player player, MonarchType model)
    {
        var pairs = steed._riderObjectPairs;
        if (!InteropAccessor.IsAlive(pairs) || !pairs.TryGetValue(model, out var visual) || !InteropAccessor.IsAlive(visual))
            return null;
        var rider = visual.GetComponent<Rider>();
        PrepareRiderAbilities(rider, player, steed);
        return rider;
    }

    private static void EnsureActiveRiderVisual(Steed steed, Player player, MonarchType model)
    {
        var rider = steed.activeRider;
        if (InteropAccessor.IsAlive(rider) && rider.riderModel == model && rider.gameObject.activeInHierarchy) return;
        TrySetRiderVisual(steed, player, model);
    }

    private static void TrySetRiderVisual(Steed steed, Player player, MonarchType model)
    {
        var target = PrepareTargetRider(steed, player, model);
        if (!InteropAccessor.IsAlive(target)) return;
        player._activeRider = target;
        if (TryRunStep("SetActiveRiderVisual", () => steed.SetActiveRiderVisual(model)) &&
            InteropAccessor.SameNativeObject(steed.activeRider, target) && target!.gameObject.activeInHierarchy) return;

        var previous = steed.activeRider;
        if (InteropAccessor.IsAlive(previous) && !InteropAccessor.SameNativeObject(previous, target))
            TryRunStep("DeactivatePreviousRider", () => previous.gameObject.SetActive(false));
        steed.activeRider = target;
        TryRunStep("ActivateFallbackRider", () => target!.gameObject.SetActive(true));
    }

    private static void PrepareRiderAbilities(Rider? rider, Player? player, Steed steed)
    {
        if (!InteropAccessor.IsAlive(rider) || !InteropAccessor.IsAlive(player)) return;
        foreach (var ability in rider!.GetComponentsInChildren<RulerAbility>(true))
        {
            if (!InteropAccessor.IsAlive(ability)) continue;
            TryRunStep("PrepareRiderAbilities", () =>
            {
                ability.player = player;
                if (ability.TryCast<GebelRulerAbility>() is { } gebel) gebel.steed = steed;
                PrepareAnimator(ability, rider);
                if (IsApplyingRuler && !InteropAccessor.IsAlive(ability.controllerInput))
                    TryRunStep("UpdateControllerInputBeforeActivation", ability.UpdateControllerInput);
            });
        }
    }

    private static void PrepareAnimator(RulerAbility ability, Rider rider)
    {
        if (InteropAccessor.IsAlive(ability.animator)) return;
        var animator = rider.Animator;
        if (!InteropAccessor.IsAlive(animator)) animator = rider.GetComponentInChildren<Animator>(true);
        if (InteropAccessor.IsAlive(animator)) ability.animator = animator;
    }

    private static RulerAbility? PrepareActiveAbility(Player player, Steed steed, MonarchType model, out bool inputReady)
    {
        inputReady = false;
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
        var activeRider = player._activeRider;
        if (InteropAccessor.IsAlive(activeRider))
            TryRunStep("PrepareAnimator", () => PrepareAnimator(ability, activeRider));
        if (!ability.isActiveAndEnabled)
            TryRunStep("SetActiveRiderVisual", () => TrySetRiderVisual(steed, player, model));
        if (!ability.isActiveAndEnabled) return null;

        TryRunStep("SetupRulerTorch", () =>
        {
            if (InteropAccessor.IsAlive(activeRider) && !InteropAccessor.IsAlive(ability.torchObject) &&
                InteropAccessor.IsAlive(activeRider.torch)) ability.SetupRulerTorch(activeRider.torch);
        });
        TryRunStep("PrewarmRulerEffect", () =>
        {
            if (ability.TryCast<MiriamRulerAbility>() is { } miriam) ClassicVfxPoolHelper.EnsurePool(miriam.icePillar);
        });
        // 使用原版流程从游戏玩家解析对应的 Rewired 输入玩家。
        inputReady = TryRunStep("UpdateControllerInput", ability.UpdateControllerInput);
        TryRunStep("RecoverStuckRulerCooldown", () => AbilityPatches.RecoverStuckRulerCooldown(ability));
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
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(LevelLayout __instance, LevelConfig __0)
        {
            if (!ClassicBlockInjector.TryGetGenerationIsland(__instance, __0, out var island)) return;
            if (ClassicBlockInjector.IsSandboxIsland(island))
            {
                ClassicBlockInjector.PlaceGenerated(__instance, __0, island, ClassicBlockKind.UnlockGebelStatue, LevelBlockSide.Right);
                ClassicBlockInjector.PlaceGenerated(__instance, __0, island, ClassicBlockKind.UnlockZangetsuStatue, LevelBlockSide.Right);
            }
            else if (island > 0)
                ClassicBlockInjector.PlaceGenerated(__instance, __0, island, ClassicBlockKind.UnlockNewRulerStatue, LevelBlockSide.Right);
            ClassicBlockInjector.PlaceGenerated(__instance, __0, island, ClassicBlockKind.ChangeRulerShop, LevelBlockSide.Left);
        }
    }

    internal static MonarchType? GetSandboxStatueRuler(UnlockNewRulerStatue statue)
    {
        for (var node = statue.transform; InteropAccessor.IsAlive(node); node = node.parent)
        {
            var name = node.gameObject.name;
            if (name.Contains("_Gebel", StringComparison.Ordinal)) return MonarchType.Gebel;
            if (name.Contains("_Zangetsu", StringComparison.Ordinal)) return MonarchType.Zangetsu;
        }
        return null;
    }

    private static int? GetSandboxStatueLevel(UnlockNewRulerStatue statue) => GetSandboxStatueRuler(statue) switch
    {
        MonarchType.Gebel => statue.GebelLevelIndex,
        MonarchType.Zangetsu => statue.ZangetsuLevelIndex,
        _ => null
    };

    [HarmonyPatch(typeof(UnlockNewRulerStatue), nameof(UnlockNewRulerStatue.Awake))]
    private static class UnlockNewRulerStatueAwakePatch
    {
        private static void Postfix(UnlockNewRulerStatue __instance)
        {
            if (!CampaignPatches.IsClassicBiomeActive() || !RuntimeServices.IsIsland1SandboxEnabled) return;
            CampaignPatches.SyncFromActiveSave();
            if (RuntimeServices.Campaign?.CurrentIslandIndex == 0 && GetSandboxStatueLevel(__instance) is { } level)
                __instance.SetRuler(level);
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
            if (ClassicBlockInjector.IsSandboxIsland(campaign.CurrentIslandIndex) && GetSandboxStatueLevel(__instance) is { } level)
                __0 = level;
            else if (campaign.CurrentIslandIndex == 1) __0 = __instance.GebelLevelIndex;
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
