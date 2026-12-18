import assert from 'node:assert/strict';
import { verifyPlayerEvents, verifyThorCasts, claimedSequence, firstPublished } from './creation.mjs';

const playerEvents = ['active ice prewarm=True', 'ruler selected=True stage=ready player=1',
  'active items player=1 hammer=True stage=empty staff=True stage=empty',
  ...[1, 2].flatMap(n => ['controls miriam player=1 pool=True torch=True',
    'active miriam requested=True attempt=' + n, 'active miriam verified=' + n + ' visible=true cooldown=true'])];
const playerLog = list => list.map(s => 'Profile drill ' + s).join('\n');
verifyPlayerEvents(playerLog(playerEvents), false);
verifyPlayerEvents(playerLog(playerEvents.slice(0, 3)), true);
const bound = 'active ra bound=true mirrors=2 statue=1 rewardHidden=true';
for (const restarting of [false, true]) {
  const trace = restarting ? playerEvents.slice(0, 3) : playerEvents;
  verifyPlayerEvents(playerLog([...trace, bound]), restarting, true);
  for (const extra of [[], [bound, bound], [bound.replace('mirrors=2', 'mirrors=1')],
    [bound.replace('statue=1', 'statue=0')], [bound.replace('rewardHidden=true', 'rewardHidden=false')]])
    assert.throws(() => verifyPlayerEvents(playerLog([...trace, ...extra]), restarting, true));
  assert.throws(() => verifyPlayerEvents(playerLog([...trace.slice(0, -1), bound]), restarting, true));
}
for (const i of playerEvents.keys())
  assert.throws(() => verifyPlayerEvents(playerLog(playerEvents.filter((_, j) => i !== j)), false));
for (const invalid of ['visible=false', 'cooldown=false', 'stage=host', 'ruler selected=False'])
  assert.throws(() => verifyPlayerEvents(playerLog(playerEvents).replace(
    { 'visible=false': 'visible=true', 'cooldown=false': 'cooldown=true', 'stage=host': 'stage=empty',
      'ruler selected=False': 'ruler selected=True' }[invalid], invalid), false));
import { createHash, randomUUID } from 'node:crypto';
import { gzipSync } from 'node:zlib';
import { activeCheckpoint, verifyLoggedCheckpoint, verifyArtifactEvents, thorProgress, verifyThorContinuity } from './creation.mjs';

const bytes = o => Buffer.from(JSON.stringify(o));
const hash = (data, format = 'hex') => createHash('sha256').update(data).digest(format);
const hex = data => hash(data).toUpperCase();
const Round = randomUUID().replaceAll('-', '');
const Owner = { Mode: 'kingdomthreeislands.independent-five-island', RunId: randomUUID(), UiSlot: 1,
  Seed: 43, CursedBaseline: 'private-normal' };
const Campaign = { Owner, Difficulty: 2, Challenge: 0, EnvironmentId: 'private-active', NativeSlot: 0,
  Generation: randomUUID(), OperationId: randomUUID(), BackupId: randomUUID() };
const progress = bytes({ Version: 2, Creation: Campaign, Voyage: { Owner, Current: 1,
  Islands: [1, 0, 0, 0, 0].map(FirstVisit => ({ FirstVisit, ObjectiveMet: false, State: '', Visited: !!FirstVisit })),
  Progress: { Purchased: 0, DifficultyRules: Owner.CursedBaseline }, Verdict: 1, ContentDigest: 'A'.repeat(64) } });
const objects = Array.from({ length: 9 }, (_, i) => ({ prefabPath: i ? 'other' : 'GemChest',
  componentData2: [{ name: i < 4 ? 'Chest' : i === 4 ? 'MerchantSpawner' : 'other', data: '{"coins":3}' }] }));
const row = { challengeId: 0, difficultyLevel: 2, currentLand: 0, maxIslands: 5,
  furthestUnlockedLand: 2, furthestUnlockedTech: 1, playTimeDays: 1, visitedIslands: [0],
  securedIslands: Array(5).fill(false), customChallengeSettingsString: 'KTI5/2/' + progress.toString('base64'),
  _islands: [{ land: 0, savedWithRevisions: [35], objects }] };
const pack = first => gzipSync(bytes({ _currentCampaign: 0, _currentChallenge: 0,
  campaigns: [first, ...Array.from({ length: 9 }, (_, i) => ({ id: i + 1 }))] }));
const input = pack({ original: true }), frozen = pack(row), later = pack({ ...row, playTimeDays: 7 });
const old = { Version: 1, Campaign, ProgressDigest: hash(progress, 'base64'),
  BackupHash: hex(input), NativeHash: hex(frozen) };
const current = { ...old, Version: 2, Round, FirstHash: hex(bytes(row)) };
let files = { 'output/global-v35': frozen, 'active-checkpoint.gz': frozen };
const check = (record, round = Round, original = input) =>
  activeCheckpoint(bytes(record), round, original, name => files[name]);
assert(check(old).native.entry.equals(bytes(row)));
files['output/global-v35'] = later;
assert.throws(() => check(old));
assert(check(current).native.entry.equals(bytes(row)));
delete files['output/global-v35'];
assert(check(current).native.entry.equals(bytes(row)));
for (const bad of [{ Version: 3 }, { FirstHash: hex(input) }, { NativeHash: hex(later) },
  { Round: undefined }, { Round: '0'.repeat(32) }, { BackupHash: hex(frozen) }, { extra: true },
  { Campaign: { ...Campaign, Generation: randomUUID() } }, { Campaign: { ...Campaign, NativeSlot: 1 } },
  { Campaign: { ...Campaign, Owner: { ...Owner, Seed: 44 } } }, { ProgressDigest: hash(later, 'base64') }])
  assert.throws(() => check({ ...current, ...bad }));
assert.throws(() => check(current, '1'.repeat(32)));
files = { 'output/global-v35': frozen };
assert.throws(() => check(current));
files['active-checkpoint.gz'] = later;
assert.throws(() => check(current));
console.log('PASS synthetic active receipts v1/v2, frozen restart, 15 rejection cases');

function checkpoint(sequence, first, unopened) {
  const suffix = String(sequence).padStart(8, '0');
  const path = 'active-checkpoint-' + suffix + '.gz';
  const name = 'active-receipt-' + suffix + '.json';
  const saved = pack(first);
  files[path] = saved;
  const record = { ...current, Version: 3, Sequence: sequence, Unopened: unopened,
    FirstHash: hex(bytes(first)), NativeHash: hex(saved) };
  const load = (patch = {}, select = name) =>
    activeCheckpoint(bytes({ ...record, ...patch }), Round, input, file => files[file], select);
  return { load, path, name };
}
const one = checkpoint(1, row, true);
const opened = structuredClone(row);
opened._islands[0].objects[0].componentData2[0].data = '{"coins":0}';
const two = checkpoint(2, opened, false);
const consumed = structuredClone(opened);
consumed._islands[0].objects[0] = { prefabPath: 'spent', componentData2: [] };
const three = checkpoint(3, consumed, false);
assert.equal(one.load().Unopened, true);
assert.equal(two.load().Unopened, false);
assert.equal(three.load().Unopened, false);
assert.throws(() => two.load({ Unopened: true }));
assert.throws(() => one.load({ Unopened: false }));
assert.throws(() => two.load({}, one.name));
assert.throws(() => two.load({ Sequence: 1 }, one.name));
assert.throws(() => two.load({ Sequence: 0 }));
assert.throws(() => two.load({ Unopened: null }));
assert.throws(() => two.load({ Round: '0'.repeat(32) }));
files[three.path] = files[three.path].subarray(0, 26);
assert.throws(() => three.load());
assert(one.load().native.entry.equals(bytes(row)));
assert(two.load().native.entry.equals(bytes(opened)));
console.log('PASS synthetic v3 independently selected checkpoints, opened and consumed, damaged latest isolated');

// In-memory v4 fixtures model both direct and returning voyages. Alter the
// embedded data before recomputing all hashes so rejection tests exercise semantics.
function multi(visit, Land, Gems, Completed = false, edit = () => {}) {
  const Islands = Gems.map((_, land) => ({
    FirstVisit: visit.indexOf(land) + 1, ObjectiveMet: Completed, State: '', Visited: visit.includes(land),
    ...(land !== Land && visit.includes(land) ? { AwaySince: 2 } : {})
  }));
  const Voyage = { Owner, Current: Land + 1, Islands,
    Progress: { Purchased: visit.length >= 4 ? 2 : visit.length >= 2 ? 1 : 0, DifficultyRules: Owner.CursedBaseline },
    Verdict: Completed ? 2 : 1, ...(visit.length > 1 ? { ArrivalDay: 3 } : {}), ContentDigest: 'A'.repeat(64) };
  const first = { ...row, currentLand: Land, playTimeDays: 4, visitedIslands: visit.slice(),
    furthestUnlockedLand: visit.length < 3 ? 2 : visit.length === 3 ? 3 : 4,
    furthestUnlockedTech: Voyage.Progress.Purchased + 1, securedIslands: Islands.map(i => i.ObjectiveMet),
    _islands: Gems.map((amounts, land) => amounts == null ? null : {
      land, playTimeDays: 1, lastPlayedTimeDays: 2, savedWithRevisions: [35],
      objects: [...amounts, 0].map(coins => ({ name: 'box', prefabPath: 'GemChest',
        componentData2: [{ name: 'Chest', type: 'ChestData', data: JSON.stringify({ coins }) }] }))
    }) };
  edit(first, Voyage);
  const marker = bytes({ Version: 2, Creation: Campaign, Voyage });
  first.customChallengeSettingsString = 'KTI5/2/' + marker.toString('base64');
  const archived = checkpoint(17, first, Gems[0].length > 0);
  return (patch = {}) => archived.load({ Version: 4, ProgressDigest: hash(marker, 'base64'), Land,
    Completed, Gems, ...patch });
}
const gap = [[], null, [1, 2, 2], null, null];
assert.equal(multi([0], 0, [[3], null, null, null, null])().Sequence, 17);
const abroad = multi([0, 2], 2, gap);
assert.deepEqual(abroad().Gems, gap);
const issued = 'Profile drill active checkpoint PASS embedded=true firstOnly=true live=false sequence=17 unopened=False\n';
const readback = 'Profile drill natural subsequent PASS sequence=17 readback=true writeAllowed=false\n';
verifyLoggedCheckpoint(issued + readback, abroad());
for (const log of [issued, readback + issued, issued + issued + readback, issued + readback.replace('=17', '=16')])
  assert.throws(() => verifyLoggedCheckpoint(log, abroad()));
for (const bad of [{ Land: 0 }, { Land: undefined }, { Completed: true }, { Completed: undefined },
  { Gems: undefined }, { Gems: [[], [], [1, 2, 2], null, null] }, { Gems: [[], null, [2, 1, 2], null, null] },
  { Gems: [[3], null, [1, 2, 2], null, null] }, { Gems: [[], null, [1, 2], null, null] },
  { Version: 3 }, { Unopened: true }, { Sequence: 18 }]) assert.throws(() => abroad(bad));
assert.equal(multi([0, 2], 0, gap)().Land, 0);
const empty = { land: 0, playTimeDays: 0, lastPlayedTimeDays: 0, _islandTimePlayed: 0, biome: 0,
  lastPlayedReign: -1, repopGrassHack: false, _levelEdges: { min: 0, max: 0 }, savedWithRevisions: [], objects: [] };
assert.equal(multi([0, 2], 2, gap, false, r => { r._islands[1] = empty; })().Land, 2);
for (const edit of [
  r => { r._islands[0] = null; },
  r => { r._islands[0].savedWithRevisions = []; },
  r => { r._islands[0].lastPlayedTimeDays = 4; },
  r => { r._islands[1] = { ...empty, biome: 1 }; },
  r => { r._islands[2].objects[0].componentData2[0].data = '{"coins":2,"coins":1}'; },
  r => { r._islands[2].objects[0].componentData2.push(r._islands[2].objects[0].componentData2[0]); },
  r => { r._islands[0].objects[0].componentData2[0].data = '{"coins":-1}'; },
  r => { r.visitedIslands.reverse(); },
  r => { r.securedIslands[0] = true; },
  r => { r.furthestUnlockedLand = 4; },
  r => { r.furthestUnlockedTech = 3; },
  (_, v) => { v.Islands[2].FirstVisit = 3; },
  (_, v) => { delete v.ArrivalDay; },
  (_, v) => { v.Verdict = 2; }
]) assert.throws(() => multi([0, 2], 2, gap, false, edit)());
const all = [[], [], [], [], []];
assert.equal(multi([0, 2, 1, 3, 4], 4, all, true)().Completed, true);
assert.equal(multi([0, 1, 2, 3, 4], 3, all)().Completed, false);
assert.throws(() => multi([0, 1, 2, 3, 4], 4, all, true, (_, v) => { v.Verdict = 1; })());
assert.throws(() => multi([0, 1, 2, 3, 4], 4, all, true, (r, v) => {
  r.securedIslands[1] = v.Islands[1].ObjectiveMet = false;
})());
console.log('PASS synthetic v4 first, gap, return, both five-island routes, completion and 32 rejection cases');
function site(path, x, Lock) {
  const position = Buffer.alloc(4);
  position.writeFloatLE(x);
  return { PrefabHash: hex(Buffer.from(path)), Position: position.readInt32LE(), Lock };
}
const Artifacts = { Thor: site('hammer', -14.75, 0), Ra: site('staff', 18.125, 1) };
function pair(edit = () => {}, remote = false, proof = Artifacts) {
  return multi(remote ? [0, 2] : [0], remote ? 2 : 0, remote ? gap : [[], null, null, null, null], false, r => {
    r.itemOfPowerStatuses = Array.from({ length: 13 }, (_, i) => ({ lockState: i === 9 ? 1 : 0 }));
    const hammer = { name: 'hammer', mode: 0, uniqueID: 'a', prefabPath: 'hammer', localPosition: { x: -14.75 },
      componentData2: [{ name: 'ThorPuzzleController', type: 'ThorPuzzleSaveData', data: '{"state":0}' }] };
    const staff = { name: 'staff', mode: 0, uniqueID: 'b', prefabPath: 'staff', localPosition: { x: 18.125 },
      parentObject: { linkedObjectID: '' }, componentData2: [] };
    const objects = r._islands[0].objects;
    objects.push(hammer, staff);
    edit(hammer, staff, objects, r.itemOfPowerStatuses, r, proof);
  })({ Artifacts: proof });
}
assert.deepEqual(pair().Artifacts, Artifacts);
assert.deepEqual(pair(undefined, true).Artifacts, Artifacts);
const archivedPair = 'Profile drill active artifact pair archived=true sequence=17\n';
verifyLoggedCheckpoint(archivedPair + issued + readback, pair());
assert.throws(() => verifyLoggedCheckpoint(archivedPair + issued + readback, { ...pair(), Artifacts: undefined }));
assert.throws(() => verifyLoggedCheckpoint(archivedPair + archivedPair + issued + readback, pair()));
assert.throws(() => verifyLoggedCheckpoint(issued + readback, pair()));
assert.throws(() => verifyLoggedCheckpoint(archivedPair.replace('=17', '=170') + issued + readback, pair()));
for (const change of [
  (h, s, objects) => { objects.pop(); },
  (h, s, objects) => { objects.push(structuredClone(h)); },
  (h, s) => { s.uniqueID = h.uniqueID; },
  (h, s) => { s.localPosition.x += 0.01; },
  (h, s) => { s.parentObject.linkedObjectID = 'foreign'; },
  h => { h.componentData2[0].data = '{"state":2}'; },
  h => { h.componentData2[0].data = '{"state":2,"state":1}'; },
  h => { h.mode = 1; },
  h => { h.prefabPath = 'different'; },
  (h, s, o, states) => { states[1].lockState = 2; },
  (h, s, o, states) => { states[9].lockState = 2; }
]) assert.throws(() => pair(change));
console.log('PASS v4 optional artifact pair, first island and away, 15 invalid receipt or log cases refused');
const egypt = 'Prefabs/Buildings and Interactive/egypt/Quests/';
const raSite = egypt + 'RaLand/RaSiteObject', mirror = egypt + 'RaLand/MirrorOfRaObject';
const statue = egypt + 'RaLand/StatueOfRaObject', stand = egypt + 'Quest_Egypt_Reward_StaffOfRa';
function intact(edit = () => {}, remote = false, player = 0) {
  const proof = { Thor: site('hammer', -14.75, player ? 2 : 0), Ra: site(raSite, 18.125, 1),
    ...(player ? { ThorPlayer: player } : {}), RaCargo: {
      Left: site(mirror, -31, 0), Right: site(mirror, -21, 0), Statue: site(statue, 8, 0) } };
  return pair((hammer, altar, objects, states, r) => {
    altar.prefabPath = raSite;
    if (player) {
      hammer.componentData2[0].data = '{"state":2,"pillarsData":[{"CurrentSignIndex":0}]}';
      states[1].lockState = 2;
      r.player1Appearance = { rulerItem: player === 1 ? 1 : 0 };
      r.player2Appearance = { rulerItem: player === 2 ? 1 : 0 };
    }
    const ground = (uniqueID, prefabPath, x) => ({ name: 'cargo', mode: 0, uniqueID, prefabPath,
      localPosition: { x }, parentObject: { linkedObjectID: null }, componentData2: [] });
    const left = ground('left', mirror, -31), right = ground('right', mirror, -21), idol = ground('idol', statue, 8);
    objects.push(right, idol, left); // Unity object order need not match ascending x.
    edit({ altar, left, right, idol, objects, proof, cargo: proof.RaCargo });
  }, remote, proof);
}
const ground = intact();
assert.deepEqual(ground.Artifacts, intact(undefined, true).Artifacts);
const heldHammer = intact(undefined, false, 2);
verifyThorContinuity(ground.native.entry, heldHammer);
verifyThorContinuity(heldHammer.native.entry, intact(undefined, true, 2), true);
const invalidCargo = [
  ({ proof }) => { delete proof.RaCargo; },
  ({ proof }) => { proof.RaCargo = null; },
  ({ cargo }) => { delete cargo.Statue; },
  ({ cargo }) => { cargo.Other = cargo.Left; },
  ({ cargo }) => { cargo.Left.other = true; },
  ({ cargo }) => { cargo.Right.Lock = 1; },
  ({ cargo }) => { cargo.Statue.Lock = 1; },
  ({ cargo }) => { cargo.Left.Position++; },
  ({ cargo }) => { [cargo.Left, cargo.Right] = [cargo.Right, cargo.Left]; },
  ({ cargo }) => { cargo.Right.PrefabHash = cargo.Statue.PrefabHash; },
  ({ cargo, right }) => { right.localPosition.x = -31; cargo.Right = site(mirror, -31, 0); },
  ({ cargo, idol }) => { idol.localPosition.x = -14.75; cargo.Statue = site(statue, -14.75, 0); },
  ({ cargo, idol }) => { idol.localPosition.x = 18.125; cargo.Statue = site(statue, 18.125, 0); },
  ({ cargo, idol }) => { idol.localPosition.x = 1e90; cargo.Statue = site(statue, 1e90, 0); },
  ({ proof, altar }) => { altar.prefabPath = 'unrelated'; proof.Ra = site('unrelated', 18.125, 1); },
  ({ objects, altar }) => { objects.push({ ...altar, uniqueID: 'other', prefabPath: stand }); },
  ({ objects, left }) => { objects.push({ ...left, uniqueID: 'extra' }); },
  ({ objects, idol }) => { objects.push({ ...idol, uniqueID: 'extra' }); },
  ({ objects }) => { objects.pop(); },
  ({ objects }) => { objects.splice(-2, 1); },
  ({ idol }) => { idol.prefabPath = mirror; },
  ({ left, right }) => { left.uniqueID = right.uniqueID; },
  ({ idol }) => { idol.uniqueID = 'a'; },
  ({ left, objects }) => { objects[0].uniqueID = left.uniqueID; },
  ({ right }) => { right.uniqueID = ' '; },
  ({ left }) => { left.parentObject.linkedObjectID = 'p'; },
  ({ right }) => { right.parentObject = {}; },
  ({ idol }) => { idol.mode = 1; },
  ({ left }) => { left.localPosition.x += 0.01; }
];
for (const change of invalidCargo) assert.throws(() => intact(change));
for (const path of [raSite, mirror, statue]) {
  assert.throws(() => pair((h, s, objects) => objects.push({ ...s, prefabPath: path, uniqueID: 'rogue' })));
  assert.throws(() => multi([0], 0, [[], null, null, null, null], false,
    r => { r._islands[0].objects[0].prefabPath = path; })());
}
assert.throws(() => verifyThorContinuity(ground.native.entry, intact(({ left, cargo }) => {
  left.localPosition.x = -30;
  cargo.Left = site(mirror, -30, 0);
})));
console.log('PASS v4 intact Ra site, both mirrors, statue, Thor owner, away and ' + invalidCargo.length + ' invalid cargo cases');
const restored = hammer => ['create hammer=' + hammer + ' cached=False verified=true',
  'created hammer=' + hammer + ' native=true', 'cache restored=true'];
const events = (a, b) => [...a, ...b, 'pair restored=true paymentBlocked=true']
  .map(s => 'Profile drill active artifact ' + s + '\n').join('') + 'active restart PASS playable=true';
const thor = restored('True'), ra = restored('False');
verifyArtifactEvents(events(thor, ra));
verifyArtifactEvents(events(ra, thor).replaceAll('cached=False', 'cached=True'));
for (const bad of [events(thor, thor), events(thor.slice(0, 2), ra), events(thor, ra.toReversed()),
  events([...thor, ...thor], ra), events(thor, ra).replace('paymentBlocked=true', 'paymentBlocked=false'),
  events(thor, ra).replace('active restart PASS playable=true', '')])
  assert.throws(() => verifyArtifactEvents(bad));
console.log('PASS artifact restart events, both orders and 6 invalid sequences refused');
const cargoBatch = kind => ['create kind=' + kind + ' cached=False verified=true',
  'result found=True path=True levelParent=True', 'created kind=' + kind + ' native=true',
  'cache restored=true'].map(s => 'Profile drill active cargo ' + s + '\n').join('');
const glass = cargoBatch('mirror'), figure = cargoBatch('statue');
const cargoLog = glass + events(thor, ra).replace('Profile drill active artifact create hammer=False',
  figure + glass + 'Profile drill active artifact create hammer=False');
verifyArtifactEvents(cargoLog, true);
verifyArtifactEvents(cargoLog.replaceAll('cached=False', 'cached=True'), true);
verifyArtifactEvents(cargoLog + '\n' + glass, true);
assert.throws(() => verifyArtifactEvents(cargoLog));
const brokenCargoLogs = [events(thor, ra), cargoLog.replace(figure, glass), cargoLog.replace(glass, ''),
  cargoLog.replace(figure, ''), glass + cargoLog, cargoLog.replace('found=True', 'found=False'),
  cargoLog.replace('path=True', 'path=False'), cargoLog.replace('levelParent=True', 'levelParent=False'),
  cargoLog.replace('cached=False verified=true', 'cached=True verified=false'),
  cargoLog.replace('created kind=mirror', 'created kind=statue'),
  cargoLog.replace('cargo cache restored=true', 'cargo cache restored=false'),
  cargoLog.replace('cargo cache restored=true', 'cargo created kind=mirror native=true'),
  cargoLog.replace(figure, '').replace('active restart PASS playable=true', figure + 'active restart PASS playable=true')];
for (const bad of brokenCargoLogs) assert.throws(() => verifyArtifactEvents(bad, true));
console.log('PASS Ra cargo restart, verified cache reuse and ' + brokenCargoLogs.length + ' invalid sequences');
const signs = (state, ...values) => [{ componentData2: [{ type: 'ThorPuzzleSaveData',
  data: JSON.stringify({ state, pillarsData: values.map(CurrentSignIndex => ({ CurrentSignIndex })) }) }] }];
assert.notDeepEqual(thorProgress(signs(0, 1, 0)), thorProgress(signs(0, 0, 1)));
assert.notDeepEqual(thorProgress(signs(0, 1)), thorProgress(signs(1, 1)));
for (const bad of [[], signs(0), signs(2, 1), signs(0, -1), signs(0, 0.5), signs(0, 2147483648),
  [...signs(0, 1), ...signs(1, 2)]]) assert.throws(() => thorProgress(bad));
console.log('PASS ordered Thor pillar restart comparison and 7 invalid puzzle records refused');

function claimed(player = 1, edit = () => {}, remote = false) {
  const proof = structuredClone(Artifacts);
  proof.Thor.Lock = 2;
  proof.ThorPlayer = player;
  return pair((hammer, staff, objects, states, r) => {
    const component = hammer.componentData2[0];
    component.data = signs(2, 1, 0, 1)[0].componentData2[0].data;
    states[1].lockState = 2;
    r.player1Appearance = { rulerItem: player === 1 ? 1 : 0 };
    r.player2Appearance = { rulerItem: player === 2 ? 1 : 0 };
    edit({ hammer, staff, component, objects, states, r, proof });
  }, remote, proof);
}
for (const player of [1, 2]) {
  const home = claimed(player), away = claimed(player, undefined, true);
  assert.equal(home.Artifacts.ThorPlayer, player);
  assert.equal(away.Land, 2);
  verifyThorContinuity(home.native.entry, away, true);
  verifyThorContinuity(away.native.entry, home, true);
}
assert(pair(h => { h.componentData2 = []; }));
assert(pair((h, s, o, states, r) => { r.player2Appearance = { rulerItem: 9 }; }));
assert(pair(h => { h.componentData2[0].data = signs(1, 1, 0)[0].componentData2[0].data; }));
const badClaims = [
  ...[0, 3, -1, 1.5, true, '1', null, undefined, 2, JSON.rawJSON('1.0')].map(id =>
    ({ proof }) => { proof.ThorPlayer = id; }),
  ({ proof }) => { proof.other = 1; },
  ({ proof }) => { proof.Thor.Lock = 1; },
  ({ proof, states }) => { proof.Thor.Lock = states[1].lockState = 1; },
  ({ proof, states }) => { proof.Ra.Lock = states[9].lockState = 2; },
  ({ states }) => { states[1].lockState = 0; },
  ({ states }) => { states[1].lockState = JSON.rawJSON('2.0000000000000001'); },
  ({ states }) => { states[9].lockState = 0; },
  ({ r }) => { delete r.player2Appearance; },
  ({ r }) => { delete r.player1Appearance.rulerItem; },
  ({ r }) => { r.player1Appearance.rulerItem = 0; },
  ({ r }) => { r.player1Appearance.rulerItem = JSON.rawJSON('1e0'); },
  ({ r }) => { r.player2Appearance.rulerItem = 1; },
  ({ r }) => { r.player2Appearance.rulerItem = 9; },
  ({ hammer }) => { hammer.componentData2 = []; },
  ({ hammer, staff }) => { staff.componentData2 = hammer.componentData2.splice(0); },
  ({ hammer, objects }) => { objects[0].componentData2.push(hammer.componentData2.pop()); },
  ({ objects, component }) => { objects[0].componentData2.push(component); },
  ({ hammer, component }) => { hammer.componentData2.push(component); },
  ...['{"state":2}', '{"state":2,"pillarsData":[]}', '{"state":2,"pillarsData":null}',
    '{"state":2,"pillarsData":[{"CurrentSignIndex":0.0}]}',
    '{"state":2,"pillarsData":[{"CurrentSignIndex":0,"CurrentSignIndex":1}]}',
    '{"state":2,"pillarsData":[{"CurrentSignIndex":0,"extra":0}]}',
    '{"state":2,"state":2,"pillarsData":[{"CurrentSignIndex":0}]}',
    ...[signs(0, 1), signs(1, 1), signs(3, 1), signs(2, -1), signs(2, 2147483648)]
      .map(o => o[0].componentData2[0].data)].map(data => ({ component }) => { component.data = data; })
];
for (const change of badClaims) assert.throws(() => claimed(1, change));
for (const change of [
  h => { h.componentData2[0].data = signs(2, 1)[0].componentData2[0].data; },
  (h, s, o, states) => { states[1].lockState = 2; },
  (h, s, o, states, r) => { r.player1Appearance = { rulerItem: 1 }; },
  (h, s, o, states, r) => { r.player2Appearance = { rulerItem: 1 }; }
]) {
  assert.throws(() => pair(change));
  assert.throws(() => pair(change, false, null));
  assert.throws(() => multi([0], 0, [[], null, null, null, null], false, r => {
    r.itemOfPowerStatuses = [{}, { lockState: 0 }];
    const h = { name: 'hammer', componentData2: [{ name: 'puzzle', type: 'ThorPuzzleSaveData', data: '{"state":1}' }] };
    r._islands[0].objects.push(h);
    change(h, null, null, r.itemOfPowerStatuses, r);
  })());
}
const taken = claimed();
for (const bad of [pair(), claimed(2), ...[[1, 1, 0], [1, 0], [1, 0, 0]].map(indices =>
  claimed(1, ({ component }) => { component.data = signs(2, ...indices)[0].componentData2[0].data; }))])
  assert.throws(() => verifyThorContinuity(taken.native.entry, bad, true));
assert.throws(() => verifyThorContinuity(taken.native.entry, taken, false));
const changedLock = pair((h, s, o, states, r, proof) => { proof.Thor.Lock = states[1].lockState = 1; },
  false, structuredClone(Artifacts));
assert.throws(() => verifyThorContinuity(pair().native.entry, changedLock));
const solved = pair(h => { h.componentData2[0].data = signs(1, 1, 0, 1)[0].componentData2[0].data; });
verifyThorContinuity(pair().native.entry, solved);
verifyThorContinuity(pair().native.entry, taken);
verifyThorContinuity(solved.native.entry, taken);
assert.throws(() => verifyThorContinuity(solved.native.entry, taken, true));
assert.throws(() => verifyThorContinuity(solved.native.entry, pair()));
assert.throws(() => verifyThorContinuity(solved.native.entry,
  claimed(1, ({ component }) => { component.data = signs(2, 1, 1, 0)[0].componentData2[0].data; })));
console.log('PASS v4 both Thor recipients, away, legacy, ' + badClaims.length + ' invalid claims, missing proof and rollback');
const payment = 'Profile drill active thor solved=true host=true nativePayment=true\n';
const received = 'Profile drill active thor claimed=true native=true equipment=true\n';
const pickup = payment + received;
const equipment = 'Profile drill active thor restored=true equipment=true\n';
const restart = 'Profile drill active restart PASS playable=true chest=0 unopened=false isolated=true\n';
const publication = archivedPair + issued + readback;
assert.deepEqual(verifyLoggedCheckpoint(pickup + publication, taken), { first: 17, restored: false });
assert.deepEqual(verifyLoggedCheckpoint(pickup + archivedPair.replace('=17', '=9') + publication, taken),
  { first: 9, restored: false });
assert.deepEqual(verifyLoggedCheckpoint(restart + equipment + publication, taken), { first: 17, restored: true });
verifyLoggedCheckpoint(publication + pickup, pair());
assert.throws(() => verifyLoggedCheckpoint(pickup + publication, pair()));
for (const log of [publication, publication + pickup, pickup + pickup + publication, equipment + publication,
  received + publication, received + payment + publication, restart + payment + equipment + publication,
  equipment + restart + publication, restart + equipment + pickup + publication, archivedPair + pickup + issued + readback,
  pickup.replace('native=true', 'native=false') + publication])
  assert.throws(() => verifyLoggedCheckpoint(log, taken));
console.log('PASS v4 native Thor pickup, restored equipment, explicit older selection and invalid event order');
const strikes = [received.trimEnd(), ...[
  'begin=true', 'key=E number=1', 'verified=1 visible=true cooldown=19.93 elapsed=0.09',
  'key=E number=2', 'verified=2 visible=true cooldown=19.98 elapsed=0.03',
  'PASS keys=2 lightning=2 naturalCooldown=true'
].map(s => 'Profile drill active thor cast ' + s)];
const castLog = strikes.join('\n');
const delay = 'Profile drill checkpoint deferred pending travel, ending, cargo or equipment\r\n';
const logged = n => 'Profile drill active checkpoint PASS embedded=true firstOnly=true live=false sequence=' +
  n + ' unopened=True\r\n';
assert.equal(firstPublished(logged(1) + logged(2)), '1');
assert.equal(firstPublished(delay + logged(2)), '2');
assert.equal(firstPublished(delay.replace(', cargo', '') + delay + logged(3)), '3');
for (const bad of [delay, logged(2), delay + logged(1), delay + logged(3), logged('01'), logged('0'),
  logged(1).replace('live=false','live=true'), 'Profile drill natural PASS\n' + logged(1),
  delay.replace('equipment', 'unknown') + logged(1)]) assert.throws(() => firstPublished(bad));
console.log('PASS deferred native writes, first publication and 9 invalid sequences');
const turnLog = 'Profile drill active thor test pillar=true paid=true changed=true\n';
const statueLog = 'Profile drill active thor test statue=true paid=true solved=true\n';
const paymentLog = turnLog + statueLog;
const afterClaim = castLog + '\n' + archivedPair;
assert.equal(claimedSequence(paymentLog + afterClaim), '17');
assert.equal(claimedSequence(archivedPair.replace('=17', '=1') + paymentLog + afterClaim +
  archivedPair.replace('=17', '=18')), '17');
assert.equal(claimedSequence(paymentLog + strikes.toSpliced(4, 0, publication).join('\n')), '17');
for (const invalid of [paymentLog + archivedPair + castLog, statueLog + turnLog + afterClaim,
  statueLog + afterClaim, turnLog + afterClaim, afterClaim + paymentLog, paymentLog + castLog,
  paymentLog + afterClaim.replace('=17', '=0'), paymentLog + afterClaim.replace('=17', '=123456789')])
  assert.throws(() => claimedSequence(invalid));
console.log('PASS first post-claim checkpoint selection across saves, wrong order and malformed sequences');
verifyThorCasts(castLog);
const waiting = 'Profile drill active thor cast waiting=true item=0.00 host=-0.15 animation=True strike=False';
verifyThorCasts([...strikes.slice(0, 4), publication, waiting, ...strikes.slice(4)]
  .map(line => '[Info   :KingdomThreeIslands] ' + line).join('\r\n'));
verifyThorCasts(castLog.replace('19.93 elapsed=0.09', '20.00 elapsed=0.00'));
verifyThorCasts(castLog.replace('19.93 elapsed=0.09', '19.93 elapsed=0.06'));
const invalidCasts = [
  ...strikes.flatMap((line, index) => [strikes.toSpliced(index, 1).join('\n'),
    strikes.toSpliced(index, 0, line).join('\n')]),
  ...strikes.slice(1).map((line, i) => strikes.toSpliced(i, 2, line, strikes[i]).join('\n')),
  equipment + castLog, castLog + '\nProfile drill active thor cast stop=readiness-timeout',
  'Profile drill active thor test stop=session\n' + castLog,
  strikes.toSpliced(2, 0, waiting + ' stop=readiness-timeout').join('\n'),
  castLog.replace('key=E', 'key=Q'), castLog.replace('number=2', 'number=1'),
  castLog.replace('visible=true', 'visible=false'), castLog.replace('verified=2', 'verified=1'),
  ...['0.00', '1.00', '19.89', '20.01', 'NaN'].map(v => castLog.replace('19.93', v)),
  castLog.replace('19.98', '2.00'), castLog.replace('elapsed=0.03', 'elapsed=-0.03'),
  castLog.replace('elapsed=0.03', 'elapsed=15.01'), castLog.replace('19.93 elapsed=0.09', '18.00 elapsed=2.00'),
  castLog.replace('naturalCooldown=true', 'naturalCooldown=false')
];
for (const log of invalidCasts) assert.throws(() => verifyThorCasts(log), assert.AssertionError);
console.log('PASS two post-claim E strikes, visible effects, native 20s cooldown and ' + invalidCasts.length + ' invalid cast traces refused');
for (const [index, name] of ['peaceful', 'easy', 'normal', 'hard', 'cursed'].entries()) {
  Campaign.Difficulty = row.difficultyLevel = index;
  Owner.CursedBaseline = 'private-' + name;
  const selected = () => multi([0], 0, [[3], null, null, null, null])({ Campaign });
  assert.equal(selected().Campaign.Difficulty, index);
  row.difficultyLevel = (index + 1) % 5;
  assert.throws(selected);
  row.difficultyLevel = index;
  Owner.CursedBaseline = 'private-unrelated';
  assert.throws(selected);
}
console.log('PASS v4 five difficulty baselines, 10 mismatched native and campaign settings refused');
