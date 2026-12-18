using UnityEngine;
using Item = ItemOfPower.ItemType;
using ItemHost = Rulers.ItemBasedRulerAbility;

namespace KingdomThreeIslands.Adapters;

// RulerAbility timestamps reset on load. ItemOfPower and SteedAbility use Time.time.
// Keep no native references across samples, including dismounts and split-screen transitions.
internal static class CampaignCooldowns
{
    internal readonly record struct Slot(string Key, string Name, float Remaining, float Progress, bool Equipped);

    private static Slot Empty(string key) => new(key, "", 0, 0, false);

    private static Slot Sample(string key, string name, float total, float next, float now)
    {
        if (!float.IsFinite(total) || total < 0 || !float.IsFinite(next) ||
            !float.IsFinite(now) || now < 0) return Empty(key);
        float remaining = Math.Max(0, next - now);
        float progress = total > 0 ? Math.Clamp(1 - remaining / total, 0, 1) : remaining > 0 ? 0 : 1;
        return new(key, name, remaining, progress, true);
    }

    internal static Slot[] Read(Player p)
    {
        Slot q = Empty("Q"), w = Empty("W"), e = Empty("E");
        try
        {
            if (p == null || !p.isActiveAndEnabled) return [q, w, e];
            float levelTime = Time.timeSinceLevelLoad;
            float now = Time.time;
            int scene = p.gameObject.scene.handle;
            bool Live(Behaviour b) => b != null && b.isActiveAndEnabled && b.gameObject.scene.handle == scene;
            var rider = p._activeRider;
            var mount = p._steed;
            ItemHost? sampledHost = null;
            ItemOfPower? sampledItem = null;
            Item sampledType = Item.None;
            bool ItemBound(ItemHost host, ItemOfPower item, Item type) =>
                Live(host) && Live(rider) && Live(item) && host._player_k__BackingField == p &&
                host._rider == rider && host._itemOfPower == item && item._player == p &&
                host._CurrentItemType_k__BackingField == type && item.itemType == type;
            if (Live(rider))
            {
                RulerAbility? ruler = null;
                ItemHost? host = null;
                bool multipleQ = false, multipleE = false;
                // The five-island artifact host lives under Player. Official hosts can
                // also be under Rider, so deduplicate by native Unity object identity.
                foreach (var a in rider.GetComponentsInChildren<RulerAbility>(false)
                             .Concat(p.GetComponentsInChildren<RulerAbility>(false)))
                {
                    if (!Live(a) || a._player_k__BackingField != p) continue;
                    var h = a.TryCast<ItemHost>();
                    if (h != null)
                    {
                        if (h._rider != rider) continue;
                        multipleE |= host != null && host != h;
                        host = h;
                    }
                    else
                    {
                        multipleQ |= ruler != null && ruler != a;
                        ruler = a;
                    }
                }
                if (ruler != null && !multipleQ)
                {
                    var name = ruler.GetIl2CppType().Name switch
                    {
                        "MiriamRulerAbility" => "冰霜", "GebelRulerAbility" => "蝠群",
                        "ZangetsuRulerAbility" => "战吼", "AlfredRulerAbility" => "幻象",
                        _ => "君主"
                    };
                    q = Sample("Q", name, ruler.cooldown, ruler.nextActivationTime, levelTime);
                }
                if (host != null && !multipleE)
                {
                    var item = host._itemOfPower;
                    if (Live(item))
                    {
                        Item type = item.itemType;
                        if (ItemName(type) is string name && ItemBound(host, item, type))
                        {
                            // Every shipped item declares its own positive duration. The
                            // host's inherited ruler timer belongs to a different ability.
                            float total = item._itemCooldown, next = item._nextActivationTime;
                            if (total > 0 && next >= 0)
                            {
                                e = Sample("E", name, total, next, now);
                                sampledHost = host;
                                sampledItem = item;
                                sampledType = type;
                            }
                        }
                    }
                }
            }
            if (Live(mount) && mount._Rider_k__BackingField == p)
            {
                foreach (var a in mount.GetComponentsInChildren<SteedAbility>(false))
                {
                    if (!Live(a) || a._isAutomaticAbility || a._steed != mount || a._rider != null && a._rider != p)
                        continue;
                    var name = a.GetIl2CppType().Name switch
                    {
                        "PushAttackSteedAbility" => "扇翅", "SpitSteedAbility" => "喷火",
                        "ChargeAttackSteedAbility" => "冲锋", "ChargeFireSteedAbility" => "烈焰",
                        "RunningAttackSteedAbility" => "撞击", "SpeedBoostSteedAbility" => "疾驰",
                        "DropCoinsSteedAbility" => "产币", _ => "坐骑"
                    };
                    w = Sample("W", name, a._cooldown, a._nextActivationTime, now);
                    break;
                }
            }
            if (Live(p) && p._activeRider == rider && p._steed == mount)
            {
                if (e.Equipped && !ItemBound(sampledHost!, sampledItem!, sampledType)) e = Empty("E");
                return [q, w, e];
            }
        }
        catch (Exception) { /* A destroyed component invalidates only this player's sample. */ }
        return [Empty("Q"), Empty("W"), Empty("E")];
    }

    private static string? ItemName(Item item) => item switch
    {
        Item.ThorItem => "雷锤", Item.HeimdalItem => "号角", Item.HelItem => "海拉",
        Item.LokiItem => "洛基", Item.HephaestusHammer => "锻锤", Item.HermesStaff => "神杖",
        Item.ArtemisBow => "神弓", Item.MedusaShield => "蛇盾", Item.StaffOfRa => "日杖",
        Item.BookOfTheDead => "亡书", Item.FlailOfAnubus => "连枷", Item.ScepterOfKhonsu => "月杖",
        _ => null
    };
}
