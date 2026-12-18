using UnityEngine;
using UnityEngine.SceneManagement;

namespace UnityEngine.SceneManagement
{
    internal readonly record struct Scene(int handle, bool isLoaded, bool Valid)
    {
        internal bool IsValid() => Valid;
    }
    internal static class SceneManager
    {
        internal static Scene Active = new(7, true, true);
        internal static Scene GetActiveScene() => Active;
    }
}

namespace UnityEngine
{
    internal static class Time { internal static float time = 100f; }
    internal sealed class GameObject
    {
        internal bool activeInHierarchy = true;
        internal Scene scene = new(7, true, true);
    }
    internal class Behaviour
    {
        private static int next;
        internal readonly IntPtr Pointer = new(Interlocked.Increment(ref next));
        internal bool isActiveAndEnabled = true;
        internal GameObject gameObject = new();
    }
}

internal sealed class Player : Behaviour
{
    internal Wallet _wallet_k__BackingField = null!;
    internal Steed _steed = null!;
}

internal sealed class Wallet : Behaviour
{
    internal Player? _playerRef;
    internal int CoinsValue, Gems;
    internal Action? ReadingCoins;
    internal int Coins { get { ReadingCoins?.Invoke(); return CoinsValue; } }
    // Simulate the issue with the previous interop path. Native getters use the
    // currency lookup, not the generic named members the old HUD read.
    internal readonly (int Coins, int Gems) _currencyAmount = (539382144, 539382144);
}

internal sealed class Steed : Behaviour
{
    internal Player _Rider_k__BackingField = null!;
    internal float Stamina, _tiredTimer, PuffThreshold;
    internal bool _puffActive;
    internal Action? ReadingStamina;
    internal float _Stamina_k__BackingField { get { ReadingStamina?.Invoke(); return Stamina; } }
}
