using KingdomThreeIslands.Models;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;

namespace KingdomThreeIslands.Adapters;

// One verified, synchronous GenerateInternal call. The caller owns slot, authority,
// fresh-island and layout checks. Never arm during restore, respawn or a return trip.
internal sealed class FiveIslandChests(V voyage, Func<bool> verified)
{
    private readonly int thread = Environment.CurrentManagedThreadId;
    private readonly HashSet<int> existing = new();
    private Level? level;
    private LevelConfig? source;
    private int frame, scene, baseline, count, bonus;
    private string path = "";
    private bool started, armed, applied;
    private Box[] result = [];
    private readonly record struct Box(Chest Chest, int Id, int Amount);
    internal string Stage { get; private set; } = "idle";
    internal string Summary { get; private set; } = "";
    internal bool Accepted { get; private set; }
    internal Chest? BonusChest { get; private set; }

    private static (int Gems, int Count) Baseline(LevelConfig config)
    {
        LevelGroupCount? entry = null;
        foreach (var group in config.groupCounts)
        {
            if (group.group != LevelBlockGroup.GemChest) continue;
            if (entry != null) throw new InvalidDataException();
            entry = group;
        }
        var range = (entry ?? throw new InvalidDataException()).count;
        if (range.min < 0 || range.min != range.max || config.gemCount < range.min ||
            range.min == 0 && config.gemCount != 0) throw new InvalidDataException();
        return (config.gemCount, range.min);
    }

    private bool Current(Level active, bool writing)
    {
        if (writing && (!verified() || Time.frameCount != frame ||
            ProgramDirector.state != ProgramDirector.State.BuildingLevel)) return false;
        var holder = BiomeHolder.inst;
        var managers = Managers._Inst;
        int land = voyage.Current - 1;
        return level != null && level == active && managers?._level == active &&
            level.gameObject.scene.handle == scene && scene != 0 && SceneManager.GetActiveScene().handle == scene &&
            managers.game.currentLand == land && holder != null &&
            holder.BiomeIndex == BiomeHolder.OakAndBirchBiomeIndex && source != null &&
            holder.curBiomeData?.levelConfigs is { } configs && land < configs.Length && configs[land] == source &&
            Baseline(source) == (baseline, count) && !IslandSaveData.poppingObjectsToScene &&
            !IslandSaveData.isSavingGame && IslandSaveData._currentlySavingIsland == null &&
            !ProgramDirector.reloadingAfterLoadFailure;
    }

    internal bool TryArm(Level active, LevelConfig original)
    {
        if (thread != Environment.CurrentManagedThreadId || started) return false;
        started = true;
        try
        {
            Stage = "fresh";
            voyage.RequireActiveIsland(voyage.Capture().Owner, voyage.Current);
            if (voyage.At(voyage.Current) != new V.Island(voyage.VisitedCount, false, "")) return false;
            Stage = "source";
            level = active;
            source = original;
            scene = active.gameObject.scene.handle;
            frame = Time.frameCount;
            (baseline, count) = Baseline(original);
            bonus = FiveIslandLayout.DiamondBonus(voyage.Current);
            Summary = $"native={baseline} nativeBoxes={count} bonus={bonus}";
            if (bonus <= 0 || bonus > int.MaxValue - baseline || !Current(active, true)) return false;
            Stage = "template";
            var root = Resources.Load<GameObject>("Prefabs/BlockPrefabs/GemChest_Blocks");
            if (root == null || root.scene.IsValid()) return false;
            var template = root.GetComponentsInChildren<Chest>(true).Single();
            path = template.GetComponents<Persistent>().Single().path;
            if (template.currencyType != CurrencyType.Gems || string.IsNullOrWhiteSpace(path)) return false;
            Stage = "snapshot";
            // Include inactive objects. Reactivating an existing chest cannot make it a new drop.
            foreach (var chest in Object.FindObjectsByType<Chest>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                existing.Add(chest.GetInstanceID());
            Stage = "armed";
            return armed = true;
        }
        catch (Exception) { return false; }
    }

    private Box[] Read(bool playable)
    {
        Stage = "scan";
        var boxes = new List<Box>();
        foreach (var chest in Object.FindObjectsByType<Chest>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (chest.gameObject.scene.handle != scene || chest.currencyType != CurrencyType.Gems) continue;
            Stage = "identity";
            int id = chest.GetInstanceID();
            if (id == 0 || existing.Contains(id) || !chest.isActiveAndEnabled || chest._wasTriggered ||
                !float.IsFinite(chest.transform.position.x)) throw new InvalidDataException();
            Stage = "persistent";
            var child = chest.GetComponents<Persistent>().Single();
            if (child.mode != PersistMode.CreateObject || !child.persistObject || child.cachedPersistentParent != null ||
                child.path != path || chest.currencyAmount < 0) throw new InvalidDataException();
            if (playable)
            {
                Stage = "interaction";
                var collider = chest._collider;
                if (collider == null || !collider.isActiveAndEnabled || collider.gameObject != chest.gameObject)
                    throw new InvalidDataException();
                Stage = "sprite";
                var renderer = chest._spriteFX?._renderer;
                // Renderer.isVisible depends on the current camera and rejects off-screen chests.
                if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy ||
                    renderer.gameObject != chest.gameObject || renderer.sprite == null) throw new InvalidDataException();
            }
            Stage = "amount";
            if (chest.Persistent_IBehaviour_RetrieveData().Cast<ChestData>().coins != chest.currencyAmount)
                throw new InvalidDataException();
            boxes.Add(new(chest, id, chest.currencyAmount));
        }
        Stage = "count";
        if (boxes.Count != checked(count + 1) || boxes.Select(b => b.Id).Distinct().Count() != boxes.Count)
            throw new InvalidDataException();
        return boxes.OrderBy(b => b.Id).ToArray();
    }

    // Postfix, only after the generator has matched the new layout. Native generation
    // may have already paid the full bonus. Never add it twice or redistribute other boxes.
    internal bool TryApply(Level active)
    {
        if (thread != Environment.CurrentManagedThreadId || !armed) return false;
        armed = false;
        try
        {
            Stage = "session";
            if (!Current(active, true)) return false;
            var boxes = Read(false);
            Stage = "allocation";
            int total = boxes.Sum(b => b.Amount);
            Summary += $" boxes={boxes.Length} generated={total}";
            var candidates = boxes.Where(b => total - b.Amount == baseline &&
                boxes.All(other => other.Id == b.Id || other.Amount > 0)).ToArray();
            if (candidates.Length == 0) return false;
            // If several boxes already contain the bonus, freeze the leftmost one.
            // An ambiguous correction, however, could overwrite an original reward.
            var target = candidates.OrderBy(b => b.Chest.transform.position.x).First();
            bool correction = target.Amount != bonus;
            // With native boxes present, only a uniquely empty extra slot is unambiguous.
            if (correction && (candidates.Length != 1 || target.Chest.isFixedAmount ||
                count > 0 && target.Amount != 0)) return false;
            Stage = "recheck";
            if (!Current(active, true) || !Read(false).SequenceEqual(boxes)) return false;
            bool changed = false, matched = false;
            try
            {
                if (correction)
                {
                    Stage = "correct";
                    target.Chest.currencyAmount = bonus;
                    changed = true;
                    boxes[Array.IndexOf(boxes, target)] = target with { Amount = bonus };
                }
                var observed = Read(false);
                Stage = "readback";
                matched = observed.SequenceEqual(boxes) && Current(active, true);
                if (!matched) return false;
            }
            finally
            {
                // Only undo our own pending correction while the original guards still hold.
                if (changed && !matched && Current(active, true) && target.Chest != null &&
                    target.Chest.GetInstanceID() == target.Id && target.Chest.gameObject.scene.handle == scene &&
                    !target.Chest._wasTriggered && target.Chest.currencyType == CurrencyType.Gems &&
                    target.Chest.currencyAmount == bonus) target.Chest.currencyAmount = target.Amount;
            }
            result = boxes;
            BonusChest = target.Chest;
            Summary += $" corrected={correction} total={checked(baseline + bonus)}";
            Stage = "applied";
            return applied = true;
        }
        catch (Exception) { return false; }
    }

    // Read only. A late native refill, object replacement or hidden box invalidates acceptance.
    internal bool CheckVisible(Level active)
    {
        if (thread != Environment.CurrentManagedThreadId || !applied) return false;
        Accepted = false;
        try
        {
            Stage = "playable";
            if (!Current(active, false) || ProgramDirector.state != ProgramDirector.State.RunningGame ||
                Level.isGenerating || !Managers._Inst.game.InPlayableState) return false;
            var visible = Read(true);
            Stage = "compare";
            if (!visible.SequenceEqual(result) || !Current(active, false)) return false;
            Stage = "visible";
            return Accepted = true;
        }
        catch (Exception) { return false; }
    }
}
