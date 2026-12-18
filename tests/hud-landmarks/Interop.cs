using UnityEngine;
using UnityEngine.SceneManagement;

// 仅模拟场景枚举与可读字段。给项目传 GameDir 时改用游戏实装绑定。
namespace UnityEngine.SceneManagement
{
    internal readonly record struct Scene(int handle, bool isLoaded = true, bool valid = true)
    {
        public bool IsValid() => valid;
    }
    internal static class SceneManager
    {
        public static Scene Active = new(7);
        public static Scene GetActiveScene() => Active;
    }
}
namespace UnityEngine
{
    internal enum FindObjectsInactive { Exclude }
    internal enum FindObjectsSortMode { None }
    internal static class Object
    {
        public static readonly List<Behaviour> All = [];
        public static Action<Type>? Scan;
        public static T[] FindObjectsByType<T>(FindObjectsInactive _, FindObjectsSortMode __)
        {
            Scan?.Invoke(typeof(T));
            return All.OfType<T>().ToArray();
        }
    }
    internal sealed class GameObject
    {
        private static int serial;
        public int Id = ++serial;
        public Scene scene = new(7);
        public bool activeInHierarchy = true;
        public Behaviour? Child;
        public T? GetComponentInChildren<T>(bool includeInactive) where T : Behaviour =>
            includeInactive ? Child as T : null;
        public int GetInstanceID() => Id;
    }
    internal class Behaviour
    {
        public GameObject gameObject = new();
        public bool isActiveAndEnabled = true;
        public Transform transform = new();
    }
    internal sealed class Transform { public Vector position; }
    internal readonly record struct Vector(float x);
    internal sealed class SpriteRenderer { public bool enabled = true; }
}

internal static class Level { public static bool _isGenerating_k__BackingField; }
internal sealed class Portal : Behaviour
{
    public enum Type { Regular, Cliff, Dock }
    public enum State { Open, Closed, Crumbled, Rebuilding, Passable, Destroyed }
    public Type type;
    public State _state_k__BackingField;
}
internal sealed class Boat : Behaviour
{
    public enum State { Pushing, WaitingForPlayer, WaitingForPassengers, Sailing }
    public State _state_k__BackingField;
}
internal sealed class PayableBoat : Behaviour { public Boat _boat = null!; }
internal sealed class Shipyard : Behaviour;
internal sealed class Lighthouse : Behaviour;
internal sealed class Castle : Behaviour;
internal sealed class Campfire : Behaviour;
internal sealed class BeggarCamp : Behaviour;
internal sealed class CitizenHousePayable : Behaviour;
internal sealed class GreedBuybackTrader : Behaviour;
internal sealed class GreedGemTrader : Behaviour;
internal sealed class DogSpawn : Behaviour { public bool _clientDogFreed; public SpriteRendererFX trappedDog = new(); }
internal sealed class SpriteRendererFX : Behaviour { public SpriteRenderer? _renderer = new(); }
internal sealed class Merchant : Behaviour;
internal sealed class MerchantSpawner : Behaviour { public bool _hasSpawned; }
internal enum CurrencyType { Coins, Gems, Crown, Skulls, Shades, Merchandise, Candle, Egg }
internal sealed class Chest : Behaviour { public CurrencyType currencyType; public bool _wasTriggered; }
internal sealed class PayableGemChest : Behaviour { public bool disableGemStorage; }
internal sealed class BoarSpawnGroup : Behaviour { public bool _spawnedBoar; public Boar? spawnedBoar; }
internal sealed class Boar : Behaviour { public Damageable? _damageable; }
internal sealed class Damageable { public bool _isDead_k__BackingField; }
internal sealed class PayableBush : Behaviour;
internal sealed class Farmhouse : Behaviour { public bool isStable; }
internal enum TechnologyAge { None, Wood, Stone, Iron }
internal sealed class EraUpgradeBuilding : Behaviour { public TechnologyAge techAge; }
internal sealed class PayableUpgrade : Behaviour { public GameObject? nextPrefab; }
internal sealed class Statue : Behaviour
{
    public enum Deity { Archer, Worker, Knight, Farmer, Time, Pike, Javelin, Total }
    public Deity deity;
}
internal sealed class TimeStatue : Behaviour
{
    public enum Status { CastleBuildLocked, Activated, Destroyed }
    public Status status;
}
internal sealed class Hermit : Behaviour
{
    public enum HermitType { Horse, Horn, Ballista, Baker, Knight, Persephone, Fire, Demolisher, Total }
    public HermitType _hermitType;
    public object? _playerPassengerTo;
}
internal sealed class Cabin : Behaviour { public Hermit.HermitType hermitType; }
internal enum SteedType
{
    INVALID = -1, Bear, P1Griffin, Lizard, Reindeer, Spookyhorse, Stag, Unicorn, P1Warhorse, P1Default,
    P2Default, HorseStamina, HorseBurst, HorseFast, P1Wolf, Trap, Barrier, Bloodstained, P2Wolf, P2Griffin,
    P2Warhorse, P2Stag, Gullinbursti, Sleipnir, Reindeer_Norselands, CatCart, Kelpie, DayNight, P2Kelpie,
    P2Reindeer_Norselands, Hippocampus, Cerberus, Spider, TheChariotDay, TheChariotNight, Pegasus, Donkey,
    MolossianHound, Chimera, RainbowPony, Camel, Crocodile, LargeBlackCat, Scarab, Scorpion, ChariotEgypt,
    SkeletonHorse, Total
}
internal sealed class Steed : Behaviour { public SteedType steedType; public object? _Rider_k__BackingField; }
internal sealed class SteedSpawn : Behaviour
{
    public Steed[]? steeds;
    public bool isSpawning, _clientsideHasSpawned, hideAfterSpawn;
    public SpriteRenderer? _spriteRenderer;
}
internal enum MonarchType { Miriam, Gebel, Alfred, Zangetsu }
internal sealed class UnlockNewRulerStatue : Behaviour
{
    public enum Status { Locked, WaitingForArcher, Free, Unlocked }
    public Status _status_k__BackingField;
    public MonarchType _rulerToUnlock_k__BackingField;
}
internal sealed class ChangeRulerShop : Behaviour;
internal sealed class ChangeItemOfPowerShop : Behaviour;
internal static class ItemOfPower
{
    public enum ItemType
    {
        None, ThorItem, HelItem, HeimdalItem, LokiItem, HephaestusHammer, HermesStaff, ArtemisBow,
        MedusaShield, StaffOfRa, BookOfTheDead, FlailOfAnubus, ScepterOfKhonsu, Total
    }
}
internal sealed class ItemOfPowerReward : Behaviour { public bool _collected; public ItemOfPower.ItemType _rewardType; }
internal class PuzzleController : Behaviour { public int _State_k__BackingField; }
internal sealed class ThorPuzzleController : PuzzleController { public enum ThorPuzzleState { HammerTaken = 2 } }
internal sealed class HeimdallPuzzleController : PuzzleController { public enum HeimdallPuzzleControllerState { HornPickedUp = 2 } }
internal sealed class HelPuzzleController : PuzzleController { public enum HelPuzzleState { ItemPickedUp = 2 } }
internal sealed class LokiPuzzle : Behaviour
{
    public enum PuzzleState { StaffPickedUp = 5 }
    public PuzzleState puzzleState;
}
internal sealed class HeimdalPortal : Behaviour;
internal sealed class Oracle : Behaviour;
internal sealed class CerberusPuzzleController : PuzzleController
{
    public enum CerberusPuzzleControllerState { NotStarted, NotSolved, Solved, CerberusSpawned }
}
internal sealed class ChariotPuzzleController : PuzzleController;
internal sealed class ArtemisCage : Behaviour;
internal sealed class PersephoneCage : Behaviour { public GameObject? _questComplete; }
internal sealed class TrojanHorse : Behaviour;
internal sealed class MtOlympusGates : Behaviour;
internal sealed class PayableCrownStatue : Behaviour { public bool _isCrownPaid; }
internal sealed class HephaestusForge : Behaviour;
internal sealed class HermesDock : Behaviour;
internal sealed class MtOlympusStatue : Behaviour;
internal sealed class DuatStone : Behaviour;
internal sealed class DuatKeyPuzzleController : Behaviour;
internal sealed class SphinxPuzzleController : Behaviour { public bool _hasGivenGemReward; }
internal sealed class OsirisIsisAltar : Behaviour;
internal sealed class SobekAlter : Behaviour;
internal sealed class AnubisStatue : Behaviour;
internal sealed class PillarOfTheDead : Behaviour;
internal sealed class BataBull : Behaviour { public Damageable? _damageable; }
internal sealed class BataPillar : Behaviour;
internal sealed class BataUnbuiltPillar : Behaviour;
internal sealed class ApeshCave : Behaviour;
