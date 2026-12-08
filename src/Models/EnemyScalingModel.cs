namespace KingdomThreeIslands.Models;

/// <summary>仅对第三岛新生成敌怪应用一次性血量缩放。</summary>
public sealed class EnemyScalingModel
{
    private readonly HashSet<int> _scaledInstanceIds = new();
    /// <summary>返回符合岛屿规则的血量倍率。</summary>
    public float GetMultiplier(int islandIndex, float configured) => islandIndex == 2 ? Math.Clamp(configured, 0.5f, 10f) : 1f;
    /// <summary>记录实例是否已缩放，防止重复应用倍率。</summary>
    public bool TryMarkScaled(int instanceId) => _scaledInstanceIds.Add(instanceId);
    /// <summary>切岛时清理旧岛实例编号。</summary>
    public void ClearForIslandChange() => _scaledInstanceIds.Clear();
}
