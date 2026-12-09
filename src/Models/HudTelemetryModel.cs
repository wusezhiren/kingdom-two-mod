using KingdomThreeIslands.Core;
using KingdomThreeIslands.Config;
using KingdomThreeIslands.Patches;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace KingdomThreeIslands.Models;

/// <summary>按可见状态和刷新周期采集游戏遥测并生成视图快照。</summary>
public sealed class HudTelemetryModel
{
    private readonly ModConfig _config;
    private readonly CampaignIslandModel _campaign;
    private readonly BloodMoonModel _bloodMoon;
    private readonly AbilitySlotManager _abilities;
    private float _nextRefresh;
    private float _nextDirectorProbe;
    private float _nextPortalRefresh;
    private float _nextPopulationRefresh;
    private float _nextPoiScanRefresh;
    private float _nextOptionalSingletonRefresh;
    private float _nextAbilityRefresh;
    private float _nextStaminaRestore;
    private bool _wasHudVisible;
    private bool _wasShowPoi;
    private bool _needsFullSnapshot;
    private bool _lastInGameplay;
    private bool _lastIsSplitscreen;
    private bool _infiniteResourcesRequested;
    private bool _infiniteResourcesEnabled;
    private int _cachedSceneHandle = -1;
    private float _sceneObservedAt;
    private bool _loggedGameplayWait;
    private bool _loggedGameplayEntry;
    private bool _syncedSceneCalendar;
    private bool _ensuredSceneRuler;
    private int _observedCoopRevision;
    private bool _pendingCoopRebind;
    private float _nextRulerEnsureRetry;
    private Player? _cachedPlayer;
    private Director? _cachedDirector;
    private Wallet? _cachedWallet;
    private Banker? _cachedBanker;
    private Castle? _cachedCastle;
    private Steed? _cachedSteed;
    private Player? _steedSlotPlayer;
    private Portal[] _cachedPortals = Array.Empty<Portal>();
    private (int Civilians, int Craftsmen, int Archers, int Farmers, int Spearmen, int Berserkers, int Knights) _cachedPopulation;
    private readonly List<(string Label, Component Target)> _cachedPoiTargets = new();
    private IReadOnlyList<AbilitySlotSnapshot> _cachedAbilities = Array.Empty<AbilitySlotSnapshot>();
    private int? _lastPortalCount;
    private int? _lastSteedId;
    private float _lastSteedStamina;
    private float _observedMaxSteedStamina;
    private Player? _cachedPlayerTwo;
    private Wallet? _cachedPlayerTwoWallet;
    private Steed? _cachedPlayerTwoSteed;
    private int? _lastP2SteedId;
    private float _lastP2SteedStamina;
    private float _observedMaxP2SteedStamina;
    private RulerAbility? _cachedPlayerTwoRulerAbility;
    private SteedAbility? _cachedPlayerTwoSteedAbility;
    private PlayerTwoHudViewData _cachedPlayerTwoState;
    private HudViewState _cached = new();

    public Player? ActivePlayer => InteropAccessor.IsAlive(_cachedPlayer) ? _cachedPlayer : null;

    public bool CanPlayerUseAbilities() => !AbilityPatches.IsCoopTransitioning && !_pendingCoopRebind &&
        _observedCoopRevision == AbilityPatches.CoopRevision && RuntimeServices.GameplaySceneHandle == SceneManager.GetActiveScene().handle &&
        InteropAccessor.IsAlive(_cachedPlayer) && _cachedPlayer!.gameObject.activeInHierarchy &&
        !_cachedPlayer.IsPetrified && _cachedPlayer.CanInteractWithWorld;

    public void InvalidateAbilitiesCache() => _nextAbilityRefresh = 0f;

    /// <summary>创建遥测聚合器并注入业务模型。</summary>
    public HudTelemetryModel(ModConfig config, CampaignIslandModel campaign, BloodMoonModel bloodMoon, AbilitySlotManager abilities, InteropAccessor interop)
    { _config = config; _campaign = campaign; _bloodMoon = bloodMoon; _abilities = abilities; }

    /// <summary>刷新低频场景遥测并更新高频技能冷却状态。</summary>
    public HudViewState Capture(bool showPoi, bool hudVisible = true, bool infiniteResourcesEnabled = false)
    {
        var now = Time.unscaledTime;
        var coopRevision = AbilityPatches.CoopRevision;
        if (_observedCoopRevision != coopRevision)
        {
            _observedCoopRevision = coopRevision;
            ResetPlayerTwoCaches();
            _pendingCoopRebind = true;
            _ensuredSceneRuler = false;
            _nextRulerEnsureRetry = 0f;
            _steedSlotPlayer = null;
            _nextRefresh = 0f;
            InvalidateAbilitiesCache();
        }
        var hudJustShown = hudVisible && !_wasHudVisible;
        var poiJustShown = hudVisible && showPoi && !_wasShowPoi;
        var visibilityChanged = hudVisible != _wasHudVisible || (hudVisible && showPoi != _wasShowPoi);
        var resourcesChanged = infiniteResourcesEnabled != _infiniteResourcesRequested;
        _infiniteResourcesRequested = infiniteResourcesEnabled;
        if (hudJustShown) _needsFullSnapshot = true;
        if (poiJustShown) _nextPoiScanRefresh = 0f;
        _wasHudVisible = hudVisible;
        _wasShowPoi = showPoi;

        bool? isSplitscreen = _lastIsSplitscreen ? DetectSplitscreen() : null;
        var p2SceneChanged = _cachedPlayerTwoState.IsAvailable && SceneManager.GetActiveScene().handle != _cachedSceneHandle;
        if (visibilityChanged || resourcesChanged || isSplitscreen == false || p2SceneChanged || now >= _nextRefresh)
        {
            var baseInterval = Mathf.Max(0.2f, _config.TelemetryRefreshInterval.Value);
            _cached = CaptureWorld(showPoi, hudVisible, now, poiJustShown, isSplitscreen ?? DetectSplitscreen());
            _nextRefresh = now + baseInterval;
            return _cached;
        }

        if (_infiniteResourcesEnabled && now >= _nextStaminaRestore && !AbilityPatches.IsCoopTransitioning &&
            CampaignPatches.IsClassicBiomeActive() && SceneManager.GetActiveScene().handle == _cachedSceneHandle)
        {
            _nextStaminaRestore = now + 0.1f;
            RestorePlayerStamina(_cachedPlayer, _lastSteedId, _observedMaxSteedStamina);
            if (isSplitscreen == true)
                RestorePlayerStamina(AbilityPatches.FindPlayerTwo(), _lastP2SteedId, _observedMaxP2SteedStamina);
        }

        if (!hudVisible || !_cached.IsInGameplay || now < _nextAbilityRefresh) return _cached;

        if (_needsFullSnapshot || AbilityPatches.IsCoopTransitioning || !InteropAccessor.IsAlive(_cachedPlayer) ||
            !_cachedPlayer!.gameObject.activeInHierarchy) return _cached;
        RefreshAbilities(now);
        return _cached = CopySnapshot(_cached.ShowPoi, isSplitscreen ?? DetectSplitscreen());
    }

    private HudViewState CaptureWorld(bool showPoi, bool hudVisible, float now, bool forcePoiScan, bool isSplitscreen)
    {
        var sceneHandle = SceneManager.GetActiveScene().handle;
        if (sceneHandle != _cachedSceneHandle)
        {
            ResetSceneCaches(sceneHandle, now);
            _needsFullSnapshot = hudVisible;
        }

        if (_lastIsSplitscreen != isSplitscreen)
        {
            _lastIsSplitscreen = isSplitscreen;
            if (!isSplitscreen) ResetPlayerTwoCaches();
            RuntimeServices.Log?.LogInfo($"HUD splitscreen changed: isSplitscreen={isSplitscreen} scene={sceneHandle}");
        }
        if (AbilityPatches.IsCoopTransitioning)
        {
            ResetPlayerTwoCaches();
            return CopySnapshot(showPoi && hudVisible, isSplitscreen);
        }

        var player = ResolvePlayer();
        var director = player is null ? null : ResolveDirector(now);
        var markedForCurrentScene = RuntimeServices.IsInGameplay && RuntimeServices.GameplaySceneHandle == sceneHandle;
        var hasSave = InteropAccessor.IsAlive(CampaignSaveData.current);
        var playerActive = InteropAccessor.IsAlive(player) && player!.gameObject.activeInHierarchy;
        var directorPlaying = InteropAccessor.IsAlive(director) && director!.playing;
        var gamePlayable = Managers.Inst?.game?.InPlayableStateOrMenu == true;
        var inGameplay = playerActive && (markedForCurrentScene || directorPlaying ||
            (hasSave && (gamePlayable || player!.hasLocalAuthority || player.CanInteractWithWorld)));
        if (_lastInGameplay != inGameplay)
        {
            _lastInGameplay = inGameplay;
            RuntimeServices.Log?.LogInfo($"HUD gameplay changed: inGameplay={inGameplay} scene={sceneHandle} playerActive={playerActive} hasSave={hasSave} gamePlayable={gamePlayable}");
        }

        var classicBiome = CampaignPatches.IsClassicBiomeActive();
        var playerTwo = isSplitscreen && (inGameplay || hasSave) ? AbilityPatches.FindPlayerTwo() : null;
        SyncInfiniteResources(inGameplay ? player : null, classicBiome ? playerTwo : null,
            _infiniteResourcesRequested && classicBiome && hasSave);

        if (!inGameplay)
        {
            if (_cachedPlayerTwoState.IsAvailable && !IsActive(playerTwo)) ResetPlayerTwoCaches();
            if (hasSave && markedForCurrentScene)
                return CopySnapshot(showPoi && hudVisible, isSplitscreen);
            if (!hasSave) RuntimeServices.ResetGameplayState();
            if (!_loggedGameplayEntry && !_loggedGameplayWait && now - _sceneObservedAt > 5f)
            {
                _loggedGameplayWait = true;
                RuntimeServices.Log?.LogInfo($"HUD waiting for gameplay: scene={sceneHandle} playerActive={playerActive} hasSave={hasSave} directorPlaying={directorPlaying}");
            }
            _lastPortalCount = null;
            return new HudViewState { IsSplitscreen = isSplitscreen, ShowPoi = showPoi, InfiniteResourcesEnabled = _infiniteResourcesEnabled };
        }

        if (!markedForCurrentScene) RuntimeServices.MarkGameplayScene(sceneHandle);
        if ((!_syncedSceneCalendar || _bloodMoon.CurrentDay <= 0) && InteropAccessor.IsAlive(director))
        {
            _bloodMoon.Synchronize(BloodMoonDayStartPatch.ReadActualDay(director!), BloodMoonDayStartPatch.ReadCurrentSeason(director!));
            _syncedSceneCalendar = true;
        }

        if (hudVisible || !_loggedGameplayEntry) CampaignPatches.SyncFromActiveSave();
        var activePlayer = player!;
        if (!_loggedGameplayEntry)
        {
            _loggedGameplayEntry = true;
            RuntimeServices.Log?.LogInfo($"HUD entered gameplay: scene={sceneHandle} island={_campaign.CurrentIslandIndex} day={_bloodMoon.CurrentDay} marked={markedForCurrentScene} directorPlaying={directorPlaying}");
        }

        showPoi &= hudVisible;
        // 每次快照只处理一组到期的场景扫描，按到期时间轮转。
        var nextScan = hudVisible
            ? Math.Min(_nextPortalRefresh, Math.Min(_nextPopulationRefresh, _nextOptionalSingletonRefresh))
            : _nextPortalRefresh;
        var refreshOptionalSingletons = false;
        if (hudVisible && _needsFullSnapshot)
        {
            _cachedPortals = ObservePortalCount();
            _cachedPopulation = CapturePopulationCounts();
            _nextPortalRefresh = now + 2f;
            _nextPopulationRefresh = now + 2.5f;
            refreshOptionalSingletons = true;
            _nextOptionalSingletonRefresh = now + 4f;
            if (showPoi)
            {
                ScanPoiTargets(_cachedPortals);
                _nextPoiScanRefresh = now + 6f;
            }
            InvalidateAbilitiesCache();
        }
        else if (showPoi && (forcePoiScan || (now >= _nextPoiScanRefresh && _nextPoiScanRefresh <= nextScan)))
        {
            ScanPoiTargets(_cachedPortals);
            _nextPoiScanRefresh = now + 6f;
        }
        else if (now >= nextScan)
        {
            if (nextScan == _nextPortalRefresh)
            {
                _cachedPortals = ObservePortalCount();
                _nextPortalRefresh = now + 2f;
            }
            else if (nextScan == _nextPopulationRefresh)
            {
                _cachedPopulation = CapturePopulationCounts();
                _nextPopulationRefresh = now + 2.5f;
            }
            else
            {
                refreshOptionalSingletons = true;
                _nextOptionalSingletonRefresh = now + 4f;
            }
        }

        var steed = hudVisible || _campaign.IsClassicCampaign || _pendingCoopRebind
            ? CaptureSteed(activePlayer, refreshOptionalSingletons) : default;
        var qHandler = _abilities.GetHandler(AbilitySlotType.CharacterQ) as GameAbilitySlotHandler;
        var qMissing = qHandler?.Owner is not Behaviour owner || !InteropAccessor.IsAlive(owner) || !owner.isActiveAndEnabled;
        if (_campaign.IsClassicCampaign)
        {
            if (qMissing) _ensuredSceneRuler = false;
            if (!_ensuredSceneRuler && now >= _nextRulerEnsureRetry)
            {
                _nextRulerEnsureRetry = now + 0.5f;
                _ensuredSceneRuler = RulerPatches.EnsurePlayerOneRulerReady(activePlayer);
                if (_ensuredSceneRuler) InvalidateAbilitiesCache();
            }
            if (classicBiome && isSplitscreen) RulerPatches.EnsurePlayerTwoRulerReady(playerTwo);
            _pendingCoopRebind = !_ensuredSceneRuler && _pendingCoopRebind;
        }
        else if (qMissing || _pendingCoopRebind)
        {
            var rider = activePlayer._activeRider;
            if (InteropAccessor.IsAlive(rider) && rider.gameObject.activeInHierarchy)
            {
                foreach (var ability in rider.GetComponentsInChildren<RulerAbility>(true))
                {
                    if (!InteropAccessor.IsAlive(ability) || !ability.isActiveAndEnabled ||
                        (!_pendingCoopRebind && ability.TryCast<Rulers.ItemBasedRulerAbility>() is not null)) continue;
                    AbilityPatches.BindRuler(ability);
                }
                InvalidateAbilitiesCache();
                _pendingCoopRebind = false;
            }
        }
        ArtifactPatches.EnsurePlayerOneArtifactReady(activePlayer);
        if (!hudVisible) return CopySnapshot(false, isSplitscreen, inGameplay: true);

        if (!InteropAccessor.IsAlive(_cachedCastle) || !_cachedCastle!.gameObject.activeInHierarchy)
            _cachedCastle = CampaignPatches.FindActiveCastle(allowScan: refreshOptionalSingletons);
        if (InteropAccessor.IsAlive(_cachedCastle)) _campaign.SetCastleLevel((int)_cachedCastle!.level);

        var wallet = ResolveWallet(activePlayer, refreshOptionalSingletons);
        if (!InteropAccessor.IsAlive(_cachedBanker) || !_cachedBanker!.gameObject.activeInHierarchy)
            _cachedBanker = refreshOptionalSingletons
                ? UnityEngine.Object.FindObjectsOfType<Banker>().FirstOrDefault(InteropAccessor.IsAlive)
                : null;
        var bank = Math.Max(0, _cachedBanker?._stashedCoins ?? 0);
        var interest = bank < 3 ? 0 : Math.Min(8, (int)Math.Ceiling(bank * 0.07d));
        if (isSplitscreen) CapturePlayerTwo(playerTwo, refreshOptionalSingletons, showPoi);
        if (now >= _nextAbilityRefresh) RefreshAbilities(now);

        var snapshot = new HudViewState
        {
            IsInGameplay = true,
            IsSplitscreen = isSplitscreen,
            PlayerTwo = isSplitscreen ? _cachedPlayerTwoState : default,
            InfiniteResourcesEnabled = _infiniteResourcesEnabled,
            ShowPoi = showPoi,
            Calendar = new CalendarBloodMoonViewData
            {
                TotalDay = _bloodMoon.CurrentDay,
                IslandIndex = _campaign.CurrentIslandIndex,
                Season = _bloodMoon.CurrentSeason,
                DaysUntilBloodMoon = _campaign.IsClassicCampaign ? _bloodMoon.DaysUntilNext(_bloodMoon.CurrentDay) : 0,
                Tonight = _campaign.IsClassicCampaign ? _bloodMoon.TonightMoonType : BloodMoonType.None,
                CastleLevel = _campaign.CurrentCastleLevel,
                TechAgeLabel = _campaign.TechAgeLabel,
                IsWorkshopUnlocked = _campaign.IsClassicCampaign ? _campaign.IsTopTierWorkshopUnlocked :
                    InteropAccessor.IsAlive(_cachedCastle) && !_cachedCastle!.noWorkshop
            },
            Economy = new EconomyPopulationViewData
            {
                Coins = wallet?.Coins ?? activePlayer.coins,
                Gems = wallet?.Gems ?? activePlayer.gems,
                Bank = bank,
                EstimatedInterest = interest,
                Civilians = _cachedPopulation.Civilians,
                Craftsmen = _cachedPopulation.Craftsmen,
                Workers = _cachedPopulation.Craftsmen,
                Archers = _cachedPopulation.Archers,
                Farmers = _cachedPopulation.Farmers,
                Spearmen = _cachedPopulation.Spearmen,
                Berserkers = _cachedPopulation.Berserkers,
                Knights = _cachedPopulation.Knights
            },
            Steed = steed,
            Abilities = _cachedAbilities,
            PointsOfInterest = showPoi ? CapturePointsOfInterest(activePlayer) : Array.Empty<PoiMarkerViewData>()
        };
        _needsFullSnapshot = false;
        return snapshot;
    }

    private void ResetSceneCaches(int sceneHandle, float now)
    {
        _cachedSceneHandle = sceneHandle;
        _cached = new HudViewState();
        _sceneObservedAt = now;
        _loggedGameplayWait = false;
        _loggedGameplayEntry = false;
        _syncedSceneCalendar = false;
        _ensuredSceneRuler = false;
        _nextRulerEnsureRetry = 0f;
        _nextRefresh = 0f;
        _nextDirectorProbe = 0f;
        _nextPortalRefresh = now + 0.5f;
        _nextPopulationRefresh = now + 1f;
        _nextPoiScanRefresh = now + 1.5f;
        _nextOptionalSingletonRefresh = now + 2f;
        _nextAbilityRefresh = 0f;
        _nextStaminaRestore = 0f;
        _cachedPlayer = null;
        _cachedDirector = null;
        _cachedWallet = null;
        _cachedBanker = null;
        _cachedCastle = null;
        _cachedSteed = null;
        ResetPlayerTwoCaches();
        _steedSlotPlayer = null;
        _cachedPortals = Array.Empty<Portal>();
        _cachedPopulation = default;
        _cachedPoiTargets.Clear();
        _cachedAbilities = Array.Empty<AbilitySlotSnapshot>();
        _lastPortalCount = null;
        _lastSteedId = null;
        _lastSteedStamina = 0f;
        _observedMaxSteedStamina = 0f;
    }

    private void RefreshAbilities(float now)
    {
        var gameTime = Time.timeSinceLevelLoad;
        _cachedAbilities = _abilities.Capture(gameTime);
        if (_lastIsSplitscreen && _cachedPlayerTwoState.IsAvailable) RefreshPlayerTwoAbilities(gameTime);
        _nextAbilityRefresh = now + 0.1f;
    }

    private HudViewState CopySnapshot(bool showPoi, bool isSplitscreen, bool? inGameplay = null) => new()
    {
        IsInGameplay = inGameplay ?? _cached.IsInGameplay,
        IsSplitscreen = isSplitscreen,
        PlayerTwo = isSplitscreen ? _cachedPlayerTwoState with
        {
            PointsOfInterest = showPoi
                ? _cachedPlayerTwoState.PointsOfInterest ?? Array.Empty<PoiMarkerViewData>()
                : Array.Empty<PoiMarkerViewData>()
        } : default,
        InfiniteResourcesEnabled = _infiniteResourcesEnabled,
        ShowPoi = showPoi,
        Calendar = _cached.Calendar,
        Economy = _cached.Economy,
        Steed = _cached.Steed,
        Abilities = _cachedAbilities,
        PointsOfInterest = showPoi ? _cached.PointsOfInterest : Array.Empty<PoiMarkerViewData>()
    };

    private void SyncInfiniteResources(Player? activePlayer, Player? playerTwo, bool enabled)
    {
        enabled = enabled && CampaignPatches.IsClassicBiomeActive();
        RuntimeServices.IsInfiniteResourcesEnabled = enabled;
        // InfiniteMoney 是原版的全局开关，实际金币和宝石余额仍按各自钱包补齐。
        if (enabled || _infiniteResourcesEnabled) Wallet.InfiniteMoney = enabled;
        _infiniteResourcesEnabled = enabled;
        if (!enabled) return;
        _nextStaminaRestore = Time.unscaledTime + 0.1f;
        RestorePlayerStamina(activePlayer, _lastSteedId, _observedMaxSteedStamina);
        RestorePlayerStamina(playerTwo, _lastP2SteedId, _observedMaxP2SteedStamina);
        if (InteropAccessor.IsAlive(activePlayer) && InteropAccessor.IsAlive(activePlayer!.wallet)) Refill(activePlayer.wallet);
        if (IsActive(playerTwo) && InteropAccessor.IsAlive(playerTwo!.wallet)) Refill(playerTwo.wallet);

        static void Refill(Wallet wallet)
        {
            var cap = wallet.TotalCapacity > 0 ? wallet.TotalCapacity : 32;
            var targetGems = Math.Min(12, Math.Max(4, cap / 3));
            var targetCoins = Math.Min(16, Math.Max(8, cap - targetGems - 2));
            RefillCurrency(CurrencyType.Gems, wallet.Gems, targetGems);
            RefillCurrency(CurrencyType.Coins, wallet.Coins, targetCoins);

            void RefillCurrency(CurrencyType currency, int current, int target)
            {
                if (current >= target) return;
                var headroom = cap - 2 - Math.Max(wallet.TotalCurrency, wallet.Coins + wallet.Gems);
                if (headroom > 0) wallet.SetCurrency(currency, current + Math.Min(target - current, headroom));
            }
        }
    }

    private static void RestorePlayerStamina(Player? player, int? observedSteedId, float observedMax)
    {
        if (!IsActive(player)) return;
        var steed = player!.steed;
        if (!IsActive(steed) || !InteropAccessor.SameNativeObject(steed.Rider, player)) return;
        RestoreSteedStamina(steed, steed.GetInstanceID() == observedSteedId ? observedMax : 0f);
    }

    private static void RestoreSteedStamina(Steed steed, float observedMax)
    {
        steed.Stamina = MathF.Max(1f, MathF.Max(observedMax, steed.Stamina));
        steed._tiredTimer = 0f;
        steed._puffLoopTimer = 0f;
        if (!steed.PuffActive && !steed._puffActive) return;
        steed.PuffActive = false;
        var coroutine = steed._puffCoroutine;
        if (!InteropAccessor.IsAlive(coroutine)) return;
        steed.StopCoroutine(coroutine);
        steed._puffCoroutine = null;
    }

    private static bool DetectSplitscreen()
    {
        if (AbilityPatches.IsSplitscreen) return true;
        var divider = DividerInterface.Inst;
        if (!InteropAccessor.IsAlive(divider) || !divider.isActiveAndEnabled) return false;
        var image = divider.targetImageRef;
        return InteropAccessor.IsAlive(image) && image.enabled;
    }

    private Player? ResolvePlayer()
    {
        var player = AbilityPatches.FindPlayerOne();
        if (!InteropAccessor.SameNativeObject(_cachedPlayer, player)) _cachedWallet = null;
        return _cachedPlayer = player;
    }

    private Director? ResolveDirector(float now)
    {
        if (!InteropAccessor.IsAlive(_cachedDirector) || !_cachedDirector!.gameObject.activeInHierarchy)
        {
            _cachedDirector = null;
            if (now < _nextDirectorProbe) return null;
            _nextDirectorProbe = now + 1f;
            var directors = UnityEngine.Object.FindObjectsOfType<Director>();
            for (var i = 0; i < directors.Length; i++)
            {
                var director = directors[i];
                if (InteropAccessor.IsAlive(director) && director.gameObject.activeInHierarchy)
                {
                    _cachedDirector = director;
                    _nextDirectorProbe = 0f;
                    break;
                }
            }
        }
        return _cachedDirector;
    }

    private Wallet? ResolveWallet(Player player, bool allowScan)
    {
        var wallet = player.wallet;
        if (InteropAccessor.IsAlive(wallet)) return _cachedWallet = wallet;
        if (InteropAccessor.IsAlive(_cachedWallet)) return _cachedWallet;

        _cachedWallet = allowScan
            ? UnityEngine.Object.FindObjectsOfType<Wallet>().FirstOrDefault(candidate =>
                InteropAccessor.IsAlive(candidate) && InteropAccessor.SameNativeObject(candidate._playerRef, player))
            : null;
        return _cachedWallet;
    }

    private SteedStaminaViewData CaptureSteed(Player player, bool allowScan)
    {
        var stamina = CaptureSteedStamina(player, ref _cachedSteed, ref _lastSteedId, ref _lastSteedStamina,
            ref _observedMaxSteedStamina, allowScan, out var steedChanged);
        if (_campaign.IsClassicCampaign && steedChanged)
        {
            _ensuredSceneRuler = false;
            _nextRulerEnsureRetry = 0f;
        }
        if (!InteropAccessor.SameNativeObject(_steedSlotPlayer, player) || steedChanged)
        {
            _steedSlotPlayer = player;
            AbilityPatches.SyncPlayerOneSteed(player, _cachedSteed);
            InvalidateAbilitiesCache();
        }
        return stamina;
    }

    private static SteedStaminaViewData CaptureSteedStamina(Player player, ref Steed? cachedSteed,
        ref int? lastSteedId, ref float lastStamina, ref float observedMax, bool allowScan, out bool steedChanged)
    {
        var previousSteed = cachedSteed;
        var steed = player.steed;
        if (!IsActive(steed) || !InteropAccessor.SameNativeObject(steed.Rider, player))
        {
            steed = null;
            if (IsActive(cachedSteed) && InteropAccessor.SameNativeObject(cachedSteed!.Rider, player))
                steed = cachedSteed;
            else if (allowScan)
                steed = UnityEngine.Object.FindObjectsOfType<Steed>().FirstOrDefault(candidate =>
                    IsActive(candidate) && InteropAccessor.SameNativeObject(candidate.Rider, player));
        }
        cachedSteed = steed;
        steedChanged = !InteropAccessor.SameNativeObject(previousSteed, steed);
        if (!IsActive(steed))
        {
            lastSteedId = null;
            return default;
        }

        var steedId = steed!.GetInstanceID();
        var rawStamina = steed.Stamina;
        if (lastSteedId != steedId)
        {
            lastSteedId = steedId;
            lastStamina = rawStamina;
            observedMax = MathF.Max(1f, rawStamina);
        }
        else
        {
            observedMax = MathF.Max(observedMax, rawStamina);
        }

        var isTired = steed.IsTired;
        var puffThreshold = steed.PuffThreshold;
        var isRecovering = rawStamina > lastStamina + 0.0005f ||
            (rawStamina < observedMax - 0.001f && !player.isRunning && !isTired && steed.standStaminaRate > 0f);
        var isPanting = steed.PuffActive || isTired || (puffThreshold > 0f && rawStamina <= puffThreshold);
        lastStamina = rawStamina;

        var displayScale = observedMax <= 1.5f ? 100f : 1f;
        return new SteedStaminaViewData
        {
            Current = rawStamina * displayScale,
            Maximum = observedMax * displayScale,
            IsRecovering = isRecovering,
            IsPanting = isPanting
        };
    }

    private static bool IsActive(Component? component) =>
        InteropAccessor.IsAlive(component) && component!.gameObject.activeInHierarchy;

    private void ResetPlayerTwoCaches()
    {
        _cachedPlayerTwo = null;
        _cachedPlayerTwoWallet = null;
        _cachedPlayerTwoSteed = null;
        _lastP2SteedId = null;
        _lastP2SteedStamina = 0f;
        _observedMaxP2SteedStamina = 0f;
        _cachedPlayerTwoRulerAbility = null;
        _cachedPlayerTwoSteedAbility = null;
        _cachedPlayerTwoState = default;
    }

    private void CapturePlayerTwo(Player? player, bool allowScan, bool showPoi)
    {
        try
        {
            if (!IsActive(player) || InteropAccessor.SameNativeObject(player, _cachedPlayer))
            {
                if (_cachedPlayerTwo is not null) ResetPlayerTwoCaches();
                return;
            }
            var playerChanged = !InteropAccessor.SameNativeObject(_cachedPlayerTwo, player);
            if (playerChanged) ResetPlayerTwoCaches();
            _cachedPlayerTwo = player;

            var wallet = player!.wallet;
            if (!IsActive(wallet) || (InteropAccessor.IsAlive(wallet._playerRef) &&
                    !InteropAccessor.SameNativeObject(wallet._playerRef, player)))
            {
                wallet = _cachedPlayerTwoWallet;
                if (!IsActive(wallet) || !InteropAccessor.SameNativeObject(wallet!._playerRef, player))
                    wallet = allowScan || playerChanged
                        ? UnityEngine.Object.FindObjectsOfType<Wallet>().FirstOrDefault(candidate =>
                            IsActive(candidate) && InteropAccessor.SameNativeObject(candidate._playerRef, player))
                        : null;
            }
            _cachedPlayerTwoWallet = wallet;

            var stamina = CaptureSteedStamina(player, ref _cachedPlayerTwoSteed, ref _lastP2SteedId,
                ref _lastP2SteedStamina, ref _observedMaxP2SteedStamina, allowScan || playerChanged, out var steedChanged);
            RulerAbility? ruler = null;
            try { ruler = RulerPatches.GetPlayerTwoAbility(player); }
            catch (Exception) { }
            var steedAbility = _cachedPlayerTwoSteedAbility;
            if (steedChanged || !IsActive(steedAbility) || !steedAbility!.isActiveAndEnabled)
            {
                steedAbility = IsActive(_cachedPlayerTwoSteed)
                    ? FindPlayerTwoSteedAbility(_cachedPlayerTwoSteed!)
                    : null;
            }

            if (playerChanged || steedChanged || !InteropAccessor.SameNativeObject(ruler, _cachedPlayerTwoRulerAbility) ||
                !InteropAccessor.SameNativeObject(steedAbility, _cachedPlayerTwoSteedAbility)) InvalidateAbilitiesCache();
            _cachedPlayerTwoRulerAbility = ruler;
            _cachedPlayerTwoSteedAbility = steedAbility;
            _cachedPlayerTwoState = _cachedPlayerTwoState with
            {
                IsAvailable = true,
                Coins = wallet?.Coins ?? player.coins,
                Gems = wallet?.Gems ?? player.gems,
                HasSteed = IsActive(_cachedPlayerTwoSteed),
                Steed = stamina,
                PointsOfInterest = showPoi ? CapturePointsOfInterest(player) : Array.Empty<PoiMarkerViewData>()
            };
        }
        catch (Exception)
        {
            ResetPlayerTwoCaches();
        }
    }

    private static SteedAbility? FindPlayerTwoSteedAbility(Steed steed)
    {
        try
        {
            return steed.GetComponentsInChildren<SteedAbility>(true).FirstOrDefault(ability =>
                IsActive(ability) && ability.isActiveAndEnabled && !ability.IsAutomaticAbility);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private void RefreshPlayerTwoAbilities(float now)
    {
        if (!IsActive(_cachedPlayerTwo))
        {
            ResetPlayerTwoCaches();
            return;
        }

        _cachedPlayerTwoState = _cachedPlayerTwoState with
        {
            RulerAbility = CapturePlayerTwoAbility(_cachedPlayerTwoRulerAbility, AbilitySlotType.CharacterQ, "P2", now),
            SteedAbility = CapturePlayerTwoAbility(_cachedPlayerTwoSteedAbility, AbilitySlotType.SteedW, "坐骑", now)
        };
    }

    private AbilitySlotSnapshot CapturePlayerTwoAbility(Behaviour? ability, AbilitySlotType slot, string label, float now)
    {
        var empty = new AbilitySlotSnapshot { Slot = slot, KeyLabel = label, AbilityName = "技能" };
        try
        {
            if (!IsActive(ability) || !ability!.isActiveAndEnabled) return empty;

            string name;
            float cooldown;
            float remaining;
            bool active;
            if (ability is RulerAbility ruler)
            {
                if (InteropAccessor.IsAlive(ruler.player) &&
                    !InteropAccessor.SameNativeObject(ruler.player, _cachedPlayerTwo)) return empty;
                var nativeName = InteropAccessor.GetNativeTypeName(ruler);
                var itemAbility = ruler.TryCast<Rulers.ItemBasedRulerAbility>();
                if (InteropAccessor.IsAlive(itemAbility))
                {
                    var item = itemAbility!.CurrentItem;
                    if (!InteropAccessor.IsAlive(item) || itemAbility.CurrentItemType == ItemOfPower.ItemType.None) return empty;
                    name = ArtifactRosterModel.ResolveDisplayName(itemAbility.CurrentItemType);
                    if (string.IsNullOrEmpty(name)) name = itemAbility.CurrentItemType.ToString();
                    cooldown = item.ItemCooldown > 0f ? item.ItemCooldown : item._itemCooldown;
                    var itemRemaining = item.CooldownRemaining();
                    remaining = itemRemaining >= 0f ? itemRemaining : item._nextActivationTime - now;
                    active = itemAbility._channelingStarted || itemAbility.CanCancel();
                }
                else
                {
                    name = RulerRosterModel.ResolveAbilityDisplayName(nativeName);
                    if (string.IsNullOrEmpty(name)) name = nativeName;
                    cooldown = ruler.cooldown;
                    remaining = ruler.nextActivationTime - now;
                    active = ruler.CanCancel();
                }
            }
            else if (ability is SteedAbility steed)
            {
                if (!IsActive(_cachedPlayerTwoSteed) ||
                    !InteropAccessor.SameNativeObject(_cachedPlayerTwoSteed!.Rider, _cachedPlayerTwo)) return empty;
                name = SteedPoolModel.ResolveAbilityDisplayName(InteropAccessor.GetNativeTypeName(steed));
                cooldown = steed._cooldown;
                remaining = steed._nextActivationTime - now;
                active = steed.IsAbilityInProgress;
            }
            else return empty;

            remaining = Math.Max(0f, remaining);
            return new AbilitySlotSnapshot
            {
                Slot = slot,
                KeyLabel = label,
                AbilityName = name,
                IsEquipped = true,
                IsActive = active,
                CooldownTotal = cooldown,
                CooldownRemaining = remaining,
                NormalizedProgress = cooldown <= 0f ? 1f : Math.Clamp(1f - remaining / cooldown, 0f, 1f)
            };
        }
        catch (Exception)
        {
            return empty;
        }
    }

    private static (int Civilians, int Craftsmen, int Archers, int Farmers, int Spearmen, int Berserkers, int Knights)
        CapturePopulationCounts()
    {
        return (
            Civilians: CountActive<Peasant>(),
            Craftsmen: CountActive<Worker>(),
            Archers: CountActive<Archer>(),
            Farmers: CountActive<Farmer>(),
            Spearmen: CountActive<Pikeman>(),
            Berserkers: CountActive<Berserker>(),
            Knights: CountActive<Knight>());
    }

    private static int CountActive<T>() where T : Component
    {
        var seen = new HashSet<int>();
        var items = UnityEngine.Object.FindObjectsOfType<T>();
        for (var i = 0; i < items.Length; i++)
        {
            var item = items[i];
            if (!InteropAccessor.IsAlive(item) || !item.gameObject.activeInHierarchy) continue;
            seen.Add(item.gameObject.GetInstanceID());
        }
        return seen.Count;
    }

    private void ScanPoiTargets(Portal[] portals)
    {
        _cachedPoiTargets.Clear();
        var seen = new HashSet<int>();

        for (var i = 0; i < portals.Length; i++)
        {
            var portal = portals[i];
            AddTarget("传送门", portal);
        }

        CollectPoi<Boat>("船只");
        CollectPoi<PayableBoat>("船只");
        CollectPoi<BeggarCamp>("难民营");
        CollectPoi<Merchant>("商人");
        foreach (var hermit in UnityEngine.Object.FindObjectsOfType<Hermit>())
        {
            var isBerserkerHermit = InteropAccessor.IsAlive(hermit) && RuntimeServices.Campaign?.IsClassicCampaign == true &&
                hermit.Type == Hermit.HermitType.Fire;
            AddTarget(isBerserkerHermit ? "狂战士贤者" : "隐士", hermit);
        }
        CollectPoi<Statue>("雕像");
        CollectPoi<SteedSpawn>("坐骑");
        CollectPoi<Chest>("宝箱");
        CollectPoi<PayableGemChest>("宝箱");
        CollectPoi<ChangeItemOfPowerShop>("力量之石");
        CollectPoi<ItemOfPowerReward>("神器");
        if (CampaignPatches.IsClassicBiomeActive())
        {
            CollectPoi<UnlockNewRulerStatue>("君主雕像");
            CollectPoi<ChangeRulerShop>("换君主神龛");
            CollectPoi<Cabin>("贤者小屋");
            foreach (var upgrade in UnityEngine.Object.FindObjectsOfType<EraUpgradeBuilding>())
            {
                if (!InteropAccessor.IsAlive(upgrade)) continue;
                if (upgrade.techAge == TechnologyAge.Stone) AddTarget("采石场", upgrade);
                else if (upgrade.techAge == TechnologyAge.Iron) AddTarget("铁矿场", upgrade);
            }
        }

        void CollectPoi<T>(string label) where T : Component
        {
            var items = UnityEngine.Object.FindObjectsOfType<T>();
            for (var i = 0; i < items.Length; i++)
                AddTarget(label, items[i]);
        }

        void AddTarget(string label, Component target)
        {
            if (!IsVisiblePoi(target)) return;
            var gameObject = target.gameObject;
            if (gameObject.activeInHierarchy && seen.Add(gameObject.GetInstanceID()))
                _cachedPoiTargets.Add((label, target));
        }
    }

    private IReadOnlyList<PoiMarkerViewData> CapturePointsOfInterest(Player player)
    {
        if (_cachedPoiTargets.Count == 0) return Array.Empty<PoiMarkerViewData>();

        var markers = new List<PoiMarkerViewData>(_cachedPoiTargets.Count);
        var playerPosition = player.transform.position;
        for (var i = 0; i < _cachedPoiTargets.Count; i++)
        {
            var (label, target) = _cachedPoiTargets[i];
            if (!IsVisiblePoi(target) || !target.gameObject.activeInHierarchy) continue;

            var position = target.transform.position;
            var deltaX = position.x - playerPosition.x;
            var deltaY = position.y - playerPosition.y;
            var deltaZ = position.z - playerPosition.z;
            markers.Add(new PoiMarkerViewData
            {
                Label = label,
                DeltaX = deltaX,
                Distance = MathF.Sqrt(deltaX * deltaX + deltaY * deltaY + deltaZ * deltaZ)
            });
        }
        markers.Sort((a, b) => a.Distance.CompareTo(b.Distance));
        return markers;
    }

    private static bool IsVisiblePoi(Component target) => InteropAccessor.IsAlive(target) &&
        (target is not ItemOfPowerReward reward || (reward.isActiveAndEnabled && !reward._collected));

    private Portal[] ObservePortalCount()
    {
        var allPortals = UnityEngine.Object.FindObjectsOfType<Portal>();
        var portals = new List<Portal>(allPortals.Length);
        for (var i = 0; i < allPortals.Length; i++)
        {
            var portal = allPortals[i];
            if (InteropAccessor.IsAlive(portal) && portal.gameObject.activeInHierarchy &&
                !portal.state.ToString().Contains("Destroy", StringComparison.OrdinalIgnoreCase))
                portals.Add(portal);
        }
        var count = portals.Count;
        if (_campaign.IsClassicCampaign && _lastPortalCount.HasValue && count < _lastPortalCount.Value)
            _bloodMoon.NotifyPortalDestroyed();
        _lastPortalCount = count;
        return portals.ToArray();
    }
}
