// Release defaults check: a feature that shipped ON in the previous release must still be ON in master's defaults, or the next
// release built from master silently drops it (v0.2.11/v0.2.12 shipped ten ts3fixes switches and three ini keys through hand-made
// release files while master stayed off). Compares the previous release's shipped ts3native.ini and ts3fixes.package (its
// tuning XML is stored uncompressed) with master's defaults: native/ts3native/ts3native.ini, the tuning XML in
// tools/setup/build-fixes.ts and the [Tunable] defaults in mods/ts3fixes/src/Instantiator.cs.
// A key is ON in the release when its ini value is a non-zero number or its tuning value is True. It FAILs when master's value is
// not the released one (ini "Section.Key", tuning "kName") unless docs/data/release-default-exceptions.json lists the key with a reason.
//   node tools/release-defaults-check.ts --prev-ini <shipped ts3native.ini> --prev-pkg <shipped ts3fixes.package>
//   node tools/release-defaults-check.ts --self-check
// Runs in the publish-public.ts release dry run (--prev-ini/--prev-pkg of the previous release's zip and package).
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { parseArgs } from 'node:util';

// mutant: ["allow-list ignored on the ini","master.ini[k] !== v && !allow.has(k)","master.ini[k] !== v"]
// mutant: ["switched-off tuning passes","if (x !== 'True') bad.push","if (false) bad.push"]
// mutant: ["pinned tuning missing in the package passes","filter(([k, v]) => tuning[k] !== v)","filter(([k, v]) => tuning[k] !== undefined && tuning[k] !== v)"]
// mutant: ["pinned tuning never checked","{ kCloudedSaveComplete: 'True', kCloudedNoEmptyLot: 'True', kCloudedSaveRefuseShort: 'False' }","{}"]
// mutant: ["pinned ini key passes","ini[k] !== undefined && ini[k] !== v","false"]
// mutant: ["test-only key passes","TEST_ONLY.filter(k => iniOn(ini[k] ?? '0'))","TEST_ONLY.filter(() => false)"]
const ROOT = resolve(import.meta.dirname, '..');

export function parseIni(text: string): Record<string, string> {
  const o: Record<string, string> = {};
  let s = '';
  for (const raw of text.split(/\r?\n/)) {
    const l = raw.trim(); let m;
    if ((m = l.match(/^\[(\w+)\]/))) s = m[1];
    else if ((m = l.match(/^(\w+)\s*=\s*([^;#]*)/))) o[`${s}.${m[1]}`] = m[2].trim();
  }
  return o;
}
// <kName value="True" /> in a tuning XML (build-fixes.ts template or the xml bytes inside a .package)
export function parseTuning(text: string): Record<string, string> {
  const o: Record<string, string> = {};
  for (const m of text.matchAll(/<(k\w+) value="([^"]*)"/g)) o[m[1]] = m[2];
  return o;
}
// [Tunable] public static bool kName = true;  (bool tunables only)
export function parseDefaults(cs: string): Record<string, string> {
  const o: Record<string, string> = {};
  for (const m of cs.matchAll(/\[Tunable\]\s+public static bool (k\w+)\s*=\s*(true|false)\s*;/g)) o[m[1]] = m[2] === 'true' ? 'True' : 'False';
  return o;
}
const iniOn = (v: string) => /^-?\d+(\.\d+)?$/.test(v) && Number(v) !== 0;

// released = shipped ini + tuning; master = ini + tuning xml + Instantiator defaults. Returns one line per dropped key.
export function compare(rel: { ini: Record<string, string>; tuning: Record<string, string> },
  master: { ini: Record<string, string>; tuning: Record<string, string>; defaults: Record<string, string> }, allow: Set<string>): string[] {
  const bad: string[] = [];
  for (const [k, v] of Object.entries(rel.ini)) if (iniOn(v) && master.ini[k] !== v && !allow.has(k)) bad.push(`ini ${k}: released ${v}, master ${master.ini[k] ?? '(missing)'}`);
  for (const [k, v] of Object.entries(rel.tuning)) {
    if (v !== 'True' || allow.has(k)) continue;
    const x = master.tuning[k] ?? master.defaults[k]; // the XML entry wins over the Instantiator.cs default
    if (x !== 'True') bad.push(`tuning ${k}: released True, master ${master.tuning[k] !== undefined ? 'build-fixes.ts' : 'Instantiator.cs'} ${x ?? '(missing)'}`);
  }
  return bad;
}
export function loadAllow(file: string): Set<string> {
  const j = JSON.parse(readFileSync(file, 'utf8')) as { exceptions: { key: string; reason: string }[] };
  for (const e of j.exceptions) if (!e.key || !e.reason?.trim()) throw new Error(`${file}: every exception needs key and reason`);
  return new Set(j.exceptions.map(e => e.key));
}
// Instantiator.cs bool defaults that differ from the shipped tuning XML (behaviour must not change when the tuning is missing)
export function codeDrift(tuning: Record<string, string>, defaults: Record<string, string>): string[] {
  return Object.entries(defaults).filter(([k, v]) => (tuning[k] === 'True' || tuning[k] === 'False') && tuning[k] !== v)
    .map(([k, v]) => `${k}: Instantiator.cs ${v}, build-fixes.ts tuning ${tuning[k]}`);
}
// returns the failure lines (empty = ok)
// test-only ini keys (harness rewind queues set them): never on in a shipped or master default ini (docs/270 §40)
export const TEST_ONLY = ['Rewind.Park', 'Rewind.Offline', 'Rewind.PoolPark'];
export const testOnlyOn = (ini: Record<string, string>, where: string) => TEST_ONLY.filter(k => iniOn(ini[k] ?? '0')).map(k => `ini ${k}=${ini[k]} in ${where}: test-only key, must be 0 in a player ini`);
// safety keys pinned to one value in any player ini (missing = the code default, which is the pinned value). build.yml's release
// job checks the same key. [UnseenThrottle] NeedViewers: [UnseenAnim] / [UnseenTable] read the household table through it; 0 = a
// missing table would count as "no household near" (docs/205 §2.3e)
export const PINNED: Record<string, string> = { 'UnseenThrottle.NeedViewers': '1' };
export const pinnedOff = (ini: Record<string, string>, where: string) => Object.entries(PINNED)
  .filter(([k, v]) => ini[k] !== undefined && ini[k] !== v).map(([k, v]) => `ini ${k}=${ini[k]} in ${where}: pinned to ${v}`);
// The BUILT package and the release ini: with clouding on, kCloudedSaveComplete and kCloudedNoEmptyLot (either one pages lots in)
// must be True, else born lots can go empty into a save;
// kCloudedSaveRefuseShort on (test builds) leaves the player unable to save while a lot misses objects. Missing in the package = fail.
// With clouding off the switches are never read (CloudedSaveAll.ScOn asks cloudedborn first) and no lot is out, so any value is fine.
// Clouding counts as on unless the package says kCloudedBorn=False and the ini has no [Clouded] Born other than 0 (missing key = on).
// Born=1 in the ini also needs kCloudedBorn=True: without it the package neither fills born lots nor completes a save.
// mutant: ["save switch ignored", ".filter(([k, v]) => tuning[k] !== v)", ".filter(() => false)"]
// mutant: ["missing clouding switch counts as off", "tuning.kCloudedBorn === 'False') return", "tuning.kCloudedBorn !== 'True') return"]
// mutant: ["clouding in the ini not seen", "(ini['Clouded.Born'] ?? '0') !== '0'", "false"]
// mutant: ["package switch not asked with clouding in the ini", "...(native ? { kCloudedBorn: 'True' } : {})", "...{}"]
// mutant: ["save switch demanded with clouding off", "if (!native && tuning.kCloudedBorn === 'False') return [];", ""]
export const PINNED_TUNING: Record<string, string> = { kCloudedSaveComplete: 'True', kCloudedNoEmptyLot: 'True', kCloudedSaveRefuseShort: 'False' };
export function pinnedTuningOff(tuning: Record<string, string>, ini: Record<string, string>, where: string): string[] {
  const native = (ini['Clouded.Born'] ?? '0') !== '0';
  if (!native && tuning.kCloudedBorn === 'False') return [];
  return Object.entries({ ...PINNED_TUNING, ...(native ? { kCloudedBorn: 'True' } : {}) }).filter(([k, v]) => tuning[k] !== v)
    .map(([k, v]) => `tuning ${k}=${tuning[k] ?? '(missing)'} in ${where}: ${v === 'True' ? 'must be True while clouding is on' : `pinned to ${v}`}`);
}
export function check(prevIni: string, prevPkg: string, root = ROOT): string[] {
  const rd = (f: string) => readFileSync(f).toString('latin1');
  const rel = { ini: parseIni(rd(prevIni)), tuning: parseTuning(rd(prevPkg)) };
  if (!Object.keys(rel.tuning).length) throw new Error(`${prevPkg}: no <kName value=...> tuning found (is it a ts3fixes.package?)`);
  const master = { ini: parseIni(rd(join(root, 'native/ts3native/ts3native.ini'))), tuning: parseTuning(rd(join(root, 'tools/setup/build-fixes.ts'))),
    defaults: parseDefaults(rd(join(root, 'mods/ts3fixes/src/Instantiator.cs'))) };
  return [...testOnlyOn(rel.ini, prevIni), ...testOnlyOn(master.ini, 'native/ts3native/ts3native.ini'),
    ...pinnedOff(master.ini, 'native/ts3native/ts3native.ini'), ...compare(rel, master, loadAllow(join(root, 'docs/data/release-default-exceptions.json')))];
}

function selfCheck() {
  // real lines from the repo
  assert.deepEqual(parseIni('[LotPool]\r\n; c\r\nTrim=1\r\nSettleSec=15 ; s\r\n[AutShadow]\r\nRaces=4\r\n'), { 'LotPool.Trim': '1', 'LotPool.SettleSec': '15', 'AutShadow.Races': '4' });
  assert.deepEqual(parseIni('Enabled=1\n[A]\nEnabled=0'), { '.Enabled': '1', 'A.Enabled': '0' });
  assert.deepEqual(parseTuning('    <kBookHand value="True" />\n    <kSnapshotCap value="0" />\n<base>'), { kBookHand: 'True', kSnapshotCap: '0' });
  assert.deepEqual(parseTuning('x\0<kWatchdogAsync value="False" />'), { kWatchdogAsync: 'False' });
  assert.deepEqual(parseDefaults('        [Tunable] public static bool kErrorTrapSims = false;       // opt-in\n        [Tunable] public static bool kBookHand = true;\n        [Tunable] public static int kSnapshotCap = 0;'), { kErrorTrapSims: 'False', kBookHand: 'True' });
  assert.deepEqual(parseDefaults('public static bool kPlain = true;'), {}, 'not a [Tunable]');
  const rel = { ini: { 'LotPool.Trim': '1', 'LotPool.SettleSec': '15', 'X.Off': '0', 'X.Mode': 'replay' }, tuning: { kBookHand: 'True', kOffHere: 'False', kSnapshotCap: '7' } };
  const same = { ini: { ...rel.ini }, tuning: { ...rel.tuning }, defaults: { kBookHand: 'True' } };
  assert.deepEqual(compare(rel, same, new Set()), [], 'identical = ok');
  // master may turn on more than the release
  assert.deepEqual(compare(rel, { ...same, ini: { ...rel.ini, 'X.Off': '1' }, tuning: { ...rel.tuning, kOffHere: 'True' } }, new Set()), []);
  const bad = compare(rel, { ini: { 'LotPool.Trim': '0', 'LotPool.SettleSec': '60' }, tuning: { kBookHand: 'False' }, defaults: { kBookHand: 'False' } }, new Set());
  assert.equal(bad.length, 3, bad.join('\n'));
  assert.ok(bad.some(b => b.includes('LotPool.Trim: released 1, master 0')) && bad.some(b => b.includes('SettleSec: released 15, master 60')));
  assert.ok(compare(rel, { ...same, tuning: {}, defaults: { kBookHand: 'False' } }, new Set()).some(b => b.includes('Instantiator.cs False')));
  assert.ok(compare(rel, { ini: {}, tuning: same.tuning, defaults: {} }, new Set()).some(b => b.includes('(missing)')), 'key missing in master fails');
  assert.deepEqual(compare(rel, { ini: { ...rel.ini, 'LotPool.Trim': '0' }, tuning: same.tuning, defaults: same.defaults }, new Set(['LotPool.Trim'])), [], 'allow-list');
  assert.throws(() => parseTuning('') && check('/nonexistent', '/nonexistent'));
  // the repo itself: its own allow-list parses
  loadAllow(join(ROOT, 'docs/data/release-default-exceptions.json'));
  assert.deepEqual(testOnlyOn(parseIni('[Rewind]\r\nPark=0\r\nOffline=0\r\nPoolPark=0\r\n'), 'x'), [], 'test-only keys off: ok');
  assert.deepEqual(testOnlyOn(parseIni('[Rewind]\nPoolPark=1\n'), 'rel.ini'), ['ini Rewind.PoolPark=1 in rel.ini: test-only key, must be 0 in a player ini']);
  assert.deepEqual(testOnlyOn(parseIni(readFileSync(join(ROOT, 'native/ts3native/ts3native.ini'), 'latin1')), 'master'), [], 'master default ini has every test-only key at 0');
  assert.deepEqual(pinnedOff(parseIni('[UnseenThrottle]\nNeedViewers=0 ; x\n'), 'x'), ['ini UnseenThrottle.NeedViewers=0 in x: pinned to 1']);
  assert.deepEqual(pinnedOff(parseIni('[UnseenThrottle]\nEvery=4\n'), 'x'), [], 'missing = code default 1');
  assert.deepEqual(pinnedOff(parseIni(readFileSync(join(ROOT, 'native/ts3native/ts3native.ini'), 'latin1')), 'master'), [], 'master default ini keeps every pinned key');
  const R = '<kCloudedNoEmptyLot value="True" /><kCloudedSaveRefuseShort value="False" />';
  const pin = (born: string, complete: string, native = '0') => pinnedTuningOff(parseTuning(`x\0<kCloudedBorn value="${born}" /><kCloudedSaveComplete value="${complete}" />${R}`), parseIni(`[Clouded]\nBorn=${native}\n`), 'p');
  assert.deepEqual(pin('False', 'False'), [], 'clouding off: the save switch may be off');
  assert.deepEqual(pin('False', 'True'), [], 'clouding off, save switch on');
  assert.deepEqual(pin('True', 'True'), [], 'clouding on with the save switch');
  assert.deepEqual(pin('True', 'False'), ['tuning kCloudedSaveComplete=False in p: must be True while clouding is on']);
  assert.deepEqual(pin('True', 'True', '1'), [], 'clouding on in package and ini');
  assert.equal(pin('True', 'False', '1').length, 1, 'clouding on in package and ini, save switch off');
  assert.equal(pin('False', 'True', '1').length, 1, 'ini alone on: the package must follow');
  assert.equal(pin('False', 'False', '1').length, 2, 'ini alone on, both missing');
  assert.deepEqual(pinnedTuningOff(parseTuning('<kCloudedSaveComplete value="True" /><kCloudedNoEmptyLot value="False" /><kCloudedSaveRefuseShort value="False" />'), {}, 'p'), ['tuning kCloudedNoEmptyLot=False in p: must be True while clouding is on']);
  assert.equal(pinnedTuningOff({}, {}, 'p').length, 3, 'keys missing in the built package fail');
  assert.equal(pinnedTuningOff({ kCloudedBorn: 'False' }, {}, 'p').length, 0, 'clouding off, save switch not in the package: nothing reads it');
  assert.deepEqual(pinnedTuningOff(parseTuning('<kCloudedSaveComplete value="False" />\n<kCloudedNoEmptyLot value="True" />\n<kCloudedSaveRefuseShort value="True" />'), {}, 'p'), ['tuning kCloudedSaveComplete=False in p: must be True while clouding is on', 'tuning kCloudedSaveRefuseShort=True in p: pinned to False']);
  assert.deepEqual(codeDrift({ kA: 'True', kB: 'False', kC: '7' }, { kA: 'True', kB: 'True', kD: 'False' }), ['kB: Instantiator.cs True, build-fixes.ts tuning False']);
  // the repo itself: every Instantiator.cs bool default equals the shipped tuning value
  const rd = (f: string) => readFileSync(join(ROOT, f), 'utf8');
  const drift = codeDrift(parseTuning(rd('tools/setup/build-fixes.ts')), parseDefaults(rd('mods/ts3fixes/src/Instantiator.cs')));
  assert.deepEqual(drift, [], `code defaults differ from the shipped tuning:\n${drift.join('\n')}`);
  console.log('self-check ok');
}

if (import.meta.main) {
  const { values: a } = parseArgs({ options: { 'prev-ini': { type: 'string' }, 'prev-pkg': { type: 'string' }, 'self-check': { type: 'boolean' } } });
  if (a['self-check']) selfCheck();
  else if (a['prev-ini'] && a['prev-pkg']) {
    const bad = check(a['prev-ini'], a['prev-pkg']);
    if (bad.length) { console.error(`FAIL: ON in the previous release, not in master defaults (flip them, or list them with a reason in docs/data/release-default-exceptions.json):\n${bad.join('\n')}`); process.exit(1); }
    console.log('release defaults ok: everything ON in the previous release is ON in master');
  } else { console.error('usage: node tools/release-defaults-check.ts --prev-ini <ini> --prev-pkg <package> | --self-check'); process.exit(2); }
}
