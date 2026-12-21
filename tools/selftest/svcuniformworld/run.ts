// Offline self-check of svcuniformworld (docs/2161): the game-independent rule (mods/ts3fixes/src/SvcUniformWorldCore.cs),
// the wiring by source text, and hand mutants. Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/svcuniformworld/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'SvcUniformWorldTest.cs');
const core = 'SvcUniformWorldCore.cs';
const build = (src: string, exe: string) => {
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, src], { stdio: 'inherit' });
};
const exe = join(out, 'svcuniformworld-test.exe');
build(join(SRC, core), exe);
execFileSync(exe, [], { stdio: 'inherit' });

// wiring by source text (the game DLLs are not loadable here)
const fail = (m: string) => { console.log('FAIL ' + m); process.exit(1); };
const rd = (n: string) => readFileSync(join(SRC, n), 'utf8');
const inst = rd('Instantiator.cs'), glue = rd('SvcUniformWorld.cs'), fixes = rd('Fixes.cs');
if (!/\[Tunable\] public static bool kSvcUniformWorld = (true|false);/.test(inst)) fail('kSvcUniformWorld must exist (default ON since 2026-12-21, EA intent)');
if (!fixes.includes('case "svcuniformworld": return Instantiator.kSvcUniformWorld;')) fail('switch svcuniformworld not wired');
if (!inst.includes('Fixes.SvcUniformWorldWorldLoad();')) fail('must run at world load');
const load = glue.slice(glue.indexOf('internal static void SvcUniformWorldWorldLoad()'), glue.indexOf('static string SuwRun('));
if (load.indexOf('ShortcutOn("svcuniformworld")') < 0 || load.indexOf('ShortcutOn("svcuniformworld")') > load.indexOf('SuwRun(')) fail('switch checked before any change');
if (!load.includes('if (!sSuwLogged)')) fail('surprises logged once');
const run = glue.slice(glue.indexOf('static string SuwRun('));
if (run.indexOf('return "') < 0 || run.lastIndexOf('return "') > run.indexOf('map.Remove(')) fail('every surprise returns before the first removal');
if (!run.includes('SuwCore.Drop(npcs[i], kv.Key, kv.Value[0], kv.Value[1])')) fail('removal follows SuwCore.Drop');
if (!run.includes('SuwCore.HasDefault(') || run.indexOf('SuwCore.HasDefault(') > run.indexOf('map.Remove(')) fail('a spec without default outfits is left alone');
if (/\b(Load|Save|Import|Export)\w*\(/.test(glue.replace(/WorldLoad\(/g, ''))) fail('no save/load hooks');
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
if (!bf.includes('<kSvcUniformWorld value="False" />')) fail('build-fixes.ts: kSvcUniformWorld must ship False');
console.log('wiring checks OK');

// hand mutants: each must turn the selftest red
const text = readFileSync(join(SRC, core), 'utf8');
const mutants: [string, string, string][] = [
  ['bartender too', 'if (npc == null || npc == "Bartender") return false;', 'if (npc == null) return false;'],
  ['any world', 'if (world != kEgypt && world != kChina && world != kFrance) return false;', ''],
  ['no china', 'world != kEgypt && world != kChina && world != kFrance', 'world != kEgypt && world != kFrance'],
  ['one empty is enough', 'string.IsNullOrEmpty(male) && string.IsNullOrEmpty(female)', 'string.IsNullOrEmpty(male) || string.IsNullOrEmpty(female)'],
  ['default any', 'return present && length == 2 && !string.IsNullOrEmpty(male) && !string.IsNullOrEmpty(female);', 'return present;'],
  ['default shape', 'present && length == 2 &&', 'present &&'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  if (!text.includes(from)) fail('mutant text not found: ' + name);
  const m = join(out, 'SvcUniformWorldCore.mut.cs');
  writeFileSync(m, text.replace(from, to), 'utf8');
  const mexe = join(out, 'svcuniformworld-mut.exe');
  let red = false;
  try { build(m, mexe); execFileSync(mexe, [], { stdio: 'pipe' }); } catch { red = true; }
  if (red) killed++; else console.log('mutant survived: ' + name);
}
console.log(`mutations killed ${killed}/${mutants.length}`);
if (killed !== mutants.length) process.exit(1);
