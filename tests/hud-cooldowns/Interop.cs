using UnityEngine;

namespace UnityEngine
{
    internal static class Time { internal static float timeSinceLevelLoad = 100, time = 100; }
    internal sealed class GameObject { internal Scene scene = new(11); }
    internal readonly record struct Scene(int handle);
    internal class Behaviour
    {
        internal readonly GameObject gameObject = new();
        internal bool isActiveAndEnabled = true;
        internal readonly List<Behaviour> Children = [];
        internal Action? During;
        internal T[] GetComponentsInChildren<T>(bool inactive)
        {
            During?.Invoke();
            return Children.OfType<T>().ToArray();
        }
        internal T? TryCast<T>() where T : class => this as T;
        internal Type GetIl2CppType() => GetType();
    }
}

internal sealed class Player : Behaviour
{
    internal Rider _activeRider = new();
    internal Steed _steed = new();
}
internal sealed class Rider : Behaviour;
internal sealed class Steed : Behaviour { internal Player _Rider_k__BackingField = null!; }
internal class RulerAbility : Behaviour
{
    internal Player _player_k__BackingField = null!;
    internal float cooldown, nextActivationTime;
}
internal sealed class MiriamRulerAbility : RulerAbility;
internal class SteedAbility : Behaviour
{
    internal bool _isAutomaticAbility;
    internal Steed _steed = null!;
    internal Player? _rider;
    internal float _cooldown, _nextActivationTime;
}
internal sealed class PushAttackSteedAbility : SteedAbility;
internal sealed class ItemOfPower : Behaviour
{
    internal enum ItemType
    {
        None, ThorItem, HelItem, HeimdalItem, LokiItem, HephaestusHammer, HermesStaff,
        ArtemisBow, MedusaShield, StaffOfRa, BookOfTheDead, FlailOfAnubus, ScepterOfKhonsu, Total
    }
    internal Player _player = null!;
    internal ItemType itemType;
    internal float _itemCooldown, _nextActivationTime;
}
namespace Rulers
{
    internal sealed class ItemBasedRulerAbility : RulerAbility
    {
        internal Rider _rider = null!;
        internal ItemOfPower _itemOfPower = null!;
        internal ItemOfPower.ItemType _CurrentItemType_k__BackingField;
    }
}
