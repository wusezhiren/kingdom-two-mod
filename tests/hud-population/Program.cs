using KingdomThreeIslands.Adapters;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

const string unavailable = "人口未能统计";
int checks = 0;
void Check(bool ok, string reason)
{
    if (!ok) throw new Exception(reason);
    checks++;
}
bool Unknown(int scene = 7) => CampaignPopulation.Read(scene).SequenceEqual([unavailable]);

SceneManager.Active = new(7);
Check(CampaignPopulation.Read(7).SequenceEqual([
    "本岛人口 0  平民 0  工匠 0  农夫 0",
    "弓手 0  长矛 0  侍从及骑士 0  狂战 0",
    "民兵 0  忍者 0  标枪 0  马夫 0"
]), "empty island");
var militiaman = new WarriorPeasant(10);
Object.Roles = [
    new Worker(1), new Worker(1), new Archer(2), new Farmer(3), new Peasant(4),
    new Pikeman(5), new Knight(6), new Berserker(7), new Ninja(8), new JavelinThrower(9),
    militiaman, new StableKeeper(11), new Worker(7), new Worker(12), new Peasant(13),
    new Archer(14) { gameObject = new(14) { activeInHierarchy = false } },
    new Archer(15) { isActiveAndEnabled = false },
    new Worker(16) { gameObject = new(16) { scene = new(8) } },
    new Knight(17) { _damageable = new() { _isDead_k__BackingField = true } },
    new Beggar(18), new WarriorGhost(19)
];
string[] expected = [
    "本岛人口 13  平民 2  工匠 2  农夫 1",
    "弓手 1  长矛 1  侍从及骑士 1  狂战 1",
    "民兵 1  忍者 1  标枪 1  马夫 1"
];
Check(CampaignPopulation.Read(7).SequenceEqual(expected), "DLC roles and duplicates");
Array.Reverse(Object.Roles);
Check(CampaignPopulation.Read(7).SequenceEqual(expected), "scene scan order");
var full = Object.Roles;
Object.Roles = [new GreedArcher(1), new GreedKnight(2), new AnubisWarriorEnemy(3),
    new WarriorGhostGreece(4), new HermesShade(5), new ShadufWorker(6)];
Check(CampaignPopulation.Read(7)[0] == "本岛人口 0  平民 0  工匠 0  农夫 0", "enemy, quest and summoned units");
Object.Roles = [new Ninja(1), new Peasant(1), new Worker(2), new Archer(3)];
Check(CampaignPopulation.Read(7).SequenceEqual([
    "本岛人口 3  平民 0  工匠 1  农夫 0",
    "弓手 1  长矛 0  侍从及骑士 0  狂战 0",
    "民兵 0  忍者 1  标枪 0  马夫 0"
]), "Shogun ninja transition");
Object.Roles = [new JavelinThrower(1), new Peasant(1), new Archer(2), new JavelinThrower(2) { isActiveAndEnabled = false },
    new WarriorPeasant(3), new Berserker(4), new WarriorGhost(5)];
Check(CampaignPopulation.Read(7).SequenceEqual([
    "本岛人口 4  平民 0  工匠 0  农夫 0",
    "弓手 1  长矛 0  侍从及骑士 0  狂战 1",
    "民兵 1  忍者 0  标枪 1  马夫 0"
]), "militia, berserkers, javelins and disabled roles");
Object.Roles = full;
Check(Unknown(0) && Unknown(8), "wrong scene");
SceneManager.Active = new(7, false);
Check(Unknown(), "not loaded");
SceneManager.Active = new(7, true, false);
Check(Unknown(), "invalid scene");
SceneManager.Active = new(7);
Object.Scan = type => { if (type == typeof(Farmer)) SceneManager.Active = new(8); };
Check(Unknown(), "active scene changed during scan");
Object.Scan = null;
Check(CampaignPopulation.Read(8)[0] == "本岛人口 1  平民 0  工匠 1  农夫 0", "scene transition");
SceneManager.Active = new(7);
Object.Scan = type => { if (type == typeof(Knight)) throw new InvalidOperationException("sensitive"); };
Check(Unknown(), "partial result rejected");
Object.Scan = null;
militiaman._damageable = null;
Check(Unknown(), "missing life state");
Object.Roles = [new Worker(0)];
Check(Unknown(), "invalid game object identity");
var cases = new (string Label, Func<int, Behaviour> NewRole, Func<Behaviour, Damageable> Health)[]
{
    ("平民", id => new Peasant(id), x => ((Resident)x)._damageable!),
    ("工匠", id => new Worker(id), x => ((Resident)x)._damageable!),
    ("农夫", id => new Farmer(id), x => ((Resident)x)._damageable!),
    ("弓手", id => new Archer(id), x => ((Resident)x)._damageable!),
    ("长矛", id => new Pikeman(id), x => ((Resident)x)._damageable!),
    ("侍从及骑士", id => new Knight(id), x => ((Resident)x)._damageable!),
    ("狂战", id => new Berserker(id), x => ((Berserker)x).damageable!),
    ("民兵", id => new WarriorPeasant(id), x => ((Resident)x)._damageable!),
    ("忍者", id => new Ninja(id), x => ((Resident)x)._damageable!),
    ("标枪", id => new JavelinThrower(id), x => ((Resident)x)._damageable!),
    ("马夫", id => new StableKeeper(id), x => ((StableKeeper)x).damageable!)
};
foreach (var (label, newRole, health) in cases)
{
    bool Show(int count, int persons)
    {
        var rows = CampaignPopulation.Read(7);
        return rows[0].StartsWith($"本岛人口 {persons}  ", StringComparison.Ordinal) &&
            string.Join("  ", rows).Split("  ").Contains($"{label} {count}");
    }
    var p = newRole(1);
    var q = newRole(2);
    Object.Roles = [p];
    Check(Show(1, 1), $"{label}: assigned a role");
    Object.Roles = [p, q, newRole(1)];
    Check(Show(2, 2), $"{label}: count distinct residents once");
    Object.Roles = [p, q];
    health(p)._isDead_k__BackingField = true;
    Check(Show(1, 1), $"{label}: defeated unit removed");
    q.gameObject.scene = new(8);
    Check(Show(0, 0), $"{label}: next scene is excluded");
}
Console.WriteLine($"PASS: {checks} population checks across roles, duplicates, other scenes, exceptions and transitions");

namespace UnityEngine.SceneManagement
{
    internal readonly record struct Scene(int handle, bool isLoaded = true, bool Valid = true)
    {
        public bool IsValid() => Valid;
    }
    internal static class SceneManager
    {
        public static Scene Active;
        public static Scene GetActiveScene() => Active;
    }
}
namespace UnityEngine
{
    internal enum FindObjectsInactive { Exclude }
    internal enum FindObjectsSortMode { None }
    internal static class Object
    {
        public static Behaviour[] Roles = [];
        public static Action<Type>? Scan;
        public static T[] FindObjectsByType<T>(FindObjectsInactive _, FindObjectsSortMode __)
        {
            Scan?.Invoke(typeof(T));
            return Roles.OfType<T>().ToArray();
        }
    }
    internal sealed class GameObject(int id)
    {
        public Scene scene = new(7);
        public bool activeInHierarchy = true;
        public int GetInstanceID() => id;
    }
    internal class Behaviour(int id)
    {
        public GameObject gameObject = new(id);
        public bool isActiveAndEnabled = true;
    }
}
internal sealed class Damageable { public bool _isDead_k__BackingField; }
internal class Resident(int id) : Behaviour(id) { public Damageable? _damageable = new(); }
internal class Peasant(int id) : Resident(id);
internal class WarriorPeasant(int id) : Peasant(id);
internal class Worker(int id) : Resident(id);
internal class Farmer(int id) : Resident(id);
internal class Archer(int id) : Resident(id);
internal class Knight(int id) : Resident(id);
internal class Pikeman(int id) : Resident(id);
internal class JavelinThrower(int id) : Resident(id);
internal class Ninja(int id) : Resident(id);
internal class Berserker(int id) : Behaviour(id) { public Damageable? damageable = new(); }
internal class StableKeeper(int id) : Behaviour(id) { public Damageable? damageable = new(); }
internal class Beggar(int id) : Behaviour(id);
internal class WarriorGhost(int id) : Behaviour(id);
internal sealed class WarriorGhostGreece(int id) : WarriorGhost(id);
internal sealed class HermesShade(int id) : Behaviour(id);
internal sealed class ShadufWorker(int id) : Behaviour(id);
internal class Enemy(int id) : Behaviour(id);
internal sealed class GreedArcher(int id) : Enemy(id);
internal sealed class GreedKnight(int id) : Enemy(id);
internal sealed class AnubisWarriorEnemy(int id) : Enemy(id);
