// node tests/global-audit/audit.mjs [--compare-summary] LEFT RIGHT | --self-test | --check-startup main|selector|headers|trial SNAPSHOT
// Array offsets only: this cannot establish UI mapping or authorize writes.
import { openSync, fstatSync, readSync, closeSync } from 'node:fs';
import { gzipSync, gunzipSync } from 'node:zlib';
import assert from 'node:assert/strict';

const compressedLimit = 16 << 20;
const expandedLimit = 64 << 20;
const depthLimit = 128;

function check(ok) {
  if (!ok) throw new Error('invalid or over limit');
}

function load(path) {
  const fd = openSync(path, 'r');
  let data;
  try {
    const stat = fstatSync(fd);
    check(stat.isFile() && stat.size <= compressedLimit);
    data = Buffer.alloc(stat.size);
    for (let pos = 0; pos < data.length;) {
      const n = readSync(fd, data, pos, data.length - pos);
      check(n > 0);
      pos += n;
    }
    check(readSync(fd, Buffer.alloc(1), 0, 1) === 0);
  } finally {
    closeSync(fd);
  }
  return decode(data);
}

// Exact decimal coefficient and power of ten; never expand an exponent.
// Prefixes distinguish numeric tokens from JSON strings.
function decimal(token) {
  check(token.length <= 4096);
  const [base, exponent = '0'] = token.split(/[eE]/);
  const [whole, fraction = ''] = base.replace(/^-/, '').split('.');
  const digits = (whole + fraction).replace(/^0+/, '');
  if (!digits) return 'n0';
  let end = digits.length;
  while (digits[end - 1] === '0') end--;
  const scale = BigInt(exponent) + BigInt(digits.length - end - fraction.length);
  return `n${base.startsWith('-') ? '-' : ''}${digits.slice(0, end)}e${scale}`;
}

function decode(data, limit = expandedLimit) {
  check(data.length <= compressedLimit);
  const bytes = gunzipSync(data, { maxOutputLength: limit });
  const text = new TextDecoder('utf-8', { fatal: true }).decode(bytes);
  let pos = 0, remaining = 5_000_000;
  const whitespace = /[ \t\r\n]*/y;
  const primitive = /true|false|null|-?(?:0|[1-9][0-9]*)(?:\.[0-9]+)?(?:[eE][+-]?[0-9]+)?/y;
  function peek() {
    whitespace.lastIndex = pos;
    whitespace.test(text);
    pos = whitespace.lastIndex;
    return text[pos];
  }
  function string() {
    const start = pos;
    check(text[pos++] === '"');
    while (pos < text.length) {
      const ch = text[pos++];
      if (ch === '\\') pos++;
      else if (ch === '"') return JSON.parse(text.slice(start, pos));
    }
    throw new Error('unterminated string');
  }
  function value(depth) {
    check(--remaining >= 0);
    const ch = peek();
    if (ch === '"') return 's' + string();
    if (ch !== '{' && ch !== '[') {
      primitive.lastIndex = pos;
      const match = primitive.exec(text);
      check(match);
      pos = primitive.lastIndex;
      return /[tfn]/.test(ch) ? JSON.parse(match[0]) : decimal(match[0]);
    }
    check(depth < depthLimit);
    pos++;
    const object = ch === '{';
    const end = object ? '}' : ']';
    const result = object ? new Map() : [];
    if (peek() !== end) {
      for (;;) {
        if (object) {
          peek();
          const key = string();
          check(!result.has(key) && peek() === ':');
          pos++;
          result.set(key, value(depth + 1));
        } else {
          result.push(value(depth + 1));
        }
        if (peek() === end) break;
        check(text[pos++] === ',');
      }
    }
    pos++;
    return result;
  }
  const root = value(0);
  check(peek() === undefined && root instanceof Map);
  const slots = root.get('campaigns');
  check(Array.isArray(slots) && slots.length <= 10000);
  root.delete('campaigns'); // in-memory comparison only
  return { slots, outside: root };
}

function equal(a, b) {
  if (a === b) return true;
  if (Array.isArray(a)) {
    return Array.isArray(b) && a.length === b.length && a.every((v, i) => equal(v, b[i]));
  }
  if (!(a instanceof Map && b instanceof Map && a.size === b.size)) return false;
  for (const [key, v] of a) {
    if (!b.has(key) || !equal(v, b.get(key))) return false;
  }
  return true;
}

function compare(a, b) {
  const lengths = [a.slots.length, b.slots.length];
  const changedIndices = [];
  for (let i = 0; i < Math.max(...lengths); i++) {
    if (!equal(a.slots[i], b.slots[i])) changedIndices.push(i);
  }
  return { campaignsLengths: lengths, changedIndices, outsideChanged: !equal(a.outside, b.outside) };
}

// Same signed Int32 tuple as ProfileFixture. Compare normalized decimal tokens,
// not rounded JS numbers. Conversion below is only for range checking integers.
function identity(row) {
  if (!(row instanceof Map)) return null;
  const parts = ['realStartDateTime', 'biomeIndex', 'challengeId'].map(k => row.get(k));
  if (!parts.every(v => typeof v === 'string' && /^n(?:0|-?[1-9]\d*e\d+)$/.test(v) &&
      Number(v.slice(1)) >= -2147483648 && Number(v.slice(1)) <= 2147483647)) return null;
  return parts.join('/');
}

function indexIdentities(slots) {
  const rows = new Map();
  let invalid = false, duplicate = false;
  for (const row of slots) {
    const key = identity(row);
    if (key === null) invalid = true;
    else if (rows.has(key)) duplicate = true;
    else rows.set(key, row);
  }
  return { rows, invalid, duplicate };
}

// Directional: a later row on the left may move anywhere on the right. A
// matching identity alone does not establish unchanged content or UI visibility.
function compareSummary(a, b) {
  const left = indexIdentities(a.slots), right = indexIdentities(b.slots);
  const sameLength = a.slots.length === b.slots.length;
  const firstSame = a.slots.length > 0 && equal(a.slots[0], b.slots[0]);
  const later = a.slots.slice(1);
  const laterSame = sameLength && later.length > 0 && later.every((row, i) => equal(row, b.slots[i + 1]));
  const reliable = !left.invalid && !left.duplicate && !right.invalid && !right.duplicate;
  const laterIdentitiesPresent = reliable && later.length > 0 && later.every(row => right.rows.has(identity(row)));
  const preserved = row => equal(row, right.rows.get(identity(row)));
  const laterPreservedByIdentity = laterIdentitiesPresent && later.every(preserved);
  const sharedSame = equal(a.outside, b.outside);
  return {
    leftTen: a.slots.length === 10, rightTen: b.slots.length === 10, sameLength, firstSame, laterSame,
    leftInvalidIdentity: left.invalid, rightInvalidIdentity: right.invalid,
    leftDuplicateIdentity: left.duplicate, rightDuplicateIdentity: right.duplicate,
    laterIdentitiesPresent, laterPreservedByIdentity,
    reorderedOnly: sameLength && sharedSame && !(firstSame && laterSame) &&
      laterPreservedByIdentity && preserved(a.slots[0]),
    sharedSame, writeAllowed: false
  };
}

// 仅证明内嵌世界载荷存在。仅有岛号和天数的演练副本不满足此条件。
function hasWorld(island) {
  const revisions = island.get('savedWithRevisions');
  const objects = island.get('objects');
  const text = v => typeof v === 'string' && v.startsWith('s');
  if (!Array.isArray(revisions) || !revisions.length || !revisions.every(v => {
    if (typeof v !== 'string' || !/^n(?:0|[1-9]\d*e\d+)$/.test(v)) return false;
    return Number(v.slice(1)) <= 2147483647;
  }) || !Array.isArray(objects)) return false;
  let populated = false;
  for (const object of objects) {
    if (!(object instanceof Map) || !text(object.get('name'))) return false;
    const components = object.get('componentData2');
    if (!Array.isArray(components)) return false;
    for (const component of components) {
      if (!(component instanceof Map) || !['name', 'type', 'data'].every(k => text(component.get(k)))) return false;
      if (component.get('name').length > 1 && component.get('data').length > 1) populated = true;
    }
  }
  return populated;
}

// 仅匹配已观察到的普通战役和测试副本。不能推断 UI 槽号、空档或实际加载结果。
// 下标按原始十进制值匹配，避免把小数、溢出或极小非零数舍入到有效下标。
function matchesStartup({ slots, outside }, expected) {
  const index = (value, max) => {
    for (let i = 0; i <= max; i++) if (value === decimal(String(i))) return i;
    return -1;
  };
  const positiveDays = value => typeof value === 'string' && value.startsWith('n') &&
    Number.isFinite(Number(value.slice(1))) && Number(value.slice(1)) > 0;
  if (slots.length !== 10 || outside.get('_currentChallenge') !== 'n0' ||
      outside.has('currentCampaign') || outside.has('currentChallenge')) return false;
  const row = slots[index(outside.get('_currentCampaign'), 9)];
  if (!(row instanceof Map) || row.get('challengeId') !== 'n0' || row.has('islands')) return false;
  const land = index(row.get('currentLand'), 10);
  const islands = row.get('_islands');
  if (land < 0 || !Array.isArray(islands) || islands.length > 11) return false;
  const days = row.get('playTimeDays');
  if (expected === 'trial') {
    const keys = indexIdentities(slots);
    return !keys.invalid && !keys.duplicate && outside.get('_currentCampaign') === 'n0' && days === 'n0' &&
      land === 0 && islands.length === 0;
  }
  if (expected === 'selector') return days === 'n0' && land >= islands.length;
  if (expected === 'headers') return outside.get('_currentCampaign') === 'n0' && positiveDays(days) &&
    land < islands.length && islands.length <= 5 && islands.every((item, i) => item instanceof Map &&
      item.get('land') === decimal(String(i)) && positiveDays(item.get('playTimeDays')) &&
      ['savedWithRevisions', 'objects'].every(k => Array.isArray(item.get(k)) && !item.get(k).length));
  const island = islands[land];
  return expected === 'main' && positiveDays(days) && island instanceof Map &&
    island.get('land') === row.get('currentLand') && hasWorld(island) &&
    (island.get('playTimeDays') === 'n0' || positiveDays(island.get('playTimeDays')));
}

function selfTest() {
  const parse = s => decode(gzipSync(s));
  const a = parse('{"campaigns":[{"x":1.00,"y":"a"},9007199254740992,1e500,1e-500,[1,2],0],"z":null}');
  const b = parse('{"z":null,"campaigns":[{"y":"\\u0061","x":10e-1},9007199254740993,2e500,2e-500,[2,1],-0,null]}');
  assert.deepEqual(compare(a, b), { campaignsLengths: [6,7], changedIndices: [1,2,3,4,6], outsideChanged: false });
  assert.deepEqual(compare(parse('{"campaigns":[1],"x":0}'), parse('{"campaigns":["1"]}')),
    { campaignsLengths: [1,1], changedIndices: [0], outsideChanged: true });
  for (const bad of ['{}', '{"campaigns":{}}', '{"campaigns":[],"campaigns":[]}',
    '{"campaigns":[{"x":0,"\\u0078":1}]}', '{"campaigns":[1,]}', '{"campaigns":[]}x',
    '{"campaigns":' + '['.repeat(depthLimit) + ']'.repeat(depthLimit) + '}']) {
    assert.throws(() => parse(bad));
  }
  assert.throws(() => parse(Buffer.concat([Buffer.from('{"campaigns":["'), Buffer.of(255), Buffer.from('"]}')])));
  assert.throws(() => decode(gzipSync('{"campaigns":[]}'), 8));
  assert.throws(() => decode(gzipSync('{"campaigns":[]}').subarray(0, -1)));
  const payload = ',"savedWithRevisions":[10],"objects":[{"name":"test","componentData2":[{"name":"a","type":"b","data":"c"}]}]';
  const header = '{"_currentCampaign":9,"_currentChallenge":0,"campaigns":[' + 'null,'.repeat(9) +
    '{"challengeId":0,"playTimeDays":1.5,"currentLand":1,"_islands":[null,{"land":1,"playTimeDays":0}]}]}';
  const main = header.replace('"land":1', '"land":1' + payload);
  const selector = header.replace('1.5', '-0.0').replace('[null,{"land":1,"playTimeDays":0}]', '[]').replace('"currentLand":1', '"currentLand":0');
  const drill = JSON.stringify({ _currentCampaign: 0, _currentChallenge: 0, campaigns: [
    { challengeId: 0, playTimeDays: 51, currentLand: 1, _islands: [0, 1].map(land =>
      ({ land, playTimeDays: 1, savedWithRevisions: [], objects: [] })) }, ...Array(9).fill(null)] });
  assert(matchesStartup(parse(drill), 'headers'));
  const trial = { _currentCampaign: 0, _currentChallenge: 0, campaigns: Array.from({ length: 10 },
    (_, i) => ({ realStartDateTime: i, biomeIndex: 0, challengeId: 0, playTimeDays: 0, currentLand: 0, _islands: [] })) };
  const rows = trial.campaigns;
  const snapshot = campaigns => parse(JSON.stringify({ ...trial, campaigns }));
  const base = snapshot(rows);
  const same = {
    leftTen: true, rightTen: true, sameLength: true, firstSame: true, laterSame: true,
    leftInvalidIdentity: false, rightInvalidIdentity: false,
    leftDuplicateIdentity: false, rightDuplicateIdentity: false,
    laterIdentitiesPresent: true, laterPreservedByIdentity: true, reorderedOnly: false,
    sharedSame: true, writeAllowed: false
  };
  const unmatched = { laterSame: false, laterIdentitiesPresent: false, laterPreservedByIdentity: false };
  const summary = (right, patch, left = base) => assert.deepEqual(compareSummary(left, right), { ...same, ...patch });
  summary(base, {});
  const swapped = snapshot([rows[1], rows[0], ...rows.slice(2)]);
  summary(swapped, { firstSame: false, laterSame: false, reorderedOnly: true });
  summary(snapshot([rows[0], ...rows.slice(1).reverse()]), { laterSame: false, reorderedOnly: true });
  summary({ ...swapped, outside: new Map() }, { firstSame: false, laterSame: false, sharedSame: false });
  summary(snapshot([{ ...rows[0], days: 1 }, ...rows.slice(1)]), { firstSame: false });
  summary(snapshot(rows.slice(1)), { firstSame: false, laterSame: false, sameLength: false, rightTen: false });
  summary(snapshot(rows.slice(0, -1)), { ...unmatched, sameLength: false, rightTen: false });
  summary(snapshot([rows[0], ...rows.slice(1).reverse().map(row => ({ ...row, days: 1 }))]),
    { laterSame: false, laterPreservedByIdentity: false });
  const duplicate = snapshot([...rows.slice(0, -1), rows[0]]);
  summary(duplicate, { ...unmatched, rightDuplicateIdentity: true });
  summary(base, { ...unmatched, leftDuplicateIdentity: true }, duplicate);
  for (const token of ['"1"', 'true', 'null', '-2147483649', '2147483648', '1e-500', '1.0000000000000001']) {
    const bad = parse(JSON.stringify(trial).replace('"realStartDateTime":1', '"realStartDateTime":' + token));
    summary(bad, { ...unmatched, rightInvalidIdentity: true });
    summary(base, { ...unmatched, leftInvalidIdentity: true }, bad);
    assert(!matchesStartup(bad, 'trial'));
  }
  summary(snapshot([...rows.slice(0, -1), null]), { ...unmatched, rightInvalidIdentity: true });
  summary(snapshot([]), { ...unmatched, leftTen: false, rightTen: false, firstSame: false }, snapshot([]));
  const precise = n => parse(JSON.stringify(trial).replace('"realStartDateTime":1', '"realStartDateTime":10e-1,"amount":' + n));
  summary(precise('9007199254740993'), { laterSame: false, laterPreservedByIdentity: false }, precise('9007199254740992'));
  summary(precise('1e-500'), {}, precise('10e-501'));
  assert(matchesStartup(parse(JSON.stringify(trial)), 'trial'));
  assert(!matchesStartup(parse(JSON.stringify({ ...trial, _currentCampaign: 1 })), 'trial'));
  trial.campaigns[9].realStartDateTime = 0;
  assert(!matchesStartup(parse(JSON.stringify(trial)), 'trial'));
  assert(!matchesStartup(parse(drill), 'main'));
  for (const bad of [drill.replace('[]', '[1]'), drill.replace('"objects":[]', '"objects":[{}]'),
    drill.replace('"objects"', '"other"'), drill.replace('"land":0', '"land":1')])
    assert(!matchesStartup(parse(bad), 'headers'));
  for (const bad of [header, main.replace(payload, ',"savedWithRevisions":[],"objects":[]'),
    ...['[]', '[null]', '["1"]', '[-1]', '[0.1]', '[2147483648]'].map(r => main.replace('[10]', r)),
    main.replace('"objects"', '"other"'), main.replace('"componentData2"', '"components"'),
    main.replace('"c"', '""'), main.replace('"c"', 'false'), main.replace('"b"', 'null')])
    assert(!matchesStartup(parse(bad), 'main'));
  for (const [text, expected] of [[main, 'main'], [selector, 'selector']]) {
    const doc = parse(text);
    assert(matchesStartup(doc, expected));
    assert(!matchesStartup(doc, expected === 'main' ? 'selector' : 'main'));
    for (const invalid of [text.replace('":9,', '":-1,'), text.replace('":9,', '":9.00000000000000001,'),
      text.replace('":9,', '":10,'), text.replace('"_currentChallenge":0', '"_currentChallenge":1'),
      text.replace('"challengeId":0', '"challengeId":1'), text.replace('null,', ''),
      text.replace('"_currentCampaign"', '"currentCampaign":0,"_currentCampaign"'),
      text.replace('"currentLand"', '"missing"'), text.replace('"_islands"', '"islands"')])
      assert(!matchesStartup(parse(invalid), expected));
  }
  for (const value of ['0', '-1', '1e-500', '1e500', '"1"', 'false', 'null'])
    assert(!matchesStartup(parse(main.replace('1.5', value)), 'main'));
  assert(!matchesStartup(parse(main.replace('"land":1', '"land":0')), 'main'));
  assert(!matchesStartup(parse(selector.replace('[]', '[null]')), 'selector'));
  assert(!matchesStartup(parse(selector.replace('-0.0', '1e-500')), 'selector'));
  console.log('self-test OK');
}

try {
  const args = process.argv.slice(2);
  if (args.length === 1 && args[0] === '--self-test') selfTest();
  else if (args[0] === '--compare-summary') {
    check(args.length === 3);
    console.log(JSON.stringify(compareSummary(load(args[1]), load(args[2]))));
  }
  else if (args[0] === '--check-startup') {
    check(args.length === 3 && ['main', 'selector', 'headers', 'trial'].includes(args[1]));
    const matches = matchesStartup(load(args[2]), args[1]);
    console.log(JSON.stringify({ matches, writeAllowed: false }));
    if (!matches) process.exitCode = 1;
  }
  else if (args.length === 2) console.log(JSON.stringify(compare(load(args[0]), load(args[1]))));
  else {
    console.error('usage: node audit.mjs [--compare-summary] LEFT RIGHT | --self-test | --check-startup main|selector|headers|trial SNAPSHOT');
    process.exitCode = 2;
  }
} catch {
  // Parser and filesystem exceptions can contain input fragments or paths.
  console.error('audit failed: read, format, limit or self-test error');
  process.exitCode = 1;
}
