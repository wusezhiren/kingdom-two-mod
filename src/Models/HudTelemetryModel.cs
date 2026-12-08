using HarmonyLib;
using KingdomThreeIslands.Core;
using KingdomThreeIslands.Config;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace KingdomThreeIslands.Models;

/// <summary>按固定间隔采集游戏业务对象并生成视图快照。</summary>
public sealed class HudTelemetryModel
{
    private static readonly (string Label, string[] TypeNames)[] PoiTypes =
    {
        ("Portal", new[] { "Portal" }), ("Ship", new[] { "Boat", "Ship" }),
        ("Refugee", new[] { "Hobo", "Refugee" }), ("Merchant", new[] { "Merchant" }),
        ("Hermit", new[] { "Hermit" }), ("Statue", new[] { "Statue" }),
        ("Steed", new[] { "SteedSpawn", "Steed" }), ("Chest", new[] { "Chest" })
    };

    private readonly ModConfig _config;
    private readonly CampaignIslandModel _campaign;
    private readonly BloodMoonModel _bloodMoon;
    private readonly AbilitySlotManager _abilities;
    private readonly InteropAccessor _interop;
    private float _nextRefresh;
    private int? _lastPortalCount;
    private int _portalSceneHandle = -1;
    private HudViewState _cached = new();

    /// <summary>创建遥测聚合器并注入业务模型及 Interop 访问器。</summary>
    public HudTelemetryModel(ModConfig config, CampaignIslandModel campaign, BloodMoonModel bloodMoon, AbilitySlotManager abilities, InteropAccessor interop)
    { _config = config; _campaign = campaign; _bloodMoon = bloodMoon; _abilities = abilities; _interop = interop; }

    /// <summary>刷新低频场景遥测并更新高频技能冷却状态。</summary>
    public HudViewState Capture(bool showPoi)
    {
        if (Time.unscaledTime >= _nextRefresh)
        {
            _nextRefresh = Time.unscaledTime + Mathf.Max(0.05f, _config.TelemetryRefreshInterval.Value);
            _cached = CaptureWorld(showPoi);
        }
        return new HudViewState
        {
            IsInGameplay = _cached.IsInGameplay,
            ShowPoi = showPoi,
            Calendar = _cached.Calendar,
            Economy = _cached.Economy,
            Steed = _cached.Steed,
            Abilities = _abilities.Capture(Time.unscaledTime),
            PointsOfInterest = _cached.PointsOfInterest
        };
    }

    private HudViewState CaptureWorld(bool showPoi)
    {
        ObservePortalCount();
        var players = UnityEngine.Object.FindObjectsOfType<Player>().Where(InteropAccessor.IsAlive)
            .OrderBy(player => player.GetInstanceID()).ToArray();
        var player = players.FirstOrDefault();
        var inGameplay = RuntimeServices.IsInGameplay && InteropAccessor.IsAlive(player);
        var wallet = FindWallet(player);
        var coins = ReadCurrency(wallet, "Coin");
        var gems = ReadCurrency(wallet, "Gem");
        var bank = FindBankBalance();
        var interest = bank < 3 ? 0 : Math.Min(8, (int)Math.Ceiling(bank * 0.07d));
        var season = _bloodMoon.CurrentSeason;
        var economy = new EconomyPopulationViewData
        {
            Coins = coins, Gems = gems, Bank = bank, EstimatedInterest = interest,
            Civilians = CountByNames("Peasant", "Citizen", "Villager"),
            Craftsmen = CountByNames("Builder", "Craftsman", "Worker"),
            Workers = CountByNames("Builder", "Craftsman", "Worker"),
            Archers = CountByNames("Archer"), Farmers = CountByNames("Farmer"),
            Spearmen = CountByNames("Spear"), Berserkers = CountByNames("Berserker"),
            Knights = CountByNames("Knight")
        };

        return new HudViewState
        {
            IsInGameplay = inGameplay,
            ShowPoi = showPoi,
            Calendar = new CalendarBloodMoonViewData
            {
                TotalDay = _bloodMoon.CurrentDay,
                IslandIndex = _campaign.CurrentIslandIndex,
                Season = season,
                DaysUntilBloodMoon = _bloodMoon.DaysUntilNext(_bloodMoon.CurrentDay),
                Tonight = _bloodMoon.TonightMoonType
            },
            Economy = economy,
            Steed = CaptureSteed(player),
            PointsOfInterest = showPoi ? CapturePointsOfInterest(player) : Array.Empty<PoiMarkerViewData>()
        };
    }

    private Wallet? FindWallet(Player? player)
    {
        if (!InteropAccessor.IsAlive(player)) return null;
        return UnityEngine.Object.FindObjectsOfType<Wallet>().FirstOrDefault(wallet =>
            InteropAccessor.IsAlive(wallet) && ReferenceEquals(_interop.Read<Player?>(wallet, "_playerRef", null), player));
    }

    private int ReadCurrency(Wallet? wallet, string currencyName)
    {
        if (!InteropAccessor.IsAlive(wallet)) return 0;
        try
        {
            var method = AccessTools.Method(typeof(Wallet), "GetCurrency");
            var enumType = method?.GetParameters().FirstOrDefault()?.ParameterType;
            if (method is null || enumType is null || !enumType.IsEnum) return 0;
            var enumValue = Enum.GetNames(enumType).FirstOrDefault(name => name.Contains(currencyName, StringComparison.OrdinalIgnoreCase));
            if (enumValue is null) return 0;
            var result = method.Invoke(wallet, new[] { Enum.Parse(enumType, enumValue) });
            return result is int amount ? amount : 0;
        }
        catch { return 0; }
    }

    private int FindBankBalance()
    {
        var banker = UnityEngine.Object.FindObjectsOfType<Banker>().FirstOrDefault(InteropAccessor.IsAlive);
        return banker is null ? 0 : Math.Max(0, _interop.Read(banker, "_stashedCoins", 0));
    }

    private SteedStaminaViewData CaptureSteed(Player? player)
    {
        if (!InteropAccessor.IsAlive(player)) return default;
        var steed = UnityEngine.Object.FindObjectsOfType<Steed>().FirstOrDefault(candidate =>
            InteropAccessor.IsAlive(candidate) && ReferenceEquals(_interop.Read<Player?>(candidate, "_rider", null), player));
        if (!InteropAccessor.IsAlive(steed)) return default;
        var current = ReadNumber(steed!, "stamina", "currentStamina", "_stamina", "_currentStamina");
        var maximum = ReadNumber(steed!, "maxStamina", "maximumStamina", "_maxStamina", "_maximumStamina");
        var recovering = ReadBool(steed!, "isRecovering", "_isRecovering", "recovering");
        var panting = ReadBool(steed!, "isPanting", "_isPanting", "panting", "isTired");
        return new SteedStaminaViewData { Current = current, Maximum = maximum, IsRecovering = recovering, IsPanting = panting };
    }

    private float ReadNumber(object target, params string[] names)
    {
        foreach (var name in names)
        {
            var value = _interop.Read(target, name, float.NaN);
            if (!float.IsNaN(value)) return value;
            var integer = _interop.Read(target, name, int.MinValue);
            if (integer != int.MinValue) return integer;
        }
        return 0f;
    }

    private bool ReadBool(object target, params string[] names)
    {
        foreach (var name in names)
        {
            var value = _interop.Read(target, name, (bool?)null);
            if (value.HasValue) return value.Value;
        }
        return false;
    }

    private static int CountByNames(params string[] typeNameFragments)
    {
        var objects = new HashSet<int>();
        foreach (var component in UnityEngine.Object.FindObjectsOfType<Component>())
        {
            if (!InteropAccessor.IsAlive(component)) continue;
            var typeName = component.GetType().Name;
            if (typeName.Contains("Greed", StringComparison.OrdinalIgnoreCase) || typeName.Contains("Enemy", StringComparison.OrdinalIgnoreCase)) continue;
            if (!typeNameFragments.Any(fragment => typeName.Contains(fragment, StringComparison.OrdinalIgnoreCase))) continue;
            objects.Add(component.gameObject.GetInstanceID());
        }
        return objects.Count;
    }

    private static IReadOnlyList<PoiMarkerViewData> CapturePointsOfInterest(Player? player)
    {
        if (!InteropAccessor.IsAlive(player)) return Array.Empty<PoiMarkerViewData>();
        var markers = new List<PoiMarkerViewData>();
        var seen = new HashSet<int>();
        foreach (var component in UnityEngine.Object.FindObjectsOfType<Component>())
        {
            if (!InteropAccessor.IsAlive(component) || !component.gameObject.activeInHierarchy) continue;
            var definition = PoiTypes.FirstOrDefault(entry => entry.TypeNames.Any(name => component.GetType().Name.Contains(name, StringComparison.OrdinalIgnoreCase)));
            if (definition.Label is null || !seen.Add(component.gameObject.GetInstanceID())) continue;
            var delta = component.transform.position - player!.transform.position;
            markers.Add(new PoiMarkerViewData { Label = definition.Label, DeltaX = delta.x, Distance = delta.magnitude });
        }
        return markers;
    }

    private void ObservePortalCount()
    {
        var sceneHandle = SceneManager.GetActiveScene().handle;
        var count = UnityEngine.Object.FindObjectsOfType<Component>().Count(component =>
            InteropAccessor.IsAlive(component) && component.gameObject.activeInHierarchy &&
            component.GetType().Name.Contains("Portal", StringComparison.OrdinalIgnoreCase));
        if (_portalSceneHandle != sceneHandle)
        {
            _portalSceneHandle = sceneHandle;
            _lastPortalCount = count;
            return;
        }
        if (_lastPortalCount.HasValue && count < _lastPortalCount.Value)
            _bloodMoon.NotifyPortalDestroyed();
        _lastPortalCount = count;
    }
}
