// Read only the installed Unity metadata. Offsets below are for Steam build 27444405.
const assert = require('node:assert/strict');
const a = require('../ra-site/assets.cjs')(process.argv[2]);
function component(obj, type) {
    const hits = a.components(obj).filter(c => a.script(c) === type);
    assert.equal(hits.length, 1, a.name(obj) + ' / ' + type);
    return hits[0];
}
function prefab(path) {
    const hits = a.find(new RegExp('^' + path.split('/').pop() + '$'));
    assert.equal(hits.length, 1, path);
    const persistent = component(hits[0], 'Persistent');
    assert.equal(a.int(persistent, 32), 1);
    assert.equal(a.str(persistent, 40), 'Prefabs/' + path);
    return hits[0];
}
function localRef(source, offset, target) {
    assert.equal(a.int(source, offset), 0);
    assert.equal(a.ref(source, offset), target.id);
}

const bush = prefab('Vegetation/BoarBush');
const piglet = prefab('Wildlife/BoarPiglet');
const boar = prefab('Wildlife/Boar');
component(bush, 'ForestItem');
component(piglet, 'BoarPiglet');
component(boar, 'Damageable');
const group = component(bush, 'BoarSpawnGroup');
assert.equal(group.size, 92);
localRef(group, 48, piglet);
localRef(group, 60, boar);
assert.equal(group.data.readFloatLE(72), 3); // spawnBoarTime
const animal = component(boar, 'Boar');
assert.equal(animal.size, 196);
assert.equal(a.int(animal, 120), 60); // killReward
assert.equal(Math.fround(0.05), animal.data.readFloatLE(124)); // killRewardDelayPerCoin
assert.equal(a.int(animal, 128), 0); // rewardCurrencyType = Coins
assert.ok(!a.components(boar).some(c => a.script(c) === 'Steed'));

const bear = prefab('Steeds/Bear');
component(bear, 'RunningAttackSteedAbility');
const mount = component(bear, 'Steed');
assert.equal(a.int(mount, 160), 0); // SteedType.Bear
const caves = a.find(/^Bearcave$/);
assert.ok(caves.length > 0);
for (const cave of caves) localRef(component(cave, 'SteedSpawn'), 156, mount);
const golden = prefab('Steeds/Gullinbursti');
assert.equal(a.int(component(golden, 'Steed'), 160), 21);
component(golden, 'EmpowerGroundSteedAbility');
console.log('PASS BoarBush -> BoarPiglet + Boar (prefab settings 3 s, 60 Coins), Bearcave -> Bear, Gullinbursti');
