// Read-only check of the classic forest layers for build 27444405.
const assert = require('node:assert/strict');
const { objects, components, children, find, ref, int, script } =
    require('../ra-site/assets.cjs')(process.argv[2]);

let checked = 0;
function verify(label, layer, edge = false) {
    const matches = find(new RegExp('^' + label + '$')).filter(go =>
        components(go).some(c => script(c) === 'ForestItem'));
    assert.ok(matches.length > 0, label);
    for (const go of matches) {
        const parts = components(go);
        const forest = parts.find(c => script(c) === 'ForestItem');
        const scatter = parts.find(c => script(c) === 'ScatteredObject');
        assert.equal(int(forest, 28), 0);
        assert.equal(forest.data[32], Number(edge), label);
        assert.equal(int(scatter, 28), 0);
        const data = objects.get(ref(scatter, 32));
        assert.equal(script(data), 'ScatteredObjectData');
        assert.equal(int(data, (35 + int(data, 28)) & ~3), layer, label);
        assert.equal(parts.some(c => script(c) === 'Parallax2DChild'), layer !== 2);
        if (edge) assert.ok(parts.some(c => script(c) === 'PayableTree'));
        if (layer !== 2) {
            const walk = node => [...components(node), ...children(node).flatMap(walk)];
            assert.ok(walk(go).every(c => !/^Payable|^type(58|60|61|66|68|70|197)$/.test(script(c))), label);
        }
        checked++;
    }
}

verify('Tree', 2, true);
verify('Shrub', 2);
verify('Moss', 2);
verify('Light Beam BG', 1);
verify('Shrub Big BG', 1);
verify('TreeBG', 0);
verify('Tree Curtain Mid', 10);
verify('Tree Curtain Far', 11);
console.log('PASS', checked, 'classic forest prefabs, controlsForestSize, scatter layer and parallax metadata');
