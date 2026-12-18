// Only the two compilation targets share the adapter. These fakes never load a game assembly.
using G = LevelBlockGroup;

internal enum LevelBlockGroup
{
    None, StartingAreaTight, Forest, Bridge, Clearing, Portal, PlayerSpawnTitle, PlayerSpawn, Boat,
    StatueArcher, StatueWorker, StatueFarmer, StatueKnight, Chest, BeggarCamp, Quarry, Merchant,
    SteedMeadow, SteedCave, SteedSakura, SteedGrave, SteedWaterfall, HermitHouseBallista,
    HermitHouseBaker, HermitHouseKnight, EndLeft, EndRight, Cliff, Beach, Statues, Steeds,
    Hermits, HermitHouseHorsekeeper, HermitHouseHorn, Mine, SteedSwamp, GemChest, SteedGriffin,
    StartingAreaMovedCutTreeTutorial, StartingAreaWide
}

internal struct IntRange { public int min, max; }
internal sealed class LevelGroupCount { public G group; public IntRange count; }
internal sealed class LevelConfig : UnityEngine.Object
{
    public int gemCount, minLevelWidth, islandMonumentID;
    public Il2CppSystem.Collections.Generic.List<LevelGroupCount> groupCounts = new();
    public Il2CppSystem.Collections.Generic.Dictionary<int, IntRange>? _counts;
    public object[] sharedBlocksConfigs = [];
    public LevelConfig Clone() => (LevelConfig)MemberwiseClone();
    public IntRange GetCount(G group) => _counts![(int)group];
}

internal sealed class Level;
internal sealed class Managers { public static Managers _Inst = new(); public Level _level = new(); }
internal sealed class BiomeHolder
{
    public static BiomeHolder inst = new();
    public const int OakAndBirchBiomeIndex = 7;
    public int BiomeIndex = OakAndBirchBiomeIndex;
    public LevelConfig? overrideLevelConfig;
    public LevelConfig[] configs = [];
    public BiomeHolder curBiomeData => this;
    public LevelConfig[] levelConfigs => configs;
    public LevelConfig GetConfigFromIndex(int index) => overrideLevelConfig ?? configs[index];
}

internal sealed class BeggarCamp;
internal sealed class MerchantSpawner;
internal sealed record LevelBlock(G groupOne, G groupTwo, G groupThree, int Camps, int Merchants)
{
    public T[] GetComponentsInChildren<T>(bool inactive) => new T[typeof(T) == typeof(BeggarCamp) ? Camps : Merchants];
}
internal sealed record LevelBlockPlacement(LevelBlock block, float position);
internal sealed class LevelLayout { public List<LevelBlockPlacement> layout = []; }

namespace UnityEngine
{
    internal class Object
    {
        public static int Created, Destroyed;
        public static LevelConfig Instantiate(LevelConfig config) { Created++; return config.Clone(); }
        public static void Destroy(LevelConfig config)
        {
            if (BiomeHolder.inst.configs.Contains(config)) throw new InvalidOperationException();
            Destroyed++;
        }
    }
}

namespace Il2CppSystem.Collections.Generic
{
    internal sealed class List<T> : System.Collections.Generic.List<T> { public object Pointer { get; } = new(); }
    internal sealed class Dictionary<K, T> : System.Collections.Generic.Dictionary<K, T> where K : notnull
    {
        public object Pointer { get; } = new();
    }
}
