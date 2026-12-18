// Node 24, offline only. --profile or --survey round-<id>, --private-blocks or --private-gates round-<export> round-<restart>.
import assert from 'node:assert/strict';
import { execFileSync, spawnSync } from 'node:child_process';
import { createHash, randomUUID } from 'node:crypto';
import { constants, copyFileSync, lstatSync, mkdirSync, readFileSync, readdirSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { gunzipSync, gzipSync } from 'node:zlib';
import { backup, linkCommit, restore, validateFormat } from './recovery.mjs';

const audit = fileURLToPath(new URL('../global-audit/audit.mjs', import.meta.url));
const dll = fileURLToPath(new URL('../first-slot-file-backup/bin/Release/net6.0/Regression.dll', import.meta.url));
const hash = bytes => createHash('sha256').update(bytes).digest('hex');
const id = () => randomUUID().replaceAll('-', '');

function isolated(action) {
  const run = id(), dir = join(tmpdir(), 'kti-backup-' + run);
  mkdirSync(dir, { mode: 0o700 });
  try { return action(dir, run); }
  finally { rmSync(dir, { recursive: true, maxRetries: 3 }); }
}

// 每步独立进程，续玩不注入身份对象或航行进度。
function processStep(mode, run, difficulty, entry, file, expected = 0) {
  const child = spawnSync(process.env.DOTNET || 'dotnet', ['--roll-forward', 'Major', dll,
    mode, run, String(difficulty), entry, file], { encoding: 'utf8', timeout: 120000, stdio: 'pipe' });
  if (child.error || child.status !== expected) {
    console.error(`${mode} difficulty=${difficulty} expected=${expected} actual=${child.status}`);
    throw new Error('Unexpected drill exit');
  }
  return child.stdout;
}

function campaign(dir, run, difficulty, lost = false, sailed = false) {
  const source = join(dir, 'source', 'global-v35');
  const input = readFileSync(source), before = split(input);
  const report = JSON.parse(processStep(lost ? 'lost-receipt' : sailed ? 'voyage' : 'campaign', run, difficulty,
    hash(before.entry), hash(input).toUpperCase()));
  assert(/^[a-f0-9]{32}$/.test(report.backupId));
  const files = join(dir, 'archive', report.backupId, 'files');
  assert.deepEqual(readdirSync(files), ['global-v35']);
  const path = join(files, 'global-v35');
  assert(readFileSync(path).equals(input) && readFileSync(source).equals(input));
  const staged = join(dir, 'staged'), raw = readFileSync(staged), after = split(raw);
  assert(hash(raw).toUpperCase() === report.file && hash(after.entry).toUpperCase() === report.entry);
  assert(before.prefix.equals(after.prefix) && before.suffix.equals(after.suffix));
  const { Creation: creation, Voyage: voyage } = JSON.parse(after.entry);
  assert(creation.OperationId.replaceAll('-', '') === run && creation.BackupId.replaceAll('-', '') === report.backupId);
  assert(creation.Difficulty === difficulty && creation.Owner.UiSlot === 1 && creation.Challenge === 0);
  assert(voyage.Current === (sailed ? 2 : 1) && voyage.Islands.length === 5 && voyage.Islands[0].Visited);
  assert.deepEqual(voyage.Islands.map(i => i.FirstVisit), sailed ? [1,3,2,0,0] : [1,0,0,0,0]);
  assert.deepEqual(creation.Owner, voyage.Owner);
  const sidecar = join(dir, 'five-island-ui1.json');
  assert(readdirSync(dir).includes('five-island-ui1.json') === !lost);
  // 首项摘要绑定已确认的保存，整档摘要只绑定本轮读取。
  const resume = (expected, d = difficulty, entry = report.entry, snapshot = raw) =>
    processStep('resume', run, d, entry, hash(snapshot), expected);
  const loaded = resume(lost ? 2 : 0);
  if (!lost) assert.equal(loaded.trim(), report.layoutDigest);
  assert(readFileSync(staged).equals(raw));
  return { path, backupId: report.backupId, staged, raw, after, sidecar, resume };
}

// The test fixture uses the visit ordinal as a distinct island time marker. Never use this
// convention to infer the order of a real campaign or to grant permission to save.
function matchesIslandFixture(first, voyage) {
  const rows = first._islands;
  if (!Array.isArray(rows) || !Number.isInteger(voyage.Current) || voyage.Current < 1 || voyage.Current > 5 ||
      first.currentLand !== voyage.Current - 1 || !Number.isFinite(first.playTimeDays) || first.playTimeDays <= 0 ||
      !Array.isArray(voyage.Islands) || voyage.Islands.length !== 5 || !rows[first.currentLand]) return false;
  const order = voyage.Islands.map(island => island.FirstVisit);
  const visits = order.filter(n => n > 0).length;
  if (rows.length !== order.findLastIndex(n => n > 0) + 1 || !Array.isArray(first.visitedIslands) ||
      first.visitedIslands.length !== visits || new Set(first.visitedIslands).size !== visits) return false;
  return order.every((n, land) => n === 0 ? rows[land] == null : Number.isInteger(n) && n > 0 && n <= visits &&
    first.visitedIslands[n - 1] === land && rows[land]?.land === land && rows[land]?.playTimeDays === n);
}

function campaignTests() {
  const voyage = { Current: 2, Islands: [1, 3, 2, 0, 0].map(FirstVisit => ({ FirstVisit })) };
  const fixture = { currentLand: 1, playTimeDays: 51, visitedIslands: [0, 2, 1],
    _islands: [1, 3, 2].map((playTimeDays, land) => ({ land, playTimeDays })) };
  assert(matchesIslandFixture(fixture, voyage));
  const [one, two, three] = fixture._islands;
  for (const change of [{ _islands: [] }, { _islands: [one, null, three] }, { _islands: [one, three, two] },
    { _islands: [one, two] }, { _islands: [one, two, three, null] }, { currentLand: 2 }, { visitedIslands: [0, 1, 2] },
    { playTimeDays: 0 }, { _islands: [one, { ...two, playTimeDays: 2 }, three] }])
    assert(!matchesIslandFixture({ ...fixture, ...change }, voyage));
  assert(!matchesIslandFixture(fixture, { ...voyage, Current: 1 }));
  console.log('PASS embedded island headers: active land, first-visit order, missing, stale, swapped and extra records');
  for (const name of ['island-v35-c0-l0', 'island-v35-c0-l10', 'island-v35-c0-l4-temp',
    'global-v35-temp', 'island-v35-c9-l1-temp', 'island-v35-c0-l11', 'island-v35-c9-l10']) isolated((dir, run) => {
    const source = join(dir, 'source'), archive = join(dir, 'archive');
    mkdirSync(source);
    mkdirSync(archive);
    const initial = gzipSync('{"campaigns":[{"old":true}' + ',null'.repeat(9) + ']}');
    const side = Buffer.from('independent island');
    writeFileSync(join(source, 'global-v35'), initial, { flag: 'wx' });
    writeFileSync(join(source, name), side, { flag: 'wx' });
    if (name === 'island-v35-c9-l10') {
      campaign(dir, run, 2);
    } else {
      processStep('campaign', run, 2, hash(split(initial).entry), hash(initial).toUpperCase(), 1);
      assert.deepEqual(readdirSync(dir).sort(), ['archive', 'source']);
      assert.deepEqual(readdirSync(archive), []);
    }
    assert.deepEqual(readdirSync(source).sort(), ['global-v35', name]);
    assert(readFileSync(join(source, name)).equals(side) && readFileSync(join(source, 'global-v35')).equals(initial));
  });
  console.log('PASS 7 side inventories: old first-slot islands, out-of-range and temporary files refused; last-slot island preserved');
  for (let d = 0; d <= 4; d++) for (const mode of ['campaign', 'voyage', 'lost-receipt', 'skip-write', 'reselect']) isolated((dir, run) => {
    mkdirSync(join(dir, 'source'));
    mkdirSync(join(dir, 'archive'));
    const source = join(dir, 'source', 'global-v35');
    const initial = gzipSync('{"shared":9007199254740993,"campaigns":[{"old":true},{"day":20}' + ',null'.repeat(8) + ']}');
    writeFileSync(source, initial, { flag: 'wx' });
    if (mode === 'reselect') {
      processStep(mode, run, d, hash(split(initial).entry), hash(initial).toUpperCase());
      assert.deepEqual(readdirSync(dir).sort(), ['archive', 'source']);
      assert(readdirSync(join(dir, 'archive')).length === 1 && readFileSync(source).equals(initial));
      return;
    }
    if (mode === 'skip-write') {
      const report = JSON.parse(processStep(mode, run, d, hash(split(initial).entry), hash(initial).toUpperCase()));
      const raw = readFileSync(join(dir, 'staged'));
      assert(gunzipSync(raw).equals(gunzipSync(initial)) && readFileSync(source).equals(initial));
      assert.notEqual(hash(split(raw).entry).toUpperCase(), report.entry);
      assert(!readdirSync(dir).includes('five-island-ui1.json'));
      processStep('resume', run, d, report.entry, hash(raw), 2);
      return;
    }
    const lost = mode === 'lost-receipt';
    const { staged, raw, after, sidecar, resume } = campaign(dir, run, d, lost, mode === 'voyage');
    if (lost) {
      assert(!readdirSync(dir).includes('five-island-ui1.json'));
      return;
    }
    const originalSidecar = readFileSync(sidecar);
    resume(2, (d + 1) % 5);
    resume(2, d, hash(Buffer.from('unrelated request')));
    // 合成后槽和共享字段已推进：旧观察必须失效，重新观察后首项仍可续玩且不重发身份。
    const newer = gzipSync(`{"shared":9007199254740994,"campaigns":[${after.entry},{"day":21}${',null'.repeat(8)}]}`);
    writeFileSync(staged, newer);
    resume(2);
    resume(0, d, undefined, newer);
    assert(readFileSync(staged).equals(newer) && readFileSync(sidecar).equals(originalSidecar));
    const moved = gzipSync(`{"shared":9007199254740994,"campaigns":[{"day":21},${after.entry}${',null'.repeat(8)}]}`);
    writeFileSync(staged, moved);
    resume(2, d, undefined, moved);
    assert(readFileSync(staged).equals(moved));
    // 摘要匹配也不能接受首次访问跳岛。
    const invalid = JSON.parse(after.entry);
    invalid.Voyage.Islands[4].Visited = true;
    invalid.Voyage.Islands[4].FirstVisit = 5;
    const gap = Buffer.from(JSON.stringify(invalid));
    const invalidFile = gzipSync(Buffer.concat([after.prefix, gap, after.suffix]));
    writeFileSync(staged, invalidFile);
    resume(2, d, hash(gap), invalidFile);
    // 替档即使提供匹配的新摘要也不能继承旧身份。
    const content = JSON.parse(after.entry);
    content.Creation.Generation = randomUUID();
    const other = Buffer.from(JSON.stringify(content));
    const replaced = gzipSync(Buffer.concat([after.prefix, other, after.suffix]));
    writeFileSync(staged, replaced);
    resume(2, d, hash(other), replaced);
    assert(readFileSync(staged).equals(replaced) && readFileSync(sidecar).equals(originalSidecar));
    writeFileSync(staged, raw);
    writeFileSync(sidecar, originalSidecar.subarray(0, -1));
    resume(2);
    assert(readFileSync(sidecar).equals(originalSidecar.subarray(0, -1)));
    assert(readFileSync(source).equals(initial) && readFileSync(staged).equals(raw));
  });
  console.log('PASS 5 difficulties: independent disk resume, lost receipt without replay, wrong difficulty, stale digest, replacement and truncated identity');
  console.log('PASS fresh sibling and shared progress preserved; stale observation and relocated campaign rejected');
  console.log('PASS launcher to disk for five choices; selecting away and back after backup prevents dispatch');
  console.log('PASS skipped writes: unchanged slots, no receipt, replay or resume identity on all five difficulties');
  console.log('PASS 1-3-1-2 cross-process restore: technology, mixed wave eligibility and all five layout digests');
}

// Send independent expected digests and whole documents, never the JS offsets.
function checkSplice(before, after, from, to, accepted = true) {
  const size = bytes => {
    const length = Buffer.alloc(4);
    length.writeUInt32LE(bytes.length);
    return length;
  };
  const input = Buffer.concat([Buffer.from(hash(from), 'hex'), Buffer.from(hash(to), 'hex'),
    size(before), before, size(after), after]);
  const result = spawnSync(process.env.DOTNET || 'dotnet', ['--roll-forward', 'Major', dll, 'splice'],
    { input, stdio: 'pipe', timeout: 60000 });
  assert(!result.error && result.status === (accepted ? 0 : 2));
}

// Entirely synthetic: another campaign and a shared field progressed after backup.
function laterProgress() {
  const old = Buffer.from('{"day":8}'), next = Buffer.from('{"day":1}');
  const doc = (entry, day, shared) => Buffer.from(`{"shared":${shared},"campaigns":[${entry},{"day":${day}}${',null'.repeat(8)}]}`);
  const original = doc(old, 10, 3), staged = doc(next, 10, 3), current = doc(next, 11, 4);
  const request = { context: 'synthetic', uiSlot: 1, nativeSlot: 7, index: 0, mappingId: 'fixture',
    operationId: randomUUID(), backupId: randomUUID(), originalSourceId: 'copy', originalSha256: hash(old) };
  const proof = (purpose, entry) => ({ ...request, verified: true, occupied: true, purpose,
    sourceId: purpose === 'original' ? 'copy' : 'simulation', entrySha256: hash(entry) });
  const handle = backup(gzipSync(original), request, proof('original', old));
  linkCommit(gzipSync(staged), handle, request, proof('committed', next));
  const recovered = gunzipSync(restore(gzipSync(current), handle, request, proof('expected-current', next)));
  assert(recovered.equals(doc(old, 11, 4)));
  checkSplice(current, recovered, next, old);
  checkSplice(current, original, next, old, false);
  checkSplice(current, doc(old, 10, 4), next, old, false);
  checkSplice(current, doc(old, 11, 3), next, old, false);
}

// After strict validation, locate the first object of the root list without
// round-tripping numbers, whitespace or escapes through JSON.stringify.
function split(input) {
  assert(validateFormat(input));
  const bytes = gunzipSync(input);
  const text = bytes.toString('utf8');
  const tokens = text.matchAll(/"(?:[^"\\]|\\.)*"|[{}[\]]/g);
  let depth = 0, start;
  for (const token of tokens) {
    const s = token[0];
    if (s[0] === '"') {
      if (depth === 1 && JSON.parse(s) === 'campaigns' && /^\s*:/.test(text.slice(token.index + s.length))) {
        assert.equal(tokens.next().value[0], '[');
        const first = tokens.next().value;
        assert.equal(first[0], '{');
        start = first.index;
        depth += 2;
      }
    } else if (s === '{' || s === '[') depth++;
    else if (--depth === 2 && start !== undefined) {
      const left = Buffer.byteLength(text.slice(0, start));
      const right = Buffer.byteLength(text.slice(0, token.index + 1));
      return { bytes, prefix: bytes.subarray(0, left), entry: bytes.subarray(left, right), suffix: bytes.subarray(right) };
    }
  }
  throw new Error('missing target');
}

function compare(left, right, changedIndices) {
  const report = execFileSync(process.execPath, [audit, left, right], {
    encoding: 'utf8', stdio: ['ignore', 'pipe', 'pipe']
  });
  assert.deepEqual(JSON.parse(report), { campaignsLengths: [10, 10], changedIndices, outsideChanged: false });
}

// 只接受固定存档清单；条目名仅作比较，不能用清单中的路径打开文件。
function mainInventory(parent) {
  const path = join(parent, 'save-before.sha256.json');
  const stat = lstatSync(path);
  assert(stat.isFile() && stat.nlink === 1 && stat.size < 65536);
  const raw = readFileSync(path);
  assert.equal(hash(raw), '6542b7570764c0d6100a7c56ce004d6a08ad4301fc82560db91d898852121b42');
  const entries = JSON.parse(new TextDecoder('utf-8', { fatal: true }).decode(raw));
  const files = entries.filter(e => e.Kind === 'File' && /^Release[\\/]/.test(e.Path))
    .map(e => [e.Path.slice(8), e.SHA256.toLowerCase()]);
  assert.equal(files.length, 7);
  return files.sort(([a], [b]) => a < b ? -1 : a > b ? 1 : 0);
}

function checkStartup(path, mode) {
  const report = execFileSync(process.execPath, ['--permission', `--allow-fs-read=${path}`, audit,
    '--check-startup', mode, path], { encoding: 'utf8', stdio: ['ignore', 'pipe', 'pipe'] });
  assert.deepEqual(JSON.parse(report), { matches: true, writeAllowed: false });
}

// Verify a completed private launch independently of the Unity JSON reader. No live paths.
function profile(round, { survey: requireSurvey = false, currentBuild = requireSurvey, autosave = false, previous } = {}) {
  assert(/^round-[a-f0-9]{32}$/.test(round));
  const folder = (...parts) => {
    let dir = tmpdir();
    for (const part of parts) {
      dir = join(dir, part);
      assert(lstatSync(dir).isDirectory());
    }
    return dir;
  };
  const file = (name, ...parts) => {
    const path = join(folder('opencode', 'ktc-menu-trial-1217', round, ...parts), name);
    const stat = lstatSync(path);
    assert(stat.isFile() && stat.nlink === 1 && stat.size > 0 && stat.size <= 16 << 20);
    return path;
  };
  const name = 'global-v35';
  const before = file(name, 'before', 'saves', 'Release'), after = file(name, 'after', 'saves', 'Release');
  const path = file(name, 'input');
  assert.deepEqual(readdirSync(folder('opencode', 'ktc-menu-trial-1217', round, 'input')), [name]);
  const original = split(readFileSync(before)), seed = split(readFileSync(path));
  const restored = !seed.entry.equals(original.entry);
  if (requireSurvey) assert(restored);
  compare(before, after, []);
  compare(before, path, restored ? [0] : []);
  checkStartup(before, 'selector');
  checkStartup(path, restored ? 'main' : 'selector');
  if (restored) {
    const donor = readFileSync(file('donor.gz'));
    if (previous) {
      assert(requireSurvey && !autosave && previous.restored && previous.autosave);
      assert(donor.equals(readFileSync(previous.file(name, 'output'))));
      assert(readFileSync(before).equals(readFileSync(previous.file(name, 'after', 'saves', 'Release'))));
    } else {
      const inventory = mainInventory(folder('kingdom-two-mod-flow-20261213-025600-24aa2f6b'));
      assert.equal(hash(donor), new Map(inventory).get(name));
    }
    const first = split(donor).entry;
    assert(seed.entry.equals(first) && original.prefix.equals(seed.prefix) && original.suffix.equals(seed.suffix));
    checkSplice(original.bytes, seed.bytes, original.entry, first);
    checkSplice(seed.bytes, original.bytes, first, original.entry);
  } else assert(seed.bytes.equals(original.bytes));
  const data = JSON.parse(seed.bytes);
  const key = row => [row.realStartDateTime, row.biomeIndex, row.challengeId].join(':');
  assert(data._currentCampaign === 0 && new Set(data.campaigns.map(key)).size === 10);
  assert(restored === (key(data.campaigns[0]) !== key(JSON.parse(original.entry))));
  const log = readFileSync(file('LogOutput.log', 'after', 'logs'), 'utf8');
  const unity = readFileSync(file('Player.log', 'after', 'saves'), 'utf8');
  assert(!/^(?:[\w.]+Exception:|Crash!!!)/m.test(unity));
  const events = readFileSync(file('events.txt'), 'utf8');
  const candidate = hash(readFileSync(file('candidate.dll'))).toUpperCase();
  assert(!/\b(?:primary|cleanup) .+ at /.test(events));
  for (const marker of [`deployed ${candidate}`, 'Steam parent verified count=1', 'close complete',
    'restoreDll verified', 'restoreConfig verified', 'nonlog diff rows: 0', 'auditRound verified',
    `finished: profile startup=${restored ? 'main' : 'selector'} sibling audit passed`]) assert(events.includes(marker));
  assert.deepEqual(readdirSync(folder('opencode', 'ktc-menu-trial-1217', round, 'empty')), []);
  const outputs = readdirSync(folder('opencode', 'ktc-menu-trial-1217', round, 'output'));
  if (!autosave) assert.deepEqual(outputs, []);
  const owner = log.split(/\r?\n/).filter(line => line.includes('Phase 0 owner verification passed: targets='));
  assert.equal(owner.length, 1);
  const legacy = owner[0].includes('targets=20;');
  assert(!currentBuild || !legacy);
  assert.equal(owner[0].includes('IslandSaveData.SerializeObjects postfixes=1;'), legacy);
  assert.equal(owner[0].split('IslandSaveData.Save postfixes=1;').length, 2);
  for (const text of [`Profile drill installed routes=6 restore=${restored ? 'True' : 'False'} private=true`,
    `owner verification passed: targets=${legacy ? 20 : 19};`,
    'Profile drill route=load global=True output=False',
    'Profile drill IO PASS routes=6 inputStable=true outputVerified=true bypass=0',
    'Profile drill paired rows=10 distinct=10 activeFirst=true inputStable=true agentStable=true'])
    assert(log.split(text).length === 2);
  assert(!/Profile drill failed|Exception|\[Error|installation failed/.test(log));
  if (!autosave) assert(!/Profile drill route=.*output=True/.test(log));
  if (restored) {
    assert(log.includes('event=loaded-save') && log.includes('program=RunningGame;'));
    assert(!/event=(?:pop-failed|loaded-new)|window=Invalid/.test(log));
    const steps = [...log.matchAll(/Profile drill menu step=(\d+) target=(\d+) revision=(\d+) batch=(\d+) visible=(\d+)/g)];
    assert.deepEqual(steps.map(m => +m[2]), [0, 2, 4, 6, 8, 9, 0]);
    let covered = 0;
    for (const [i, step] of steps.entries()) {
      assert(+step[1] === i && step[3] === steps[0][3] && step[4] === steps[0][4] && +step[4] > 0);
      assert(+step[5] < 1024 && (+step[5] & (1 << +step[2])));
      covered |= +step[5];
    }
    assert(covered === 1023 && log.includes('Profile drill menu PASS labels=10 selected=0 confirmed=false'));
    const rev = BigInt(steps[0][3]);
    const back = [...log.matchAll(/Phase 0 slot trace sample=\d+\/128 event=Back cancelRequested=true/g)];
    assert.equal(back.length, 1);
    assert(back[0].index > steps.at(-1).index);
    if (requireSurvey) {
      assert.equal(log.split('Profile drill panel observer installed=True').length, 2);
      const binding = [...log.matchAll(/Profile drill panel binding PASS labels=10 native=(\d+) writeAllowed=false/g)];
      assert(binding.length === 1 && +binding[0][1] === data._currentCampaign &&
        binding[0].index > steps.at(-1).index && binding[0].index < back[0].index);
      assert(!log.includes('panel binding Rejected'));
      const loading = autosave ? log.slice(0, back[0].index) : log;
      const timeline = [...loading.matchAll(/Level timeline seq=(\d+) frame=(\d+) revision=(\d+) event=([\w-]+)([^\r\n]*)/g)];
      assert.deepEqual(timeline.slice(0, 5).map(t => t[4]),
        ['cleared', 'pop-ok', 'game-loaded', 'loaded-save', 'campaign-applied']);
      assert(timeline.every((t, i) => +t[1] === i + 1 && BigInt(t[3]) === rev &&
        (i < 5 ? t[2] === timeline[0][2] : t[4] === 'tick')));
      assert([1, 3, 4].every(i => timeline[i][5].includes('bound=True')));
      const stable = timeline.find((t, i) => i > 5 && t[5].includes('bound=True window=StableRestore terrain=True rechecked=True') &&
        timeline[i - 1][5].includes('bound=True window=Sampling') && +t[2] === +timeline[i - 1][2] + 1);
      assert(stable && stable.index < steps[0].index);
      const survey = [...log.matchAll(/Profile drill survey (.+?) readOnly=true/g)];
      assert(survey.length === 1 && survey[0].index > timeline[4].index && survey[0].index < steps[0].index);
      const placed = survey[0][1] === 'PASS island=1 measured=10 planned=10 rebuilt=10 syntheticVoyage=true';
      const gap = /^blocked stage=capacity measured=10 extraLeft=(\d+) extraRight=(\d+) hypothetical=true minimal=true planned=10 rebuilt=10 syntheticVoyage=true$/.exec(survey[0][1]);
      assert(placed || gap && (+gap[1] > 0 || +gap[2] > 0));
      console.log(`PASS read-only panel binding, consecutive frames and 10 measurements, layout=${placed ? 'fits' : 'insufficient space'}`);
    }
    assert(!/Phase 0 slot trace .*event=(?:Load|Start|Restart|Create|Switch) /.test(log.slice(steps[0].index)));
    let last = back[0].index;
    for (const marker of [`menu back before=${rev} after=${rev + 1n}`,
      ...(legacy ? [] : ['panel snapshot invalidated by=Back writeAllowed=false']), 'menu continue requested',
      `menu resumed revision=${rev + 1n} sameWorld=true`, 'menu PASS labels=10 selected=0 confirmed=false']) {
      const message = 'Profile drill ' + marker;
      const index = log.indexOf(message);
      assert(index > last && index === log.lastIndexOf(message));
      last = index;
    }
    if (autosave) {
      assert(requireSurvey && !legacy && events.includes('private natural save observed after resume'));
      assert(!/Profile drill route=.*output=True|saveObservation seq=/.test(log.slice(0, last)));
      const afterMenu = log.slice(last);
      const land = data.campaigns[0].currentLand;
      const calls = [...afterMenu.matchAll(/Level timeline seq=\d+ frame=\d+ revision=(\d+) event=island-save-return ([^\r\n]+)/g)];
      assert.equal(calls.length, 1);
      assert(BigInt(calls[0][1]) === rev + 1n && calls[0][2].startsWith(`campaign=0 land=${land} challenge=0 `));
      for (const marker of ['point=IslandSaveReturned ', 'point=SaveReturned ', 'point=GameCallback ', 'point=GlobalCallbackWrapper ',
        'Profile drill route=async global=True output=True']) assert.equal(afterMenu.split(marker).length, 2);
      assert.equal((afterMenu.match(/Profile drill route=.*output=True/g) ?? []).length, 1);
      assert(/point=GameCallback .*result=saveSuccessFlag request=unknown firstSave=unknown/.test(afterMenu));
      assert(/point=GlobalCallbackWrapper .*result=saveSuccessFlag request=unknown firstSave=unknown/.test(afterMenu));
      assert(!/result=saveFailureFlag|candidatePath=sameSnapshots/.test(afterMenu));
      assert.deepEqual(outputs, [name]);
      const output = file(name, 'output');
      checkStartup(output, 'main');
      const raw = split(readFileSync(output));
      const measured = JSON.parse(raw.bytes);
      assert(measured._currentCampaign === 0 && measured.campaigns[0].currentLand === land);
      assert.deepEqual(measured.campaigns.map(key), data.campaigns.map(key));
      assert.notDeepEqual(measured.campaigns[0]._islands[land], data.campaigns[0]._islands[land]);
      // 共享文件被原版整体重写。保留严格验收入口，单独验证这个失败样本的首项拼接。
      if (autosave === 'strict') {
        compare(path, output, [0]);
        console.log('PASS native output preserves nine siblings and shared fields');
      } else {
        assert.equal(autosave, 'splice');
        const delta = JSON.parse(execFileSync(process.execPath, [audit, path, output], { encoding: 'utf8', stdio: 'pipe' }));
        assert.deepEqual(delta.campaignsLengths, [10, 10]);
        assert(delta.changedIndices.includes(0) && (delta.changedIndices.length > 1 || delta.outsideChanged));
        checkSplice(seed.bytes, raw.bytes, seed.entry, raw.entry, false);
        console.log(`REJECT whole native output: changed siblings=${delta.changedIndices.length - 1} shared=${delta.outsideChanged}`);
        isolated(dir => {
          const staged = join(dir, name);
          const merged = Buffer.concat([seed.prefix, raw.entry, seed.suffix]);
          checkSplice(seed.bytes, merged, seed.entry, raw.entry);
          checkSplice(merged, seed.bytes, raw.entry, seed.entry);
          writeFileSync(staged, gzipSync(merged), { flag: 'wx' });
          compare(path, staged, [0]);
          checkStartup(staged, 'main');
          const restored = split(readFileSync(staged));
          assert(restored.entry.equals(raw.entry) && Buffer.concat([restored.prefix, seed.entry, restored.suffix]).equals(seed.bytes));
        });
        console.log('PASS isolated first-entry splice, exact siblings and shared fields, world payload and reverse recovery');
      }
    }
    const trace = fileURLToPath(new URL('../slot-trace/bin/Release/net8.0/SlotTrace.Tests.dll', import.meta.url));
    const windows = execFileSync(process.env.DOTNET || 'dotnet', [trace, '--slot-windows', file('LogOutput.log', 'after', 'logs')],
      { encoding: 'utf8', stdio: ['ignore', 'pipe', 'pipe'] }).trim().split(/\r?\n/).map(line => JSON.parse(line));
    assert(windows.pop().changedWindowsWithAllIndices > 0);
    assert(windows.some(w => w.missing.length === 0 && w.frames.every(f =>
      f.Revision === +steps[0][3] && f.Batch === +steps[0][4])));
  } else assert(log.includes('Five-island carousel screen=BiomeSelect ') && !log.includes('Profile drill menu '));
  console.log(`PASS private ${restored ? 'restore' : 'selector'}: input, 10 ordered identities, exact siblings and live audit`);
  return { restored, log, events, candidate, file, autosave };
}

// An advisory extension alone cannot pass. The placement must be remeasured in a separate scene.
function privateTrace(round, sceneOnly) {
  const { log } = profile(round, { survey: true, autosave: 'splice' });
  const attempts = [...log.matchAll(/Profile drill start layout PASS attempts=(\d+) originalBounds=(true|false) planned=10 rebuilt=10 readOnly=true/g)];
  assert(attempts.length === 1 && +attempts[0][1] >= 1 && +attempts[0][1] <= 64);
  const original = attempts[0][2] === 'true';
  const advice = [...log.matchAll(/Profile drill start layout unavailable attempts=64 originalBounds=true extraLeft=(\d+) extraRight=(\d+) readOnly=true/g)];
  assert.equal(log.split('Profile drill start layout ').length, original ? 2 : 3);
  assert.equal(advice.length, original ? 0 : 1);
  const baseline = /Profile drill survey blocked stage=capacity measured=10 extraLeft=(\d+) extraRight=(\d+) /.exec(log);
  assert.equal(!!baseline, +attempts[0][1] > 1);
  if (!original) {
    const extra = +advice[0][1] + +advice[0][2];
    assert(+attempts[0][1] === 64 && baseline && extra > 0 && extra <= +baseline[1] + +baseline[2]);
    assert(baseline.index < advice[0].index && advice[0].index < attempts[0].index);
  }
  const release = 'Profile drill isolated scene PASS staged=10 rebuilt=10 inactive=true released=true sourceStable=true';
  assert(!/Scene drill (?:failed|cleanup failed)/.test(log));
  assert(attempts[0].index < log.indexOf('Scene drill unloaded') &&
    log.indexOf('Scene drill unloaded') < log.indexOf(release) && log.indexOf(release) === log.lastIndexOf(release) &&
    log.indexOf(release) < log.indexOf('Profile drill campaign button'));
  const paused = log.indexOf('Profile drill survey-paused stable=true');
  assert(log.indexOf('Profile drill menu requested') >= 0 && log.indexOf('Profile drill menu requested') < paused &&
    paused < attempts[0].index);
  console.log('PASS isolated survey scene, 10 inactive clones, reverse rebuild and release, original bounds fit=' + original);
  if (sceneOnly) return;
  assert(!log.includes('Profile drill natural rejected'));
  let last = -1;
  for (const message of ['Profile drill natural observer installed=true private=true', attempts[0][0],
    'Profile drill menu PASS labels=10 selected=0 confirmed=false', 'point=IslandSaveReturned ',
    'point=SaveReturned ', 'Profile drill route=async global=True output=True', 'point=GlobalCallbackWrapper ',
    'Profile drill natural PASS scope=private asynchronous=true closure=true task=true readback=true writeAllowed=false']) {
    const pos = log.indexOf(message);
    assert(pos > last && pos === log.lastIndexOf(message));
    last = pos;
  }
  console.log('PASS private asynchronous save trace, closure and task readback');
}

function autosaveRestart(first, second) {
  assert(first !== second);
  const previous = profile(first, { survey: true, autosave: 'splice' });
  const resumed = profile(second, { survey: true, previous });
  assert(previous.candidate === resumed.candidate);
  const ids = [previous, resumed].map(({ events }) => {
    const rows = [...events.matchAll(/ pid (\d+) start /g)];
    assert(rows.length === 1 && events.includes(`owner=${rows[0][1]} session=`));
    return rows[0][1];
  });
  assert.notEqual(ids[0], ids[1]);
  console.log('PASS independent Steam restart from the prior private autosave first entry, ten panel identities rechecked');
}

function privateBlocks(first, second, gates) {
  assert(first !== second);
  const a = profile(first, { currentBuild: gates }), b = profile(second, { currentBuild: gates });
  assert(!a.restored && !b.restored && a.candidate === b.candidate);
  function processId({ events, log }) {
    const ids = [...events.matchAll(/ pid (\d+) start /g)];
    assert(ids.length === 1 && events.includes(`owner=${ids[0][1]} session=`));
    assert(!/Inactive probe blocked|Scene drill failed|activeScene="main"/.test(log));
    for (const marker of ['Inactive probe rebuilt item=core.portal count=6 nativeIds=true detached=true',
      'Inactive probe rebuilt item=extras.cerberus count=1 nativeIds=true detached=true',
      'Inactive probe complete regularClosed=true cerberusUnsolved=true']) assert.equal(log.split(marker).length, 2);
    return +ids[0][1];
  }
  const exported = processId(a);
  assert(exported !== processId(b));
  const packet = JSON.parse(readFileSync(a.file('world-fixture.json')));
  assert(packet.Pid === exported && packet.Version === 1 && packet.Round.replaceAll('-', '') === first.slice(6));
  assert(!/World restart PASS|Gate restart PASS/.test(a.log) && !/World roster PASS|Gate roster PASS|Block stream PASS/.test(b.log));
  assert.equal(a.log.split('Block stream PASS ').length, 21);
  assert.equal(a.log.split('Primary restore PASS ').length, 11);
  assert.equal(a.log.split('Gate roster PASS ').length, gates ? 3 : 1);
  const routes = [...a.log.matchAll(/World roster PASS second=([23]) visits=5 returns=5 payload=WorldData pending=14 isolated=true/g)];
  assert.deepEqual(routes.map(m => +m[1]), [2, 3]);
  let start = 0;
  for (const route of routes) {
    const segment = a.log.slice(start, route.index);
    const rows = [...segment.matchAll(/Primary restore PASS island=(\d+) placed=(\d+) reloaded=(\d+) returned=(\d+) repeat=0 inactive=true syntheticTerrain=true/g)];
    const counts = +route[1] === 2 ? [8, 10, 8, 8, 6] : [8, 9, 9, 8, 6];
    const retired = gates && +route[1] === 3 ? 8 : 0;
    if (gates) assert.equal(segment.split(`Gate roster PASS second=${route[1]} captured=18 retired=${retired} rebuilt=${18 - retired}`).length, 2);
    assert.deepEqual(rows.map(m => +m[1]).sort(), [1, 2, 3, 4, 5]);
    for (const [, island, placed, reloaded, returned] of rows) {
      const initial = gates ? [0, 2, 4, 6, 6][island - 1] : 0;
      const remaining = initial - (retired && initial ? 2 : 0);
      const count = counts[island - 1] + initial;
      assert(+placed === count && +reloaded === count && +returned === counts[island - 1] - 1 + remaining);
      for (const [n, portals] of [[count, initial], [+returned, remaining]]) {
        const components = 2 * n - [3, 4, 3, 4, 1][island - 1] + portals;
        assert.equal(segment.split(`Block stream PASS island=${island} objects=${n} nativeComponents=${components} revisions=1 detached=true nativeIds=true`).length, 2);
      }
    }
    start = route.index + route[0].length;
  }
  assert.equal(b.log.split('Gate restart PASS ').length, gates ? 2 : 1);
  if (gates) assert(b.log.includes('Gate restart PASS retired=8 rebuilt=10'));
  assert.equal(b.log.split(`World restart PASS islands=5 rebuilt=${gates ? 45 : 35} picked=14 repeat=0 simulatedCompletion=true isolated=true`).length, 2);
  console.log(gates ? 'PASS two routes, 58 primaries each, 45 on restart with 10 gates and 8 retired' :
    'PASS private block fixtures: two routes, 40 primaries each, 35 on restart, six closed gates checked separately');
}

// Optional full-directory integration: accept only a captured, pre-launch fixture under TEMP.
// No simulator or recovery call receives a path inside the evidence directory.
function fromSnapshot(dir, run, round) {
  const main = round === 'main-1213';
  assert(main || /^round-[a-f0-9]{32}$/.test(round));
  const parts = main ? ['kingdom-two-mod-flow-20261213-025600-24aa2f6b', 'save-backup', 'Release']
    : ['opencode', 'ktc-1216-menu', round, 'before', 'saves', 'Release'];
  let root = tmpdir();
  for (const part of parts) {
    root = join(root, part);
    assert(lstatSync(root).isDirectory());
  }
  const source = join(dir, 'source'), archive = join(dir, 'archive');
  mkdirSync(source); mkdirSync(archive);
  const inventory = path => readdirSync(path).sort().map(n => [n, hash(readFileSync(join(path, n)))]);
  for (const name of readdirSync(root)) {
    const input = join(root, name), stat = lstatSync(input);
    assert(stat.isFile() && stat.nlink === 1 && stat.size > 0 && stat.size <= 16 << 20);
    copyFileSync(input, join(source, name), constants.COPYFILE_EXCL);
  }
  const before = inventory(root);
  if (main) assert.deepEqual(before, mainInventory(join(tmpdir(), parts[0])));
  assert.deepEqual(inventory(source), before);
  const result = campaign(dir, run, 2);
  assert.deepEqual(inventory(source), before);
  assert.deepEqual(inventory(root), before);
  return result;
}

function nativeRoot(round) {
  assert(/^round-[a-f0-9]{32}$/.test(round));
  let root = tmpdir();
  for (const part of ['opencode', 'ktc-native-slots-1216', round]) {
    root = join(root, part);
    assert(lstatSync(root).isDirectory());
  }
  return root;
}

// Reopen a completed Steam drill in another process. The folder name was frozen before dispatch.
function nativeCopy(dir, round) {
  const root = nativeRoot(round);
  const candidates = readdirSync(root).filter(x => /^disk-[a-f0-9]{32}$/.test(x));
  assert.equal(candidates.length, 1);
  const folder = candidates[0], disk = join(root, folder);
  assert(lstatSync(disk).isDirectory());
  assert.deepEqual(readdirSync(disk), ['global-v35']);
  function local(target, ...parts) {
    let parent = root;
    for (const name of parts) {
      parent = join(parent, name);
      assert(lstatSync(parent).isDirectory());
    }
    const src = join(parent, 'global-v35'), stat = lstatSync(src);
    assert(stat.isFile() && stat.nlink === 1 && stat.size <= 16 << 20);
    const path = join(dir, target);
    copyFileSync(src, path, constants.COPYFILE_EXCL);
    return path;
  }
  const path = local('source-native', 'before', 'saves', 'Release');
  const liveAfter = local('after-native', 'after', 'saves', 'Release');
  assert(readFileSync(path).equals(readFileSync(liveAfter)));
  const staged = local('staged', folder), raw = readFileSync(staged), after = split(raw);
  const first = JSON.parse(after.entry);
  const events = join(root, 'events.txt');
  const logStat = lstatSync(events);
  assert(logStat.isFile() && logStat.nlink === 1 && logStat.size <= 65536);
  const records = readFileSync(events, 'utf8');
  const choices = [...records.matchAll(/progress=5\/5 selectedDifficulty=([0-4]) snapshot=PASS/g)];
  // Historical fixed-difficulty fixtures are distinct from carousel selection tests.
  const expected = records.includes('selectedDifficulty=') ? Number(choices[0]?.[1]) : 4;
  if (choices.length) assert(choices.length === 1 && records.includes(`verified carousel choice=${expected} reconfirmed=true`));
  assert(first.challengeId === 0 && first.maxIslands === 5 && first.currentLand === 1 && first.difficultyLevel === expected);
  const text = first.customChallengeSettingsString;
  assert(text.startsWith('KTI5/2/') && text.length <= 1400000);
  const bytes = Buffer.from(text.slice(7), 'base64');
  assert(bytes.toString('base64') === text.slice(7));
  const {Version, Creation: c, Voyage: v} = JSON.parse(bytes);
  assert(Version === 2 && c.NativeSlot === 0 && c.Owner.UiSlot === 1 && c.Challenge === 0 && c.Difficulty === expected);
  assert(c.OperationId.replaceAll('-', '') === folder.slice(5) && c.EnvironmentId === 'fixture');
  assert.deepEqual(v.Owner, c.Owner);
  assert.deepEqual(v.Islands.map(i => i.FirstVisit), [1,3,2,0,0]);
  assert(v.Current === 2 && v.Progress.Purchased === 1 && v.Islands[1].BonusReleased && v.Islands[1].CollectedMask === 2);
  if (records.includes('embeddedIslands=') || first._islands?.length > 0) {
    assert(records.includes('embeddedIslands=3 currentIsland=2'));
    assert(matchesIslandFixture(first, v), 'embedded island records inconsistent with voyage');
    checkStartup(staged, 'headers');
  }
  const backupId = c.BackupId.replaceAll('-', '');
  assert(/^[0-9a-f]{32}$/.test(backupId));
  const archived = local('archive-native', 'archive', backupId, 'files');
  assert.deepEqual(readdirSync(join(root, 'archive')), [backupId]);
  assert.deepEqual(readdirSync(join(root, 'archive', backupId, 'files')), ['global-v35']);
  assert(readFileSync(archived).equals(readFileSync(path)));
  return { path: archived, raw, after, backupId, operation: folder.slice(5), creation: c, progress: bytes };
}

// Inspect only captured evidence. Pair the two separate Steam processes, not two
// reads in the same process. Menu evidence is for detached panels in both runs.
function restartPair(dir, round, restart) {
  assert.notEqual(round, restart);
  const roots = [nativeRoot(round), nativeRoot(restart)];
  const file = (root, name, limit = 16 << 20) => {
    for (const part of name.split('/')) {
      root = join(root, part);
      assert(!lstatSync(root).isSymbolicLink());
    }
    const stat = lstatSync(root);
    assert(stat.isFile() && stat.nlink === 1 && stat.size <= limit);
    return root;
  };
  const events = roots.map(root => readFileSync(file(root, 'events.txt', 65536), 'utf8'));
  const pids = events.map(log => {
    const matches = [...log.matchAll(/ pid (\d+) start /g)];
    assert.equal(matches.length, 1);
    for (const marker of ['restoreDll verified', 'restoreConfig verified', 'nonlog diff rows: 0',
      'auditRound verified', 'single preview, prefixes 6 -> 0 on F9']) assert(log.includes(marker));
    return Number(matches[0][1]);
  });
  assert(pids.every(p => p > 0) && pids[0] !== pids[1]);
  assert(events[0].includes('finished: native snapshot roundtrip and F9 cleanup verified'));
  assert(events[1].trimEnd().endsWith(`finished: read-only restart from ${round} verified`));
  assert(!readdirSync(roots[1]).some(n => /^(disk-|archive$|resume-result\.json$)/.test(n)));
  const receipt = JSON.parse(readFileSync(file(roots[0], 'resume-result.json', 16384)));
  assert(receipt.Version === 1 && receipt.Pid === pids[0] && receipt.Round.replaceAll('-', '') === round.slice(6));
  const copy = nativeCopy(dir, round);
  assert.deepEqual(receipt.Identity, copy.creation);
  const baseline = readFileSync(copy.path);
  for (const [bytes, expected] of [[baseline, receipt.Original], [copy.raw, receipt.Proposed], [copy.progress, receipt.Progress]])
    assert.equal(createHash('sha256').update(bytes).digest('base64'), expected);
  const manifest = readFileSync(file(roots[0], `archive/${copy.backupId}/manifest`, 65536));
  // BinaryWriter strings here are ASCII with single-byte length prefixes.
  let offset = 0;
  for (const token of ['first-slot-file-v1', copy.backupId, copy.operation, copy.creation.Owner.Mode, 'fixture']) {
    assert(token.length < 128 && manifest[offset++] === token.length);
    assert(manifest.subarray(offset, offset + token.length).equals(Buffer.from(token)));
    offset += token.length;
  }
  assert(manifest.readInt32LE(offset) === 1 && manifest.readInt32LE(offset + 4) === 0);
  const trace = fileURLToPath(new URL('../slot-trace/bin/Release/net8.0/SlotTrace.Tests.dll', import.meta.url));
  const windows = roots.map((root, i) => {
    const before = file(root, 'before/saves/Release/global-v35');
    const after = file(root, 'after/saves/Release/global-v35');
    assert(readFileSync(before).equals(baseline) && readFileSync(after).equals(baseline));
    compare(before, after, []);
    const log = file(root, 'after/logs/LogOutput.log');
    const text = readFileSync(log, 'utf8');
    if (events[0].includes('selectedDifficulty=')) {
      const d = receipt.Identity.Difficulty;
      const level = ['Peaceful', 'Easy', 'Normal', 'Hard', 'VeryHard'][d];
      assert(events[i].includes(`verified carousel choice=${d} reconfirmed=true`));
      const frozen = `Native choice frozen difficulty=${d}`;
      const invalid = 'Native choice invalidated; reconfirm required';
      const last = text.lastIndexOf(frozen);
      assert(text.split(frozen).length === 3 && text.split(invalid).length === 2);
      assert(text.indexOf(frozen) < text.indexOf(invalid) && text.indexOf(invalid) < last);
      assert(text.slice(text.indexOf(invalid), last).includes(`five=True biome=-5005 difficulty=${level} start=disabled`));
      assert(text.indexOf('Synthetic native slot drill: ') > last && text.includes(`selectedDifficulty=${d} snapshot=PASS`));
    }
    assert.equal((text.match(/Native copy write /g) ?? []).length, 1 - i);
    if (events[i].includes('verified panel readback=') || text.includes('Slot view copy readback queries=')) {
      assert(i === 1 && events[i].includes('verified panel readback=10/10 sameTailLabels=9/9'));
      const marker = 'Slot view copy readback queries=10/10 firstPopulated=true sameTailLabels=9/9 liveRefsStable=true';
      assert(text.split(marker).length === 2 && text.indexOf(marker) < text.indexOf('Slot view copy ready'));
      const first = JSON.parse(copy.after.entry);
      assert(first.furthestUnlockedLand === 3);
      assert.deepEqual(first.visitedIslands, [0, 2, 1]);
      assert.deepEqual(first.securedIslands, Array(5).fill(false));
    }
    if (i === 0) assert(text.includes('backupVerified=true restartReceipt=true'));
    else assert(text.includes('restart=PASS source=previousRound restored=2 advanced=4 iron=true fifthOpen=true duplicateBonus=false'));
    if (events[i].includes('verified transaction=') || text.includes('restartReceipt=true transaction=')) {
      assert(i === 0 && events[i].includes('verified transaction=Committed replay=Rejected'));
      assert(text.includes('backupVerified=true restartReceipt=true transaction=Committed replay=Rejected'));
      if (events[i].includes('nativeCreate=') || text.includes('nativeCreate=')) {
        const proof = 'transaction=Committed replay=Rejected nativeCreate=1 tailStable=9/9';
        assert(events[i].includes(`verified ${proof}`) && text.includes(`restartReceipt=true ${proof}`));
        assert(events[1].includes('verified panel readback=10/10 sameTailLabels=9/9'));
      }
    }
    const report = JSON.parse(execFileSync(process.env.DOTNET || 'dotnet', [trace, '--copy-windows', log], {stdio: 'pipe'}));
    assert(report.detachedCopy && report.passed && !report.writeAllowed && report.frames.length === 9);
    return report.frames.map(({Full, Clipped}) => ({Full, Clipped}));
  });
  assert.deepEqual(windows[0], windows[1]);
  assert(readFileSync(file(roots[0], 'candidate.dll')).equals(readFileSync(file(roots[1], 'candidate.dll'))));
}

function drill(dir, index, run, round, native = false) {
  const transaction = native ? nativeCopy(dir, round) : round ? fromSnapshot(dir, run, round) : null;
  const backupId = transaction?.backupId ?? id();
  let source = tmpdir();
  if (transaction) source = transaction.path;
  else for (const part of ['KTI-evidence-30fa94dac0', 'before', 'save', 'Release', 'global-v35']) {
    source = join(source, part);
    assert(!lstatSync(source).isSymbolicLink());
  }
  assert(lstatSync(source).isFile());
  const baseline = join(dir, 'baseline'), staged = join(dir, 'staged'), recovered = join(dir, 'recovered');
  copyFileSync(source, baseline, constants.COPYFILE_EXCL);
  const input = readFileSync(baseline);
  const original = split(input);
  if (round === 'main-1213') {
    checkStartup(baseline, 'main');
    const target = JSON.parse(original.entry.toString('utf8'));
    assert(Array.isArray(target._islands) && target._islands.some(island => Number.isInteger(island?.land)));
  }
  // Require a baseline beyond the legacy 16 Mi-character comparison limit.
  // The staged document may be much smaller after replacing the first entry.
  assert(original.bytes.toString('utf8').length > 16 * 1024 * 1024,
    'Scale drill requires more than 16 Mi UTF-16 code units');
  // External ordinary-list observation and synthetic test bindings only.
  // No inference of native mapping or permission to write a game save.
  const request = {
    context: 'offline-scale', uiSlot: 1, nativeSlot: 0, index, mappingId: 'fixture-only',
    operationId: transaction?.operation ?? run, backupId, originalSourceId: 'copy', originalSha256: hash(original.entry)
  };
  const proof = (purpose, sourceId, entry) => ({
    ...request, verified: true, occupied: true, purpose, sourceId, entrySha256: hash(entry)
  });
  const handle = backup(input, request, proof('original', 'copy', original.entry));
  const synthetic = transaction?.after.entry ?? Buffer.from(JSON.stringify({ offlineDrill: true }));
  const committed = transaction?.raw ?? gzipSync(Buffer.concat([original.prefix, synthetic, original.suffix]));
  const observed = split(committed);
  assert(observed.prefix.equals(original.prefix) && observed.suffix.equals(original.suffix));
  assert(observed.entry.equals(synthetic) && !observed.entry.equals(original.entry));
  if (!transaction) writeFileSync(staged, committed, { flag: 'wx' });
  compare(baseline, staged, [index]);
  // 独立测试进度不具备原版启动字段，仍匹配意味着活动战役在被保留的另一项内。
  if (round === 'main-1213') checkStartup(staged, 'main');
  if (round) checkSplice(original.bytes, observed.bytes, original.entry, synthetic);
  linkCommit(committed, handle, request, proof('committed', 'simulation', observed.entry));

  const expected = proof('expected-current', 'simulation', synthetic);
  const result = restore(committed, handle, request, expected);
  const restored = split(result).bytes;
  assert(restored.equals(original.bytes));
  if (round) checkSplice(observed.bytes, restored, synthetic, original.entry);
  writeFileSync(recovered, result, { flag: 'wx' });
  compare(staged, recovered, [index]);
  compare(baseline, recovered, []);
  if (round === 'main-1213') checkStartup(recovered, 'main');
  assert.throws(() => restore(committed, handle, request, expected), /offline recovery rejected/);
}

try {
  const [, , index, round] = process.argv;
  if ((index === '--private-blocks' || index === '--private-gates') && process.argv.length === 5) {
    privateBlocks(round, process.argv[4], index === '--private-gates');
  } else if (['--private-scene', '--private-trace'].includes(index) && process.argv.length === 4) {
    privateTrace(round, index === '--private-scene');
  } else if (index === '--autosave-restart' && process.argv.length === 5) {
    autosaveRestart(round, process.argv[4]);
  } else if (['--profile', '--survey', '--autosave', '--autosave-splice'].includes(index) && process.argv.length === 4) {
    profile(round, { survey: index !== '--profile',
      autosave: index === '--autosave' ? 'strict' : index === '--autosave-splice' ? 'splice' : false });
  } else if (index === '--restart-pair' && process.argv.length === 5) {
    isolated(dir => restartPair(dir, round, process.argv[4]));
    console.log('PASS paired Steam drills: distinct PIDs, same DLL, backup, receipt, progress, 9 detached windows and live baseline');
  } else if (index === '--native-copy' && process.argv.length === 4) {
    isolated((dir, run) => drill(dir, 0, run, round, true));
    console.log('PASS native disk copy: operation, progress, 10 slots, shared data, exact recovery, replay rejection and live baseline');
  } else if (index === '--campaign-tests' && process.argv.length === 3) {
    campaignTests();
  } else {
    assert(index === '0' && (process.argv.length === 3 || (process.argv.length === 4 && round)));
    isolated((dir, run) => drill(dir, Number(index), run, round));
    if (round) {
      console.log('PASS coordinator backup, five-island first save and independent process disk resume (fixture only)');
      if (round === 'main-1213') console.log('PASS embedded islands restored; sibling main profile matched before, during and after replacement');
      console.log('PASS C# backup and independent exact splice checks in both directions');
      laterProgress();
      console.log('PASS synthetic later progress preserved; stale global, stale sibling and stale shared field rejected');
    }
    console.log('PASS commit: 10 slots, only test index 0 changed, outside unchanged');
    console.log('PASS restore: decompressed bytes identical, audit clean, replay rejected, cleanup complete');
  }
} catch {
  console.error('Offline drill failed (expected 0 [snapshot], --profile/--survey/--autosave/--autosave-splice/--private-scene/--private-trace/--native-copy round-<id>, --autosave-restart/--private-blocks/--private-gates/--restart-pair round-<id> round-<id> or --campaign-tests)');
  process.exitCode = 1;
}
