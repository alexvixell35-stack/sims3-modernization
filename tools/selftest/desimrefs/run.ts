// Offline self-check of the dead-reference scrub of removed NPC bodies (mods/ts3fixes/src/DesimRefsCore.cs + DesimRefs.cs,
// docs/handoff/desim-dead-refs-fix-1213.md). Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/desimrefs/run.ts            rules, the field walk, source shape
//   node tools/selftest/desimrefs/run.ts --mutate   each mutation must FAIL (prints which survived; works on a copy)
//   node tools/harness/gate-check.ts --run-mutants mods/ts3fixes/src/DesimRefsCore.cs --check "node tools/selftest/desimrefs/run.ts"   the gate's record (edits the live file)
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { testPasses, once, killed as isKilled } from '../mutant.ts';
import { parseMutants } from '../../harness/run-mutants.ts';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });

function run(core: string, tag: string): boolean {
  const c = join(out, `desimrefs-core${tag}.cs`), exe = join(out, `desimrefs-test${tag}.exe`);
  writeFileSync(c, core);
  // a compile error, start failure, crash or hang throws: never a kill (tools/selftest/mutant.ts)
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'DesimRefsTest.cs'), c], { stdio: tag ? 'ignore' : 'inherit' });
  return testPasses(exe, tag, 60000);
}

const core = readFileSync(join(SRC, 'DesimRefsCore.cs'), 'utf8');
const dh = readFileSync(join(SRC, 'DesimRefs.cs'), 'utf8').replace(/\r\n/g, '\n'),   // pins are written LF; the tree is CRLF on Windows
  ud = readFileSync(join(SRC, 'UnloadDesim.cs'), 'utf8');
const ft = readFileSync(join(SRC, 'FarTake.cs'), 'utf8'), t4 = readFileSync(join(SRC, 'FarSimT4.cs'), 'utf8');
const rc = readFileSync(join(SRC, 'CloudedRecloud.cs'), 'latin1'), fpo = readFileSync(join(SRC, 'CloudedFrozenPageOut.cs'), 'latin1'), urn = readFileSync(join(SRC, 'CloudedIdentityUrn.cs'), 'latin1');
const dsv = readFileSync(join(SRC, 'DesimSave.cs'), 'latin1');
const inst = readFileSync(join(SRC, 'Instantiator.cs'), 'latin1'), fx = readFileSync(join(SRC, 'Fixes.cs'), 'latin1'), born = readFileSync(join(SRC, 'CloudedBorn.cs'), 'latin1');
const body = (src: string, from: string, to: string) => src.slice(src.indexOf(from), src.indexOf(to, src.indexOf(from) + 1));
const fade = body(ud, 'static void UdFade(Sim s)', '\n        }\n');   // to the method's end (the next member differs per branch)
const scrub = body(dh, 'static void DhScrub(Sim s)', 'static void DhTick(bool save)'), tick = body(dh, 'static void DhTick(bool save)', 'static bool DhNames(');
const report = body(dh, 'static void DhReport(', 'static void DhTick(bool save)');
const clean = body(dh, 'static void DhClean()', '// desimsitkeep'), census = dh.slice(dh.indexOf('static string DhCensus()'));
const keeps = body(dh, 'static bool DhKeeps(Sim s)', 'static string DhCensus()');
const dsBefore = dsv.slice(dsv.indexOf('static string DsBeforeSave('));   // DsThrowCleanup above it runs the same pass
const shape: [string, boolean][] = [
  ['switches: both default on (2026-12-13), both mapped', ['kDesimRefs', 'kDesimSitKeep'].every(k => inst.includes(`public static bool ${k} = true;`) && readFileSync(join(SRC, '..', '..', '..', 'tools', 'setup', 'build-fixes.ts'), 'utf8').includes(`<${k} value="True" />`)) && fx.includes('case "desimrefs": return Instantiator.kDesimRefs;') && fx.includes('case "desimsitkeep": return Instantiator.kDesimSitKeep;')],
  ['switch: off = nothing read or cleared at the fade, nothing cleared after the dispose', scrub.indexOf('if (!DhOn()) { DhPendAdd(s, null); return; }') > 0 && scrub.indexOf('if (!DhOn()) { DhPendAdd(s, null); return; }') < scrub.indexOf('UdPlayer(s)') && tick.includes('bool on = DhOn();') && tick.indexOf('if (on)\n') > 0 && tick.indexOf('if (on)\n') < tick.indexOf('DH.Scrub(') && tick.indexOf('DhTimersEnd(hit, ref kept);') < tick.indexOf('DhReport(') && tick.split('DH.Scrub(').length === 3 && tick.split('DhTimersEnd(').length === 2],
  ['gone: a situation that still runs is never written (desimsitkeep keeps the body)', tick.includes('foreach (Situation x in p.Running) if (DhStored(x)) DH.Scrub(x, hit, DhOther, true, ref n, ref kept, null);') && tick.includes('foreach (Situation x in all) if (DhStored(x)) DH.Scrub(x, hit, DhOther, true, ref n, ref kept, null);')],
  ['detection: one DEADREF line per holder field after the dispose, fix on or off, read only', tick.includes('DhReport(s, name, on, player, all, tm);') && tick.indexOf('DhReport(s, name, on, player, all, tm);') > tick.indexOf('DhTimersEnd(') && report.includes('DH.DeadRefLine(fix, player, state, e.Key, e.Value, name)') && report.includes('DH.Scrub(x, hit, false, ref n, ref none, DhStored(x) ? stored : run);') && !report.includes(', true, ref') && !report.includes('RemoveAlarm') && !report.includes('DhNodeTimers(') && tick.includes('if (tm == null) tm = DhNodeTimers(true);   // one alarm walk per pass') && tick.includes('if (timers > 0) tm = null;') && core.includes('public const string kDeadRef = "desimrefs: DEADREF ";')],
  ['switch: the keep rule needs its switch and the stub', dh.includes('static bool DhKeepOn() { return ShortcutOn("desimsitkeep") && UdOn(); }') && dh.includes('if (!DhKeepOn()) return false;')],
  ['fade: the stub scrubs after its scope refusal and before the reset and fade', fade.indexOf('if (UdPlayer(s))') >= 0 && fade.indexOf('if (UdPlayer(s))') < fade.indexOf('DhScrub(s);') && fade.indexOf('DhScrub(s);') < fade.indexOf('s.SetObjectToReset();')],
  ['fade: the far take scrubs before its fade', ft.indexOf('DhScrub(s);') > 0 && ft.indexOf('DhScrub(s);') < ft.indexOf('s.FadeOut(false, true);', ft.indexOf('DhScrub(s);')) && ft.indexOf('if (UdPlayer(s)) { UhCount(UhMust0);') < ft.indexOf('DhScrub(s);')],
  ['fade: the T4 demote scrubs before its destroy', /DhScrub\(s\);[^\n]*\n\s*UdKeepState\(s\);[^\n]*\n\s*(?:FchAtTake\(d\); FbpAtTake\(d\);[^\n]*\n\s*)?s\.Destroy\(\);/.test(t4) && t4.split('s.Destroy();').length === 2],
  ['scope: the scrub asks UdPlayer itself and clears nothing for a household, selected or unknown Sim', scrub.includes('bool player = UdPlayer(s);') && scrub.includes('if (DH.AtFade(true, player) != DH.kClear) { DhAdd(kDhHh, 1); return; }')],
  ['scope: a destroyed object is judged by its description, unreadable = household', dh.includes('return x.HasBeenDestroyed ? IsPlayerDesc(d) : IsPlayerSim(x);') && /if \(d == null\) return true;[\s\S]{0,160}catch \(Exception\) \{ return true; \}/.test(body(dh, 'static bool DhPlayer(Sim x)', 'static FieldInfo sDhGroups'))],
  ['scope: the pass after the dispose asks the scope again (a switch to that family)', tick.includes('bool player = DhPlayer(s);') && tick.includes('DH.AtFade(DhNames(o, s), player)')],
  ['fade: running situations are only read, stored ones written', /if \(DhStored\(x\)\) \{ DH\.Scrub\(x, hit, DhOther, true, ref stored, ref kept, null\); continue; \}\s*int n = 0;\s*DH\.Scrub\(x, hit, false,/.test(scrub)],
  ['stored: off EA\'s list or exited; unreadable = EA\'s', dh.includes('return r != null && DH.Stored(!r.SituationExited && Situation.sAllSituations.Contains(r));') && /catch \(Exception\) \{ return false; \}   \/\/ unreadable: EA's/.test(dh)],
  ['stored: a root that cannot be read is EA\'s (never written)', dh.includes('catch (Exception) { return null; }   // unreadable: DhStored answers') && dh.includes('return r != null && DH.Stored(!r.SituationExited && Situation.sAllSituations.Contains(r));')],
  ['scope: every write names the other side (a household Sim as key, pair partner or interaction party keeps the entry)', dh.split('DhOther, true, ref').length === 5 && !/DH\.Scrub\(\w+, \w+, true, ref/.test(dh) && dh.split('return DhGuard(o, DH.AtFade(DhNames(o, s), ').length === 3 && dh.includes('return DhGuard(ii, a != DH.kLeave ? a : DhDeadSim(ii.Target as Sim));') && dh.includes('return (a != null && DhPlayer(a)) || (t != null && DhPlayer(t)) ? DH.kHousehold : DH.kLeave;') && dh.includes('if (x != null) return DhPlayer(x) ? DH.kHousehold : DH.kLeave;')],
  ['timers: ended through EA\'s RemoveAlarm, only by the orphan rule', dh.includes('if (!DH.OrphanTimer(true, t.HasOwner, a == DH.kClear)) continue;') && dh.includes('AlarmManager.Global.RemoveAlarm(t.Handle);') && dh.indexOf('if (a == DH.kHousehold) { kept++; continue; }') < dh.indexOf('AlarmManager.Global.RemoveAlarm(t.Handle);')],
  ['clean: once per load, live mode, an active household, no save or travel', tick.includes('if (!save && on && sDhCleanDue && sCbWorldStarted && Household.ActiveHousehold != null && GameStates.IsLiveState && !GameStates.IsTravelling && !SaveInProgress())') && dh.includes('sDhCleanDue = true;') && ud.includes('DsReset(); DhReset();')],
  ['clean: destroyed objects only, stored situations only', clean.includes('if (DhStored(x)) { stored++; DH.Scrub(x, DhDead, DhOther, true, ref n, ref kept, null); }') && dh.includes('return x == null || !x.HasBeenDestroyed ? DH.kLeave : DH.AtClean(true, DhPlayer(x));')],
  ['tick: polled each frame with the stub\'s tick', /try \{ DhTick\(\); \}[^\n]*\n\s*(try \{ DsHouseholdTick\(\); \}[^\n]*\n\s*)?UhTick\(\);/.test(ud)],
  ['keep: asked where the stub decides who is odd', ud.includes('|| UdTied(s) || DhKeeps(s);') && dh.includes('if (!DH.KeepsBody(true, false, !root.SituationExited, root is GroupInteractionSituation, n > 0)) continue;')],
  // S1 (docs/51 sec. 852): the pass after EA's dispose is a save step too
  // 4c79de256: the drain's sleep lets a destroyed save task's ResetException through, so the pin names that catch too
  ['save S1: DsBeforeSave runs the pass after its drain and before any Sim is made, and cannot fail the save', /try \{ if \(!CanYield\(\)\) break; SaveSleep\(0\); \} catch \(Sims3\.SimIFace\.ResetException\) \{ throw; \} catch \(Exception\) \{ break; \}\s*\n\s*try \{ DhTick\(true\); \} catch \(Exception x\) \{ ShortcutLog\("desimrefs: save pass threw " \+ x\.GetType\(\)\.Name\); \}/.test(dsv) && dsBefore.indexOf('DhTick(true);') < dsBefore.indexOf('UD.SaveMake(') && dsBefore.indexOf('DhTick(true);') > dsBefore.indexOf('if (!DsDoomed(e.Value.D)) s.Destroy();') && dsBefore.split('DhTick(').length === 2 && dsv.split('DhTick(').length === 3 && /static void DsThrowCleanup\(\)\s*\{\s*try \{ DhTick\(true\); \}/.test(dsv)],
  ['save S1: in a save the load clean never runs and the pass stops at its budget', tick.includes('if (!save && on && sDhCleanDue && sCbWorldStarted') && tick.includes('if (save && !DH.SaveStep(done, (CbNowUs() - now) / 1000.0)) break;') && tick.indexOf('if (save && !DH.SaveStep(') < tick.indexOf('sDhPending.RemoveAt(i);') && /done\+\+;/.test(tick) && dh.includes('static void DhTick() { DhTick(false); }')],
  ['save S2: the scope of a destroyed body is asked through IsPlayerDesc (no active household = household), and a household answer never writes', tick.includes('bool player = DhPlayer(s);') && tick.includes('return DhGuard(o, DH.AtFade(DhNames(o, s), player));') && body(dh, 'static int DhTimersEnd(', '\n        }\n').indexOf('if (a == DH.kHousehold) { kept++; continue; }') < body(dh, 'static int DhTimersEnd(', '\n        }\n').indexOf('RemoveAlarm')],
  // K2 (docs/51 sec. 852): every path of ours that removes an NPC body asks the keep rule
  ['keep K2: the far take (unload, arrival guard, teleport gate) asks after its rule and before any side effect', ft.includes('if (DhKeeps(s)) { UhCount(UhRefExcl); refuse = UD.kRefExcl; return FarTake.Refused; }') && ft.indexOf('if (DhKeeps(s)) {') > ft.indexOf('if (UdPlayer(s)) { UhCount(UhMust0);') && ft.indexOf('if (DhKeeps(s)) {') < ft.indexOf('UhTake t = new UhTake();')],
  ['keep K2: the T4 demote asks on the frame it would demote', /if \(why == T4\.ROk && DhKeeps\(s\)\) why = T4\.RExcl;[^\n]*\n\s*if \(why == T4\.ROk\) \{ Ft4Demote\(s, id, now\); break; \}/.test(t4)],
  ['keep K2: the walk-off asks again at its end', ud.includes('if (alive && !player && UnloadDesimCore.WalkStep((now - w.T0) / 1000.0, true, false, unseen, w.Failed) != UnloadDesimCore.kWait && (DhKeeps(w.S) || UdNoReturn(w.S))) player = true;') && !ud.includes('if (alive && !player && DhKeeps(w.S)) player = true;')
    && ud.indexOf('&& (DhKeeps(w.S) || UdNoReturn(w.S))) player = true;') < ud.indexOf('int r = UnloadDesimCore.WalkStep((now - w.T0) / 1000.0, alive, player, unseen, w.Failed);')],   // cand-review-1213 F-B: only on the frame the body would go
  ['keep K2: the re-cloud route fade and the frozen page-out user fade ask before their cancel', /if \(UdTied\(x\.S\)\) \{ if \(x\.Reach\) return [^\n]*\n\s*if \(!RecloudCore\.RouteCancelsKeeper\(x\.Household, UhOn\(\)\) && DhKeeps\(x\.S\)\) \{ if \(x\.Reach\) return "a Sim a running situation names routes to the lot:"/.test(rc) && rc.indexOf('DhKeeps(x.S)) { if (x.Reach) return') < rc.indexOf('UdFade(x.S);') && /if \(UdTied\(u\)\) return [^\n]*\n\s*if \(DhKeeps\(u\)\) return "a Sim a running situation names uses "/.test(fpo) && fpo.indexOf('if (DhKeeps(u)) return') < fpo.indexOf('UdFade(u);')],
  ['keep K2: the urn ghost asks before its fade', urn.includes('if (alive && !player && CloudedIdentityCore.GhostStep(true, false, onScreen, waited, kCiGhostCeilingS) == CloudedIdentityCore.kGhostDesim && DhKeeps(w.G)) player = true;') && !urn.includes('if (alive && !player && DhKeeps(w.G)) player = true;') && urn.indexOf('DhKeeps(w.G)') < urn.indexOf('UdFade(w.G);')],   // F-B: only on the frame the ghost would go
  ['keep K2: the stub fades a Sim from six call sites only, each named above or reached through UdOdd (a new one must ask the keep rule and be added here)', readdirSync(SRC).filter(f => f.endsWith('.cs')).map(f => readFileSync(join(SRC, f), 'latin1').split(/UdFade\(\w+(?:\.\w+)?\);/).length - 1).reduce((a, b) => a + b, 0) === 6 && ud.split(/UdFade\(\w+(?:\.\w+)?\);/).length === 3 && /!player && UdOdd\(s, carriers\)/.test(readFileSync(join(SRC, 'CloudedHousehold.cs'), 'latin1'))],
  ['keep K2 cost: situations that can keep nobody are not read, the scan stops at the cap and keeps', keeps.includes('if (root == null || !DH.KeepsBody(true, false, !root.SituationExited, root is GroupInteractionSituation, true)) continue;') && keeps.indexOf('if (DH.KeepCapHit(scanned++)) return DhKept(s, now, ') > keeps.indexOf('root is GroupInteractionSituation, true)) continue;') && keeps.indexOf('if (DH.KeepCapHit(scanned++))') < keeps.indexOf('DH.Scrub(c, hit, false,')],
  ['keep K2 cost: only a kept answer is remembered, and the memo goes with the world', keeps.includes('if (DH.KeepMemo(sDhKeepAt.TryGetValue(s, out at), (now - at) / 1e6)) return true;') && dh.split('sDhKeepAt[s] = now;').length === 2 && body(dh, 'static bool DhKept(', '\n        }\n').includes('sDhKeepAt[s] = now;') && /static void DhReset\(\) \{[^\n]*sDhKeepAt\.Clear\(\);/.test(dh)],
  ['keep: unreadable = keeps its body', /catch \(Exception\) \{ DhAdd\(kDhErrors, 1\); return true; \}/.test(body(dh, 'static bool DhKeeps(Sim s)', 'static string DhCensus()'))],
  ['census: read only, both switches may be off, wired as a harness op', !census.includes(', true, ref') && !census.includes('RemoveAlarm') && !census.includes('if (!DhOn()') && born.includes('if (op == "desimrefs") return DhCensus();')],
  ['counters: the reserved block', dh.includes('const int kDh = 9345;') && dh.includes('static readonly int[] sDhN = new int[10];')],
  ['no save data: nothing persistable, no save hook', !/Persistable|SaveGame|sSaveBarrier|SbRunOnce|CslPageIn/.test(dh.replace(/^\s*\/\/.*$/gm, ''))],
];
let bad = 0;
for (const [name, ok] of shape) if (!ok) { bad++; console.log('FAIL shape: ' + name); }

// The mutants are the `// mutant:` marker lines of DesimRefsCore.cs (one list; gate-check.ts --run-mutants runs the same ones).
const mutants: [string, string, string][] = parseMutants(core).mutants.map(m => [m.name, m.from, m.to]);
const lf = core.replace(/\r\n/g, '\n').split('\n').filter(l => !/^\s*\/\/ mutant:/.test(l)).join('\n');   // marker lines never hold the code text
if (process.argv.includes('--mutate')) {
  let survived = 0;
  for (const [name, from, to] of mutants) {
    if (!isKilled(name, () => run(once(lf, from, to), '-mut'))) survived++;
  }
  console.log(`desimrefs mutants: ${mutants.length - survived}/${mutants.length} killed`);
  process.exit(survived ? 1 : 0);
}
for (const [name, from] of mutants) if (lf.split(from).length !== 2) { bad++; console.log('FAIL mutant text not unique: ' + name); }
if (mutants.length < 34 || parseMutants(core).errors.length) { bad++; console.log('FAIL mutant markers: ' + mutants.length + ' read, ' + parseMutants(core).errors.join('; ')); }
const ok = run(core, '');
console.log(`desimrefs shape: ${shape.length - bad}/${shape.length} ok, ${mutants.length} mutants listed`);
process.exit(ok && !bad ? 0 : 1);
