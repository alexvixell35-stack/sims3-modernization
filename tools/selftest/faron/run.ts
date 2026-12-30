// Can a ts3fixes package really turn the far-Sim -on set on, and does a log line read every switch back?
// The set is tools/setup/far-on.json. Checks, with no game and no compiler:
//   1. defaults: every tuning of the set is False and every switch it should turn on that has no default-ON tuning is off.
//   2. the -on package: build-fixes.ts's own --on step (applyOn) on its TUNING_XML, written as a package and read back the
//      way the harness reads one (packageTuning); Fixes.SwDefault is then evaluated from the source with that tuning
//      (compat-scan.ts switchDefaults): every switchesOn name on, every switchesOff name off, every tunablesOn tuning True.
//   3. farsimring: on with kFarFirst alone and with kFarSimRing alone, off with neither. farsimnraas: on with kFarFirst unless
//      the package says kFarSimNraas=False.
//   4. each tuning of the set matters: without it at least one check of 2 fails.
//   5. read-back: every switch is named in a "far switches" line of FarTake.cs UhState and in the agent's `patches` list,
//      every tuning is a public static [Tunable] of Instantiator ("settings on" lists those), every ini key exists, and the
//      queue regexes of --pins match the lines of an -on run and not those of a default run.
//   node tools/selftest/faron/run.ts                       (all of the above)
//   node tools/selftest/faron/run.ts --package <file>      (2 on a built package, e.g. build/<dir>/ts3fixes-on-....package)
//   node tools/selftest/faron/run.ts --print-on            (the list for build-fixes.ts --on)
//   node tools/selftest/faron/run.ts --pins                (logRequire + regexCases for a queue job of the -on package)
import { readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { packageTuning, tuningXmlOf } from '../../builds.ts';
import { parseIni, switchDefaults } from '../../compat-scan.ts';
import { fnv64, writePackage } from '../../dbpf.ts';
import { applyOn } from '../../setup/tuning-defaults.ts';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const read = (...p: string[]) => readFileSync(join(ROOT, ...p), 'utf8');
const set = JSON.parse(read('tools', 'setup', 'far-on.json')) as { on: string[]; ini: Record<string, number>; switchesOn: string[]; switchesOff: string[]; tunablesOn: string[] };
const arg = (n: string) => { const i = process.argv.indexOf(n); return i > 0 ? process.argv[i + 1] ?? '' : undefined; };
if (process.argv.includes('--print-on')) { console.log(set.on.join(',')); process.exit(0); }

const fixes = read('mods', 'ts3fixes', 'src', 'Fixes.cs'), inst = read('mods', 'ts3fixes', 'src', 'Instantiator.cs');
// the shipped package has the set on since 2026-12-16 (clouding release); xml0 = the same XML with the set off, the base the
// -on step and checks 1, 3, 4 start from
const xmlShip = tuningXmlOf(read('tools', 'setup', 'build-fixes.ts'));
const xml0 = set.on.reduce((x, k) => x.replace(`<${k} value="True" />`, `<${k} value="False" />`), xmlShip);
type Tuning = Record<string, boolean | number | string>;
// the tuning XML as the package holds it: written as the Instantiator resource, read back like queue.ts / preflight.ts do
const viaPackage = (xml: string): Tuning => packageTuning(writePackage([{ type: 0x0333406c, group: 0, instance: fnv64('Ts3Fixes.Instantiator'), data: Buffer.from(xml, 'utf8') }])).tuning;
const switches = (t: Tuning) => switchDefaults(fixes, inst, 'const TUNING_XML = `' + Object.entries(t).filter(([, v]) => typeof v === 'boolean').map(([k, v]) => `<${k} value="${v ? 'True' : 'False'}" />`).join('\n') + '`;', '');
const problems = (t: Tuning): string[] => {
  const sw = switches(t), bad: string[] = [];
  for (const n of set.switchesOn) if (sw.get(n) !== true) bad.push(`switch ${n} is off`);
  for (const n of set.switchesOff) if (sw.get(n) === true) bad.push(`switch ${n} is on`);
  for (const k of [...set.on, ...set.tunablesOn]) if (t[k] !== true) bad.push(`tuning ${k} is ${t[k]}`);
  return bad;
};
// the lines an -on run / a default run writes, from the same lists the code uses (FarTake.cs sUhSw)
const groups = [...read('mods', 'ts3fixes', 'src', 'FarTake.cs').matchAll(/new\[\] \{ "(core|take|live)", ([^}]*)\}/g)].map((m) => ({ g: m[1], names: [...m[2].matchAll(/"(\w+)"/g)].map((x) => x[1]) }));
const lines = (t: Tuning) => { const sw = switches(t); return [`ts3fixes: settings on: ${Object.entries(t).filter(([, v]) => v === true).map(([k]) => k).join(', ')}`,
  ...groups.map((x) => `ts3fixes: clouded-desim: far switches ${x.g}: ${x.names.map((n) => `${n}=${sw.get(n) ? 1 : 0}`).join(' ')}`)]; };
// one pin per tuning and per switch: the regex, a line of an -on run it matches, and the same line with that one value changed
type Pin = { re: string; match: string; noMatch: string };
const onT = viaPackage(applyOn(xml0, set.on)), offT = viaPackage(xml0);
const pins = (): Pin[] => {
  const on = lines(onT);
  const swPin = (n: string, v: 0 | 1): Pin => {
    const g = groups.find((x) => x.names.includes(n))?.g, l = on.find((x) => x.includes(` far switches ${g}: `)) ?? '';
    return { re: `clouded-desim: far switches ${g}: (.* )?${n}=${v}( |$)`, match: l, noMatch: l.replace(new RegExp(`(^| )${n}=${v}( |$)`), `$1${n}=${1 - v}$2`) };
  };
  const live = 'ts3fixes: clouded-desim: far switches live-state: surface=1 driver=1 t4=1 ring=1 floor=1 crowd=1 hbsaillive=1 away=1';
  return [...[...set.on, ...set.tunablesOn].map((k) => ({ re: `^ts3fixes: settings on: (.*, )?${k}(, |$)`, match: `ts3fixes: settings on: kAutLive, ${k}, kZd`, noMatch: `ts3fixes: settings on: kAutLive, ${k}X, kZd` })),
    ...set.switchesOn.map((n) => swPin(n, 1)), ...set.switchesOff.map((n) => swPin(n, 0)),
    { re: 'clouded-desim: far switches live-state: surface=1 driver=1 t4=1 ring=1 floor=1 crowd=1 ', match: live, noMatch: live.replace('ring=1', 'ring=0') }];
};
if (process.argv.includes('--pins')) {
  const logRequire: Record<string, number> = {}, regexCases: Record<string, { match: string[]; noMatch: string[] }> = {};
  for (const p of pins()) { logRequire[p.re] = 1; regexCases[p.re] = { match: [p.match], noMatch: [p.noMatch] }; }
  console.log(JSON.stringify({ note: 'the repro must run the harness op `cloudedborn farstate` (it writes the far switches lines)', ini: set.ini, logRequire, regexCases }, null, 1));
  process.exit(0);
}

const fail: string[] = [];
const want = (ok: boolean, what: string) => { if (!ok) fail.push(what); };
const pkg = arg('--package');
if (pkg !== undefined) {
  const bad = problems(packageTuning(readFileSync(resolve(pkg))).tuning);
  if (bad.length) { console.error(`FAIL ${pkg}:\n  ${bad.join('\n  ')}`); process.exit(1); }
  console.log(`faron: ${pkg}: ${set.on.length + set.tunablesOn.length} tunings True, ${set.switchesOn.length} switches on, ${set.switchesOff.length} off`);
  process.exit(0);
}
// 1. defaults
const sw0 = switches(offT);
for (const k of set.on) want(offT[k] === false, `default: tuning ${k} is not False`);
for (const n of ['farfirst', 'farsim', 'farsimt3', 'farsimt4', 'farsimoneinst', 'farhold', 'farsimring', 'farsimnraas', 'farsimfloor']) want(sw0.get(n) === false, `default: switch ${n} is not off`);
want(sw0.get('eventcrowd') === true && sw0.get('clouddesimreturn') === true, 'default: eventcrowd and clouddesimreturn are on (2026-12-13)');
want(problems(offT).length > 0, 'default package passes the -on check');
for (const b of problems(viaPackage(xmlShip))) fail.push(`shipped package (far-Sim ON since 2026-12-16): ${b}`);
// 2. the -on package
for (const b of problems(onT)) fail.push(`-on package: ${b}`);
// 3. farsimring
const ring = (names: string[]) => switches(viaPackage(applyOn(xml0, names)));
want(ring(['kFarFirst']).get('farsimring') === true, 'farsimring is off with kFarFirst alone');
// farsimnraas follows kFarFirst; an explicit kFarSimNraas=False wins over it (the NRaas shims can ship off), and it never turns the far machine on by itself
const nraasOff = (names: string[]) => switches({ ...viaPackage(applyOn(xml0, names)), kFarSimNraas: false });
want(offT.kFarSimNraas === true && ring(['kFarFirst']).get('farsimnraas') === true, 'farsimnraas is off with kFarFirst alone (kFarSimNraas default True)');
want(nraasOff(['kFarFirst']).get('farsimnraas') === false && nraasOff(set.on).get('farsimnraas') === false, 'kFarSimNraas=False does not win over kFarFirst');
want(nraasOff(set.on).get('farfirst') === true && nraasOff(set.on).get('farsimring') === true, 'kFarSimNraas=False turns more than farsimnraas off');
want(sw0.get('farsimnraas') === false && sw0.get('farsim') === false, 'kFarSimNraas alone (the default package): farsimnraas or farsim on');
want(ring(['kFarSimRing']).get('farsimring') === true && ring(['kFarSimRing']).get('farsim') === false, 'kFarSimRing alone: farsimring off or farsim on');
// 4. each tuning matters
for (const k of set.on) want(problems(viaPackage(applyOn(xml0, set.on.filter((x) => x !== k)))).length > 0, `the check passes without ${k}`);
// 5. read-back
const listed = new Set(groups.flatMap((x) => x.names)), agent = read('mods', 'ts3agent', 'src', 'plugin', 'Handlers', 'PatchHandlers.cs');
const ini = parseIni(read('native', 'ts3native', 'ts3native.ini')), native = read('native', 'ts3native', 'clouded.cpp') + read('native', 'ts3native', 'ts3native.cpp');
want(groups.length === 3, `FarTake.cs: ${groups.length} far switches groups, want core / take / live`);
for (const n of [...set.switchesOn, ...set.switchesOff]) {
  want(listed.has(n), `switch ${n} is in no far switches line (FarTake.cs sUhSw)`);
  want(agent.includes(`"${n}"`), `switch ${n} is not in the agent's patches list (PatchHandlers.cs)`);
}
for (const n of set.switchesOn) want(new RegExp(`case "${n}":`).test(fixes), `switch ${n} has no case in Fixes.SwDefault: only the agent can turn it on`);
for (const k of [...set.on, ...set.tunablesOn]) want(new RegExp(`\\[Tunable\\] public static bool ${k} = (true|false);`).test(inst), `${k} is no public static [Tunable] bool of Instantiator`);
for (const k of Object.keys(set.ini)) { const [sec, key] = k.split('.'); want(ini.has(k.toLowerCase()) || native.includes(`L"${sec}", L"${key}"`), `ini key [${sec}] ${key} is neither in ts3native.ini nor read by ts3native`); }
const on = lines(onT), off = lines(offT);
for (const p of pins()) {
  want(new RegExp(p.re).test(p.match) && (!p.re.startsWith('^ts3fixes: settings') || on.some((l) => new RegExp(p.re).test(l))) && p.match !== p.noMatch && !new RegExp(p.re).test(p.noMatch), `pin /${p.re}/ fails its own match / noMatch lines`);
  // a value the -on package changes must not be found in a default run
  const changed = set.on.some((k) => p.re.includes(`?${k}(`)) || set.switchesOn.some((n) => p.re.includes(`?${n}=1`) && sw0.get(n) === false);
  if (changed) want(!off.some((l) => new RegExp(p.re).test(l)), `pin /${p.re}/ also matches a default run`);
}
for (const l of on) want(l.length <= 470 || l.startsWith('ts3fixes: settings on'), `line over 470 chars (UserDiag cuts it): ${l.slice(0, 60)}`);
if (fail.length) { console.error(`FAIL faron:\n  ${fail.join('\n  ')}`); process.exit(1); }
console.log(`faron ok: ${set.on.length} tunings, ${set.switchesOn.length} switches on, ${set.switchesOff.length} off, ${pins().length} pins`);
