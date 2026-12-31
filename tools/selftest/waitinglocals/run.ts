// Save-unsafe hook frames (tools/waiting-hook-locals.ts, docs/1041, docs/51 section 873).
//  1. Planted fixture (Planted.cs, plain csc): every Bad* kind (class local, closure, delegate, enumerator, argument, evaluation-stack
//     value, struct holding a class, generic of ours, transitive caller) must fail; Ok*/NotAHook must pass; an allow line with a proof
//     clears AllowedLocal, one without a proof is itself an error.
//  2. Real Ts3Fixes.dll: discovery over every *Orig caller; a method NOT in known-offenders.txt with a finding fails (ratchet).
//   node tools/selftest/waitinglocals/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { existsSync, mkdirSync, readdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { loadStandalone, methodLocals } from '../../managed-callgraph.ts';
import { callSites, check, discoverSet, stableType } from '../../waiting-hook-locals.ts';
import { analyze } from '../../waiting-hook-sleep.ts';
import type { Index } from '../../managed-callgraph.ts';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest-waitinglocals');
mkdirSync(out, { recursive: true });
execFileSync(CSC, ['/nologo', '/target:library', '/optimize+', '/langversion:5', '/out:' + join(out, 'Planted.dll'), join(import.meta.dirname, 'Planted.cs')], { stdio: 'pipe' });
const fail = (w: string) => { console.error('FAIL ' + w); process.exit(1); };
const pa = loadStandalone(join(out, 'Planted.dll'), 'Ts3Fixes');
const ALLOW = 'allow Ts3Fixes.Planted::AllowedLocal Ts3Fixes.OwnC # fixture: proof that this frame is never saved asleep\n';
const r = check(pa, ALLOW);
const hit = (n: string) => r.violations.some((v) => v.includes('Planted::' + n + '('));
for (const n of ['BadLocalClass', 'BadClosure', 'BadDelegate', 'BadEnumerator', 'BadIEnumerator', 'BadArg', 'BadStack', 'BadStruct1', 'BadPlainStruct', 'BadGeneric', 'BadTransitiveOuter']) if (!hit(n)) fail('planted offender not found: ' + n + '\n' + r.violations.join('\n'));
for (const n of ['OkPlain', 'OkEnumerator', 'OkDictEnumerator', 'NotAHook', 'AllowedLocal', 'BadTransitiveInner']) if (hit(n)) fail('clean method flagged: ' + n);
// BadClosure above: Planted has one display class with plain fields only if the compiler merges none, so it needs a second one.
const oc = (n: string) => r.violations.filter((v) => v.includes(n + '('));
if (oc('PlantedOneClosure::Ok').some((v) => /closure/.test(v))) fail('a lone closure with plain fields flagged');
if (!oc('PlantedOneBadClosure::Bad').some((v) => /local .*DisplayClass.*closure/.test(v))) fail('a lone closure with a field of ours not found');
if (!oc('PlantedClosureAndIterator::Bad').some((v) => /local .*DisplayClass.*closure/.test(v))) fail('a closure beside an iterator class passed as lone');
// a route plan is a sleep point of its own: its destination local and its callers' locals count
for (const n of ['BadDestination', 'BadCaller']) if (!r.violations.some((v) => v.includes('PlantedRoute::' + n + '('))) fail('route plan frame not found: ' + n);
if (r.violations.some((v) => v.includes('PlantedRoute::OkRoute('))) fail('a frame with only the Route flagged');
// slot classes: the stub is named O; the list local fails, the number passes, and the new hook is really in the checked set
const checkedIds = discoverSet(pa).map((m) => m.id);
for (const s of ['RhSProm', 'RhSLjn', 'RhSLj']) {
  if (!r.violations.some((v) => v.includes('Old' + s + '::H('))) fail('slot hook with a list not found: ' + s);
  if (!checkedIds.some((id) => id.includes('New' + s + '::H('))) fail('slot hook not checked: ' + s);
  if (r.violations.some((v) => v.includes('New' + s + '::'))) fail('slot hook with a number flagged: ' + s);
}
// a helper that sleeps for a hook: the old gate shape is found, the token shape passes
const hh = (n: string) => r.violations.some((v) => v.includes('PlantedHelper::' + n + '('));
if (!hh('OldGate')) fail('sleeping helper with closures not found\n' + r.violations.join('\n'));
if (hh('NewGate') || hh('NewHook')) fail('sleeping helper with plain values flagged');
if (!r.violations.some((v) => /BadStack.*stack/.test(v))) fail('BadStack must be found as an evaluation-stack value');
if (!r.violations.some((v) => /BadArg.*arg/.test(v))) fail('BadArg must be found as an argument');
if (!check(pa, 'allow Ts3Fixes.Planted::AllowedLocal Ts3Fixes.OwnC\n').violations.some((v) => /proof is required/.test(v))) fail('an allow line without a proof must fail');
if (!check(pa, ALLOW + 'allow Ts3Fixes.Nope::X T # a stale entry that matches nothing\n').violations.some((v) => /matches nothing/.test(v))) fail('a stale allow line must fail');

// A baseline entry without a finding fails; one with a finding passes.
{
  const stale = (ids: Iterable<string>) => check(pa, ALLOW, new Set(ids)).violations.filter((v) => v.includes('(stale'));
  if (stale(r.bad).length) fail('a known offender with a finding reported stale');
  if (!stale([...r.bad, 'Ts3Fixes.Planted::AllowedLocal()']).some((v) => v.includes('AllowedLocal'))) fail('a stale known offender must fail');
}

// Closure allow lines match by method + closure class, not by the compiler's number (it shifts with unrelated code).
{
  const cv = r.violations.filter((v) => v.includes('Planted::BadClosure(')).join('\n');
  const ct = /local (\S+<>c__DisplayClass\S*) \(closure/.exec(cv)?.[1];
  if (!ct) fail('closure type of BadClosure not found: ' + cv);
  const shifted = ct!.replace(/DisplayClass[0-9a-f]+/, 'DisplayClass9999');
  const p = ' # fixture: proof that this frame is never saved asleep';
  const hits = (txt: string) => check(pa, txt).violations.some((v) => v.includes('Planted::BadClosure(') && v.includes('(closure'));
  if (hits('allow Ts3Fixes.Planted::BadClosure ' + shifted + p)) fail('a shifted closure number must still match its allow line');
  if (!hits('allow Ts3Fixes.Planted::BadDelegate ' + ct + p)) fail('a closure in another method must not match');
  if (stableType('A+<>c__DisplayClass12_3') !== stableType('A+<>c__DisplayClass7') || stableType('A+<>c__DisplayClass3eb') !== stableType('A+<>c__DisplayClass3c0')) fail('stableType');
}

// The same for the method id of a lambda (class and lambda number); one normalized id for two methods or two types fails.
{
  const p = ' # fixture: proof that this frame is never saved asleep';
  const of = (n: string) => r.violations.filter((v) => v.includes('<' + n + '>b__') && v.includes(': this '));
  const shift = (s: string) => s.replace(/DisplayClass[0-9a-f]+(_\d+)?/g, 'DisplayClass9999').replace(/>b__[0-9a-f]+(_\d+)?/g, '>b__9998');
  const line = (v: string) => { const m = /^(\S+?)\(\S*: this (\S+) \(/.exec(v)!; return 'allow ' + shift(m[1]) + ' ' + shift(m[2]) + p; };
  if (of('LamOne').length !== 1 || of('LamTwo').length !== 2) fail('planted lambdas not found: ' + r.violations.join('\n'));
  const one = check(pa, line(of('LamOne')[0]));
  if (one.violations.some((v) => v.includes('LamOne'))) fail('a shifted lambda id must still match its allow line:\n' + one.violations.join('\n'));
  const two = check(pa, line(of('LamTwo')[0])).violations;
  if (!two.some((v) => /LamTwo.*ambiguous, matches 2 method/.test(v))) fail('an id matching two lambdas must fail as ambiguous:\n' + two.join('\n'));
  if (two.filter((v) => v.includes('<LamTwo>b__') && v.includes(': this ')).length !== 2) fail('an ambiguous line must allow nothing');
  const tt = check(pa, 'allow Ts3Fixes.PlantedLambdas::TwoTypes( Ts3Fixes.PlantedLambdas+<>c__DisplayClass1' + p).violations;
  if (!tt.some((v) => /TwoTypes.*ambiguous, matches 1 method\(s\) and 2 type/.test(v))) fail('a type matching two closure classes must fail as ambiguous:\n' + tt.join('\n'));
  // `x2`: one line for exactly two closure classes of one method; one class more or fewer fails and allows nothing.
  const counted = (n: string) => check(pa, 'allow Ts3Fixes.PlantedLambdas::TwoTypes( Ts3Fixes.PlantedLambdas+<>c__DisplayClass1 ' + n + p).violations.filter((v) => v.includes('TwoTypes') && /\(closure|ambiguous/.test(v));
  if (counted('x2').length) fail('x2 must cover two closure classes:\n' + counted('x2').join('\n'));
  for (const n of ['x1', 'x3']) { const v = counted(n); if (!v.some((l) => /ambiguous, matches 1 method\(s\) and 2 type/.test(l)) || v.length < 3) fail(n + ' on two closure classes must fail and allow nothing:\n' + v.join('\n')); }
  if (!check(pa, shift('allow Ts3Fixes.PlantedLambdas+<>c__DisplayClass1::<Gone>b__2 Ts3Fixes.OwnC') + p).violations.some((v) => /matches nothing/.test(v))) fail('a stale numbered line must still be reported');
}

// Sleep triage (tools/waiting-hook-sleep.ts) on a synthetic callgraph: direct sleep, sleep through an override, no sleep, unresolved call.
{
  const K = ['call', 'cv', 'virt', 'iface', 'ifaceN', 'newobj', 'dlg', 'dinv', 'cons'];
  const rec = (k: string, f: number, c: [number, string][]) => ({ k, a: 0, f, c: c.flatMap(([t, kd]) => [t, K.indexOf(kd)]), fr: [], fw: [], sr: [], sw: [] });
  const fx: Index = { version: 1, asms: [{ name: 'Sims3Fake', mvid: '' }], kinds: K, fields: [], stats: {}, methods: [
    rec('Sims3.SimIFace.Simulator::Sleep(float)', 0, []),
    rec('Sims3.Fake.Game::DirectOrig()', 0, [[0, 'call']]),
    rec('Sims3.Fake.Game::ViaOverrideOrig()', 0x40, []),
    rec('Sims3.Fake.Game::ViaOverrideImpl()', 0x40, [[0, 'call']]),
    rec('Sims3.Fake.Game::LeafOrig()', 0, []),
    rec('Sims3.Fake.Game::DelegatingOrig()', 0, [[0, 'dinv']]),
  ] };
  const sl = analyze(pa, fx, true, (d) => (d === 2 ? [3] : [])).results;
  const cls = (n: string) => sl.find((r) => r.id.includes('PlantedSleep::' + n + '('))?.cls;
  for (const [n, want] of [['SleepDirect', 'yes'], ['SleepViaOverride', 'yes'], ['NoSleep', 'no'], ['Unresolved', 'unknown'], ['OwnStubNoSite', 'unknown'], ['OwnSlotStub', 'unknown']] as const) if (cls(n) !== want) fail(`sleep triage ${n}: want ${want}, got ${cls(n)}`);
}


// Why our plain Tasks (StuckWatchdog, every LoopTask, ...) need no allow line (docs/1043 G5) [verified in the decompiled scripts]:
// Simulator.AddObject(ITask) hands a plain Task to native code with no ScriptProxy; the only way a task state is written is
// LoadSaveManager.SaveObjectStack, which returns -1 unless Simulator.GetProxy (= GetTask as IScriptProxy) finds a ScriptProxy, and
// TaskStateCollection.AddTaskState has no other caller (TestTaskSave is a test entry). So a frame of a plain Task is never saved.
// That fails the day we start an object the game DOES save: an IScriptLogic / ScriptObject / OneShotFunction of ours (a ScriptProxy
// the lot's group walks, ScriptObjectGroup.PreSave -> ISaveScriptObjectStack). Only the listed test logic is allowed.
// mutant: add 'class ZzMut : IScriptLogic {}' to any ts3fixes source other than ErrorTrapLoop.cs -> the check above must fail (killed 2026-12-20)
{
  const SAVED_KIND = /:\s*(?:[\w.]+\s*,\s*)*(?:IScriptLogic|ISaveScriptObjectStack|ScriptObject)\b|new\s+(?:Sims3\.Gameplay\.)?OneShotFunction(?:WithName)?\s*\(|\bStartOneShotFunction\s*\(/;
  const OK = new Set(['ErrorTrapLoop.cs']); // ErrLoopTestLogic: test-only (errortraploop), never attached to a lot group
  // read 2026-12-28: each delegate is an EA method on an EA object, nothing of ours captured (EA writes the one-shot with it)
  const SHOTS = ['owner.StartOneShotFunction(pc.TriggerLeaveEffect, GameObject.OneShotFunctionDisposeFlag.OnReset);',
    'Simulator.AddObject(new OneShotFunction((Function)Fixes.Bind(typeof(Function), r, BodyOn(r.GetType(), end))));', 'Simulator.AddObject(new OneShotFunction(new Function(ss.Exit)));'];
  const src = join(ROOT, 'mods', 'ts3fixes', 'src');
  const bad = readdirSync(src).filter((f) => f.endsWith('.cs') && !OK.has(f) && readFileSync(join(src, f), 'utf8').split(/\r?\n/).some((l) => !/^\s*\/\//.test(l) && SAVED_KIND.test(l) && !SHOTS.includes(l.split('//')[0].trim())));
  if (bad.length) fail('a class of ours the game can SAVE (IScriptLogic / ScriptObject / OneShotFunction) in ' + bad.join(', ') + ': its sleeping frames are written, so every value in them must be saveable (plain Tasks are never saved, docs/1043 G5); fix like the SaveHold hooks or extend this check with the reason');
}

const dir = join(out, 'real');
mkdirSync(dir, { recursive: true });
// TS3_FIXES_DLL: check an already built DLL (of this source) instead of compiling one
const dll = process.env.TS3_FIXES_DLL ?? join(dir, 'Ts3Fixes.dll');
if (!process.env.TS3_FIXES_DLL) execFileSync('node', [join(ROOT, 'tools', 'setup', 'build-fixes.ts')], { cwd: ROOT, env: { ...process.env, TS3_BUILD_DIR: dir }, stdio: 'pipe', maxBuffer: 1 << 28 });
const a = loadStandalone(dll, 'Ts3Fixes');
const base = new Set(readFileSync(join(import.meta.dirname, 'known-offenders.txt'), 'utf8').split(/\r?\n/).filter((l) => l && !l.startsWith('#')));
const real = check(a, readFileSync(join(import.meta.dirname, 'waiting-hooks.txt'), 'utf8'), base);
// Fixed families (docs/handoff/sleepers-triage-1225.md): checked before the ratchet, so another red method does not hide them.
const back = real.violations.filter((v) => /::(FpIdle|FpTryPark|UfGhostTick|UfGhostStep|UfGhostSnap|UfFinishPlace|VpYield(?=\(\))|VpFindBefore)\(/.test(v));
if (back.length) fail('a fixed sleeping frame holds an unsaveable value again:\n' + back.join('\n'));
// Record gone after the wait (a load): no placement, and the tick says "record gone".
{
  const s = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'UnseenFallback.cs'), 'utf8');
  const fn = (n: string) => s.slice(s.indexOf(' ' + n + '('), s.indexOf('\n        }', s.indexOf(' ' + n + '(')));
  for (const n of ['UfGhostStep', 'UfGhostSnap']) if (!/TgRefuse\(.*!UfGhostPlaced\([\s\S]*PlaceSim\(/.test(fn(n))) fail(n + ': the record must be fetched again after TgRefuse and before PlaceSim');
  if (!/UfGhostStep\([\s\S]*if \(UfGhostGone\(gh\)\) return 2;[\s\S]*UfGhostSnap\([\s\S]*UfGhostGone\(gh\) \? 2 : 1/.test(fn('UfGhostTick'))) fail('UfGhostTick: a record gone after a wait must answer 2');
}
// EaCheck stands in for EA's routable check and needs the game to run: hold its two guards in the source.
{
  const src = (f: string) => readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', f), 'utf8');
  if (!/sRoutableForeign = check != null && !L3Ok\(check\) && !OwnSwap\(check\);/.test(src('FewerPlans.cs')) || !/static bool EaCheck\([^)]*\)\s*\{\s*if \(sRoutableForeign\) return [^;]*RoutableOrig\(lot, pos\);/.test(src('SpotEdgeMemo.cs'))) fail("EaCheck: another mod's hook on the routable check must be detected and called");
  if (!/static bool EaGoodStart\([^)]*\)\s*\{\s*if \(lot == null \|\| lot\.Corners == null\) return false;/.test(src('SpotEdgeMemo.cs'))) fail('EaCheck: a null lot or null corners must answer false, as EA does');
}
// Route plan frames (docs/handoff/route-frames-1228.md groups A and B): no type of ours at all, plain structs and enums included,
// as local (compiler temporaries too), argument, `this` or evaluation-stack value. A save with such a name needs our mod.
{
  const STRICT = ['RouteBackoffHook::PlanHook', 'RouteBackoffHook::ReplanHook', 'RouteBackoffHook::PlanFromPointHook', 'RouteBackoffHook::ReplanFromPointHook',
    'RouteBackoffHook::UfPlan', 'RouteBackoffHook::UfPlanBody', 'RouteBackoffHook::PlanBackoffBody', 'RouteBackoffHook::PlanFailRepeat',
    'RouteBackoffHook::AsyncWait', 'RouteBackoffHook::StepAside'].map((n) => '+' + n)
    .concat('::SafeSpot', '::BplSpot', '::SemRoutable', '+FarthestLotHook::FarthestHook', '+RoutableCacheHook::RoutableCheck',
    // group D4 (docs/handoff/route-frames-d4-1228.md); a leading :: is a method of Fixes itself
    '::WhsBegin', '::WhsNear', '::SjcBegin2', '+BkRouteHook::RouteHook', '::BkRouteT', '::SnfTryJoin', '::SnrAfterPlan', '+PeBreakHook::RunHook',
    '::FrPlan', '::FrNear', '::FrSteps', '::FcpPickTile',
    // group D (docs/handoff/route-frames-d-1228.md)
    '::BuBegin', '::BuBeginKey', '::BuApproachRest', '::BuOutPre', '::SrGraceEnd', '::UnProbe', '::UnBegin', '::UnBeginKey', '::UnAfterKey', '+BuRouteHook::UnEnd',
    '+BuRouteHook::RouteHook', '+BuRouteHook::RouteEnded', '+BuRouteHook::RouteBlocked', '+BuRouteHook::RouteStuck', '::LiveMeta',
    // group D part 2: reach assist, reach door, reach use, social reach, view lenient
    '::RaResolveRest', '::RaNear', '::RaNearRing', '::RaPlacesPlan', '::RuNearPlan', '::RuPlace', '::RuFirePlan', '::RuBegin', '::SrNearPlan', '::SrBegin', '::VlPlace', '::VlBegin', '::RdNearPlaces');
  const bad: string[] = [], canSleep = discoverSet(a);
  for (const n of STRICT) {
    const ms = a.methods.filter((m) => m.id.includes('Ts3Fixes.Fixes' + n + '('));
    if (!ms.length) fail('strict route frame method not found: ' + n);
    for (const m of ms) {
      const at = (what: string, t: string) => { if (/Ts3Fixes\./.test(t)) bad.push(`${m.id}: ${what} ${t}`); };
      methodLocals(m).forEach((t, i) => at('local ' + i, t));
      // a hook-class parameter is the game's object passed on as `this` (SemRoutable, LiveMeta): the value is EA's type, and the
      // class name is already in the saved stack as the caller's method class
      at('signature', m.id.slice(m.id.indexOf('(')).replace(/Ts3Fixes\.Fixes\+(RoutableCacheHook|AutMetaHook),/, ''));
      // `this` is not listed: a hook runs on the game's Route object, the declared class is only in the method reference
      // one call site each: a second one plans twice and leaves the first token held
      const names = callSites(a, m).map((c) => c.calleeName);
      for (const one of ['BuBeginKey', 'UnBeginKey', 'UnAfterKey', 'UnProbe', 'PlanToPointRadialRange'])
        if (names.filter((x) => x === one).length > 1) bad.push(`${m.id}: calls ${one} more than once`);
      // stack values count only below a call that can sleep (as waiting-hook-locals inspect)
      for (const c of callSites(a, m)) if (/Orig$/.test(c.calleeName) || /Simulator::Sleep\(/.test(c.callee) || canSleep.some((x) => c.callee.startsWith(x.id))) c.stack.slice(0, Math.max(0, c.stack.length - c.consumed)).forEach((t) => at('stack', t));
    }
  }
  if (bad.length) fail('a type of ours in a route plan frame that can sleep, or a doubled call:\n' + [...new Set(bad)].join('\n'));
}
if (real.violations.length) fail('new save-unsafe hook frame(s) (fix, or allow-list with a proof in waiting-hooks.txt) or stale list line(s):\n' + real.violations.join('\n'));

// Group C (same rule): the rabbit hole entry, the dance floor steps, the stand-and-wait cycle, the prank run, and their callers.
{
  const STRICT = ['Fixes::PdAfterFail', 'Fixes+MbRunHook::RunHook', 'Fixes::FrPlan', 'Fixes::FrNear', 'Fixes::FrSteps', 'Fixes::FcpPickTile', 'Fixes::LswFind', 'Fixes+LswExitHook::ExitHook', 'Fixes::LswCheck', 'Fixes::BtwGiveUp', 'Fixes::FpWait', 'Fixes+RheEnterHook::EnterHook', 'Fixes::DfGuard', 'Fixes::DfFind', 'Fixes::SwfCycle', 'Fixes+SwfObstacleHook::CycleHook', 'Fixes+BPdHook::RunHook'];
  const bad: string[] = [];
  for (const n of STRICT) {
    const ms = a.methods.filter((m) => m.id.includes('Ts3Fixes.' + n + '('));
    if (!ms.length) fail('strict group C method not found: ' + n);
    for (const m of ms) {
      const at = (what: string, t: string) => { if (/Ts3Fixes\./.test(t)) bad.push(`${m.id}: ${what} ${t}`); };
      methodLocals(m).forEach((t, i) => at('local ' + i, t));
      at('signature', m.id.slice(m.id.indexOf('(')));
      for (const c of callSites(a, m)) {
        c.stack.slice(0, Math.max(0, c.stack.length - c.consumed)).forEach((t) => at('stack', t));
        // the invoked delegate is consumed by the call but stays live as the callee's `this`; DfNearFn only returns a list
        if (/::Invoke\(/.test(c.callee) && !/DfNearFn/.test(c.callee)) at('delegate', c.callee);
      }
    }
  }
  if (bad.length) fail('a type of ours in a group C frame that can sleep:\n' + [...new Set(bad)].join('\n'));
}
// Allow lines "# no-sleep <hash>" are proofs from the sleep triage: recompute from the real DLL and the callgraph index; stale = fail.
const GC = process.env.TS3_GAME_COPY ?? join(ROOT, 'game-copy');   // a worktree has none: point at the main checkout's
const IDX = join(GC, 'analysis', 'callgraph', 'index.json');
const nsl = readFileSync(join(import.meta.dirname, 'waiting-hooks.txt'), 'utf8').split(/\r?\n/).map((l) => /^allow (\S+) \S+ # no-sleep ([0-9a-f]{10}):/.exec(l)).filter((x): x is RegExpExecArray => !!x);
if (nsl.length && !existsSync(IDX) || nsl.length && !existsSync(join(GC, 'assemblies'))) console.log(`note: ${nsl.length} no-sleep proofs not re-verified (callgraph index or game assemblies absent)`);
else if (nsl.length) {
  const res = new Map(analyze(a, JSON.parse(readFileSync(IDX, 'utf8')) as Index).results.map((r) => [r.id, r]));
  const stale = nsl.filter((x) => { const r = res.get(x[1]); return !r || r.cls !== 'no' || r.hash !== x[2]; });
  if (stale.length) fail('stale no-sleep proof(s) (code or callgraph changed; rerun node tools/waiting-hook-sleep.ts <dll> --emit-allow):\n' + stale.map((x) => x[1]).join('\n'));
}
// Callee report (tools/waiting-hook-callees.ts): needs the callgraph index; closure callees are not in the checked set, no Orig stubs, only methods with findings, class yes carries a witness callee.
if (existsSync(IDX)) {
  const co = execFileSync('node', [join(ROOT, 'tools', 'waiting-hook-callees.ts'), dll], { cwd: join(GC, '..'), encoding: 'utf8', maxBuffer: 1 << 28 }).split(/\r?\n/);
  const m0 = /^set (\d+) closure-callees (\d+)$/.exec(co[0] ?? '');
  if (!m0 || +m0[1] < 100 || +m0[2] < 100) fail('waiting-hook-callees header: ' + co[0]);
  const rows = co.slice(2).filter((l) => l).map((l) => l.split('\t'));
  const inSet = new Set(discoverSet(a).map((m: any) => m.id));
  if (!rows.some((r) => r[0] === 'yes')) fail('waiting-hook-callees found no yes callee (conservative class)');
  for (const r of rows) {
    if (!r[2]) fail('waiting-hook-callees row without a finding: ' + r[1]);
    if (inSet.has(r[1])) fail('waiting-hook-callees lists a checked-set method as a callee: ' + r[1]);
    if (/Orig\(/.test(r[1])) fail('waiting-hook-callees lists an Orig stub: ' + r[1]);
    if (r[0] === 'yes' && (!r[3] || r[3].includes('('))) fail('waiting-hook-callees yes row needs a witness callee without a signature: ' + r[1]);
  }
}
console.log(`waitinglocals ok: planted kinds found, ${real.checked.length} real methods checked, ${real.known.length} known (known-offenders.txt: ${base.size}), ${real.allowed.length} allowed`);
