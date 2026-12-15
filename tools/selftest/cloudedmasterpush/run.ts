// Offline self-check of the clouded master re-push (mods/ts3fixes/src/CloudedMasterPush*.cs, docs/370 §166): the core cases,
// core mutants that must fail them, and the wiring rules of the game half (plus mutants of the wiring that the rules must catch).
// Windows (.NET Framework csc).   node tools/selftest/cloudedmasterpush/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest', 'cloudedmasterpush');
mkdirSync(out, { recursive: true });
const TEST = join(import.meta.dirname, 'MasterPushTest.cs');
const core0 = readFileSync(join(SRC, 'CloudedMasterPushCore.cs'), 'utf8');
let bad = 0;
const fail = (m: string) => { console.log('FAIL ' + m); bad++; };

function runCore(tag: string, core: string, quiet: boolean, args: string[] = []): boolean {
  const c = join(out, `core-${tag}.cs`), exe = join(out, `t-${tag}.exe`);
  writeFileSync(c, core);
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, TEST, c], { stdio: quiet ? 'ignore' : 'inherit' });
  try { const o = execFileSync(exe, args, { encoding: 'utf8' }); if (!quiet) process.stdout.write(o); return true; }
  catch (e: any) { if (!quiet) process.stdout.write(String(e.stdout ?? '')); return false; }
}
if (!runCore('real', core0, false)) fail('core cases');
// the broken speaker's re-add left out of the replay (docs/370 §166.6): the cases must fail
if (runCore('skip-readd', core0, true, ['skip-readd'])) fail('model mutant skip-readd survived'); else console.log('PASS model mutant skip-readd killed');

// core mutants: each breaks the re-push or the check; the cases must fail on every one
const mut = (a: string, b: string) => { if (!core0.includes(a)) throw new Error('mutant anchor missing: ' + a); return core0.replace(a, b); };
const coreMutants: [string, string][] = [
  ['no-repush', mut('if (!hasMaster || masterGone) return kSkipNoMaster;', 'return kSkipNoMaster;')],
  ['always-whole-call', mut('return spBroken ? kListFx : kAddDrop;', 'return kAdd;')],
  ['always-list-fx', mut('if (!bcWould || (spOn && !spBroken)) return kAdd;', 'return kListFx;')],
  ['no-drop', mut('return spBroken ? kListFx : kAddDrop;', 'return spBroken ? kListFx : kAdd;')],
  ['broken-as-drop', mut('return spBroken ? kListFx : kAddDrop;', 'return kAddDrop;')],
  ['row-drops-list', mut('" ml=" + B(ml)', '" ml="')],
  ['expect-forgives-list', mut('+ " ml=1";', '+ " ml=" + f[8].Substring(3);')],
  ['check-blind', mut('r.Add((e.Value > 0 ? "-" : "+") + e.Key);', '{ }')],
  ['row-drops-fx', mut('cls + " fxm=" + B(fxm)', 'cls + " fxm="')],
  ['expect-forgives-all', mut('if (f.Length != 9 || f[5] != "master=1") return row;', 'return "";')],
  ['expect-off', mut('if (f.Length != 9 || f[5] != "master=1") return row;', 'return row;')],
  ['scope-household-ok', mut('if (lotIsActive || lotIsSelected) return kScopeHousehold;', 'if (lotIsActive) return kScopeHousehold;')],
  ['scope-unknown-ok', mut('if (noActive && lotHasHh) return kScopeLater;', '')],
  ['scope-unknown-everywhere', mut('if (noActive && lotHasHh) return kScopeLater;', 'if (noActive) return kScopeLater;')],
  ['bcrule-ignores-master', mut('return master && on && !broken && mOn && !mBroken;', 'return master && on && !broken;')],
];
for (const [tag, src] of coreMutants) { if (runCore(tag, src, true)) fail(`core mutant ${tag} survived`); else console.log(`PASS core mutant ${tag} killed`); }

// wiring rules of the game half, as a function so its own mutants can be checked
const files = { inst: 'Instantiator.cs', mp: 'CloudedMasterPush.cs', born: 'CloudedBorn.cs', rc: 'CloudedRecloud.cs', fp: 'CloudedFingerprint.cs', sr: 'SpeakerReload.cs' } as const;
type Src = Record<keyof typeof files, string>;
const real: Src = Object.fromEntries(Object.entries(files).map(([k, f]) => [k, readFileSync(join(SRC, f), 'utf8')])) as Src;
const between = (s: string, a: string, b: string) => { const i = s.indexOf(a); return i < 0 ? '' : s.slice(i, s.indexOf(b, i + a.length)); };
function rules(s: Src, tuning: string): string[] {
  const e: string[] = [];
  if (!s.inst.includes('[Tunable] public static bool kCloudedMasterPush = true;')) e.push('kCloudedMasterPush must exist, default on');
  if (!tuning.includes('<kCloudedMasterPush value="True" />')) e.push('kCloudedMasterPush missing from TUNING_XML');
  if (!s.mp.includes('Instantiator.kCloudedMasterPush && ShortcutOn("cloudedborn")')) e.push('re-push must need cloudedborn');
  if (!s.mp.includes('int scope = MrpScope(lot);') || !s.mp.includes('scope == CloudedMasterPushCore.kScopeHousehold') || !s.mp.includes('scope == CloudedMasterPushCore.kScopeLater')) e.push('re-push must check the household / selected / unknown scope');
  if (!s.mp.includes('CloudedMasterPushCore.Scope(act == null, h != null, h != null && h == act, h != null && sel != null && sel.Household == h)')) e.push('scope inputs: active household, the lot household, the selected Sim');
  if (!s.born.includes('MrpLaterStep();')) e.push('unknown-scope page-ins must be re-pushed later (CbStep)');
  if ((s.mp.match(/m\.AddPeripheralStereoSpeaker\(sp\);/g) ?? []).length < 2) e.push("the whole replay must be EA's own AddPeripheralStereoSpeaker");
  const lf = between(s.mp, 'else if (how == CloudedMasterPushCore.kListFx)', 'else noMaster++;');
  if (!lf.includes('if (!ml.Contains(sp)) ml.Add(sp);') || !lf.includes('sp.SetupEffects(name);')) e.push("broken speaker: back on the master's list (AddPeripheralStereoSpeaker step 1) and its effect (step 2)");
  if (!s.mp.includes('live && MrpListed(m, sp)));')) e.push('the check row carries the list membership');
  if (!s.mp.includes('on ? CloudedMasterPushCore.Expect(was) : was')) e.push('the check expects the pushed state only with the re-push on');
  if (!s.fp.includes('static void FpClear() { MrpBornClear();')) e.push('born marks are cleared with the mark (FpClear), not at a world load');
  if (/static void MrpWorldReset\(\) \{[^}]*sMrpBorn/.test(s.mp)) e.push('a world load must not drop the born marks (game 1 marks, game 2 pages in)');
  const fin = between(s.born, 'static void CbFinish(CbCheck k, Lot lot)', 'PcFinish(k, pf0, pf1, pf2, CbNowUs());');
  const mp = fin.indexOf('k.ReplayFail += MrpPageIn(lot, id);'), post = fin.indexOf('CbVenueReplay(lot, id);'), rcp = fin.indexOf('if (RcIsOut(id))'), st = fin.indexOf('CbStateMk(lot, id, null, "pagein", CbCarryLedger(id))');
  if (!(mp > 0 && post > 0 && post < mp && mp < rcp && mp < st)) e.push("CbFinish: MrpPageIn after EA's post-load step, before the re-cloud check and the born census");
  if (!between(s.fp, 'static void FpMark(Lot lot, ulong id, Dictionary<ulong, bool> spawned)', 'if (!FpOn()) return;').includes('MrpMark(lot, id, false);')) e.push('FpMark: MrpMark before the identity switch (every born mark site)');
  const det = s.rc.indexOf('try { detached = RcDetach(kept); }'), mk = s.rc.indexOf('MrpMark(lot, id, true);'), drop = s.rc.indexOf('RcSlice sl = new RcSlice();');
  if (!(det > 0 && mk > det && mk < drop)) e.push('RcOut: MrpMark once the row is written (after the detach), before the drop');
  if ((s.rc.match(/MrpWorldReset\(\);/g) ?? []).length < 2) e.push('world load / quit must drop the marks');
  // kSpeakerReloadFix (docs/370 §173): the same push after a plain save load, own switch, no clouding needed, same scope rule
  if (!s.inst.includes('[Tunable] public static bool kSpeakerReloadFix = true;')) e.push('kSpeakerReloadFix must exist, default on');
  if (!tuning.includes('<kSpeakerReloadFix value="True" />')) e.push('kSpeakerReloadFix missing from TUNING_XML');
  if (!s.inst.includes('try { Fixes.SpeakerReloadWorldLoad(); } catch (Exception) { }')) e.push('SpeakerReloadWorldLoad must run at World.OnWorldLoadFinished');
  const srl = between(s.sr, 'internal static void SpeakerReloadWorldLoad()', 'int[] c = PatchCounters();');
  const gate = srl.indexOf('if (!Instantiator.kSpeakerReloadFix) return;'), pu = srl.indexOf('MrpPushLot(lot, lot.LotId, ref pushed, ref listFx, ref noMaster);');
  if (gate < 0 || pu < 0 || gate > pu) e.push('speaker reload: switch gate before any push');
  if (s.sr.includes('cloudedborn') || s.sr.includes('MrpOn()')) e.push('speaker reload must not need clouding');
  // exact EA bug fix (docs/370 §173.2): household lots included, so no scope refusal and no deferral may come back
  if (s.sr.includes('MrpScope(') || s.sr.includes('kScopeHousehold') || s.sr.includes('kScopeLater')) e.push('speaker reload: no household / unknown-scope skip (exact EA bug fix)');
  if (!srl.includes('if (lot.Household != null) household++;')) e.push('speaker reload: household lots counted (6512)');
  if (!s.mp.includes('MrpPushLot(lot, id, ref pushed, ref listFx, ref noMaster);')) e.push('page-in re-push and reload share MrpPushLot');
  return e;
}
const tuning = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
for (const m of rules(real, tuning)) fail(m);
const wiringMutants: [string, Src, string][] = [
  ['repush-call-removed', { ...real, born: real.born.replace('k.ReplayFail += MrpPageIn(lot, id);', '') }, tuning],
  ['check-not-in-census', { ...real, born: real.born.replace('k.ReplayFail += MrpPageIn(lot, id);', 'MrpPageIn(lot, id);') }, tuning],
  ['mark-removed', { ...real, fp: real.fp.replace('MrpMark(lot, id, false);', '') }, tuning],
  ['recloud-mark-removed', { ...real, rc: real.rc.replace('MrpMark(lot, id, true);', '') }, tuning],
  ['readd-skipped', { ...real, mp: real.mp.replace('if (!ml.Contains(sp)) ml.Add(sp);', '') }, tuning],
  ['check-ignores-list', { ...real, mp: real.mp.replace('live && MrpListed(m, sp)));', 'false));') }, tuning],
  ['born-marks-wiped-at-load', { ...real, mp: real.mp.replace('static void MrpWorldReset() { sMrpRc.Clear();', 'static void MrpWorldReset() { sMrpBorn.Clear(); sMrpRc.Clear();') }, tuning],
  ['later-step-removed', { ...real, born: real.born.replace('MrpLaterStep();', '') }, tuning],
  ['scope-removed', { ...real, mp: real.mp.replace('scope == CloudedMasterPushCore.kScopeHousehold', 'false') }, tuning],
  ['expect-always', { ...real, mp: real.mp.replace('on ? CloudedMasterPushCore.Expect(was) : was', 'CloudedMasterPushCore.Expect(was)') }, tuning],
  ['default-off', { ...real, inst: real.inst.replace('kCloudedMasterPush = true;', 'kCloudedMasterPush = false;') }, tuning],
  ['srl-default-off', { ...real, inst: real.inst.replace('kSpeakerReloadFix = true;', 'kSpeakerReloadFix = false;') }, tuning],
  ['srl-tuning-missing', real, tuning.replace('<kSpeakerReloadFix value="True" />', '')],
  ['srl-not-hooked', { ...real, inst: real.inst.replace('try { Fixes.SpeakerReloadWorldLoad(); } catch (Exception) { }', '') }, tuning],
  ['srl-gate-removed', { ...real, sr: real.sr.replace('if (!Instantiator.kSpeakerReloadFix) return;', '') }, tuning],
  ['srl-needs-clouding', { ...real, sr: real.sr.replace('if (!Instantiator.kSpeakerReloadFix) return;', 'if (!Instantiator.kSpeakerReloadFix || !ShortcutOn("cloudedborn")) return;') }, tuning],
  ['srl-household-skipped', { ...real, sr: real.sr.replace('int p0 = pushed, l0 = listFx;', 'if (MrpScope(lot) == CloudedMasterPushCore.kScopeHousehold) continue; int p0 = pushed, l0 = listFx;') }, tuning],
  ['srl-household-uncounted', { ...real, sr: real.sr.replace('if (lot.Household != null) household++;', '') }, tuning],
  ['srl-own-push', { ...real, mp: real.mp.replace('MrpPushLot(lot, id, ref pushed, ref listFx, ref noMaster);', '') }, tuning],
];
for (const [tag, s, t] of wiringMutants) { if (rules(s, t).length === 0) fail(`wiring mutant ${tag} survived`); else console.log(`PASS wiring mutant ${tag} killed`); }
// branch coverage of the core: each decision wrapped in Cov.B, outcomes seen by the cases (both outcomes of every decision = full)
const COV = `namespace Ts3Fixes { public static class Cov {
  static readonly System.Collections.Generic.Dictionary<string, int> s = new System.Collections.Generic.Dictionary<string, int>();
  static Cov() { System.AppDomain.CurrentDomain.ProcessExit += delegate { var l = new System.Collections.Generic.List<string>(); foreach (var e in s) l.Add(e.Key); System.IO.File.WriteAllText(System.Environment.GetEnvironmentVariable("COV_OUT"), string.Join("\\n", l.ToArray())); }; }
  public static bool B(string id, bool v) { s[id + (v ? ":T" : ":F")] = 1; return v; } } }`;
const decisions: [string, string, string][] = [
  ['nomaster', 'if (!hasMaster || masterGone) return kSkipNoMaster;', 'if (Cov.B("nomaster", !hasMaster || masterGone)) return kSkipNoMaster;'],
  ['add', 'if (!bcWould || (spOn && !spBroken)) return kAdd;', 'if (Cov.B("add", !bcWould || (spOn && !spBroken))) return kAdd;'],
  ['broken', 'return spBroken ? kListFx : kAddDrop;', 'return Cov.B("broken", spBroken) ? kListFx : kAddDrop;'],
  ['bcrule', 'return master && on && !broken && mOn && !mBroken;', 'return Cov.B("bcrule", master && on && !broken && mOn && !mBroken);'],
  ['household', 'if (lotIsActive || lotIsSelected) return kScopeHousehold;', 'if (Cov.B("household", lotIsActive || lotIsSelected)) return kScopeHousehold;'],
  ['later', 'if (noActive && lotHasHh) return kScopeLater;', 'if (Cov.B("later", noActive && lotHasHh)) return kScopeLater;'],
  ['shape', 'if (f.Length != 9 || f[5] != "master=1") return row;', 'if (Cov.B("shape", f.Length != 9 || f[5] != "master=1")) return row;'],
  ['diffsign', 'r.Add((e.Value > 0 ? "-" : "+") + e.Key);', 'r.Add((Cov.B("diffsign", e.Value > 0) ? "-" : "+") + e.Key);'],
];
let ic = core0; for (const [, a, b] of decisions) { if (!ic.includes(a)) throw new Error('cov anchor missing: ' + a); ic = ic.replace(a, b); }
{
  const c = join(out, 'core-cov.cs'), cv = join(out, 'cov.cs'), exe = join(out, 't-cov.exe'), co = join(out, 'cov.txt');
  writeFileSync(c, ic); writeFileSync(cv, COV);
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, TEST, c, cv], { stdio: 'ignore' });
  execFileSync(exe, [], { stdio: 'ignore', env: { ...process.env, COV_OUT: co } });
  const seen = new Set(readFileSync(co, 'utf8').split(/\r?\n/).filter(Boolean));
  const all = decisions.flatMap(([id]) => [id + ':T', id + ':F']), miss = all.filter((x) => !seen.has(x));
  console.log(`${miss.length ? 'FAIL' : 'PASS'} core branch coverage ${all.length - miss.length}/${all.length}${miss.length ? ' missing ' + miss.join(',') : ''}`);
  if (miss.length) bad++;
}
console.log(`mutants: core ${coreMutants.length}, model 1, wiring ${wiringMutants.length}`);
console.log(bad === 0 ? 'cloudedmasterpush run: PASS' : `cloudedmasterpush run: ${bad} FAIL`);
process.exit(bad === 0 ? 0 : 1);
