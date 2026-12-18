using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace KingdomThreeIslands.Adapters;

// 在主线程按 HUD 的低频刷新周期读取。只统计当前岛的常住职业，排除难民和临时召唤。
internal static class CampaignPopulation
{
    internal static string[] Read(int sceneHandle)
    {
        bool Here()
        {
            var scene = SceneManager.GetActiveScene();
            return sceneHandle != 0 && scene.handle == sceneHandle && scene.IsValid() && scene.isLoaded;
        }

        try
        {
            if (!Here()) return ["人口未能统计"];
            var seen = new HashSet<int>();
            int Count<T>(Func<T, Damageable?> health) where T : Behaviour
            {
                int count = 0;
                foreach (var role in Object.FindObjectsByType<T>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    if (role == null) throw new InvalidOperationException();
                    var person = role.gameObject;
                    if (person.scene.handle != sceneHandle || !person.activeInHierarchy || !role.isActiveAndEnabled) continue;
                    var life = health(role);
                    if (life == null) throw new InvalidOperationException();
                    if (life._isDead_k__BackingField) continue;
                    int id = person.GetInstanceID();
                    if (id == 0) throw new InvalidOperationException();
                    if (seen.Add(id)) count++;
                }
                return count;
            }

            // WarriorPeasant 继承 Peasant。先统计特殊职业，转职交接时同一对象只算一人。
            int militia = Count<WarriorPeasant>(p => p._damageable);
            int ninja = Count<Ninja>(p => p._damageable);
            int javelins = Count<JavelinThrower>(p => p._damageable);
            int keepers = Count<StableKeeper>(p => p.damageable);
            int berserkers = Count<Berserker>(p => p.damageable);
            int knights = Count<Knight>(p => p._damageable);
            int pikes = Count<Pikeman>(p => p._damageable);
            int archers = Count<Archer>(p => p._damageable);
            int farmers = Count<Farmer>(p => p._damageable);
            int workers = Count<Worker>(p => p._damageable);
            int peasants = Count<Peasant>(p => p._damageable);
            if (!Here()) return ["人口未能统计"];
            return [
                $"本岛人口 {seen.Count}  平民 {peasants}  工匠 {workers}  农夫 {farmers}",
                $"弓手 {archers}  长矛 {pikes}  侍从及骑士 {knights}  狂战 {berserkers}",
                $"民兵 {militia}  忍者 {ninja}  标枪 {javelins}  马夫 {keepers}"
            ];
        }
        catch (Exception) { return ["人口未能统计"]; }
    }
}
