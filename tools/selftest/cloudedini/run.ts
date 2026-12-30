// Holes between the package and ts3native.ini: a ts3fixes switch that ships on while its ts3native key is missing (and the
// native default is 0) or 0. The feature is then off in a default install and nothing says so ([Clouded] RecloudKeep, 2026-12-13).
// Every integer key ts3native reads from [Clouded] must stand in PARTNER (its ts3fixes switch) or in ALONE (why it has none or
// is off on purpose), so a new key cannot be forgotten. Nothing is checked while kCloudedBorn ships off (v0.3.4, v0.3.5).
//   node tools/selftest/cloudedini/run.ts                       the repo's ini + cases
//   node tools/selftest/cloudedini/run.ts --ini <file> [...]    a built or registered ini against this tree's switches
import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { parseArgs } from 'node:util';
import { parseDefaults, parseIni, parseTuning } from '../../release-defaults-check.ts';

// mutant: ["missing row passes","ini[k] ?? def[k] ?? '0'","ini[k] ?? '1'"]
// mutant: ["native default ignored","ini[k] ?? def[k] ?? '0'","ini[k] ?? '0'"]
// mutant: ["row at 0 passes","Number(v) === 0","Number(v) < 0"]
// mutant: ["switch that ships off reported","if (sw[name] !== 'True') continue;",""]
// mutant: ["checked while clouding ships off","if (sw.kCloudedBorn !== 'True') return [];",""]
// mutant: ["unknown switch name passes","if (sw[name] === undefined) bad.push","if (false) bad.push"]
// mutant: ["unlisted native key passes","if (k.startsWith('Clouded.') && !PARTNER[k] && !ALONE[k]) bad.push","if (false) bad.push"]
// mutant: ["destroy ring off by default unnoticed","def['Clouded.DestroyRecord'] !== '1'","false"]
// mutant: ["package tuning ignored","{ ...parseDefaults(cs), ...parseTuning(xml) }","{ ...parseDefaults(cs) }"]
const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const NATIVE = join(ROOT, 'native', 'ts3native');

// native key -> the ts3fixes switch that does nothing (or half its work) without it
export const PARTNER: Record<string, string> = {
  'Clouded.Born': 'kCloudedBorn', 'SaveWrite.Enabled': 'kCloudedBorn', 'Clouded.ImposterVeto': 'kCloudedBorn',
  'Clouded.TwinLinkDrop': 'kCloudedBorn', 'Clouded.LotJournal': 'kCloudedBorn', 'Clouded.DestroyRecord': 'kCloudedRecloud',
  'Clouded.CatchUpCost': 'kCloudedCatchUpCost', 'Clouded.KeepScriptState': 'kCloudedBornScriptState',
  'Clouded.KeepObjects': 'kCloudedKeepObjects', 'Clouded.RecloudKeep': 'kCloudedRecloudKeep', 'Clouded.RecordSkip': 'kCloudedRecordSkip',
  'Clouded.SaveLoad': 'kCloudedSaveLoad', 'Clouded.CarrySave': 'kCloudedCarrySave', 'Clouded.SlicedPageIn': 'kCloudedSlicedPageIn',
  'Clouded.HouseboatVisual': 'kCloudedHouseboats', 'Clouded.PageInCost': 'kCloudedPageInCost', 'Far.Surface': 'kFarFirst',
  'Clouded.OlderPage': 'kCloudedLotRepair',
};
// [Clouded] keys without a ts3fixes switch, or off on purpose although the code around them ships on
export const ALONE: Record<string, string> = {
  'Clouded.RabbitHoleCloud': 'off until clouded-rabbithole-1211-rerun2-1213 passes (docs/1003)',
  'Clouded.CarrySaveArmed': 'off until the carry-save queues pass (docs/1001 §6)',
  'Clouded.BesideSkip': 'native only, its default depends on the edition',
  'Clouded.PageCopy': 'native only, ships on (docs/1061 §9)',
  'Clouded.StaleRestore': 'native only, ships on: a list older than its save restores the missing lots',
  'Clouded.PageInRequests': 'for another module, off until Apex Radiance asks (docs/1008)',
  'Clouded.PreloadCap': 'a number, 0 = the cap of Level',
  'Clouded.UnboundHoldSteps': 'a number of steps, 60..600, default 60',
  ...Object.fromEntries(['Offload', 'OffloadFlush', 'OffloadSnap', 'OffloadPrune', 'OffloadCheck', 'OffloadPrefetch', 'OffloadVerify', 'OffloadReadPool', 'OffloadReadPage', 'OffloadReadEa']
    .map(k => ['Clouded.' + k, 'native only, not run yet (docs/395)'])),
  ...Object.fromEntries(['Verbose', 'QtDiag', 'SlicedGcStress', 'TreeDropDiag', 'TreeDropMaxLines', 'TreeCountLog', 'CarryFailTest']
    .map(k => ['Clouded.' + k, 'diagnostics or test only'])),
};

// "Section.Key" -> native default, for every integer key read in the given source text (a macro default reads as '')
export function nativeKeys(cpp: string): Record<string, string> {
  const o: Record<string, string> = {};
  for (const m of cpp.matchAll(/GetPrivateProfileIntW\(L"(\w+)", L"(\w+)", ([^,()]+),/g)) o[`${m[1]}.${m[2]}`] = /^-?\d+$/.test(m[3].trim()) ? m[3].trim() : '';
  return o;
}
export const switches = (cs: string, xml: string): Record<string, string> => ({ ...parseDefaults(cs), ...parseTuning(xml) });   // the package's XML wins

export function holes(def: Record<string, string>, ini: Record<string, string>, sw: Record<string, string>): string[] {
  if (sw.kCloudedBorn !== 'True') return [];
  const bad: string[] = [];
  for (const k of Object.keys(def)) if (k.startsWith('Clouded.') && !PARTNER[k] && !ALONE[k]) bad.push(`${k}: read by ts3native, in neither PARTNER nor ALONE (tools/selftest/cloudedini/run.ts)`);
  for (const [k, name] of Object.entries(PARTNER)) {
    if (sw[name] === undefined) bad.push(`${k}: its switch ${name} does not exist`);
    if (sw[name] !== 'True') continue;
    const v = ini[k] ?? def[k] ?? '0';
    if (Number(v) === 0) bad.push(`${k}: ${ini[k] === undefined ? `no row and the native default is ${def[k] || '0'}` : 'row is 0'}, but ${name} ships on`);
  }
  return bad;
}

if (import.meta.main) {
  const cpp = readdirSync(NATIVE).filter(f => /\.(cpp|h|inl)$/.test(f)).map(f => readFileSync(join(NATIVE, f), 'utf8')).join('\n');
  const def = nativeKeys(cpp);
  const sw = switches(readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'Instantiator.cs'), 'utf8'), readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8'));
  const { values: v, positionals } = parseArgs({ allowPositionals: true, options: { ini: { type: 'string', multiple: true } } });
  if (v.ini) {
    let n = 0;
    for (const f of [...v.ini, ...positionals]) { const b = holes(def, parseIni(readFileSync(f, 'utf8')), sw); n += b.length; console.log(`${f}: ${b.length ? b.join('; ') : 'ok'}`); }
    process.exit(n ? 1 : 0);
  }
  // cases
  const d = nativeKeys('GetPrivateProfileIntW(L"Clouded", L"RecloudKeep", 0, ini) == 1 GetPrivateProfileIntW(L"Clouded", L"CatchUpCost", 1, ini) GetPrivateProfileIntW(L"Clouded", L"BesideSkip", CL_BESIDE_DEF, ini)');
  assert.deepEqual(d, { 'Clouded.RecloudKeep': '0', 'Clouded.CatchUpCost': '1', 'Clouded.BesideSkip': '' });
  const off = Object.fromEntries([...new Set(Object.values(PARTNER))].map(k => [k, 'False']));
  const on = { ...off, kCloudedRecloudKeep: 'True', kCloudedCatchUpCost: 'True', kCloudedBorn: 'True' };
  const rows = parseIni('[SaveWrite]\nEnabled=1\n[Clouded]\nBorn=1\nImposterVeto=1\nTwinLinkDrop=1\nLotJournal=1\n');
  assert.deepEqual(holes(d, rows, on), ['Clouded.RecloudKeep: no row and the native default is 0, but kCloudedRecloudKeep ships on']);   // the 12-13 hole; CatchUpCost's default 1 is fine
  assert.deepEqual(holes(d, { ...rows, 'Clouded.RecloudKeep': '0' }, on), ['Clouded.RecloudKeep: row is 0, but kCloudedRecloudKeep ships on']);
  assert.deepEqual(holes(d, { ...rows, 'Clouded.RecloudKeep': '1' }, on), []);
  assert.deepEqual(holes(d, rows, { ...on, kCloudedRecloudKeep: 'False' }), []);
  assert.deepEqual(holes(d, {}, { ...on, kCloudedBorn: 'False' }), []);   // a release without clouding
  assert.match(holes({ ...d, 'Clouded.NewKey': '0' }, { ...rows, 'Clouded.RecloudKeep': '1' }, on).join(), /^Clouded\.NewKey: read by ts3native, in neither/);
  const { kFarFirst: _gone, ...noFar } = on as Record<string, string>;
  assert.match(holes(d, { ...rows, 'Clouded.RecloudKeep': '1' }, noFar).join(), /^Far\.Surface: its switch kFarFirst does not exist/);
  assert.equal(switches('[Tunable] public static bool kA = false;', '<kA value="True" />').kA, 'True');
  // the repo
  const bad = holes(def, parseIni(readFileSync(join(NATIVE, 'ts3native.ini'), 'utf8')), sw);
  for (const k of [...Object.keys(PARTNER), ...Object.keys(ALONE)]) if (def[k] === undefined) bad.push(`${k}: listed here, not read by ts3native`);
  // an ini without the row must still get the ring: off, every slice of a sliced take-out walks all outside objects (~11k, 10-25 ms)
  if (def['Clouded.DestroyRecord'] !== '1') bad.push('Clouded.DestroyRecord: native default must be 1');
  if (bad.length) { console.error('FAIL cloudedini:\n  ' + bad.join('\n  ')); process.exit(1); }
  console.log(`cloudedini: ok (${Object.keys(def).filter(k => k.startsWith('Clouded.')).length} [Clouded] keys, ${Object.keys(PARTNER).length} with a ts3fixes switch)`);
}
