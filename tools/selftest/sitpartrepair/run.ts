// Offline self-check of sitpartrepair (docs/2120): the game-independent rule (mods/ts3fixes/src/SitPartRepairCore.cs), the wiring by
// source text, and hand mutants. Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/sitpartrepair/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'SitPartRepairTest.cs');
const core = 'SitPartRepairCore.cs';
const build = (src: string, exe: string) => {
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, src], { stdio: 'inherit' });
};
const exe = join(out, 'sitpartrepair-test.exe');
build(join(SRC, core), exe);
execFileSync(exe, [], { stdio: 'inherit' });

// wiring by source text (the game DLLs are not loadable here)
const fail = (m: string) => { console.log('FAIL ' + m); process.exit(1); };
const rd = (n: string) => readFileSync(join(SRC, n), 'utf8');
const inst = rd('Instantiator.cs'), glue = rd('SitPartRepair.cs'), fixes = rd('Fixes.cs');
if (!inst.includes('[Tunable] public static bool kSitPartRepair = true;')) fail('kSitPartRepair must exist, default true');
if (!fixes.includes('case "sitpartrepair": return Instantiator.kSitPartRepair;')) fail('sitpartrepair not wired');
const tuned = fixes.slice(fixes.indexOf('internal static void ApplyTuned('));
if (!tuned.includes('ApplySitPartRepair();')) fail('ApplySitPartRepair must run from ApplyTuned');
if (!glue.includes('if (!Instantiator.kSitPartRepair) return;')) fail('the hook installs only when the switch is on at load');
if (!glue.includes('ShortcutOn("sitpartrepair")')) fail('the runtime switch must gate the change');
if (!/catch \(ResetException\) \{ throw; \}/.test(glue)) fail('a reset must pass through the hook');
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
if (!bf.includes('<kSitPartRepair value="True" />')) fail('build-fixes.ts: kSitPartRepair must ship True');
const wiring: [string, string][] = [
  ["the repair must run before EA's OnLoad, which must always run", "SprRepair((object)this as GameObject, true);\n                LoadOrig();"],
  ["the fountain hook too", "SprRepair((object)this as GameObject, false);\n                LoadOrig();"],
  ["the stored list is the base class's property", "((PartComponent)s).PartDataList"],
  ["EA's condition", "if (!SitPartRepairCore.NeedsRepair(s != null, stored != null, stored == null ? 0 : stored.Count)) return;"],
  ["switch off must count would and change nothing", "if (!ShortcutOn(\"sitpartrepair\")) { c[kSprWould]++; return; }"],
  ["the part's Container must be set, as the constructor does", "p.Container = o;"],
  ["an error must leave EA's path", "catch (Exception) { c[kSprErrors]++; }"],
];
for (const [what, text] of wiring) if (!glue.includes(text)) fail(what);
console.log('wiring checks OK');

// hand mutants: each must turn the selftest red
const text = readFileSync(join(SRC, core), 'utf8');
const mutants: [string, string, string][] = [
  ["partly filled list repaired", "return hasComponent && hasList && count == 0;", "return hasComponent && hasList && count <= 1;"],
  ["no component repaired", "return hasComponent && hasList && count == 0;", "return hasList && count == 0;"],
  ["no list repaired", "return hasComponent && hasList && count == 0;", "return hasComponent && count == 0;"],
  ["filled list repaired", "return hasComponent && hasList && count == 0;", "return hasComponent && hasList;"],
  ["copy semantics", "return stored == 0 && parts > 0 ? parts : stored;", "return stored;"],
  ["overwrites a filled list", "return stored == 0 && parts > 0 ? parts : stored;", "return parts > 0 ? parts : stored;"],
  ["EA model repaired", "public static int EaCountAfter(int stored, int parts) { return stored; }", "public static int EaCountAfter(int stored, int parts) { return stored + parts; }"],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  const t = text.replace(/\r\n/g, '\n');
  if (!t.includes(from)) fail('mutant text not found: ' + name);
  const m = join(out, 'sitpartrepairCore.mut.cs');
  writeFileSync(m, t.replace(from, to), 'utf8');
  const mexe = join(out, 'sitpartrepair-mut.exe');
  let red = false;
  try { build(m, mexe); execFileSync(mexe, [], { stdio: 'pipe' }); } catch { red = true; }
  if (red) killed++; else console.log('mutant survived: ' + name);
}
console.log(`mutations killed ${killed}/${mutants.length}`);
if (killed !== mutants.length) process.exit(1);
