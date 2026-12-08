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
    private readonly Dictionary<AbilitySlotType, IAbilitySlotHandler> _handlers = new();
    /// <summary>注册或替换指定槽位处理器。</summary>
    public void Register(IAbilitySlotHandler handler) => _handlers[handler.SlotType] = handler;
    /// <summary>移除指定槽位处理器。</summary>
    public void Unregister(AbilitySlotType slot) => _handlers.Remove(slot);
    /// <summary>仅在槽位仍绑定指定实例时移除，避免旧组件卸载新组件绑定。</summary>
    public void Unregister(AbilitySlotType slot, object owner)
    {
        if (_handlers.TryGetValue(slot, out var handler) && handler is GameAbilitySlotHandler gameHandler && ReferenceEquals(gameHandler.Owner, owner))
            _handlers.Remove(slot);
    }
    /// <summary>捕获三个槽位的当前状态。</summary>
    public IReadOnlyList<AbilitySlotSnapshot> Capture(float time) => Enum.GetValues<AbilitySlotType>().Select(slot => _handlers.TryGetValue(slot, out var handler) ? handler.CaptureSnapshot(time) : Empty(slot)).ToArray();
    /// <summary>在实验开关启用后转发触发请求。</summary>
    public bool TryTrigger(AbilitySlotType slot, float time, bool enabled) => enabled && _handlers.TryGetValue(slot, out var handler) && handler.CanTrigger(time) && handler.TryTrigger();
    private static AbilitySlotSnapshot Empty(AbilitySlotType slot) => new() { Slot = slot, KeyLabel = slot switch { AbilitySlotType.CharacterQ => "Q", AbilitySlotType.SteedW => "W", _ => "E" }, AbilityName = "", IsEquipped = false };
}

/// <summary>将真实游戏能力实例适配为纯模型的槽位契约。</summary>
public sealed class GameAbilitySlotHandler : IAbilitySlotHandler
{
    private readonly Func<bool> _canActivate;
    private readonly Action _activate;
    private readonly KingdomThreeIslands.Core.InteropAccessor _interop;

    /// <summary>创建指定能力组件的安全触发适配器。</summary>
    public GameAbilitySlotHandler(AbilitySlotType slot, UnityEngine.Component owner, string name, float cooldown, float nextActivationTime, Func<bool> canActivate, Action activate, KingdomThreeIslands.Core.InteropAccessor interop)
    { SlotType = slot; Owner = owner; AbilityName = name; Cooldown = cooldown; NextActivationTime = nextActivationTime; _canActivate = canActivate; _activate = activate; _interop = interop; }

    public AbilitySlotType SlotType { get; }
    public UnityEngine.Component Owner { get; }
    public string AbilityName { get; }
    public float Cooldown { get; }
    public float NextActivationTime { get; }
    public AbilitySlotSnapshot CaptureSnapshot(float currentTime)
    {
        var cooldown = ReadCooldown();
        var remaining = Math.Max(0f, ReadNextActivationTime() - currentTime);
        return new AbilitySlotSnapshot { Slot = SlotType, KeyLabel = SlotType switch { AbilitySlotType.CharacterQ => "Q", AbilitySlotType.SteedW => "W", _ => "E" }, AbilityName = AbilityName, IsEquipped = KingdomThreeIslands.Core.InteropAccessor.IsAlive(Owner), CooldownTotal = cooldown, CooldownRemaining = remaining, NormalizedProgress = cooldown <= 0 ? 1f : Math.Clamp(1f - remaining / cooldown, 0f, 1f) };
    }
    public bool CanTrigger(float currentTime) => KingdomThreeIslands.Core.InteropAccessor.IsAlive(Owner) && currentTime >= ReadNextActivationTime() && _canActivate();
    public bool TryTrigger()
    {
        if (!KingdomThreeIslands.Core.InteropAccessor.IsAlive(Owner)) return false;
        try { _activate(); return true; }
        catch (Exception exception) { _interop.WarnOnce("Ability." + AbilityName, exception.Message); return false; }
    }

    private float ReadCooldown() => _interop.Read(Owner, SlotType == AbilitySlotType.SteedW ? "_cooldown" : "cooldown", Cooldown);
    private float ReadNextActivationTime() => _interop.Read(Owner, SlotType == AbilitySlotType.SteedW ? "_nextActivationTime" : "nextActivationTime", NextActivationTime);
}
