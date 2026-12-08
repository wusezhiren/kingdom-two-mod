using System;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;
using KingdomThreeIslands.Presenters;
using KingdomThreeIslands.Patches;

namespace KingdomThreeIslands.Core;

/// <summary>将 Unity 生命周期回调转发至托管 Presenter。</summary>
public sealed class ModRuntimeHost : MonoBehaviour
{
    private static HudPresenter? _presenter;

    /// <summary>构造 IL2CPP 注入实例。</summary>
    public ModRuntimeHost(IntPtr ptr) : base(ptr) { }
    /// <summary>注册 IL2CPP 类型并绑定 Presenter。</summary>
    public static void Initialize(HudPresenter presenter)
    {
        ClassInjector.RegisterTypeInIl2Cpp<ModRuntimeHost>();
        _presenter = presenter;
    }
    /// <summary>转发 Unity 每帧更新。</summary>
    public void Update()
    {
        ClassicBlockInjector.TickPendingBackfill();
        _presenter?.Update();
    }
    /// <summary>转发 Unity IMGUI 绘制阶段。</summary>
    public void OnGUI() => _presenter?.OnGUI();
}
