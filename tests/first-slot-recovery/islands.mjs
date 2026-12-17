// Node 24, synthetic single-writer rehearsal only. No exported path or recovery API.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import * as fs from 'node:fs';
import { join } from 'node:path';
import { tmpdir } from 'node:os';
import { createHash, randomUUID } from 'node:crypto';

if (process.argv.length > 2) throw new Error('no arguments accepted');
const globalName = 'global-v35';
const island = (c, l) => `island-v35-c${c}-l${l}`;
// Local V35 ordinary filename loops: proof.txt 54–56, 412–425, 670–699.
// UI 1 -> c0 is a fixture stipulation, NOT inferred from the loop bounds.
const ordinary = Array.from({ length: 10 }, (_, c) =>
  Array.from({ length: 11 }, (_, l) => island(c, l)));
const targets = ordinary[0];
const sides = targets.flatMap(n => [n, `${n}-temp`]).sort();
// Local ordinary-build non-target examples only; not DLC coverage.
const challenge = 'island-v35-ch1-l0', demo = 'demo-island-v35-c0-l0';
const allowed = new Set([globalName, ...ordinary.flat(), challenge, demo]);
const savedNames = new Set([globalName, ...targets]);
const sha = b => createHash('sha256').update(b).digest('hex').toUpperCase();
function digest(files) {
  let text = 'first-slot-sides-v1\n';
  for (const name of sides) {
    const b = files.get(name);
    text += `${name}\t${b ? `${b.length}\t${sha(b)}` : 'absent'}\n`;
  }
  return sha(text);
}

test('fixed c0 side digest shared with firstslot-coverage.cs.txt', () => {
  // Independently precomputed with sha256sum; ordinal l10 precedes l2.
  const files = new Map([
    ['island-v35-c0-l2', Buffer.from('00ff02', 'hex')],
    ['island-v35-c0-l10', Buffer.from('0a0080ff', 'hex')],
  ]);
  assert.equal(digest(files), 'AE77367C41E97E7772E1072AF6073A9C8E4979CA57C86681097CD69EF7BA77DD');
});

function check(ok) {
  if (!ok) throw new Error('rejected');
}
function equalFiles(a, b) {
  return a.size === b.size && [...a].every(([n, bytes]) => b.has(n) && bytes.equals(b.get(n)));
}

function exercise(run) {
  const root = fs.mkdtempSync(join(tmpdir(), 'synthetic-islands-'));
  const live = join(root, 'live'), copy = join(root, 'copy');
  const calls = [];
  function scan(dir) {
    check(fs.lstatSync(root).isDirectory() && fs.lstatSync(dir).isDirectory());
    const names = dir === live ? allowed : savedNames;
    const files = new Map();
    for (const name of fs.readdirSync(dir)) {
      check(names.has(name)); // exact spelling; no temp, legacy land or other variants
      const path = join(dir, name), stat = fs.lstatSync(path);
      check(stat.isFile() && stat.nlink === 1 && stat.size > 0);
      const bytes = fs.readFileSync(path);
      check(bytes.length === stat.size);
      files.set(name, bytes);
    }
    check(files.has(globalName));
    return files;
  }
  const current = () => scan(live);
  const put = (n, v) => fs.writeFileSync(join(live, n), Buffer.from([0, 255, v]));
  const remove = n => fs.unlinkSync(join(live, n));
  try {
    fs.mkdirSync(live);
    fs.mkdirSync(copy);
    put(globalName, 1);
    for (const l of [0, 2, 5, 10]) put(targets[l], l);
    for (const row of ordinary.slice(1)) put(row[0], 1);
    put(challenge, 2);
    put(demo, 3);
    const original = current();
    const subset = new Map([...original].filter(([n]) => savedNames.has(n)));
    for (const [n, b] of subset) fs.writeFileSync(join(copy, n), b, { flag: 'wx' });
    check(equalFiles(scan(copy), subset));
    const request = Object.freeze({ context: randomUUID(), mappingId: 'fixture-only', uiSlot: 1,
      nativeSlot: 0, operationId: randomUUID(), backupId: randomUUID(), originalSourceId: randomUUID(),
      originalDigest: digest(original) });
    const globalHash = sha(original.get(globalName));
    let committed, spent = false;
    function verify(proof, purpose) {
      check(proof.purpose === purpose && Object.keys(request).every(k => proof[k] === request[k]));
    }
    function link(proof) {
      verify(proof, 'committed');
      check(!committed && proof.digest !== request.originalDigest && proof.digest === digest(current()));
      committed = proof.digest;
    }
    function restore(proof, failAt = 0) {
      check(!spent && committed);
      verify(proof, 'expected-current');
      const before = current(), saved = scan(copy);
      check(proof.digest === committed && digest(before) === committed);
      check(digest(saved) === request.originalDigest && sha(saved.get(globalName)) === globalHash);
      const expected = new Map(before), plan = [];
      for (const name of targets) {
        const old = saved.get(name), now = before.get(name);
        if (old ? now && old.equals(now) : !now) continue;
        if (old) expected.set(name, old);
        else expected.delete(name);
        plan.push({ name, old, now });
      }
      spent = true; // consume before first dispatch, even on an ambiguous failure
      for (const { name, old, now } of plan) {
        calls.push(name);
        if (calls.length === failAt) throw new Error('injected failure');
        if (old) fs.writeFileSync(join(live, name), old, { flag: now ? 'w' : 'wx' });
        else remove(name);
      }
      check(equalFiles(current(), expected));
    }

    function simulateCommit() {
      put(targets[0], 90);
      put(targets[1], 91);
      remove(targets[2]);
      put(targets[10], 100);
    }
    simulateCommit();
    const receipt = Object.freeze({ ...request, purpose: 'committed', digest: digest(current()) });
    link(receipt);
    // Later activity is fixture setup only, never part of the recovery plan.
    put(island(1, 0), 70);
    remove(island(2, 0));
    put(island(9, 10), 71);
    put(challenge, 72);
    put(demo, 73);
    const proof = Object.freeze({ ...receipt, purpose: 'expected-current' });
    run({ live, copy, calls, original, current, put, remove, simulateCommit, link, receipt, proof, restore });
  } finally {
    fs.rmSync(root, { recursive: true, force: true });
  }
}

test('restore changed, new and deleted islands; retain all later activity; reject exact replay', () =>
  exercise(({ original, current, calls, proof, restore, simulateCommit }) => {
    const before = current(), expected = new Map(before);
    for (const l of [0, 2, 10]) expected.set(targets[l], original.get(targets[l]));
    expected.delete(targets[1]);
    restore(proof);
    assert.deepEqual(calls, [targets[0], targets[1], targets[2], targets[10]]);
    assert.ok(equalFiles(current(), expected));
    simulateCommit();
    assert.ok(equalFiles(current(), before));
    assert.throws(() => restore(proof), /rejected/);
    assert.equal(calls.length, 4);
    assert.ok(equalFiles(current(), before));
  }));

test('partial failure: no continuation, whole-directory rollback or retry', () =>
  exercise(({ current, original, calls, proof, restore, put }) => {
    const before = current(), partial = new Map(before);
    partial.set(targets[0], original.get(targets[0]));
    assert.throws(() => restore(proof, 2), /injected failure/);
    assert.ok(equalFiles(current(), partial));
    assert.throws(() => restore(proof), /rejected/);
    put(targets[0], 90);
    assert.ok(equalFiles(current(), before)); // a digest conflict cannot mask a retry bug
    assert.throws(() => restore(proof), /rejected/);
    assert.deepEqual(calls, targets.slice(0, 2));
  }));

test('one pinned commit; operation, mapping, source and backup cannot be substituted', () =>
  exercise(({ calls, link, receipt, proof, restore }) => {
    assert.throws(() => link(receipt), /rejected/);
    for (const key of Object.keys(proof)) {
      assert.throws(() => restore({ ...proof, [key]: randomUUID() }), /rejected/);
    }
    assert.deepEqual(calls, []);
  }));

const invalid = {
  'target changed': f => f.put(targets[10], 101),
  'target newly present': f => f.put(targets[9], 1),
  'target disappeared': f => f.remove(targets[5]),
  'global missing': f => f.remove(globalName),
  'global temp': f => f.put(`${globalName}-temp`, 1),
  'island temp': f => f.put(`${targets[10]}-temp`, 1),
  'old land': f => f.put(island(0, 11), 1),
  'unknown campaign': f => f.put(island(10, 0), 1),
  'unknown variant': f => f.put(`${targets[1]}.bak`, 1),
  'noncanonical number': f => f.put(island('00', 1), 1),
  'damaged backup': f => fs.writeFileSync(join(f.copy, targets[10]), Buffer.from([0, 255, 11])),
  'missing backup': f => fs.unlinkSync(join(f.copy, targets[2])),
  'unexpected backup': f => fs.writeFileSync(join(f.copy, targets[1]), 'extra'),
  'backup temp': f => fs.writeFileSync(join(f.copy, `${targets[0]}-temp`), 'temp'),
  'damaged shared copy': f => fs.writeFileSync(join(f.copy, globalName), 'bad'),
  'directory': f => fs.mkdirSync(join(f.live, island(3, 1))),
  'hard link': f => fs.linkSync(join(f.live, globalName), join(f.live, island(3, 1))),
  'symlink or junction': f => fs.symlinkSync(f.copy, join(f.live, island(3, 1)), 'junction'),
};
for (const [label, mutate] of Object.entries(invalid)) {
  test(`reject before dispatch: ${label}`, () => exercise(f => {
    mutate(f);
    // Even an updated claim must not re-pin a conflicting target set.
    if (label.startsWith('target')) {
      const digestNow = digest(f.current());
      assert.throws(() => f.link({ ...f.receipt, digest: digestNow }), /rejected/);
      assert.throws(() => f.restore({ ...f.proof, digest: digestNow }), /rejected/);
    }
    assert.throws(() => f.restore(f.proof), /rejected/);
    assert.deepEqual(f.calls, []);
  }));
}
