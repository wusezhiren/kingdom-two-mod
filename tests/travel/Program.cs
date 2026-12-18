using KingdomThreeIslands.Adapters;
using Layout = KingdomThreeIslands.Models.FiveIslandLayout;
using Identity = KingdomThreeIslands.Models.FiveIslandResumeIdentity.Identity;
using Native = KingdomThreeIslands.Models.FiveIslandNativeProgress;
using Site = KingdomThreeIslands.Models.FiveIslandLayout.Site;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;

int checks = 0;
void Require(bool success, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
{
    if (!success) throw new InvalidDataException($"Check {checks + 1} failed at line {line}");
    checks++;
}

var owner = new V.Context(V.ModeId, Guid.NewGuid(), 1, 43, "normal-test");
var id = new Identity(owner, 2, 0, "detached", 0, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
var start = V.Start(owner, 1, new(V.Technology.Wood, owner.CursedBaseline));
bool verified = true;
GlobalSaveData data = null!;
CampaignSaveData row = null!;
Game game = null!;
FiveIslandTravel travel = null!;
void Reset()
{
    data = GlobalSaveData._loaded = new();
    row = data.campaigns[0];
    Managers._Inst = new();
    game = Managers._Inst.game;
    ProgramDirector.state = ProgramDirector.State.RunningGame;
    CampaignSaveData.newReignForIslandPostLoss = false;
    CampaignProgressAdapter.ApplyProgress(row, id, start);
    verified = true;
    travel = new(id, start, () => verified);
}
MapTimelineMenu Menu(int n) => new() { focusedLand = n - 1, targetFocusedLand = n - 1, landResult = n - 1 };
void CheckMenu()
{
    CampaignProgressAdapter.CheckMenu(row, travel.Current);
    var place = new Native.Location(1, 0, 0, 2, row.currentLand, 5);
    var restored = Native.Restore(place, id, row.customChallengeSettingsString, travel.Digest);
    Require(restored != null && restored.Current == travel.Current.Current &&
        restored.Capture().Islands.SequenceEqual(travel.Current.Capture().Islands) &&
        restored.Capture().Progress == travel.Current.Capture().Progress);
    Require(data.campaigns.Skip(1).All(r => r.customChallengeSettingsString == "" && r.visitedIslands.Count == 0));
}
void Select(int n, bool boatFirst = false)
{
    var menu = Menu(n);
    var before = travel.Current;
    if (boatFirst) Require(travel.Sailing(game, SailAwayGroup.Boats));
    Require(travel.CanConfirm(menu));
    menu.CurrentState = MapTimelineMenu.State.Closing;
    Require(travel.ObserveSelection(menu));
    if (!boatFirst) Require(travel.Sailing(game, SailAwayGroup.Boats));
    Require(travel.Depart(game, n - 1));
    Require(travel.Preview?.Current == n && travel.Current == before && travel.Pending);
}
Level Move(int n)
{
    var old = row._islands[game.currentLand];
    old.lastPlayedTimeDays = row.playTimeDays += 0.25;
    old.isNew = false;
    old.savedWithRevisions = [35];
    if (old.objects.Count == 0) old.objects.Add(new());
    row.playTimeDays += 0.75;
    game.currentLand = row.currentLand = n - 1;
    row.currentReign.currentLand = n - 1;
    while (row._islands.Count < n) row._islands.Add(null!);
    row._islands[n - 1] ??= new IslandSaveData { land = n - 1 };
    ProgramDirector.state = ProgramDirector.State.BuildingLevel;
    return Managers._Inst._level = new();
}
void Load(Level level, int n)
{
    if (travel.Returning)
    {
        Require(travel.IsReturningToFirst(row) == (n == 1));
        Require(!travel.IsReturningToFirst(data.campaigns[1]));
        Require(travel.Generation == null && travel.ObservePop(row._islands[n - 1], true));
        Require(!travel.IsReturningToFirst(row));
    }
    else
    {
        Require(!travel.IsReturningToFirst(row));
        LevelConfig config = new(n);
        Require(travel.Prepare(level, ref config) && config.Cloned);
        Require(travel.CheckLayout(new(true), config));
        travel.ReleaseConfig();
    }
    Require(travel.Loaded(level, travel.Returning));
    Require(!travel.Arrive(level));
    ProgramDirector.state = ProgramDirector.State.RunningGame;
}
void Cross(int n, bool boatFirst)
{
    var source = travel.Current;
    var digest = travel.Digest;
    var away = source.At(n).AwaySince;
    Select(n, boatFirst);
    var level = Move(n);
    Load(level, n);
    game.state = Game.State.Intro;
    Require(!travel.Arrive(level) && travel.Current == source && digest.SequenceEqual(travel.Digest));
    game.state = Game.State.Playing;
    Require(travel.Arrive(level));
    Require(!travel.Arrive(level) && !travel.Pending && travel.Preview == null && travel.Stage == "arrived");
    var v = travel.Current;
    Require(v.Current == n && v.At(source.Current).AwaySince == row.playTimeDays - 0.75 &&
        v.ArrivalDay == row.playTimeDays && v.At(n).AwaySince == null);
    Require(travel.LastReturn == (away.HasValue ? new V.ReturnInterval(n, away.Value, row.playTimeDays) : null));
    Require(v.At(n).AwaitingLighthouse == away.HasValue);
    Require(!digest.SequenceEqual(travel.Digest) && v.VisitedCount == source.VisitedCount + (away.HasValue ? 0 : 1));
    CheckMenu();
    var saved = Native.Restore(new(1, 0, 0, 2, n - 1, 5), id, row.customChallengeSettingsString, travel.Digest);
    travel = new(id, saved!, () => verified);
    Require(!travel.Loaded(level, true) && !travel.Arrive(level) && travel.LastReturn == null);
}
void Buy(TechnologyAge age, V.Technology tech)
{
    var building = new EraUpgradeBuilding { techAge = age };
    var before = travel.Current;
    Require(!travel.RecordPurchase(building));
    Require(travel.BeginPurchase(building) && !travel.RecordPurchase(building) && before == travel.Current);
    Require(travel.BeginPurchase(building) && !travel.RecordPurchase(new() { techAge = age }));
    Require(travel.BeginPurchase(building));
    row.furthestUnlockedTech = age;
    Require(travel.RecordPurchase(building) && travel.Current.Capture().Progress.Purchased == tech);
    Require(!travel.RecordPurchase(building) && !travel.BeginPurchase(building));
    CheckMenu();
}

Reset();
row.playTimeDays = 0;
Require(!travel.MatchesSession());
travel = new(id, start, () => verified, fresh: true);
Require(travel.MatchesSession() && travel.CanConfirm(Menu(2)));
row.playTimeDays = -0.01;
Require(!travel.MatchesSession());
row.playTimeDays = double.NaN;
Require(!travel.MatchesSession());
row.playTimeDays = 0.125;
Require(travel.MatchesSession());
row.playTimeDays = 0;
Require(!travel.MatchesSession());
Reset();
row.playTimeDays = 0;
travel = new(id, start, () => verified, fresh: true);
Cross(3, true);
bool refusedFresh = false;
try { _ = new FiveIslandTravel(id, travel.Current, () => verified, fresh: true); }
catch (InvalidDataException) { refusedFresh = true; }
Require(refusedFresh);

Reset();
var direct = Menu(3);
Require(travel.CanConfirm(direct));
direct.CurrentState = MapTimelineMenu.State.Closed;
direct.userCanSelectLand = direct.isActiveAndEnabled = false;
Require(travel.ObserveSelection(direct) && travel.Sailing(game, SailAwayGroup.Boats, 2));
Require(travel.Preview?.Current == 3 && travel.ReturnGems == null);
var confirmed = travel.Preview;
Require(travel.Sailing(game, SailAwayGroup.Boats, 2) && travel.Preview == confirmed);
Require(!travel.ObserveSelection(direct) && travel.Preview == confirmed);
Require(!travel.Sailing(game, SailAwayGroup.Boats, 1) && travel.Preview == confirmed);
verified = false;
Require(!travel.Sailing(game, SailAwayGroup.Boats, 2) && travel.Preview == confirmed);
verified = true;
row.playTimeDays--;
Require(!travel.Sailing(game, SailAwayGroup.Boats) && travel.Preview == confirmed);
row.playTimeDays++;
travel.Cancel();
Require(travel.Sailing(game, SailAwayGroup.Boats) && travel.Sailing(game, SailAwayGroup.Boats, 2));
Require(!travel.Sailing(game, SailAwayGroup.Boats, 1) && !travel.Pending);
foreach (int target in new[] { -1, 0, 1, 3, 4, 5 })
{
    var selected = Menu(3);
    Require(travel.CanConfirm(selected) && travel.ObserveSelection(selected));
    Require(!travel.Sailing(game, SailAwayGroup.Boats, target) && !travel.Pending && travel.Preview == null);
}
Require(travel.Sailing(game, SailAwayGroup.Boats, 1) && !travel.CanConfirm(Menu(3)));
travel.Cancel();
CheckMenu();
game.state = Game.State.SailingAway;
row.currentReign.landData.Add(new() { gems = 1 });
var pickerMap = row.currentReign;
Require(travel.Sailing(game, SailAwayGroup.Boats) && travel.ProjectMap(ref pickerMap));
Require(pickerMap != row.currentReign && pickerMap.landData[0].gems == 1 && pickerMap.furthestUnlockedLand == 2);
var sailChoice = Menu(2);
Require(travel.CanConfirm(sailChoice) && travel.ObserveSelection(sailChoice));
pickerMap = row.currentReign;
Require(!travel.ProjectMap(ref pickerMap) && pickerMap == row.currentReign);
travel.Cancel();
game.state = Game.State.Playing;
CheckMenu();
IslandSaveData.ObjectData Box(string coins) => new()
{
    prefabPath = "GemChest", componentData2 = [new("Chest", coins)]
};
Reset();
Cross(3, true);
row._islands[2].objects = [Box("{\"coins\":2}"), Box("{\"coins\":0}"), Box("{\"coins\":1}"), Box("{\"coins\":2}")];
Cross(1, false);
Select(3);
Require(travel.ReturnGems is [1, 2, 2]);
travel.ReturnGems![0] = 99;
Require(travel.ReturnGems is [1, 2, 2]);
var returningToThird = Move(3);
row._islands[2].objects.Clear();
Load(returningToThird, 3);
Require(travel.ReturnGems is [1, 2, 2] && travel.Arrive(returningToThird) && travel.ReturnGems == null);
CheckMenu();
foreach (string error in new[] { "empty", "header", "negative", "malformed", "duplicate", "bad-first", "stale" })
{
    Reset();
    Cross(2, false);
    var prior = row._islands[0];
    switch (error)
    {
        case "empty": prior.objects.Clear(); break;
        case "header": prior.savedWithRevisions.Clear(); break;
        case "negative": prior.objects = [Box("{\"coins\":-1}")]; break;
        case "malformed": prior.objects = [Box("{")]; break;
        case "duplicate": prior.objects = [Box("{\"coins\":1,\"coins\":3}")]; break;
        case "bad-first": prior.objects = [Box("{\"coins\":2}")]; break;
        case "stale": prior.lastPlayedTimeDays = 0; break;
    }
    var ret = Menu(1);
    Require(travel.CanConfirm(ret) && travel.ObserveSelection(ret));
    Require(!travel.Sailing(game, SailAwayGroup.Boats) && !travel.Pending && travel.Preview == null);
    CheckMenu();
}

foreach (int second in new[] { 2, 3 })
{
    int third = 5 - second;
    Reset();
    Require(travel.CanConfirm(Menu(2)) && travel.CanConfirm(Menu(3)) &&
        !travel.CanConfirm(Menu(1)) && !travel.CanConfirm(Menu(4)) && !travel.CanConfirm(Menu(5)));
    Cross(second, true);
    Require(travel.Current.At(second).Facility == V.Technology.Stone && !travel.CanConfirm(Menu(4)));
    Cross(1, false);
    Require(!travel.BeginPurchase(new()));
    Cross(third, true);
    Require(!travel.BeginPurchase(new()) && travel.Current.At(third).Mixed && travel.CanConfirm(Menu(4)));
    Cross(4, false);
    Require(travel.Current.At(4).Facility == V.Technology.Iron && travel.CanConfirm(Menu(5)));
    Require(!travel.BeginPurchase(new() { techAge = TechnologyAge.Iron }));
    Cross(5, true);
    Require(travel.Current.Capture().Progress.Purchased == V.Technology.Wood &&
        row.visitedIslands.SequenceEqual(new[] { 0, second - 1, third - 1, 3, 4 }));
    Cross(second, false);
    Buy(TechnologyAge.Stone, V.Technology.Stone);
    Cross(4, true);
    Buy(TechnologyAge.Iron, V.Technology.Iron);
    Cross(1, false);
    Require(travel.Current.Capture().Progress.Purchased == V.Technology.Iron && !travel.Current.Completed);
}

Reset();
var menu = Menu(3);
menu.userCanSelectLand = false;
Require(!travel.CanConfirm(menu) && !travel.ObserveSelection(menu));
menu.userCanSelectLand = true;
menu.lands[2]._landIndex = 1;
Require(!travel.CanConfirm(menu) && !travel.ObserveSelection(menu));
menu = Menu(3);
menu.targetFocusedLand = 1;
Require(!travel.CanConfirm(menu) && !travel.ObserveSelection(menu));
menu = Menu(3);
menu.landResult = 1;
Require(travel.CanConfirm(menu) && !travel.ObserveSelection(menu));
menu = Menu(3);
Require(travel.CanConfirm(menu) && !travel.ObserveSelection(Menu(3)));
Require(travel.CanConfirm(menu));
menu.focusedLand = menu.targetFocusedLand = menu.landResult = 1;
Require(!travel.ObserveSelection(menu));
menu = Menu(3);
menu.isAnimating = true;
Require(!travel.CanConfirm(menu) && !travel.ObserveSelection(menu));
Require(!travel.ObserveSelection(Menu(4)) && !travel.ObserveSelection(Menu(6)) && !travel.ObserveSelection(Menu(1)));
Require(!travel.Depart(game, 2));
menu.isAnimating = false;
Require(travel.CanConfirm(menu) && travel.ObserveSelection(menu) && !travel.Depart(game, 2));
Require(travel.CanConfirm(menu) && travel.ObserveSelection(menu) && !travel.Sailing(game, SailAwayGroup.TrojanHorse));
Select(3);
Require(!travel.Depart(game, 1) && travel.Preview == null && !travel.Pending);
Select(2);
travel.Cancel();
Require(travel.Current == start && !travel.Pending && !travel.Loaded(Managers._Inst._level, false));
CheckMenu();
var original = travel.Digest;
travel.Digest[0]++;
Require(original.SequenceEqual(travel.Digest));
Require(!Task.Run(() => travel.CanConfirm(Menu(2))).Result);

foreach (string failure in new[] { "slot", "challenge", "alias", "swap", "stale", "reign", "guard", "client", "marker",
    "day", "rewind", "level", "technology", "authority", "save", "target", "target-land" })
{
    Reset();
    Select(3);
    var level = Move(3);
    Load(level, 3);
    string marker = row.customChallengeSettingsString;
    switch (failure)
    {
        case "slot": data._currentCampaign = 1; break;
        case "challenge": data._currentChallenge = 1; break;
        case "alias": data.campaigns[1] = row; break;
        case "swap": data.campaigns[0] = new(); break;
        case "stale": ProgramDirector.reloadingAfterLoadFailure = true; break;
        case "reign": CampaignSaveData.newReignForIslandPostLoss = true; break;
        case "guard": verified = false; break;
        case "client": NetworkBigBoss._inst._clientCampaignStub = new(); break;
        case "marker": row.customChallengeSettingsString = marker = "other"; break;
        case "day": row._islands[0].lastPlayedTimeDays = double.NaN; break;
        case "rewind": row._islands[0].lastPlayedTimeDays = 1; break;
        case "level": level = new(); break;
        case "technology": row.furthestUnlockedTech = TechnologyAge.Stone; break;
        case "authority": Managers._Inst.kingdom.playerOne.hasLocalAuthority = false; break;
        case "save": IslandSaveData.isSavingGame = true; break;
        case "target": row._islands[2] = new() { land = 2 }; break;
        case "target-land": row._islands[2].land = 0; break;
    }
    Require(!travel.Arrive(level) && travel.Current == start && marker == row.customChallengeSettingsString);
    travel.Cancel();
    IslandSaveData.isSavingGame = ProgramDirector.reloadingAfterLoadFailure = false;
    NetworkBigBoss._inst._clientCampaignStub = null;
}
foreach (string failure in new[] { "existing", "layout", "wrong-load", "cancel" })
{
    Reset();
    Select(2);
    var level = Move(2);
    LevelConfig config = new(2);
    if (failure == "existing")
    {
        row._islands[1].isNew = false;
        Require(!travel.Prepare(level, ref config));
    }
    else
    {
        Require(travel.Prepare(level, ref config));
        if (failure == "layout") Require(!travel.CheckLayout(new(false), config));
        else if (failure == "cancel") travel.Cancel();
        else Require(travel.CheckLayout(new(true), config) && !travel.Loaded(level, true));
    }
    Require(travel.Current == start && !travel.Pending && !travel.Arrive(level));
}
foreach (string failure in new[] { "pop", "missing", "duplicate", "stale", "generation", "wrong-world",
    "replaced-before-pop", "swapped-world" })
{
    Reset();
    Cross(3, false);
    Select(1, true);
    var v = travel.Current;
    var level = Move(1);
    var island = row._islands[0];
    switch (failure)
    {
        case "pop": Require(!travel.ObservePop(island, false)); break;
        case "missing": Require(!travel.Loaded(level, true)); break;
        case "duplicate": Require(travel.ObservePop(island, true) && !travel.ObservePop(island, true)); break;
        case "stale": island.lastPlayedTimeDays++; Require(!travel.ObservePop(island, true)); break;
        case "generation": LevelConfig config = new(1); Require(!travel.Prepare(level, ref config) && !config.Cloned); break;
        case "wrong-world": Require(!travel.ObservePop(row._islands[2], true)); break;
        case "replaced-before-pop":
            var duplicate = row._islands[0] = new()
            {
                land = 0, isNew = false, lastPlayedTimeDays = island.lastPlayedTimeDays,
                objects = island.objects, savedWithRevisions = island.savedWithRevisions
            };
            Require(!travel.IsReturningToFirst(row) && !travel.ObservePop(duplicate, true));
            break;
        case "swapped-world":
            Require(travel.ObservePop(island, true));
            row._islands[0] = new() { land = 0, isNew = false, lastPlayedTimeDays = island.lastPlayedTimeDays };
            Require(!travel.Loaded(level, true));
            break;
    }
    Require(travel.Current == v && !travel.Pending && !travel.Arrive(level));
}

CampaignSaveData.ReignInfo Map()
{
    var snapshot = row.currentReign;
    var before = travel.Current;
    var digest = travel.Digest;
    Require(travel.ProjectMap(ref snapshot) && snapshot != row.currentReign &&
        snapshot.landData != row.currentReign.landData);
    Require(before == travel.Current && digest.SequenceEqual(travel.Digest));
    return snapshot;
}
Reset();
Require(Map().landData is [{ lighthouseTech: TechnologyAge.None }] && row.currentReign.landData.Count == 0);
var sourceMap = row.currentReign;
var first = new CampaignSaveData.LandMapData { lighthouseTech = TechnologyAge.Stone };
var secondMap = new CampaignSaveData.LandMapData
{
    steedSpawns = [SteedType.Lizard, SteedType.CatCart, SteedType.Lizard, SteedType.Cerberus],
    hermit = [Hermit.HermitType.Ballista], statue = [Statue.Deity.Worker, Statue.Deity.Farmer]
};
var thirdMap = new CampaignSaveData.LandMapData
{
    steedSpawns = [], hermit = [Hermit.HermitType.Fire, Hermit.HermitType.Baker],
    statue = [Statue.Deity.Farmer], lighthouseTech = TechnologyAge.Iron
};
sourceMap.landData.AddRange([first, secondMap, thirdMap, new(), new()]);
Require(Map().landData is [{ lighthouseTech: TechnologyAge.None }, null, null, null, null]);
Require(sourceMap.landData[1] == secondMap && first.lighthouseTech == TechnologyAge.Stone);
Managers._Inst.kingdom.lighthouse = new() { techAge = TechnologyAge.Wood };
Require(travel.ObserveTower() && !travel.ObserveTower());
Cross(3, false);
Managers._Inst.kingdom.lighthouse = null;
row.hermitStatuses[(int)Hermit.HermitType.Fire].position = Hermit.HermitPosition.Passenger;
row.deityStatuses[(int)Statue.Deity.Farmer] = Statue.DeityStatus.CoinLocked;
row.steedStatuses[(int)SteedType.DayNight].position = SteedPosition.Ridden; // No placement.
row.steedStatuses[(int)SteedType.CatCart].position = SteedPosition.Roaming; // Not on island 3.
var skip = Map();
Require(skip.landData is [{ lighthouseTech: TechnologyAge.Wood }, null,
    { technologyUpgrade: TechnologyAge.Stone, lighthouseTech: TechnologyAge.None }, null, null]);
Require(skip.landData[0].lastPlayedTimeDays == travel.Current.At(1).AwaySince);
Require(skip.landData[2].hermit is [Hermit.HermitType.Baker, Hermit.HermitType.Fire] &&
    skip.landData[2].steedSpawns.Length == 0);
Require(skip.hermitStatuses[(int)Hermit.HermitType.Fire].position == Hermit.HermitPosition.Passenger &&
    skip.hermitStatuses[(int)Hermit.HermitType.Baker].position == Hermit.HermitPosition.GemLocked);
skip.landData[2].hermit[0] = Hermit.HermitType.Horse;
skip.hermitStatuses[(int)Hermit.HermitType.Fire].position = Hermit.HermitPosition.Roaming;
skip.deityStatuses[(int)Statue.Deity.Farmer] = Statue.DeityStatus.Activated;
Require(thirdMap.hermit is [Hermit.HermitType.Fire, Hermit.HermitType.Baker] &&
    row.hermitStatuses[(int)Hermit.HermitType.Fire].position == Hermit.HermitPosition.Passenger &&
    row.deityStatuses[(int)Statue.Deity.Farmer] == Statue.DeityStatus.CoinLocked);
foreach (string failure in new[] { "guard", "alias", "saving", "reign", "wrong-land", "loading" })
{
    switch (failure)
    {
        case "guard": verified = false; break;
        case "alias": data.campaigns[2] = row; break;
        case "saving": IslandSaveData.isSavingGame = true; break;
        case "reign": sourceMap.isCurrent = false; break;
        case "wrong-land": sourceMap.currentLand = 0; break;
        case "loading": Level.isGenerating = true; break;
    }
    var before = travel.Current;
    Require(!travel.ObserveTower() && travel.Current == before);
    var originalReign = sourceMap;
    Require(!travel.ProjectMap(ref originalReign) && originalReign == sourceMap);
    verified = sourceMap.isCurrent = true;
    sourceMap.currentLand = 2;
    data.campaigns[2] = new();
    IslandSaveData.isSavingGame = Level.isGenerating = false;
}
Require(travel.ObserveTower() && !travel.ObserveTower());
Require(travel.Current.At(3).Unlocked == (Site.SecondHermit | Site.Statue) &&
    travel.Current.At(2).Unlocked == Site.None);
CheckMenu();
Cross(2, true);
row.steedStatuses[(int)SteedType.Lizard].position = SteedPosition.Spawning;
row.hermitStatuses[(int)Hermit.HermitType.Ballista].position = Hermit.HermitPosition.CoinLocked;
row.deityStatuses[(int)Statue.Deity.Worker] = Statue.DeityStatus.Activated;
Require(travel.ObserveTower() && travel.Current.At(2).Unlocked == (Site.Mount | Site.Hermit | Site.Statue));
var icons = Map();
Require(icons.landData[1].steedSpawns is [SteedType.CatCart, SteedType.Lizard] &&
    icons.landData[1].statue is [Statue.Deity.Worker] &&
    icons.steedStatuses[(int)SteedType.CatCart].position == SteedPosition.Roaming &&
    icons.steedStatuses[(int)SteedType.Lizard].position == SteedPosition.GemLocked);
icons.landData[1].steedSpawns[0] = SteedType.DayNight;
icons.steedStatuses[(int)SteedType.CatCart].position = SteedPosition.Ridden;
Require(row.steedStatuses[(int)SteedType.Lizard].position == SteedPosition.Spawning &&
    row.steedStatuses[(int)SteedType.CatCart].position == SteedPosition.Roaming &&
    secondMap.steedSpawns[0] == SteedType.Lizard);
row.steedStatuses[(int)SteedType.Lizard].position = SteedPosition.CoinLocked;
Require(travel.ObserveTower() && travel.Current.At(2).Unlocked ==
    (Site.Mount | Site.SecondMount | Site.Hermit | Site.Statue));
CheckMenu();
Cross(1, true);
Require(travel.Current.At(1).AwaitingLighthouse && Map().landData[0].lighthouseTech == TechnologyAge.None);
Managers._Inst.kingdom.lighthouse = new() { techAge = TechnologyAge.Stone, isActiveAndEnabled = false };
Require(!travel.ObserveTower() && travel.Current.At(1).AwaitingLighthouse);
Managers._Inst.kingdom.lighthouse = null;
Require(travel.ObserveTower() && !travel.Current.At(1).AwaitingLighthouse && !travel.Current.At(1).Lighthouse);
sourceMap.landData.Clear();
row.steedStatuses = [];
row.hermitStatuses = [];
row.deityStatuses = [];
var recovered = Map();
Require(recovered.landData is [{ lighthouseTech: TechnologyAge.None }, not null, not null] &&
    recovered.landData[1].steedSpawns is [SteedType.CatCart, SteedType.Lizard] &&
    recovered.landData[2].hermit is [Hermit.HermitType.Fire] &&
    recovered.landData[2].statue is [Statue.Deity.Farmer]);
Require(recovered.hermitStatuses[(int)Hermit.HermitType.Fire].position == Hermit.HermitPosition.CoinLocked &&
    recovered.hermitStatuses[(int)Hermit.HermitType.Baker].position == Hermit.HermitPosition.GemLocked &&
    recovered.steedStatuses[(int)SteedType.Lizard].position == SteedPosition.CoinLocked);
Require(sourceMap.landData.Count == 0 && row.hermitStatuses.Length == 0 && row.steedStatuses.Length == 0);
CheckMenu();

Reset();
var placements = new CampaignSaveData.LandMapData[]
{
    new() { steedSpawns = [SteedType.P1Griffin], hermit = [Hermit.HermitType.Horse], statue = [Statue.Deity.Archer] },
    secondMap,
    new() { steedSpawns = [SteedType.DayNight], hermit = [Hermit.HermitType.Baker, Hermit.HermitType.Fire],
        statue = [Statue.Deity.Farmer] },
    new() { steedSpawns = [SteedType.Sleipnir], hermit = [Hermit.HermitType.Knight], statue = [Statue.Deity.Knight] },
    new() { steedSpawns = [SteedType.Cerberus], hermit = [Hermit.HermitType.Horn] }
};
row.currentReign.landData.AddRange(placements);
var impostor = new CampaignSaveData.ReignInfo(row.currentReign);
var unchanged = impostor;
Require(!travel.ProjectMap(ref impostor) && impostor == unchanged);
foreach (int n in Enumerable.Range(1, 5))
{
    if (n != 1) Cross(n, true);
    var initial = Map().landData[n - 1];
    Require(travel.Current.At(n).Unlocked == Site.None && !travel.ObserveTower());
    Require(initial.hermit.Length + initial.steedSpawns.Length + initial.statue.Length == Layout.Collectibles(n).Count());
    foreach (var type in initial.hermit)
        row.hermitStatuses[(int)type].position = Hermit.HermitPosition.PickedUp;
    foreach (var type in initial.steedSpawns)
        row.steedStatuses[(int)type].position = SteedPosition.Ridden;
    foreach (var type in initial.statue)
        row.deityStatuses[(int)type] = Statue.DeityStatus.Activated;
    Require(travel.ObserveTower() && travel.Current.At(n).Unlocked == Layout.Available(n));
    Require(!travel.ObserveTower() && Enumerable.Range(1, 5).All(i => travel.Current.At(i).Unlocked ==
        (i <= n ? Layout.Available(i) : Site.None)));
    CheckMenu();
}
Cross(3, false);
Require(Enumerable.Range(1, 5).All(i => travel.Current.At(i).Unlocked == Layout.Available(i)));

foreach (string gap in new[] { "empty", "unresolved", "aliased", "objects", "revisions", "time", "last", "played",
    "biome", "reign", "grass", "min", "max", "foreign-land" })
{
    Reset();
    Cross(3, false);
    var prior = travel.Current;
    Select(2);
    var level = Move(2);
    var blank = row._islands[1] = new();
    switch (gap)
    {
        case "aliased": row._islands[1] = row._islands[0]; break;
        case "objects": blank.objects.Add(new()); break;
        case "revisions": blank.savedWithRevisions.Add(35); break;
        case "time": blank.playTimeDays = 1; break;
        case "last": blank.lastPlayedTimeDays = 1; break;
        case "played": blank._islandTimePlayed = 1; break;
        case "biome": blank.biome = 1; break;
        case "reign": blank.lastPlayedReign = 0; break;
        case "grass": blank.repopGrassHack = true; break;
        case "min": blank._levelEdges.min = -1; break;
        case "max": blank._levelEdges.max = 1; break;
        case "foreign-land": blank.land = 2; break;
    }
    if (gap is "empty" or "unresolved")
    {
        Load(level, 2);
        Require(blank.land == 0 && travel.Current == prior);
        if (gap == "empty")
        {
            blank.land = 1; // Native world creation completes.
            Require(travel.Arrive(level) && travel.Current.At(2).FirstVisit == 3);
            CheckMenu();
        }
        else Require(!travel.Arrive(level) && travel.Current == prior);
    }
    else
    {
        LevelConfig config = new(2);
        Require(!travel.Prepare(level, ref config) && !config.Cloned && travel.Current == prior && !travel.Pending);
    }
}
foreach (int second in new[] { 2, 3 })
{
    Reset();
    Require(!travel.CheckCave(row, 0) && travel.BeginEnding(game) == false);
    Require(!travel.ObserveTower());
    var kingdom = Managers._Inst.kingdom;
    kingdom.lighthouse = new() { techAge = TechnologyAge.Iron };
    Require(travel.ObserveTower() && travel.Current.At(1).LighthouseTech == V.LighthouseTier.Iron);
    Cross(second, true);
    Require(travel.Current.At(1).Lighthouse && travel.Current.At(1).AwaySince.HasValue);
    kingdom.lighthouse = null;
    Require(!travel.ObserveTower());
    Cross(5 - second, false);
    Cross(4, true);
    Cross(5, false);
    Require(!travel.Current.ReadyToSettle && travel.BeginEnding(game) == false);
    foreach (int n in new[] { 5, second, 1, 4, 5 - second })
    {
        if (n != 5) Cross(n, true);
        if (n == 1)
        {
            kingdom.lighthouse = new() { techAge = TechnologyAge.Wood };
            Require(travel.Current.At(1).AwaitingLighthouse && travel.ObserveTower());
            Require(!travel.Current.At(1).AwaitingLighthouse && travel.Current.At(1).LighthouseTech == V.LighthouseTier.Wood);
            kingdom.lighthouse = null;
            Require(travel.ObserveTower() && !travel.Current.At(1).Lighthouse);
        }
        var cave = Managers._Inst.caveHelper.data = new();
        var cliff = cave.state;
        cliff._portal.type = Portal.Type.Dock;
        Require(!travel.BeginCave(cliff) && !travel.ShouldDefer(cliff));
        cliff._portal.type = Portal.Type.Regular;
        Require(!travel.BeginCave(cliff));
        cliff._portal.type = Portal.Type.Cliff;
        cliff.CurrentState = CliffPortalState.State.PrematureDetonation;
        Require(!travel.BeginCave(cliff));
        cliff.CurrentState = CliffPortalState.State.ExitCleanly;
        Require(travel.ShouldDefer(cliff) == (n != 5 - second));
        Require(!travel.BeginCave(new()) && travel.BeginCave(cliff) && !travel.CheckCave());
        Require(!travel.CheckCave(data.campaigns[1], n - 1));
        Require(!travel.CheckCave(row, (n % 5)));
        if (n % 2 == 0) row.securedIslands[n - 1] = true;
        else cave.IsDestroyed = true;
        Require(travel.CheckCave(row, n - 1) && !travel.BeginCave(cliff) && !travel.CheckCave());
        Require(row.securedIslands[n - 1] && travel.Current.At(n).ObjectiveMet);
        if (n != 5 - second) Require(travel.BeginEnding(game) == false);
        CheckMenu();
    }
    var originalMap = row.currentReign;
    for (int i = 0; i < 5; i++) originalMap.landData.Add(new() { gems = i + 1 });
    var map = originalMap;
    Require(travel.ProjectMap(ref map) && map != originalMap && originalMap == row.currentReign);
    Require(map.landData.All(land => land.caveDestroyed) && originalMap.landData.All(land => !land.caveDestroyed));
    Require(map.landData[second - 1].technologyUpgrade == TechnologyAge.Stone &&
        map.landData[3].technologyUpgrade == TechnologyAge.Iron && map.landData[4].gems == 5);
    var previous = new CampaignSaveData.ReignInfo(originalMap) { isCurrent = false };
    Require(!travel.ProjectMap(ref previous));
    Require(travel.Current.ReadyToSettle && travel.BeginEnding(game) == true && travel.BeginEnding(game) == false);
    Require(!travel.EndEnding(game, false) && travel.Current.ReadyToSettle);
    Require(travel.BeginEnding(game) == true && travel.EndEnding(game, true));
    Require(travel.Current.Completed && !travel.EndEnding(game, true) && travel.BeginEnding(game) == false);
    CheckMenu();
    var finished = Native.Restore(new(1, 0, 0, 2, row.currentLand, 5), id, row.customChallengeSettingsString, travel.Digest);
    travel = new(id, finished!, () => verified);
    Require(travel.Current.Completed && travel.BeginEnding(game) == false && !travel.CanConfirm(Menu(5)));
    verified = false;
    Require(travel.BeginEnding(game) == null && !travel.ProjectMap(ref originalMap));
}
Require(FiveIslandGeneration.Created > 0 && FiveIslandGeneration.Created == FiveIslandGeneration.Disposed);
Console.WriteLine($"PASS {checks} travel checks, both routes, restore, map, purchase, cancellation and isolation");
