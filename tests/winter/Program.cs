using KingdomThreeIslands.Adapters;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// Simulate observed object transitions. Native season timing and rewards require a live run.
T At<T>(float x, T item) where T : Behaviour
{
    item.gameObject.scene = SceneManager.Active;
    item.transform.position = new(x);
    Object.All.Add(item);
    return item;
}

int checks = 0;
void Expect(params (string Label, float X)[] expected)
{
    var actual = CampaignLandmarks.Read(SceneManager.Active.handle);
    if (actual.Length != expected.Length || expected.Except(actual).Any())
        throw new Exception($"Winter sample {checks + 1} expected [{string.Join(", ", expected)}] got [{string.Join(", ", actual)}]");
    checks++;
}

var bear = At(20, new Steed { steedType = SteedType.Bear });
var golden = At(-10, new Steed { steedType = SteedType.Gullinbursti });
var bush = At(15, new BoarSpawnGroup());
var berries = At(16, new PayableBush());
Expect(("战熊", 20), ("黄金野猪", -10), ("野猪灌木", 15), ("浆果丛", 16));
bear._Rider_k__BackingField = new();
var boar = bush.spawnedBoar = At(12, new Boar { _damageable = new() });
Expect(("黄金野猪", -10), ("野猪", 12), ("浆果丛", 16));
golden._Rider_k__BackingField = new();
bush._spawnedBoar = true;
boar.transform.position = new(4);
Expect(("野猪", 4), ("浆果丛", 16));
boar._damageable!._isDead_k__BackingField = true;
Expect(("浆果丛", 16));
bush.spawnedBoar = null;
berries.gameObject.activeInHierarchy = false;
Expect();

// Ignore the previous island even while its objects are still active.
bear._Rider_k__BackingField = null;
SceneManager.Active = new(8);
At(15, new BoarSpawnGroup { _spawnedBoar = true });
Expect();
At(-20, new BoarSpawnGroup());
Expect(("野猪灌木", -20));
SceneManager.Active = new(7);
Expect(("战熊", 20));
Console.WriteLine($"PASS {checks} winter HUD samples with both mounts, death and scene changes");
