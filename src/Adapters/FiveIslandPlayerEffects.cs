using Assets.Scripts.Rulers;
using UnityEngine;

namespace KingdomThreeIslands.Adapters;

// The classic pool collection does not necessarily include the Dead Lands ice
// prefab. Use its original pool contract and leave spawning to Miriam's animation.
internal static class FiveIslandPlayerEffects
{
    internal static string Stage { get; private set; } = "idle";

#if PROFILE_DRILL
    internal static GameObject IceSource(MiriamRulerAbility ability) =>
        ability.icePillar != null ? ability.icePillar : Resources.Load<GameObject>("Prefabs/Objects/IcePillar");
#endif

    internal static bool Prewarm(GameObject prefab, PoolManager manager)
    {
        Stage = "prefab";
        if (prefab == null) return false;
        Stage = "scene";
        if (prefab.scene.IsValid()) return false;
        Stage = "lookup";
        if (Pool.GetPoolFromPrefabAsset(prefab) != null) return true;
        Stage = "manager";
#if PROFILE_DRILL
        if (manager == null || !manager.gameObject.activeInHierarchy)
            manager = UnityEngine.Object.FindObjectsByType<PoolManager>(FindObjectsInactive.Exclude,
                FindObjectsSortMode.None).SingleOrDefault()!;
        if (manager == null || !manager.gameObject.activeInHierarchy) return false;
#else
        if (manager == null || !manager.isActiveAndEnabled) return false;
#endif
        Stage = "create";
        manager.CreatePoolFor(prefab);
        Stage = "readback";
        return Pool.GetPoolFromPrefabAsset(prefab) != null;
    }

    internal static bool Prepare(MiriamRulerAbility ability, Rider rider)
    {
#if PROFILE_DRILL
        // Start resolves these two non-serialized references on the native rider.
        // The dedicated rider is bound before its first Start. Never edit the asset.
        if (ability == null || rider == null || !rider.gameObject.scene.IsValid() ||
            !ability.transform.IsChildOf(rider.transform)) return false;
        var source = IceSource(ability);
        if (source == null || source.name != "IcePillar" || source.GetComponent<SpriteRenderer>() == null ||
            source.GetComponent<Animator>() == null || !Prewarm(source, Managers._Inst.pools)) return false;
        if (ability.icePillar == null) ability.icePillar = source;
        if (ability.iceWhipEnd == null) ability.iceWhipEnd = rider.transform.Find("IceWhipEnd");
        Stage = "whip";
        if (ability.iceWhipEnd == null || !ability.iceWhipEnd.IsChildOf(rider.transform)) return false;
#else
        if (!Prewarm(ability.icePillar, Managers._Inst.pools)) return false;
#endif
        Stage = "torch";
        var torch = rider.torch;
        if (torch != null && torch.scene.IsValid() && torch.scene.handle == rider.gameObject.scene.handle)
        {
            var broadcaster = torch.GetComponent<AnimationEventBroadcaster>();
            if (broadcaster == null) broadcaster = torch.AddComponent<AnimationEventBroadcaster>();
            if (ability.torchObject == null || ability._recoverEventBroadcaster == null)
                ability.SetupRulerTorch(torch);
        }
        Stage = "ready";
        return true;
    }

    // Only recover a stale indicator after the native deadline and an animation
    // grace period. Never edit cooldown or nextActivationTime. Miriam's stale
    // alternate controller can keep CanCancel true even after the spell expired.
    internal static bool FinishExpiredIndicator(MiriamRulerAbility ability)
    {
        float deadline = ability.nextActivationTime;
        if (ability.isCooldownAnimationOver || !(deadline > 0) || !float.IsFinite(deadline) ||
            !(Time.timeSinceLevelLoad >= deadline + 1.5f)) return false;
        if (ability.CanCancel() && (ability.altAnimator == null || ability.animator == null ||
            ability.animator.runtimeAnimatorController != ability.altAnimator)) return false;
        var routine = ability.abilityCooldownRoutine;
        if (routine != null) ability.StopCoroutine(routine);
        ability.StopAbilityOnCooldownIndicator();
        if (ability.nextActivationTime != deadline) return false;
        ability.abilityCooldownRoutine = null;
        ability.isCooldownAnimationOver = true;
        Restore(ability.animator, ability.altAnimator, ability.originalAnimation);
        Restore(ability.torchAnimator, ability.altTorchAnimator, ability.originalTorchAnimation);
        return true;

        static void Restore(Animator? animator, RuntimeAnimatorController? alternate, RuntimeAnimatorController? original)
        {
            if (animator != null && alternate != null && original != null &&
                animator.runtimeAnimatorController == alternate) animator.runtimeAnimatorController = original;
        }
    }
}
