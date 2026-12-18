using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using Relic = ItemOfPower.ItemType;
using Sage = Hermit.HermitType;

namespace KingdomThreeIslands.Adapters;

// 所有战役共用。只把当次现场观察到的标签和世界坐标交给 HUD，不缓存原生对象。
internal static class CampaignLandmarks
{
    internal static (string Label, float X)[] Read(int sceneHandle)
    {
        bool Current()
        {
            var scene = SceneManager.GetActiveScene();
            return sceneHandle != 0 && scene.handle == sceneHandle && scene.IsValid() && scene.isLoaded &&
                !Level._isGenerating_k__BackingField;
        }

        var points = new List<(string Label, float X)>();
        var objects = new HashSet<int>();
        var markers = new HashSet<(string, float)>();
        bool Here(Behaviour item) => item != null && item.isActiveAndEnabled && item.gameObject.activeInHierarchy &&
            item.gameObject.scene.handle == sceneHandle;

        void Scan<T>(Func<T, string?> label) where T : Behaviour
        {
            try
            {
                foreach (var item in Object.FindObjectsByType<T>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    try
                    {
                        if (!Here(item) || label(item) is not { } text) continue;
                        var x = item.transform.position.x;
                        var id = item.gameObject.GetInstanceID();
                        if (id != 0 && float.IsFinite(x) && objects.Add(id) && markers.Add((text, x)))
                            points.Add((text, x));
                    }
                    catch (Exception) { /* 升级、开箱、换岛期间对象可能已销毁。 */ }
                }
            }
            catch (Exception) { /* 某个 DLC 的原生类型不可用时继续采集基础设施。 */ }
        }

        try
        {
            if (!Current()) return [];
            Scan<Portal>(p => p._state_k__BackingField == Portal.State.Destroyed ? null : p.type switch
            {
                Portal.Type.Cliff => "主洞", Portal.Type.Dock => "码头门", Portal.Type.Regular => "小门", _ => "传送门"
            });
            Scan<Boat>(b => b._state_k__BackingField == Boat.State.Sailing ? null : "船只");
            Scan<PayableBoat>(b => Here(b._boat) ? null : "船只");
            Scan<Shipyard>(_ => "船厂");
            Scan<Lighthouse>(_ => "灯塔");
            Scan<Castle>(_ => "主城");
            Scan<Campfire>(_ => "篝火");
            Scan<CitizenHousePayable>(_ => "招募屋");
            Scan<BeggarCamp>(_ => "难民营");
            Scan<Merchant>(_ => "商人");
            Scan<MerchantSpawner>(m => m._hasSpawned ? null : "商人营地");
            Scan<GreedBuybackTrader>(_ => "赎回商人");
            Scan<GreedGemTrader>(_ => "钻石商人");
            Scan<DogSpawn>(d => !d._clientDogFreed && Here(d.trappedDog) &&
                d.trappedDog._renderer != null && d.trappedDog._renderer.enabled ? "被困小狗" : null);
            Scan<Chest>(c => c._wasTriggered ? null : c.currencyType switch
            {
                CurrencyType.Coins => "金币箱", CurrencyType.Gems => "钻石箱",
                CurrencyType.Crown => "王冠箱", CurrencyType.Skulls => "骷髅箱",
                CurrencyType.Shades => "亡魂箱", CurrencyType.Merchandise => "商品箱",
                CurrencyType.Candle => "蜡烛箱", CurrencyType.Egg => "彩蛋箱", _ => "宝箱"
            });
            Scan<PayableGemChest>(c => c.disableGemStorage ? null : "钻石寄存");
            Scan<BoarSpawnGroup>(g => g._spawnedBoar || g.spawnedBoar != null ? null : "野猪灌木");
            Scan<Boar>(b => b._damageable != null && b._damageable._isDead_k__BackingField ? null : "野猪");
            Scan<PayableBush>(_ => "浆果丛");
            Scan<Farmhouse>(f => f.isStable ? "马厩" : null);
            Scan<EraUpgradeBuilding>(b => Technology(b.techAge));
            // 未建成的采石场、铁矿只有升级点。只用下一阶段的预制件辨认科技。
            Scan<PayableUpgrade>(u =>
            {
                var prefab = u.nextPrefab;
                if (prefab == null || prefab.scene.IsValid()) return null;
                var tech = prefab.GetComponentInChildren<EraUpgradeBuilding>(true);
                return tech == null ? null : Technology(tech.techAge);
            });
            Scan<Statue>(s => s.deity switch
            {
                Statue.Deity.Archer => "弓箭手雕像", Statue.Deity.Worker => "工匠雕像",
                Statue.Deity.Knight => "骑士雕像", Statue.Deity.Farmer => "农民雕像",
                Statue.Deity.Time => "时间雕像", Statue.Deity.Pike => "长矛兵雕像",
                Statue.Deity.Javelin => "标枪兵雕像", _ => "雕像"
            });
            Scan<TimeStatue>(s => s.status == TimeStatue.Status.Destroyed ? null : "时间雕像");
            Scan<Cabin>(c => HermitName(c.hermitType) + "屋");
            Scan<Hermit>(h => h._playerPassengerTo != null ? null : HermitName(h._hermitType));
            Scan<Steed>(s => s._Rider_k__BackingField == null ? Mount(s.steedType) : null);
            Scan<SteedSpawn>(s =>
            {
                if (s.isSpawning || s._clientsideHasSpawned ||
                    s.hideAfterSpawn && s._spriteRenderer != null && !s._spriteRenderer.enabled) return null;
                var steeds = s.steeds;
                if (steeds == null || steeds.Length == 0) return null;
                // 玩家 1 和玩家 2 可能各有一个同种坐骑的预制件。
                string? kind = null;
                foreach (var steed in steeds)
                {
                    if (steed == null || Mount(steed.steedType) is not { } name) continue;
                    if (kind != null && kind != name) return "坐骑群";
                    kind = name;
                }
                return kind;
            });
            Scan<UnlockNewRulerStatue>(s => s._status_k__BackingField == UnlockNewRulerStatue.Status.Unlocked
                ? null : s._rulerToUnlock_k__BackingField switch
                {
                    MonarchType.Miriam => "米莉娅姆", MonarchType.Gebel => "吉贝尔",
                    MonarchType.Alfred => "阿尔弗雷德", MonarchType.Zangetsu => "斩月", _ => "君主牢笼"
                });
            Scan<ChangeRulerShop>(_ => "君主切换");
            Scan<ChangeItemOfPowerShop>(_ => "神器切换");
            Scan<ItemOfPowerReward>(r => r._collected ? null : r._rewardType switch
            {
                Relic.ThorItem => "雷神锤", Relic.HeimdalItem => "传送号角",
                Relic.HelItem => "海拉战利品", Relic.LokiItem => "洛基法杖",
                Relic.HephaestusHammer => "赫菲斯托斯锤", Relic.HermesStaff => "赫尔墨斯杖",
                Relic.ArtemisBow => "阿耳忒弥斯弓", Relic.MedusaShield => "美杜莎盾",
                Relic.StaffOfRa => "拉神法杖", Relic.BookOfTheDead => "亡灵之书",
                Relic.FlailOfAnubus => "阿努比斯连枷", Relic.ScepterOfKhonsu => "孔苏权杖",
                Relic.None or Relic.Total => null, _ => "神器"
            });
            Scan<ThorPuzzleController>(p => p._State_k__BackingField == (int)ThorPuzzleController.ThorPuzzleState.HammerTaken ? null : "雷神锤谜题");
            Scan<HeimdallPuzzleController>(p => p._State_k__BackingField == (int)HeimdallPuzzleController.HeimdallPuzzleControllerState.HornPickedUp ? null : "号角谜题");
            Scan<HelPuzzleController>(p => p._State_k__BackingField == (int)HelPuzzleController.HelPuzzleState.ItemPickedUp ? null : "海拉祭坛");
            Scan<LokiPuzzle>(p => p.puzzleState == LokiPuzzle.PuzzleState.StaffPickedUp ? null : "洛基谜题");
            Scan<HeimdalPortal>(_ => "号角传送门");
            Scan<Oracle>(_ => "神谕");
            Scan<CerberusPuzzleController>(p => p._State_k__BackingField ==
                (int)CerberusPuzzleController.CerberusPuzzleControllerState.CerberusSpawned ? null : "三头犬谜题");
            Scan<ChariotPuzzleController>(_ => "战车谜题");
            Scan<ArtemisCage>(_ => "神鹿陷阱");
            Scan<PersephoneCage>(c => c._questComplete != null && c._questComplete.activeInHierarchy
                ? null : "珀耳塞福涅牢笼");
            Scan<HephaestusForge>(_ => "火神熔炉");
            Scan<HermesDock>(_ => "赫尔墨斯码头");
            Scan<TrojanHorse>(_ => "特洛伊木马");
            Scan<MtOlympusGates>(_ => "奥林匹斯之门");
            Scan<PayableCrownStatue>(s => s._isCrownPaid ? null : "王冠雕像");
            Scan<MtOlympusStatue>(_ => "奥林匹斯神像");
            Scan<DuatStone>(_ => "冥界石碑");
            Scan<DuatKeyPuzzleController>(_ => "冥界之钥");
            Scan<SphinxPuzzleController>(p => p._hasGivenGemReward ? null : "狮身人面像");
            Scan<OsirisIsisAltar>(_ => "双神祭坛");
            Scan<SobekAlter>(_ => "鳄神祭坛");
            Scan<AnubisStatue>(_ => "阿努比斯像");
            Scan<PillarOfTheDead>(_ => "亡灵之柱");
            Scan<BataBull>(b => b._damageable != null && !b._damageable._isDead_k__BackingField ? "巴塔神牛" : null);
            Scan<BataPillar>(_ => "巴塔石柱");
            Scan<BataUnbuiltPillar>(_ => "巴塔石柱");
            Scan<ApeshCave>(_ => "阿佩什洞穴");
            return Current() ? points.ToArray() : [];
        }
        catch (Exception) { return []; }
    }

    private static string? Technology(TechnologyAge age) => age switch
    {
        TechnologyAge.Stone => "采石场", TechnologyAge.Iron => "铁矿", _ => null
    };

    private static string HermitName(Sage type) => type switch
    {
        Sage.Horse => "马厩贤者", Sage.Horn => "号角贤者", Sage.Ballista => "弩车贤者",
        Sage.Baker => "面包师", Sage.Knight => "骑士贤者", Sage.Persephone => "珀耳塞福涅",
        Sage.Fire => "火贤者", Sage.Demolisher => "拆除贤者", _ => "贤者"
    };

    private static string? Mount(SteedType type) => type switch
    {
        SteedType.P1Default or SteedType.P2Default => "普通马",
        SteedType.P1Griffin or SteedType.P2Griffin => "狮鹫",
        SteedType.P1Warhorse or SteedType.P2Warhorse => "战马",
        SteedType.P1Wolf or SteedType.P2Wolf => "狼",
        SteedType.Stag or SteedType.P2Stag => "雄鹿",
        SteedType.Reindeer_Norselands or SteedType.P2Reindeer_Norselands => "北欧驯鹿",
        SteedType.Kelpie or SteedType.P2Kelpie => "水马",
        SteedType.Bear => "战熊", SteedType.Lizard => "火蜥蜴", SteedType.Reindeer => "驯鹿",
        SteedType.Spookyhorse => "幽灵马", SteedType.Unicorn => "独角兽", SteedType.HorseStamina => "耐力马",
        SteedType.HorseBurst => "爆发马", SteedType.HorseFast => "快马", SteedType.Trap => "甲虫",
        SteedType.Barrier => "魔像", SteedType.Bloodstained => "魔马", SteedType.Gullinbursti => "黄金野猪",
        SteedType.Sleipnir => "八足神马", SteedType.CatCart => "猫车", SteedType.DayNight => "昼夜马",
        SteedType.Hippocampus => "海马", SteedType.Cerberus => "地狱三头犬", SteedType.Spider => "蜘蛛",
        SteedType.TheChariotDay => "太阳战车", SteedType.TheChariotNight => "月亮战车",
        SteedType.Pegasus => "天马", SteedType.Donkey => "驴", SteedType.MolossianHound => "猎犬",
        SteedType.Chimera => "奇美拉", SteedType.RainbowPony => "彩虹小马", SteedType.Camel => "骆驼",
        SteedType.Crocodile => "鳄鱼", SteedType.LargeBlackCat => "巨型黑猫", SteedType.Scarab => "圣甲虫",
        SteedType.Scorpion => "巨蝎", SteedType.ChariotEgypt => "埃及战车", SteedType.SkeletonHorse => "骷髅马",
        SteedType.INVALID or SteedType.Total => null, _ => "坐骑"
    };
}
