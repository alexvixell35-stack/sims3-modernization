// Offline self-check of outfitwaitcap (docs/2088): the game-independent rule (mods/ts3fixes/src/OutfitWaitCapCore.cs), the
// wiring by source text, and hand mutants. Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/outfitwaitcap/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'OutfitWaitCapTest.cs');
const core = 'OutfitWaitCapCore.cs';
const build = (src: string, exe: string) => {
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, src], { stdio: 'inherit' });
};
const exe = join(out, 'outfitwaitcap-test.exe');
build(join(SRC, core), exe);
execFileSync(exe, [], { stdio: 'inherit' });

// wiring by source text (the game DLLs are not loadable here)
const fail = (m: string) => { console.log('FAIL ' + m); process.exit(1); };
const rd = (n: string) => readFileSync(join(SRC, n), 'utf8');
const inst = rd('Instantiator.cs'), glue = rd('OutfitWaitCap.cs'), fixes = rd('Fixes.cs');
if (!inst.includes('[Tunable] public static bool kOutfitWaitCap = false;')) fail('kOutfitWaitCap must exist, default off');
if (!fixes.includes('case "outfitwaitcap": return Instantiator.kOutfitWaitCap;')) fail('switch not wired');
const tuned = fixes.slice(fixes.indexOf('internal static void ApplyTuned('));
if (!tuned.includes('ApplyOutfitWaitCap();')) fail('ApplyOutfitWaitCap must be called from ApplyTuned (tuning-gated)');
const apply = glue.slice(glue.indexOf('static void ApplyOutfitWaitCap()'), glue.indexOf('const BindingFlags kNestedAll'));
// repro-1221: the hooks are swapped at every load, so the off path counts would (OwcCore.Decide gives Would with the switch off)
if (apply.includes('if (!Instantiator.kOutfitWaitCap) return;')) fail('hooks must be swapped at every load (off path counts would)');
for (const h of ['OwcWolfHook', 'OwcZombieHook', 'OwcRiseHook', 'OwcBotHook', 'OwcToadHook']) {
  if (!apply.includes(`"IdleUntilOutfitIsReady", typeof(${h}), "IdleHook", "IdleOrig"`)) fail('swap of ' + h);
  const cls = glue.slice(glue.indexOf(`public class ${h}`));
  const body = cls.slice(0, cls.indexOf('public void IdleOrig('));
  const orig = body.indexOf('IdleOrig(smc, loopData);'), step = body.indexOf('OwcStep(');
  if (orig < 0 || step < orig) fail(h + ': EA\'s loop function first, then the cap');
  if (body.includes('OwcStep((object)this as InteractionInstance, loopData, true)') !== (h === 'OwcRiseHook')) fail(h + ': only the zombie rise hid its Sim');
}
const step = glue.slice(glue.indexOf('static void OwcStep('), glue.indexOf('static void OwcPrune('));
if (!step.includes('OwcCore.Decide(ShortcutOn("outfitwaitcap"), ready, loopData.mLifeTime,')) fail('runtime switch, EA readiness and the loop lifetime decide');
if (!step.includes('actor.HasExitReason(ExitReason.StageComplete)')) fail('ready = EA\'s loop function set StageComplete');
const vis = step.indexOf('actor.SetOpacity(1f, 0f);'), cut = step.indexOf('actor.AddExitReason(ExitReason.Canceled);');
if (cut < 0) fail('the cut goes through the interaction\'s own Canceled branch');
if (vis < 0 || vis > cut) fail('a hidden riser is shown before the cut');
if (!step.includes('if (sOwcWaits.Count >= 32) OwcPrune();')) fail('the wait table stays bounded');
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
if (!bf.includes('<kOutfitWaitCap value="False" />')) fail('build-fixes.ts: kOutfitWaitCap must ship False');
console.log('wiring checks OK');

// hand mutants: each must turn the selftest red
const text = rd(core);
const mutants: [string, string, string][] = [
  ['ready ignored', 'if (ready) return Wait;', ''],
  ['sim clock only', 'if (simMinutes < CapSimMinutes || realMs < CapRealMs) return Wait;', 'if (simMinutes < CapSimMinutes) return Wait;'],
  ['real clock only', 'if (simMinutes < CapSimMinutes || realMs < CapRealMs) return Wait;', 'if (realMs < CapRealMs) return Wait;'],
  ['off cuts', 'if (on) return Cut;', 'return Cut;'],
  ['on only counts', 'if (on) return Cut;', ''],
  ['off counts twice', 'return counted ? Wait : Would;', 'return Would;'],
  ['tiny cap', 'public const float CapSimMinutes = 60f;', 'public const float CapSimMinutes = 1f;'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  if (!text.includes(from)) fail('mutant text not found: ' + name);
  const m = join(out, 'OutfitWaitCapCore.mut.cs');
  writeFileSync(m, text.replace(from, to), 'utf8');
  const mexe = join(out, 'outfitwaitcap-mut.exe');
  let red = false;
  try { build(m, mexe); execFileSync(mexe, [], { stdio: 'pipe' }); } catch { red = true; }
  if (red) killed++; else console.log('mutant survived: ' + name);
}
console.log(`mutations killed ${killed}/${mutants.length}`);
if (killed !== mutants.length) process.exit(1);
