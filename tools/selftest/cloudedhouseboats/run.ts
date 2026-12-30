// Offline self-check of clouded lever 2 (port + houseboat units, mods/ts3fixes/src/CloudedHouseboatsCore.cs, docs/370 §44).
// Windows (.NET Framework csc).
//   node tools/selftest/cloudedhouseboats/run.ts [--quick]   (--quick: the core test only, the run-mutants check)
import { execFileSync, CSC } from '../csc-shim.ts';
import { killed as kill, testPasses } from '../mutant.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'CloudedHouseboatsTest.cs'), coreFile = join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedHouseboatsCore.cs');
const exe = join(out, 'cloudedhouseboats-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, coreFile], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
if (process.argv.includes('--quick')) process.exit(0);

// glue shape (game DLLs not loadable here): the switch gate, the household-first candidate call, whole-unit marking, the unit
// page-in from CbPageIn, the split check from CbStep, and the pin skip only while the mark's unit set is filled
const src = (f: string) => readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', f), 'utf8').split('\r\n').join('\n');
const glue = src('CloudedHouseboats.cs'), born = src('CloudedBorn.cs'), cen = src('CloudedCensus.cs');
const hbv = readFileSync(join(ROOT, 'native', 'ts3native', 'clouded-hbvis.inl'), 'utf8').split('\r\n').join('\n');
const unit = src('CloudedRecloudUnit.cs'), rc = src('CloudedRecloud.cs'), trig = src('CloudedRecloudTrigger.cs');
const need: [string, string, string][] = [
  [glue, 'Instantiator.kCloudedHouseboats', 'switch gate'],
  [glue, 'if (hh == null) return true;', 'unknown household scope counts as household'],
  [glue, 'CloudedHouseboatsCore.Whole(sHbMembers[r.Unit], k)', 'whole units only'],
  [born, 'if (hbU > 0) return HbPageUnit(id, hbU, why);', 'CbPageIn pages a unit whole'],
  [born, 'HbSplitCheck();', 'split check in live mode'],
  [born, 'if (hbUnit > 0) { HbDefer(hbUnit, lot, st, rowFlags, rowExt); continue; }', 'unit members deferred, not marked alone'],
  [glue, 'CloudedIc.MarkExt(Lo(id), Hi(id), CloudedCore.EnsurePack(r.Ext | CloudedHouseboatsCore.UnitBits(r.Unit), r.St.Gate));', 'unit number in the ext word (docs/370 §55)'],
  [glue, 'UnitOf(CloudedIc.Expect(Lo(id), Hi(id), 5))', 'born unit read from the ext word'],
  [born, 'added += HbMarkUnits(markSp, added);', 'units marked before the mark closes'],
  [glue, 'FpMark(r.Lot, id, markSp);', 'unit rows get the identity basis (docs/370 §145.7)'],
  // docs/394 I-749-12: pairing from the live hull's own port, in both unit gates, and the conflict refusal
  [glue, 'Houseboat hull = HbHullAt(g, hulls, out twoHulls);', 'mark pairs from the live hull'],
  [unit, 'hull = HbHullAt(g, HbLiveHulls(), out twoHulls);', 'unit re-cloud pairs from the live hull'],
  [glue, 'if (!Instantiator.kCloudedHouseboats || hulls == null) return back;', 'pairing behind kCloudedHouseboats'],
  [glue, 'h.GetPortGangway() != g', 'claims read the hull own port'],
  [glue, 'busy, units, twoHulls,', 'mark passes the conflict'],
  [unit, 'busy, 0, twoHulls,', 'unit re-cloud passes the conflict'],
  [cen, 'if (sHbObj.Count > 0 && sHbObj.ContainsKey(g.ObjectId)) continue;', 'hull / gangway pin skip'],
  // docs/370 §174: port household + departure gates in both unit gates, selected Sim, NPC homes exactly as static lots
  [glue, 'HbPortHousehold(dock), hull != null && HbDepartSoon(hull, helmQ));', 'mark passes port household + departure'],
  [unit, 'HbPortHousehold(dock), HbDepartSoon(hull, HbHelmQueued()));', 'unit re-cloud passes port household + departure'],
  [glue, 'Sim sel = PlumbBob.SelectedActor;', 'selected Sim on a houseboat counts'],
  [glue, 'GetField("mNpcMoveAlarmHandle", BindingFlags.NonPublic | BindingFlags.Instance)', 'EA NPC move alarm read'],
  [glue, 'catch (Exception) { known = false; }', 'unreadable alarm = departing'],
  [glue, 'return live && r != CloudedCore.kCloudable && UdOn() && UnloadDesimCore.Lifts(r) ? UdLive(lot, f, vacantOn, r) : r;', 'NPC homes as static: UdLive only live, only for lifted rules'],
  [born, 'r = HbMember(lot, f, vacantOn, r, false);', 'mark: no de-sim'],
  [glue, 'HbMember(lot, f, vacant, r, true)', 'live scan: de-sim as static NPC homes'],
  [unit, 'CloudedIc.Mark(11, Lo(hbId), Hi(hbId), (uint)hId.Value, (uint)(hId.Value >> 32), 0, 0)', 'unit re-cloud captures the live hull for the visual (op 11)'],
  [glue, 'public static string CloudedHouseboatCheck(string op)', 'harness check entry (pairing, ports, depart-soon)'],
  // 0x6FCF50 copies the pose with movaps: the hbvis visual passes 16-byte aligned copies (ClHbv rows sit 8 off; docs/394 T0)
  [hbv, 'alignas(16) DWORD mx[16];', 'aligned pose copy'],
  [hbv, 'CL_T1(CL_VT(c, 0x20), c, mx);', 'deck pose from the aligned copy'],
  [hbv, 'CL_T1(CL_VT(m, 0x20), m, mx);', 'hull pose from the aligned copy'],
  // B5: the in-play trigger takes a unit (docs/handoff/recloud-boats-1224.md)
  [trig, 'RcBegin(RtOp(id, p.UnitHb != 0));', 'trigger queues the unit op'],
  [trig, 'gate = RcUnitGate(port, out g, out hull, out hb);', 'trigger asks the unit gate (household, moving, departing)'],
  [trig, 'if (gate != null) return "unit: " + gate;', 'gate refusal holds the unit'],
  [trig, 'string h = RtLotRefusal(p, hb.LotId);', 'houseboat lot pre-checked (Sims on it)'],
  [trig, 'string why = RtLotRefusal(p, id);', 'port lot pre-checked'],
  [trig, '(sRtPending == id || sRtPendingHb == id)', 'both members follow the trigger rules: a Sim refuses, never de-sim'],
  [trig, '|| RtSeen(hb)) return "unit: houseboat near or in view";', 'houseboat lot unseen and far'],
  [unit, 'UnitKeepsHalf(retry, RtOurs(portId), CbNowUs() - sRcNpcT0)', 'trigger never leaves half out across steps'],
    [unit, 'CbPageIn(portId, "unit ext failed");', 'unmarked port pages back in'],
  [unit, 'return CloudedHouseboatsCore.UndoneAnswer("recloud: " + ul);', 'a paged-back unit is not retried'],
  // docs/370 §78.2 unit re-cloud glue
  [unit, 'RecloudOn() && ShortcutOn("cloudedrecloudunits") && Instantiator.kCloudedHouseboats && ScOn(); }', 'unit re-cloud switch gate (cloudedrecloud + kCloudedHouseboats + save-complete: no save keeps a unit out)'],
  [unit, 'bool hullHh = CloudedHouseboatsCore.HullHousehold(hh == null, owner == null, owner != null && (owner == hh || owner.IsActive));', 'unit re-cloud: unknown scope counts as household (HullHousehold unit-tested in householdexempt)'],
  [unit, 'CloudedHouseboatsCore.Candidate(HbHouseholdSails(),', 'unit re-cloud: household sails first'],
  [unit, 'CloudedIc.PagedExt(Lo(hbId), Hi(hbId), CloudedIc.Expect(Lo(hbId), Hi(hbId), 5) | CloudedHouseboatsCore.UnitBits(unit))', 'unit word on the houseboat page row'],
  [unit, 'CloudedIc.PagedExt(Lo(portId), Hi(portId), CloudedIc.Expect(Lo(portId), Hi(portId), 5) | CloudedHouseboatsCore.UnitBits(unit))', 'unit word on the port page row'],
  [unit, 'sRcHullLotField.SetValue(h, 0UL);', 'hull Dispose cannot delete the houseboat lot'],
  [unit, 'lot.ParentToHouseboat(hull);', 'hull re-parents its lot after page-in'],
  [unit, 'if (RcIsOut(hb.LotId)) return dock;', 'a retry picks the unit whose houseboat lot is already out'],
  [rc, '(lot.IsPortLot() && !HbEmptyPort(lot, kept))', 'only an empty port passes the unit refusal (§217.7)'],
  [rc, 'RcUnitRefusal(lot, rkKept)', 'the refusal sees the keep set'],
  [glue, 'underway, HbHouseholdSails(), HbPortHousehold(dock))', 'empty port: household gates'],
  [glue, 'heading != null && heading.ContainsKey(dock.LotId)', 'empty port: only a boat sent to this lot blocks (§217.7 r2)'],
  [glue, 'i.InteractionDefinition as Helm.MoveToPort.Definition', 'destination read from the queued MoveToPort'],
  [glue, 'catch (Exception) { return null; }', 'unreadable queue = every port blocked'],
  [rc, 'if (RcUnitLifted(lot.LotId)) return null;', 'unit refusal lifted only for the op members'],
  [rc, 'string hullWhy = RcHullsOut(rkDrop);', 'hull detach before the port destroys'],
  [rc, 'RcHullRebind();', 'rebind on page-in'],
  [rc, 'CloudedHouseboatsCore.Fallback(Simulator.GetProxy(og), Simulator.GetProxyPreInit(og))', 'tokens resolve objects paged in but not yet started'],
  [born, 'HlStep();', 'live feed step'],
  [unit, 'if (sHlOp == portId && vis <= 0)', 'live feed refuses without the visual'],
  // docs/370 §206: a live hull whose gangway EA disposed gets its port back after the unit page-in
  [unit, 'sRcHullPort[hId.Value] = portId;', 'unit out remembers the hull and its port'],
  [unit, '            RcHullRepair();', 'RcHullRebind re-pairs the hull first'],
  [unit, 'if (x != null && !x.HasBeenDestroyed && x.GetHouseboat() == hull) g = x;', 'only the gangway that names the hull'],
  [unit, 'hull.SetPortGangway(g);', 'EA SetPortGangway re-pairs both sides'],
  [rc, 'if (op.StartsWith("recloud-unit")) return RcUnitRun(op);', 'unit op dispatch'],
  // repro step 4 of clouded-hbdock-live / clouded-hbsail-live: unknown household counts as owning, owned = the played household's
  [glue, 'if (ah == null) return "cloudedhouseboats: household boats unknown owned=1 home=unknown";', 'household-boat: unknown household owns'],
  [glue, 'if (hb != null && hb.Household == ah) owned++;', 'household-boat: owned test'],
  [glue, '(ah.LotHome != null && ah.LotHome.IsHouseboatLot() ? "boat" : "land")', 'household-boat: home test'],
];
let bad = 0;
for (const [s, n, w] of need) if (!s.includes(n)) { console.log('FAIL glue missing: ' + w); bad++; }
if (bad) process.exit(1);
for (const id of ['clouded-hbdock-live', 'clouded-hbsail-live-h0', 'clouded-hbsail-live-save']) {
  const r = JSON.parse(readFileSync(join(ROOT, 'tools', 'harness', 'repros.json'), 'utf8')).find((x: { id: string }) => x.id === id);
  const m = r?.steps.find((x: { args?: { args?: string[] } }) => x.args?.args?.[0] === 'household-boat')?.mustMatch;
  const hit = (a: string) => !!m && new RegExp(m).test('cloudedhouseboats: household boats ' + a);
  if (!hit('owned=0 home=land') || ['owned=1 home=land', 'owned=10 home=land', 'owned=0 home=boat', 'unknown owned=1 home=unknown'].some(hit)) {
    console.log('FAIL household-boat step of ' + id); process.exit(1);
  }
}
console.log(`glue shape ok (${need.length})`);

// mutations: each must turn the selftest red
const core = readFileSync(coreFile, 'utf8').replace(/\r\n/g, '\n'); // anchors are LF: line-ending agnostic
const mutants: [string, string, string][] = [
  ['half: trigger waits like a harness op', '!UnitUndo(retry && !ours, waitedUs)', '!UnitUndo(retry, waitedUs)'],
  ['household boat allowed', 'if (hull && hullHousehold) return kHouseholdBoat;', ''],
  ['household sails ignored', 'if (householdSails) return kHouseholdSails;', ''],
  ['a full mark table still takes a unit', 'rows + more <= kMarkRows', 'rows < kMarkRows'],
  ['part unit marks', 'members > 0 && markable == members', 'members > 0 && markable > 0'],
  ['split misses one-of-two', 'born > 0 && born < listed', 'born > 0 && born < listed - 1'],
  ['ports not first', 'if (isPort[i]) o[k++] = i;', 'if (!isPort[i]) o[k++] = i;'],
  ['no-row reads as unit', 'ext == ~0u ? 0 :', ''],
  ['unit port lifted before the houseboat lot is out', 'return lot == opPort && hbOut;', 'return lot == opPort;'],
  ['free unit reuses a held number', 'if (x == u) taken = true;', ''],
  ['lone houseboat lot never paged back', 'return !retry || waitedUs >= kUnitRetryUs;', 'return waitedUs >= kUnitRetryUs;'],
  ['two claims pair', 'if (claims > 1) return kPairConflict;', ''],
  ['live claim ignored', 'if (claims == 1) return kPairLive;', ''],
  ['stale back-ref used', 'return backRefLive && !backRefClaimsOther ? kPairBackRef : kPairNone;', 'return backRefLive ? kPairBackRef : kPairNone;'],
  ['conflict clouds', 'if (twoHulls) return kTwoHulls;', ''],
  ['unit op lifts any lot', 'if (lot == 0) return false;', 'if (lot != 0) return true;'],
  // docs/370 §174
  ['household port clouds', 'if (portHousehold) return kPortHousehold;', ''],
  ['departure ignored', 'if (hull && departSoon) return kDepartSoon;', ''],
  ['departure on an empty dock', 'if (hull && departSoon) return kDepartSoon;', 'if (departSoon) return kDepartSoon;'],
  ['port rule after the conflict', 'if (portHousehold) return kPortHousehold;\n            if (twoHulls) return kTwoHulls;', 'if (twoHulls) return kTwoHulls;\n            if (portHousehold) return kPortHousehold;'],
  ['paged-back answer still retries', 'return portAnswer.Replace(" in flight", "").Replace("(retry)", "(undone)");', 'return portAnswer;'],
  ['undone unit cools 30 s', '.Replace("(retry)", "(undone)")', ''],
  ['departure before busy', 'if (hull && busy) return kHullBusy;\n            if (hull && departSoon) return kDepartSoon;', 'if (hull && departSoon) return kDepartSoon;\n            if (hull && busy) return kHullBusy;'],
  ['10-arg overload passes departing', 'unitsSoFar, twoHulls, false, false);', 'unitsSoFar, twoHulls, false, true);'],
  ['queued helm ignored', 'if (helmQueued || !alarmKnown) return true;', 'if (!alarmKnown) return true;'],
  ['unreadable alarm clouds', 'if (helmQueued || !alarmKnown) return true;', 'if (helmQueued) return true;'],
  ['lead off by one', 'alarmMinutes <= kDepartLeadMinutes', 'alarmMinutes < kDepartLeadMinutes'],
  ['vacant boat departs', 'return npcHousehold && alarmArmed', 'return alarmArmed'],
  ['unarmed alarm departs', 'return npcHousehold && alarmArmed && alarmMinutes', 'return npcHousehold && alarmMinutes'],
  ['feed: unknown household', 'return householdKnown && homeSet && live', 'return homeSet && live'],
  ['feed: no home', 'householdKnown && homeSet && live', 'householdKnown && live'],
  ['feed: not live', 'homeSet && live && !jobBusy', 'homeSet && !jobBusy'],
  ['feed: job busy', '!jobBusy && !secondPassBusy', '!secondPassBusy'],
  ['feed: second pass busy', '!jobBusy && !secondPassBusy', '!jobBusy'],
  ['feed: dock near', '!dockNear && !deckNear', '!deckNear'],
  ['feed: deck near', '!dockNear && !deckNear', '!dockNear'],
  ['departure page-in late', 'dueMinute - nowMinute <= kDepart', 'dueMinute - nowMinute < kDepart'],
  ['empty port: kept gangway ignored', 'gangwayKept && ', ''],
  ['empty port: hull ignored', ' && !hull && !twoHulls', ' && !twoHulls'],
  ['empty port: two hulls ignored', ' && !twoHulls && !boatUnderway', ' && !boatUnderway'],
  ['empty port: boat underway ignored', ' && !boatUnderway && !householdSails', ' && !householdSails'],
  ['empty port: household sails ignored', ' && !householdSails && !portHousehold', ' && !portHousehold'],
  ['empty port: household port ignored', ' && !portHousehold;', ';'],
  ['heading: unreadable queue ignored', 'return queueUnreadable || ', 'return '],
  ['heading: unknown destination ignored', ' || destUnknown || ', ' || '],
  ['heading: this port ignored', ' || destIsThisPort || ', ' || '],
  ['heading: moving unbound ignored', ' || movingUnbound;', ';'],
  ['lead shortened', 'kDepartLeadMinutes = 150;', 'kDepartLeadMinutes = 60;'],
  ['rearm floor dropped', 'return left > 1.0 ? (float)left : 0f;', 'return (float)left;'],
  ['rearm floor off by one', 'left > 1.0 ?', 'left > 2.0 ?'],
  ['rearm wrong sign', 'double left = dueMinute - nowMinute; return left', 'double left = nowMinute - dueMinute; return left'],
  ['fallback ignores pre-init', 'return proxy != null ? proxy : preInit;', 'return proxy;'],
  ['fallback pre-init only', 'return proxy != null ? proxy : preInit;', 'return preInit;'],
  ['fallback wrong winner', 'return proxy != null ? proxy : preInit;', 'return preInit != null ? preInit : proxy;'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  if (!core.includes(from)) { console.log('FAIL mutant anchor missing: ' + name); process.exit(1); }
  const mf = join(out, 'CloudedHouseboatsCore.mutant.cs'), me = join(out, 'cloudedhouseboats-mutant.exe');
  writeFileSync(mf, core.replace(from, to));
  if (kill(name, () => {
    execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${me}`, test, mf], { stdio: 'ignore' });
    return testPasses(me, name, 120_000);
  })) killed++;
}
if (killed !== mutants.length) process.exit(1);
console.log(`mutations killed ${killed}/${mutants.length}`);

// the unit op itself: the real RcUnitRun + RcUnitHalfBack text against stubs (UnitRunTest.cs), with mutants on it
{
  const a = unit.indexOf('        static string RcUnitRun(string op)'), b = unit.indexOf('        // RcOut, after OutWrite');
  if (a < 0 || b < a) { console.log('FAIL unit op markers missing'); process.exit(1); }
  const body = unit.slice(a, b), sliced = join(out, 'UnitRun.slice.cs'), ue = join(out, 'cloudedhouseboats-unitrun.exe');
  const run = (code: string, quiet: boolean) => {
    writeFileSync(sliced, 'namespace Ts3Fixes { public static partial class Fixes {\n' + code + '} }\n');
    execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${ue}`, join(import.meta.dirname, 'UnitRunTest.cs'), sliced, coreFile], { stdio: quiet ? 'ignore' : 'inherit' });
    return testPasses(ue, quiet ? 'unit mutant' : '', 120_000);
  };
  if (!run(body, false)) process.exit(1);
  const um: [string, string, string][] = [
    ['success is half-backed', '!whole && sRcUnitHalf', 'sRcUnitHalf'],
    ['never marked whole', 'whole = true;', ''],
    ['whole before the port is marked', 'bool whole = false;', 'bool whole = true;'],
    ['held retry paged back', ' && sRcUnitHalf != hbId', ''],
    ['no half-back at all', 'RcUnitHalfBack(hbId, portId, "unit half")', 'RcUnitHalfBack(0, 0, "unit half")'],
    ['port left out', 'if (portId != 0 && RcIsOut(portId)) CbPageIn(portId, why);', ''],
    ['houseboat lot left out', 'if (RcIsOut(hbId)) CbPageIn(hbId, why);', ''],
    ['houseboat lot first', 'if (portId != 0 && RcIsOut(portId))', 'if (portId != 0 && RcIsOut(hbId)) CbPageIn(hbId, why);\n            if (portId != 0 && RcIsOut(portId))'],
  ];
  for (const [name, from, to] of um) {
    if (!body.includes(from)) { console.log('FAIL mutant anchor missing: ' + name); process.exit(1); }
    if (!kill(name, () => run(body.replace(from, to), true))) process.exit(1);
  }
  console.log(`unit op ok, mutations killed ${um.length}/${um.length}`);
}

// branch coverage of the core (docs/370 §174): every `if (cond)` and every `cond ? a : b` condition is wrapped in a probe that
// records which outcomes the test reached; each outcome is one branch. Both outcomes of every condition must be reached.
export function instrument(src: string): { code: string; n: number } {
  let out = '', i = 0, n = 0;
  const close = (s: string, open: number): number => { let d = 0; for (let j = open; j < s.length; j++) { if (s[j] === '(') d++; else if (s[j] === ')' && --d === 0) return j; } return -1; };
  while (i < src.length) {
    const m = /\bif \(/.exec(src.slice(i));
    if (!m) { out += src.slice(i); break; }
    const open = i + m.index + 3, end = close(src, open);
    out += src.slice(i, open + 1) + `CovProbe.B(${n++}, ${src.slice(open + 1, end)})`;
    i = end;
  }
  // ternaries of the form `return <cond> ? ` on one line (the core's only shape)
  out = out.replace(/return ([^;?\n]+?) \? /g, (_m, c) => `return CovProbe.B(${n++}, ${c}) ? `);
  return { code: out, n };
}
{
  const cov = instrument(core.replace(/^\/\/ mutant:.*$/gm, '')); // marker lines hold `if (` text
  const probe = `static class CovProbe { public static bool[] T = new bool[${cov.n}], F = new bool[${cov.n}];
    static CovProbe() { System.AppDomain.CurrentDomain.ProcessExit += delegate { var b = new System.Text.StringBuilder("COV");
      for (int i = 0; i < T.Length; i++) b.Append(" " + i + (T[i] ? "t" : "") + (F[i] ? "f" : "")); System.Console.WriteLine(b.ToString()); }; }
    public static bool B(int i, bool v) { if (v) T[i] = true; else F[i] = true; return v; } }`;
  const cf = join(out, 'CloudedHouseboatsCore.cov.cs'), pf = join(out, 'CovProbe.cs'), ce = join(out, 'cloudedhouseboats-cov.exe');
  writeFileSync(cf, cov.code); writeFileSync(pf, probe);
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${ce}`, test, cf, pf], { stdio: 'inherit' });
  const line = execFileSync(ce, [], { encoding: 'utf8' }).split(/\r?\n/).find(l => l.startsWith('COV')) || '';
  const probes = line.split(' ').slice(1);
  const hit = probes.reduce((a, p) => a + (p.includes('t') ? 1 : 0) + (p.includes('f') ? 1 : 0), 0);
  const miss = probes.filter(p => !(p.includes('t') && p.includes('f')));
  console.log(`branch coverage ${hit}/${2 * cov.n} (conditions ${cov.n})` + (miss.length ? ' missing: ' + miss.join(' ') : ''));
  if (hit !== 2 * cov.n) process.exit(1);
}
