// Offline self-check of clouded houseboat sailing rules (mods/ts3fixes/src/HbSailCore.cs, docs/394 §15).
//   node tools/selftest/hbsail/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { killed as kill, testPasses } from '../mutant.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'hbsail-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'HbSailTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'HbSailCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });

// docs/394 §15 data-loss guard: every one of these mutants must fail the test or a needle below
const read = (...p: string[]): string => readFileSync(join(ROOT, ...p), 'utf8').split('\r\n').join('\n');
const CORE = read('mods', 'ts3fixes', 'src', 'HbSailCore.cs');
const CORE_MUTANTS: [string, string][] = [
  ['if (!hullKept) return kPageHull;', ''], ['if (!hullKept)', 'if (hullKept)'],
  ['if (!gangwayKept) return kPageGangway;', ''], ['if (!gangwayKept)', 'if (gangwayKept)'],
  ['if (boatObjectsDropped != 0) return kPageDrop;', ''], ['if (boatObjectsDropped != 0)', 'if (boatObjectsDropped == 0)'],
  ['nativeOmits == kept && kept > 0 ?', 'nativeOmits != kept && kept > 0 ?'], ['nativeOmits == kept && kept > 0 ?', 'kept > 0 ?'],
  ['nativeOmits == kept && kept > 0 ?', 'nativeOmits == kept ?'], ['? kPageOk : kPageOmit', '? kPageOk : kPageOk'],
  ['return id == hull || id == gangway', 'return id == gangway'], ['id == gangway || boat', 'boat'], [' || boat || ', ' || '],
  ['(hasProxy && (!resolved || objectId != id))', 'false'], ['!resolved || objectId != id', '!resolved'], ['!resolved || objectId != id', 'objectId != id'],
  ['(hasProxy && (!resolved', '((!resolved'],
  ['return lot != 0 && other != me && otherLot == lot;', 'return other != me && otherLot == lot;'],
  ['return lot != 0 && other != me && otherLot == lot;', 'return lot != 0 && otherLot == lot;'],
  ['return lot != 0 && other != me && otherLot == lot;', 'return lot != 0 && other != me;'],
  ['return hullPort == me;', 'return hullPort != me;'], ['return hullPort == me;', 'return true;'],
  ['(bits & 61) == 61', '(bits & 61) != 0'], ['movedMetres >= 20', 'movedMetres >= 0'], ['bits > 0 &&', ''],
];
let killed = 0;
for (const [from, to] of CORE_MUTANTS) {
  if (!CORE.includes(from)) { console.log('FAIL mutant anchor missing: ' + from); process.exit(1); }
  const mf = join(out, 'HbSailCore.mutant.cs'), me = join(out, 'hbsail-mutant.exe');
  writeFileSync(mf, CORE.replace(from, to));
  if (kill(`${from} -> ${to}`, () => {
    execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${me}`, join(import.meta.dirname, 'HbSailTest.cs'), mf], { stdio: 'ignore' });
    return testPasses(me, `${from} -> ${to}`, 120_000);
  })) killed++;
}
// glue the test cannot run: pinned text
const src = (f: string) => read('mods', 'ts3fixes', 'src', f);
const rc = src('CloudedRecloud.cs'), live = src('CloudedHbSailLive.cs'), hook = src('CloudedHbSail.cs'), nat = read('native', 'ts3native', 'clouded.cpp');
const inst = src('Instantiator.cs'), bfx = read('tools', 'setup', 'build-fixes.ts');
const NEEDLES: [string, string][] = [
  [rc, 'string kw = RkRegister(id, rkDrop, rkKept.Count) ?? HsRegisterOmit(id, rkDrop);\n                if (kw != null) { CloudedIc.RcKeep(1, lo, hi, 0, 0);'],
  [rc, 'RcPageSet(sHsKeepPort.ContainsKey(id) ? rkDrop : vector, kept, out why)'],
  [live, 'if (HbSailCore.DropUnsafe(o, k.Hull, k.Gangway, p != null, t != null, t is Houseboat || t is Gangway, g == null ? o : g.ObjectId.Value)) bad++;'],
  [live, 'return w == HbSailCore.kPageOk ? null : '],
  [live, 'foreach (ulong o in k.Kept.Keys) CloudedIc.RcKeep(5, lo, hi, Lo(o), Hi(o));'],
  [live, 'if (p != null && !HbSailCore.MayUnpair(p.ObjectId.Value, me.ObjectId.Value)) me.UnsetHouseboat();'],
  [hook, 'Patch(typeof(Gangway), "Dispose", typeof(HsGangwayHook), "DisposeHook", "DisposeOrig");'],
  [inst, 'public static bool kCloudedHbSailLive = true;'],  // clouding switch: ON since 2026-12-13
  [bfx, '<kCloudedHbSailLive value="True" />'],
  [nat, 'if (listed && (!keeps || !g_clOmitOn)) {'],
  [nat, 'return ClOutAbortImpl(), -27;'],
  [nat, 'g_clOmitted = 0, g_clOmitLot = listed ? id : 0;'],
  [nat, 'if (!ClOmitOk(listed, g_clOmitOn, inVector, g_clOmitted)) {  // a kept hull or gangway record is in the file: never used\n        DeleteFileW(g_clOut.temp);\n        return -28;'],
];
let glueOk = rc.indexOf('HsRegisterOmit(id, rkDrop)') < rc.indexOf('rc = CloudedIc.OutBegin(lo, hi);');
if (!glueOk) console.log('FAIL the omit ids must be named before OutBegin');
for (const [s, n] of NEEDLES) if (!s.includes(n)) { glueOk = false; console.log('FAIL glue missing: ' + n); }
console.log(`hbsail mutants killed ${killed}/${CORE_MUTANTS.length}`);
if (!glueOk || killed !== CORE_MUTANTS.length) process.exit(1);
