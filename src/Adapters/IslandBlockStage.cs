using UnityEngine;
using B = KingdomThreeIslands.Campaigns.PlacementPlanner;

namespace KingdomThreeIslands.Adapters;

// Stage under an inactive, empty parent. Activation and persistence belong to the caller.
internal static class IslandBlockStage
{
    internal static Dictionary<string, GameObject> Create(Transform parent, int scene, B.Placement[] plan,
        IReadOnlyDictionary<string, GameObject> sources)
    {
        if (parent == null || parent.gameObject.activeSelf || parent.childCount != 0 ||
            !parent.gameObject.scene.isLoaded || parent.gameObject.scene.handle != scene || Level.isGenerating ||
            IslandSaveData.poppingObjectsToScene || IslandSaveData.isSavingGame) throw new InvalidOperationException();

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in plan)
        {
            var point = item.Point;
            if (!ids.Add(point.Id) || !float.IsFinite(item.Anchor) || !item.Bounds.Valid ||
                !sources.TryGetValue(point.Item.Key, out var source) || source == null || source.scene.IsValid())
                throw new InvalidDataException();
        }

        var result = new Dictionary<string, GameObject>(StringComparer.Ordinal);
        try
        {
            foreach (var item in plan)
            {
                var point = item.Point;
                var source = sources[point.Item.Key];
                var instance = UnityEngine.Object.Instantiate(source, parent, false);
                result.Add(point.Id, instance);
                if (instance.activeInHierarchy || instance.scene.handle != scene || instance.transform.parent != parent)
                    throw new InvalidOperationException();
                instance.transform.localPosition = new Vector3(item.Anchor, 0, 0);
                if (point.Item.Kind == "ruler")
                    instance.GetComponentsInChildren<UnlockNewRulerStatue>(true).Single().rulerToUnlock = PrimaryBlockReader.Monarch(point.Item.Id);
                var child = PrimaryBlockReader.Target(instance, point.Item.Id);
                if (child.gameObject.activeInHierarchy || child is Persistent p && p.path != PrimaryBlockReader.Resolve(source, point.Item.Id).path)
                    throw new InvalidDataException();
                if (point.Diamonds > 0) child.GetComponent<Chest>().currencyAmount = point.Diamonds;
                var actual = LevelBlockReader.ReadGeometry(instance, parent);
                if (actual == null || actual.LeftOffset != item.Bounds.Left || actual.Width != item.Bounds.Right - item.Bounds.Left)
                    throw new InvalidDataException();
            }
            return result;
        }
        catch
        {
            foreach (var block in result.Values)
                if (block != null) UnityEngine.Object.Destroy(block);
            throw;
        }
    }
}
