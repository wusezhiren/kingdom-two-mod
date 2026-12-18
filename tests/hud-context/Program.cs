using UnityEngine;
using UnityEngine.SceneManagement;
using Context = KingdomThreeIslands.Adapters.CampaignHudContext;
using Object = UnityEngine.Object;

int checks = 0;
var single = new Context.Frame(7, 101, 124, null, "第4岛 · 本岛第14天 · 秋");
var split = single with { SecondX = -32 };

void Check(string label, Action<Managers> arrange, Context.Frame? expected, string stage = "recheck", int scans = 0)
{
    SceneManager.Active = new(7);
    Time.timeScale = 1;
    ProgramDirector.state = ProgramDirector.State.RunningGame;
    Level._isGenerating_k__BackingField = IslandSaveData._poppingObjectsToScene_k__BackingField = false;
    Object.Scans = 0;
    Object.Players = [];
    Managers._Inst = new();
    arrange(Managers._Inst);
    bool ok = Context.TryRead(out var frame, out var actualStage);
    if (ok && (frame.FirstPlayer == null || frame.FirstPlayer.transform.position.x != frame.PlayerX ||
        frame.SecondPlayer?.transform.position.x != frame.SecondX)) throw new Exception(label + " wrong ability owner");
    if (ok != expected.HasValue || (frame with { FirstPlayer = null, SecondPlayer = null }) != expected.GetValueOrDefault() ||
        actualStage != stage || Object.Scans != scans)
        throw new Exception($"{label}: accepted={ok} frame={frame} stage={actualStage} scans={Object.Scans}");
    checks++;
}

Check("single", _ => { }, single);
Check("network gameplay", m => m.game.state = Game.State.NetworkClientPlaying, single);
Check("remote host with a local second player", m =>
{
    m.game.state = Game.State.NetworkClientPlaying;
    m.kingdom.playerOne.hasLocalAuthority = false;
    EnableSplit(m);
}, single with { PlayerX = -32 });
Check("client without authority", m =>
{
    m.game.state = Game.State.NetworkClientPlaying;
    m.kingdom.playerOne.hasLocalAuthority = false;
    Object.Players = [m.kingdom.playerOne];
}, null, "player", 1);
Check("client local P2 in scene before kingdom binding", m =>
{
    m.game.state = Game.State.NetworkClientPlaying;
    m.kingdom.playerOne = null!;
    Object.Players = [new(0, 22) { hasLocalAuthority = false }, new(1, -27)];
}, single with { PlayerX = -27 }, scans: 1);
Check("menus", m => m.game.state = Game.State.Menu, null, "game");
Check("sailing", m => m.game.state = Game.State.SailingAway, null, "game");
Check("intro", m => m.game.state = Game.State.Intro, null, "game");
Check("game not playable", m => m.game.InPlayableState = false, null, "game");
Check("paused", _ => Time.timeScale = 0, null, "scene");
Check("uninitialized clock", _ => Time.timeScale = float.NaN, null, "scene");
Check("loading", _ => ProgramDirector.state = ProgramDirector.State.LoadingMainScene, null, "scene");
Check("generating", _ => Level._isGenerating_k__BackingField = true, null, "scene");
Check("restoring", _ => IslandSaveData._poppingObjectsToScene_k__BackingField = true, null, "scene");
foreach (var scene in new[] { new Scene(0), new Scene(7, false), new Scene(7, Valid: false) })
    Check("invalid scene", _ => SceneManager.Active = scene, null, "scene");
Check("missing managers", _ => Managers._Inst = null!, null, "managers");
Check("wrong level", m => m._level.gameObject.scene = new(99), null, "level");
Check("inactive level", m => m._level.gameObject.activeInHierarchy = false, null, "level");
Check("inactive kingdom", m => m.kingdom.gameObject.activeInHierarchy = false, null, "kingdom");
Check("retained managers", m => m.game.gameObject.scene = m.kingdom.gameObject.scene = new(99), single);

// 只有原生 P1 无效时才回退到扫描。多个本地候选必须拒绝整帧。
Check("native negative id", m => m.kingdom.playerOne.playerId = -1, single);
Check("native preferred", _ => Object.Players = [new(0, 40), new(0, 70)], single);
Check("invalid coordinate", m => m.kingdom.playerOne.transform.position.x = float.NaN, null, "player");
Check("no active candidate", m => m.kingdom.playerOne.gameObject.scene = new(99), null, "player", 1);
Check("ambiguous candidate", m =>
{
    m.kingdom.playerOne = null!;
    Object.Players = [new(0, 11), new(0, 12)];
}, null, "player", 1);
Check("unique local candidate", m =>
{
    m.kingdom.playerOne.playerId = 1;
    Object.Players = [new(1, 15), new(-1, 16), new(0, 17) { enabled = false },
        new(0, 18) { hasLocalAuthority = false }, new(0, 19) { gameObject = { scene = new(8) } }];
}, single with { PlayerX = 16 }, scans: 1);

static void EnableSplit(Managers m)
{
    m.kingdom.playerTwo.enabled = true;
    m.game._secondCameraComponent.enabled = true;
}
Check("camera split", EnableSplit, split);
Check("divider split", m =>
{
    m.kingdom.playerTwo.enabled = true;
    m.game._dividerInterface_k__BackingField.targetImageRef.enabled = true;
}, split);
Check("no divider or camera", m => m.kingdom.playerTwo.enabled = true, single);
Check("remote player", m => { EnableSplit(m); m.kingdom.playerTwo.hasLocalAuthority = false; }, single);
Check("player id transition", m => { EnableSplit(m); m.kingdom.playerTwo.playerId = 0; }, single);
Check("wrong second scene", m => { EnableSplit(m); m.kingdom.playerTwo.gameObject.scene = new(8); }, single);
Check("wrong second camera", m => { EnableSplit(m); m.game._secondCameraComponent.gameObject.scene = new(8); }, single);
Check("invalid split coordinate", m =>
{
    EnableSplit(m);
    m.kingdom.playerTwo.transform.position.x = float.PositiveInfinity;
}, null, "split");

Check("unavailable director", m => m.director = null!, single with { Calendar = "第4岛" });
Check("outside five islands", m => m.game._currentLand_k__BackingField = 9,
    single with { Calendar = "第10岛 · 本岛第14天 · 秋" });
Check("unknown calendar", m =>
{
    m.game._currentLand_k__BackingField = -1;
    m.director._islandDays = 0;
    m.director._currentSeason = (Season)99;
}, single with { Calendar = "" });
foreach (var (season, text) in new[] { (Season.Spring, "春"), (Season.Summer, "夏"), (Season.Autumn, "秋"), (Season.Winter, "冬") })
    Check("season only", m =>
    {
        m.game._currentLand_k__BackingField = int.MaxValue;
        m.director._islandDays = -1;
        m.director._currentSeason = season;
    }, single with { Calendar = text });

// 在读取 Unity ID 时模拟卸载、销毁或切换。失败时不保留上一帧的坐标。
Check("missing level identity", m => m._level.Id = 0, null);
Check("scene replaced", m => m._level.DuringRead = () => SceneManager.Active = new(8), null);
Check("manager replaced", m => m._level.DuringRead = () => Managers._Inst = new(), null);
Check("level replaced", m => m._level.DuringRead = () => m._level = new(), null);
Check("level deactivated", m => m._level.DuringRead = () => m._level.gameObject.activeInHierarchy = false, null);
Check("menu opened", m => m._level.DuringRead = () => m.game.state = Game.State.Menu, null);
Check("loading started", m => m._level.DuringRead = () => Level._isGenerating_k__BackingField = true, null);
Check("restore started", m => m._level.DuringRead = () => IslandSaveData._poppingObjectsToScene_k__BackingField = true, null);
Check("pause during lookup", m => m._level.DuringRead = () => Time.timeScale = 0, null);
Check("P1 deactivated", m => m._level.DuringRead = () => m.kingdom.playerOne.enabled = false, null);
Check("P1 reference switched", m => m._level.DuringRead = () => m.kingdom.playerOne = new(0, 10), null);
Check("P1 reassigned", m => m._level.DuringRead = () => m.kingdom.playerOne.playerId = 1, null);
Check("network authority handed off", m =>
{
    m.game.state = Game.State.NetworkClientPlaying;
    m._level.DuringRead = () => m.kingdom.playerOne.hasLocalAuthority = false;
}, null);
Check("camera disabled while reading", m =>
{
    EnableSplit(m);
    m._level.DuringRead = () => m.game._secondCameraComponent.enabled = false;
}, null);
Check("P2 became remote while reading", m =>
{
    EnableSplit(m);
    m._level.DuringRead = () => m.kingdom.playerTwo.hasLocalAuthority = false;
}, null);
Check("P2 replaced", m =>
{
    EnableSplit(m);
    m._level.DuringRead = () => m.kingdom.playerTwo = new(1, 56);
}, null);
Check("Unity read throws", m => m._level.DuringRead = () => throw new InvalidOperationException(), null, "calendar");
Console.WriteLine($"PASS {checks} HUD context checks: gameplay, fallback, split screen, calendar and scene transitions");
