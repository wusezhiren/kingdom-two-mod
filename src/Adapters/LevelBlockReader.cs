using KingdomThreeIslands.Campaigns;
using UnityEngine;
using B = KingdomThreeIslands.Campaigns.PlacementPlanner;

namespace KingdomThreeIslands.Adapters;

// Trusted resource names only. Never invoke ComputeDimensions or change a prefab's unlock state.
internal static class LevelBlockReader
{
    private const string ThorBlock = "norselands/Puzzle Thor Norselands_Norselands_Blocks";
    private const string RaBlock = "egypt/quests/Staff_Of_Ra_Blocks_Egypt";

    internal static GameObject FirstIslandArtifact(bool hammer)
    {
        GameObject? block = null;
        if (ReadBlock(hammer ? ThorBlock : RaBlock, null, root => block = root) == null ||
            block == null || block.GetComponent<LevelBlock>() == null) throw new InvalidDataException();
        return block;
    }

    internal static void BindClassic(TemplateRegistry registry, Action<string>? trace = null,
        Action<string, GameObject>? onMeasured = null)
    {
        void BindResource(string kind, string key, string name) => registry.Register(kind, key,
            () => ReadBlock(name, trace, root => onMeasured?.Invoke(key, root)));
        BindResource("building", "core.camp", "BeggarCamp_Blocks");
        BindResource("building", "core.merchant", "Merchant_Blocks");
        BindResource("reward", "core.chest", "GemChest_Blocks");
        BindResource("tech", "core.stone", "Quarry_Blocks");
        BindResource("tech", "core.iron", "Mine_Blocks");
        BindResource("statue", "core.archer", "Statue Archer_Blocks");
        BindResource("statue", "core.builder", "Statue Worker_Blocks");
        BindResource("statue", "core.farmer", "Statue Farmer_Blocks");
        BindResource("statue", "core.knight", "Statue Knight_Blocks");
        BindResource("hermit", "core.stable", "HermitHouseHorsekeeper_Blocks");
        BindResource("hermit", "core.ballista", "HermitHouseBallista_Blocks");
        BindResource("hermit", "core.baker", "HermitHouseBaker_Blocks");
        BindResource("hermit", "core.knight-hermit", "HermitHouseKnight_Blocks");
        BindResource("hermit", "core.horn", "HermitHouseHorn_Blocks");
        BindResource("mount", "P1Griffin", "Steed Griffin_Blocks");
        BindResource("mount", "Lizard", "Steed Swamp_Blocks");
        BindResource("portal", "core.portal", "Portal_Blocks");
    }

    // The caller is responsible for checking pack availability before registering its readers.
    internal static void BindRulers(TemplateRegistry registry, Action<string, GameObject> onMeasured)
    {
        foreach (var id in new[] { "extras.gebel", "extras.alfred", "extras.zangetsu" })
            registry.Register("ruler", id, () => ReadBlock("UnlockNewRulerStatue_Blocks", null, root => onMeasured(id, root)));
    }

    internal static void BindNorse(TemplateRegistry registry, Action<string, GameObject> onMeasured)
    {
        void Steed(string key, string name) => registry.Register("mount", key, () =>
            ReadBlock($"norselands/Steed {name}_Norselands_Blocks", null, root => onMeasured(key, root)));
        Steed("CatCart", "Freya");
        Steed("DayNight", "Hrimfaxe");
        Steed("Sleipnir", "Sleipnir");
        Artifact(registry, onMeasured, "extras.thor", ThorBlock);
        Artifact(registry, onMeasured, "extras.heimdall", "norselands/PuzzleHeimdallNorselands_Norselands_Blocks");
        Artifact(registry, onMeasured, "extras.hel", "norselands/Puzzle Hel Norselands_Norselands_Blocks");
        Interactive(registry, onMeasured, "building", "extras.potion-house", "norselands/ShopBerserker_Norselands");
    }

    internal static void BindGreek(TemplateRegistry registry, Action<string, GameObject> onMeasured)
    {
        registry.Register("mount", "Cerberus", () => ReadBlock("greece/Steed_Cerberus_Greece_Blocks", null,
            root => onMeasured("Cerberus", root)));
        registry.Register("hermit", "extras.fire", () => ReadBlock("greece/HermitHouseFire_Blocks_Greece", null,
            root => onMeasured("extras.fire", root)));
        Artifact(registry, onMeasured, "extras.hephaestus", "greece/quests/Hepaestus_Hammer_Blocks_Greece");
    }

    internal static void BindEgyptian(TemplateRegistry registry, Action<string, GameObject> onMeasured)
    {
        Artifact(registry, onMeasured, "extras.ra", RaBlock);
        Artifact(registry, onMeasured, "extras.anubis", "egypt/quests/Falil_Of_Anubis_Blocks_Egypt");
    }

    private static void Interactive(TemplateRegistry registry, Action<string, GameObject> onMeasured,
        string kind, string key, string name) => registry.Register(kind, key, () =>
    {
        var root = Resources.Load<GameObject>("Prefabs/Buildings and Interactive/" + name);
        if (root == null || root.scene.IsValid()) return null;
        var shape = ReadGeometry(root, root.transform);
        if (shape != null) onMeasured(key, root);
        return shape;
    });

    private static void Artifact(TemplateRegistry registry, Action<string, GameObject> onMeasured, string id, string name) =>
        registry.Register("artifact", id, () => ReadBlock(name, null, root => onMeasured(id, root)));

    private static B.Pending? ReadBlock(string name, Action<string>? trace, Action<GameObject> onMeasured)
    {
        var root = Resources.Load<GameObject>("Prefabs/BlockPrefabs/" + name);
        if (root == null || root.scene.IsValid())
        {
            trace?.Invoke($"{name} source=unavailable");
            return null;
        }
        var block = root.GetComponent<LevelBlock>();
        var native = Measure(block);
        var shape = native ?? ReadGeometry(root, root.transform);
        trace?.Invoke($"{name} source={(native != null ? "LevelBlock" : shape == null ? "empty" : "geometry")} block={block != null}");
        if (shape != null) onMeasured(root);
        return shape;
    }

    internal static void Bind(TemplateRegistry registry, string kind, string key, LevelBlock template) =>
        registry.Register(kind, key, () => Measure(template));

    private static B.Pending? Measure(LevelBlock block)
    {
        if (block == null || block.gameObject.scene.IsValid() || !block._dimensionsComputed) return null;
        var left = block._left;
        var right = block._right;
        var width = block._width;
        if (!float.IsFinite(left) || !float.IsFinite(right) || right <= left || width <= 0) return null;
        return new B.Pending(left, MathF.Max(width, right - left));
    }

    // e132dac ComputeFallbackDimensions, without mutating the prefab or guessing an empty size.
    // Inactive prefabs have no reliable world Renderer.bounds. Project local corners instead.
    internal static B.Pending? ReadGeometry(GameObject root, Transform origin)
    {
        float left = float.PositiveInfinity, right = float.NegativeInfinity;
        void Include(Transform source, Vector3 min, Vector3 max)
        {
            for (int corner = 0; corner < 8; corner++)
            {
                var point = new Vector3((corner & 1) == 0 ? min.x : max.x,
                    (corner & 2) == 0 ? min.y : max.y, (corner & 4) == 0 ? min.z : max.z);
                float x = origin.InverseTransformPoint(source.TransformPoint(point)).x;
                left = MathF.Min(left, x);
                right = MathF.Max(right, x);
            }
        }
        foreach (var renderer in root.GetComponentsInChildren<SpriteRenderer>(true))
        {
            if (renderer == null || renderer.sprite == null) continue;
            // Build 27444405: quest completion flashes a full-screen pixel (0.125 x 10000).
            // Other inactive geometry still counts, including the reward stand itself.
            if (!renderer.gameObject.activeSelf && renderer.name == "End_Game_Statue_WhiteOut_Widescreen" &&
                renderer.sprite.name == "pixel" && renderer.GetComponentInParent<ItemOfPowerReward>(true) != null) continue;
            var bounds = renderer.sprite.bounds;
            var lo = bounds.min;
            var hi = bounds.max;
            if (renderer.flipX) (lo.x, hi.x) = (-hi.x, -lo.x);
            if (renderer.flipY) (lo.y, hi.y) = (-hi.y, -lo.y);
            Include(renderer.transform, lo, hi);
        }
        foreach (var box in root.GetComponentsInChildren<BoxCollider2D>(true))
        {
            if (box == null || box.isTrigger) continue;
            var half = box.size * 0.5f;
            Include(box.transform, box.offset - half, box.offset + half);
        }
        return float.IsFinite(left) && float.IsFinite(right - left) && right > left ? new B.Pending(left, right - left) : null;
    }
}
