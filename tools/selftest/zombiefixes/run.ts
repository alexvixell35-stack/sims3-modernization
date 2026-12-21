// Offline self-check of zombieflagsync / zombieflagsynchh / zombiestereoleak (docs/2097): the game-independent rules
// (mods/ts3fixes/src/ZombieFixesCore.cs), the wiring by source text, and hand mutants. Windows (.NET Framework csc), or
// TS3_CSC on Linux.
//   node tools/selftest/zombiefixes/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'ZombieFixesTest.cs');
const core = 'ZombieFixesCore.cs';
const build = (src: string, exe: string) => {
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, src], { stdio: 'inherit' });
};
const exe = join(out, 'zombiefixes-test.exe');
build(join(SRC, core), exe);
execFileSync(exe, [], { stdio: 'inherit' });

// wiring by source text (the game DLLs are not loadable here)
const fail = (m: string) => { console.log('FAIL ' + m); process.exit(1); };
const rd = (n: string) => readFileSync(join(SRC, n), 'utf8');
const inst = rd('Instantiator.cs'), glue = rd('ZombieFixes.cs'), fixes = rd('Fixes.cs');
const ON = new Set(['kZombieFlagSync', 'kZombieFlagSyncHh']);  // switches that ship ON (EA intent, 2026-12-21; the hh twin after the in-game proof)
for (const k of ['kZombieFlagSync', 'kZombieFlagSyncHh', 'kZombieStereoLeak'])
  if (!inst.includes(`[Tunable] public static bool ${k} = ${ON.has(k) ? 'true' : 'false'};`)) fail(`${k} must exist, default ${ON.has(k) ? 'on' : 'off'}`);
for (const [sw, k] of [['zombieflagsync', 'kZombieFlagSync'], ['zombieflagsynchh', 'kZombieFlagSyncHh'], ['zombiestereoleak', 'kZombieStereoLeak']])
  if (!fixes.includes(`case "${sw}": return Instantiator.${k};`)) fail(`switch ${sw} not wired`);
const tuned = fixes.slice(fixes.indexOf('internal static void ApplyTuned('));
if (!tuned.includes('ApplyZombieFixes();')) fail('ApplyZombieFixes must be called from ApplyTuned (tuning-gated)');
const apply = glue.slice(glue.indexOf('static void ApplyZombieFixes()'), glue.indexOf('public class ZfFlagHook'));
// installed whatever the switches say at load (repro-1221): off, the hooks only count the would-fix case
const p1 = apply.indexOf('"SetupForInstantiatedSim"'), p2 = apply.indexOf('"AddZombieDanceStereo"');
if (p1 < 0 || p2 < 0) fail('both hooks must install at load');
if (apply.includes('"SetupSimHandlers"') || apply.includes('OnStartup')) fail('no load-path hook');
const flag = glue.slice(glue.indexOf('public void SetupHook()'), glue.indexOf('public void SetupOrig()'));
if (flag.indexOf('SetupOrig();') !== flag.indexOf('{') + flag.slice(flag.indexOf('{')).indexOf('SetupOrig();')) fail('EA setup runs first');
if (!flag.includes('HasAnyElement(BuffNames.Zombie, BuffNames.PermaZombie)')) fail('both zombie buffs are checked');
if (!flag.includes('IsPlayerSim(s)')) fail('household scope goes through IsPlayerSim');
if (!flag.includes('d.IsZombie = false;')) fail('the flag is cleared as the buffs\' OnRemoval does');
const st = glue.slice(glue.indexOf('public void AddHook()'), glue.indexOf('public void AddOrig()'));
const snap = st.indexOf('before[st.ObjectId] = true;'), orig = st.indexOf('AddOrig();'), kill = st.indexOf('st.Destroy();');
if (snap < 0 || orig < snap || kill < orig) fail('snapshot before EA, destroy only after it');
if (!st.includes('!before.ContainsKey(st.ObjectId)')) fail('only stereos new in this call');
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
for (const k of ['kZombieFlagSync', 'kZombieFlagSyncHh', 'kZombieStereoLeak'])
  if (!bf.includes(`<${k} value="${ON.has(k) ? 'True' : 'False'}" />`)) fail(`build-fixes.ts: ${k} must ship ${ON.has(k) ? 'True' : 'False'}`);
console.log('wiring checks OK');

// hand mutants: each must turn the selftest red
const text = readFileSync(join(SRC, core), 'utf8');
const mutants: [string, string, string][] = [
  ['flag ignores buff', '|| hasZombieBuff ', ''],
  ['flag ignores travel buffs', '|| zombieBuffWaits', ''],
  ['flag ignores scope', 'if (player ? !hhOn : !on) return Would;', 'if (!on) return Would;'],
  ['flag hh covers npc', 'if (player ? !hhOn : !on) return Would;', 'if (!on && !hhOn) return Would;'],
  ['flag non-zombie', 'if (!isZombie || ', 'if ('],
  ['stereo old', 'if (!isNew || ', 'if ('],
  ['stereo in world', 'inWorld || inInventory', 'inInventory'],
  ['stereo inventory', 'inInventory || hasParent', 'hasParent'],
  ['stereo parent', 'hasParent || destroyed', 'destroyed'],
  ['stereo off acts', 'return on ? Act : Would;\n        }\n    }', 'return Act;\n        }\n    }'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  if (!text.includes(from)) fail('mutant text not found: ' + name);
  const m = join(out, 'ZombieFixesCore.mut.cs');
  writeFileSync(m, text.replace(from, to), 'utf8');
  const mexe = join(out, 'zombiefixes-mut.exe');
  let red = false;
  try { build(m, mexe); execFileSync(mexe, [], { stdio: 'pipe' }); } catch { red = true; }
  if (red) killed++; else console.log('mutant survived: ' + name);
}
console.log(`mutations killed ${killed}/${mutants.length}`);
if (killed !== mutants.length) process.exit(1);
