// Offline self-check of panicdrowntimer (docs/2747): the game-independent rule (mods/ts3fixes/src/PanicDrownTimerCore.cs), the wiring by
// source text, and hand mutants. Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/panicdrowntimer/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'PanicDrownTimerTest.cs');
const core = 'PanicDrownTimerCore.cs';
const build = (src: string, exe: string) => {
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, src], { stdio: 'inherit' });
};
const exe = join(out, 'panicdrowntimer-test.exe');
build(join(SRC, core), exe);
execFileSync(exe, [], { stdio: 'inherit' });

// wiring by source text (the game DLLs are not loadable here)
const fail = (m: string) => { console.log('FAIL ' + m); process.exit(1); };
const rd = (n: string) => readFileSync(join(SRC, n), 'utf8').replace(/\r\n/g, '\n');
const inst = rd('Instantiator.cs'), glue = rd('PanicDrownTimer.cs'), fixes = rd('Fixes.cs');
if (!inst.includes('[Tunable] public static bool kPanicDrownTimer = true;')) fail('kPanicDrownTimer must exist, default true');
if (!fixes.includes('case "panicdrowntimer": return Instantiator.kPanicDrownTimer;')) fail('panicdrowntimer not wired');
const tuned = fixes.slice(fixes.indexOf('internal static void ApplyTuned('));
if (!tuned.includes('ApplyPanicDrownTimer();')) fail('ApplyPanicDrownTimer must run from ApplyTuned');
if (!glue.includes('if (!Instantiator.kPanicDrownTimer) return;')) fail('the hook installs only when the switch is on at load');
if (!glue.includes('ShortcutOn("panicdrowntimer")')) fail('the runtime switch must gate the change');
if (!/catch \(ResetException\) \{ throw; \}/.test(glue)) fail('a reset must pass through the hook');
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
if (!bf.includes('<kPanicDrownTimer value="True" />')) fail('build-fixes.ts: kPanicDrownTimer must ship True');
const wiring: [string, string][] = [
  ["EA's body must always run, with the hook's lifetime", "loopData.mLifeTime = PdtLife((object)this as Lifeguard.PanicAttack, loopData.mLifeTime);\n                DrownOrig(smc, loopData);"],
  ["before the timeout nothing changes", "if (!(life >= timeout)) return life;"],
  ["EA's own Rescue test", "return s != null && s.CurrentInteraction is Lifeguard.Rescue;"],
  ["the reset point must be recorded", "e.ResetAt = life; e.Counted = false;"],
  ["switch off must count would and keep EA's lifetime", "if (!ShortcutOn(\"panicdrowntimer\")) { c[kPdtWould]++; sPdt.Remove(pa); return life; }"],
  ["the table must stay small", "if (sPdt.Count >= kPdtMax) sPdt.Clear();"],
  ["an error must keep EA's lifetime", "catch (Exception) { c[kPdtErrors]++; }\n            return life;"],
];
for (const [what, text] of wiring) if (!glue.includes(text)) fail(what);
console.log('wiring checks OK');

// hand mutants: each must turn the selftest red
const text = readFileSync(join(SRC, core), 'utf8');
const mutants: [string, string, string][] = [
  ["negative lifetime", "return e < 0f ? 0f : e;", "return e;"],
  ["no reset offset", "float e = life - resetAt;", "float e = life;"],
  ["reset when not rescuing", "return rescuing && Effective(life, resetAt) >= timeout;", "return Effective(life, resetAt) >= timeout;"],
  ["reset inside the restarted timeout", "return rescuing && Effective(life, resetAt) >= timeout;", "return rescuing && life >= timeout;"],
  ["early while rescuing", "return !rescuing && life >= timeout", "return life >= timeout"],
  ["early after the restarted timeout", "&& Effective(life, resetAt) < timeout;", ";"],
  ["early before the timeout", "return !rescuing && life >= timeout &&", "return !rescuing &&"],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  const t = text.replace(/\r\n/g, '\n');
  if (!t.includes(from)) fail('mutant text not found: ' + name);
  const m = join(out, 'panicdrowntimerCore.mut.cs');
  writeFileSync(m, t.replace(from, to), 'utf8');
  const mexe = join(out, 'panicdrowntimer-mut.exe');
  let red = false;
  try { build(m, mexe); execFileSync(mexe, [], { stdio: 'pipe' }); } catch { red = true; }
  if (red) killed++; else console.log('mutant survived: ' + name);
}
console.log(`mutations killed ${killed}/${mutants.length}`);
if (killed !== mutants.length) process.exit(1);
