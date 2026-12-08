using System.Reflection;
using HarmonyLib;
using BepInEx.Logging;
using Il2CppInterop.Runtime.InteropTypes;

namespace KingdomThreeIslands.Core;

/// <summary>缓存动态成员访问器，并将版本不匹配安全降级为默认值。</summary>
public sealed class InteropAccessor
{
    private readonly ManualLogSource _log;
    private readonly HashSet<string> _warned = new();
    private readonly Dictionary<(Type, string), MemberInfo?> _members = new();

    /// <summary>创建访问器并关联英文日志源。</summary>
    public InteropAccessor(ManualLogSource log) => _log = log;

    /// <summary>读取字段或属性并在失败时返回默认值。</summary>
    public T Read<T>(object? instance, string name, T fallback = default!)
    {
        if (!IsAlive(instance)) return fallback;
        var key = (instance!.GetType(), name);
        if (!_members.TryGetValue(key, out var member))
        {
            member = AccessTools.Field(key.Item1, name) ?? (MemberInfo?)AccessTools.Property(key.Item1, name);
            _members[key] = member;
        }
        if (member is null) return fallback;
        try
        {
            var value = member switch { FieldInfo field => field.GetValue(instance), PropertyInfo property => property.GetValue(instance), _ => null };
            return value is T typed ? typed : fallback;
        }
        catch (Exception exception)
        {
            WarnOnce(name, exception.Message);
            return fallback;
        }
    }

    /// <summary>读取指定类型的静态字段或属性。</summary>
    public T ReadStatic<T>(Type type, string name, T fallback = default!)
    {
        var key = (type, name);
        if (!_members.TryGetValue(key, out var member))
        {
            member = AccessTools.Field(type, name) ?? (MemberInfo?)AccessTools.Property(type, name);
            _members[key] = member;
        }
        if (member is null) return fallback;
        try
        {
            var value = member switch { FieldInfo field => field.GetValue(null), PropertyInfo property => property.GetValue(null), _ => null };
            return value is T typed ? typed : fallback;
        }
        catch (Exception exception)
        {
            WarnOnce(type.Name + "." + name, exception.Message);
            return fallback;
        }
    }

    /// <summary>设置字段或属性，供原生调度状态同步使用。</summary>
    public bool Write(object? instance, string name, object? value)
    {
        if (!IsAlive(instance)) return false;
        var key = (instance!.GetType(), name);
        if (!_members.TryGetValue(key, out var member))
        {
            member = AccessTools.Field(key.Item1, name) ?? (MemberInfo?)AccessTools.Property(key.Item1, name);
            _members[key] = member;
        }
        if (member is null) return false;
        try
        {
            switch (member)
            {
                case FieldInfo field: field.SetValue(instance, value); return true;
                case PropertyInfo property when property.CanWrite: property.SetValue(instance, value); return true;
                default: return false;
            }
        }
        catch (Exception exception)
        {
            WarnOnce(key.Item1.Name + "." + name, exception.Message);
            return false;
        }
    }

    /// <summary>检查 Unity 与 IL2CPP 对象是否仍然有效。</summary>
    public static bool IsAlive(object? obj)
    {
        if (obj is null) return false;
        if (obj is UnityEngine.Object unityObject) return unityObject != null;
        if (obj is Il2CppObjectBase il2CppObject) return obj != null && il2CppObject.Pointer != IntPtr.Zero;
        return true;
    }

    /// <summary>为缺失成员输出一次英文告警。</summary>
    public void WarnOnce(string key, string detail)
    {
        if (_warned.Add(key)) _log.LogWarning($"Interop member '{key}' is unavailable. {detail}");
    }
}
