// Offline self-check of spellchance (docs/2229): the game-independent rule (mods/ts3fixes/src/SpellChanceCore.cs),
// the wiring by source text, and hand mutants. Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/spellchance/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'SpellChanceTest.cs');
const core = 'SpellChanceCore.cs';
const build = (src: string, exe: string) => {
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, src], { stdio: 'inherit' });
};
const exe = join(out, 'spellchance-test.exe');
build(join(SRC, core), exe);
execFileSync(exe, [], { stdio: 'inherit' });

// wiring by source text (the game DLLs are not loadable here)
const fail = (m: string) => { console.log('FAIL ' + m); process.exit(1); };
const rd = (n: string) => readFileSync(join(SRC, n), 'utf8');
const inst = rd('Instantiator.cs'), glue = rd('SpellChance.cs'), fixes = rd('Fixes.cs');
if (!inst.includes('[Tunable] public static bool kSpellChance = false;')) fail('kSpellChance must exist, default off');
if (!inst.includes('[Tunable] public static bool kSpellChanceHh = false;')) fail('kSpellChanceHh must exist, default off');
if (!fixes.includes('case "spellchance": return Instantiator.kSpellChance;')) fail('spellchance not wired');
if (!fixes.includes('case "spellchancehh": return Instantiator.kSpellChanceHh;')) fail('spellchancehh not wired');
const tuned = fixes.slice(fixes.indexOf('internal static void ApplyTuned('));
if (!tuned.includes('ApplySpellChance();')) fail('ApplySpellChance must run from ApplyTuned');
const apply = glue.slice(glue.indexOf('static void ApplySpellChance()'), glue.indexOf('public class ScHook'));
if (!apply.includes('if (!Instantiator.kSpellChance && !Instantiator.kSpellChanceHh) return;')) fail('hooks install only when a switch is on at load');
const delta = glue.slice(glue.indexOf('static float ScDelta('));
if (!delta.includes('SpellChanceCore.Want(household, ShortcutOn("spellchance"), ShortcutOn("spellchancehh"))')) fail('both runtime switches must gate the change');
if (!delta.includes('actor.BuffManager.HasElement(BuffNames.DepletedMagic)) return 0f;')) fail('Depleted Magic keeps EA 0');
if (!delta.includes('actor.Household == null || act == null || actor.Household == act')) fail('unknown scope must count as household');
if (!/catch \(Exception\)\s*\{[^}]*return 0f;/.test(delta)) fail('an error must leave EA result');
if (!delta.includes('askedIceBlast && actor.CurrentInteraction is MagicWand.MagicallyUpgrade')) fail('the level fix must apply only to the Upgrade roll');
if (!glue.includes('return r + ScDelta(actor, typeOfSpell == MagicWand.SpellType.IceBlast);')) fail('type overload adds the delta');
if (!glue.includes('return r + ScDelta(actor, false);')) fail('level overload adds only the moon delta');
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
if (!bf.includes('<kSpellChance value="False" />') || !bf.includes('<kSpellChanceHh value="False" />')) fail('build-fixes.ts: both must ship False');
console.log('wiring checks OK');

// hand mutants: each must turn the selftest red
const text = readFileSync(join(SRC, core), 'utf8');
const mutants: [string, string, string][] = [
  ['EA scale', 'return any ? 100f : 1f;', 'return 1f;'],
  ['zero row scaled', 'return any ? 100f : 1f;', 'return 100f;'],
  ['percent row scaled', 'if (!(v >= -1f && v <= 1f)) return 1f;', ''],
  ['moon added in full', 'float d = moon * (scale - 1f);', 'float d = moon * scale;'],
  ['level sign', 'd += (iceLevel - upgradeLevel) * perLevel;', 'd += (upgradeLevel - iceLevel) * perLevel;'],
  ['upgrade ignored', 'if (upgrade) d +=', 'if (false) d +='],
  ['scope swapped', 'return household ? hhOn : on;', 'return household ? on : hhOn;'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  const t = text.replace(/\r\n/g, '\n');
  if (!t.includes(from)) fail('mutant text not found: ' + name);
  const m = join(out, 'SpellChanceCore.mut.cs');
  writeFileSync(m, t.replace(from, to), 'utf8');
  const mexe = join(out, 'spellchance-mut.exe');
  let red = false;
  try { build(m, mexe); execFileSync(mexe, [], { stdio: 'pipe' }); } catch { red = true; }
  if (red) killed++; else console.log('mutant survived: ' + name);
}
console.log(`mutations killed ${killed}/${mutants.length}`);
if (killed !== mutants.length) process.exit(1);
