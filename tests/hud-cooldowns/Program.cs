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
Time.timeSinceLevelLoad = 106;
Check(Read(p1).All(a => a.Equipped && a.Progress == 1 && a.Remaining == 0));
item._nextActivationTime = 118;
Check(Read(p1)[2] == new Slot("E", "雷锤", 12, 0, true));
Time.timeSinceLevelLoad = 100;
Check(Read(p1)[2].Progress == 0);
item._nextActivationTime = 106;
p2.Children.AddRange([q, host]);
p2._steed._Rider_k__BackingField = p2;
p2._steed.Children.Add(w);
Check(Blank().SequenceEqual(Read(p2)));
var other = new ItemBasedRulerAbility { _rider = p2._activeRider, _player_k__BackingField = p2,
    _itemOfPower = new ItemOfPower { itemType = Item.StaffOfRa, _player = p2 },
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
foreach (var type in Enum.GetValues<Item>())
{
    item.itemType = host._CurrentItemType_k__BackingField = type;
    Check(Read(p1)[2].Equipped == (type > Item.None && type < Item.Total));
}
host._CurrentItemType_k__BackingField = Item.ThorItem;
Check(!Read(p1)[2].Equipped);
item.itemType = Item.ThorItem;
item._itemCooldown = 0;
Check(Read(p1)[2].Progress == .75f);
item._itemCooldown = 12;
q.cooldown = float.NaN;
Check(!Read(p1)[0].Equipped && Read(p1)[1].Equipped);
q.cooldown = 8;
w._nextActivationTime = float.PositiveInfinity;
Check(!Read(p1)[1].Equipped);
w._nextActivationTime = 103;
Time.timeSinceLevelLoad = float.NaN;
Check(Blank().SequenceEqual(Read(p1)));
Time.timeSinceLevelLoad = 100;
p1.Children.Add(new ItemBasedRulerAbility { _player_k__BackingField = p1, _rider = p1._activeRider });
Check(!Read(p1)[2].Equipped);
p1.Children.RemoveAt(p1.Children.Count - 1);
Check(initial.SequenceEqual(Read(p1)));
p1._steed.During = () => throw new InvalidOperationException();
Check(Blank().SequenceEqual(Read(p1)));
p1._steed.During = () => p1._steed = new();
Check(Blank().SequenceEqual(Read(p1)));
Console.WriteLine($"PASS {checks} HUD cooldown checks, Q/W/E identity, split ownership, recast and transitions");
