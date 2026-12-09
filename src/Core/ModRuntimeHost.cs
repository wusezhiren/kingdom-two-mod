using System;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;
using KingdomThreeIslands.Patches;
using KingdomThreeIslands.Presenters;

namespace KingdomThreeIslands.Core;

/// <summary>将 Unity 生命周期回调转发至托管 Presenter。</summary>
public sealed class ModRuntimeHost : MonoBehaviour
{
    private static IModPresenter[] _presenters = Array.Empty<IModPresenter>();

    /// <summary>构造 IL2CPP 注入实例。</summary>
    public ModRuntimeHost(IntPtr ptr) : base(ptr) { }
    /// <summary>注册 IL2CPP 类型并绑定 Presenter。</summary>
    public static void Initialize(params IModPresenter[] presenters)
    {
        ClassInjector.RegisterTypeInIl2Cpp<ModRuntimeHost>();
        _presenters = presenters ?? Array.Empty<IModPresenter>();
    }
    public static void Clear() => _presenters = Array.Empty<IModPresenter>();
    /// <summary>转发 Unity 每帧更新。</summary>
    public void Update()
    {
        SandboxCoopHarness.Tick();
        ClassicBlockInjector.TickPendingBackfill();
        RulerPatches.TickSandboxRulers();
        AbilityPatches.TickLocalAbilities();
        ArtifactPatches.TickSandboxArtifacts();
        BuildingInteractionSelfTest.Tick();
        SandboxPaySelfTest.Tick();
        SandboxFeatureSelfTest.Tick();
        foreach (var presenter in _presenters) presenter.Update();
    }
    /// <summary>转发 Unity IMGUI 绘制阶段。</summary>
    public void OnGUI()
    {
        foreach (var presenter in _presenters) presenter.OnGUI();
    }
}
