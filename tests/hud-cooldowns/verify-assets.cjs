// Inspect the installed game asset tables without running Unity.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const dir = process.argv[2];
const assets = require('../ra-site/assets.cjs')(dir);
const registry = fs.readFileSync(path.join(dir, 'globalgamemanagers'));

function root(key) {
    const i = registry.indexOf(key);
    assert.ok(i >= 4, key);
    assert.equal(registry.readInt32LE(i - 4), key.length, key);
    const p = (i + key.length + 3) & ~3;
    assert.equal(registry.readInt32LE(p), 4, key);
    const object = assets.objects.get(registry.readInt32LE(p + 4));
    assert.equal(object?.type, 1, key);
    return object;
}

function component(object, name) {
    const matches = assets.components(object).filter(part => part?.type === 114 && assets.script(part) === name);
    assert.equal(matches.length, 1, name);
    return matches[0];
}

const items = [
    ['thoritem', 'ThorItem', 20], ['helshead', 'HelsHead', 35],
    ['heimdalitem', 'HeimdalItem', 1], ['lokistaff', 'LokiStaff', 1],
    ['hephaestushammer', 'HephaestusHammer', 60], ['hermesstaff', 'HermesStaff', 30],
    ['artemisbow', 'ArtemisBow', 20], ['medusashield', 'MedusaShield', 5],
    ['egypt/staffofra', 'StaffOfRa', 20], ['egypt/bookofthedead', 'MedusaShield', 25],
    ['egypt/flailofanubis', 'HelsHead', 60], ['egypt/scepterofkhonsu', 'HeimdalItem', 1]
];
for (const [i, [key, script, cooldown]] of items.entries()) {
    const item = component(root('prefabs/itemsofpower/' + key), script);
    // Serialized ItemOfPower starts with its duration, the (model, clip) pairs,
    // and the torch object reference, followed by the item type integer.
    const start = (assets.int(item, 28) + 35) & ~3;
    const pairs = assets.int(item, start + 4);
    assert.ok(pairs >= 0 && start + 24 + 16 * pairs <= item.size, key);
    assert.equal(item.data.readFloatLE(start), cooldown, key);
    assert.equal(assets.int(item, start + 20 + 16 * pairs), i + 1, key);
}
for (const title of ['King_norselands', 'Queen_Greece', 'King_Egypt']) {
    const candidates = assets.find(new RegExp('^' + title + '$'));
    assert.ok(candidates.some(object => {
        try { return component(object, 'Rider') && component(object, 'ItemBasedRulerAbility'); }
        catch (e) {
            if (e instanceof assert.AssertionError) return false;
            throw e;
        }
    }), title);
}
console.log('PASS 12 DLC artifact prefab IDs and durations, 3 official rider hosts');
