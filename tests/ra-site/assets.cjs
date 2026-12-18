// Read-only Unity 6000.3 player asset metadata. No Unity initialization or asset export.
const fs = require('node:fs');
const path = require('node:path');

function index(bytes) {
    if (bytes.readUInt32BE(8) !== 22 || bytes[16] !== 0 ||
        Number(bytes.readBigInt64BE(24)) !== bytes.length) throw Error('Unexpected player asset header');
    const base = Number(bytes.readBigInt64BE(32));
    let cursor = bytes.indexOf(0, 48) + 1;
    if (bytes.toString('utf8', 48, cursor - 1) !== '6000.3.8f1' || bytes[cursor + 4] !== 0)
        throw Error('Unexpected Unity version or type tree');
    cursor += 5;
    function int() { cursor += 4; return bytes.readInt32LE(cursor - 4); }
    function long() { cursor += 8; return Number(bytes.readBigInt64LE(cursor - 8)); }
    const types = [];
    for (let left = int(); left > 0; left--) {
        const type = int();
        types.push(type);
        cursor += 19 + (type === 114 ? 16 : 0);
    }
    const result = new Map();
    for (let left = int(); left > 0; left--) {
        cursor = (cursor + 3) & ~3;
        const id = long(), start = base + long(), size = int(), type = types[int()];
        if (!Number.isSafeInteger(id) || result.has(id) || start < base || size < 0 ||
            start + size > bytes.length || type == null) throw Error('Invalid object index');
        result.set(id, { id, type, data: bytes.subarray(start, start + size), size });
    }
    return result;
}

function load(dir = 'C:/Program Files (x86)/Steam/steamapps/common/Kingdom Two Crowns/KingdomTwoCrowns_Data') {
    const objects = index(fs.readFileSync(path.join(dir, 'resources.assets')));
    const scripts = index(fs.readFileSync(path.join(dir, 'globalgamemanagers.assets')));
    const int = (obj, off) => obj.data.readInt32LE(off);
    const ref = (obj, off) => Number(obj.data.readBigInt64LE(off + 4));
    const str = (obj, off) => obj.data.toString('utf8', off + 4, off + 4 + int(obj, off));
    const name = obj => str(obj, 8 + 12 * int(obj, 0));
    const script = obj => obj.type === 114 ? str(scripts.get(ref(obj, 16)), 0) : 'type' + obj.type;
    const components = obj => Array.from({ length: int(obj, 0) }, (_, i) => objects.get(ref(obj, 4 + 12 * i)));
    const children = obj => {
        const transform = components(obj)[0];
        if (transform.type !== 4) throw Error('Expected Transform');
        return Array.from({ length: int(transform, 52) }, (_, i) =>
            objects.get(ref(objects.get(ref(transform, 56 + 12 * i)), 0)));
    };
    function tree(obj, depth = 0) {
        if (depth > 64) throw Error('Invalid hierarchy');
        const attached = components(obj).filter(x => x.type === 114).map(x => script(x) + '#' + x.id);
        console.log(' '.repeat(depth) + obj.id, name(obj), obj.data[obj.size - 1] ? 'on' : 'off', attached.join(', '));
        for (const child of children(obj)) tree(child, depth + 1);
    }
    const find = pattern => [...objects.values()].filter(x => x.type === 1 && pattern.test(name(x)));
    return { objects, int, ref, str, name, script, components, children, tree, find };
}

module.exports = load;
if (require.main === module) {
    const { find, tree } = load(process.argv[3]);
    for (const obj of find(new RegExp(process.argv[2] || '^RaSite$', 'i'))) tree(obj);
}
