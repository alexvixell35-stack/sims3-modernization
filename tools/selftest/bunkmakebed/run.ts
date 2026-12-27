// Offline self-check of bunkmakebed / bunkmakebedhh (mods/ts3fixes/src/BunkMakeBedCore.cs, docs/723): upper bunk Make Bed
// walks to the part's RouteTarget slots; rules with six hand mutants, then source rules (default off, hook only when on at
// load from ApplyTuned, ShortcutOn cases, counters covered). Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/bunkmakebed/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'bunkmakebed-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'BunkMakeBedTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'BunkMakeBedCore.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'BlockedUseCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });

const src = (f: string) => readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', f), 'latin1');
const fail = (m: string) => { console.error('FAIL ' + m); process.exit(1); };
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
for (const k of ['kBunkMakeBed', 'kBunkMakeBedHousehold']) {
  if (!bf.includes(`<${k} value="True" />`)) fail(k + ' is not True (ON in the v0.3.5 RC) in build-fixes.ts TUNING_XML');
  if (!new RegExp(`public static bool ${k} = true;`).test(src('Instantiator.cs'))) fail(k + ' default is not true (ON in the v0.3.5 RC) in Instantiator.cs');
}
const fx = src('Fixes.cs'), bk = src('BunkMakeBed.cs');
if (!/case "bunkmakebed": return Instantiator\.kBunkMakeBed;/.test(fx) || !/case "bunkmakebedhh": return Instantiator\.kBunkMakeBedHousehold;/.test(fx)) fail('ShortcutOn has no bunkmakebed / bunkmakebedhh case');
const tuned = fx.slice(fx.indexOf('internal static void ApplyTuned('));
if (!/\n\s+ApplyBunkMakeBed\(\);/.test(tuned.slice(0, tuned.indexOf('\n        }')))) fail('ApplyBunkMakeBed is not called from ApplyTuned');
if (/\n\s+ApplyBunkMakeBed\(\);/.test(fx.slice(0, fx.indexOf('internal static void ApplyTuned(')))) fail('ApplyBunkMakeBed is called before ApplyTuned (Apply cannot read tunings)');
if (!/if \(!BunkMakeBedCore\.Install\(Instantiator\.kBunkMakeBed, Instantiator\.kBunkMakeBedHousehold\)\) return;/.test(bk)) fail('the hook does not wait for a switch on at load');
if (!/ShortcutOn\("bunkmakebed"\), ShortcutOn\("bunkmakebedhh"\)/.test(bk)) fail('the per-Sim scope does not read both switches at run time');
const slots = Number(/const int kCounterSlots = (\d+);/.exec(fx)![1]);
if (slots < 9530) fail('kCounterSlots ' + slots + ' does not cover 9520-9529');
// every bed-part walk goes to the part's RouteTarget (the bug shape): no PlanToSlot(bed, part.RoutingSlot) left in our sources
// (BunkMakeBed.cs's lot report plans on the bed on purpose: it shows EA's failing plan next to the fixed one)
if (/PlanToSlot\(bed, (part|p)\.RoutingSlot\)/.test(src('MakeBedBoth.cs'))) fail('MakeBedBoth.cs plans a bed part on the bed instead of its RouteTarget');
if (/PlanToSlot\(bed, part\.RoutingSlot\)/.test(readFileSync(join(ROOT, 'mods', 'ts3agent', 'src', 'plugin', 'Handlers', 'ForcedReproHandlers.cs'), 'utf8'))) fail('bed_setup plans a bed part on the bed instead of its RouteTarget');
console.log('bunkmakebed source rules ok (default ON in the v0.3.5 RC, hook only when on at load, tuned gate, counters 9520-9529, RouteTarget walks)');
