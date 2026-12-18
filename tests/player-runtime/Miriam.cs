using UnityEngine;
internal sealed class RuntimeAnimatorController { }
internal sealed class AnimationEventBroadcaster { }

internal sealed class Pool
{
    internal static readonly Dictionary<GameObject, Pool> Registry = [];
    internal static Pool? GetPoolFromPrefabAsset(GameObject prefab) => Registry.GetValueOrDefault(prefab);
}

internal sealed class PoolManager
{
    internal bool isActiveAndEnabled = true;
    internal int created;
    internal void CreatePoolFor(GameObject prefab)
    {
        Pool.Registry.Add(prefab, new());
        created++;
    }
}
namespace Assets.Scripts.Rulers
{
    internal sealed class MiriamRulerAbility : RulerAbility
    {
        public GameObject? torchObject;
        public AnimationEventBroadcaster? _recoverEventBroadcaster;
        public Animator torchAnimator = new();
        public RuntimeAnimatorController altAnimator = new(), altTorchAnimator = new(),
            originalAnimation = new(), originalTorchAnimation = new();
        public GameObject icePillar = new("ice") { scene = new(0) };
        public object? abilityCooldownRoutine;
        public bool isCooldownAnimationOver = true;
        public int effects, indicatorsStopped;
        public bool simulate = false;
        public void SetupRulerTorch(GameObject torch)
        {
            torchObject = torch;
            _recoverEventBroadcaster = torch.GetComponent<AnimationEventBroadcaster>();
        }
        public void StopCoroutine(object routine)
        {
            if (routine != abilityCooldownRoutine) throw new InvalidOperationException();
        }
        public void StopAbilityOnCooldownIndicator() => indicatorsStopped++;
        public override bool CanActivate() => base.CanActivate() && isCooldownAnimationOver;
        public override void Activate()
        {
            base.Activate();
            if (!simulate) return;
            if (Pool.GetPoolFromPrefabAsset(icePillar) != null && torchObject != null) effects++;
            nextActivationTime = Time.timeSinceLevelLoad + 8;
            abilityCooldownRoutine = new();
            isCooldownAnimationOver = false;
        }
    }
}
