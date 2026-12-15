// Offline self-check of the clouded time-statue hold (mods/ts3fixes/src/CloudedTimeStatueCore.cs, docs/370 §72).
// Windows (.NET Framework csc).
//   node tools/selftest/cloudedtimestatue/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'CloudedTimeStatueTest.cs');
const cwt = join(SRC, 'CloudedWorldTypesCore.cs');
const exe = join(out, 'cloudedtimestatue-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, join(SRC, 'CloudedTimeStatueCore.cs'), cwt], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });

// wiring by source text (the game DLLs are not loadable here)
const fail = (m: string) => { console.log('FAIL ' + m); process.exit(1); };
const rd = (f: string) => readFileSync(join(SRC, f), 'utf8');
const born = rd('CloudedBorn.cs'), wt = rd('CloudedWorldTypes.cs'), glue = rd('CloudedTimeStatue.cs'), inst = rd('Instantiator.cs');
if (!inst.includes('[Tunable] public static bool kCloudedTimeStatue = true;')) fail('kCloudedTimeStatue must exist, default on');
if (!readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8').includes('<kCloudedTimeStatue value="True" />')) fail('tuning xml must list kCloudedTimeStatue off');
if (!glue.includes('return CwtOn() && Instantiator.kCloudedTimeStatue;')) fail('switch must need kCloudedWorldTypes (and so kCloudedBorn)');
if (!wt.includes('return p != null && CtsLift(g) ? null : p;')) fail('mark pin must ask CtsLift');
if (!wt.includes('| CtsRow(id);')) fail('row ext word must carry the statue types');
if (!wt.includes('sCwtPick.Clear(); sCwtCeLots.Clear(); sCtsMark.Clear();')) fail('mark start must clear the statue marks');
if (!born.includes('ApplyCloudedTimeStatue();')) fail('hook not applied');
if (!born.includes('CxThen after = delegate { CtsReplay(lot, id); SwPageIn(lot); }; CxCatchUp(lot, id, cf, after);')) fail('replay must run after the census check and the catch-up run (the sculpture is not world-file content; docs/370 §54.10 ordering)');
if (!born.includes('CtsTick();  // docs/370 §61')) fail('holder-change tick missing from CbStep');
const flush = born.slice(born.indexOf('static int CbSaveFlush('));
if (!(flush.indexOf('CtsTick();') >= 0 && flush.indexOf('CtsTick();') < flush.indexOf('if (sCbChecks.Count == 0 || !CbLive()) return 0;'))) fail('save must run the holder check before its early return');
if (!glue.includes('Patch(typeof(CauseEffectService), "BuildTimeStatues", null, typeof(CtsHook), "BuildHook", "BuildOrig")')) fail('BuildTimeStatues hook missing');
const hook = glue.slice(glue.indexOf('public void BuildHook()'), glue.indexOf('public void BuildOrig()'));
if (!(hook.indexOf('sCtsHolder[t] = CtsHolderNow(t)') < hook.indexOf('BuildOrig();', hook.indexOf('{ BuildOrig(); return; }') + 30))) fail('pass holders must be read before EA body');
if (!hook.includes('if (CbIndex(kv.Key) < 0) continue;')) fail('pass must not serve lots already live (EA buffed them)');
if (hook.includes('UnpackSim')) fail('served buff must not unpack mini holders (no Sim to buff)');
const rep = glue.slice(glue.indexOf('static void CtsReplay('), glue.indexOf('public class CtsHook'));
if (!rep.includes('sCtsHolder[type]') || rep.includes('CtsHolderNow(')) fail('replay must use the pass holder, not the current one');
if (!rep.includes('if (mini) sd.Dispose();')) fail('replay must dispose an unpacked mini description as EA does');
const lift = glue.slice(glue.indexOf('static bool CtsLift('), glue.indexOf('static uint CtsRow('));
if (!lift.includes('IsPlayerSim(s)') || !lift.includes('catch (Exception) { used = true; }')) fail('lift must refuse household / selected / unknown users (fail closed)');

// mutations: each must turn the selftest red
const core = rd('CloudedTimeStatueCore.cs');
const mutants: [string, string, string][] = [
  ['pick row read as mask', 'if ((ext & kRowPick) != 0) return 0;', ''],
  ['row shift wrong', 'return (mask & 0x1Fu) << kMaskShift;', 'return (mask & 0x1Fu) << 4;'],
  ['type 0 accepted', 'type >= 1 && type <= kMaxType ? 1u << (type - 1) : 0u', 'type >= 0 && type <= kMaxType ? 1u << type : 0u'],
  ['used statue lifted', 'if (controlledUsing) return kPinUsed;', ''],
  ['pick lot lifted', 'if (pickLot) return kPinPickLot;', ''],
  ['create ignores pending', 'return !createPending && holder != represented;', 'return holder != represented;'],
  ['create on same Sim', 'return !createPending && holder != represented;', 'return !createPending;'],
  ['replay over a built statue', '&& !hasSculpture && !createPending;', '&& !createPending;'],
  ['replay without holder', 'known && holder != 0 &&', 'known &&'],
  ['replay keeps a proxy before the pass', 'return passes < 0 ? 0 : passes;', 'return 1;'],
  ['replay drops proxies after the pass', 'return passes < 0 ? 0 : passes;', 'return 0;'],
  ['replay one proxy whatever the passes', 'return passes < 0 ? 0 : passes;', 'return passes > 0 ? 1 : 0;'],
  ['no page-in on holder change', 'return known && last != now;', 'return false;'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  if (!core.includes(from)) fail('mutant anchor missing: ' + name);
  const mf = join(out, 'CloudedTimeStatueCore.mutant.cs'), me = join(out, 'cloudedtimestatue-mutant.exe');
  writeFileSync(mf, core.replace(from, to));
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${me}`, test, mf, cwt], { stdio: 'ignore' });
  try { execFileSync(me, [], { stdio: 'ignore' }); console.log('FAIL mutant survived: ' + name); } catch { killed++; }
}
if (killed !== mutants.length) process.exit(1);
console.log(`mutations killed ${killed}/${mutants.length}`);
