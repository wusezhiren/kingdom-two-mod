using UnityEngine;
using UnityEngine.SceneManagement;

namespace KingdomThreeIslands.Adapters;

// 只读当前游戏的对象引用。所有战役共用，不读取存档、输入或技能。
internal static class CampaignHudContext
{
    internal readonly record struct Frame(int Scene, int Level, float PlayerX, float? SecondX, string Calendar,
        Player? FirstPlayer = null, Player? SecondPlayer = null);

    internal static bool TryRead(out Frame frame, out string stage)
    {
        frame = default;
        stage = "scene";
        try
        {
            var scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || !scene.isLoaded || scene.handle == 0 ||
                ProgramDirector.state != ProgramDirector.State.RunningGame || Level._isGenerating_k__BackingField ||
                IslandSaveData._poppingObjectsToScene_k__BackingField || !(Time.timeScale > 0)) return false;

            stage = "managers";
            var managers = Managers._Inst;
            if (managers == null) return false;
            var game = managers.game;
            var level = managers._level;
            var kingdom = managers.kingdom;
            bool Here(Behaviour? component) => component != null && component.isActiveAndEnabled &&
                component.gameObject.scene.handle == scene.handle;
            stage = "game";
            if (game == null || !game.isActiveAndEnabled) return false;
            var state = game.state;
            if (state is not (Game.State.Playing or Game.State.NetworkClientPlaying) || !game.InPlayableState)
                return false;
            stage = "level";
            if (level == null || !level.gameObject.activeInHierarchy || level.gameObject.scene.handle != scene.handle)
                return false;
            stage = "kingdom";
            if (kingdom == null || !kingdom.gameObject.activeInHierarchy) return false;

            stage = "player";
            var host = kingdom.playerOne;
            var second = kingdom.playerTwo;
            bool client = state == Game.State.NetworkClientPlaying;
            bool Primary(Player p) => Here(p) && p.playerId <= 0 && (!client || p.hasLocalAuthority);
            bool Secondary(Player p) => Here(p) && p.playerId == 1 && p.hasLocalAuthority;
            // 客户端可能只控制 P2。此时方向以本机君主为准，不能使用远端 P1 的坐标。
            var first = Primary(host) ? host : client && Secondary(second) ? second : null;
            if (first == null)
            {
                first = UnityEngine.Object.FindObjectsByType<Player>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                    .Where(p => Here(p) && p.hasLocalAuthority && (p.playerId <= 0 || client && p.playerId == 1))
                    .SingleOrDefault();
                if (first == null) return false;
            }
            int playerId = first.playerId;
            bool local = first.hasLocalAuthority;
            float x = first.transform.position.x;
            if (!float.IsFinite(x)) return false;

            // 分屏切换时两名玩家可能暂时共用 ID 0。以原生引用、分屏显示和本地权限共同判定。
            stage = "split";
            bool Split()
            {
                if (playerId > 0 || second == first || !Secondary(second)) return false;
                var divider = game._dividerInterface_k__BackingField;
                return Here(game._secondCameraComponent) || divider != null && divider.isActiveAndEnabled &&
                    divider.targetImageRef != null && divider.targetImageRef.isActiveAndEnabled;
            }
            bool split = Split();
            float? secondX = null;
            if (split)
            {
                secondX = second.transform.position.x;
                if (!float.IsFinite(secondX.Value)) return false;
            }
            stage = "calendar";
            int levelId = level.GetInstanceID();
            var director = managers.director;
            var calendar = Calendar(game._currentLand_k__BackingField, Here(director) ? director : null);
            stage = "recheck";
            if (levelId == 0 || managers != Managers._Inst || managers._level != level || !level.gameObject.activeInHierarchy ||
                managers.game != game || managers.kingdom != kingdom || !Here(first) ||
                host != kingdom.playerOne || second != kingdom.playerTwo || playerId != first.playerId ||
                local != first.hasLocalAuthority || game.state != state || !game.InPlayableState ||
                ProgramDirector.state != ProgramDirector.State.RunningGame || Level._isGenerating_k__BackingField ||
                IslandSaveData._poppingObjectsToScene_k__BackingField || !(Time.timeScale > 0) ||
                split != Split() || SceneManager.GetActiveScene().handle != scene.handle) return false;
            frame = new(scene.handle, levelId, x, secondX, calendar, first, split ? second : null);
            return true;
        }
        catch (Exception) { return false; } // 过渡中对象失效时丢弃整帧。
    }

    private static string Calendar(int land, Director? director)
    {
        string result = land is >= 0 and < int.MaxValue ? $"第{land + 1}岛" : "";
        if (director == null || !director._playing) return result;
        void Append(string value) => result = result.Length == 0 ? value : result + " · " + value;
        // 与统治总天数区分。没有正数时不推算天数，未知季节不回退到春季。
        int day = director._islandDays;
        if (day > 0) Append($"本岛第{day}天");
        var season = director._currentSeason switch
        {
            Season.Spring => "春", Season.Summer => "夏",
            Season.Autumn => "秋", Season.Winter => "冬",
            _ => null
        };
        if (season != null) Append(season);
        return result;
    }
}
