// Node 24. Read completed private rounds only. Never print parser errors or child output.
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { lstatSync, readFileSync, readdirSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { gunzipSync } from 'node:zlib';
import { validateFormat, validateObject } from './recovery.mjs';

const hash = bytes => createHash('sha256').update(bytes).digest();
const hex = bytes => hash(bytes).toString('hex').toUpperCase();
const decode = bytes => new TextDecoder('utf-8', { fatal: true, ignoreBOM: true }).decode(bytes);
const present = s => typeof s === 'string' && s.trim().length > 0;
const compact = guid => guid.replaceAll('-', '');

function directory(path, ...names) {
  const stat = lstatSync(path);
  assert(stat.isDirectory() && !stat.isSymbolicLink());
  if (names.length) assert.deepEqual(readdirSync(path).sort(), names.sort());
  return path;
}

function read(path, limit = 16384) {
  const stat = lstatSync(path);
  assert(stat.isFile() && !stat.isSymbolicLink() && stat.nlink === 1 && stat.size > 0 && stat.size <= limit);
  const bytes = readFileSync(path);
  assert.equal(bytes.length, stat.size);
  return bytes;
}

function check(script, ...args) {
  return execFileSync(process.execPath, [fileURLToPath(new URL(script, import.meta.url)), ...args],
    { encoding: 'utf8', stdio: ['ignore', 'pipe', 'pipe'], windowsHide: true });
}

function split(input) {
  assert(validateFormat(input));
  const bytes = gunzipSync(input, { maxOutputLength: 64 << 20 });
  const text = decode(bytes);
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
  throw new Error();
}

// C# long seeds can differ by one beyond JavaScript's safe integer range.
function parse(bytes) {
  return JSON.parse(decode(bytes), (key, value, context) => {
    if (['ThorPlayer', 'Position', 'Lock'].includes(key)) return int32(value, context);
    if (key !== 'Seed') return value;
    assert(typeof value === 'number' && /^-?\d{1,19}$/.test(context.source));
    const seed = BigInt(context.source);
    assert.equal(BigInt.asIntN(64, seed), seed);
    return seed;
  });
}

// JSON.parse alone rounds e.g. 1.00000000000000001 to 1. Match GetInt32.
function int32(value, context) {
  assert(Number.isInteger(value) && value >= -2147483648 && value <= 2147483647 &&
    /^-?\d+$/.test(context.source));
  return value;
}

function identity(id, environment = 'private-start') {
  const { Owner, Generation, OperationId, BackupId } = id;
  const { RunId, Seed, CursedBaseline } = Owner;
  for (const guid of [RunId, Generation, OperationId, BackupId])
    assert(typeof guid === 'string' && /^[a-f0-9]{8}-(?:[a-f0-9]{4}-){3}[a-f0-9]{12}$/.test(guid) && /[1-9a-f]/.test(guid));
  assert(present(CursedBaseline) && typeof Seed === 'bigint');
  assert.deepEqual(Owner, { Mode: 'kingdomthreeislands.independent-five-island', RunId, UiSlot: 1, Seed, CursedBaseline });
  const difficulty = environment === 'private-active' ? id.Difficulty : 2;
  assert(Number.isInteger(difficulty) && difficulty >= 0 && difficulty <= 4);
  assert.deepEqual(id, { Owner, Difficulty: difficulty, Challenge: 0, EnvironmentId: environment, NativeSlot: 0,
    Generation, OperationId, BackupId });
}

function components(row, object) {
  const parts = new Map();
  for (const part of object.componentData2) {
    assert(!parts.has(part.name) && present(part.data));
    parts.set(part.name, part);
  }
  function take(name, type = name + 'Data') {
    const part = parts.get(name);
    assert(parts.delete(name) && part.type === type);
    const data = JSON.parse(part.data);
    assert(data && typeof data === 'object' && !Array.isArray(data));
    return data;
  }
  take('CRPCStamp', 'CRPCSaveData');
  const item = row.Site.Item;
  let Gems = null, HasSpawned = null, Payment = null;
  if (item === 'core.chest') {
    Gems = take('Chest').coins;
    assert.equal(Gems, 3);
  } else if (item === 'core.merchant') {
    HasSpawned = take('MerchantSpawner').hasSpawned;
    assert.equal(typeof HasSpawned, 'boolean');
  } else if (item === 'core.griffin' || item === 'core.stable') {
    const cabin = item === 'core.stable';
    const data = take(cabin ? 'Cabin' : 'SteedSpawn');
    Payment = { Price: data.price, NeedsGems: data.needsGems, Currency: cabin ? data.currencyType : data.currency };
    assert(Number.isInteger(Payment.Price) && Payment.Price >= 0 && typeof Payment.NeedsGems === 'boolean' &&
      [0, 1].includes(Payment.Currency));
    if (!cabin) take('GriffinAnimHelper');
  }
  assert.equal(parts.size, 0);
  assert.deepEqual(row, { Site: row.Site, Prefab: row.Prefab, Offset: row.Offset,
    HasSpawned, Gems, Payment, Cooldown: null, Puzzle: null });
}

function primaries(world, state, run) {
  assert.equal(world.land, 0);
  assert(Array.isArray(world.savedWithRevisions) && world.savedWithRevisions.length > 0 &&
    world.savedWithRevisions.every(n => Number.isInteger(n) && n >= 0 && n <= 2147483647));
  const links = JSON.parse(state);
  assert(Array.isArray(links) && links.length === 8 && Array.isArray(world.objects) && world.objects.length === 8);
  const objects = new Map(world.objects.map(o => [o.uniqueID, o]));
  const counts = new Map([['core.camp', 3], ['core.merchant', 1], ['core.chest', 1],
    ['core.griffin', 1], ['core.stable', 1], ['core.archer', 1]]);
  const sites = new Set();
  const f = Math.fround;
  for (const { Row: row, NativeId } of links) {
    const obj = objects.get(NativeId);
    assert(present(NativeId) && objects.delete(NativeId) && obj.mode === 0 && !obj.parentObject?.linkedObjectID);
    const { Key, Item, Anchor, Bounds: { Left, Right } } = row.Site;
    assert(counts.get(Item) > 0 && !sites.has(Key) && Key.startsWith(compact(run) + '/1/' + Item + ':'));
    sites.add(Key);
    counts.set(Item, counts.get(Item) - 1);
    assert(present(row.Prefab) && obj.prefabPath === row.Prefab);
    assert([Anchor, row.Offset, Left, Right, obj.localPosition.x].every(n => Number.isFinite(n) && Number.isFinite(f(n))));
    const x = f(f(Anchor) + f(row.Offset));
    assert(f(Left) < f(Right) && x >= f(Left) && x <= f(Right) && x === f(obj.localPosition.x));
    components(row, obj);
  }
  assert.equal(objects.size, 0);
}

const egypt = 'Prefabs/Buildings and Interactive/egypt/Quests/';
const raSite = egypt + 'RaLand/RaSiteObject', mirror = egypt + 'RaLand/MirrorOfRaObject';
const statue = egypt + 'RaLand/StatueOfRaObject', stand = egypt + 'Quest_Egypt_Reward_StaffOfRa';

function artifactEvidence(row, proof) {
  const objects = row._islands[0].objects;
  assert(proof === undefined || proof && typeof proof === 'object' && !Array.isArray(proof));
  const intact = proof !== undefined && Object.hasOwn(proof, 'RaCargo');
  if (!intact) assert(!objects.some(o => [raSite, mirror, statue].includes(o.prefabPath)));
  const claimed = proof !== undefined && Object.hasOwn(proof, 'ThorPlayer');
  if (claimed) assert([1, 2].includes(proof.ThorPlayer));
  for (const player of [1, 2]) {
    const look = row['player' + player + 'Appearance'];
    if (look === undefined && !claimed) continue;
    assert(look && typeof look === 'object' && !Array.isArray(look));
    const item = look.rulerItem;
    if (claimed) assert.equal(item, proof.ThorPlayer === player ? 1 : 0);
    else if (item !== undefined) assert(Number.isInteger(item) && item !== 1);
  }
  const states = row.itemOfPowerStatuses;
  if (states !== undefined) assert(Array.isArray(states));
  if (proof === undefined) {
    // Old v4 rounds without a pair may not hide a native claim.
    if (states?.length > 1) assert([0, 1].includes(states[1].lockState));
    return thorProgress(objects, false, true);
  }
  const { Thor, Ra, ThorPlayer, RaCargo } = proof;
  assert.deepEqual(proof, { Thor, Ra, ...(claimed ? { ThorPlayer } : {}), ...(intact ? { RaCargo } : {}) });
  assert(Thor.PrefabHash !== Ra.PrefabHash && Thor.Position !== Ra.Position);
  const matches = new Map();
  const counts = new Map();
  for (const obj of objects) {
    counts.set(obj.uniqueID, (counts.get(obj.uniqueID) ?? 0) + 1);
    if (!present(obj.prefabPath)) continue;
    const code = hex(Buffer.from(obj.prefabPath));
    if (code !== Thor.PrefabHash && code !== Ra.PrefabHash) continue;
    assert(!matches.has(code));
    matches.set(code, obj);
  }
  const parts = [[Thor, matches.get(Thor.PrefabHash), states[1].lockState],
    [Ra, matches.get(Ra.PrefabHash), states[9].lockState]];
  assert(claimed ? parts[0][2] === 2 : [0, 1].includes(parts[0][2]));
  assert([0, 1].includes(parts[1][2]));
  if (intact) {
    const { Left, Right, Statue } = RaCargo;
    assert.deepEqual(RaCargo, { Left, Right, Statue });
    assert(parts[1][1].prefabPath === raSite && !objects.some(o => o.prefabPath === stand));
    const mirrors = objects.filter(o => o.prefabPath === mirror)
      .sort((a, b) => Math.fround(a.localPosition.x) - Math.fround(b.localPosition.x));
    const statues = objects.filter(o => o.prefabPath === statue);
    assert(mirrors.length === 2 && statues.length === 1);
    parts.push([Left, mirrors[0], 0], [Right, mirrors[1], 0], [Statue, statues[0], 0]);
    assert.equal(new Set(parts.map(([, o]) => Math.fround(o.localPosition.x))).size, 5);
    assert.equal(new Set(parts.map(([, o]) => o.prefabPath)).size, 4);
  }
  for (const [site, obj, Lock] of parts) {
    assert(obj && present(obj.uniqueID) && counts.get(obj.uniqueID) === 1 && obj.mode === 0 &&
      (obj.parentObject == null || obj.parentObject.linkedObjectID === '' || obj.parentObject.linkedObjectID === null));
    const x = obj.localPosition.x;
    assert(Number.isFinite(x) && Number.isFinite(Math.fround(x)));
    const bits = Buffer.alloc(4);
    bits.writeFloatLE(x);
    assert.deepEqual(site, { PrefabHash: hex(Buffer.from(obj.prefabPath)), Position: bits.readInt32LE(), Lock });
    assert(obj.componentData2.every(c => present(c.type)));
  }
  const hammer = matches.get(Thor.PrefabHash);
  const puzzle = thorProgress(objects, claimed, !claimed);
  if (puzzle) assert(hammer.componentData2.some(c => c.type === 'ThorPuzzleSaveData'));
  return puzzle;
}

function multiIsland(row, doc, record) {
  const { Campaign, Land, Gems, Completed, Unopened } = record;
  const { Voyage } = doc;
  assert.deepEqual(doc, { Version: 2, Creation: Campaign, Voyage });
  assert.deepEqual(Voyage.Owner, Campaign.Owner);
  assert(typeof Voyage.ContentDigest === 'string' && /^[0-9A-F]{64}$/.test(Voyage.ContentDigest));
  assert(Number.isInteger(Land) && Land >= 0 && Land < 5 && row.currentLand === Land && Voyage.Current === Land + 1);
  const { Islands, ArrivalDay, Progress, Verdict } = Voyage;
  assert(Array.isArray(Islands) && Islands.length === 5 && Array.isArray(Gems) && Gems.length === 5);
  assert(Array.isArray(row._islands) && row._islands.length >= 1 && row._islands.length <= 5 && !('islands' in row));
  const visited = row.visitedIslands;
  assert(Array.isArray(visited) && visited.length >= 1 && visited.length <= 5 && visited.includes(Land));
  const route = visited[1] === 2 ? [0, 2, 1, 3, 4] : [0, 1, 2, 3, 4];
  assert.deepEqual(visited, route.slice(0, visited.length));
  assert.equal(row.furthestUnlockedLand, visited.length < 3 ? 2 : visited.length === 3 ? 3 : 4);
  assert([0, 1, 2].includes(Progress.Purchased) && visited.length >= [1, 2, 4][Progress.Purchased]);
  assert.equal(row.furthestUnlockedTech, Progress.Purchased + 1);
  assert.equal(Progress.DifficultyRules, Campaign.Owner.CursedBaseline);
  assert(visited.length === 1 && ArrivalDay === undefined ||
    Number.isFinite(ArrivalDay) && ArrivalDay >= 0 && ArrivalDay <= row.playTimeDays);
  assert.deepEqual(row.securedIslands, Islands.map(i => i.ObjectiveMet));
  assert.equal(Completed, Islands.every(i => i.ObjectiveMet));
  assert.equal(Verdict, Completed ? 2 : 1);
  for (let land = 0; land < 5; land++) {
    const island = Islands[land], world = row._islands[land];
    assert.equal(island.FirstVisit, visited.indexOf(land) + 1);
    assert.equal(island.Visited, island.FirstVisit !== 0);
    assert(typeof island.ObjectiveMet === 'boolean' && typeof island.State === 'string');
    if (!island.Visited) {
      assert(!island.ObjectiveMet && island.AwaySince === undefined && Gems[land] === null);
      if (world != null) assert.deepEqual(world, { land: 0, playTimeDays: 0, lastPlayedTimeDays: 0,
        _islandTimePlayed: 0, biome: 0, lastPlayedReign: -1, repopGrassHack: false,
        _levelEdges: { min: 0, max: 0 }, savedWithRevisions: [], objects: [] });
      continue;
    }
    assert(world.land === land && Number.isFinite(world.playTimeDays) && world.playTimeDays >= 0);
    if (land === Land) assert.equal(island.AwaySince, undefined);
    else assert(Number.isFinite(island.AwaySince) && island.AwaySince >= 0 &&
      island.AwaySince <= ArrivalDay && island.AwaySince === world.lastPlayedTimeDays);
    assert(Array.isArray(world.savedWithRevisions) && world.savedWithRevisions.length > 0 &&
      world.savedWithRevisions.every(n => Number.isInteger(n) && n >= 0 && n <= 2147483647));
    assert(Array.isArray(world.objects) && world.objects.length > 0);
    const amounts = [];
    let populated = false;
    for (const object of world.objects) {
      assert(typeof object.name === 'string' && Array.isArray(object.componentData2));
      for (const part of object.componentData2) {
        assert(typeof part.name === 'string' && typeof part.data === 'string' && typeof part.type === 'string');
        if (part.name && part.data) populated = true;
      }
      if (!object.prefabPath?.includes('GemChest')) continue;
      const chests = object.componentData2.filter(part => part.name === 'Chest');
      assert(chests.length === 1 && validateObject(chests[0].data));
      const amount = JSON.parse(chests[0].data).coins;
      assert(Number.isInteger(amount) && amount >= 0 && amount <= 2147483647);
      if (amount > 0) amounts.push(amount);
    }
    assert(populated);
    assert.deepEqual(Gems[land], amounts.sort((a, b) => a - b));
  }
  assert.deepEqual(Gems[0], Unopened ? [3] : []);
  artifactEvidence(row, record.Artifacts);
}

function firstRow(first) {
  return JSON.parse(decode(first), (key, value, context) =>
    key === 'rulerItem' || key === 'lockState' ? int32(value, context) : value);
}

function creation(bytes, id, digest, active = false, unopened = true, version = 1, record, first) {
  const global = JSON.parse(decode(bytes));
  assert(global._currentCampaign === 0 && global._currentChallenge === 0 &&
    !('currentCampaign' in global) && !('currentChallenge' in global));
  const row = version === 4 ? firstRow(first) : global.campaigns[0];
  if (version === 4) assert.deepEqual(row, global.campaigns[0]);
  assert(row.challengeId === 0 && row.difficultyLevel === id.Difficulty && row.maxIslands === 5 &&
    Number.isFinite(row.playTimeDays) && row.playTimeDays > 0);
  const text = row.customChallengeSettingsString;
  assert(text.startsWith('KTI5/2/') && text.length <= 1400000);
  const data = Buffer.from(text.slice(7), 'base64');
  assert(data.length <= 1 << 20 && data.toString('base64') === text.slice(7) && hash(data).toString('base64') === digest);
  assert(validateObject(decode(data)));
  const document = parse(data);
  if (version === 4) return multiIsland(row, document, record);
  assert(row.currentLand === 0 && row.furthestUnlockedLand === 2 && row.furthestUnlockedTech === 1);
  assert.deepEqual(row.visitedIslands, [0]);
  assert.deepEqual(row.securedIslands, Array(5).fill(false));
  const { Islands, ContentDigest } = document.Voyage;
  const state = Islands[0].State;
  assert((active ? state === '' : present(state)) && typeof ContentDigest === 'string' && /^[0-9A-F]{64}$/.test(ContentDigest));
  assert.deepEqual(document, { Version: 2, Creation: id, Voyage: { Owner: id.Owner, Current: 1,
    Islands: [1, 0, 0, 0, 0].map(FirstVisit => ({ FirstVisit, ObjectiveMet: false, State: FirstVisit ? state : '', Visited: !!FirstVisit })),
    Progress: { Purchased: 0, DifficultyRules: id.Owner.CursedBaseline }, Verdict: 1, ContentDigest } });
  assert(Array.isArray(row._islands) && row._islands.length === 1);
  if (!active) return primaries(row._islands[0], state, id.Owner.RunId);
  const world = row._islands[0];
  assert(world.land === 0 && world.savedWithRevisions.length && world.objects.length > 8);
  const parts = world.objects.flatMap(o => o.componentData2);
  const count = name => parts.filter(c => c.name === name).length;
  // Camps are counted on both live scenes. A camp need not serialize a same-named component.
  if (version < 3) assert(count('Chest') === 4 && count('MerchantSpawner') === 1);
  const boxes = world.objects.filter(o => o.prefabPath?.includes('GemChest'));
  if (!unopened && boxes.length === 0) return;
  assert.equal(boxes.length, 1);
  const chest = boxes[0].componentData2.filter(c => c.name === 'Chest');
  assert.equal(chest.length, 1);
  assert.equal(JSON.parse(chest[0].data).coins, unopened ? 3 : 0);
}

// Each receipt refers to a single immutable dispatch within one private process.
export function activeCheckpoint(receipt, round, input, load, name = 'active-receipt.json') {
  assert(receipt.length <= 16384 && validateObject(decode(receipt)));
  const record = parse(receipt), { Version, Campaign, ProgressDigest } = record;
  identity(Campaign, 'private-active');
  assert.equal(Campaign.Owner.CursedBaseline,
    ['private-peaceful', 'private-easy', 'private-normal', 'private-hard', 'private-cursed'][Campaign.Difficulty]);
  if (Version < 4) assert.equal(Campaign.Difficulty, 2);
  assert([1, 2, 3, 4].includes(Version));
  assert(/^[0-9a-f]{32}$/.test(round) && !/^0+$/.test(round));
  let filename = Version === 1 ? 'output/global-v35' : 'active-checkpoint.gz';
  const { Sequence, Unopened } = record;
  if (Version >= 3) {
    assert(Number.isInteger(Sequence) && Sequence >= 1 && Sequence <= 99999999 && typeof Unopened === 'boolean');
    const suffix = String(Sequence).padStart(8, '0');
    assert.equal(name, 'active-receipt-' + suffix + '.json');
    filename = 'active-checkpoint-' + suffix + '.gz';
  } else assert.equal(name, 'active-receipt.json');
  const saved = load(filename);
  const native = split(saved);
  const extra = Version >= 2 ? { Round: round, FirstHash: hex(native.entry) } : {};
  if (Version >= 3) Object.assign(extra, { Sequence, Unopened });
  if (Version === 4) Object.assign(extra, { Land: record.Land, Gems: record.Gems, Completed: record.Completed });
  if (Version === 4 && 'Artifacts' in record) extra.Artifacts = record.Artifacts;
  assert.deepEqual(record, { Version, Campaign, ProgressDigest, BackupHash: hex(input), NativeHash: hex(saved), ...extra });
  const before = split(input);
  assert.equal(JSON.parse(decode(before.bytes)).campaigns.length, 10);
  assert.equal(JSON.parse(decode(native.bytes)).campaigns.length, 10);
  assert(!before.entry.equals(native.entry));
  creation(Buffer.concat([before.prefix, native.entry, before.suffix]), Campaign, ProgressDigest, true, Unopened, Version, record, native.entry);
  return { ...record, native };
}

function thorEvents(log) {
  return [...log.matchAll(/Profile drill active thor (claimed=true native=true|restored=true) equipment=true(?=\s|$)/g)];
}

export function verifyLoggedCheckpoint(log, record) {
  const { Version, Sequence, Unopened } = record;
  const checkpoint = 'active checkpoint PASS' + (Version < 3 ? '' :
    ' embedded=true firstOnly=true live=false sequence=' + Sequence + ' unopened=' + (Unopened ? 'True' : 'False'));
  const completed = Version < 3 || Sequence === 1 ? 'Profile drill natural PASS' :
    'Profile drill natural subsequent PASS sequence=' + Sequence + ' readback=true writeAllowed=false';
  const published = log.indexOf(checkpoint), verified = log.indexOf(completed);
  assert(published >= 0 && published === log.lastIndexOf(checkpoint) &&
    verified > published && verified === log.lastIndexOf(completed));
  if (Version === 4) {
    const archived = [...log.matchAll(/active artifact pair archived=true sequence=(\d+)(?=\s|$)/g)];
    const evidence = archived.filter(m => m[1] === String(Sequence));
    assert.equal(evidence.length, record.Artifacts ? 1 : 0);
    if (record.Artifacts) assert(evidence[0].index < published);
    // A later pickup must not invalidate an explicitly selected older checkpoint.
    const events = thorEvents(log.slice(0, published));
    assert.equal(events.length, record.Artifacts?.ThorPlayer ? 1 : 0);
    if (events.length) {
      const event = events[0];
      assert(event.index < evidence[0].index);
      const restored = event[1].startsWith('restored');
      const solved = log.indexOf('Profile drill active thor solved=true host=true nativePayment=true');
      if (restored) {
        const restart = log.indexOf('active restart PASS playable=true');
        assert(restart >= 0 && restart < event.index && (solved < 0 || solved >= published));
      } else assert(solved >= 0 && solved < event.index);
      const first = Number(archived.find(m => m.index > event.index)[1]);
      assert(first > 0 && first <= Sequence);
      return { first, restored };
    }
  }
}

// A saved transition can skip the solved frame. Once solved, signs are immutable.
// Once claimed, the owner, both sites and locks persist even on another island.
export function verifyThorContinuity(previous, record, restored = false) {
  const original = firstRow(previous);
  const proof = record.Artifacts;
  const lock = original.itemOfPowerStatuses[1].lockState;
  assert.equal(lock === 2, restored);
  if (restored) assert(proof?.ThorPlayer);
  const { ThorPlayer, ...sites } = proof;
  const prior = !restored && ThorPlayer ? { ...sites, Thor: { ...proof.Thor, Lock: lock } } : proof;
  const before = artifactEvidence(original, prior);
  const after = artifactEvidence(firstRow(record.native.entry), proof);
  if (before) {
    assert(after && after.state >= before.state);
    if (before.state && before.pillarsData) assert.deepEqual(after.pillarsData, before.pillarsData);
  }
}

// Validate a specific receipt and compare the initial UI1 entry before launching Unity.
// Only a digest is returned, never any decoded archive or player information.
function preflight(round, name, current, artifacts = false) {
  assert(/^[a-f0-9]{32}$/.test(round) && /^active-receipt(?:-[0-9]{8})?\.json$/.test(name));
  const base = directory(join(directory(join(directory(tmpdir()), 'opencode')), 'ktc-menu-trial-1217'));
  const root = directory(join(base, 'round-' + round));
  const receipt = read(join(root, name));
  const initial = read(join(directory(join(root, 'active-backup')), 'global-v35'), 16 << 20);
  const original = split(initial);
  assert(original.entry.equals(split(read(current, 16 << 20)).entry));
  const load = file => {
    if (file === 'output/global-v35') directory(join(root, 'output'));
    return read(join(root, file), 16 << 20);
  };
  const record = activeCheckpoint(receipt, round, initial, load, name);
  if (record.Version >= 3) {
    const log = decode(read(join(root, 'trial.log'), 16 << 20));
    const claim = verifyLoggedCheckpoint(log, record);
    if (record.Artifacts && log.includes('active restart PASS playable=true')) {
      const input = read(join(directory(join(root, 'input')), 'global-v35'), 16 << 20);
      const previous = split(input).entry;
      verifyThorContinuity(previous, record, claim?.restored);
      if (record.Artifacts.RaCargo && firstRow(previous).currentLand === 0) verifyArtifactEvents(log, true);
    }
    if (claim && !claim.restored && claim.first !== record.Sequence) {
      const anchor = 'active-receipt-' + String(claim.first).padStart(8, '0') + '.json';
      const first = activeCheckpoint(read(join(root, anchor)), round, initial, load, anchor);
      assert.deepEqual(verifyLoggedCheckpoint(log, first), claim);
      assert.deepEqual(first.Campaign, record.Campaign);
      assert.deepEqual(first.Artifacts, record.Artifacts);
      verifyThorContinuity(first.native.entry, record, true);
    }
  }
  if (artifacts) assert(record.Version === 4 && record.Land === 0 && record.Artifacts);
  return hex(receipt);
}

export function verifyArtifactEvents(log, intact = false) {
  const playable = log.indexOf('active restart PASS playable=true');
  assert(playable >= 0);
  const events = [...log.slice(0, playable).matchAll(/Profile drill active (cargo [^\r\n]*|artifact (?:create |created |cache |pair restored=)[^\r\n]*)/g)];
  const end = events.pop();
  assert(end && end[1].trimEnd() === 'artifact pair restored=true paymentBlocked=true');
  const expected = ['True', 'False', ...(intact ? ['mirror', 'mirror', 'statue'] : [])];
  // Unity may recreate the five objects in any order, but each synchronous
  // resource lease must finish before the next can start.
  let i = 0;
  const next = () => events[i++][1].trimEnd();
  while (i < events.length) {
    const start = next().match(/^(artifact create hammer=(True|False)|cargo create kind=(mirror|statue)) cached=(True|False) verified=true$/);
    assert(start);
    const kind = start[2] ?? start[3];
    const index = expected.indexOf(kind);
    assert(index >= 0);
    expected.splice(index, 1);
    if (start[3]) assert.equal(next(), 'cargo result found=True path=True levelParent=True');
    assert.equal(next(), start[1].replace('create ', 'created ') + ' native=true');
    assert.equal(next(), (start[3] ? 'cargo' : 'artifact') + ' cache restored=true');
  }
  assert.equal(expected.length, 0);
}

export function thorProgress(objects, claimed = false, legacy = false) {
  const parts = objects.flatMap(o => o.componentData2 ?? []).filter(p => p.type === 'ThorPuzzleSaveData');
  if (!parts.length && legacy && !claimed) return;
  assert.equal(parts.length, 1);
  assert(validateObject(parts[0].data));
  const puzzle = JSON.parse(parts[0].data, (key, value, context) =>
    key === 'state' || key === 'CurrentSignIndex' ? int32(value, context) : value);
  const { state, pillarsData } = puzzle;
  assert(claimed ? state === 2 : [0, 1].includes(state));
  if (legacy && !claimed && pillarsData === undefined) {
    assert.deepEqual(puzzle, { state });
    return puzzle;
  }
  assert.deepEqual(puzzle, { state, pillarsData });
  assert(Array.isArray(pillarsData) && pillarsData.length > 0);
  for (const pillar of pillarsData) {
    const { CurrentSignIndex: index } = pillar;
    assert.deepEqual(pillar, { CurrentSignIndex: index });
    assert(index >= 0);
  }
  return puzzle;
}

export function verifyPlayerEvents(log, restart, ra = false, equipped = false) {
  const lines = log.split(/\r?\n/).map(line => line.split('Profile drill ')[1]).filter(Boolean);
  assert(!lines.some(line => /^(ruler selected=False|active miriam missing|controls miriam error=)/.test(line)));
  if (ra) assert.deepEqual(lines.filter(line => line.startsWith('active ra bound=')),
    ['active ra bound=true mirrors=2 statue=1 rewardHidden=true']);
  const events = ['active ice prewarm=True', 'ruler selected=True stage=ready player=1',
    equipped ? 'active thor restored=true equipment=true' :
      'active items player=1 hammer=True stage=empty staff=True stage=empty'];
  if (!restart) {
    for (const cast of [1, 2]) events.push('controls miriam player=1 pool=True torch=True',
      'active miriam requested=True attempt=', 'active miriam verified=' + cast + ' visible=true cooldown=true');
    assert.equal(lines.filter(l => l.startsWith('active miriam requested=True')).length, 2);
    assert.equal(lines.filter(l => l.startsWith('active miriam verified=')).length, 2);
  }
  let index = -1;
  for (const event of events) {
    index = lines.findIndex((line, i) => i > index && line.startsWith(event));
    assert(index >= 0, 'Missing or unordered player event ' + event);
  }
}

// A natural save can land between strikes. Verify the first run's ordered
// keyboard and renderer observations independently of checkpoint publication.
export function verifyThorCasts(log) {
  const events = [...log.matchAll(/Profile drill active thor ((?:claimed=|restored=|test stop=|cast )[^\r\n]*)/g)];
  let i = 0;
  const next = () => events[i++]?.[1].trimEnd();
  assert.equal(next(), 'claimed=true native=true equipment=true');
  assert.equal(next(), 'cast begin=true');
  for (const n of [1, 2]) {
    let key = next();
    while (/^cast waiting=true item=-?\d+\.\d{2} host=-?\d+\.\d{2} animation=(?:True|False) strike=(?:True|False)$/.test(key)) key = next();
    assert.equal(key, 'cast key=E number=' + n);
    const strike = next()?.match(/^cast verified=([12]) visible=true cooldown=(\d{1,2}\.\d{2}) elapsed=(\d{1,2}\.\d{2})$/);
    assert(strike && Number(strike[1]) === n);
    // Require a sample within the first second of the native cooldown.
    // Both clocks round to hundredths, so allow one hundredth of combined rounding.
    const remaining = Math.round(Number(strike[2]) * 100);
    const elapsed = Math.round(Number(strike[3]) * 100);
    assert(remaining >= 1900 && remaining <= 2000 && elapsed <= 1500 && remaining + elapsed >= 1999);
  }
  assert.equal(next(), 'cast PASS keys=2 lightning=2 naturalCooldown=true');
  assert.equal(i, events.length);
}

export function claimedSequence(log) {
  verifyThorCasts(log);
  const turn = log.indexOf('active thor test pillar=true paid=true changed=true');
  const statue = log.indexOf('active thor test statue=true paid=true solved=true');
  const claim = log.indexOf('active thor claimed=true native=true equipment=true');
  assert(turn >= 0 && turn < statue && statue < claim);
  const archive = [...log.matchAll(/Profile drill active artifact pair archived=true sequence=([1-9]\d{0,7})(?=\s|$)/g)]
    .find(event => claim < event.index);
  assert(archive);
  return archive[1];
}

// Publication numbers follow native writes, including deferred saves. Never
// skip a missing or corrupt first receipt merely because a later file exists.
export function firstPublished(log) {
  const lines = log.split(/\r?\n/).map(line => line.split('Profile drill ')[1]?.trimEnd()).filter(Boolean);
  let deferred = 0;
  for (const line of lines) {
    if (/^checkpoint deferred pending travel, ending(?:, cargo)? or equipment$/.test(line)) {
      deferred++;
      continue;
    }
    if (line.startsWith('active checkpoint PASS')) {
      const match = line.match(/^active checkpoint PASS embedded=true firstOnly=true live=false sequence=([1-9]\d{0,7}) unopened=(?:True|False)$/);
      assert(match && Number(match[1]) === deferred + 1);
      return match[1];
    }
    assert(!/^(?:natural (?:subsequent )?PASS|checkpoint deferred|failed )/.test(line));
  }
  assert.fail('Missing published checkpoint');
}

function artifactPreflight(round, build, live, thor) {
  assert(/^[a-f0-9]{32}$/.test(round) && /^[A-F0-9]{64}$/.test(build));
  const base = directory(join(directory(join(directory(tmpdir()), 'opencode')), 'ktc-menu-trial-1217'));
  const root = directory(join(base, 'round-' + round));
  assert.equal(decode(read(join(root, 'build.txt'))), build);
  const log = decode(read(join(root, 'trial.log'), 16 << 20));
  assert(!/Profile drill failed|natural rejected|Exception|\[Error/.test(log));
  const seq = thor ? claimedSequence(log) : firstPublished(log);
  const file = 'active-receipt-' + seq.padStart(8, '0') + '.json';
  const digest = preflight(round, file, live, true);
  const receipt = read(join(root, file));
  assert.equal(hex(receipt), digest);
  const record = parse(receipt);
  if (thor) assert.equal(record.Artifacts.ThorPlayer, 1);
  verifyPlayerEvents(log, false, !!record.Artifacts.RaCargo);
  return seq;
}

function artifactPair(start, restart, build, live, sequence) {
  assert(start !== restart && /^[A-F0-9]{64}$/.test(build));
  const thor = process.argv[2] === '--thor-pair';
  if (thor) assert(/^[1-9][0-9]{0,7}$/.test(sequence));
  const base = directory(join(directory(join(directory(tmpdir()), 'opencode')), 'ktc-menu-trial-1217'));
  const inspect = (round, index) => {
    assert(/^[a-f0-9]{32}$/.test(round));
    const root = directory(join(base, 'round-' + round));
    const readAt = (...parts) => read(join(parts.slice(0, -1).reduce((p, d) => directory(join(p, d)), root),
      parts.at(-1)), 16 << 20);
    assert.equal(decode(readAt('build.txt')), build);
    const log = decode(readAt('trial.log'));
    assert(!/Profile drill failed|natural rejected|Exception|\[Error/.test(log));
    const number = (index ?? firstPublished(log)).padStart(8, '0');
    const name = 'active-receipt-' + number + '.json';
    const digest = preflight(round, name, live, true);
    const before = split(readAt('before', 'saves', 'Release', 'global-v35'));
    const input = split(readAt('input', 'global-v35'));
    assert(before.prefix.equals(input.prefix) && before.suffix.equals(input.suffix));
    const receipt = readAt(name);
    assert.equal(hex(receipt), digest);
    const record = parse(receipt);
    const native = split(readAt('active-checkpoint-' + number + '.gz'));
    assert.equal(hex(native.entry), record.FirstHash);
    const puzzle = thorProgress(JSON.parse(decode(native.entry))._islands[0].objects, !!record.Artifacts.ThorPlayer);
    return { log, readAt, input, before, digest, record, puzzle };
  };
  const a = inspect(start, sequence), b = inspect(restart);
  assert(a.log.includes('entry five confirmed=true backup=true') &&
    a.log.includes('active artifact pair observed=true paymentBlocked=true'));
  assert(a.input.bytes.equals(a.before.bytes));
  assert.equal(decode(b.readAt('active-resume.txt')), start + ' ' + a.digest);
  assert.equal(hex(b.input.entry), a.record.FirstHash);
  assert.deepEqual(a.record.Campaign, b.record.Campaign);
  assert.deepEqual(a.record.Artifacts, b.record.Artifacts);
  assert.deepEqual(a.puzzle, b.puzzle);
  assert(b.log.includes('active restored identity=true generated=false'));
  verifyArtifactEvents(b.log, !!b.record.Artifacts.RaCargo);
  const ra = process.argv[2] === '--ra-pair' || (thor && !!a.record.Artifacts.RaCargo);
  if (thor) {
    assert.equal(a.record.Artifacts.ThorPlayer, 1);
    assert.equal(claimedSequence(a.log), sequence);
    console.log('PASS native paid pillar, solved statue, hammer pickup, two visible strikes with native cooldown and equipped restart');
  }
  if (ra || thor || process.argv[2] === '--playable-pair') {
    if (ra) assert(a.record.Artifacts.RaCargo && b.record.Artifacts.RaCargo);
    verifyPlayerEvents(a.log, false, ra);
    verifyPlayerEvents(b.log, true, ra, thor);
    console.log('PASS two visible Miriam casts, cooldowns, both equipment hosts and restored rider');
    if (ra) console.log('PASS intact Ra site, two mirrors, one statue, hidden reward and native cargo restore');
  }
}

let phase = 'arguments';
function activePair(start, restart, sameBuild) {
  assert(process.argv.length === 5 && start !== restart);
  const base = directory(join(directory(join(directory(tmpdir()), 'opencode')), 'ktc-menu-trial-1217'));
  const file = (dir, ...path) => join(path.reduce((d, part) => directory(join(d, part)), dir), 'global-v35');
  const audit = (left, right, changedIndices) => assert.deepEqual(JSON.parse(check('../global-audit/audit.mjs', left, right)),
    { campaignsLengths: [10, 10], changedIndices, outsideChanged: false });
  function inspect(round, resume, events) {
    assert(/^round-[a-f0-9]{32}$/.test(round) && !/^round-0+$/.test(round));
    const dir = directory(join(base, round));
    const log = decode(read(join(directory(join(directory(join(dir, 'after')), 'logs')), 'LogOutput.log'), 16 << 20));
    assert(!/Profile drill failed|natural rejected|Exception|\[Error/.test(log));
    let previous = -1;
    for (const event of events) {
      const pos = log.indexOf(event);
      // StableRestore is sampled again on the final tick of the observation window.
      assert(pos > previous && (['window=StableRestore', 'active checkpoint PASS'].includes(event) || pos === log.lastIndexOf(event)));
      previous = pos;
    }
    assert(log.includes('Campaign HUD drawn population=True map=True split=False cjk=True'));
    assert((resume ? /active playable PASS player=true local=True camps=\d+ merchants=\d+ chests=\d+ isolated=true/ :
      /active playable PASS player=true local=True camps=3 merchants=1 chests=\d+ isolated=true/).test(log));
    if (sameBuild) {
      assert(/active winter forests=[1-9]\d* items=[1-9]\d* boarResource=True/.test(log));
      const events = decode(read(join(dir, 'events.txt'), 1 << 20));
      assert(events.includes('deployed ' + hex(read(join(dir, 'candidate.dll'), 16 << 20))));
      assert(events.includes('nonlog diff rows: 0') && events.includes('auditRound verified'));
    }
    if (resume) {
      const playable = log.indexOf('active restart PASS playable=true');
      assert(playable > 0);
      const restore = log.slice(0, playable);
      assert(!/event=(generated|loaded-new|pop-failed)/.test(restore));
      const samples = restore.split('\n').filter(line => line.includes('window=StableRestore'));
      assert(samples.length > 0 && samples.every(line =>
        line.includes('event=tick generating=False popping=False saving=False bound=True window=StableRestore terrain=True rechecked=True')));
      assert.equal(new Set(samples.map(line => line.match(/revision=(\d+)/)[1])).size, 1);
    }
    const before = file(dir, 'before', 'saves', 'Release'), input = file(dir, 'input');
    audit(before, file(dir, 'after', 'saves', 'Release'), []);
    audit(before, input, resume ? [0] : []);
    return { dir, log, before: split(read(before, 16 << 20)), input: read(input, 16 << 20) };
  }
  phase = 'creation';
  assert(/^round-[a-f0-9]{32}$/.test(start));
  const continued = readdirSync(directory(join(base, start))).includes('active-resume.txt');
  const a = inspect(start, continued, continued ? ['active restored identity=true generated=false',
    'active restart PASS', 'active checkpoint PASS'] :
    ['active layout=True stage=matched', 'active chests assigned=True',
    'active chests visible=True', 'active playable PASS', 'active checkpoint PASS']);
  phase = 'restart';
  const b = inspect(restart, true, ['event=pop-ok', 'event=loaded-save', 'window=StableRestore',
    'active restored identity=true generated=false', 'active restart PASS playable=true']);
  if (sameBuild) {
    for (const path of [['candidate.dll'], ['before', 'plugins', 'KingdomCampaignHud.dll']])
      assert(read(join(a.dir, ...path), 16 << 20).equals(read(join(b.dir, ...path), 16 << 20)));
  }
  phase = 'receipt';
  const selector = decode(read(join(b.dir, 'active-resume.txt')));
  const selected = readdirSync(a.dir).filter(name => /^active-receipt(?:-\d{8})?\.json$/.test(name))
    .filter(name => {
      try { return selector === start.slice(6) + ' ' + hex(read(join(a.dir, name))); }
      catch { return false; } // unrelated incomplete or damaged receipt
    });
  assert.equal(selected.length, 1);
  const receipt = read(join(a.dir, selected[0]));
  const backup = read(file(a.dir, 'active-backup'), 16 << 20);
  if (continued) assert(split(backup).entry.equals(a.before.entry));
  else assert(backup.equals(a.input));
  const record = activeCheckpoint(receipt, start.slice(6), backup, name =>
      read(name === 'output/global-v35' ? file(a.dir, 'output') : join(a.dir, name), 16 << 20), selected[0]);
  const { Campaign, ProgressDigest, native, Unopened, Version } = record;
  verifyLoggedCheckpoint(a.log, record);
  if (record.Artifacts?.ThorPlayer) {
    const events = thorEvents(b.log);
    assert.equal(events.length, 1);
    assert(events[0][1].startsWith('restored') && events[0].index > b.log.indexOf('active restart PASS playable=true'));
  }
  if (record.Artifacts && record.Land === 0) {
    const restored = b.log.indexOf('active artifact pair restored=true paymentBlocked=true');
    assert(restored >= 0 && restored < b.log.indexOf('active restart PASS playable=true'));
    if (record.Artifacts.RaCargo) verifyArtifactEvents(b.log, true);
  }
  if (Version === 4 && record.Land > 0)
    assert(b.log.includes('active restart PASS playable=true island=' + (record.Land + 1) + ' gemsVerified=true isolated=true'));
  else assert(b.log.includes('active restart PASS playable=true chest=' +
    (Unopened === false ? '0 unopened=false' : '3 unopened=true') + ' isolated=true'));
  phase = 'splice';
  const applied = split(b.input);
  assert(a.before.entry.equals(b.before.entry) && applied.entry.equals(native.entry));
  assert(Buffer.concat([b.before.prefix, native.entry, b.before.suffix]).equals(applied.bytes));
  assert(Buffer.concat([applied.prefix, b.before.entry, applied.suffix]).equals(b.before.bytes));
  phase = 'world';
  creation(applied.bytes, Campaign, ProgressDigest, true, Unopened, Version, record, applied.entry);
}

function main(round) {
  assert(process.argv.length === 3 && /^round-[a-f0-9]{32}$/.test(round) && !/^round-0+$/.test(round));
  const base = directory(join(directory(tmpdir()), 'opencode'));
  const folder = directory(join(directory(join(base, 'ktc-menu-trial-1217')), round));
  const root = directory(join(folder, 'creation'), 'archive', 'identity', 'receipt.json', 'result');
  const global = dir => join(directory(dir, 'global-v35'), 'global-v35');
  const input = global(join(folder, 'input')), result = global(join(root, 'result'));
  const original = read(input, 16 << 20), packed = read(result, 16 << 20);
  const receipt = parse(read(join(root, 'receipt.json')));
  const { Campaign: id, Digest } = receipt;
  identity(id);
  assert.deepEqual(receipt, { Version: 1, Campaign: id, Digest, Before: hex(original), After: hex(packed) });
  const sidecar = directory(join(root, 'identity'), 'five-island-ui1.json');
  assert.deepEqual(parse(read(join(sidecar, 'five-island-ui1.json'))), { Version: 1, Campaign: id });
  const key = compact(id.BackupId);
  const archive = directory(join(directory(join(root, 'archive'), key), key), 'files', 'manifest');
  read(join(archive, 'manifest'), 1 << 20);
  assert(read(global(join(archive, 'files')), 16 << 20).equals(original));
  const before = split(original), after = split(packed);
  assert(!before.entry.equals(after.entry) && before.prefix.equals(after.prefix) && before.suffix.equals(after.suffix));
  for (const [a, b] of [[before, after], [after, before]])
    assert(Buffer.concat([a.prefix, b.entry, a.suffix]).equals(b.bytes));
  assert.deepEqual(JSON.parse(check('../global-audit/audit.mjs', input, result)),
    { campaignsLengths: [10, 10], changedIndices: [0], outsideChanged: false });
  creation(after.bytes, id, Digest);
  const logs = directory(join(directory(join(folder, 'after')), 'logs'));
  const log = decode(read(join(logs, 'LogOutput.log'), 16 << 20));
  let last = -1;
  for (const message of ['Profile drill panel binding PASS labels=10 native=0 writeAllowed=false',
    'Profile drill creation PASS backup=true native=1 firstOnly=true primaries=8 resume=true replay=false live=false',
    'Profile drill menu back']) {
    const pos = log.indexOf(message);
    assert(pos > last && pos === log.lastIndexOf(message));
    last = pos;
  }
  assert.equal(log.split('Profile drill creation ').length, 2);
  check('./scale.mjs', '--private-trace', round);
  assert(read(input, 16 << 20).equals(original) && read(result, 16 << 20).equals(packed));
}

if (import.meta.main) try {
  if (['--artifact-pair', '--playable-pair', '--ra-pair', '--thor-pair'].includes(process.argv[2])) {
    phase = 'artifact pair';
    assert.equal(process.argv.length, process.argv[2] === '--thor-pair' ? 8 : 7);
    artifactPair(...process.argv.slice(3));
    console.log('PASS same-build first island, native pair, cleanup, restart and second checkpoint');
  } else if (['--thor-preflight', '--first-artifact-preflight'].includes(process.argv[2])) {
    phase = 'artifact preflight';
    assert.equal(process.argv.length, 6);
    console.log(artifactPreflight(...process.argv.slice(3), process.argv[2] === '--thor-preflight'));
  } else if (['--preflight', '--artifact-preflight'].includes(process.argv[2])) {
    phase = 'preflight';
    assert.equal(process.argv.length, 6);
    console.log(preflight(...process.argv.slice(3), process.argv[2] === '--artifact-preflight'));
  } else if (['--active', '--same-build'].includes(process.argv[2])) {
    activePair(process.argv[3], process.argv[4], process.argv[2] === '--same-build');
    console.log('PASS private playable campaign, natural save, restart, HUD, gem chest state and both slot audits');
  } else {
    main(process.argv[2]);
    console.log('PASS private creation, backup and identity, first-only splice and reverse, 8 bound primaries and 3 gems');
  }
} catch {
  console.error('Private creation audit failed (' + phase + ')');
  process.exitCode = 1;
}
