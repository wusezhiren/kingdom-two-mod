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

        if (visibilityChanged || resourcesChanged || now >= _nextRefresh)
        {
            var baseInterval = Mathf.Max(0.2f, _config.TelemetryRefreshInterval.Value);
            _cached = CaptureWorld(showPoi, hudVisible, now, poiJustShown);
            _nextRefresh = now + baseInterval;
            return _cached;
        }

        if (!hudVisible || !_cached.IsInGameplay || now < _nextAbilityRefresh) return _cached;

        if (_needsFullSnapshot || AbilityPatches.IsCoopTransitioning || !InteropAccessor.IsAlive(_cachedPlayer) ||
            !_cachedPlayer!.gameObject.activeInHierarchy) return _cached;
        RefreshAbilities(now);
        return _cached = CopySnapshot(_cached.ShowPoi, DetectSplitscreen());
    }

    private HudViewState CaptureWorld(bool showPoi, bool hudVisible, float now, bool forcePoiScan)
    {
        var sceneHandle = SceneManager.GetActiveScene().handle;
        if (sceneHandle != _cachedSceneHandle)
        {
            ResetSceneCaches(sceneHandle, now);
            _needsFullSnapshot = hudVisible;
        }

        var isSplitscreen = DetectSplitscreen();
        if (_lastIsSplitscreen != isSplitscreen)
        {
            _lastIsSplitscreen = isSplitscreen;
            RuntimeServices.Log?.LogInfo($"HUD splitscreen changed: isSplitscreen={isSplitscreen} scene={sceneHandle}");
        }
        if (AbilityPatches.IsCoopTransitioning) return CopySnapshot(showPoi && hudVisible, isSplitscreen);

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
        var playerTwo = classicBiome && isSplitscreen && (inGameplay || hasSave) ? AbilityPatches.FindPlayerTwo() : null;
        SyncInfiniteResources(inGameplay ? player : null, playerTwo, _infiniteResourcesRequested && classicBiome && hasSave);

        if (!inGameplay)
        {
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
            if (isSplitscreen) RulerPatches.EnsurePlayerTwoRulerReady(playerTwo);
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
        if (now >= _nextAbilityRefresh) RefreshAbilities(now);

        var snapshot = new HudViewState
        {
            IsInGameplay = true,
            IsSplitscreen = isSplitscreen,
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
        _cachedPlayer = null;
        _cachedDirector = null;
        _cachedWallet = null;
        _cachedBanker = null;
        _cachedCastle = null;
        _cachedSteed = null;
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
        _cachedAbilities = _abilities.Capture(Time.time);
        _nextAbilityRefresh = now + 0.1f;
    }

    private HudViewState CopySnapshot(bool showPoi, bool isSplitscreen, bool? inGameplay = null) => new()
    {
        IsInGameplay = inGameplay ?? _cached.IsInGameplay,
        IsSplitscreen = isSplitscreen,
        InfiniteResourcesEnabled = _infiniteResourcesEnabled,
        ShowPoi = showPoi,
        Calendar = _cached.Calendar,
        Economy = _cached.Economy,
        Steed = _cached.Steed,
        Abilities = _cachedAbilities,
        PointsOfInterest = _cached.PointsOfInterest
    };

    private void SyncInfiniteResources(Player? activePlayer, Player? playerTwo, bool enabled)
    {
        // InfiniteMoney 是原版的全局开关，实际金币和宝石余额仍按各自钱包补齐。
        if (enabled || _infiniteResourcesEnabled) Wallet.InfiniteMoney = enabled;
        _infiniteResourcesEnabled = enabled;
        if (!enabled) return;
        if (InteropAccessor.IsAlive(activePlayer) && InteropAccessor.IsAlive(activePlayer!.wallet)) Refill(activePlayer.wallet);
        if (InteropAccessor.IsAlive(playerTwo) && InteropAccessor.IsAlive(playerTwo!.wallet)) Refill(playerTwo.wallet);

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
        var previousSteed = _cachedSteed;
        var steed = player.steed;
        if (!InteropAccessor.IsAlive(steed) || !InteropAccessor.SameNativeObject(steed.Rider, player))
        {
            steed = null;
            if (InteropAccessor.IsAlive(_cachedSteed) && InteropAccessor.SameNativeObject(_cachedSteed!.Rider, player))
                steed = _cachedSteed;
            else if (allowScan)
                steed = UnityEngine.Object.FindObjectsOfType<Steed>().FirstOrDefault(candidate =>
                    InteropAccessor.IsAlive(candidate) && InteropAccessor.SameNativeObject(candidate.Rider, player));
        }
        _cachedSteed = steed;
        var steedChanged = !InteropAccessor.SameNativeObject(previousSteed, steed);
        if (_campaign.IsClassicCampaign && steedChanged)
        {
            _ensuredSceneRuler = false;
            _nextRulerEnsureRetry = 0f;
        }
        if (!InteropAccessor.SameNativeObject(_steedSlotPlayer, player) || steedChanged)
        {
            _steedSlotPlayer = player;
            AbilityPatches.SyncPlayerOneSteed(player, steed);
            InvalidateAbilitiesCache();
        }
        if (!InteropAccessor.IsAlive(steed)) return default;

        var steedId = steed!.GetInstanceID();
        var rawStamina = steed.Stamina;
        if (_lastSteedId != steedId)
        {
            _lastSteedId = steedId;
            _lastSteedStamina = rawStamina;
            _observedMaxSteedStamina = MathF.Max(1f, rawStamina);
        }
        else
        {
            _observedMaxSteedStamina = MathF.Max(_observedMaxSteedStamina, rawStamina);
        }

        var isTired = steed.IsTired;
        var puffThreshold = steed.PuffThreshold;
        var isRecovering = rawStamina > _lastSteedStamina + 0.0005f ||
            (rawStamina < _observedMaxSteedStamina - 0.001f && !player.isRunning && !isTired && steed.standStaminaRate > 0f);
        var isPanting = steed.PuffActive || isTired || (puffThreshold > 0f && rawStamina <= puffThreshold);
        _lastSteedStamina = rawStamina;

        var displayScale = _observedMaxSteedStamina <= 1.5f ? 100f : 1f;
        return new SteedStaminaViewData
        {
            Current = rawStamina * displayScale,
            Maximum = _observedMaxSteedStamina * displayScale,
            IsRecovering = isRecovering,
            IsPanting = isPanting
        };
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
