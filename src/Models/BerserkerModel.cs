using System.IO;
using System.Text.Json;
using KingdomThreeIslands.Core;
using UnityEngine;

namespace KingdomThreeIslands.Models;

internal sealed record BerserkerTierState(Berserker Unit, int AttackDamage, int MaxNumHitEnemys, Rect HitBox,
    SpriteRenderer? Renderer, Transform? Visual, Color OriginalColor, Vector3 OriginalScale, int BaseInitialHitPoints)
{
    public float InvulnerableUntil { get; set; }
}

internal sealed class FireTowerBrewState
{
    public int PendingPotions { get; set; }
    public HashSet<int> Claimants { get; } = new();
}

/// <summary>维护双斧与巨斧形态、药水认领和独立于原版存档的强化进度。</summary>
public sealed class BerserkerModel
{
    private readonly Dictionary<int, BerserkerTierState> _tiers = new();
    private readonly Dictionary<int, FireTowerBrewState> _brews = new();
    private readonly Dictionary<int, int> _claims = new();
    private readonly string _path;
    private readonly Action<string> _warn;
    private readonly Dictionary<string, CampaignProgress> _progress;
    private CampaignProgress? _active;
    private string? _campaignKey;
    private int _islandIndex = -1;
    private bool _restored;

    public BerserkerModel() : this(Path.Combine(BepInEx.Paths.ConfigPath, "KingdomThreeIslands.berserkers.json"),
        message => RuntimeServices.Interop?.WarnOnce("BerserkerSidecar", message))
    {
    }

    internal BerserkerModel(string path, Action<string> warn)
    {
        _path = path;
        _warn = warn;
        _progress = ReadProgress();
    }

    internal bool HasPendingPotions => _brews.Values.Any(brew => brew.PendingPotions > 0);
    internal bool NeedsRestore => _active is not null && !_restored;

    internal void SynchronizeCampaign(string campaignKey, int islandIndex, int reign)
    {
        if (_campaignKey == campaignKey && _islandIndex == islandIndex && _active?.Reign == reign) return;
        ClearSceneRuntimeState();
        _campaignKey = campaignKey;
        _islandIndex = islandIndex;

        if (!_progress.TryGetValue(campaignKey, out var progress))
            _progress[campaignKey] = progress = new CampaignProgress { Reign = reign };
        _active = progress;
        if (progress.Reign != reign) ResetForNewReign(reign);
    }

    internal void ResetForNewCampaign()
    {
        ClearSceneRuntimeState();
        _active = null;
        _campaignKey = null;
        _islandIndex = -1;
    }

    private void ResetForNewReign(int reign)
    {
        _active!.Reign = reign;
        _active.Greataxes.Clear();
        WriteProgress();
    }

    internal int? HermitIsland => _active?.HermitIsland;

    internal void RecordHermitPlacement(int islandIndex)
    {
        if (_active is null || _active.HermitIsland == islandIndex) return;
        _active.HermitIsland = islandIndex;
        WriteProgress();
    }

    public bool PromoteToGreataxe(Berserker berserker)
    {
        if (!ApplyGreataxe(berserker)) return false;
        SaveTierCount();
        return true;
    }

    private bool ApplyGreataxe(Berserker unit)
    {
        if (!InteropAccessor.IsAlive(unit) || !InteropAccessor.IsAlive(unit.damageable) || unit.damageable.isDead)
            return false;
        var id = unit.GetInstanceID();
        if (IsGreataxe(id) || IsInDemoteGracePeriod(id, Time.time)) return false;

        var renderer = unit.GetComponentInChildren<SpriteRenderer>(true);
        // 原版存档会记录根节点的缩放，比例只应用于独立的渲染节点。
        var visual = InteropAccessor.IsAlive(renderer) && !InteropAccessor.SameNativeObject(unit.transform, renderer.transform) &&
            renderer.transform.childCount == 0 ? renderer.transform : null;
        var state = new BerserkerTierState(unit, unit.attackDamage, unit.maxNumHitEnemys, unit.hitBox, renderer, visual,
            InteropAccessor.IsAlive(renderer) ? renderer.color : Color.white, visual is null ? Vector3.one : visual.localScale,
            unit.damageable.initialHitPoints);
        var hitBox = state.HitBox;
        hitBox.width *= 1.2f;
        unit.attackDamage = Math.Max(state.AttackDamage + 1, Mathf.CeilToInt(state.AttackDamage * 1.5f));
        unit.maxNumHitEnemys = state.MaxNumHitEnemys + 1;
        unit.hitBox = hitBox;
        if (visual is not null) visual.localScale = state.OriginalScale * 1.10f;
        if (InteropAccessor.IsAlive(renderer)) renderer.color = new Color(1f, 0.88f, 0.55f, state.OriginalColor.a);
        unit.damageable._hitPoints = state.BaseInitialHitPoints;
        _tiers[id] = state;
        ReleaseClaim(id);
        return true;
    }

    public bool DemoteToDualAxe(Berserker berserker)
    {
        var id = berserker.GetInstanceID();
        if (!IsGreataxe(id)) return false;
        var state = _tiers[id];
        RestoreOriginalFields(state);
        berserker.damageable._hitPoints = state.BaseInitialHitPoints;
        state.InvulnerableUntil = Time.time + 0.6f;
        SaveTierCount();
        return true;
    }

    private static void RestoreOriginalFields(BerserkerTierState state)
    {
        var unit = state.Unit;
        if (!InteropAccessor.IsAlive(unit)) return;
        unit.attackDamage = state.AttackDamage;
        unit.maxNumHitEnemys = state.MaxNumHitEnemys;
        unit.hitBox = state.HitBox;
        if (InteropAccessor.IsAlive(state.Visual)) state.Visual!.localScale = state.OriginalScale;
        if (InteropAccessor.IsAlive(state.Renderer)) state.Renderer!.color = state.OriginalColor;
    }

    public bool IsGreataxe(int instanceId) =>
        _tiers.TryGetValue(instanceId, out var state) && state.InvulnerableUntil == 0f && InteropAccessor.IsAlive(state.Unit);

    public bool IsInDemoteGracePeriod(int instanceId, float now)
    {
        if (!_tiers.TryGetValue(instanceId, out var state) || state.InvulnerableUntil == 0f) return false;
        if (now < state.InvulnerableUntil && InteropAccessor.IsAlive(state.Unit)) return true;
        _tiers.Remove(instanceId);
        return false;
    }

    public void RegisterTowerPotion(int towerId, int delta)
    {
        var stored = _brews.TryGetValue(towerId, out var brew) ? brew.PendingPotions : 0;
        SyncFromTowerSave(towerId, stored + delta);
    }

    public bool TryClaimTowerForBerserker(int berserkerId, out int towerId)
    {
        if (_claims.TryGetValue(berserkerId, out towerId)) return true;
        foreach (var (id, brew) in _brews)
        {
            if (brew.PendingPotions <= brew.Claimants.Count) continue;
            brew.Claimants.Add(berserkerId);
            _claims.Add(berserkerId, id);
            towerId = id;
            return true;
        }
        return false;
    }

    public void ReleaseClaim(int berserkerId)
    {
        if (_claims.Remove(berserkerId, out var towerId)) _brews[towerId].Claimants.Remove(berserkerId);
    }

    public void SyncFromTowerSave(int towerId, int storedJars)
    {
        if (!_brews.TryGetValue(towerId, out var brew))
        {
            if (storedJars <= 0) return;
            _brews.Add(towerId, brew = new FireTowerBrewState());
        }
        brew.PendingPotions = Math.Max(0, storedJars);
        while (brew.Claimants.Count > brew.PendingPotions) ReleaseClaim(brew.Claimants.Last());
        if (brew.PendingPotions == 0) _brews.Remove(towerId);
    }

    public bool TryRestoreIslandGreataxes(IEnumerable<Berserker> units)
    {
        if (_active is null || _restored) return false;
        var remaining = _active.Greataxes.GetValueOrDefault(_islandIndex) - _tiers.Keys.Count(IsGreataxe);
        foreach (var unit in units.OrderBy(unit => unit.transform.position.x).ThenBy(unit => unit.GetInstanceID()))
        {
            if (remaining <= 0) break;
            if (ApplyGreataxe(unit)) remaining--;
        }
        _restored = true;
        SaveTierCount();
        return true;
    }

    public void ClearSceneRuntimeState()
    {
        foreach (var state in _tiers.Values)
            if (state.InvulnerableUntil == 0f) RestoreOriginalFields(state);
        _tiers.Clear();
        _claims.Clear();
        _brews.Clear();
        _restored = false;
    }

    private void SaveTierCount()
    {
        if (_active is null || !_restored) return;
        var count = _tiers.Keys.Count(IsGreataxe);
        if (_active.Greataxes.GetValueOrDefault(_islandIndex) == count) return;
        _active.Greataxes[_islandIndex] = count;
        WriteProgress();
    }

    private Dictionary<string, CampaignProgress> ReadProgress()
    {
        try
        {
            if (!File.Exists(_path)) return new();
            var loaded = JsonSerializer.Deserialize<Dictionary<string, CampaignProgress>>(File.ReadAllText(_path));
            if (loaded is null) return new();
            foreach (var key in loaded.Keys.ToArray())
                if (loaded[key]?.Greataxes is null) loaded.Remove(key);
            return loaded;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            _warn("Could not read berserker progress: " + exception.Message);
        }
        return new();
    }

    private void WriteProgress()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var temporary = _path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(_progress));
            File.Move(temporary, _path, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _warn("Could not save berserker progress: " + exception.Message);
        }
    }

    private sealed class CampaignProgress
    {
        public int Reign { get; set; }
        public int? HermitIsland { get; set; }
        public Dictionary<int, int> Greataxes { get; set; } = new();
    }
}
