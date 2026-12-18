using Rulers;
using UnityEngine;
using Item = ItemOfPower.ItemType;
using static KingdomThreeIslands.Adapters.CampaignCooldowns;

int checks = 0;
void Check(bool ok)
{
    if (!ok) throw new InvalidOperationException($"Failed check {checks + 1}");
    checks++;
}
var p1 = new Player();
var p2 = new Player();
Slot[] Blank() => Read(new Player());
Check(Blank().Select(a => a.Key).SequenceEqual(new[] { "Q", "W", "E" }));
Check(Blank().All(a => !a.Equipped && a.Remaining == 0 && a.Progress == 0));
var q = new MiriamRulerAbility { _player_k__BackingField = p1, cooldown = 8, nextActivationTime = 102 };
p1._activeRider.Children.Add(q);
var w = new PushAttackSteedAbility { _rider = p1, _steed = p1._steed, _cooldown = 4, _nextActivationTime = 103 };
p1._steed._Rider_k__BackingField = p1;
p1._steed.Children.Add(new SteedAbility { _isAutomaticAbility = true, _rider = p1, _steed = p1._steed });
p1._steed.Children.Add(w);
var item = new ItemOfPower { itemType = Item.ThorItem, _itemCooldown = 12, _nextActivationTime = 106, _player = p1 };
var host = new ItemBasedRulerAbility { _rider = p1._activeRider, _player_k__BackingField = p1,
    _itemOfPower = item, _CurrentItemType_k__BackingField = item.itemType, cooldown = 24, nextActivationTime = 300 };
p1.Children.AddRange([q, host]);
var initial = Read(p1);
Check(initial[0] == new Slot("Q", "冰霜", 2, .75f, true));
Check(initial[1] == new Slot("W", "扇翅", 3, .25f, true));
Check(initial[2] == new Slot("E", "雷锤", 6, .5f, true));
p1._activeRider.Children.Add(host);
Check(initial.SequenceEqual(Read(p1)));
Time.time = Time.timeSinceLevelLoad = 106;
Check(Read(p1).All(a => a.Equipped && a.Progress == 1 && a.Remaining == 0));
item._nextActivationTime = 118;
Check(Read(p1)[2] == new Slot("E", "雷锤", 12, 0, true));
Time.time = Time.timeSinceLevelLoad = 100;
Check(Read(p1)[2].Progress == 0);
item._nextActivationTime = 106;
p2.Children.AddRange([q, host]);
p2._steed._Rider_k__BackingField = p2;
p2._steed.Children.Add(w);
Check(Blank().SequenceEqual(Read(p2)));
var other = new ItemBasedRulerAbility { _rider = p2._activeRider, _player_k__BackingField = p2,
    _itemOfPower = new ItemOfPower { itemType = Item.StaffOfRa, _player = p2, _itemCooldown = 20 },
    _CurrentItemType_k__BackingField = Item.StaffOfRa };
p2._activeRider.Children.Add(other);
Check(Read(p2)[2] == new Slot("E", "日杖", 0, 1, true));
Check(initial.SequenceEqual(Read(p1)));
q.isActiveAndEnabled = false;
Check(!Read(p1)[0].Equipped && Read(p1)[2].Equipped);
q.isActiveAndEnabled = true;
q.gameObject.scene = new(22);
Check(!Read(p1)[0].Equipped);
q.gameObject.scene = new(11);
w._rider = p2;
Check(!Read(p1)[1].Equipped);
w._rider = null;
Check(Read(p1)[1] == initial[1]);
p1._steed._Rider_k__BackingField = p2;
Check(!Read(p1)[1].Equipped);
p1._steed._Rider_k__BackingField = p1;
item._player = p2;
Check(!Read(p1)[2].Equipped);
item._player = p1;
host._rider = p2._activeRider;
Check(!Read(p1)[2].Equipped);
host._rider = p1._activeRider;
host._itemOfPower = null!;
Check(!Read(p1)[2].Equipped);
host._itemOfPower = item;
// Real DLC inventory. Different Egypt items intentionally reuse Norse and
// Greek scripts, so changing the enum must change the displayed label.
var items = new (Item Type, string Name, float Duration)[]
{
    (Item.ThorItem, "雷锤", 20), (Item.HelItem, "海拉", 35),
    (Item.HeimdalItem, "号角", 1), (Item.LokiItem, "洛基", 1),
    (Item.HephaestusHammer, "锻锤", 60), (Item.HermesStaff, "神杖", 30),
    (Item.ArtemisBow, "神弓", 20), (Item.MedusaShield, "蛇盾", 5),
    (Item.StaffOfRa, "日杖", 20), (Item.BookOfTheDead, "亡书", 25),
    (Item.FlailOfAnubus, "连枷", 60), (Item.ScepterOfKhonsu, "月杖", 1)
};
Check(Enum.GetValues<Item>().Where(type => type != Item.None && type != Item.Total).SequenceEqual(items.Select(a => a.Type)));
foreach (var a in items)
foreach (var b in items)
{
    // The island loaded 1.5 s ago, but the session has already run for 100 s.
    Time.timeSinceLevelLoad = 1.5f;
    q.nextActivationTime = 3.5f;
    Check(Read(p1)[0] == initial[0] && Read(p1)[1] == initial[1]);
    item.itemType = host._CurrentItemType_k__BackingField = a.Type;
    item._itemCooldown = a.Duration;
    item._nextActivationTime = 100 + a.Duration / 2;
    other._itemOfPower.itemType = other._CurrentItemType_k__BackingField = b.Type;
    other._itemOfPower._itemCooldown = b.Duration;
    other._itemOfPower._nextActivationTime = 100 + b.Duration / 4;
    Check(Read(p1)[2] == new Slot("E", a.Name, a.Duration / 2, .5f, true));
    Check(Read(p2)[2] == new Slot("E", b.Name, b.Duration / 4, .75f, true));
    Time.time = item._nextActivationTime;
    Check(Read(p1)[2] == new Slot("E", a.Name, 0, 1, true));
    item._nextActivationTime = Time.time + a.Duration;
    Check(Read(p1)[2] == new Slot("E", a.Name, a.Duration, 0, true));
    float secondRemaining = Math.Max(0, b.Duration / 4 - a.Duration / 2);
    Check(Read(p2)[2] == new Slot("E", b.Name, secondRemaining, 1 - secondRemaining / b.Duration, true));
    Time.time = 100;
}
Time.timeSinceLevelLoad = 100;
q.nextActivationTime = 102;
foreach (var unknown in new[] { Item.None, Item.Total, (Item)(-1), (Item)55 })
{
    item.itemType = host._CurrentItemType_k__BackingField = unknown;
    Check(!Read(p1)[2].Equipped && Read(p2)[2].Equipped);
}
host._CurrentItemType_k__BackingField = Item.ThorItem;
Check(!Read(p1)[2].Equipped);
item.itemType = Item.ThorItem;
item._nextActivationTime = 106;
foreach (var invalidDuration in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
{
    item._itemCooldown = invalidDuration;
    Check(!Read(p1)[2].Equipped && Read(p2)[2].Equipped);
}
item._itemCooldown = 12;
foreach (var invalidDeadline in new[] { -1f, float.NaN, float.PositiveInfinity })
{
    item._nextActivationTime = invalidDeadline;
    Check(!Read(p1)[2].Equipped && Read(p2)[2].Equipped);
}
item._nextActivationTime = 106;
item.gameObject.scene = new(22);
Check(!Read(p1)[2].Equipped && Read(p2)[2].Equipped);
item.gameObject.scene = new(11);
p1._steed.During = () => host._itemOfPower = other._itemOfPower;
Check(Read(p1).Select(a => a.Equipped).SequenceEqual([true, true, false]) && Read(p2)[2].Equipped);
host._itemOfPower = item;
p1._steed.During = null;
q.cooldown = float.NaN;
Check(!Read(p1)[0].Equipped && Read(p1)[1].Equipped);
q.cooldown = 8;
w._nextActivationTime = float.PositiveInfinity;
Check(!Read(p1)[1].Equipped);
w._nextActivationTime = 103;
Time.timeSinceLevelLoad = float.NaN;
Check(!Read(p1)[0].Equipped && Read(p1)[1] == initial[1] && Read(p1)[2] == initial[2]);
Time.timeSinceLevelLoad = 100;
Time.time = float.PositiveInfinity;
Check(Read(p1)[0] == initial[0] && !Read(p1)[1].Equipped && !Read(p1)[2].Equipped);
Time.time = 100;
p1.Children.Add(new ItemBasedRulerAbility { _player_k__BackingField = p1, _rider = p1._activeRider });
Check(!Read(p1)[2].Equipped);
p1.Children.RemoveAt(p1.Children.Count - 1);
Check(initial.SequenceEqual(Read(p1)));
p1._steed.During = () => throw new InvalidOperationException();
Check(Blank().SequenceEqual(Read(p1)));
p1._steed.During = () => p1._steed = new();
Check(Blank().SequenceEqual(Read(p1)));
Console.WriteLine($"PASS {checks} HUD cooldown checks, Q/W/E identity, split ownership, recast and transitions");
