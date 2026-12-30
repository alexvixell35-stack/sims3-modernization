// Offline self-check of the Play-pick decisions (mods/ts3fixes/src/CloudedPlayPickCore.cs, RC 12-19 lane B bug 1) + wiring by source text + mutants.
// Windows (.NET Framework csc).   node tools/selftest/playpick/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { killed as kill, testPasses } from '../mutant.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'PlayPickTest.cs');
const exe = join(out, 'playpick-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, join(SRC, 'CloudedPlayPickCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });

const fail = (m: string) => { console.log('FAIL ' + m); process.exit(1); };
const rd = (f: string) => readFileSync(join(SRC, f), 'utf8').replace(/\r\n/g, '\n');
const trace = rd('PlayTrace.cs'), shell = rd('CloudedPlayPick.cs'), inst = rd('Instantiator.cs');
if (!inst.includes('[Tunable] public static bool kCloudedPlayPick = true;')) fail('kCloudedPlayPick must exist, default on');
const hook = trace.slice(trace.indexOf('public void PlayExistingHook'), trace.indexOf('public void PlayExistingOrig'));
if (!(hook.indexOf('PlayPickPageIn(lotId, delegate') > 0 && hook.indexOf('PlayPickPageIn(lotId, delegate') < hook.indexOf('PlayExistingOrig(lotId);'))) fail('PlayExistingOrig must run inside the pick (play delegate)');
if (/PlayExistingOrig\(lotId\);[\s\S]*PlayExistingOrig\(lotId\);/.test(hook.slice(0, hook.lastIndexOf('public')))) fail('PlayExistingOrig called twice');
if (!shell.includes('"play pick"') || !shell.includes('Ft4Wake(d, FarSimT4Core.KScope)') || !shell.includes('UdRsMake(d, lot, 1)')) fail('page-in and rebuild paths');
if (!shell.includes('UnloadDesimCore.Reinstate(d.CreatedSim != null, false, CloudedPlayPickCore.HomeOut(CbIndex(lot.LotId) >= 0, asIfIn)')) fail('eligibility from the shared core');
if (!shell.includes('CloudedPlayPickCore.WaitMore(HlBorn(lotId)') || !shell.includes('CmiPage(lotId, "play pick wait")')) fail('deferred page-in wait loop');
// the wait must yield to the game (CbPageIn defers clear only on ScriptTick / CbStep): a task with Simulator.Sleep(0), never a CbNowUs spin
if (!shell.includes('Simulator.AddObject(new LoopTask(delegate { PpWaitThenPlay(') || !/while \([^)]*WaitMore[\s\S]{0,120}\{\s*(?:SaveSleep|Simulator\.Sleep)\(0\);/.test(shell) || shell.includes('CbNowUs')) fail('wait must run in a yielding task');
if (!shell.includes('finally { if (!queued) { FsGoing(lot); play(); } }') || !shell.includes('if (gen != sPpGen || GameStates.IsWorldShuttingDown) return;')) fail('play runs exactly once (inline or after the wait), not after a newer press');
if (!shell.includes('CloudedPlayPickCore.Line(')) fail('queue line');
const rx = /^cloudedborn: play pick lot=0x[0-9A-F]{16} born=[01] paged=[01] made=\d+ left=\d+$/;
if (!rx.test('cloudedborn: play pick lot=0x00000000000000AB born=1 paged=1 made=4 left=0') || rx.test('cloudedborn: play pick lot=0x1 born=1')) fail('regex cases');

const fsw = rd('CloudedFamilySwitch.cs');
if (!shell.includes('CloudedPlayPickCore.Ask(HlBorn(lotId), false);') || !shell.includes('asked && FsAsk(lot)') || !shell.includes('if (CloudedPlayPickCore.MayPlay(asked, after)) { FsGoing(lot); play(); }')) fail('picker asks before play');
if (!fsw.includes('Simulator.CheckYieldingContext(false)') || !fsw.includes('CmiLotIn(lot)') || !fsw.includes('PpMake(id, lot, true)') || !fsw.includes('if (!FsBodyThere(lot)) after = CloudedPlayPickCore.kStay;') || !rd('CloudedMoveIn.cs').includes('finally { ProgressDialog.Close(); }') || !rd('CloudedSaveGuard.cs').includes('if (sFsAccepted.Contains(id)') || !fsw.includes('SaveGameInProgress') || !/finally\s*\{\s*sFsHousehold = 0;/.test(fsw)) fail('edit town switch wiring');
for (const [f, src] of [['picker', shell], ['edit town', fsw]]) if (!(src.indexOf('!FsBodyThere(lot)') > 0 && src.indexOf('!FsBodyThere(lot)') < src.indexOf('FsNote('))) fail(f + ': lot accepted before the body check');
if (!shell.includes('\n                if (!FsBodyThere(lot))') || !shell.includes('asked = true;   // from here')) fail('picker: inline path checks the body, no body never plays');
if (!fsw.includes('new int[] { 0, 1, 2, -1 }')) fail('placement order');
// a throw of ours goes on with a body and a notice, on all three paths; EA's step is outside them
const thr = (f: string, s: string) => f.includes('return CloudedPlayPickCore.GoAfterThrow(no, after) && FsAfterThrow(lot, false);') && s.includes('if (lot != null && !FsAfterThrow(lot, true))') && s.includes('&& gen == sPpGen && FsAfterThrow(lot, true) ? CloudedPlayPickCore.kGo : CloudedPlayPickCore.kStay;') && f.includes('try { if (!FsBodyThere(lot)) return false; }') && f.includes('SgCopyLoaded("switch-threw")');
if (!/born = true;[^\n]*\n\s*born = HlBorn\(lotId\);/.test(shell) || !thr(fsw, shell)) fail('a throw goes on, told');
// no null into EA's ActivateSim: every way to true goes through the body check; the body test is EA's own
if (!fsw.includes('if (!HlBorn(id) && FsHasBody(lot, false)) return true;') || !fsw.includes('PpMake(id, lot, HlBorn(id)); return FsBodyThere(lot); }') || !fsw.includes('CurrentMembers.SimDescriptionList') || !fsw.includes('EaCanBe(DsHasSim(d) && !DsFades(d), d.IsNeverSelectable)') || !fsw.includes('FsPlaceOne(lot, false) || FsHasBody(lot, true) || FsPlaceOne(lot, true)')) fail('EA step gets a body');
if (!/GetSystemTime\(&t\);\n    if \(!end\) return -1;\n    FlushWait\(\);[^\n]*\n    SlimWait\(\);/.test(readFileSync(join(ROOT, 'native', 'ts3native', 'savewrite.cpp'), 'utf8').replace(/\r\n/g, '\n'))) fail('copy of the loaded save waits for the SaveSlim rewrite');
if (!fsw.includes('FsNotice(CloudedPlayPickCore.Failed(') || !fsw.includes('while (CloudedPlayPickCore.NoticeWait(GameStates.IsLiveState') || fsw.split('StyledNotification.Show').length !== 2) fail('a throw is told, and every notice waits for live mode');
if (!shell.includes('catch (Sims3.SimIFace.ResetException) { queued = true; throw; }')) fail('a reset on the inline pick is rethrown and never plays');
if (!fsw.includes('CloudedPlayPickCore.SaveWait(') || !fsw.includes('spots.Add(lot.EntryPoint());')) fail('save during a switch is waited out; lot edge is tried');
if (!shell.includes('CmiSayLoading(lot)') || !shell.includes('CmiFails(lotId) - f0 < 2')) fail('picker: same waiting rule');
if (!fsw.includes('told = true; CmiSay(CloudedPlayPickCore.kSaveWaiting)') || !fsw.includes('FsNotice(CloudedPlayPickCore.SaveStuck(') || !fsw.includes('keep ? 0 : unchecked(')) fail('hanging save: waiting notice, own end text; a kept notice has no age');
// Rodney 2026-12-27: a stuck save or a failed dialog never stops the switch
const goes = (s: string) => s.includes('SaveGameInProgress) { SgCopyLoaded("switch-stuck"); FsNotice(CloudedPlayPickCore.SaveStuck(FsName(lot))); }') && s.includes('FsNotice(CloudedPlayPickCore.AskFailed(FsName(lot))); return true; }');
if (!goes(fsw)) fail('stuck save and failed dialog go on');
for (const [from, to] of [['SgCopyLoaded("switch-stuck"); ', 'after = CloudedPlayPickCore.kStay; '], ['return true; }', 'return false; }']]) if (goes(fsw.replaceAll(from, to))) fail('wiring mutant survived: ' + to);
const srx = /^cloudedborn: family switch lot=0x[0-9A-F]{16} picker=[01] result=(switch|stay|drop)$/;
if (!srx.test('cloudedborn: family switch lot=0x00000000000000AB picker=0 result=switch') || srx.test('cloudedborn: family switch lot=0x1 picker=0 result=switch')) fail('switch regex cases');

const core = rd('CloudedPlayPickCore.cs');
const mutants: [string, string, string][] = [
  ['pet ranks as adult', 'human && teenUp ? 0', 'teenUp ? 0'],
  ['child ranks last', 'human && child ? 1 : 2', 'human && child ? 2 : 2'],
  ['baby placed', 'return baby ? -1 :', 'return false ? -1 :'],
  ['has Sim still acted on', 'if (hasSim) return kNone;', ''],
  ['far held not woken', 'if (farHeld) return kWake;', ''],
  ['not eligible still made', 'return eligible ? kMake : kNone;', 'return kMake;'],
  ['eligible never made', 'return eligible ? kMake : kNone;', 'return kNone;'],
  ['second make after wake', 'return !hasSim && eligible; }\n\n        // Sims we owed', 'return eligible; }\n\n        // Sims we owed'],
  ['away owed', 'public static bool Owed(bool hasSim, bool eligible) { return !hasSim && eligible; }', 'public static bool Owed(bool hasSim, bool eligible) { return !hasSim; }'],
  ['switch ignored', 'return sw && cloudedBorn', 'return cloudedBorn'],
  ['native live ignored', '&& live && lot', '&& lot'],
  ['lot ignored', '&& live && lot;', '&& live;'],
  ['born flag swapped', '" born=" + (born ? 1 : 0)', '" born=" + (born ? 0 : 1)'],
  ['wait ignores born', 'return born && elapsedMs < kCeilingMs;', 'return elapsedMs < kCeilingMs;'],
  ['wait no ceiling', 'return born && elapsedMs < kCeilingMs;', 'return born;'],
  ['ceiling off by one', 'elapsedMs < kCeilingMs;', 'elapsedMs <= kCeilingMs;'],
  ['click never deferred', 'pending ? kClickDrop : kClickDefer', 'kClickRun'],
  ['click queued twice', 'pending ? kClickDrop : kClickDefer', 'kClickDefer'],
  ['notice no ceiling', '&& elapsedMs < kNoticeCeilingMs;', ';'],
  ['quitting asks', 'return stillOut && !quitting;', 'return stillOut;'],
  ['loaded asks', 'return stillOut && !quitting;', 'return !quitting;'],
  ['no means go', '!stillOut || yes ? kGo : kStay', 'true ? kGo : kStay'],
  ['yes ignored', '!stillOut || yes ?', '!stillOut ?'],
  ['quit switches', 'return quitting ? kDrop :', 'return false ? kDrop :'],
  ['save not waited', 'return saving && !quitting', 'return false && !quitting'],
  ['save wait no ceiling', 'return saving && !quitting && elapsedMs < kNoticeCeilingMs;', 'return saving && !quitting;'],
  ['save wait ignores quit', 'return saving && !quitting &&', 'return saving &&'],
  ['ceiling 2 s', 'kCeilingMs = 20000', 'kCeilingMs = 2000'],
  ['arrows always', 'return picker && after == kStay;', 'return after == kStay;'],
  ['loaded lot body checked', 'return hasSim && !neverSelectable;', 'return true;'],
  ['never selectable counts', 'return hasSim && !neverSelectable;', 'return hasSim;'],
  ['away placed first', '(lastResort || (eligible && rank >= 0))', '(lastResort || rank >= 0)'],
  ['baby placed first', '(lastResort || (eligible && rank >= 0))', '(lastResort || eligible)'],
  ['no last resort', '(lastResort || (eligible && rank >= 0))', '(eligible && rank >= 0)'],
  ['dead placed', '&& !gone &&', '&&'],
  ['second body made', 'return !hasSim && !neverSelectable &&', 'return !neverSelectable &&'],
  ['never selectable placed', '!hasSim && !neverSelectable && !gone', '!hasSim && !gone'],
  ['throw overrides No', 'return !saidNo && after == kGo;', 'return after == kGo;'],
  ['throw ignores quit', 'return !saidNo && after == kGo;', 'return !saidNo;'],
  ['left dropped', '" left=" + left', '" left=0"'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  if (!core.includes(from)) fail('mutant anchor missing: ' + name);
  const mf = join(out, 'CloudedPlayPickCore.mutant.cs'), me = join(out, 'playpick-mutant.exe');
  writeFileSync(mf, core.replace(from, to));
  if (kill(name, () => {
    execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${me}`, test, mf], { stdio: 'ignore' });
    return testPasses(me, name, 120_000);
  })) killed++;
}
if (killed !== mutants.length) process.exit(1);
console.log(`mutations killed ${killed}/${mutants.length}`);
