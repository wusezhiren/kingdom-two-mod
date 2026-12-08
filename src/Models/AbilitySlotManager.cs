using KingdomThreeIslands.Core;
using UnityEngine;

namespace KingdomThreeIslands.Models;

/// <summary>定义技能槽处理器扩展契约。</summary>
public interface IAbilitySlotHandler
{
    AbilitySlotType SlotType { get; }
    AbilitySlotSnapshot CaptureSnapshot(float currentTime);
    bool CanTrigger(float currentTime);
    bool TryTrigger();
}

/// <summary>维护三个能力槽位的当前绑定快照。</summary>
public sealed class AbilitySlotManager
{
    private static readonly AbilitySlotType[] SlotOrder = { AbilitySlotType.CharacterQ, AbilitySlotType.SteedW, AbilitySlotType.ArtifactE };
    private readonly Dictionary<AbilitySlotType, IAbilitySlotHandler> _handlers = new();
    /// <summary>注册或替换指定槽位处理器。</summary>
    public void Register(IAbilitySlotHandler handler) => _handlers[handler.SlotType] = handler;
    /// <summary>移除指定槽位处理器。</summary>
    public void Unregister(AbilitySlotType slot) => _handlers.Remove(slot);
    /// <summary>仅在槽位仍绑定指定实例时移除，避免旧组件卸载新组件绑定。</summary>
    public void Unregister(AbilitySlotType slot, object owner)
    {
        if (_handlers.TryGetValue(slot, out var handler) && handler is GameAbilitySlotHandler gameHandler &&
            InteropAccessor.SameNativeObject(gameHandler.Owner, owner))
            _handlers.Remove(slot);
    }
    internal IAbilitySlotHandler? GetHandler(AbilitySlotType slot) => _handlers.GetValueOrDefault(slot);

    /// <summary>捕获三个槽位的当前状态。</summary>
    public IReadOnlyList<AbilitySlotSnapshot> Capture(float time)
    {
        var snapshots = new AbilitySlotSnapshot[SlotOrder.Length];
        for (var i = 0; i < SlotOrder.Length; i++)
        {
            var slot = SlotOrder[i];
            snapshots[i] = _handlers.TryGetValue(slot, out var handler) ? handler.CaptureSnapshot(time) : Empty(slot);
        }
        return snapshots;
    }
    /// <summary>在允许输入且技能可用时转发触发请求。</summary>
    public bool TryTrigger(AbilitySlotType slot, float time, bool enabled) => enabled && _handlers.TryGetValue(slot, out var handler) && handler.CanTrigger(time) && handler.TryTrigger();
    private static AbilitySlotSnapshot Empty(AbilitySlotType slot) => new() { Slot = slot, KeyLabel = slot switch { AbilitySlotType.CharacterQ => "Q", AbilitySlotType.SteedW => "W", _ => "E" }, AbilityName = "", IsEquipped = false };
}

/// <summary>将真实游戏能力实例适配为纯模型的槽位契约。</summary>
public sealed class GameAbilitySlotHandler : IAbilitySlotHandler
{
    private readonly Func<bool> _canActivate;
    private readonly Action _activate;
    private readonly InteropAccessor _interop;
    private readonly Func<bool>? _isActive;
    private readonly Func<bool>? _canCancel;
    private readonly Action? _cancel;
    private readonly string _nativeName;

    /// <summary>创建指定能力组件的安全触发适配器。</summary>
    public GameAbilitySlotHandler(AbilitySlotType slot, Component owner, string name, float cooldown, float nextActivationTime,
        Func<bool> canActivate, Action activate, InteropAccessor interop, string? displayName = null,
        Func<bool>? isActive = null, Func<bool>? canCancel = null, Action? cancel = null)
    {
        SlotType = slot;
        Owner = owner;
        _nativeName = name;
        AbilityName = string.IsNullOrEmpty(displayName) ? name : displayName;
        Cooldown = cooldown;
        NextActivationTime = nextActivationTime;
        _canActivate = canActivate;
        _activate = activate;
        _interop = interop;
        _isActive = isActive;
        _canCancel = canCancel;
        _cancel = cancel;
    }

    public AbilitySlotType SlotType { get; }
    public Component Owner { get; }
    public string AbilityName { get; }
    public float Cooldown { get; }
    public float NextActivationTime { get; }
    public AbilitySlotSnapshot CaptureSnapshot(float currentTime)
    {
        var cooldown = ReadCooldown();
        var remaining = Math.Max(0f, ReadNextActivationTime() - currentTime);
        var isEquipped = InteropAccessor.IsAlive(Owner);
        return new AbilitySlotSnapshot
        {
            Slot = SlotType,
            KeyLabel = SlotType switch { AbilitySlotType.CharacterQ => "Q", AbilitySlotType.SteedW => "W", _ => "E" },
            AbilityName = isEquipped ? AbilityName : string.Empty,
            IsEquipped = isEquipped,
            IsActive = isEquipped && Probe(_isActive),
            CooldownTotal = cooldown,
            CooldownRemaining = remaining,
            NormalizedProgress = cooldown <= 0f ? 1f : Math.Clamp(1f - remaining / cooldown, 0f, 1f)
        };
    }

    public bool CanTrigger(float currentTime) => InteropAccessor.IsAlive(Owner) &&
        (Probe(_canCancel) || currentTime >= ReadNextActivationTime() && Probe(_canActivate));

    public bool TryTrigger()
    {
        if (!InteropAccessor.IsAlive(Owner)) return false;
        try
        {
            if (_canCancel?.Invoke() == true && _cancel is not null) _cancel();
            else _activate();
            return true;
        }
        catch (Exception exception)
        {
            _interop.WarnOnce("Ability." + _nativeName, exception.Message);
            return false;
        }
    }

    private bool Probe(Func<bool>? predicate)
    {
        try { return predicate?.Invoke() ?? false; }
        catch (Exception exception)
        {
            _interop.WarnOnce("Ability." + _nativeName, exception.Message);
            return false;
        }
    }

    private float ReadCooldown()
    {
        if (!InteropAccessor.IsAlive(Owner)) return Cooldown;
        return Owner switch
        {
            RulerAbility ruler => ruler.cooldown,
            SteedAbility steed => steed._cooldown,
            _ => _interop.Read(Owner, SlotType == AbilitySlotType.SteedW ? "_cooldown" : "cooldown", Cooldown)
        };
    }

    private float ReadNextActivationTime()
    {
        if (!InteropAccessor.IsAlive(Owner)) return NextActivationTime;
        return Owner switch
        {
            RulerAbility ruler => ruler.nextActivationTime,
            SteedAbility steed => steed._nextActivationTime,
            _ => _interop.Read(Owner, SlotType == AbilitySlotType.SteedW ? "_nextActivationTime" : "nextActivationTime", NextActivationTime)
        };
    }
}
