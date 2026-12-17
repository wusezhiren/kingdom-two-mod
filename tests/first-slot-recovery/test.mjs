import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { gzipSync as zip, gunzipSync } from 'node:zlib';
import { mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { execFileSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { backup, linkCommit, restore, validateFormat } from './recovery.mjs';

const audit = fileURLToPath(new URL('../global-audit/audit.mjs', import.meta.url));
const digest = entry => createHash('sha256').update(entry).digest('hex');
const original = '{ "id":"old", "n":9007199254740993, "x":[{"s":"],🚀"}] }';
const replacement = '{"id":"new"}';
const req = { context: 'fixture', mappingId: 'mock-map', uiSlot: 1, nativeSlot: 7, index: 1,
  operationId: 'A', backupId: 'backup-A', originalSourceId: 'mock-original', originalSha256: digest(original) };
function proof(purpose, entry) {
  return { ...req, purpose, sourceId: 'mock-' + purpose, verified: true, occupied: true,
    entrySha256: createHash('sha256').update(entry).digest('hex') };
}
const before = proof('original', original), expected = proof('expected-current', replacement);
function doc(entry, changed = true) {
  return ` {"nested":{"campaigns":[${replacement}]}, "challenges":[${changed ? '2' : '1'}e-500],
    "camp\\u0061igns":[{"visible":${changed}}, \n ${entry} \t, {"x":${changed ? '9007199254740993' : '9007199254740992'}}],
    "shared":${changed ? '2' : '1'}e500, "precision":-0.00000000000000000000000000100 }\r\n`;
}
function crossCheck(dir, a, b, indices, outsideChanged) {
  const paths = [a,b].map((data, i) => {
    const path = join(dir, 'synthetic-' + i);
    writeFileSync(path, data);
    return path;
  });
  const result = execFileSync(process.execPath, [audit, ...paths], { cwd: dir, encoding: 'utf8' });
  assert.deepEqual(JSON.parse(result), { campaignsLengths: [3,3], changedIndices: indices, outsideChanged });
}
function reject(fn) { assert.throws(fn, /^Error: offline recovery rejected$/); }
function run(dir) {
  const initial = zip(doc(original, false)), current = zip(doc(replacement));
  const handle = backup(initial, req, before);
  const committed = zip(doc(replacement, false)), receipt = proof('committed', replacement);
  reject(() => restore(current, handle, req, expected));
  for (const field of ['operationId', 'backupId', 'mappingId', 'originalSourceId', 'originalSha256']) {
    for (const invalid of [undefined, '', ' ', ' padded ', 1]) {
      const bad = { [field]: invalid };
      reject(() => backup(initial, { ...req, ...bad }, { ...before, ...bad }));
    }
  }
  const mismatches = [{ operationId:'B' }, { backupId:'backup-B' }, { mappingId:'other' },
    { originalSourceId:'other' }, { originalSha256:digest('other') }];
  for (const bad of mismatches) {
    reject(() => backup(initial, req, { ...before, ...bad }));
    reject(() => linkCommit(committed, handle, { ...req, ...bad }, { ...receipt, ...bad }));
  }
  reject(() => linkCommit(initial, handle, req, receipt));
  linkCommit(committed, handle, req, receipt);
  for (const bad of mismatches) {
    // Correct current bytes and digest, both request and proof claim the wrong identity.
    reject(() => restore(current, handle, { ...req, ...bad }, { ...expected, ...bad }));
    reject(() => restore(current, handle, req, { ...expected, ...bad }));
  }
  const other = '{"id":"other"}', alternate = zip(doc(other));
  reject(() => linkCommit(alternate, handle, req, proof('committed', other)));
  reject(() => restore(alternate, handle, req, proof('expected-current', other)));
  console.log('operation, backup, original and immutable commit binding OK');

  for (const bad of [{ verified:false }, { occupied:false }, { index:0 }, { uiSlot:2 },
    { nativeSlot:1 }, { mappingId:'other' }, { context:'other' }, { sourceId:' ' },
    { purpose:'format' }, { entrySha256:'invalid' }, { entrySha256:'0'.repeat(64) }]) {
    reject(() => backup(initial, req, { ...before, ...bad }));
    reject(() => restore(current, handle, req, { ...expected, ...bad }));
  }
  reject(() => backup(initial, req));
  reject(() => restore(current, handle, req));
  reject(() => restore(current, {}, req, expected));
  reject(() => restore(current, handle, { ...req, index:0 }, { ...expected, index:0 }));
  reject(() => restore(current, handle, { ...req, context:'b' }, { ...expected, context:'b' }));
  reject(() => restore(initial, handle, req, expected));
  reject(() => restore(zip(doc('{"id":"conflict"}')), handle, req, expected));
  reject(() => restore(zip(`{"campaigns":[null,${replacement}]}`), handle, req, expected));
  for (const entry of ['null','{}','[]','1','"s"'])
    reject(() => backup(zip(doc(entry)), { ...req, originalSha256:digest(entry) },
      { ...proof('original', entry), originalSha256:digest(entry) }));
  console.log('evidence, conflict and occupancy refusals OK');

  const flip = pos => { const b = Buffer.from(current); b[pos] ^= 128; return b; };
  const invalid = [flip(3), flip(current.length-8), flip(current.length-1), current.subarray(0,-1),
    Buffer.concat([current, zip('')]), Buffer.concat([current, Buffer.of(0)]),
    zip(Buffer.concat([Buffer.from('{"campaigns":["'), Buffer.of(255), Buffer.from('"]}')])),
    ...['{}','{"campaigns":{}}','{"campaigns":[1,]}',doc(replacement)+'!',
      doc(replacement).replace('"nested"','"campaigns"'),doc(replacement).replace('"visible"','"visibl\\u0065":0,"visible"'),
      doc('['.repeat(128)+']'.repeat(128))].map(s => zip(s))];
  for (const data of invalid) {
    reject(() => validateFormat(data));
    reject(() => backup(data, req, before));
    reject(() => restore(data, handle, req, expected));
  }
  console.log('strict format refusals OK');

  const output = restore(current, handle, req, expected);
  reject(() => restore(current, handle, req, expected));
  reject(() => linkCommit(committed, handle, req, receipt));
  assert.ok(gunzipSync(output).equals(Buffer.from(doc(original))));
  crossCheck(dir, initial, current, [0,1,2], true);
  crossCheck(dir, current, output, [1], false);
  crossCheck(dir, initial, output, [0,2], true);
  console.log('single-use handle, exact splice + three audit comparisons OK');
}
const dir = mkdtempSync(join(tmpdir(), 't07b-'));
try { run(dir); }
catch { console.error('synthetic verification failed'); process.exitCode = 1; }
finally { rmSync(dir, { recursive:true }); }
