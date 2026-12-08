using System.Reflection;
using HarmonyLib;
using KingdomThreeIslands.Core;
using KingdomThreeIslands.Models;
using UnityEngine;
using EnemyBlueprintList = Il2CppSystem.Collections.Generic.List<EnemyBlueprint>;

namespace KingdomThreeIslands.Patches;

/// <summary>在经典生态缺少敌怪预制体时查找已加载的资产。</summary>
[HarmonyPatch(typeof(EnemyManager), nameof(EnemyManager.GetPrefab), typeof(EnemyType))]
internal static class EnemyPrefabPatch
{
    private static readonly Dictionary<EnemyType, Enemy> Prefabs = new();
    private static readonly Dictionary<EnemyType, int> LastSearchFrame = new();
    private static int _lastEnemyScanFrame = -1;

    private static void Postfix(EnemyType __0, ref Enemy? __result)
    {
        if (!CampaignPatches.IsClassicBiomeActive() || RuntimeServices.Campaign is not { IsClassicCampaign: true }) return;
        if (InteropAccessor.IsAlive(__result) || !CanResolve(__0)) return;

        if (!Prefabs.TryGetValue(__0, out var prefab) || !IsPrefab(prefab))
        {
            var frame = Time.frameCount;
            if (!LastSearchFrame.TryGetValue(__0, out var lastFrame) || lastFrame != frame)
            {
                LastSearchFrame[__0] = frame;
                prefab = __0 switch
                {
                    EnemyType.Crusher => FindPrefab<Crusher>(),
                    EnemyType.Knight => FindPrefab<GreedKnight>(),
                    EnemyType.Stealer => FindPrefab<CrownStealer>(__0),
                    EnemyType.Boss or EnemyType.BossWithStealer => FindPrefab<Boss>(__0),
                    _ => null
                };
                if (IsPrefab(prefab)) Prefabs[__0] = prefab!;
                else
                {
                    CacheEnemyPrefabs(frame);
                    Prefabs.TryGetValue(__0, out prefab);
                }
            }
        }

        if (IsPrefab(prefab)) __result = prefab;
        else RuntimeServices.Interop?.WarnOnce($"EnemyManager.GetPrefab({__0})",
            "No loaded enemy prefab was found for the classic campaign.");
    }

    private static bool CanResolve(EnemyType type) => type is EnemyType.Crusher or EnemyType.Knight
        or EnemyType.Stealer or EnemyType.BossWithStealer or EnemyType.Boss or EnemyType.Squid;

    private static bool IsPrefab(Enemy? enemy) =>
        InteropAccessor.IsAlive(enemy) && !enemy!.gameObject.scene.IsValid();

    private static Enemy? FindPrefab<T>(EnemyType? exactType = null) where T : Component
    {
        foreach (var component in Resources.FindObjectsOfTypeAll<T>())
        {
            if (!InteropAccessor.IsAlive(component) || component.gameObject.scene.IsValid()) continue;
            var enemy = component.GetComponent<Enemy>();
            if (IsPrefab(enemy) && (exactType is null || enemy!._type == exactType)) return enemy;
        }
        return null;
    }

    private static void CacheEnemyPrefabs(int frame)
    {
        if (_lastEnemyScanFrame == frame) return;
        _lastEnemyScanFrame = frame;
        foreach (var enemy in Resources.FindObjectsOfTypeAll<Enemy>())
        {
            if (!IsPrefab(enemy) || !CanResolve(enemy._type)) continue;
            if (!Prefabs.TryGetValue(enemy._type, out var existing) || !IsPrefab(existing))
                Prefabs[enemy._type] = enemy;
        }
    }
}

/// <summary>重塑经典波次返回的蓝图列表。</summary>
[HarmonyPatch]
internal static class EnemyWavePoolPatches
{
    [ThreadStatic] private static bool _inGetEnemies;

    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(EnemyManager), nameof(EnemyManager.GetEnemies),
            new[] { typeof(Wave), typeof(int), typeof(int), typeof(int), typeof(bool) });
        yield return AccessTools.Method(typeof(EnemyManager), nameof(EnemyManager.GetEnemies),
            new[] { typeof(Wave), typeof(bool) });
    }

    private static void Prefix(out bool __state)
    {
        if (!CampaignPatches.IsClassicBiomeActive() || RuntimeServices.Campaign is not { IsClassicCampaign: true })
        {
            __state = false;
            return;
        }

        __state = !_inGetEnemies;
        if (__state) _inGetEnemies = true;
    }

    private static void Postfix(EnemyManager __instance, Wave __0, object[] __args, bool __state, ref EnemyBlueprintList __result)
    {
        if (!CampaignPatches.IsClassicBiomeActive() || RuntimeServices.Campaign is not { IsClassicCampaign: true } campaign) return;
        if (!__state || RuntimeServices.EnemyWavePool is not { } pool ||
            !InteropAccessor.IsAlive(__0) || !InteropAccessor.IsAlive(__result)) return;

        var waveType = __0.type;
        if (waveType == WaveType.None ||
            (campaign.CurrentIslandIndex > 0 && waveType is WaveType.PortalDefence or WaveType.PortalProximity or WaveType.EventWave))
            return;

        var director = __instance.director;
        var day = ReadCampaignDay(__instance);
        var daysOnIsland = __args.Length == 5 ? (int)__args[3] :
            InteropAccessor.IsAlive(director) ? director.CurrentIslandDays : day;
        var moon = RuntimeServices.BloodMoon?.TonightMoonType;
        var isRetaliation = waveType == WaveType.Retaliation ||
            (waveType is WaveType.Regular or WaveType.BossWave &&
                (EnemyRetaliationPatch.IsSpawning || moon == BloodMoonType.Retaliation ||
                    pool.HasSameDayRetaliationTriggered(day)));
        var isBloodMoon = isRetaliation || waveType == WaveType.BossWave ||
            (waveType == WaveType.Regular && (__instance.isRedMoon || moon == BloodMoonType.Periodic));

        var prefabs = new Dictionary<EnemyType, bool>();
        bool IsEnemyAvailable(EnemyType type)
        {
            if (!prefabs.TryGetValue(type, out var available))
                prefabs[type] = available = InteropAccessor.IsAlive(__instance.GetPrefab(type));
            return available;
        }

        var context = new WavePoolContext(campaign.CurrentIslandIndex, Math.Max(0, daysOnIsland), day, waveType,
            isBloodMoon, isRetaliation, __0.spawnOnBothSides, IsEnemyAvailable);
        var types = new List<EnemyType>(__result.Count);
        var originals = new Dictionary<EnemyType, Queue<EnemyBlueprint>>();
        EnemyBlueprint? template = null;
        for (var i = 0; i < __result.Count; i++)
        {
            var blueprint = __result[i];
            if (!InteropAccessor.IsAlive(blueprint)) continue;
            var type = blueprint.type;
            types.Add(type);
            template ??= blueprint;
            if (!originals.TryGetValue(type, out var matches))
                originals[type] = matches = new Queue<EnemyBlueprint>();
            matches.Enqueue(blueprint);
        }

        var transformed = pool.TransformWave(types, context);
        var replacement = new EnemyBlueprintList(transformed.Count);
        foreach (var type in transformed)
        {
            if (originals.TryGetValue(type, out var matches) && matches.Count > 0)
            {
                replacement.Add(matches.Dequeue());
                continue;
            }

            replacement.Add(new EnemyBlueprint(type, template?.waveID ?? __instance._nextWaveID)
            {
                waveType = template?.waveType ?? waveType,
                trollRetreatAtDawn = template?.trollRetreatAtDawn ?? (waveType is WaveType.Regular or WaveType.Recovery)
            });
        }
        __result = replacement;
    }

    private static void Finalizer(bool __state)
    {
        if (!CampaignPatches.IsClassicBiomeActive() || RuntimeServices.Campaign is not { IsClassicCampaign: true }) return;
        if (__state) _inGetEnemies = false;
    }

    internal static int ReadCampaignDay(EnemyManager manager)
    {
        var director = manager.director;
        var day = InteropAccessor.IsAlive(director) ? BloodMoonDayStartPatch.ReadActualDay(director) : 0;
        return day > 0 ? day : RuntimeServices.BloodMoon?.CurrentDay ?? 0;
    }
}

/// <summary>让原生反扑参与当夜波次判定，并在完成时消费拆门请求。</summary>
[HarmonyPatch(typeof(EnemyManager), nameof(EnemyManager.SpawnRetaliation))]
internal static class EnemyRetaliationPatch
{
    [ThreadStatic] private static int _spawnDepth;
    internal static bool IsSpawning => _spawnDepth > 0;

    private static void Prefix(EnemyManager __instance, out int? __state)
    {
        if (!CampaignPatches.IsClassicBiomeActive() || RuntimeServices.Campaign is not { IsClassicCampaign: true })
        {
            __state = null;
            return;
        }

        __state = EnemyWavePoolPatches.ReadCampaignDay(__instance);
        _spawnDepth++;
    }

    private static void Postfix(int? __state)
    {
        if (!CampaignPatches.IsClassicBiomeActive() || RuntimeServices.Campaign is not { IsClassicCampaign: true }) return;
        if (__state is not { } day) return;
        RuntimeServices.EnemyWavePool?.MarkSameDayRetaliationTriggered(day);
        RuntimeServices.BloodMoon?.ConsumePendingRetaliation(true);
    }

    private static void Finalizer(int? __state)
    {
        if (!CampaignPatches.IsClassicBiomeActive() || RuntimeServices.Campaign is not { IsClassicCampaign: true }) return;
        if (__state.HasValue) _spawnDepth--;
    }
}
