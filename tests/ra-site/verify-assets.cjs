// Validate the actual serialized references in the installed game, without running Unity.
const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');
const dir = process.argv[2] || 'C:/Program Files (x86)/Steam/steamapps/common/Kingdom Two Crowns/KingdomTwoCrowns_Data';
const a = require('./assets.cjs')(dir);
const registry = fs.readFileSync(path.join(dir, 'globalgamemanagers'));
let checks = 0;
function equal(actual, expected) { assert.deepEqual(actual, expected); checks++; }
function only(all) { equal(all.length, 1); return all[0]; }
function resource(name) {
    const i = registry.indexOf(name.toLowerCase());
    equal(i > 4 && registry.readInt32LE(i - 4), name.length);
    const p = (i + name.length + 3) & ~3;
    equal(registry.readInt32LE(p), 4);
    const target = a.objects.get(registry.readInt32LE(p + 4));
    equal(target.type, 1);
    return target;
}
const all = root => [root, ...a.children(root).flatMap(all)];
const parts = (root, type) => a.components(root).filter(c => a.script(c) === type);
const one = (root, type) => only(parts(root, type));
const below = (root, type) => only(all(root).flatMap(o => parts(o, type)));
const owner = component => a.objects.get(a.ref(component, 0));
const offset = x => (a.int(x, 28) + 35) & ~3;
const ptr = (obj, word) => a.objects.get(a.ref(obj, offset(obj) + word * 4));
const fields = obj => Array.from({ length: (obj.size - offset(obj)) / 4 }, (_, i) => a.int(obj, offset(obj) + i * 4));
const active = obj => obj.data[obj.size - 1] === 1;
const buildings = 'Prefabs/Buildings and Interactive/egypt/Quests/';
function identity(obj, name) {
    const p = one(obj, 'Persistent');
    equal(fields(p)[0], 1);
    equal(a.str(p, offset(p) + 8), buildings + name);
}
function block(name, group, type) {
    const root = resource('Prefabs/BlockPrefabs/egypt/quests/RaLand/' + name);
    equal(fields(one(root, 'LevelBlock')).slice(-3), [group, 0, 0]);
    const target = owner(below(root, type));
    equal(active(target), true);
    one(target, 'QuestLocationTag');
    return target;
}
function cost(obj) {
    const payment = one(obj, 'PayableComponent');
    equal(fields(payment).slice(0, 3), [1, 0, 0]);
    return payment;
}
function cargo(name, group, type) {
    const placed = block(name + '_Of_Ra_Blocks_Egypt', group, 'PlayerCargo');
    const key = 'RaLand/' + name + 'OfRaObject';
    const drop = resource(buildings + key);
    const data = ptr(one(placed, 'PlayerCargo'), 0);
    equal(a.script(data), 'PlayerCargoData');
    equal(fields(data)[1], type);
    equal(ptr(data, 8).id, one(drop, 'PlayerCargo').id);
    for (const obj of [placed, drop]) {
        identity(obj, key);
        const payment = cost(obj);
        const range = Array.from({ length: 6 }, (_, i) =>
            payment.data.readFloatLE(offset(payment) + 4 * (21 + i)));
        equal(range, [0, 0, 1, 0, 0, Math.fround(1.1)]);
        equal(ptr(one(obj, 'PlayerCargo'), 0).id, data.id);
    }
    return data;
}
const mirror = cargo('Mirror', 174, 6);
const statue = cargo('Statue', 175, 7);
for (const site of [block('RaSite', 176, 'PlayerCargoCollectionProject'), resource(buildings + 'RaLand/RaSiteObject')]) {
    identity(site, 'RaLand/RaSiteObject');
    one(site, 'PersistentMultiRouter');
    one(site, 'RaSiteUpdateLandData');
    const project = one(site, 'PlayerCargoCollectionProject');
    equal(fields(project)[0], 3);
    equal(fields(project).slice(-4), [0, 12, 1, 0]);
    for (let index = 0; index < 3; index++) {
        const slot = ptr(project, 1 + 3 * index);
        equal(a.script(slot), 'PlayerCargoCollector');
        const child = owner(slot);
        equal(fields(one(child, 'PersistentId')), [index + 1]);
        equal(owner(ptr(slot, 0)).id, child.id);
        equal(ptr(slot, 18).id, index < 2 ? mirror.id : statue.id);
        equal(ptr(slot, 21).id, cost(child).id);
    }
    const trigger = below(site, 'QuestStepTrigger');
    equal(fields(trigger).slice(0, 3), [12, 3, 1]);
    equal(fields(trigger).at(-1), 1);
    equal(owner(ptr(trigger, 3)).id, owner(trigger).id);
    equal(active(owner(trigger)), false);
    const gate = one(site, 'TimeWindowPlacementActivator');
    equal(ptr(gate, 0).id, project.id);
    equal(fields(gate).slice(3, 5), [1, 0]);
    equal(ptr(gate, 5).id, owner(trigger).id);
    equal(fields(gate).at(-1), 0);
    const window = one(site, 'TimeWindowTrigger');
    equal(window.data.readFloatLE(offset(window)), 12);
    equal(window.data.readFloatLE(offset(window) + 4), 14.5);
    equal(fields(window)[2], 5);
    const targets = Array.from({ length: 5 }, (_, i) => ptr(window, 3 + 3 * i));
    equal(targets.filter(t => t.id === gate.id).length, 1);
    const reward = below(site, 'ItemOfPowerReward');
    equal(fields(reward), [9]);
    identity(owner(reward), 'Quest_Egypt_Reward_StaffOfRa');
    cost(owner(reward));
    equal(active(owner(reward)), false);
    const safety = below(site, 'QuestRewardFailSafe');
    equal(fields(safety), [12, 1, 3, 1, 9]);
    const enabler = one(owner(safety), 'QuestStepEnabler');
    equal(fields(enabler).slice(0, 6), [1, 12, 3, 1, 0, 1]);
    equal(ptr(enabler, 6).id, owner(reward).id);
    equal(fields(enabler).at(-1), 1);
}
console.log('PASS', checks, 'FreeRa resource assertions for new placement, reconstruction and cargo drops');
