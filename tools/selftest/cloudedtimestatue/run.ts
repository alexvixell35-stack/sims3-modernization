// Offline self-check of the clouded time-statue hold (mods/ts3fixes/src/CloudedTimeStatueCore.cs, docs/370 §72).
// Windows (.NET Framework csc).
//   node tools/selftest/cloudedtimestatue/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { killed as kill, testPasses } from '../mutant.ts';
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
// test-only gapa2 protest pin (CloudedGapsA2.cs): only a non-household community lot, re-checked at each read, ends before the protest page-in
const a2 = rd('CloudedGapsA2.cs'), tlh = rd('CatchupTimed.cs');
if (!a2.includes('return l != null && l.IsCommunityLot && !TlHousehold(l);') || !a2.includes('return sGa2Pin != 0 && id == sGa2Pin && Ga2Pinned(id);')) fail('Ga2Held must re-check a non-household community lot at each read');
if (!born.includes('CbNowUs() < t || Ga2Held(id); }') || !born.includes('|| RcSlicing(id) || Ga2Held(id)) continue;')) fail('CbBackedOff and the fill scan must skip the pinned lot');
if (!a2.includes('if (l.IsWorldLot || !l.IsCommunityLot || CbIndex(l.LotId) < 0 || TlHousehold(l)) continue;') || !a2.includes('sGa2Pin = target.LotId;')) fail('protest pin must only take a non-household community lot');
const ph = tlh.slice(tlh.indexOf('if (sGa2Pin != 0 && Target != null && Target.LotId == sGa2Pin)'));
if (!(tlh.includes('if (sGa2Pin != 0 && Target != null') && ph.indexOf('Ga2Unpin("protest start")') >= 0 && ph.indexOf('Ga2Unpin("protest start")') < ph.indexOf('TlPage(Target, "protest lot"'))) fail('protest pin must end at the protest hook before its page-in');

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
  if (kill(name, () => {
    execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${me}`, test, mf, cwt], { stdio: 'ignore' });
    return testPasses(me, name, 120_000);
  })) killed++;
}
if (killed !== mutants.length) process.exit(1);
console.log(`mutations killed ${killed}/${mutants.length}`);
