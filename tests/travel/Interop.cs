using V = KingdomThreeIslands.Models.FiveIslandVoyage;

// Memory-only event doubles. tests/generation exercises the actual layout verifier.
namespace KingdomThreeIslands.Adapters
{
    internal sealed class FiveIslandGeneration(V voyage, Func<bool> verified) : IDisposable
    {
        public static int Created, Disposed;
        public bool Accepted { get; private set; }
        public string Stage => "test";
        public bool TryPrepare(Level level, ref LevelConfig config)
        {
            Created++;
            if (!verified() || config.Island != voyage.Current) return false;
            config = config with { Cloned = true };
            return true;
        }
        public bool CheckLayout(LevelLayout layout, LevelConfig config) =>
            Accepted = verified() && layout.Valid && config.Cloned && config.Island == voyage.Current;
        public void Dispose() => Disposed++;
    }
}

namespace Il2CppSystem.Collections.Generic
{
    internal sealed class List<T> : System.Collections.Generic.List<T>;
}

internal sealed record LevelConfig(int Island, bool Cloned = false);
internal sealed record LevelLayout(bool Valid);
internal sealed class GameObject { public int scene = 1; }
internal abstract class NativeObject
{
    private static int next;
    public readonly IntPtr Pointer = (IntPtr)Interlocked.Increment(ref next);
    public bool isActiveAndEnabled = true;
    public GameObject gameObject = new();
}
internal sealed class Level : NativeObject { public static bool isGenerating = false; }
internal sealed class Player : NativeObject { public bool hasLocalAuthority = true; }
internal sealed class Kingdom { public Player playerOne = new(); public Lighthouse? lighthouse; }
internal sealed class Lighthouse : NativeObject { public TechnologyAge techAge; }
internal sealed class Portal { public enum Type { Cliff, Regular, Dock } public Type type; }
internal sealed class CliffPortalState : NativeObject
{
    public enum State { ExitCleanly, PrematureDetonation, BombDestroyedBeforeCave, ExitCavePrematurely, RestoreSavedState }
    public State CurrentState;
    public int Side => 1;
    public Portal _portal = new();
}
internal sealed class SidedCaveData { public CliffPortalState state = new(); public bool IsDestroyed; }
internal sealed class CaveHelper
{
    public SidedCaveData data = new();
    public SidedCaveData GetData(int side) => data;
}
internal sealed class Managers
{
    public static Managers _Inst = new();
    public Game game = new();
    public Level _level = new();
    public Kingdom kingdom = new();
    public CaveHelper caveHelper = new();
}
internal sealed class Game : NativeObject
{
    public enum State { Playing, Menu, SailingAway, Intro, GreedDefeat }
    public State state = State.Playing;
    public int currentLand = 0;
    public bool InPlayableState = true;
    public bool IsPlayerControllable(Player player) => player.hasLocalAuthority;
}
internal static class ProgramDirector
{
    public enum State { BuildingLevel, RunningGame }
    public static State state = State.RunningGame;
    public static bool reloadingAfterLoadFailure = false;
}
internal static class BiomeHolder { public const int OakAndBirchBiomeIndex = 7; }
internal sealed class NetworkBigBoss
{
    public static NetworkBigBoss _inst = new();
    public object? _clientCampaignStub = null, _clientGlobalStub = null;
}
internal static class DifficultyData { public enum DifficultyLevel { Normal = 2 } }
internal enum TechnologyAge { None = 0, Wood = 1, Stone = 2, Iron = 3 }
internal static class Statue
{
    public enum Deity { Archer, Worker, Knight, Farmer, Total = 7 }
    public enum DeityStatus { GemLocked, CoinLocked, Activated }
}
internal static class Hermit
{
    public enum HermitType { Horse, Horn, Ballista, Baker, Knight, Fire = 6, Total = 8 }
    public enum HermitPosition { GemLocked, CoinLocked, Roaming, PickedUp, Stolen, Passenger }
    public struct HermitStatus { public HermitPosition position; }
}
internal enum SteedType { P1Griffin = 1, Lizard = 2, Sleipnir = 22, CatCart = 24, DayNight = 26, Cerberus = 30, Total = 46 }
internal enum SteedPosition { GemLocked, CoinLocked, Roaming, Ridden, Spawning }
internal struct SteedStatus { public SteedPosition position; }
internal enum SailAwayGroup { None, Boats, TrojanHorse }
internal sealed class EraUpgradeBuilding : NativeObject { public TechnologyAge techAge = TechnologyAge.Stone; }
internal sealed class IslandSaveData : NativeObject
{
    public static bool poppingObjectsToScene = false, isSavingGame = false;
    public int land, biome, lastPlayedReign = -1;
    public double playTimeDays;
    public ulong _islandTimePlayed;
    public bool repopGrassHack;
    public (int min, int max) _levelEdges;
    public double lastPlayedTimeDays;
    public bool isNew = true;
    public List<int> savedWithRevisions = [];
    public List<ObjectData> objects = [];
    public sealed class ObjectData
    {
        public string prefabPath = "other";
        public List<ComponentData> componentData2 = [];
        public sealed record ComponentData(string name, string data);
    }
}
internal sealed class CampaignSaveData : NativeObject
{
    public bool GetSecuredIsland(int land) => securedIslands[land];
    public ReignInfo currentReign = new();
    public Statue.DeityStatus[] deityStatuses = new Statue.DeityStatus[(int)Statue.Deity.Total];
    public Hermit.HermitStatus[] hermitStatuses = new Hermit.HermitStatus[(int)Hermit.HermitType.Total];
    public SteedStatus[] steedStatuses = new SteedStatus[(int)SteedType.Total];
    public sealed class ReignInfo : NativeObject
    {
        public ReignInfo() {}
        public ReignInfo(ReignInfo source)
        {
            landData = source.landData;
            deityStatuses = source.deityStatuses;
            hermitStatuses = source.hermitStatuses;
            steedStatuses = source.steedStatuses;
        }
        public Statue.DeityStatus[] deityStatuses = [];
        public Hermit.HermitStatus[] hermitStatuses = [];
        public SteedStatus[] steedStatuses = [];
        public bool isCurrent = true;
        public Il2CppSystem.Collections.Generic.List<LandMapData> landData = new();
        public int currentLand, furthestUnlockedLand;
        public TechnologyAge furthestUnlockedTech;
    }
    public sealed class LandMapData
    {
        public bool hasDog, caveDestroyed;
        public int gems, portals;
        public double lastPlayedTimeDays;
        public TechnologyAge keepTech, lighthouseTech, technologyUpgrade;
        public SteedType[] steedSpawns = [];
        public Hermit.HermitType[] hermit = [];
        public Statue.Deity[] statue = [];
    }
    public static bool newReignForIslandPostLoss = false;
    public int challengeId = 0, maxIslands, currentLand, furthestUnlockedLand, biomeIndex = BiomeHolder.OakAndBirchBiomeIndex;
    public DifficultyData.DifficultyLevel difficultyLevel;
    public double playTimeDays = 1.125;
    public string customChallengeSettingsString = "";
    public Il2CppSystem.Collections.Generic.List<int> visitedIslands = new();
    public bool[] securedIslands = [];
    public TechnologyAge furthestUnlockedTech;
    public List<IslandSaveData> _islands = [new() { land = 0 }];
}
internal sealed class GlobalSaveData : NativeObject
{
    public static GlobalSaveData _loaded = new();
    public int _currentCampaign = 0, _currentChallenge = 0;
    public List<CampaignSaveData> campaigns = Enumerable.Range(0, 10).Select(_ => new CampaignSaveData()).ToList();
    public bool TryGetCampaign(int index, int challenge, out CampaignSaveData item)
    {
        item = campaigns[index];
        return challenge == 0;
    }
}
internal sealed class UILand { public int _landIndex; }
internal sealed class MapTimelineMenu : NativeObject
{
    public enum State { Closed, Opening, ShowingMapOnly, ShowingWithTimeline, Closing }
    public State CurrentState = State.ShowingMapOnly;
    public bool isAnimating = false, HasScrolledTargetLand = true;
    public bool userCanSelectLand = true;
    public MapTimelineMenu currentOptions => this;
    public List<UILand> lands = Enumerable.Range(0, 5).Select(i => new UILand { _landIndex = i }).ToList();
    public int focusedLand, targetFocusedLand, landResult;
}
