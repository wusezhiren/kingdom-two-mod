// Memory-only components, with no methods to pay, deliver, change quest state or unlock rewards.
using UnityEngine;
using UnityEngine.SceneManagement;

namespace UnityEngine.SceneManagement
{
    internal readonly record struct Scene(int handle) { public bool IsValid() => handle > 0; }
    internal static class SceneManager { public static Scene GetActiveScene() => new(1); }
}
namespace UnityEngine
{
    internal enum FindObjectsInactive { Include }
    internal enum FindObjectsSortMode { None }
    internal static class Object
    {
        public static T[] FindObjectsByType<T>(FindObjectsInactive inactive, FindObjectsSortMode sort)
            where T : Component => Managers._Inst._level.gameObject.GetComponentsInChildren<T>(true);
    }
    internal abstract class Native
    {
        private static int count;
        public readonly IntPtr Pointer = (IntPtr)Interlocked.Increment(ref count);
    }
    internal class Component : Native
    {
        public GameObject gameObject = null!;
        public Transform transform => gameObject.transform;
        public bool isActiveAndEnabled => gameObject.activeInHierarchy;
    }
    internal sealed class Transform(GameObject? parentObject)
    {
        public Transform? parent = parentObject?.transform;
        public (float x, float y) localPosition { get; set; }
        public bool IsChildOf(Transform target) => this == target || parent?.IsChildOf(target) == true;
    }
    internal sealed class GameObject(GameObject? parent = null, int sceneId = 0)
    {
        public bool activeSelf = true;
        public bool activeInHierarchy => activeSelf && (parent?.activeInHierarchy ?? true);
        public Scene scene = parent?.scene ?? new Scene(sceneId);
        public readonly Transform transform = new(parent);
        private readonly List<Component> parts = [];
        private readonly List<GameObject> children = [];
        public GameObject Child()
        {
            var o = new GameObject(this);
            children.Add(o);
            return o;
        }
        public void DestroyChild(GameObject obj)
        {
            if (!children.Remove(obj)) throw new InvalidOperationException();
            obj.activeSelf = false;
            IslandSaveData.registeredPersistents.Remove(obj.GetComponent<Persistent>()!);
        }
        public T Add<T>() where T : Component, new()
        {
            var value = new T { gameObject = this };
            parts.Add(value);
            return value;
        }
        public T? GetComponent<T>() where T : Component => parts.OfType<T>().FirstOrDefault();
        public T[] GetComponents<T>() where T : Component => parts.OfType<T>().ToArray();
        public T[] GetComponentsInChildren<T>(bool inactive) where T : Component =>
            parts.OfType<T>().Concat(children.Where(c => inactive || c.activeInHierarchy)
                .SelectMany(c => c.GetComponentsInChildren<T>(inactive))).ToArray();
    }
    internal static class Resources
    {
        public static readonly Dictionary<string, GameObject> All = new();
        public static T? Load<T>(string name) where T : class => All.GetValueOrDefault(name) as T;
    }
}

internal enum LevelBlockGroup { MirrorOfRa = 174, StatueOfRa, RaSite }
internal enum PersistMode { CreateObject, RestoreExisting }
internal enum QuestType { FreeRa = 12, Bata }
internal enum CargoType { MirrorOfRa = 6, StatueOfRa }
internal static class ItemOfPower { public enum ItemType { StaffOfRa = 9, Book } }
internal sealed class LevelBlock : Component { public LevelBlockGroup groupOne; }
internal sealed class Level : Component { public static bool isGenerating = false; }
internal sealed class Persistent : Component
{
    public bool persistObject = true;
    public string path = "";
    public PersistMode mode = PersistMode.CreateObject;
    public Persistent? cachedPersistentParent = null;
}
internal sealed class PersistentId : Component { public int _persistentId; }
internal sealed class QuestLocationTag : Component;
internal sealed class PersistentMultiRouter : Component;
internal sealed class RaSiteUpdateLandData : Component;
internal sealed class Collider : Component;
internal class Payable : Component { public bool forceBlockPayment = true; }
internal sealed class PayableComponent : Payable { public Component? _owner; }
internal sealed class CargoData(CargoType type)
{
    public CargoType _cargoType = type;
    public PlayerCargo _cargoPrefab = null!;
    public int ID = type == CargoType.MirrorOfRa ? 12 : 11;
    public bool _usesVariants = false;
}
internal sealed class PlayerCargo : Component { public CargoData _cargoData = null!; }
internal abstract class SaveComponent
{
    public T? TryCast<T>() where T : class => this as T;
}
internal sealed class PlayerCargoCollectorSaveData(int state) : SaveComponent
{
    public int PlayerCargoCollectorState = state;
}
internal sealed class PlayerIslandData(int index, int resource, int variant) : SaveComponent
{
    public int playerId = index, carryingCargoDataID = resource, carryingCargoVariant = variant;
}
internal sealed class PlayerCargoCollector : Component
{
    public static class State { public static int Uncollected = 17, Collected = 31; }
    public SaveComponent? SavedOverride = null;
    public SaveComponent RetrieveData() => SavedOverride ??
        new PlayerCargoCollectorSaveData(IsPlaced ? State.Collected : State.Uncollected);
    public CargoData _expectedCargo = null!;
    public Collider _collectionCollider = null!;
    public PayableComponent _payable = null!;
    public bool IsPlaced;
}
internal sealed class PlayerCargoCollectionProject : Component
{
    public enum CollectionCompletionType { Quest, Other }
    public CollectionCompletionType _completionType = CollectionCompletionType.Quest;
    public QuestType _quesTarget = QuestType.FreeRa;
    public int _gotoQuestStage = 1;
    public bool _completeQuest, IsPlaced;
    public List<PlayerCargoCollector> _collectors = [];
}
internal sealed class ActivationTarget
{
    public enum ActivationMode { GameObject, Sprite }
    public ActivationMode _mode = ActivationMode.GameObject;
    public GameObject _gameObject = null!;
}
internal sealed class TimeWindowPlacementActivator : Component
{
    public Component _placementSource = null!;
    public bool inverted;
    public List<ActivationTarget> _targets = [];
}
internal sealed class TimeWindowTrigger : Component
{
    public float startTime = 12f, endTime = 14.5f;
    public List<Component> _triggerableComponents = [];
}
internal sealed class QuestStepTrigger : Component
{
    public QuestType _questTarget = QuestType.FreeRa;
    public int _questStep = 3;
    public bool _completesQuest = true, _triggerOnEnable = true;
    public Collider _triggerCollider2D = null!;
}
internal sealed class ItemOfPowerReward : Component
{
    public ItemOfPower.ItemType _rewardType = ItemOfPower.ItemType.StaffOfRa;
    public bool _collected;
}
internal sealed class QuestStepEnabler : Component
{
    public bool _triggerOnlyByEvent = true;
    public List<Entry> _entries = [];
    internal sealed class Entry
    {
        public QuestType Quest = QuestType.FreeRa;
        public int Step = 3;
        public bool ExactlyEqual = true, Invert = false;
        public List<GameObject> Targets = [];
    }
}
internal sealed class QuestRewardFailSafe : Component
{
    public QuestType _rewardTiedToQuest = QuestType.FreeRa;
    public bool _requireQuestCompletion = true, _exactlyEqual = true;
    public int _rewardTiedToQuestStep = 3;
    public ItemOfPower.ItemType _rewardToCheck = ItemOfPower.ItemType.StaffOfRa;
}
internal sealed class Player : Component
{
    public enum LockState { Restricted, Locked, Unlocked }
    public int playerId;
    public bool hasLocalAuthority = true, hasCrown = true;
    public Carrier CargoCarrier = new();
    public SaveComponent? SavedOverride = null;
    public SaveComponent Persistent_IBehaviour_RetrieveData() => SavedOverride ??
        new PlayerIslandData(playerId, CargoCarrier.CarryingCargoID, CargoCarrier.CarryingCargoVariant);
    public sealed class Carrier
    {
        public int CarryingCargoVariant = 2;
        public CargoData? CargoData;
        public int? ReportedId = null;
        public CargoType? ReportedType = null;
        public int CarryingCargoID => ReportedId ?? CargoData!.ID;
        public CargoType CarryingCargoType => ReportedType ?? CargoData!._cargoType;
        public bool IsCarryingCargo => CargoData != null;
    }
}
internal static class QuestManager
{
    public static bool started, complete;
    public static int step;
    public static bool GetQuestCompleted(QuestType q) => q == QuestType.FreeRa && complete;
    public static bool GetQuestStarted(QuestType q) => q == QuestType.FreeRa && started;
    public static int GetQuestStep(QuestType q) => q == QuestType.FreeRa ? step : 0;
}
internal static class IslandSaveData
{
    public static bool poppingObjectsToScene, isSavingGame;
    public static HashSet<Persistent> registeredPersistents = [];
}
internal sealed class QuestStatus { public bool completed; public int questState; }
internal sealed class ItemStatus { public Player.LockState lockState = Player.LockState.Restricted; }
internal sealed class CampaignSaveData : Native
{
    public static bool newReignForIslandPostLoss = false;
    public int challengeId = 0, currentLand = 0, maxIslands = 5, biomeIndex = 7;
    public QuestStatus[] questStates = Enumerable.Range(0, 19).Select(_ => new QuestStatus()).ToArray();
    public ItemStatus[] itemOfPowerStatuses = Enumerable.Range(0, 13).Select(_ => new ItemStatus()).ToArray();
    public ItemStatus GetRulerItemStatus(ItemOfPower.ItemType item) => itemOfPowerStatuses[(int)item];
}
internal sealed class GlobalSaveData : Native
{
    public static GlobalSaveData _loaded = new();
    public int _currentChallenge = 0, _currentCampaign = 0;
    public List<CampaignSaveData> campaigns = Enumerable.Range(0, 10).Select(_ => new CampaignSaveData()).ToList();
    public bool TryGetCampaign(int n, int challenge, out CampaignSaveData row)
    {
        row = campaigns[n];
        return challenge == 0;
    }
}
internal sealed class Game
{
    public enum State { Playing, Menu }
    public State state = State.Playing;
    public int currentLand = 0;
    public bool InPlayableState = true;
    public bool IsPlayerControllable(Player player) => player.isActiveAndEnabled;
}
internal sealed class Managers
{
    public static Managers _Inst = new();
    public Level _level = null!;
    public Game game = new();
    public Kingdom kingdom = new();
    public sealed class Kingdom { public Player playerOne = null!, playerTwo = null!; }
}
internal static class BiomeHolder { public const int OakAndBirchBiomeIndex = 7; }
internal static class NetworkBigBoss { public static bool IsOnline, IsClientPresent = false; }
internal static class ProgramDirector
{
    public enum State { RunningGame }
    public static State state = State.RunningGame;
    public static bool reloadingAfterLoadFailure = false;
}
