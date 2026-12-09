using ItemType = ItemOfPower.ItemType;

namespace KingdomThreeIslands.Models;

/// <summary>记录经典战役的神器解锁和装备状态。</summary>
public sealed class ArtifactRosterModel
{
    public const string ClassicAbilityHostName = "ClassicArtifactAbilityHost";

    /// <summary>游戏内全部神器，测试岛默认全部解锁。</summary>
    public static readonly ItemType[] AllArtifacts =
    {
        ItemType.ThorItem, ItemType.HelItem, ItemType.HeimdalItem, ItemType.LokiItem,
        ItemType.HephaestusHammer, ItemType.HermesStaff, ItemType.ArtemisBow, ItemType.MedusaShield,
        ItemType.StaffOfRa, ItemType.BookOfTheDead, ItemType.FlailOfAnubus, ItemType.ScepterOfKhonsu
    };

    private static readonly ItemType[] IslandArtifacts =
    {
        ItemType.ThorItem, ItemType.HeimdalItem, ItemType.HelItem
    };

    private readonly HashSet<ItemType> _unlockedItems = new();

    public IReadOnlySet<ItemType> UnlockedItems => _unlockedItems;
    public ItemType ActiveItem { get; private set; } = ItemType.None;

    public static ItemType GetClassicIslandArtifact(int islandNumber) =>
        islandNumber >= 1 && islandNumber <= IslandArtifacts.Length
            ? IslandArtifacts[islandNumber - 1]
            : ItemType.None;

    public void MarkUnlocked(ItemType item)
    {
        if (Array.IndexOf(AllArtifacts, item) >= 0) _unlockedItems.Add(item);
    }

    public void SetActive(ItemType item)
    {
        if (item == ItemType.None || Array.IndexOf(AllArtifacts, item) >= 0) ActiveItem = item;
    }

    public bool HasUnlocked(ItemType item) => _unlockedItems.Contains(item);

    public void Reset()
    {
        _unlockedItems.Clear();
        ActiveItem = ItemType.None;
    }

    public static string ResolveDisplayName(ItemType item) => item switch
    {
        ItemType.None => "无",
        ItemType.ThorItem => "雷锤",
        ItemType.HeimdalItem => "号角",
        ItemType.HelItem => "海拉",
        ItemType.LokiItem => "洛基",
        ItemType.HephaestusHammer => "锻锤",
        ItemType.HermesStaff => "神杖",
        ItemType.ArtemisBow => "神弓",
        ItemType.MedusaShield => "蛇盾",
        ItemType.StaffOfRa => "日杖",
        ItemType.BookOfTheDead => "亡书",
        ItemType.FlailOfAnubus => "连枷",
        ItemType.ScepterOfKhonsu => "月杖",
        _ => "神器"
    };
}
