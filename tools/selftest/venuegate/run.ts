// Offline self-check of the R12 venue gate: the pure decision (mods/ts3fixes/src/VenueGateCore.cs), the shape of the hooks
// (CloudedVenueGate.cs: no sleep on the gate path, nothing of ours after EA's body, the household predicate, the fallback switch),
// the wiring (CloudedVenues.cs H1/H2, CloudedSliced.cs, Fixes.ApplyTuned, the switch default, sSmAllowed, CbWorldQuit) and the log line regex.
//   node tools/selftest/venuegate/run.ts [--mutate]
// --mutate: each rule, shape and wiring branch is broken once; every mutant must be caught.
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { REFUSE as RE_REFUSE } from '../../harness/save-stackmap-verdict.ts';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const read = (f: string) => readFileSync(join(SRC, f), 'latin1');

function rules(core: string, tag: string): { ok: boolean; text: string } {
  const coreFile = join(out, `venuegate-core-${tag}.cs`);
  writeFileSync(coreFile, core, 'latin1');
  const exe = join(out, `venuegate-test-${tag}.exe`);
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
    join(import.meta.dirname, 'VenueGateTest.cs'), coreFile], { stdio: 'inherit' });
  try { return { ok: true, text: execFileSync(exe, [], { encoding: 'utf8' }) }; }
  catch (e: any) { return { ok: false, text: String(e.stdout ?? '') }; }
}

function body(s: string, sig: string): string {
  const i = s.indexOf(sig);
  if (i < 0) return '';
  let d = 0;
  const j = s.indexOf('{', i);
  for (let k = j; k < s.length; k++) { if (s[k] === '{') d++; else if (s[k] === '}' && --d === 0) return s.slice(j, k + 1); }
  return '';
}
const SLEEPS = /Simulator\.Sleep|SpiWaitLoaded|TgHold\(|TgTripStart\(|SpiRunHook\(|WaitForExitReason|YieldIfPossible|RunInteractionWithoutCleanup\(\)/;
// the gate's own file: no sleep on the gate path, nothing of ours after EA's body, the household predicate, the switches
export function shape(g: string): string[] {
  const f: string[] = [];
  if (/^\s*#if\b/m.test(g)) f.push('CloudedVenueGate.cs is built: no #if around it');
  const hook = body(g, 'public bool TestHook(');
  if (!hook) f.push('VnTestGate.TestHook missing');
  if (!/return TestOrig\(ii\);\s*\/\/[^\n]*\r?\n\s*\}$/.test(hook)) f.push('TestHook: `return TestOrig(ii);` must be its last statement (nothing of ours after EA\'s body)');
  if (!hook.includes('VgGate(ii, VnLotOf(ii.Target), VenueGateCore.kStageTest)) return false;')) f.push('TestHook: a refusal returns false before EA\'s body');
  if (!/catch \(ResetException\) \{ throw; \}/.test(hook)) f.push('TestHook: a reset passes through');
  for (const fn of ['static int VgDecide(', 'static bool VgGate(', 'static bool VgInsert(', 'static void VgRun(', 'public bool TestHook(']) {
    const b = body(g, fn);
    if (!b) f.push(fn + ' missing');
    else if (SLEEPS.test(b)) f.push(fn + ' must not sleep or wait (a sleeping frame is what the gate must not leave)');
  }
  const dec = body(g, 'static int VgDecide(');
  if (!dec.includes('f.Player = IsPlayerSim(a);')) f.push('VgDecide: scope must be IsPlayerSim (household, selected, unknown)');
  if (/\bHouseholdExempt\(|\bHouseholdLift\(/.test(g)) f.push('a refusal is a cut: HouseholdExempt / HouseholdToo must not decide it');
  if (!dec.includes('f.Linked = !f.Player && HhLinkedNpc(a, ii);')) f.push('VgDecide: an NPC in a household plan counts as household');
  if (!dec.includes('f.TargetPlayer = ts != null && IsPlayerSim(ts);')) f.push('VgDecide: a household target counts as household');
  if (!dec.includes('f.UserDirected = ii.GetPriority().Level >= InteractionPriorityLevel.UserDirected;')) f.push('VgDecide: a player click counts as household');
  if (!dec.includes('VenueGateCore.Decide(f, out why)')) f.push('VgDecide must decide through the core');
  if (!dec.includes('TgState(vl) == TpGateCore.kClouded')) f.push('VgDecide: only a Clouded lot is a far landing (Unloading pages in at Run, no hold)');
  if (!dec.includes('f.Frozen = forced == 1 || FpoOn() && FpoFrozen(vl.LotId);') || !dec.includes('f.Loading = forced == 2 || SpiOn() && SpiLoading(vl.LotId);')) f.push('VgDecide: frozen and Loading read as FpoGate and SpiQueueHook did');
  const gate = body(g, 'static bool VgGate(');
  const hh = gate.indexOf('if (why == VenueGateCore.kWhyHousehold)'), memo = gate.indexOf('sVgMemo.Add(');
  if (hh < 0 || memo < 0 || hh > memo) f.push('VgGate: household scope returns before any refusal');
  if (!gate.includes('if (stage == VenueGateCore.kStageTest) sVgMemo.Done(')) f.push('VgGate: a pass at the test stage ends the streak');
  const apply = body(g, 'static void ApplyVenueGateTuned(');
  if (!apply.includes('if (!Instantiator.kCloudedVenues) return;')) f.push('the gate must sit behind kCloudedVenues');
  const fb = apply.indexOf('if (Instantiator.kCloudedVenueRunGate)'), fbRet = apply.indexOf('return;', fb), tg = apply.indexOf('typeof(VnTestGate)'), rg = apply.indexOf('typeof(VnRunGate)');
  if (fb < 0 || !(rg > fb && rg < fbRet)) f.push('VnRunGate must stay behind its own switch (fallback, off)');
  if (!(tg > fbRet)) f.push('the fallback goes in instead of VnTestGate (one arm or the other)');
  if (!apply.includes('Patch(typeof(InteractionQueue), "RunTest", new Type[] { typeof(InteractionInstance) }, typeof(VnTestGate), "TestHook", "TestOrig")')) f.push('VnTestGate on InteractionQueue.RunTest(InteractionInstance)');
  const run = body(g, 'static void VgRun(');
  if (!run.includes('RcSliceFlushLot(vl, "run");')) f.push('VgRun must flush a frozen or re-clouding lot (the vanilla path)');
  if (!run.includes('if (Instantiator.kCloudedVenueRunGate) return;')) f.push('VgRun: with the fallback on, VnRunGate owns the run stage');
  if (/return (true|false)/.test(run)) f.push('VgRun never refuses');
  const forced = body(g, 'static int VgForced(');
  if (!forced.includes('stage != VenueGateCore.kStageTest')) f.push('harness: the force acts at the test stage only (the insert queues the visit)');
  const hv = body(g, 'static string VgHarness(');
  if (!hv.includes('!UdPlayer(s)') || !hv.includes('!HhLinkedNpc(s, null)')) f.push('harness: never a household, selected, unknown-scope or linked Sim');
  if (!hv.includes('sVgForceKind = queued && kind != 4 ? kind : 0;') || !hv.includes('if (kind != 4 && Instantiator.kCloudedVenueRunGate) return')) f.push('harness: the visit op (fallback arm) never arms a force; the forced ops are off with the fallback');
  return f;
}

// the wiring outside the gate's file
export function wiring(src: { venues: string; fixes: string; sliced: string; inst: string; tuning: string; stack: string; born: string }): string[] {
  const f: string[] = [];
  const vq = body(src.venues, 'public bool InsertHook(InteractionInstance entry, int index)');
  const ins = vq.indexOf('if (VgInsert(entry, vl)) return false;'), fl = vq.indexOf('RcSliceFlushLot(vl, "queue");');
  if (ins < 0 || fl < 0 || ins > fl) f.push('VnQueue.InsertHook: VgInsert refuses before the flush');
  if (/FpoGate\(|SpiQueueHook\(/.test(vq)) f.push('VnQueue.InsertHook: the refusals are the gate\'s (no FpoGate / SpiQueueHook)');
  if (!vq.includes('SpiQueueWant(entry, vl);')) f.push('VnQueue.InsertHook: the household ETA want stays');
  if (/return (true|false);/.test(body(src.sliced, 'static void SpiQueueWant('))) f.push('SpiQueueWant never refuses');
  const av = body(src.venues, 'static void ApplyVnInst()').replace(/\/\/.*$/gm, '');
  if (/VnRunGate|"RunInteractionWithoutCleanup"/.test(av)) f.push('ApplyVnInst must not install VnRunGate (fallback: ApplyVenueGateTuned)');
  if (!body(src.venues, 'public void RunningHook(').includes('VgRun(ii)') || !body(src.venues, 'public bool EnteredHook(').includes('VgRun(ii)')) f.push('VnRun / VnImmediate: page-in and flush through VgRun');
  if (!/^\s*ApplyVnInst\(\);[^\n]*\r?\n\s*ApplyVenueGateTuned\(\);/m.test(src.fixes) || src.fixes.split('ApplyVenueGateTuned();').length !== 2) f.push('ApplyVenueGateTuned runs once, in ApplyTuned right after ApplyVnInst');
  if (!/\[Tunable\] public static bool kCloudedVenueRunGate = false;/.test(src.inst)) f.push('kCloudedVenueRunGate defaults off');
  if (!src.tuning.includes('<kCloudedVenueRunGate value="False" />')) f.push('package tuning: kCloudedVenueRunGate False');
  if (!/typeof\(VnTestGate\), typeof\(VnQueue\)\s*\};/.test(src.stack)) f.push('sSmAllowed: VnTestGate and VnQueue (nothing after the body)');
  if (!body(src.born, 'static void CbWorldQuit(').includes('VgReset();')) f.push('CbWorldQuit: VgReset (the memo ends with its world)');
  if (!src.born.includes('if (op.StartsWith("venuegate")) return VgHarness(op);')) f.push('harness op venuegate');
  return f;
}

let bad = 0;
const fail = (m: string) => { console.log('FAIL ' + m); bad++; };
const core = read('VenueGateCore.cs'), gate = read('CloudedVenueGate.cs').replace(/\r\n/g, '\n');
const rd = (f: string) => read(f).replace(/\r\n/g, '\n');
const W = { venues: rd('CloudedVenues.cs'), fixes: rd('Fixes.cs'), sliced: rd('CloudedSliced.cs'), inst: rd('Instantiator.cs'), stack: rd('SaveStackHooks.cs'), born: rd('CloudedBorn.cs'),
  tuning: readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8') };

const r = rules(core, 'base');
process.stdout.write(r.text.split('\n').filter((l) => !l.startsWith('LINE ')).join('\n'));
if (!r.ok) fail('rules');
for (const m of shape(gate)) fail(m);
for (const m of wiring(W)) fail(m);

// RunTest is not inlined at its 2 callers (docs/293 sec. 2, the game's IL transform inlines only six callee shapes; the interpreter has no
// other inliner [verified: GenerateCode 0xE5DE08-0xE5E3A9]). RunTest's IL (ldarg.1; callvirt IsTargetValid; brfalse.s; ldarg.1; callvirt Test; ret;
// ldc.i4.0; ret = 17 bytes, branch and two callvirts) is none of them; Fixes.Patch refuses a shape that would move a layout (SwapMovesLayout),
// so a future change that makes it inlinable shows as REFUSED, never as a silent miss.
{
  const il = Buffer.from([0x03, 0x6F, 1, 0, 0, 10, 0x2C, 0x07, 0x03, 0x6F, 2, 0, 0, 10, 0x2A, 0x16, 0x2A]);
  const n = il.length;
  const shape = il[0] === 0x2A ? 1 : (n === 6 && il[0] === 0x7E && il[5] === 0x2A) ? 2 : (n === 7 && il[0] === 2 && il[1] === 0x7B && il[6] === 0x2A) ? 3
    : (n === 8 && il[0] === 2 && il[1] === 3 && il[2] === 0x7D && il[7] === 0x2A) ? 4 : (n === 8 && il[0] === 0xFE && il[1] === 0x13 && il[2] === 0x7E && il[7] === 0x2A) ? 5
    : (n === 11 && il[0] === 0x7E && il[5] === 0x7B && il[10] === 0x2A) ? 6 : 0;
  if (shape !== 0) fail('RunTest IL would be inlined (shape ' + shape + ')');
  const fx = W.fixes;
  for (const rule of ['if (il[0] == 0x2A) return 1;', 'if (n == 11 && paramCount == 0 && il[0] == 0x7E && il[5] == 0x7B && il[10] == 0x2A) return 6;', 'return InlineShapeMovesLayout(shape, structField) ? shape : 0;'])
    if (!fx.includes(rule)) fail('Fixes.InlineShape rule changed (RunTest not-inlined proof): ' + rule);
}

// the refusal line, for the repro's logRequire and the verdict
const lines = r.text.split(/\r?\n/).filter((l) => l.startsWith('LINE ')).map((l) => l.slice(5));
// RE_REFUSE is the verdict's own regex (save-stackmap-verdict.ts --gate), tried on the line the C# core writes
const cases: [RegExp, string, boolean][] = [
  [RE_REFUSE, lines[0] ?? '', true],
  [RE_REFUSE, lines[1] ?? '', false],
  [RE_REFUSE, 'venue-gate: pass stage=test why=household sim=Ann Lee simid=0x0908001F82494700 lot=0x6C11001C113080A0 ia=VisitCommunityLot', false],
];
if (lines.length !== 2) fail('expected 2 LINE outputs, got ' + lines.length);
for (const [re, l, want] of cases) if (re.test(l) !== want) fail(`regex ${re} on "${l}" should be ${want}`);

// the repro (tools/harness/repros.json venue-gate-save / -fallback): the harness answers it requires are the ones VgHarness builds,
// and the save comes right after the refusal with savestackdump on
{
  const rp: any[] = JSON.parse(readFileSync(join(ROOT, 'tools', 'harness', 'repros.json'), 'utf8'));
  const pick = rp.find((x) => x.id === 'venue-gate-save'), fb = rp.find((x) => x.id === 'venue-gate-save-fallback');
  if (!pick || !fb) fail('repro venue-gate-save and venue-gate-save-fallback in repros.json');
  else {
    const arm = new RegExp(pick.steps.find((x: any) => x.args?.args?.[0] === 'venuegate frozen')?.mustMatch ?? '^$');
    const visit = new RegExp(fb.steps.find((x: any) => x.args?.args?.[0] === 'venuegate visit')?.mustMatch ?? '^$');
    if (!arm.test('cloudedborn: venuegate armed why=frozen simid=0x0908001F824947A0 lot=0x6C11001C113080A0 queued=True') || !gate.includes('"cloudedborn: venuegate armed why=" + op.Substring(10) + " simid=0x"')) fail('repro: the armed line VgHarness writes');
    if (!visit.test('cloudedborn: venuegate visit simid=0x0908001F824947A0 lot=0x6C11001C113080A0 queued=True fallback=True') || !gate.includes('" queued=" + queued + " fallback=" + Instantiator.kCloudedVenueRunGate')) fail('repro: the visit line VgHarness writes (fallback=True)');
    for (const e of [pick, fb]) {
      const cmds = e.steps.map((x: any) => x.cmd), sv = cmds.indexOf('save_game');
      if (!e.steps.some((x: any) => x.cmd === 'patches' && x.args?.savestackdump === true) || sv < 0 || sv !== cmds.length - 2) fail(`repro ${e.id}: savestackdump on, the save right after the gate step`);
    }
  }
}

if (process.argv.includes('--mutate')) {
  const ruleMut: [string, string, string][] = [
    ['household refused', 'if (HouseholdScope(f)) { why = kWhyHousehold; return kPass; }', ''],
    ['linked NPC not household', 'return f.Player || f.Linked || f.TargetPlayer || f.UserDirected;', 'return f.Player || f.TargetPlayer || f.UserDirected;'],
    ['household target not household', 'return f.Player || f.Linked || f.TargetPlayer || f.UserDirected;', 'return f.Player || f.Linked || f.UserDirected;'],
    ['player click not household', 'return f.Player || f.Linked || f.TargetPlayer || f.UserDirected;', 'return f.Player || f.Linked || f.TargetPlayer;'],
    ['run stage refuses', 'if (f.Stage == kStageRun || f.NoTestStage) { why = kWhyNoTest; return kPageIn; }', 'if (f.NoTestStage) { why = kWhyNoTest; return kPageIn; }'],
    ['no-test run refuses', 'if (f.Stage == kStageRun || f.NoTestStage) { why = kWhyNoTest; return kPageIn; }', 'if (f.Stage == kStageRun) { why = kWhyNoTest; return kPageIn; }'],
    ['loop unbounded', 'if (f.RefusedBefore >= kMaxRefuse) { why = kWhyLoop; return kPageIn; }', ''],
    ['loop cap off by one', 'f.RefusedBefore >= kMaxRefuse', 'f.RefusedBefore > kMaxRefuse'],
    ['frozen passes', 'if (f.Frozen) { why = kWhyFrozen; return kRefuse; }', ''],
    ['loading passes', 'if (f.Loading) { why = kWhyLoading; return kRefuse; }', ''],
    ['insert takes into far', 'if (f.Stage == kStageInsert) { why = kWhyFar; return kPass; }', ''],
    ['switch off still gates', 'if (!f.On) return kPass;', ''],
    ['memo window ignored', 't.RemoveAll(delegate (int m) { return nowMin - m >= kWindowMin; });', ''],
    ['memo unbounded', 'if (mOrder.Count >= kMax) { mBySim.Remove(mOrder[0]); mOrder.RemoveAt(0); }', ''],
    ['memo done ignored', 'if (mBySim.TryGetValue(sim, out l)) l.Remove(lot);', ''],
  ];
  for (const [n, a, b] of ruleMut) {
    if (!core.includes(a)) { fail('mutant anchor missing: ' + n); continue; }
    if (rules(core.replace(a, b), 'mut').ok) fail('mutant survived: ' + n);
    else console.log('mutant caught: ' + n);
  }
  const srcMut: [string, string, string][] = [
    ['scope by HouseholdExempt', 'f.Player = IsPlayerSim(a);', 'f.Player = HouseholdExempt(a);'],
    ['linked NPC dropped', 'f.Linked = !f.Player && HhLinkedNpc(a, ii);', 'f.Linked = false;'],
    ['household target dropped', 'f.TargetPlayer = ts != null && IsPlayerSim(ts);', 'f.TargetPlayer = false;'],
    ['player click dropped', 'f.UserDirected = ii.GetPriority().Level >= InteractionPriorityLevel.UserDirected;', 'f.UserDirected = false;'],
    ['work after EA\'s body', 'return TestOrig(ii);   // last statement', 'bool r = TestOrig(ii); VgRun(ii); return r;   // last statement'],
    ['a wait in the gate', 'Sim a = ii.InstanceActor as Sim;\n            int[] c = PatchCounters();', 'Sim a = ii.InstanceActor as Sim; TgHold(a, vl, "x");\n            int[] c = PatchCounters();'],
    ['the base\'s trip hold in the gate', 'if (!TgFarTake(a, vl, vl.EntryPoint(), "test " + ii.GetType().Name)) return false;', 'if (!TgTripStart(ii, vl)) return false;'],
    ['refusal runs EA\'s body', 'VgGate(ii, VnLotOf(ii.Target), VenueGateCore.kStageTest)) return false;', 'VgGate(ii, VnLotOf(ii.Target), VenueGateCore.kStageTest)) TestOrig(ii);'],
    ['reset swallowed', 'catch (ResetException) { throw; } catch (Exception) { PatchCounters()[kVgBase + kVgErr]++; }\n                return TestOrig', 'catch (Exception) { PatchCounters()[kVgBase + kVgErr]++; }\n                return TestOrig'],
    ['gate without the venue switch', 'if (!Instantiator.kCloudedVenues) return;   // same switch', '   // same switch'],
    ['fallback always on', 'if (Instantiator.kCloudedVenueRunGate)   // fallback', 'if (true)   // fallback'],
    ['fallback beside the test gate', 'RunHook", "RunOrig"), "InteractionInstance.RunInteractionWithoutCleanup");\n                return;', 'RunHook", "RunOrig"), "InteractionInstance.RunInteractionWithoutCleanup");'],
    ['no flush at run', 'RcSliceFlushLot(vl, "run");', ''],
    ['run stage beside the fallback', 'if (Instantiator.kCloudedVenueRunGate) return;\n            Lot vl', 'Lot vl'],
    ['an Unloading lot held as far', 'TgState(vl) == TpGateCore.kClouded', 'TpGateCore.FarState(TgState(vl))'],
    ['household refused after the memo', 'if (why == VenueGateCore.kWhyHousehold)\n            {', 'if (false)\n            {'],
    ['streak never ends', 'if (stage == VenueGateCore.kStageTest) sVgMemo.Done(', 'if (false) sVgMemo.Done('],
    ['harness forces the insert', 'if (sVgForceKind == 0 || stage != VenueGateCore.kStageTest || vl.LotId != sVgForceLot) return 0;', 'if (sVgForceKind == 0 || vl.LotId != sVgForceLot) return 0;'],
    ['harness picks a household Sim', '!UdPlayer(s) && ', ''],
    ['harness picks a linked NPC', ' && !HhLinkedNpc(s, null)', ''],
    ['harness visit arms a force', 'sVgForceKind = queued && kind != 4 ? kind : 0;', 'sVgForceKind = queued ? kind : 0;'],
    ['harness forces with the fallback on', 'if (kind != 4 && Instantiator.kCloudedVenueRunGate) return', 'if (kind == 99) return'],
  ];
  for (const [n, a, b] of srcMut) {
    if (!gate.includes(a)) { fail('mutant anchor missing: ' + n); continue; }
    if (shape(gate.replace(a, b)).length === 0) fail('mutant survived: ' + n);
    else console.log('mutant caught: ' + n);
  }
  const wireMut: [string, keyof typeof W, string, string][] = [
    ['insert refuses after the flush', 'venues', 'if (VgInsert(entry, vl)) return false; RcSliceFlushLot(vl, "queue");', 'RcSliceFlushLot(vl, "queue"); if (VgInsert(entry, vl)) return false;'],
    ['insert never refuses', 'venues', 'if (VgInsert(entry, vl)) return false; ', ''],
    ['old frozen refusal back at insert', 'venues', 'if (VgInsert(entry, vl)) return false;', 'if (VgInsert(entry, vl)) return false; if (FpoGate(vl, entry.InstanceActor as Sim, entry, false)) return false;'],
    ['household ETA want dropped', 'venues', 'SpiQueueWant(entry, vl); ', ''],
    ['run gate back in ApplyVnInst', 'venues', '            TunedLog("kCloudedVenues", Patch(typeof(InteractionQueue), "PushRunningInteraction"', '            TunedLog("kCloudedVenues", Patch(typeof(InteractionInstance), "RunInteractionWithoutCleanup", Type.EmptyTypes, typeof(VnRunGate), "RunHook", "RunOrig"), "x");\n            TunedLog("kCloudedVenues", Patch(typeof(InteractionQueue), "PushRunningInteraction"'],
    ['run stage without the flush', 'venues', 'try { if (ii != null) VgRun(ii); }', 'try { if (ii != null) VnDest(VnLotOf(ii.Target), "run"); }'],
    ['the ETA want refuses again', 'sliced', 'static void SpiQueueWant(InteractionInstance entry, Lot lot)\n        {\n            if (lot == null || !SpiOn()) return;', 'static void SpiQueueWant(InteractionInstance entry, Lot lot)\n        {\n            if (lot == null || !SpiOn()) return false;'],
    ['gate never installed', 'fixes', '            ApplyVenueGateTuned();', '            //'],
    ['fallback default on', 'inst', 'kCloudedVenueRunGate = false;', 'kCloudedVenueRunGate = true;'],
    ['fallback on in the package', 'tuning', '<kCloudedVenueRunGate value="False" />', '<kCloudedVenueRunGate value="True" />'],
    ['test gate not reviewed for the stack map', 'stack', 'typeof(VnTestGate), typeof(VnQueue)', 'typeof(VnQueue)'],
    ['memo outlives its world', 'born', 'RcWorldQuit(); VgReset();', 'RcWorldQuit();'],
  ];
  for (const [n, f, a, b] of wireMut) {
    if (!W[f].includes(a)) { fail('mutant anchor missing: ' + n); continue; }
    if (wiring({ ...W, [f]: W[f].replace(a, b) }).length === 0) fail('mutant survived: ' + n);
    else console.log('mutant caught: ' + n);
  }
}

if (bad) process.exit(1);
console.log('venuegate wiring ok');
