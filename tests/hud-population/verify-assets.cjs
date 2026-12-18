// Compare HUD role components with the installed game prefabs.
const assert = require('node:assert/strict');
const assets = require('../ra-site/assets.cjs')(process.argv[2]);

const residents = {
    Peasant: 'Peasant',
    Worker: 'Worker',
    Farmer: 'Farmer',
    Archer: 'Archer',
    Knight: 'Knight',
    Pikeman: 'Pikeman',
    Ninja: 'Ninja',
    Peasant_norselands: 'WarriorPeasant',
    Worker_norselands: 'Worker',
    Farmer_norselands: 'Farmer',
    Archer_norselands: 'Archer',
    Archer_Soldier_norselands: 'Archer',
    Knight_norselands: 'Knight',
    Berserker_norselands: 'Berserker',
    Berserker_leader_norselands: 'Berserker',
    Stable_Keeper_norselands: 'StableKeeper',
    Knight_greece: 'Knight',
    JavelinThrower: 'JavelinThrower',
    WorkerPapyrus: 'Worker',
    FarmerPapyrus: 'Farmer'
};
const excluded = {
    Beggar: 'Beggar',
    GreedKnight: 'GreedKnight',
    GreedArcher: 'GreedArcher',
    Warrior_Ghost_Leader_norselands: 'WarriorGhostLeader',
    AnubisWarriorEnemy: 'AnubisWarriorEnemy',
    Anubis_Warrior_egypt: 'WarriorGhostLeader',
    farmhouse_shaduf_egypts_0: 'ShadufWorker'
};
const roles = [...new Set(Object.values(residents))];
assert.equal(roles.length, 11);
const names = new Map();
for (const obj of assets.find(/./)) {
    const name = assets.name(obj);
    if (!Object.hasOwn(residents, name) && !Object.hasOwn(excluded, name)) continue;
    const parts = assets.components(obj).filter(c => c?.type === 114).map(assets.script);
    if (parts.length > 0) names.set(name, [...(names.get(name) ?? []), parts]);
}
for (const [name, role] of Object.entries(residents)) {
    assert.ok(names.get(name)?.some(parts => parts.includes('Damageable') &&
        parts.filter(x => roles.includes(x)).join() === role), `${name} must carry the resident role ${role}`);
}
for (const [name, role] of Object.entries(excluded)) {
    const matches = names.get(name)?.filter(parts => parts.includes(role));
    assert.ok(matches?.length > 0 && matches.every(parts => !parts.some(x => roles.includes(x))),
        `${name} must carry ${role} without a resident role`);
}
console.log(`PASS ${Object.keys(residents).length} resident and ${Object.keys(excluded).length} excluded prefabs across ${roles.length} HUD roles`);
