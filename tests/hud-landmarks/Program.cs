using KingdomThreeIslands.Adapters;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

int checks = 0;
T At<T>(float x, T item) where T : Behaviour
{
    item.transform.position = new(x);
    Object.All.Add(item);
    return item;
}
void Expect(params (string Label, float X)[] expected)
{
    var points = CampaignLandmarks.Read(7);
    if (points.Length != expected.Length || expected.Except(points).Any())
        throw new Exception($"Case {checks + 1}, expected {string.Join(", ", expected)}, got {string.Join(", ", points)}");
    checks++;
}

var bush = At(-42, new BoarSpawnGroup());
var coins = At(-30, new Chest { currencyType = CurrencyType.Coins });
var gems = At(14, new Chest { currencyType = CurrencyType.Gems });
At(-20, new PayableBush());
Expect(("野猪灌木", -42), ("金币箱", -30), ("钻石箱", 14), ("浆果丛", -20));
coins._wasTriggered = gems._wasTriggered = true;
bush.spawnedBoar = At(-36, new Boar { _damageable = new() });
Expect(("野猪", -36), ("浆果丛", -20));
bush.spawnedBoar._damageable!._isDead_k__BackingField = true;
bush.spawnedBoar = null;
bush._spawnedBoar = true;
Expect(("浆果丛", -20));

Object.All.Clear();
foreach (var type in Enum.GetValues<CurrencyType>()) At((int)type, new Chest { currencyType = type });
At(10, new Chest { currencyType = (CurrencyType)77 });
Expect(("金币箱", 0), ("钻石箱", 1), ("王冠箱", 2), ("骷髅箱", 3),
    ("亡魂箱", 4), ("商品箱", 5), ("蜡烛箱", 6), ("彩蛋箱", 7), ("宝箱", 10));
foreach (var chest in Object.All.OfType<Chest>()) chest._wasTriggered = true;
Expect();

Object.All.Clear();
At(-10, new Portal { type = Portal.Type.Cliff });
At(90, new Portal { type = Portal.Type.Dock });
At(50, new Portal { type = Portal.Type.Regular });
At(36, new Portal { _state_k__BackingField = Portal.State.Destroyed });
var boat = At(73, new Boat());
At(70, new PayableBoat { _boat = boat });
var merchant = At(24, new MerchantSpawner());
Expect(("主洞", -10), ("码头门", 90), ("小门", 50), ("船只", 73), ("商人营地", 24));
boat._state_k__BackingField = Boat.State.Sailing;
merchant._hasSpawned = true;
At(5, new Merchant());
Expect(("主洞", -10), ("码头门", 90), ("小门", 50), ("商人", 5));

Object.All.Clear();
var griffins = At(-25, new SteedSpawn { steeds = [new() { steedType = SteedType.P1Griffin }, new() { steedType = SteedType.P2Griffin }] });
var mixed = At(-35, new SteedSpawn { steeds = [new() { steedType = SteedType.Bear }, new() { steedType = SteedType.Camel }] });
var hidden = At(5, new SteedSpawn { steeds = [new() { steedType = SteedType.Scarab }] });
At(11, new SteedSpawn { steeds = [null!, new() { steedType = SteedType.INVALID }] });
var rider = At(6, new Steed { steedType = SteedType.Cerberus });
var baker = At(10, new Hermit { _hermitType = Hermit.HermitType.Baker });
At(9, new Cabin { hermitType = Hermit.HermitType.Baker });
Expect(("狮鹫", -25), ("坐骑群", -35), ("圣甲虫", 5), ("地狱三头犬", 6), ("面包师", 10), ("面包师屋", 9));
griffins.isSpawning = mixed._clientsideHasSpawned = hidden.hideAfterSpawn = true;
hidden._spriteRenderer = new() { enabled = false };
baker._playerPassengerTo = rider._Rider_k__BackingField = new();
Expect(("面包师屋", 9));

Object.All.Clear();
var mountTypes = Enum.GetValues<SteedType>().Where(t => t is not (SteedType.INVALID or SteedType.Total)).ToArray();
foreach (var type in mountTypes) At((float)type, new Steed { steedType = type });
var mounts = CampaignLandmarks.Read(7);
if (mounts.Length != mountTypes.Length || mounts.Any(p => string.IsNullOrWhiteSpace(p.Label) || p.Label == "坐骑"))
    throw new Exception("Missing named mount");
checks++;

Object.All.Clear();
At(-40, new EraUpgradeBuilding { techAge = TechnologyAge.Stone });
var upgrade = At(55, new PayableUpgrade
{
    nextPrefab = new() { scene = new(0, false, false), Child = new EraUpgradeBuilding { techAge = TechnologyAge.Iron } }
});
At(-5, new Farmhouse { isStable = true });
At(0, new Farmhouse());
At(6, new Statue { deity = Statue.Deity.Javelin });
Expect(("采石场", -40), ("铁矿", 55), ("马厩", -5), ("标枪兵雕像", 6));
upgrade.nextPrefab!.scene = new(7);
Expect(("采石场", -40), ("马厩", -5), ("标枪兵雕像", 6));

Object.All.Clear();
string[] relics = ["雷神锤", "海拉战利品", "传送号角", "洛基法杖", "赫菲斯托斯锤", "赫尔墨斯杖", "阿耳忒弥斯弓", "美杜莎盾", "拉神法杖", "亡灵之书", "阿努比斯连枷", "孔苏权杖"];
foreach (var type in Enum.GetValues<ItemOfPower.ItemType>()) At((int)type, new ItemOfPowerReward { _rewardType = type });
Expect(relics.Select((r, i) => (r, (float)i + 1)).ToArray());
foreach (var relic in Object.All.OfType<ItemOfPowerReward>()) relic._collected = true;
var king = At(7, new UnlockNewRulerStatue { _rulerToUnlock_k__BackingField = MonarchType.Zangetsu });
var sphinx = At(8, new SphinxPuzzleController());
var thor = At(11, new ThorPuzzleController());
var loki = At(13, new LokiPuzzle());
Expect(("斩月", 7), ("狮身人面像", 8), ("雷神锤谜题", 11), ("洛基谜题", 13));
king._status_k__BackingField = UnlockNewRulerStatue.Status.Unlocked;
sphinx._hasGivenGemReward = true;
thor._State_k__BackingField = (int)ThorPuzzleController.ThorPuzzleState.HammerTaken;
loki.puzzleState = LokiPuzzle.PuzzleState.StaffPickedUp;
Expect();

Object.All.Clear();
// 每个生态用自己的组件组合。未加载其它战役的对象也必须能得到独立结果。
At(-12, new Steed { steedType = SteedType.Bear });
At(18, new Statue { deity = Statue.Deity.Archer });
Expect(("战熊", -12), ("弓箭手雕像", 18));
Object.All.Clear();
At(15, new Steed { steedType = SteedType.Bloodstained });
At(-19, new ChangeRulerShop());
At(31, new UnlockNewRulerStatue { _rulerToUnlock_k__BackingField = MonarchType.Gebel });
Expect(("魔马", 15), ("君主切换", -19), ("吉贝尔", 31));
Object.All.Clear();
At(3, new Steed { steedType = SteedType.P2Reindeer_Norselands });
At(10, new HeimdallPuzzleController());
At(12, new HelPuzzleController());
At(-20, new HeimdalPortal());
Expect(("北欧驯鹿", 3), ("号角谜题", 10), ("海拉祭坛", 12), ("号角传送门", -20));
Object.All.Clear();
At(-4, new Oracle());
At(-15, new HephaestusForge());
At(1, new HermesDock());
At(8, new MtOlympusStatue());
Expect(("神谕", -4), ("火神熔炉", -15), ("赫尔墨斯码头", 1), ("奥林匹斯神像", 8));
Object.All.Clear();
At(2, new DuatStone());
At(3, new DuatKeyPuzzleController());
At(8, new OsirisIsisAltar());
At(-20, new SobekAlter());
At(-27, new AnubisStatue());
At(41, new PillarOfTheDead());
Expect(("冥界石碑", 2), ("冥界之钥", 3), ("双神祭坛", 8), ("鳄神祭坛", -20), ("阿努比斯像", -27), ("亡灵之柱", 41));
Object.All.Clear();
var bull = At(-32, new BataBull { _damageable = new() });
At(33, new BataBull());
var pillar = At(41, new BataUnbuiltPillar());
At(41, new BataPillar());
At(-17, new ApeshCave());
Expect(("巴塔神牛", -32), ("巴塔石柱", 41), ("阿佩什洞穴", -17));
bull._damageable!._isDead_k__BackingField = true;
pillar.isActiveAndEnabled = false;
Expect(("巴塔石柱", 41), ("阿佩什洞穴", -17));

Object.All.Clear();
var puzzle = At(9, new CerberusPuzzleController());
var prisoner = At(18, new PersephoneCage { _questComplete = new() { activeInHierarchy = false } });
var crown = At(76, new PayableCrownStatue());
At(-22, new ChariotPuzzleController());
At(-52, new ArtemisCage());
At(1, new MtOlympusGates());
At(27, new TrojanHorse());
Expect(("三头犬谜题", 9), ("珀耳塞福涅牢笼", 18), ("王冠雕像", 76), ("战车谜题", -22),
    ("神鹿陷阱", -52), ("奥林匹斯之门", 1), ("特洛伊木马", 27));
puzzle._State_k__BackingField = (int)CerberusPuzzleController.CerberusPuzzleControllerState.CerberusSpawned;
prisoner._questComplete!.activeInHierarchy = true;
crown._isCrownPaid = true;
At(9, new Steed { steedType = SteedType.Cerberus });
Expect(("地狱三头犬", 9), ("战车谜题", -22), ("神鹿陷阱", -52), ("奥林匹斯之门", 1), ("特洛伊木马", 27));

Object.All.Clear();
At(-11, new CitizenHousePayable());
At(-9, new GreedGemTrader());
At(3, new GreedBuybackTrader());
var storage = At(1, new PayableGemChest());
var timer = At(-5, new TimeStatue { status = TimeStatue.Status.Activated });
var trapped = At(19, new DogSpawn());
Expect(("招募屋", -11), ("钻石商人", -9), ("赎回商人", 3), ("钻石寄存", 1), ("时间雕像", -5), ("被困小狗", 19));
timer.status = TimeStatue.Status.Destroyed;
storage.disableGemStorage = trapped._clientDogFreed = true;
Expect(("招募屋", -11), ("钻石商人", -9), ("赎回商人", 3));
trapped._clientDogFreed = false;
trapped.trappedDog._renderer!.enabled = false;
Expect(("招募屋", -11), ("钻石商人", -9), ("赎回商人", 3));
Object.All.Clear();
var castle = At(0, new Castle());
At(2, new Campfire { gameObject = castle.gameObject });
At(0, new Castle());
At(0, new Oracle());
At(1, new Lighthouse { gameObject = new() { Id = 0 } });
At(3, new Lighthouse { gameObject = new() { scene = new(8) } });
At(4, new BeggarCamp { isActiveAndEnabled = false });
At(5, new Shipyard { gameObject = new() { activeInHierarchy = false } });
At(float.NaN, new DuatStone());
At(float.PositiveInfinity, new AnubisStatue());
Expect(("主城", 0), ("神谕", 0));
Object.Scan = t => { if (t == typeof(Oracle)) throw new InvalidOperationException(); };
Expect(("主城", 0));
Object.Scan = t => { if (t == typeof(Oracle)) SceneManager.Active = new(8); };
Expect();
Object.Scan = null;
Expect();
SceneManager.Active = new(7, false);
Expect();
SceneManager.Active = new(7);
Level._isGenerating_k__BackingField = true;
Expect();
Level._isGenerating_k__BackingField = false;
Expect(("主城", 0), ("神谕", 0));
Console.WriteLine($"PASS: {checks} landmark checks across campaign objects, DLC, transitions and stale markers");
