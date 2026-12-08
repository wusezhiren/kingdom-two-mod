using System.Reflection;
using BepInEx.Logging;
using Il2CppInterop.Runtime.InteropTypes;

namespace KingdomThreeIslands.Core;

/// <summary>缓存动态成员访问器，并将版本不匹配安全降级为默认值。</summary>
public sealed class InteropAccessor
{
    private readonly ManualLogSource _log;
    private readonly HashSet<string> _warned = new();
    private readonly Dictionary<(Type, string, bool), MemberInfo?> _members = new();

    /// <summary>创建访问器并关联英文日志源。</summary>
    public InteropAccessor(ManualLogSource log) => _log = log;

    /// <summary>读取字段或属性并在失败时返回默认值。</summary>
    public T Read<T>(object? instance, string name, T fallback = default!)
    {
        if (!IsAlive(instance)) return fallback;
        var member = ResolveMember(instance!.GetType(), name, isStatic: false);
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
        var member = ResolveMember(type, name, isStatic: true);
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
        var type = instance!.GetType();
        var member = ResolveMember(type, name, isStatic: false);
        var targetType = member switch
        {
            FieldInfo field => field.FieldType,
            PropertyInfo { CanWrite: true } property => property.PropertyType,
            _ => null
        };
        if (targetType is null) return false;

        var valueType = Nullable.GetUnderlyingType(targetType) ?? targetType;
        value = value switch
        {
            float number when valueType == typeof(int) => (int)MathF.Round(number),
            int number when valueType == typeof(float) => (float)number,
            _ => value
        };
        if (value is not null && !valueType.IsInstanceOfType(value)) return false;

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
            WarnOnce(type.Name + "." + name, exception.Message);
            return false;
        }
    }

    private MemberInfo? ResolveMember(Type type, string name, bool isStatic)
    {
        var key = (type, name, isStatic);
        if (_members.TryGetValue(key, out var member)) return member;

        var flags = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic |
            (isStatic ? BindingFlags.Static : BindingFlags.Instance);
        for (var current = type; current is not null; current = current.BaseType)
        {
            member = current.GetProperties(flags).FirstOrDefault(property =>
                property.Name == name && property.GetIndexParameters().Length == 0)
                ?? (MemberInfo?)current.GetField(name, flags);
            if (member is not null) break;
        }
        _members[key] = member;
        return member;
    }

    /// <summary>检查 Unity 与 IL2CPP 对象是否仍然有效。</summary>
    public static bool IsAlive(object? obj)
    {
        if (obj is null) return false;
        if (obj is UnityEngine.Object unityObject) return unityObject != null;
        if (obj is Il2CppObjectBase il2CppObject) return il2CppObject.Pointer != IntPtr.Zero;
        return true;
    }

    /// <summary>比较两个包装器是否指向同一个原生对象。</summary>
    public static bool SameNativeObject(object? left, object? right)
    {
        if (ReferenceEquals(left, right)) return true;
        if (!IsAlive(left) || !IsAlive(right)) return false;
        if (left is Il2CppObjectBase leftIl2Cpp && right is Il2CppObjectBase rightIl2Cpp)
            return leftIl2Cpp.Pointer == rightIl2Cpp.Pointer;
        if (left is UnityEngine.Object leftUnity && right is UnityEngine.Object rightUnity)
            return leftUnity == rightUnity;
        return Equals(left, right);
    }

    /// <summary>获取存活对象的原生类名，其他对象使用托管类名。</summary>
    public static string GetNativeTypeName(object? obj)
    {
        if (obj is Il2CppObjectBase il2Cpp && IsAlive(il2Cpp))
            return il2Cpp.TryCast<Il2CppSystem.Object>()?.GetIl2CppType()?.Name ?? obj.GetType().Name;
        return obj?.GetType().Name ?? string.Empty;
    }

    /// <summary>为缺失成员输出一次英文告警。</summary>
    public void WarnOnce(string key, string detail)
    {
        if (_warned.Add(key)) _log.LogWarning($"Interop member '{key}' is unavailable. {detail}");
    }
}
