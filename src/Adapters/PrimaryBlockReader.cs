using UnityEngine;

namespace KingdomThreeIslands.Adapters;

// Resolve only from the caller's measured block, never from a saved path or a global object scan.
internal static class PrimaryBlockReader
{
    internal static MonarchType Monarch(string item) => item switch {
        "extras.gebel" => MonarchType.Gebel,
        "extras.alfred" => MonarchType.Alfred,
        "extras.zangetsu" => MonarchType.Zangetsu,
        _ => throw new InvalidDataException()
    };

    // A puzzle may have multiple persistents. Its interaction target is not a save identity.
    internal static Component Target(GameObject block, string item)
    {
        if (block == null) throw new InvalidDataException();
        switch (item)
        {
            case "extras.gebel": case "extras.alfred": case "extras.zangetsu":
                var statue = block.GetComponentsInChildren<UnlockNewRulerStatue>(true).Single();
                return statue.rulerToUnlock == Monarch(item) ? statue : throw new InvalidDataException();
            case "extras.potion-house":
                var shop = block.GetComponentsInChildren<PayableShop>(true).Single();
                return shop.itemPrefab != null && shop.itemPrefab.name == "ToolBerserker" ? shop : throw new InvalidDataException();
            case "extras.thor": return block.GetComponentsInChildren<ThorPuzzleHammer>(true).Single();
            case "extras.heimdall": return block.GetComponentsInChildren<HeimdallPuzzleHorn>(true).Single();
            case "extras.hel": return block.GetComponentsInChildren<HelPuzzleController>(true).Single();
            case "extras.ra": return Reward(block, ItemOfPower.ItemType.StaffOfRa);
            case "extras.hephaestus":
                var cargo = block.GetComponentsInChildren<PlayerCargo>(true).Single();
                var trigger = block.GetComponentsInChildren<QuestTransitionTrigger>(true).Single();
                return trigger._quest == QuestType.Hephaestus &&
                    trigger._trigger == QuestTransitionTrigger.QuestTransitionTriggerType.PlayerCargoPickedUp &&
                    trigger._playerCargo == cargo && trigger.GetComponent<PlayerCargo>() == cargo ? cargo : throw new InvalidDataException();
            case "extras.anubis": return Reward(block, ItemOfPower.ItemType.FlailOfAnubus);
            default: return Resolve(block, item);
        }
    }

    private static ItemOfPowerReward Reward(GameObject block, ItemOfPower.ItemType expected) =>
        block.GetComponentsInChildren<ItemOfPowerReward>(true).Single(r => r._rewardType == expected);

    internal static Persistent Resolve(GameObject block, string item)
    {
        if (block == null || block.GetComponent<LevelBlock>() == null || block.GetComponent<Persistent>() != null)
            throw new InvalidDataException();
        Component component = item switch {
            "core.camp" => block.GetComponentsInChildren<BeggarCamp>(true).Single(),
            "core.merchant" => block.GetComponentsInChildren<MerchantSpawner>(true).Single(),
            "core.chest" => block.GetComponentsInChildren<Chest>(true).Single(),
            "core.stone" => Technology(block, LevelBlockGroup.Quarry, TechnologyAge.Stone),
            "core.iron" => Technology(block, LevelBlockGroup.Mine, TechnologyAge.Iron),
            "core.archer" => Altar(block, Statue.Deity.Archer),
            "core.builder" => Altar(block, Statue.Deity.Worker),
            "core.farmer" => Altar(block, Statue.Deity.Farmer),
            "core.knight" => Altar(block, Statue.Deity.Knight),
            "core.stable" => House(block, Hermit.HermitType.Horse),
            "core.ballista" => House(block, Hermit.HermitType.Ballista),
            "core.baker" => House(block, Hermit.HermitType.Baker),
            "core.knight-hermit" => House(block, Hermit.HermitType.Knight),
            "core.horn" => House(block, Hermit.HermitType.Horn),
            "extras.fire" => House(block, Hermit.HermitType.Fire),
            "core.griffin" => Mount(block, SteedType.P1Griffin),
            "core.lizard" => Mount(block, SteedType.Lizard),
            "extras.cat-cart" => Mount(block, SteedType.CatCart),
            "extras.day-night" => Mount(block, SteedType.DayNight),
            "extras.sleipnir" => Mount(block, SteedType.Sleipnir),
            "extras.cerberus" => Mount(block, SteedType.Cerberus),
            "core.portal" => block.GetComponentsInChildren<Portal>(true).Single() is { type: Portal.Type.Regular } gate
                ? gate : throw new InvalidDataException(),
            _ => throw new InvalidDataException()
        };
        var child = component.GetComponents<Persistent>().Single();
        if (child == null || child.transform == block.transform || !child.transform.IsChildOf(block.transform) ||
            child.mode != PersistMode.CreateObject || !child.persistObject || string.IsNullOrWhiteSpace(child.path) ||
            child.cachedPersistentParent != null || component is Chest chest && chest.currencyType != CurrencyType.Gems)
            throw new InvalidDataException();
        for (var node = child.transform.parent; node != block.transform; node = node.parent)
            if (node == null || node.GetComponent<Persistent>() != null) throw new InvalidDataException();
        return child;
    }

    private static PayableUpgrade Technology(GameObject block, LevelBlockGroup group, TechnologyAge age)
    {
        // The completed building has the era marker. New visits must place its undeveloped payable.
        var site = block.GetComponentsInChildren<PayableUpgrade>(true).Single();
        var built = site.nextPrefab;
        if (block.GetComponent<LevelBlock>().groupOne != group || built == null || built.scene.IsValid() ||
            built.GetComponentsInChildren<EraUpgradeBuilding>(true).Single().techAge != age) throw new InvalidDataException();
        return site;
    }

    private static Statue Altar(GameObject block, Statue.Deity deity)
    {
        var site = block.GetComponentsInChildren<Statue>(true).Single();
        return site.deity == deity ? site : throw new InvalidDataException();
    }

    private static Cabin House(GameObject block, Hermit.HermitType kind)
    {
        var site = block.GetComponentsInChildren<Cabin>(true).Single();
        return site.hermitType == kind ? site : throw new InvalidDataException();
    }

    private static SteedSpawn Mount(GameObject block, SteedType kind)
    {
        var site = block.GetComponentsInChildren<SteedSpawn>(true).Single();
        return site.steeds.Single().steedType == kind ? site : throw new InvalidDataException();
    }

    internal static float Offset(GameObject block, Persistent child)
    {
        // Avoid losing fractional offsets when the level root is translated or scaled.
        var node = child.transform;
        var position = Vector3.zero;
        while (node != block.transform)
        {
            if (node == null) throw new InvalidDataException();
            position = node.localPosition + node.localRotation * Vector3.Scale(node.localScale, position);
            node = node.parent;
        }
        var local = position.x;
        if (!float.IsFinite(local)) throw new InvalidDataException();
        return local;
    }
}
