// Offline self-check of the save fixes from the 12-22 design audit: each case cuts the shipped method, throws or races at
// the point the audit row names, and its mutants (the old code) must fail.   node tools/selftest/saveaudit/run.ts
import { behaviour, check, failures, fix, method, src, swap, wiring } from './lib.ts';

// ---- A3: a throw during the re-cloud detach never leaves a container emptied, and the lot is booked as out ----
const rc = fix('CloudedRecloud.cs');
const a3 = method(rc, 'static int RcDetach(') + '\n' + method(rc, 'static void RcEmpty(');
behaviour('a3-detach', (body) => `using System; using System.Collections.Generic; using System.Reflection;
class InventoryStack {} class Inventory { Dictionary<uint, InventoryStack> mItems = new Dictionary<uint, InventoryStack>(); public object CommodityInteractionMap = new object();
  public Inventory() { mItems[1] = new InventoryStack(); } public bool Full { get { return mItems.Count == 1 && CommodityInteractionMap != null; } } public bool Empty { get { return mItems.Count == 0 && CommodityInteractionMap == null; } } }
class Obj { public bool Throws, Out; public void UnParent() { if (Throws) throw new Exception("slot"); Out = true; } }
class RcKept { public int Kind; public Obj Item = new Obj(); public ulong Container; }
static class RecloudCore { public const int kKeptSlotted = 1; }
static class T {
  static FieldInfo sRcItemsField; static Dictionary<ulong, Inventory> sInv = new Dictionary<ulong, Inventory>();
  static Inventory RcContainerInventory(ulong id) { Inventory i; sInv.TryGetValue(id, out i); return i; }
  ${body}
  static RcKept K(ulong c) { RcKept k = new RcKept(); k.Container = c; return k; }
  static RcKept S(bool throws) { RcKept k = new RcKept(); k.Kind = 1; k.Item.Throws = throws; return k; }
  static bool Detach(List<RcKept> l, List<Inventory> e) { try { RcDetach(l, e); return true; } catch (Exception) { return false; } }
  static int Main() {
    sInv[1] = new Inventory(); sInv[2] = new Inventory();
    List<Inventory> e = new List<Inventory>();
    if (Detach(new List<RcKept> { K(1), K(9) }, e) || !sInv[1].Full) return 1;          // second container gone
    if (Detach(new List<RcKept> { K(1), S(false), S(true) }, e) || !sInv[1].Full) return 2;   // UnParent throws after one item
    e.Clear(); RcKept s = S(false);
    if (RcDetach(new List<RcKept> { K(1), K(1), s, K(2) }, e) != 4 || e.Count != 2 || !s.Item.Out || !sInv[1].Full || !sInv[2].Full) return 3;
    RcEmpty(e);
    return sInv[1].Empty && sInv[2].Empty ? 0 : 4;
  }
}`, a3, [['empty-first', swap(a3, 'empty.Add(inv);', 'empty.Add(inv); sRcItemsField.SetValue(inv, new Dictionary<uint, InventoryStack>()); inv.CommodityInteractionMap = null;')]]);

wiring('a3-drop', (s: string) => {
  const e: string[] = [], o = s.slice(s.indexOf('rc = CloudedIc.OutWrite('), s.indexOf('// ---- sliced drop'));
  const rec = o.indexOf('sl.Before = before;'), t = o.indexOf('string dropFail = null;'), hull = o.indexOf('RcHullsOut(rkDrop)'), ring = o.indexOf('RcRingStart(sl);'), emp = o.indexOf('RcEmpty(empty);'), c = o.indexOf('catch (Exception x)\n            {\n                sRcDamaged = true;'), book = o.indexOf('RcDropThrew(sl, x);\n            }');
  if (!(rec > 0 && t > rec && hull > t)) e.push('the drop record is whole before the first step that can throw');
  if (!(ring > t && emp > ring && c > emp && book > c)) e.push('the inventories are emptied last inside the try, whose catch books the lot as out');
  if (o.slice(emp + 'RcEmpty(empty);'.length, c).replace(/\/\/.*|[\s}]/g, '') !== '') e.push('nothing runs after the emptying');
  return e;
}, rc, [
  ['no-book', swap(rc, 'RcDropThrew(sl, x);\n            }', '}')],
  ['empty-early', swap(swap(rc, 'RcEmpty(empty);   //', '//'), 'sl.Detached = RcDetach(kept, empty);', 'sl.Detached = RcDetach(kept, empty); RcEmpty(empty);')],
]);

// what SbRun names beside its own logic: a per-save object, the name guard and the gate's words
const runStubs = (pageInFirst: boolean) => `delegate bool SbOwnFn();
static class Instantiator { public static bool kCloudedSavePageInFirst = ${pageInFirst}; }
static class SepKept { public static bool Refuses(string name, Predicate<string> there) { return false; } }
class SaveRun { public static SaveRun Cur = new SaveRun(), Move; public string NoPageIn; public bool MoveCancel; public bool sSgKeepOld, sSgKept, sSgMoveFailed; public void SepJoin(ulong task) { }
  public static int Yield() { return 0; } public static void Back(int y) {}
  public void MoveBegin(ulong task) { MoveCancel = true; Move = this; } }`;
const runMembers = `static bool SgNewNameFollows(string k) { return true; } static string sCnAsked, sCnName; static int sCnAttempt;
  static bool CnThere(string n) { return true; } static void CnApply(string n, bool gone) {} static bool CnOn() { return false; } static bool HhbOn() { return false; } static bool ShortcutOn(string s) { return false; }
  static void SgNotice(string s) {} static ulong sSgMoveRedo;`;
const guardStub = (ignored: string) => `static class CloudedSaveGuardCore { public static string File(string s) { return s; } public const string kMove = "move", kGame = "game", kBusyNotice = "busy", kHold = "hold"; public static string ForKind(string kind, string text) { return text; } public static bool Told(string kind) { return kind == kGame; } public static bool MoveCancels, TargetGone; public static bool Ignored(bool travel, string k) { return ${ignored}; } }`;
const simStub = (body: string) => `static class Simulator { public struct Task { public ulong Value; } public static Task CurrentTask { get { return new Task(); } } ${body} }`;

// ---- G2-2: a failed save is written again only when native says backup and copy were never entered ----
const two = method(fix('CloudedSaveBarrier.cs'), 'static uint SbRunTwice(');
// the real redo gate (docs/1001 §10, native says OUR carry write broke) is cut from CloudedCarryCore.cs, not stubbed
const core = fix('CloudedCarryCore.cs');
const gate = ['bool BrokeKnown(', 'bool RedoAllowed(', 'bool Redo(', 'bool RedoRefused(', 'string BrokeName(', 'bool RedoWrite('].map((n) => method(core, 'public static ' + n)).join('\n');
behaviour('g22-redo', (body) => `using System;
static class CloudedCarryCore { ${gate} }
static class SaveBarrierCore { public delegate uint Write(); }
delegate bool SbOwnFn();
static class CloudedIc { public static int V = 3; public static uint A = 1; public static int Version() { return V; } public static uint PageInCost(int w) { if (A == 9) throw new Exception(); return w == 101 ? A : 0; } }
static class T {
  static bool sCarryRedo; static int writes, refused;
  static void ShortcutLog(string s) {} static void DiagLine(string s) {} static int CslDeferCount() { return 0; } static void CarryRedoRefuse(uint r, int carried, int broke) { refused++; }
  static int Broke = 1;
  static uint SbRunOnce(bool travel, string kind, SaveBarrierCore.Write w, SbOwnFn own, out int carried, out int broke) { carried = 1; broke = Broke; return w(); }
  ${body}
  static int Run(int ver, uint answer) { writes = 0; CloudedIc.V = ver; CloudedIc.A = answer; SbRunTwice(false, "save", delegate { writes++; return 16; }, null); return writes; }
  // native says the break was EA's own (0) or does not know (-1): one write, the refusal is booked; our break (1) books none
  static int Main() { return Run(3, 1) == 2 && refused == 0 && Run(3, 0) == 1 && Run(3, 9) == 1 && Run(2, 1) == 1 && refused == 0 && NotOurs(0) == 1 && refused == 1 && NotOurs(-1) == 1 && refused == 2 ? 0 : 1; }
  static int NotOurs(int b) { Broke = b; return Run(3, 1); }
}`, two, [['retry-always', swap(two, 'bool untouched = false;', 'bool untouched = true;')], ['throw-retries', swap(two, 'catch (Exception) { }', 'catch (Exception) { untouched = true; }')],
  ['refusal-unbooked', swap(two, '{ CarryRedoRefuse(r, carried, broke); return r; }', '{ return r; }')], ['refusal-skipped', swap(two, 'if (CloudedCarryCore.RedoRefused(travel, carried, r, broke)) {', 'if (false) {')]]);
wiring('g22-native', (s: string[]) => {
  const e: string[] = [];
  if (!s[0].includes('static inline int SaveNotReplaced() { return ts3native_counters.saveReady && g_st.spanEnd < 0; }')) e.push('no hooks or a step entered = not untouched');
  for (const h of ['SaveBackupHook(', 'SaveCopyHook(', 'SaveFinalHook(']) if (!method(s[0], 'static DWORD __fastcall ' + h).includes('SaveSpanEnd();')) e.push(h + ' does not mark the entry');
  if (!s[1].includes('what == 101 ? (DWORD)SaveNotReplaced()')) e.push('op 101 not answered');
  return e;
}, [src('native/ts3native/savewrite.cpp'), src('native/ts3native/clouded.cpp')], [
  ['copy-unmarked', [swap(src('native/ts3native/savewrite.cpp'), 'static DWORD __fastcall SaveCopyHook(', 'static DWORD __fastcall SaveCopyHook(int skip) {} static void Old('), src('native/ts3native/clouded.cpp')]],
  ['no-op', [src('native/ts3native/savewrite.cpp'), swap(src('native/ts3native/clouded.cpp'), 'what == 101 ? (DWORD)SaveNotReplaced() : ', '')]],
]);


// ---- F1: a second save refused at the gate leaves the running town-move save's flags alone ----
const sbs = fix('CloudedSaveBarrier.cs');
const f1 = method(sbs, 'static uint SbRun(bool travel');
behaviour('f1-gate', (body) => `using System;
${guardStub('travel || k == kMove')}
static class SaveBarrierCore { public delegate uint Write(); }
${simStub('public static void Sleep(int n) {}')}
${runStubs(false)}
namespace Sims3.SimIFace { public class ResetException : Exception {} }
${method(sbs, 'public static class SaveGate')}
static class T {
  static bool sSbTravel, sSaveBarrier, sSbDead; static void SaveThaw() {}
  ${runMembers}
  static bool ThOn() { return true; } static bool ThTry(string k) { return true; }
  static string SgNoPageInTake(string k, string n) { return null; } static bool SbLent() { return false; } static bool SbBusy() { return SaveGate.Busy(Environment.TickCount); } static bool SbHung(string kind, int t0) { return false; }
  static void ShortcutLog(string s) {} static void DiagLine(string s) {}
  static ulong sSbRelisted; static void SbLateRetry(bool t, string k, string a) {} static bool SbSaveOff() { return false; } static void SbOwe(string kind, string n) {} static bool SbLate() { return false; } static string SbNewFile(string a) { return null; } static void SbBusyTell(string k, string n, bool a, bool f) {} static string SbAsked() { return null; } static void SbDestroyed(string k, string w) {}
  static uint SbRunRedo(bool travel, string kind, SaveBarrierCore.Write w, SbOwnFn own) { return w(); }
  static void SbWait(string kind, int t0, bool queued, string asked) {} static void SbQueue(string kind, string asked) {}
  ${body}
  ${method(sbs, 'static uint SbOver(')}
  static int Main() {
    bool ran = false;
    uint r = SbRun(false, "move", delegate {
      uint second = SbRun(false, "save", delegate { ran = true; return 0; });
      return second == 11 && CloudedSaveGuardCore.MoveCancels && SaveRun.Move.MoveCancel ? 16u : 0u; });
    return r == 16 && !ran && SaveRun.Move.MoveCancel ? 0 : 1;
  }
}`, f1, [['flags-before-gate', swap(f1, 'int t0 = System.Environment.TickCount;', 'int t0 = System.Environment.TickCount; CloudedSaveGuardCore.MoveCancels = kind == "move";')]]);

// ---- F6: the parked urns are attached again right before the write ----
const snap = method(sbs, 'static void SbSnapshot(');
behaviour('f6-urns', (body) => `using System; using System.Collections.Generic;
static class CloudedSaveGuardCore { public static string UrnGoneNotice(int n) { return "gone " + n; } public const string kHold = "hold"; }
static class LotManager { public static object GetLot(ulong id) { return null; } }
static class T {
  static int attached; static Dictionary<ulong, List<string>> sRcSaved = new Dictionary<ulong, List<string>>();
  // the owner/workplace ids go back first, once a save: counted, and nothing of the snapshot may run ahead of it
  static int ids, early; static void RhHhSaveIds() { ids++; }
  static void CslAlarmBackRaw(bool a, string b) { if (ids == 0) early++; } static bool CbLive() { return false; } static void CbClock() {} static void CbSaveSnapTake() {}
  static void CslStageStep(string k) {} static bool ScOn() { return false; } static int CbIndex(ulong id) { return -1; }
  static void BuSaveAttach() { attached++; } static void ShortcutLog(string s) {}
  ${body}
  static int Main() { SbSnapshot(false, "save", new List<ulong>()); int a = attached, once = ids; SbSnapshot(false, "hold", new List<ulong>()); return a == 1 && attached == 1 && once == 1 && ids == 2 && early == 0 ? 0 : 1; }
}`, snap, [['no-attach', swap(snap, 'try { BuSaveAttach(); }', 'try { }')], ['hold-attaches', swap(snap, 'if (kind != CloudedSaveGuardCore.kHold) try', 'try')],
  ['no-ids', swap(snap, 'try { RhHhSaveIds(); }', 'try { }')], ['ids-late', swap(swap(snap, 'try { RhHhSaveIds(); }', 'try { }'), 'CslStageStep(kind);', 'CslStageStep(kind); RhHhSaveIds();')]]);

// ---- G1-1: a long check drain keeps the save gate alive ----
const flush = method(fix('CloudedBorn.cs'), 'static int CbSaveFlush(bool travel, bool first)');
const g1stubs = (body: string, main: string) => `using System; using System.Collections.Generic;
namespace Sims3.SimIFace { public class ResetException : Exception {} }
class Lot {} class ObjectGuid {} class Dict : Dictionary<ObjectGuid, bool> {}
class SaveRun { public static int Yield() { return 0; } public static void Back(int y) {} }
class CbCheck { public ulong Id; public bool Replayed, Replaying, PreStart; public uint Flags; public int ReplayFail; public List<ObjectGuid> Dropped; public Dictionary<ObjectGuid, bool> WbdPre; }
static class LotManager { public static Lot GetLot(ulong id) { return new Lot(); } }
static class Simulator { public static Exception Boom; public static void Sleep(int n) { if (Boom != null) throw Boom; } }
static class GameStates { public static bool IsEditTownState; }
static class CloudedCore { public static bool SaveDrainMore(bool t, int pending, int frames) { return pending > 0 && frames < 3; } public static bool SaveForceReplay(bool inWorld, bool replayed) { return inWorld && !replayed; } }
static class T {
  static readonly List<CbCheck> sCbChecks = new List<CbCheck>(); static readonly Dictionary<ObjectGuid, bool> sCbWbdOurs = new Dictionary<ObjectGuid, bool>(), sCbWbdForeign = new Dictionary<ObjectGuid, bool>();
  static bool sCbFreezeChecks, sCbWorldStarted; static int sCdOwn, alive, replays; static Dictionary<ulong, bool> sCbEnsureHeld = new Dictionary<ulong, bool>();
  static Action<ulong> onReplay = delegate { };
  static void WalkHandSave() {} static void CiTreeWatchLog(string s) {} static void CtsTick() {} static void CbEnsureLate(string s, bool b) {} static bool CbLive() { return true; }
  static long CbNowUs() { return 0; } static void CbWbdNote(Dictionary<ObjectGuid, bool> a, Dictionary<ObjectGuid, bool> b) {} static void SbAlive() { alive++; } static void SaveSleep(uint t) { Simulator.Sleep((int)t); }
  static List<ObjectGuid> CbDropArchTwins(Lot l, ulong id) { return null; } static int CbWorldStartReplay(Lot l, uint f) { replays++; onReplay((ulong)f); return 0; }
  static int cwt; static void CwtReplay(Lot l) { cwt++; }
  static int CbWbdLateKill(Lot l, CbCheck k) { return 0; } static int CbWbdSweep() { return 0; } static void ShortcutLog(string s) { Console.WriteLine(s); } static void CbDiag(string s) {}
  static CbCheck K(uint id) { CbCheck k = new CbCheck(); k.Id = id; k.Flags = id; sCbChecks.Add(k); return k; }
  ${body}
  static int Main() { ${main} }
}`;
behaviour('g11-alive', (body) => g1stubs(body, 'K(1); CbSaveFlush(false, true); return alive == 3 ? 0 : 1;'), flush, [['no-alive', swap(flush, 'SbAlive(); SaveSleep', 'SaveSleep')]]);

// born rows flushed by a save get the world-type step too (CbRunChecks does); a pre-start lot had EA's own
behaviour('flush-cwt', (body) => g1stubs(body, 'K(1); K(2).PreStart = true; CbSaveFlush(false, true); return replays == 1 && cwt == 1 ? 0 : 1;'), flush, [
  ['no-cwt', swap(flush, 'CwtReplay(lot);', '')],
  ['pre-start', swap(flush, 'if (!k.PreStart) {', '{')],
]);

// one lot whose replay throws does not cut the flush for the others
const g1one = 'K(1); K(2); K(3); onReplay = delegate(ulong id) { if (id == 1) throw new InvalidOperationException(); }; int done = CbSaveFlush(false, true); return replays == 3 && done == 3 && sCbChecks[0].ReplayFail == 1 && !sCbChecks[0].Replaying ? 0 : 1;';
behaviour('flush-one-throws', (body) => g1stubs(body, g1one), flush, [['no-catch', swap(flush, 'catch (Exception x) { k.ReplayFail++;', 'catch (ApplicationException x) { k.ReplayFail++;')]]);

// the world-type step runs once per lot and pass: a second page-in (re-cloud) must not destroy newer meteors or fires
const cwt = fix('CloudedWorldTypes.cs');
wiring('cwt-once', (s: string) => { const m = method(s, 'static void CwtReplay(Lot lot)'); return m.includes('|| sCwtDone.ContainsKey(lot.LotId)) return;') && m.includes('sCwtReplayed++; sCwtDone[lot.LotId] = true;') && /CbInvoke0\(lot, fires\);[^\n]*\n\s*sCwtDone\[lot\.LotId\] = true;/.test(m) ? [] : ['CwtReplay must run once per lot']; }, cwt,
  [['no-guard', swap(cwt, ' || sCwtDone.ContainsKey(lot.LotId)', '')], ['not-marked', swap(cwt, 'sCwtReplayed++; sCwtDone[lot.LotId] = true;', 'sCwtReplayed++;')], ['late-mark', swap(cwt, 'sCwtDone[lot.LotId] = true;   // deletes done', '// deletes done')]]);

// a pedestal's stale View pair goes before EA adds the new one (else two "View" entries)
const rpl = fix('CloudedReplay.cs');
wiring('view-once', (s: string) => { const a = s.indexOf('ap.Art.Interactions.RemoveAll('), b = s.indexOf('ap.AddInteractionsToDisplayedObject();'); return a >= 0 && a < b && s.includes('p.Target != u && p.Target is') ? [] : ['drop the stale View pair before EA adds one']; }, rpl,
  [['no-drop', swap(rpl, 'ap.Art.Interactions.RemoveAll(', 'ap.Art.Interactions.Contains(')], ['drops-ours', swap(rpl, 'p.Target != u && ', '')]]);

// ---- a save task destroyed in a yield goes no further: each broad catch lets ResetException through ----
behaviour('reset-drain', (body) => g1stubs(body, 'K(1); Simulator.Boom = new Sims3.SimIFace.ResetException(); try { CbSaveFlush(false, true); return 1; } catch (Sims3.SimIFace.ResetException) {} Simulator.Boom = new InvalidOperationException(); CbSaveFlush(false, true); return 0;'), flush,
  [['swallowed', swap(flush, 'catch (Sims3.SimIFace.ResetException) { throw; }   // the save task', '// the save task')]]);
behaviour('reset-replay', (body) => g1stubs(body, 'K(1); onReplay = delegate(ulong id) { throw new Sims3.SimIFace.ResetException(); }; try { CbSaveFlush(false, true); return 1; } catch (Sims3.SimIFace.ResetException) { return 0; }'), flush,
  [['swallowed', swap(flush, 'catch (Sims3.SimIFace.ResetException) { throw; }\n                        catch (Exception x) { k.ReplayFail++;', 'catch (Exception x) { k.ReplayFail++;')]]);   // the replay's catch; the drain's has its own mutant above
const SB_RUN_ONCE = 'static uint SbRunOnce(bool travel, string kind, SaveBarrierCore.Write write, SbOwnFn own, out int carried, out int broke)';   // the body, not the overload
const pass = 'catch (Sims3.SimIFace.ResetException) { throw; }';
wiring('reset-settle', (s: string) => method(s, SB_RUN_ONCE).replace(/\/\/.*/g, '').replace(/\s+/g, ' ').includes('try { return SbPass(travel, paged); } ' + pass + ' catch (Exception x)') ? [] : ['the settle catch must rethrow ResetException'], sbs,
  [['swallowed', swap(sbs, pass + '   // destroyed: rollback', '// destroyed: rollback')]]);
const sg = fix('CloudedSaveGuard.cs');
wiring('reset-retry', (s: string) => method(s, 'static int SgRetry(').includes('try { SaveSleep(0); noSleep = 0; } ' + pass + ' catch (Exception)') ? [] : ['the retry sleep must rethrow ResetException'], sg,
  [['swallowed', swap(sg, pass + ' catch (Exception) { if (noSleep == 0)', 'catch (Exception) { if (noSleep == 0)')]]);

// ---- G1: a check list that changes while a replay yields does not cut the flush short ----
const g1main = 'CbCheck a = K(1); K(2); K(3); bool held = false; onReplay = delegate(ulong id) { if (id == 1) { held = a.Replaying; sCbChecks.RemoveAt(1); K(4); } }; CbSaveFlush(false, true); return held && !a.Replaying && replays == 2 && sCbChecks[1].Replayed ? 0 : 1;';
behaviour('g1-list', (body) => g1stubs(body, g1main), flush, [
  ['live-list', swap(flush, 'leaves the one in replay\n                    foreach (CbCheck k in new List<CbCheck>(sCbChecks))', 'leaves the one in replay\n                    foreach (CbCheck k in sCbChecks)')],
  ['not-marked', swap(flush, 'k.Replayed = k.Replaying = true;', 'k.Replayed = true;')],
]);
wiring('g1-run', (s: string) => method(s, 'static void CbRunChecks()').includes('k.Parked || k.Replaying) continue;') ? [] : ['CbRunChecks must skip a check in replay'], fix('CloudedBorn.cs'),
  [['no-skip', swap(fix('CloudedBorn.cs'), 'k.Parked || k.Replaying', 'k.Parked')]]);

// ---- a lot paged in for a save gets its world-start replay once, before the check (refs-lost UberBoxPedestal.mViewIop) ----
const finish = method(rc, 'static void RcSaveFinish(');
behaviour('save-replay', (body) => `using System; using System.Collections.Generic;
namespace Sims3.SimIFace { public class ResetException : Exception {} }
class Lot { public T[] GetObjects<T>() { return new T[0]; } } class RcLot { public List<string> Census; public object Pose; } class ObjectGuid { public ulong Value; } class GameObject { public ObjectGuid ObjectId; }
class CbCheck { public ulong Id; public bool Replayed, Replaying, PreStart; public uint Flags; public int ReplayFail; public object Dropped; }
class RcSaveIn { public ulong Id; public CbCheck K; public Lot Lot; public RcLot R; public bool Ends; public long T0; }
static class CloudedIc { public static int LotCount(uint a, uint b) { return 0; } public static uint PagedState(uint a, uint b) { return 0; } }
static class RecloudCore { public static bool SavePageIn(uint s) { return false; } public static List<string> PagedSaveCensus(List<string> a, List<string> b, List<ulong> l) { return a; } }
static class T {
  static readonly List<CbCheck> sCbChecks = new List<CbCheck>(); static Dictionary<ulong, List<string>> sRcSaved = new Dictionary<ulong, List<string>>(); static Dictionary<ulong, object> sRcSavedPose = new Dictionary<ulong, object>(); static int sCdOwn;
  static string log = ""; static bool boom, boomT, boomW;
  static uint Lo(ulong i) { return 0; } static uint Hi(ulong i) { return 0; } static List<string> RcCensus(ulong i, object o) { return new List<string>(); } static object RcPose(ulong i) { return null; }
  static object CbDropArchTwins(Lot l, ulong i) { if (boomT) throw new Exception(); return null; }
  static int CbWorldStartReplay(Lot l, uint f) { log += "R"; if (boom) throw new Exception(); return 0; } static void CwtReplay(Lot l) { log += "W"; if (boomW) throw new Exception(); }
  static void CbFinish(CbCheck k, Lot l) { log += k.Replaying ? "!" : "F" + k.ReplayFail; }
  static void SgFinishThrew(CbCheck k, Exception x) {} static void MpQueue(ulong i, Lot l) {} static void SmLateRun(ulong i, string s) {} static void DiagLine(string s) {}
  static long CbNowUs() { return 0; }
  ${body}
  static string Run(bool replayed, bool preStart) { log = ""; sCbChecks.Clear(); CbCheck k = new CbCheck(); k.Replayed = replayed; k.PreStart = preStart; sCbChecks.Add(k);
    RcSaveIn s = new RcSaveIn(); s.K = k; s.Lot = new Lot(); s.R = new RcLot(); try { RcSaveFinish(s); } catch (Exception) { log += "threw"; }   // a throw out of the finish: a wrong answer, not a crash
    return log + (sCbChecks.Count + sCdOwn); }
  static int Main() {
    if (Run(false, false) != "RWF00" || Run(true, false) != "F00" || Run(false, true) != "F00") return 1;
    boom = true; if (Run(false, false) != "RWF10") return 2;
    boom = false; boomT = true; if (Run(false, false) != "RWF10") return 3;
    boomT = false; boomW = true; return Run(false, false) == "RWF10" ? 0 : 4;
  }
}`, finish, [
  ['no-replay', swap(finish, 'try { k.ReplayFail += CbWorldStartReplay(lot, k.Flags); }', 'try { }')],
  ['twins-skips-rest', swap(finish, 'k.ReplayFail++; DiagLine("recloud save replay twins', 'throw; DiagLine("recloud save replay twins')],
  ['cwt-escapes', swap(finish, 'k.ReplayFail++; DiagLine("recloud save replay world-types', 'throw; DiagLine("recloud save replay world-types')],
  ['twice', swap(finish, '!k.Replayed && !k.PreStart', '!k.PreStart')],
]);

// ---- F2: a freeze whose owner died is thawed after kStaleMs, a live owner keeps it ----
const sweep = method(sbs, 'static void SbSweep(int now)');
behaviour('f2-sweep', (body) => `using System;
static class TravelUtil { public static bool PlayerMadeTravelRequest; }
static class GameStates { public static bool WorldMoveRequested, IsTravelling, IsEditTownState; }
${method(sbs, 'public static class SaveGate')}
static class T {
  public static class CloudedCore { public static bool TripWait; }
  static bool sSaveBarrier, sSbTravel, sThBusy, sSbIdle, sSbDead, inProgress; static int sSbIdleAt, sSbSwept; static string sSbWhy;
  static bool sSbUpload; static bool SgUploading() { return false; }
  static ulong sSgReplacedTask; static void SgReplacedDone(bool saved) { sSgReplacedTask = 0; }
  static bool SaveInProgress() { return inProgress; } static void SaveThaw() { sSaveBarrier = false; }
  static void ShortcutLog(string s) {} static void DiagLine(string s) {}
  ${body}
  // true when the freeze survives an hour of steps
  static bool sSgPassport; static readonly System.Collections.Generic.List<ulong> sSgPrePaged = new System.Collections.Generic.List<ulong>(); static int ended;
  static void SgPreEnd(bool saved) { if (!saved) ended++; sSgPassport = false; sSgPrePaged.Clear(); }
  static bool Kept(int from) { sSaveBarrier = true; sSbIdle = false; for (int t = from; t < from + 3600000; t += 1000) SbSweep(t); return sSaveBarrier; }
  static int Main() {
    sSaveBarrier = true; SbSweep(0); SbSweep(SaveGate.kStaleMs); if (!sSaveBarrier) return 1; SbSweep(SaveGate.kStaleMs + 1); if (sSaveBarrier) return 2;
    inProgress = true; if (!Kept(0)) return 3;
    SaveGate.Enter(0); if (Kept(0)) return 4;                                                 // our save died: the flag EA keeps does not count
    inProgress = false; SaveGate.Reset(); sThBusy = true; if (!Kept(0)) return 5; sThBusy = false;
    TravelUtil.PlayerMadeTravelRequest = true; if (!Kept(0)) return 6; TravelUtil.PlayerMadeTravelRequest = false;
    GameStates.IsEditTownState = true; if (!Kept(0)) return 7; GameStates.IsEditTownState = false;
    inProgress = true; sSbDead = true; if (Kept(0) || sSbDead) return 9; inProgress = false;       // a waiting save was destroyed
    ended = 0; if (Kept(0) || ended != 0) return 10;                                            // nothing paged in before a delete: nothing to end
    sSgPassport = true; if (Kept(0) || ended != 1) return 11; sSgPrePaged.Add(5); if (Kept(0) || ended != 2) return 12;   // docs/1061: those lots may go out again
    sSbTravel = true; return Kept(0) ? 0 : 8;
  }
}`, sweep, [['replace-lots-stay', swap(sweep, 'if (sSgPassport || sSgPrePaged.Count > 0) SgPreEnd(false);', '')], ['no-grace', swap(sweep, 'if (unchecked(now - sSbIdleAt) <= (up ? SaveGate.kUploadMs : SaveGate.kStaleMs)) return;', '')], ['never', swap(sweep, 'SaveThaw(); sSbSwept++;', 'sSbSwept++;')],
  ['ea-flag-blocks', swap(sweep, '(!SaveGate.Held() && !sSbDead && SaveInProgress())', 'SaveInProgress()')], ['trip-ignored', swap(sweep, '|| sThBusy ', '')],
  ['dead-blocks', swap(sweep, '!sSbDead && ', '')], ['dead-sticks', swap(sweep, 'sSbDead = false; SaveGate.Reset(); SaveThaw();', 'SaveGate.Reset(); SaveThaw();')]]);
wiring('f2-step', (s: string) => method(s, 'static void CbStep(double tickMs)').includes('SbSweep(System.Environment.TickCount);') ? [] : ['CbStep must sweep the freeze'], fix('CloudedBorn.cs'),
  [['no-sweep', swap(fix('CloudedBorn.cs'), 'SbSweep(System.Environment.TickCount);', '')]]);

// ---- F3: a trip that throws leaves no freeze and no travel request ----
const thc = fix('CloudedTravelHold.cs');
const f3 = method(thc, 'static void ThHomeRun(bool traveler)') + '\n' + (thc.match(/static void ThHome(?:Tr)?Task\(\) \{[^\n]*\}/g) ?? []).join('\n') + '\n' + method(thc, 'public static void EditHook(').replace('public static', 'static');
behaviour('f3-trip', (body) => `using System;
using System.Collections.Generic;
enum WorldName { A }
static class T {
  static bool frozen, request, on = true;
  static bool SbLent() { return false; } static bool SbBusy() { return busy; } static bool busy; static bool ThHomeHold() { return true; } static void ThHomeOff() { request = false; } static bool ThOn() { return on; } static bool ThWaitTry(string why, int fare) { return true; } static void ThEditStays() {} static void ThEditRestore() {} static bool SbHold(Action a, Action b) { return false; } static bool ThReselect(object h) { return true; } static bool ThReselectTwice(object h) { return true; } static void ThSay(string s) {} static void ThLog(string s) {} static class GameStates { public static object TravelHousehold; public static void EditWorld(WorldName w, bool b) {} }
  static bool sThEdit; public static class CloudedCore { public static bool TripWait; } static void SaveFreeze(string s) { frozen = true; } static void SaveThaw() { frozen = false; }
  static bool sThHomeHolding; static int went; static class ThHooks { public static void ThHomeGo(bool t) { if (boom) throw new Exception(); went = t ? 2 : 1; } }
  static List<int> days = new List<int>(); static object sThHeld; static void ThDaysApply(object d, int sign) { days.Add(sign); }
  static bool boom; static void EditOrig(WorldName w, bool b) { if (boom) throw new Exception(); }
  ${body}
  static bool Threw(Action a) { try { a(); return false; } catch (Exception) { return true; } }
  static int Main() {
    request = true; ThHomeTask(); if (!frozen || !request || days.Count != 1 || days[0] != 1 || went != 1) return 1;
    ThHomeTrTask(); if (went != 2) return 6; days.Clear();   // the task alone knows whose trip it is, as after a load
    boom = true; busy = true; if (!Threw(ThHomeTask) || !frozen) return 5; busy = false; request = true;
    days.Clear(); if (!Threw(ThHomeTrTask) || frozen || request || days.Count != 2 || days[1] != -1) return 2;
    if (!Threw(delegate { EditHook(WorldName.A, false); }) || frozen) return 3;
    boom = false; EditHook(WorldName.A, false); return frozen ? 0 : 4;
  }
}`, f3, [['traveler-goes-the-ea-way', swap(f3, 'ThHomeRun(true)', 'ThHomeRun(false)')], ['home-unguarded', swap(f3, 'if (!ok) { CloudedCore.TripWait = false; ThDaysApply(sThHeld, -1); ThHomeOff(); if (!SbBusy()) SaveThaw(); ThSay("The trip home did not start. Please try to go home again."); }', '')], ['days-not-given-back', swap(f3, 'ThDaysApply(sThHeld, -1); ', '')], ['edit-unguarded', swap(f3, 'if (froze && !ok) { CloudedCore.TripWait = false; if (!SbBusy()) SaveThaw(); }', '')]]);

// ---- F4: no thaw in the trip hooks takes the freeze off another running save ----
wiring('f4-thaw', (s: string) => s.split('\n').filter((l) => !/^\s*\/\//.test(l) && l.includes('SaveThaw();') && !l.includes('!SbBusy()')).map((l) => 'unguarded: ' + l.trim()), thc,
  [['edit-stays', swap(thc, '{\n            if (!SbBusy()) SaveThaw();', '{\n            SaveThaw();')]]);

// ---- F2 travel + J3b-1: an unwound travel save thaws; a destroyed waiting save does not go on to write ----
const sbRun = ['static void SbLateRetry(bool travel, string kind, string asked)', 'static void SbQueue(string kind, string asked)', 'static bool SbTurn(string kind, ref int last, ref int waited, ref ulong by)', 'static void SbWait(string kind, int t0, bool queued, string asked)'].map((n) => method(sbs, n)).join('\n') + '\n' + method(sbs, 'static uint SbRun(bool travel, string kind, SaveBarrierCore.Write write)') + '\n' + method(sbs, 'static uint SbOver(');
behaviour('f2-travel', (body) => `using System;
namespace Sims3.SimIFace { public class ResetException : Exception {} }
${simStub('public static Exception Boom; public static void Sleep(int n) { if (Boom != null) throw Boom; SaveGate.Reset(); }')}
${guardStub('travel')}
${runStubs(true)}
static class SaveBarrierCore { public delegate uint Write(); }
${method(sbs, 'public static class SaveGate')}
static class T {
  static bool sSaveBarrier, sSbTravel, sSbDead, boom; static int wrote; ${runMembers}
  struct Owner { public ulong Value; } static Owner sSbBy;
  static void SaveSleep(uint t) { Simulator.Sleep((int)t); }
  static bool ThOn() { return false; } static bool ThTry(string s) { return true; } static void ShortcutLog(string s) {} static void DiagLine(string s) {}
  static string SgNoPageInTake(string k, string n) { return null; } static bool SbLent() { return false; } static bool SbBusy() { return SaveGate.Busy(Environment.TickCount); } static bool SbHung(string kind, int t0) { return false; }
  ${method(sbs, 'static void SaveThaw()')}
  static bool drop, late, off, offLater; static int told; static ulong sSbRelisted;
  static bool SbSaveOff() { return off; } static void SbOwe(string kind, string n) {} static bool SbLate() { return late; } static string SbNewFile(string a) { return null; } static void SbBusyTell(string k, string n, bool a, bool f) { told++; } static string SbAsked() { return null; } static void SbDestroyed(string k, string w) {}
  static uint SbRunRedo(bool travel, string kind, SaveBarrierCore.Write w, SbOwnFn own) { sSaveBarrier = true; if (travel) sSbTravel = true; if (drop) sSbTravel = false; if (boom) throw new Exception(); if (offLater) off = true; wrote++; return 0; }
  ${body}
  static bool Threw(bool travel) { try { SbRun(travel, "travel", null); return false; } catch (Exception) { return true; } }
  static int Main() {
    if (Threw(true) || !sSaveBarrier) return 1;
    boom = true; if (!Threw(true) || sSaveBarrier || sSbTravel) return 2;
    boom = false; SaveGate.Enter(Environment.TickCount); Simulator.Boom = new Sims3.SimIFace.ResetException(); wrote = 0;
    if (!Threw(true) || wrote != 0 || !sSbDead) return 3;
    Simulator.Boom = new InvalidOperationException(); if (Threw(true) || wrote != 1 || sSbDead) return 4;
    // B goes ahead over running save A (Sleep throws: not in a task) and fails: A's gate and freeze stay
    boom = true; SaveGate.Reset(); int a = SaveGate.Enter(Environment.TickCount); sSaveBarrier = true; sSbTravel = true;
    if (!Threw(true) || !sSaveBarrier || !sSbTravel || !SbBusy()) return 5;                    // A is a travel save
    sSbTravel = false; if (!Threw(true) || !sSaveBarrier || sSbTravel || !SbBusy()) return 6;   // A is a game save: its own thaw must work
    SaveThaw(); if (sSaveBarrier) return 7;
    // B (game-like, ignored result) finishing over A does not thaw A
    sSaveBarrier = true; SaveGate.Enter(Environment.TickCount); SaveThaw(); if (!sSaveBarrier) return 8;
    // A failed while B ran and dropped the travel mark: B's good write keeps the world frozen
    boom = false; drop = true; SaveGate.Reset(); SaveGate.Enter(Environment.TickCount); sSbTravel = false;
    if (Threw(true) || !sSbTravel || !sSaveBarrier) return 9;
    // a late save that throws is listed once
    drop = false; late = true; boom = true; SaveGate.Reset(); told = 0; sSbRelisted = 1; try { SbRun(false, "save", null); } catch (Exception) { } if (told != 1) return 10;
    // saving switched off during a late save: not listed
    boom = false; offLater = true; SaveGate.Reset(); told = 0; SbRun(false, "save", null); if (told != 0) return 11;
    return 0;
  }
}`, sbRun, [['stays-frozen', swap(sbRun, 'if (!keepTravel) sSbTravel = false; if (!SbBusy()) SaveThaw();', '')],
  ['drops-other', swap(sbRun, 'if (!keepTravel) ', '')], ['not-remarked', swap(sbRun, 'if (travel && sSaveBarrier) sSbTravel = true;', '')],
   ['reset-swallowed', swap(sbRun, 'DiagLine(d); throw;', 'DiagLine(d);')],
   ['dead-unmarked', swap(sbRun, 'sSbDead = true;', '')], ['dead-not-cleared', swap(sbRun, 'name ?? last, gone); CnApply(SaveGate.Name, SaveGate.Gone); sSbDead = false;', 'name ?? last, gone); CnApply(SaveGate.Name, SaveGate.Gone);')]]);

// ---- a parked urn that cannot attach: retried, undone, logged, and the save that would lose it refused ----
const urn = fix('CloudedBornUrn.cs');
const bu = ['static void BuReattach()', 'static void BuSaveAttach()', 'static void BuUnattach(BuPark p)', 'static void BuSaveDetach()', 'static bool BuSaveRefuse(bool travel, string kind)', 'static bool BuSaveRefuseRun(bool travel, string kind)', 'static bool BuTripRefuse()', 'static void BuRestoreFailed(BuPark p, string why)',
  'static bool BuDisposed(SimDescription d)', 'static bool BuMayDestroy(BuPark p, Urnstone f)', 'static void BuLastTry()', 'static void BuUnmark()', 'static bool BuDestroyDoomed()', 'static bool BuUrnHolds(BuPark p, Urnstone f)', 'static void BuOutcome(BuPark p, int slot, string what)', 'static bool BuDestroyArmed()', 'static bool BuStaysBroken(BuPark p, Urnstone f)',
  'static bool BuOwnUrn(BuPark p, Urnstone f)', 'static bool BuOwnId(ulong id)'].map((m) => method(urn, m)).join('\n') + '\n' + method(sbs, 'static void BuDestroyAtWrite()');
const buStubs = (body: string) => `using System;
using System.Collections.Generic;
using System.Reflection;
namespace Sims3.Gameplay.UI { public class Responder { public static Responder Instance = new Responder(); public Responder OptionsModel { get { return this; } } public bool SaveGameInProgress; } }
class ObjectGuid { public ulong V; public ObjectGuid(ulong v) { V = v; } }
class IScriptProxy {}
public class SimDescription { public ulong SimDescriptionId = 7; public object CreatedSim = 1; public bool Player, IsValidDescription = true, Throws; public object Household = "h"; public bool IsPlayableGhost; object mGenealogy = 1; public int Fixups; public Action OnFix; public void Fixup() { Fixups++; if (OnFix != null) OnFix(); } public int Relatives, Relationships; public bool AfterLastSave; public void Drop() { IsValidDescription = false; mGenealogy = null; } }
class Id2 { public ulong Value; }
class WorldBuilderDeathComponent { public Id2 ClaimedGrave = new Id2(); }
class Sim { public WorldBuilderDeathComponent WorldBuilderDeath; }
namespace Sims3.Gameplay { public class Queries { public static object[] All = new object[0]; public static X[] GetObjects<X>() where X : class { return Array.ConvertAll(All, o => (X)o); } } }
class Urnstone { public static SimDescription NoLink; SimDescription desc; public SimDescription DeadSimsDescription { get { return desc; } set { if (value != null && value == NoLink) throw new Exception(); desc = value; } } public IScriptProxy Proxy = new IScriptProxy(); public void CreateAlarmSpawnGhost() {} public object MyGhost; public UrnLot LotCurrent = new UrnLot(); public bool InInventory; public int Destroyed; public void Destroy() { Destroyed++; CloudedIc.Log += "d"; } public ItemComp ItemComp; public bool PlayerMoveable; public ulong mOriginalHouseholdId; }
class Inventory { public int Removed; public void TryToRemove(Urnstone u) { Removed++; } }
class ItemComp { public Inventory InventoryParent = new Inventory(); } class UrnLot { public Household Household; }
public class Household { public static Household ActiveHousehold, NpcHousehold; public ulong HouseholdId; public System.Collections.Generic.List<SimDescription> AllSimDescriptions = new System.Collections.Generic.List<SimDescription>(); }
namespace Sims3.Gameplay { public static class GameStates { public static Household TravelHousehold; } }
static class Instantiator { public static bool kCloudedUrnTestOps, kCloudedUrnTripDestroy = true; }
static class Simulator { public static bool Yields; public static Action OnSleep; public static bool CheckYieldingContext(bool b) { return Yields; } public static void Sleep(int n) { OnSleep(); } }
static class GameObject { public static Urnstone Back; public static X GetObject<X>(ObjectGuid g) where X : class { return g.V == 1 ? Back as X : null; } }
enum AlarmHandle { kInvalidHandle }
class AlarmManager { public static AlarmManager Global = new AlarmManager(); public void RemoveAlarm(AlarmHandle a) {} }
class Alarm { public object GetValue(object o) { return AlarmHandle.kInvalidHandle; } public void SetValue(object o, object v) {} }
class Method { public int Fail; public void Invoke(object o, object[] a) { if (Fail > 0) { Fail--; throw new Exception(); } } }
static class CloudedIdentityCore { public static int Fail; public static bool BornFieldCopies(bool a, bool b, bool c, bool d, string e) { if (Fail > 0) { Fail--; throw new Exception(); } return false; } }   // throws before the record link
static class CloudedIc { public static int From = 1, Res = 1, Ver = 21; public static bool Throws; public static string Log = ""; public static int Version() { return Ver; } public static int KeepFrom(string s) { return From; } public static int Carry(int op, uint a, int b) { if (Throws) throw new Exception(); Log += "c" + op; return Res; } }
class Group { public int Fail, On; public void AttachObject(Urnstone u) { On++; if (Fail > 0) { Fail--; throw new Exception(); } } public int Stick; public void DetachObject(Urnstone u) { if (Stick > 0) { Stick--; throw new Exception(); } if (On > 0) On--; } }
class BuPark { public ulong Guid; public Urnstone Logic = new Urnstone(); public Group Group = new Group(); public SimDescription Desc = new SimDescription(); public bool In, Stuck, Logged, Served, HadAlarm, Back, Failed, NoProxy, Doomed, Gone; }
class Id { public ulong Last; public void SetValue(object o, ObjectGuid g) { Last = g.V; } }
class SaveRun { public static int Yield() { return 0; } public static void Back(int y) {} public static SaveRun Cur = new SaveRun(); public bool sSgWrite; public System.Collections.Generic.List<string> sSgSaid = new System.Collections.Generic.List<string>(); }
static class CloudedSaveGuardCore { public static string UrnGoneNotice(int n) { return "gone " + n; } public const string kHold = "hold"; public const string kGame = "game"; public static bool Written(bool travel, string k) { return travel; } public static bool NoScriptRefuses(bool w, string k, bool asked) { return !w && !asked && (k == kGame || k == "background"); } public static string AskNotice(int a, int b, int n) { return "urns " + n; } public static string UrnTripNotice(int n) { return "trip " + n; } public static string UrnHomeNotice(int n) { return "home " + n; } public static string KeepNotice(int a, int b, bool c, int d) { return ""; } }
static class T {
  static void SaveSleep(uint t) { Simulator.Sleep((int)t); }
  static Dictionary<ulong, BuPark> sBuParked = new Dictionary<ulong, BuPark>(); static bool sBuSaveAttached, sSgOff; static Id sBuProxyId = new Id();
  static void ShortcutLog(string s) {} static int logs; static string check, left; static bool sPlayedKnown = true, sPlayedComplete = true, storeSent = true; static ulong storeId = 77, storeAsked; static Dictionary<ulong, bool> sPlayed = new Dictionary<ulong, bool>(); static bool HouseholdPlayed(Household h) { return h != null && sPlayed.ContainsKey(h.HouseholdId); } static bool DiagSend(int op, uint v) { return op == 6 && storeAsked == storeId; } static bool DiagLine(string s) { if (s.StartsWith("played: ask ")) { storeAsked = ulong.Parse(s.Substring(12)); return storeSent; } if (s.StartsWith("bornurn: trip check")) check = s; if (s.StartsWith("bornurn: left out")) left = s; if (s.StartsWith("bornurn: detach threw") || s.StartsWith("bornurn: save detach")) logs++; return true; }
  static Dictionary<ulong, SimDescription> sCiHeld = new Dictionary<ulong, SimDescription>(); static Alarm sCiGhostAlarm = new Alarm(); static Method sCiUrnMaterial = new Method(); static int sBuIn, sBuFail; static void CbDiag(string s) {}
  const ulong kSgUrnThrew = 1; delegate bool SgCheckFn(); static bool SgChecked(ulong key, string what, bool travel, string kind, SgCheckFn check) { return check(); }   // the rule: tools/selftest/saveguard
  static int sSgSave = 1, told; static bool sSgRefused; static void SgNotice(string s) { told++; } static bool sThOut, sThBack, sThLast; static string sThWhy; static Dictionary<ulong, int> sThCounted = new Dictionary<ulong, int>(); static Dictionary<ulong, bool> sBuWbClaimed = new Dictionary<ulong, bool>();
  static bool IsPlayerDesc(SimDescription d) { if (d.Throws) throw new Exception(); return d.Player || d.Household == null; }   // the real rule: no household = unknown = household
  static ulong sBuTestBreak; static string SgTripSave() { return "a.sims3"; }
  static System.Reflection.FieldInfo sBuGenealogy = typeof(SimDescription).GetField("mGenealogy", BindingFlags.Instance | BindingFlags.NonPublic); static int[] counters = new int[10000]; static int[] PatchCounters() { return counters; }
  static Dictionary<ulong, string> sBuKept = new Dictionary<ulong, string>(); static List<ulong> sSgKeepUrn = new List<ulong>(); static void SgUrnBack(ulong id) { sBuKept.Remove(id); }
  ${body}`;
behaviour('bu-attach', (body) => buStubs(body) + `
  static int Main() {
    BuPark a = new BuPark(); a.Guid = 1; BuPark b = new BuPark(); b.Guid = 2; sBuParked[1] = a; sBuParked[2] = b;
    Instantiator.kCloudedUrnTripDestroy = false;   // the refuse-once-then-copy rule of a kept urn; the last try and destroy are bu-lasttry
    a.Group.Fail = 9;
    try { BuSaveAttach(); } catch (Exception) { return 1; }
    if (a.In || a.Group.On != 0 || a.Logic.DeadSimsDescription != null) return 2;   // half done: undone
    if (!b.In || b.Group.On != 1) return 3;
    if (BuSaveRefuse(false, "background") || sSgKeepUrn.Count != 1) return 4;   // never refused: the unattached urn is written out after a copy
    if (BuSaveRefuse(false, "game") || sSgKeepUrn.Count != 1) return 7;
    if (BuSaveRefuse(true, "travel") || sSgKeepUrn.Count != 1 || BuSaveRefuse(false, "hold") || sSgKeepUrn.Count != 0) return 8;   // travel: written, copy armed
    sBuKept[1] = "|a|"; if (BuSaveRefuse(false, "game")) return 10;
    a.Group.Fail = 1; BuSaveAttach(); if (!a.In || a.Group.On != 1 || b.Group.On != 1 || BuSaveRefuse(false, "game") || sSgKeepUrn.Count != 0) return 5;   // one retry, no double attach
    BuSaveDetach(); if (a.In || b.In || a.Group.On != 0 || b.Group.On != 0 || sBuSaveAttached || sBuProxyId.Last != 0 || sBuKept.Count != 0) return 6;   // healed: the copy is made again next time
    BuSaveAttach(); a.Group.Stick = 1; BuSaveDetach();
    if (!a.Stuck || !a.In || !sBuSaveAttached || a.Logic.DeadSimsDescription == null) return 11;   // detach threw: recorded as attached
    BuSaveAttach(); if (a.Group.On != 1) return 12;
    BuSaveDetach(); if (a.In || a.Stuck || a.Group.On != 0) return 13;
    a.Group.Fail = 9; a.Group.Stick = 9; BuSaveAttach();
    if (!a.Stuck || a.In || a.Group.On != 1 || a.Logic.DeadSimsDescription == null || BuSaveRefuse(false, "background") || sSgKeepUrn.Count != 1) return 14;   // one attach only
    a.Served = true; sCiHeld[7] = a.Desc; GameObject.Back = new Urnstone(); logs = 0; a.Logged = false;
    for (int i = 0; i < 3; i++) BuSaveDetach(); if (logs != 2) return 15;   // the other urn leaving, then one line for the stuck one, not one a frame
    BuReattach(); if (!sBuParked.ContainsKey(1) || !sCiHeld.ContainsKey(7) || GameObject.Back.DeadSimsDescription != null) return 16;   // detach throws: the park stays
    a.Group.Stick = 0; BuSaveDetach(); if (sBuParked.ContainsKey(1) || a.Group.On != 0 || GameObject.Back.DeadSimsDescription != a.Desc) return 17;   // freed: moved to the paged-in urn
    // the restore throws: the park and its held description stay, one log line, never attached beside the urn that is back
    a = new BuPark(); a.Guid = 1; a.Served = true; sBuParked[1] = a; sCiHeld[7] = a.Desc; GameObject.Back = new Urnstone(); CloudedIdentityCore.Fail = 3; sBuFail = 0;
    BuReattach(); BuReattach(); if (!sBuParked.ContainsKey(1) || !sCiHeld.ContainsKey(7) || sBuFail != 1 || counters[9690] != 1) return 18;
    if (GameObject.Back.DeadSimsDescription != a.Desc) return 27;   // the field copy threw: the urn still holds its Sim
    left = ""; if (BuSaveRefuse(false, "game") || sSgKeepUrn.Count != 2) return 28;   // urn 1 has default fields: copy and warning for it too
    a.Failed = false; if (BuSaveRefuse(false, "game") || sSgKeepUrn.Count != 1 || sSgKeepUrn[0] != 2) return 29; a.Failed = true;   // a whole linked urn saves by itself
    BuSaveAttach(); if (a.In || a.Group.On != 0 || !b.In) return 19;
    BuSaveDetach(); sThOut = true; if (BuSaveRefuse(false, "hold") || b.In || b.Group.On != 0) return 20;   // a parked urn never holds the trip
    BuReattach(); if (sBuParked.ContainsKey(1) || sCiHeld.ContainsKey(7)) return 21;   // the retry worked
    b.Logic.Proxy = null; sThWhy = null; if (BuSaveRefuse(false, "hold") || BuSaveRefuse(false, "background") || sSgKeepUrn.Count != 1 || counters[9689] != 1) return 22;   // no proxy: not attached, logged once
    sThBack = true; int gone = counters[9692]; if (BuSaveRefuse(false, "hold") || counters[9692] != gone + 1) return 26; sThBack = false;   // the trip home goes, the urn without a proxy counted as left out
    b.Logic.Proxy = new IScriptProxy(); sThWhy = null; if (BuSaveRefuse(false, "hold") || sThWhy != null || b.In || b.Group.On != 0) return 23;   // healthy: goes, left as it was
    sThOut = false; b.Logic.Proxy = null; check = ""; return !BuSaveRefuse(false, "hold") && check == "" ? 0 : 24;   // not an outbound trip: no urn check
  }
}`, bu, [['link-after-copy', swap(bu, 'f.DeadSimsDescription = p.Desc;\n                    foreach', 'foreach')], ['holds-warned', swap(bu, 'if (p.Doomed || !p.Failed && BuUrnHolds(p, GameObject.GetObject<Urnstone>(new ObjectGuid(p.Guid)))) { if (!p.Doomed) SgUrnBack(p.Guid); continue; }', 'if (p.Doomed) continue;')], ['no-copy', swap(bu, 'sSgKeepUrn.Add(p.Guid);', ';')],
  ['detach-forgets', swap(bu, 'return;\n            }\n            p.In = p.Stuck = false;', '}\n            p.In = p.Stuck = false;')], ['no-undo', swap(bu, '                        BuUnattach(p);\n', '')], ['no-retry', swap(bu, 'i < 2', 'i < 1')],
  ['log-every-frame', swap(bu, 'if (!p.Logged) {', '{')], ['reattach-forgets', swap(bu, 'if (p.Stuck) continue; }', '}')], ['freed-not-moved', swap(bu, 'if (freed) BuReattach();', '')], ['refused', swap(bu, 'if (left == 0) return false;', 'if (left == 0) return false; else if (left > 0) return true;')],
  ['twice', swap(bu, 'if (p.In || p.Back) continue;', 'if (p.Back) continue;').replace('i < 2 && !p.In &&', 'i < 2 &&')],
  ['park-gone-first', swap(bu, 'p.Back = true;', 'p.Back = true; sBuParked.Remove(p.Guid);')], ['attach-beside', swap(bu, '|| p.Back) continue;', ') continue;')], ['restore-logged-always', swap(bu, 'if (p.Failed) return;', '')],
  ['proxy-skipped', swap(bu, 'if (p.In || BuUrnHolds(p, f)) continue;', 'if (p.In || p.Logic.Proxy == null || BuUrnHolds(p, f)) continue;')], ['trip-holds', swap(bu, 'parked urns"); }\n            return false;', 'parked urns"); }\n            return left > 0;')], ['trip-stays-attached', swap(bu, '}\n            BuSaveDetach();\n            string l = "bornurn: trip check', '}\n            string l = "bornurn: trip check')],
  ['home-checked', swap(bu, '!sThOut || ', '')]]);

// ---- the urn rule on the trip home's last try: repaired, left broken, or (ownerless, after the copy) deleted ----
behaviour('bu-lasttry', (body) => buStubs(body) + `
  static BuPark Park() { sThCounted.Clear(); sBuParked.Clear(); sCiHeld.Clear(); sBuKept.Clear(); BuPark p = new BuPark(); p.Guid = 1; p.Desc.CreatedSim = null; p.Desc.Household = null; p.Logic.mOriginalHouseholdId = 99; sBuParked[1] = p; Household.ActiveHousehold = new Household(); Household.ActiveHousehold.HouseholdId = 1; Household.NpcHousehold = null; Sims3.Gameplay.GameStates.TravelHousehold = null; sPlayed.Clear(); sPlayedKnown = true; Instantiator.kCloudedUrnTripDestroy = true; CloudedIc.Ver = 21; Simulator.Yields = false; Array.Clear(counters, 0, counters.Length); GameObject.Back = null; sCiUrnMaterial.Fail = 0; CloudedIdentityCore.Fail = 0; CloudedIc.From = CloudedIc.Res = 1; CloudedIc.Throws = false; CloudedIc.Log = ""; Urnstone.NoLink = null; return p; }
  static bool Out() { sThOut = true; sThBack = sThLast = false; return BuTripRefuse(); }
  static bool Home() { sThOut = sThBack = sThLast = true; return BuTripRefuse(); }
  static Urnstone Paged() { return GameObject.Back = new Urnstone(); }
  static bool Counts(int r, int l, int d) { return counters[9694] == r && counters[9695] == l && counters[9696] == d; }
  static void Save() { sThOut = sThBack = false; BuDestroyAtWrite(); }   // inside the travel save's write (bu-write)
  static void Unloadable() { CloudedIdentityCore.Fail = 99; Urnstone.NoLink = sBuParked[1].Desc; }   // the link itself fails (a plain field in the game): the urn never gets its record
  static int Main() {
    // repaired: the last try attaches it, nothing destroyed
    BuPark p = Park(); Urnstone f = null; p.Group.Fail = 2; if (Home() || !Counts(1, 0, 0) || p.Desc.Fixups != 1 || p.Doomed || p.In || p.Group.On != 0) return 1;
    // destroyed, out and home: never before the save's write, no copy asked; record kept, urn leaves the inventory
    foreach (bool home in new bool[] { false, true }) {
      p = Park(); p.Group.Fail = 99; f = Paged(); f.ItemComp = new ItemComp(); Unloadable(); p.Served = true; sCiHeld[7] = p.Desc; sBuKept[1] = "|a|";
      if ((home ? Home() : Out()) || !p.Doomed || f.Destroyed != 0 || p.Desc.Fixups == 0) return 2;
      Save();
      if (CloudedIc.Log != "d" || f.Destroyed != 1 || f.ItemComp.InventoryParent.Removed != 1 || f.DeadSimsDescription != null || !p.Desc.IsValidDescription || sBuParked.ContainsKey(1) || sCiHeld.ContainsKey(7) || counters[9696] != 1) return 3;
    }
    // an urn still attached for a write is not destroyed
    p = Park(); f = Paged(); p.Stuck = p.Doomed = true; Save(); if (f.Destroyed != 0) return 44;
    // a restore step after the link throws: the urn holds its record, so no block, no mark, no destroy, whoever the Sim is
    for (int k = 0; k < 3; k++) {
      p = Park(); p.Group.Fail = 99; f = Paged(); sCiUrnMaterial.Fail = 99;
      if (k == 1) p.Desc.Household = "h"; if (k == 2) p.Desc.CreatedSim = 1;
      if (Out() || p.Doomed || f.DeadSimsDescription != p.Desc || check != "bornurn: trip check, parked 1 not attached 0 to destroy 0 kept 0") return 60 + k;
      if (Home() || p.Doomed || !Counts(0, 0, 0)) return 63 + k;
      p.Doomed = true; Save(); if (f.Destroyed != 0 || !sBuParked.ContainsKey(1)) return 66 + k;   // even if marked
    }
    // playable ghost, household member, living, ghost out, unknown record, another record in the urn, claimed: kept, the trip goes, home left broken
    for (int k = 0; k < 7; k++) {
      p = Park(); p.Group.Fail = 99; f = Paged(); Unloadable(); Sims3.Gameplay.Queries.All = new object[0];
      if (k == 0) p.Desc.IsPlayableGhost = true;
      if (k == 1) { Household.ActiveHousehold.AllSimDescriptions.Add(new SimDescription()); }
      if (k == 2) p.Desc.Household = "h";
      if (k == 3) f.MyGhost = 1;
      if (k == 4) p.Desc = null;
      if (k == 5) f.DeadSimsDescription = new SimDescription();
      if (k == 6) { Sim s = new Sim(); s.WorldBuilderDeath = new WorldBuilderDeathComponent(); s.WorldBuilderDeath.ClaimedGrave.Value = 1; Sims3.Gameplay.Queries.All = new object[] { s }; }
      if (Out() || p.Doomed) return 10 + k;
      if (Home() || p.Doomed || counters[9695] != 1) return 20 + k;
      Save(); if (f.Destroyed != 0 || !sBuParked.ContainsKey(1)) return 30 + k;
    }
    Sims3.Gameplay.Queries.All = new object[0];
    // Rodney 2026-12-24: an NPC with no living relative and no relationship goes too, though its family-tree record may go with it
    p = Park(); p.Group.Fail = 99; f = Paged(); Unloadable(); if (Out() || !p.Doomed || p.Desc.Relatives != 0 || p.Desc.Relationships != 0 || check != "bornurn: trip check, parked 1 not attached 1 to destroy 1 kept 0") return 70; Save(); if (f.Destroyed != 1) return 71;
    // Rodney 2026-12-24: also one who died after the last save on disk, whom the copy does not hold
    p = Park(); p.Group.Fail = 99; f = Paged(); Unloadable(); p.Desc.AfterLastSave = true; if (Out() || !p.Doomed) return 65; Save(); if (f.Destroyed != 1) return 66;
    // the player's or unclear: kept broken and the trip goes; never marked, never destroyed
    for (int k = 0; k < 11; k++) {
      p = Park(); p.Group.Fail = 99; f = Paged(); Unloadable();
      if (k == 0) p.Logic.mOriginalHouseholdId = 1;   // the active household's
      if (k == 1) { Sims3.Gameplay.GameStates.TravelHousehold = new Household(); Sims3.Gameplay.GameStates.TravelHousehold.HouseholdId = 99; }
      if (k == 2) sPlayed[99] = true;   // a former household: played once
      if (k == 3) p.Logic.PlayerMoveable = true;
      if (k == 4) f.PlayerMoveable = true;
      if (k == 5) f.mOriginalHouseholdId = 1;
      if (k == 6) p.Logic.mOriginalHouseholdId = 0;
      if (k == 7) { Household.NpcHousehold = new Household(); Household.NpcHousehold.HouseholdId = 99; }
      if (k == 8) Household.ActiveHousehold = null;
      if (k == 9) sPlayedKnown = false;
      if (k == 10) p.Logic = null;
      if (k == 10) { if (!BuStaysBroken(p, f) || BuMayDestroy(p, f)) return 90; continue; }
      if (Out() || p.Doomed || sThWhy != null && k < 0 || check != "bornurn: trip check, parked 1 not attached 1 to destroy 0 kept 1") return 72 + k;
      p.Doomed = true; Save(); if (f.Destroyed != 0 || !sBuParked.ContainsKey(1)) return 100 + k;   // even if marked
      // Rodney 2026-12-24 (let the trip go, repair later): written, no refusal, a copy armed, urn and Sim ids logged
      left = ""; sSgKeepUrn.Clear(); p.Desc.SimDescriptionId = 0xAB;
      if (BuSaveRefuse(true, "travel") || sSgKeepUrn.Count != 1 || !left.StartsWith("bornurn: left out urn=0x0000000000000001 sim=0x00000000000000AB home=0x")) return 130 + k;
    }
    // a family that died out is only in the store; a set with gaps or a question that did not go out = own; a home of the player's; no lot
    sPlayedKnown = true; sPlayed.Clear();
    for (int k = 0; k < 6; k++) {
      p = Park(); p.Group.Fail = 99; f = Paged(); Unloadable();
      if (k == 0) storeId = 99;
      if (k == 1) sPlayedComplete = false;
      if (k == 2) storeSent = false;
      if (k == 3) f.LotCurrent.Household = Household.ActiveHousehold;
      if (k == 4) { f.LotCurrent.Household = new Household(); f.LotCurrent.Household.HouseholdId = 55; sPlayed[55] = true; }
      if (k == 5) f.LotCurrent = null;
      if (Out() || p.Doomed) return 150 + k;
      p.Doomed = true; Save(); if (f.Destroyed != 0 || !sBuParked.ContainsKey(1)) return 160 + k;
      storeId = 77; sPlayedComplete = storeSent = true; sPlayed.Clear();
    }
    // switch off: nothing marked or destroyed, the trip goes
    {
      p = Park(); p.Group.Fail = 99; f = Paged(); Unloadable(); Instantiator.kCloudedUrnTripDestroy = false;
      if (Out() || p.Doomed || check != "bornurn: trip check, parked 1 not attached 1 to destroy 0 kept 0") return 110;
      p.Doomed = true; Save(); if (f.Destroyed != 0 || CloudedIc.Log != "") return 112;
    }
    // a frame after a destroy, then the other parked urns are attached again
    p = Park(); p.Group.Fail = 99; f = Paged(); Unloadable(); Out(); BuPark other = new BuPark(); other.Guid = 2; sBuParked[2] = other; CloudedIdentityCore.Fail = 0;
    int slept = 0; Simulator.Yields = true; Simulator.OnSleep = delegate { slept++; BuSaveDetach(); }; Save(); if (f.Destroyed != 1 || slept != 1 || !other.In) return 120;
    Simulator.Yields = false;
    // a disposed record is never Fixup'd; its urn may go
    p = Park(); p.Group.Fail = 99; p.Desc.Drop(); f = Paged(); Unloadable(); if (Out() || !p.Doomed || p.Desc.Fixups != 0) return 8;
    // not loaded: no urn object to destroy
    p = Park(); p.Group.Fail = 99; if (Out() || p.Doomed) return 9;
    // the rounds of one trip home count an urn once
    p = Park(); p.Group.Fail = 99; Home(); Home(); if (counters[9695] != 1 || counters[9692] != 1) return 48;
    // no round of the trip home holds it; a game save drops the mark
    p = Park(); p.Group.Fail = 99; sThOut = sThBack = true; sThLast = false; if (BuTripRefuse()) return 40;
    p = Park(); p.Group.Fail = 99; f = Paged(); Unloadable(); Out(); if (!p.Doomed || f.Destroyed != 0) return 43; sThOut = false; Instantiator.kCloudedUrnTripDestroy = false; BuSaveRefuse(false, "game"); if (p.Doomed) return 41; Instantiator.kCloudedUrnTripDestroy = true;
    // Rodney 2026-12-24: a game save marks a broken NPC urn too, is not refused, asks for no copy and destroys it; a household urn stays
    p = Park(); p.Group.Fail = 99; f = Paged(); Unloadable(); CloudedIc.Log = ""; if (BuSaveRefuse(false, "game") || !p.Doomed || sSgKeepUrn.Count != 0) return 44; Save(); if (f.Destroyed != 1 || CloudedIc.Log != "d") return 45;
    p = Park(); p.Group.Fail = 99; f = Paged(); Unloadable(); p.Logic.mOriginalHouseholdId = 1; BuSaveRefuse(false, "game"); if (p.Doomed) return 46; Save(); if (f.Destroyed != 0 || !sBuParked.ContainsKey(1)) return 47;
    // test ops do nothing without their switch
    sBuTestBreak = 0; if (BuTestOp(true) != "bornurn: test ops off" || sBuTestBreak != 0) return 42;
    return 0;
  }
  ${method(urn, 'static string BuTestOp(bool set)')}
}`, bu, [['urn-counted-each-round', swap(bu, 'was == slot) return;', 'false) return;')], ['left-counted-each-round', swap(bu, ' && !sThCounted.ContainsKey(0)', '')], ['no-last-try', swap(bu, 'if (BuDestroyArmed()) try { BuLastTry(); }', 'if (BuDestroyArmed()) try { }')], ['no-repair', swap(bu, 'p.Desc.Fixup();\n', ';\n')], ['linked-counted', swap(bu, 'if (p.In || BuUrnHolds(p, f)) continue;', 'if (p.In) continue;')],
  ['relative-less-kept', swap(bu, 'if (sBuWbClaimed.ContainsKey(p.Guid)) return false;', 'if (sBuWbClaimed.ContainsKey(p.Guid) || d.Relatives + d.Relationships == 0) return false;')],
  ['own-destroyed', swap(bu, ' || BuOwnUrn(p, f)) return false;', ') return false;')], ['own-holds-trip', swap(bu, 'else if (BuStaysBroken(p, f)) own++;', '')],
  ['former-goes', swap(bu, 'sPlayed.ContainsKey(id) || ', '')], ['travel-goes', swap(bu, '(away != null && id == away.HouseholdId)', 'false')], ['npc-goes', swap(bu, '(npc != null && id == npc.HouseholdId)', 'false')],
  ['moveable-goes', swap(bu, 'u.PlayerMoveable || ', '')], ['urn-moveable-goes', swap(bu, 'f.PlayerMoveable || ', '')], ['urn-home-goes', swap(bu, '|| (f.mOriginalHouseholdId != 0 && BuOwnId(f.mOriginalHouseholdId))', '')],
  ['died-out-goes', swap(bu, ' || DiagSend(6, 0)', '')], ['unsent-goes', swap(bu, '!DiagLine("played: ask " + id) || DiagSend(6, 0)', 'DiagLine("played: ask " + id) && DiagSend(6, 0)')], ['gaps-goes', swap(bu, '!sPlayedComplete || ', '')],
  ['no-lot-goes', swap(bu, 'f.LotCurrent == null || f.LotCurrent.Household == Household.ActiveHousehold || HouseholdPlayed(f.LotCurrent.Household)', 'f.LotCurrent != null && (f.LotCurrent.Household == Household.ActiveHousehold || HouseholdPlayed(f.LotCurrent.Household))')], ['home-goes', swap(bu, 'f.LotCurrent.Household == Household.ActiveHousehold || ', '')], ['played-home-goes', swap(bu, ' || HouseholdPlayed(f.LotCurrent.Household)', '')],
  ['no-id-goes', swap(bu, 'id == 0 || ', '')], ['unread-goes', swap(bu, '!sPlayedKnown || ', '')],
  ['after-save-kept', swap(bu, 'if (sBuWbClaimed.ContainsKey(p.Guid)) return false;', 'if (sBuWbClaimed.ContainsKey(p.Guid) || d.AfterLastSave) return false;')],
  ['kept-refused', swap(bu, 'if (left == 0) return false;', 'if (left == 0) return false; else if (left > 0) return true;')], ['kept-no-copy', swap(bu, 'sSgKeepUrn.Add(p.Guid);', ';')], ['ids-not-logged', swap(bu, 'if (sSgKeepUrn.Contains(p.Guid))', 'if (false)')],
  ['switch-ignored', swap(bu, 'return Instantiator.kCloudedUrnTripDestroy;', 'return true;')], ['not-reattached', swap(bu, 'try { BuSaveAttach(); } catch (Exception x) { ShortcutLog', 'try { } catch (Exception x) { ShortcutLog')],
  ['linked-destroyed', swap(bu, ' || BuUrnHolds(p, f) || BuOwnUrn', ' || BuOwnUrn')], ['linked-left-broken', swap(bu, 'if (BuUrnHolds(p, GameObject.GetObject<Urnstone>(new ObjectGuid(p.Guid)))) continue;', '')],
  ['never-destroyed', swap(bu, 'f.Destroy();', ';')], ['stays-in-inventory', swap(bu, 'inv.TryToRemove(f);', ';')],
  ['doomed-counted', swap(bu, 'if (p.Doomed || !p.Failed && BuUrnHolds', 'if (BuUrnHolds')], ['healthy-goes', swap(bu, 'p.In || p.Stuck || !BuMayDestroy', '!BuMayDestroy')], ['ghost-goes', swap(bu, '|| d.IsPlayableGhost ', '')],
  ['member-goes', swap(bu, 'm.SimDescriptionId == d.SimDescriptionId', 'false')], ['out-blocked', swap(bu, 'if (p.Doomed) doomed++;', 'if (p.Doomed) {}')], ['mark-stays', swap(bu, 'if (kind != CloudedSaveGuardCore.kHold) BuUnmark();', '')]]);


// ---- the played file clears while the households are asked: the load stays unknown and the aggressive tier stands down
const plw = method(fix('PlayedHouseholds.cs'), 'static void PlayedWorldLoad()');
const gateText = fix('SaveCleanupSpread.cs');
const gateAt = gateText.indexOf('if (aggr && !sPlayedKnown)');
const aggrGate = gateText.slice(gateAt, gateText.indexOf('int cap =', gateAt));
behaviour('played-whole-first', (body) => `using System; using System.Collections.Generic;
class Household { public ulong HouseholdId; public static List<Household> sHouseholdList = new List<Household>(); public static Household ActiveHousehold; }
class Event {} enum ListenerAction { Keep } enum EventTypeId { kHouseholdSelected } delegate ListenerAction Cb(Event e);
static class EventTracker { public static object AddListener(EventTypeId i, Cb c) { return null; } public static void RemoveListener(object o) {} }
delegate void Quit();
static class World { public static event Quit OnWorldQuitEventHandler; }
static class GameStates { public static bool IsNewGame, IsTravelling; }
static class GameUtils { public static int GetCurrentWorld() { return 1; } }
static class SimClock { public static long CurrentTicks; }
static class ClearNpcCore { public static bool Stamped(bool a, bool b) { return a && !b; } public static bool Complete(bool a, bool b, bool c, bool d) { return a && d; } }
static class T {
  static Quit sPlayedQuit; static Dictionary<ulong, bool> sPlayed = new Dictionary<ulong, bool>(); static bool sPlayedStoreReady, sPlayedComplete, sPlayedKnown;
  static string sPlayedKey; static object sPlayedNear, sPlayedListener; const ulong kPlayedSinceNew = 1;
  static string PlayedSaveKey() { return "K"; } static void MarkPlayed(Household h) {} static int[] PatchCounters() { return new int[512]; }
  static void DiagLine0() {}
  // the file holds household 5 and 6; it is locked until line number clearAt
  static int lines, clearAt; static string last;
  static bool DiagLine(string s) { last = s; lines++; return true; }
  static bool DiagSend(int a, int b) { bool read = lines >= clearAt; if (last == "played: whole") return read; if (last == "played: ask 5" || last == "played: ask 6") return read; return !last.StartsWith("played: ask") && !last.StartsWith("played: sealis"); }
  ${body}
  static bool Gate() { bool aggr = true; int[] c = PatchCounters(); ${aggrGate} return aggr; }
  static int Main() {
    Household.sHouseholdList.Add(new Household { HouseholdId = 5 }); Household.sHouseholdList.Add(new Household { HouseholdId = 6 });
    bool stood = false, ran = false;
    for (clearAt = 0; clearAt < 12; clearAt++) {
      lines = 0; PlayedWorldLoad();
      bool all = sPlayed.ContainsKey(5) && sPlayed.ContainsKey(6);
      if (Gate() && !all) return 1;
      if (Gate()) ran = true; else stood = true;
    }
    return ran && stood ? 0 : 2;
  }
}`, plw, [['whole-after-asks', ((s) => { const w = 'sPlayedKnown = sPlayedStoreReady && DiagLine("played: whole") && DiagSend(6, 0);'; return swap(swap(s, w, ''), 'if (sPlayedListener != null)', w + ' if (sPlayedListener != null)'); })(plw)]]);

// ---- the outbound boarding check: a lost urn cancels with one notice of ours, a healthy one goes, no parked urn = no hold ----
const th = fix('CloudedTravelHold.cs');
const board = [method(th, 'static bool ThWork()'), method(th, 'static void ThNotice()'), method(th, 'public static bool BoardHook('), method(th, 'static int ThFareStart('), method(th, 'static void ThFareEnd('), method(th, 'static void ThFlagDrop()')].join('\n');
behaviour('th-board', (body) => `using System; using System.Collections.Generic;
class Household {} class Sim {} enum WorldName { A } class Out { public int Count; } static class TravelUtil { public static bool PlayerMadeTravelRequest; }
static class Simulator { public static bool CheckYieldingContext(bool b) { return false; } public static void AddObject(object o) {} public static object GetTask(int g) { return null; } }
namespace Sims3.Gameplay { public class OneShotFunctionTask { public OneShotFunctionTask(Action a) {} } }
class CloudedTravelFare { public CloudedTravelFare(int c) {} public bool Over { get { return false; } } public int End(bool r) { return 0; } }
class ThWatch { public Household Home; public CloudedTravelFare Fare; public int No; public void Run() {} }
class StyledNotification { public enum NotificationStyle { kSystemMessage } public class Format { public Format(string s, NotificationStyle n) {} } public static int Ea; public static void Show(Format f) { Ea++; } }
namespace Sims3.Gameplay.Utilities { public static class Localization { public static string LocalizeString(string s) { return s; } } }
static class T {
  static bool sThOut, urnBad; static string sThWhy; static Out none = new Out(); static Out SgOut() { return none; } static int SgOutCount() { return SgOut().Count; }
  static List<ulong> sSgNoScript = new List<ulong>(), sSgShort = new List<ulong>(), sCbChecks = new List<ulong>(), sSpiLoading = new List<ulong>(); static object sFpoIt, sRcSlice; static int sSpiFlight;
  static Dictionary<ulong, int> sBuParked = new Dictionary<ulong, int>();
  static Dictionary<int, CloudedTravelFare> sThFares = new Dictionary<int, CloudedTravelFare>(); static int sThFareNo;
  static int sThHome; static int ThCost(List<Sim> s) { return 0; } static void ThPay(Household h, int a) {}
  static int ours, holds, ea; static int[] counters = new int[10000]; static int[] PatchCounters() { return counters; }
  static int unmarks; static bool eaNo; static void BuUnmark() { unmarks++; } public static class CloudedCore { public static bool TripWait; }
  static void SgNotice(string s) { ours++; } static void ThLog(string s) {} static void SaveFreeze(string s) {} static void SaveThaw() {} static bool SbLent() { return false; } static bool SbBusy() { return false; } static bool ThOn() { return true; }
  static string BoardState(Household h, List<Sim> s) { return ""; } static string BoardRefusal(List<Sim> s, WorldName w) { return ""; }
  static bool BoardOrig(Household h, List<Sim> s, WorldName w, bool move) { ea++; return !sThOut && !eaNo; }
  static bool ThWaitTry(string why, int fare) { if (!ThWork()) return true; holds++; if (!urnBad) return true; sThWhy = "trip 1"; return false; }
  ${body}
  static int Main() {
    if (!BoardHook(null, null, WorldName.A, false) || holds != 0 || ea != 1) return 1;   // no parked urn: no hold
    sBuParked[1] = 1; if (!BoardHook(null, null, WorldName.A, false) || holds != 1 || ea != 2 || ours != 0 || sThOut || ThWork()) return 2;   // healthy: goes; other holds see no urns
    urnBad = true; if (BoardHook(null, null, WorldName.A, false) || ea != 2 || ours != 0 || StyledNotification.Ea != 0 || sThOut) return 3;   // a refused hold: EA's caller says it
    ThNotice(); if (StyledNotification.Ea != 1) return 4;
    urnBad = false; unmarks = 0; if (!BoardHook(null, null, WorldName.A, false) || unmarks != 0) return 5;   // goes: the marks wait for the travel save
    sThOut = true; BoardHook(null, null, WorldName.A, false); if (!sThOut) return 7; sThOut = false;   // a sleeping hold's flag outlives a second board
    unmarks = 0; eaNo = true; return !BoardHook(null, null, WorldName.A, false) && unmarks == 1 ? 0 : 6;   // cancelled by EA: no urn goes
  }
}`, board, [
  ['urns-not-counted', swap(board, '|| sThOut && sBuParked.Count > 0', '')], ['every-hold', swap(board, 'sThOut && sBuParked', 'sBuParked')], ['flag-left-on', swap(board, 'finally { if (!was) sThOut = false; }', 'finally { }')], ['second-board-clears', swap(board, 'finally { if (!was) sThOut = false; }', 'finally { sThOut = false; }')], ['goes-anyway', swap(board, 'if (!held)', 'if (false)')], ['cancel-keeps-mark', swap(board, 'if (!go) { BuUnmark(); CloudedCore.TripWait = false; }', '')]]);
// rule 12-27: both write delegates judge the urns (and lots) at the write, where nothing refuses
const judge = method(sbs, 'static void SgWriteJudge(bool travel, string kind, bool notSettled)');
wiring('bu-write', (s: string[]) => s[0].split('SgWriteJudge(travel, kind, notSettled);').length === 3 && s[1].includes('SaveRun.Cur.sSgWrite = true;') && s[1].includes('BuSaveRefuse(travel, kind)') ? [] : ['both write delegates must judge the parked urns'],
  [method(sbs, SB_RUN_ONCE), judge], [['not-judged', [swap(sbs, 'SgWriteJudge(travel, kind, notSettled); return CnCopy', 'return CnCopy'), judge]], ['urns-skipped', [method(sbs, SB_RUN_ONCE), swap(judge, 'BuSaveRefuse(travel, kind);', ';')]]]);

// ---- the marked urns go only in SgKeepWrite, after the judge: never on the copy-only path ----
const wr = ((m) => m.slice(m.indexOf('write = delegate {'), m.indexOf('uint r = 1;')))(method(sbs, SB_RUN_ONCE));
behaviour('bu-destroy', (body) => `static class T {
  delegate uint W(); static string log; static int no; static bool live = true;
  static bool CbLive() { return live; } static void RsSaveCheck() {} static void SgWriteJudge(bool t, string k, bool n) { log += "J"; }
  static uint SgManifestWrite(bool t, string k, W w) { return w(); } static uint SgKeepWrite(bool t, string k, W w) { log += "K"; return w(); } static uint FcL1SaveWrite(W w) { return w(); } static uint CnCopy(W w) { log += "C"; return 11; } class SaveRun { public static SaveRun Cur = new SaveRun(); public string NoPageIn; } static uint SgSampleWrite(bool t, string k, string n, W w) { log += "S"; return w(); } static string warn = null; static bool kept = false; static int copied; static bool blocked; static void SgNotWritten() {} static int SbCopyOld(bool t) { return 1; } static string sSgName = "a"; static class CloudedSaveGuardCore { public static bool TargetGone; public const string kHold = "h"; }
  static string Run(bool travel, bool copy) { log = ""; bool notSettled = false, asked = false; string kind = "x"; W write; W ea = delegate { log += "W"; return 0; };
${body}
    return write() + log; }
  static int Main() {
    if (Run(true, false) != "0JKW" || Run(false, false) != "0JKW") return 1;
    if (Run(true, true) != "11JC" || Run(false, true) != "11JC") return 3;
    live = false; if (Run(false, false) != "0KW" || Run(true, true) != "11") return 2;
    return 0;
  } }`, wr, [['unjudged', swap(wr, 'if (CbLive()) SgWriteJudge(travel, kind, notSettled); if ((warn != null || kept) && kind != CloudedSaveGuardCore.kHold) { copied = SbCopyOld(travel); if (blocked = copied == -1 && !travel && CbLive() && sSgName.Length > 0 && !CloudedSaveGuardCore.TargetGone) { SgNotWritten(); return 11; } } return SgKeepWrite', 'return SgKeepWrite')], ['keep-on-copy', swap(wr, 'return CnCopy(ea);', 'return SgKeepWrite(travel, kind, ea);')]]);
wiring('bu-destroy-only', (s: string) => (s.match(/BuDestroyAtWrite\(\);/g) || []).length === 0 && (fix('CloudedSaveGuard.cs').match(/BuDestroyAtWrite\(\);/g) || []).length === 1 && !fix('CloudedTravelHold.cs').includes('BuDestroy') ? [] : ['one call, in SgKeepWrite'], sbs,
  [['second-call', sbs + '\nBuDestroyAtWrite();']]);

// ---- a travel save whose copy failed or could not be armed does not count as copied: the old save is still there ----
const keep = method(fix('CloudedSaveGuard.cs'), 'static uint SgKeepWrite(bool travel, string kind, SgWriteFn ea)');
behaviour('keep-travel', (body) => `using System; using System.Collections.Generic;
delegate uint SgWriteFn();
class SgEntry { public string Kept; public ulong Id; public bool Whole; }
class SaveRun { public static SaveRun Cur = new SaveRun(); public bool sSgCopied, sSgCopyHeld, sSgNewName, sSgKeepOld, sSgWrite, sSgArmed, sSgFresh, sSgTaken; public System.Collections.Generic.List<string> sSgSaid = new System.Collections.Generic.List<string>(); }
static class CloudedSaveGuardCore { public const int kUrnCopied = 1, kUrnNoOld = 2, kUrnNoCopy = -1, kUrnEarlier = 3, kUrnKeptBackup = 4, kUrnNotTried = 5, kUrnNoRoom = 6, kUrnLost = 7; public static string UrnNotice(int u, int c, string s, bool t) { return "urn " + c; } public static bool TargetGone; public static string UrnGoneNotice(int n) { return "gone " + n; } public const string kHold = "hold"; public static bool Written(bool t, string k) { return t; } public const string kCheckThrewAgain = ""; public static bool Separate = true; public static bool RefuseAllowed(string k) { return Separate && (k == "game" || k == "background" || k == "forced"); } public static string NoCopyNotice(bool o, int a, int b, int u, int t) { return ""; } public static string KeepNotice(int a, int b, bool c, int d, int e, int f = 0) { return c ? "" : "U"; } public static string KeepResult(int a, int r) { return ""; }
  ${method(fix('CloudedSaveGuardCore.cs'), 'public static bool KeepWarned(')} public static bool KeepRefused(bool s, int a, int r, uint w) { return s && a == 1 && r == -1 && w != 0; } public const int kOutCopied = 0, kOutEarlier = 1, kOutNoOld = 2, kOutNone = 3, kOutCopiedLate = 4; public const string kEarlierNoCopy = "", kKeepRefused = "", kKeepFailed = "F", kKeepFailedTrip = "T", kOutNoCopy = "", kBackground = "background save", kMove = "move save"; public static bool Quiet(string kind) { return kind == kBackground; } public static string UnarmedNotice(int a, int b, int c, int d) { return ""; }
  ${method(fix('CloudedSaveGuardCore.cs'), 'public static bool UnarmedRefuses(')} }
static class CloudedIc { public static int Arm, Res, Arms, Back; public static int KeepFrom(string s) { return 1; } public static int Carry(int op, uint a, int b) { if (op == 28) return Back; if (op == 12) Arms++; return op == 12 ? Arm : Res; } }
static class T {
  static Dictionary<ulong, string> sSgNoScript = new Dictionary<ulong, string>();
  static int SgCopyDeferred(bool travel) { return 0; } static List<SgEntry> sSgShort = new List<SgEntry>();
  ${method(fix('CloudedSaveGuard.cs'), 'static void SgMarkCopied(ulong id, string name)')}
  ${fix('CloudedSaveGuard.cs').match(/^ *const string kSgNotSaved = .*$/m)![0]}
  ${method(fix('CloudedSaveGuard.cs'), 'static int SbKeepOld(string file, uint aside)')}
  ${method(fix('CloudedSaveGuard.cs'), 'static int SbSafeOld(bool aside)')}
  ${fix('CloudedSaveGuard.cs').match(/^ *static string SgRenamed\(.*$/m)![0]}
  static List<SgEntry> sSgKeepShort = new List<SgEntry>(); static List<ulong> sSgKeepNoScript = new List<ulong>(), sSgKeepUrn = new List<ulong>();
  const ulong kSgOutThrew = ulong.MaxValue - 1, kSgShortThrew = ulong.MaxValue - 2, kSgUrnThrew = ulong.MaxValue - 3; static bool IsThrowKey(ulong id) { return id >= kSgUrnThrew && id <= kSgOutThrew; }
  static Dictionary<ulong, string> sSgNoScriptKept = new Dictionary<ulong, string>(), sBuKept = new Dictionary<ulong, string>(), sSgOutKept = new Dictionary<ulong, string>(); static List<ulong> sSgKeepOut = new List<ulong>(); static void SgOutWarn(List<ulong> a, int how) {}
  static Dictionary<string, int> sSgTold = new Dictionary<string, int>(); static int sSgSave = 1; static string sSgName = "a";
  static void SgKeptTold(int r) {} static bool sSgNoRun; static Dictionary<string, bool> sSgNoCopy = new Dictionary<string, bool>(); static bool SgStrictNative() { return true; } static void SgDisarm() {} static void SgCopyLoaded(string k) {}
  static void SgSplit(string f) {} static void SgNotWritten() { SgSay(kSgNotSaved); }   // the real one (new name or notice) is in saveguard/run.ts
  static bool CbLive() { return true; } static string SgTripSave() { return "a.sims3"; } static void SgThrew(int a, string b, Exception x) {} static void SgNotice(string s) {} static string said = ""; static void SgSay(string s) { said += s; } static Dictionary<ulong, bool> sSgCopyTold = new Dictionary<ulong, bool>(); static void ShortcutLog(string s) {} static void DiagLine(string s) {} static int[] PatchCounters() { return new int[10000]; }
  static string order = ""; static void BuDestroyAtWrite() { order += "D"; } static bool SgNewNameFollows(string kind) { return CloudedSaveGuardCore.RefuseAllowed(kind); } static void SgUnsureCopy(bool travel) { }
  static Dictionary<string, bool> sSgUrnTold = new Dictionary<string, bool>(); static void SgUrnMiss(List<ulong> ids) { } static int SgUrnOp(int op, string file, int how, int urns) { return urns > 0 && op == 34 && how != 2 ? CloudedIc.Res : 0; }
  ${method(fix('CloudedSaveGuard.cs'), 'static int SgUrnState(')}
  ${method(fix('CloudedSaveGuard.cs'), 'static void SgSayUrn(')}
  ${body}
  ${method(fix('CloudedSaveGuard.cs'), 'static void SgBackstopTell(string kind)')}
  static string Write(bool travel, string kind, bool listed) { CloudedIc.Arm = 1; CloudedIc.Res = -1; sSgKeepShort.Clear(); if (listed) sSgKeepShort.Add(new SgEntry()); order = ""; SgKeepWrite(travel, kind, delegate { order += "W"; return 5; }); return order; }
  static bool Marked(bool travel, int arm, int res, uint w) { CloudedIc.Arm = arm; CloudedIc.Res = res; sSgNoScriptKept.Clear(); sSgKeepNoScript.Add(1); SgKeepWrite(travel, "x", delegate { return w; }); return sSgNoScriptKept.ContainsKey(1); }
  static int Main() {
    if (Marked(true, 1, -1, 0) || Marked(true, 1, -1, 5) || Marked(true, -1, 0, 0) || Marked(true, 1, 2, 0)) return 1;   // no copy made, or none to make
    if (!Marked(true, 1, 1, 0)) return 2;
    if (Marked(false, -1, 0, 0)) return 4;   // unarmed: refused once, nothing marked
    sSgSave++;
    if (Marked(false, -1, 0, 0) || Marked(false, 1, -1, 0) || Marked(false, 1, -1, 5) || Marked(false, 1, 2, 0)) return 3;
    if (!Marked(false, 1, 1, 0)) return 5;
    sSgKeepNoScript.Clear();
    // broken NPC urns: destroyed before the write; not on a hold, not before a game save native can refuse (copy to make)
    if (Write(false, "game", false) != "DW" || Write(true, "travel", false) != "DW" || Write(true, "travel", true) != "DW") return 4;
    if (Write(false, "game", true) != "W" || Write(false, "hold", false) != "W") return 7;
    CloudedIc.Arms = 0; sSgKeepNoScript.Add(1); SgKeepWrite(false, "x", delegate { return 0; });
    if (CloudedIc.Arms != 0) return 6;   // one copy per save name
    // a copy that fails at the write is told (save, trip), a made one is not; with no SaveHook and no copy the notice before the write says so
    sSgSave++;
    said = ""; sSgKeepUrn.Add(1); SgKeepWrite(true, "x", delegate { return 0; }); if (!said.Contains("urn 5")) return 8;   // a trip makes no urn copy, told
    said = ""; sSgKeepNoScript.Add(5); Write(false, "x", false); CloudedIc.Res = -1; sSgKeepNoScript.Add(6); SgKeepWrite(false, "x", delegate { return 0; }); if (!said.Contains("F")) return 8;
    said = ""; sSgKeepNoScript.Add(7); SgKeepWrite(true, "x", delegate { return 0; }); if (!said.Contains("T")) return 9;
    said = ""; Marked(false, 1, 1, 0); if (said.Contains("F")) return 10;
    SaveRun.Cur = new SaveRun();
    // no SaveHook: a save that can be neither copied nor set aside is not written over, and the player is told; a trip goes on and is told
    CloudedSaveGuardCore.Separate = false; sSgNoScriptKept.Clear(); said = ""; if (Marked(false, -1, -1, 5) || !said.Contains(kSgNotSaved)) return 11;
    CloudedIc.Back = -2; said = ""; Write(false, "x", false); if (!said.Contains(kSgNotSaved)) return 13;
    said = ""; Write(false, CloudedSaveGuardCore.kHold, false); if (!said.Contains(kSgNotSaved)) return 16;
    said = ""; Marked(true, 1, 1, 0); if (!said.Contains(kSgNotSaved)) return 14;
    CloudedIc.Back = 3; said = ""; Write(false, "x", false); if (!said.Contains("renamed")) return 15; CloudedIc.Back = 0;
    said = ""; Marked(true, -1, 0, 0); return said.Contains("U") ? 0 : 12;
  }
}`, keep, [['backstop-not-told', swap(keep, 'SgBackstopTell(kind);\n            //', '//')], ['backstop-not-told-plain', swap(keep, 'SgBackstopTell(kind);\n                if', 'if')], ['unarmed-marked', swap(keep, 'res == 1 && name', '(res == 1 || armed != 1) && name')], ['failed-marked', swap(keep, 'res == 1 && name', 'res != 0 && name')], ['no-file-marked', swap(keep, 'res == 1 && name', '(res == 1 || res == 2) && name')],
  ['refusable-destroys', swap(keep, '(sh.Count + ns.Count + ouNew.Count == 0 || CloudedSaveGuardCore.Written(travel, kind))', 'true')], ['never-destroys', swap(keep, 'BuDestroyAtWrite();', ';')],
  ['after-write', swap(swap(swap(keep, 'BuDestroyAtWrite();', ';'), 'uint r = ea();', 'uint r = ea(); BuDestroyAtWrite();'), 'try { w = ea(); }', 'try { w = ea(); BuDestroyAtWrite(); }')], ['copied-twice', swap(keep, 'sSgNoScriptKept.TryGetValue(o, out m) && m.Contains(name)', 'false')],
  ['failed-copy-silent', swap(keep, 'SgSay(travel ? CloudedSaveGuardCore.kKeepFailedTrip : CloudedSaveGuardCore.kKeepFailed);', ';')]]);

// ---- a new freeze clears the mark of a destroyed waiting save ----
const sf = method(sbs, 'static void SaveFreeze(string why)');
behaviour('freeze-new', (body) => `static class T { static bool sSaveBarrier = true, sSbDead = true; static string sSbWhy; static void QsrSaveStarts() {}
  ${body}
  static int Main() { SaveFreeze("options"); return sSbDead ? 1 : 0; } }`, sf, [['stays-dead', swap(sf, 'sSbDead = false;', '')]]);

// ---- a missing urn: the file is copied before the write and noted after it ----
// each call by its whole line: the `// mutant:` comments quote the same text, so comment lines are dropped first
const urnCalls = ['SgUrnMiss(all);', 'urnCopy = SgUrnOp(34, target,', 'if (r == 0 && rule && !travel) SgUrnOp(35, target, 0, urns);', 'if (w == 0 && rule && !travel) SgUrnOp(35, target, 0, urns);'];
const sgCode = sg.replace(/^\s*\/\/.*$/gm, '');
wiring('bu-copy', (s: string) => { const m = method(s, 'static uint SgKeepWrite('); return urnCalls.filter((x) => !m.includes(x)); }, sgCode,
  [['urns-not-copied', swap(sgCode, urnCalls[1], 'urnCopy = 0 * (')], ['refused-not-noted', swap(sgCode, urnCalls[2], ';')], ['written-not-noted', swap(sgCode, urnCalls[3], ';')]]);

// ---- savewrite.cpp (native, no Win32 run here): the save's mark, the keep copy, the strict and copy-only refusals ----
// Ordered source rules per function (comments dropped, spaces folded). Their mutants are the file's own `// mutant:` lines, applied
// as tools/harness/run-mutants.ts does (marker lines masked, first match): every marker must still match the code and break a rule.
{
  const sw = src('native/ts3native/savewrite.cpp');
  const norm = (t: string) => t.replace(/\/\/.*$/gm, '').replace(/\s+/g, ' ');
  const inOrder = (name: string, body: string, parts: string[]) => {
    const b = norm(body), e: string[] = [];
    let at = 0;
    for (const p of parts) { const i = b.indexOf(norm(p), at); if (i < 0) { e.push(`${name}: missing or out of order: ${p}`); break; } at = i + norm(p).length; }
    return e;
  };
  const rules = (s: string): string[] => [
    // the mark: only a real travel save (bit 1) or no path leaves none; the traveling word (bit 2) never decides it
    ...inOrder('SwMarkFile', method(s, 'static const wchar_t* SwMarkFile('), ['return ((travel & 1) || !nhd || !nhd[0]) ? NULL : nhd;']),
    ...inOrder('SwNoteNhd', method(s, 'static void SwNoteNhd('), ['const wchar_t* nhd = (const wchar_t*)(info + kInfoNhdPath);',
      'if (Readable(nhd, 520 * sizeof(wchar_t)) && wcsnlen(nhd, 520) < MAX_PATH && EndsWithI(nhd, L".nhd")) WCpy(g_swNhd, nhd);']),
    // each save starts with no path and no written file, marks only the path its own info step noted, and leaves no arm, name or path
    ...inOrder('SaveGameHook', method(s, 'static DWORD __fastcall SaveGameHook('), ['g_swTravel = ((travelSave & 0xFF) ? 1 : 0) | ((traveling & 0xFF) ? 2 : 0);',
      'g_swNhd[0] = 0;', 'g_swDone[0] = 0;', 'const DWORD r = g_saveGameOrig(lsm, NULL, desc, travelSave, traveling);',
      'const wchar_t* const done = SwMarkFile(g_swTravel, g_swNhd);', 'ClSavePost(r, done);', 'if (r == 0 && done) WCpy(g_swDone, done);',
      'g_swKeepArm = 0, g_swKeepStrict = 0;', 'g_swKeepName[0] = 0;', 'g_swNhd[0] = 0;']),
    // the info step: path of a step that worked; the armed copy once, only after a step that worked; strict refuses a failed copy (counted);
    // copy only refuses after the copy; the manifest before the write, with the trip flag
    ...inOrder('SaveInfoHook', method(s, 'static DWORD __fastcall SaveInfoHook('), ['const DWORD r = g_saveInfoOrig(lsm, NULL, info, keepId, travelSave);',
      'if (r == 0) SwNoteNhd(info);', 'const bool mustBeNew = g_swMustBeNew;', 'g_swMustBeNew = false;',
      'if (r == 0 && mustBeNew && !(travelSave & 0xFF) && g_swNhd[0] && SwTargetThere()) {', 'g_swTaken = true;', 'return SW_KEEP_REFUSED;', 'if (g_swKeepArm) {', 'g_swKeepArm = 0;', 'g_swKeepRes = r == 0 ? SwKeepCopy(g_swNhd, t, (travelSave & 0xFF) != 0) : 0;',
      'if (g_swKeepStrict == 2 && g_swKeepRes == 1) WCpy(g_swKeepOnly, g_swKeepDst);', 'if (g_swKeepStrict && g_swKeepRes == -1) {', 'g_swKeepRefused++;',
      'g_swKeepStrict = 0;', 'return SW_KEEP_REFUSED;', 'if (!g_swKeepStrict && g_swKeepRes == -1 && !(travelSave & 0xFF)) {', 'if (GetFileAttributesW(g_swNhd) != INVALID_FILE_ATTRIBUTES) g_swAsidePending = true, g_swAsideOwn = own;', 'else if (!SwAsideNow(own)) return SW_KEEP_REFUSED;', 'if (r == 0 && g_swKeepStrict == 2) {', 'g_swKeepStrict = 0;', 'return SW_KEEP_REFUSED;',
      'if (r == 0 && ClSaveInfo(g_swNhd, (travelSave & 0xFF) != 0)) return SW_KEEP_REFUSED;',
      // a target folder without .nhd (EA makes no .backup of it) is kept first, once, or not written over
      'if (r == 0 && !(travelSave & 0xFF) && !(g_swArmed && g_swKeepRes == 1) && g_swNhd[0] && GetFileAttributesW(g_swNhd) == INVALID_FILE_ATTRIBUTES) {',
      'if (!SwAsideNow(true)) return SW_KEEP_REFUSED;']),
    // the rename that waited for the package write: done here, and a refusal ends EA's save
    ...inOrder('SaveBackupHook', method(s, 'static DWORD __fastcall SaveBackupHook('), ['if (g_swAsidePending) {', 'g_swAsidePending = false;',
      'const bool kept = SwAsideNow(g_swAsideOwn);', 'return kept ? 1 : 0;', 'if (!bakFree) {', 'if (!SwAsideNow(false)) {', 'return 0;', 'r = g_saveBackupOrig(lsm, NULL, name);']),
    ...inOrder('SwKeepAside', method(s, 'static int SwKeepAside('), ['if (GetFileAttributesW(dir) == INVALID_FILE_ATTRIBUTES && (GetLastError() == ERROR_FILE_NOT_FOUND || GetLastError() == ERROR_PATH_NOT_FOUND)) return 0;']),
    // op 13 only for an armed save; renamed or copied is asked of the folder
    ...inOrder('SwAsideNow', method(s, 'static bool SwAsideNow('), ['if (k >= 3) {', 'return false;',
      'const int res = GetFileAttributesW(dir) == INVALID_FILE_ATTRIBUTES ? 3 : 1;', 'if (g_swArmed) g_swKeepRes = res;', 'if (own && res == 3) g_swRkRes = 3;', 'return true;']),
    // op 12 / 13: no arm without the save hooks; strict as asked; copy only answers 2; a result read ends an unused copy-only request
    ...inOrder('SwKeep', method(s, 'static int SwKeep('), ['if (!arm) {', 'if (strict == 1) g_swKeepName[0] = 0;', 'if (strict == 1 || g_swKeepStrict == 2) g_swKeepArm = g_swKeepStrict = 0;', 'return g_swKeepRes;',
      'if (!ts3native_counters.saveReady) return 0;', 'if (!SwInfoHookLive()) return 0;', 'g_swKeepArm = 1, g_swKeepRes = 0;', 'g_swKeepStrict = strict;', 'return strict == 2 ? 2 : 1;']),
    ...inOrder('SwInfoHookLive', method(s, 'static bool SwInfoHookLive('), ['return Readable(p, 5) && p[0] == 0xE8 && g_swInfoSite + 5 + *(const DWORD*)(p + 1) == (DWORD)(uintptr_t)SaveInfoHook;']),
    // op 19: the copy outside a save: our folder gives the user folder, none = failed; the name is used once
    ...inOrder('SwKeepNow', method(s, 'static int SwKeepNow('), [String.raw`const wchar_t* const end = wcsstr(root, L"\\ts3native\\");`, 'if (!end) return -1;',
      'FlushWait(); // [SaveFlush]: its worker may still hold files of the save', 'SlimWait();',
      // a copy never moves the source; a rename takes one checked name, only under the user's Saves folder
      String.raw`const int r = gone ? 2 : !move ? (PathFmt(nhd, L"%.*s\\now.nhd", u, root) ? SwKeepCopy(nhd, t, true) : -1)`,
      String.raw`: SwKeepNameOk(g_swKeepName) && PathFmt(nhd, L"%.*s\\Saves\\%s\\now.nhd", u, root, g_swKeepName) ? SwKeepCopy(nhd, t, false, true) : -1;`,
      'g_swKeepName[0] = 0;', 'return r;']),
    ...inOrder('SwKeepThere', method(s, 'static int SwKeepThere('), ['return g_swKeepOnly[0] && GetFileAttributesW(g_swKeepOnly) != INVALID_FILE_ATTRIBUTES ? 1 : 2;']),
    // the .part rename is retried while a file is held, 20 times at most
    ...inOrder('SwRename', method(s, 'static bool SwRename('), ['if (MoveFileExW(part, dst, MOVEFILE_WRITE_THROUGH)) return true;',
      'if (i == 20 || (e != ERROR_SHARING_VIOLATION && e != ERROR_ACCESS_DENIED && e != ERROR_LOCK_VIOLATION)) return false;', 'Sleep(100);']),
    // a kept name is one .sims3 file name, checked before a trip's save is looked for under Saves
    ...inOrder('SwKeepNameOk', method(s, 'static bool SwKeepNameOk('), [String.raw`return wcslen(n) > 6 && EndsWithI(n, L".sims3") && !wcspbrk(n, L"\\/:*?\"<>|");`]),
    ...inOrder('SwTripSource', method(s, 'static bool SwTripSource('), ['const wchar_t* n = g_swKeepName;', 'if (!SwKeepNameOk(n)) return false;',
      String.raw`if (PathFmt(src, L"%s\\Saves\\%s", up, n)`]),
    // the copy: a trip's save by its name, else the folder of the world file; unreadable = failed, missing = no old save; never over a copy
    // of the same second (it counts only when byte for byte the same, else -2..-9); copied as .part and renamed when whole; a failed copy leaves no .part
    ...inOrder('SwKeepCopy', method(s, 'static int SwKeepCopy('), ['if (!nhd || !nhd[0] || wcsnlen(nhd, MAX_PATH) >= MAX_PATH || !EndsWithI(nhd, L".nhd")) return -1;',
      'if (travel) {', 'if (!SwTripSource(nhd, src)) return -1;', '} else {', 'WCpy(src, nhd);', 'CutLast(src);', 'if (!EndsWithI(src, L".sims3")) return -1;',
      'const DWORD a = GetFileAttributesW(src);', 'if (a == INVALID_FILE_ATTRIBUTES && GetLastError() != ERROR_FILE_NOT_FOUND && GetLastError() != ERROR_PATH_NOT_FOUND) return -1;',
      'if (a == INVALID_FILE_ATTRIBUTES) return 2;', 'if ((a & FILE_ATTRIBUTE_DIRECTORY) && SwEntries(src) == 0) return 2;', 'for (int i = 1;; i++) {', 'return -1;', 'WCpy(g_swKeepDst, dst);',
      'if (GetFileAttributesW(dst) == INVALID_FILE_ATTRIBUTES) break;', 'if (!move) if (SwSame(src, dst)) return ClSrcMoved(src, dst), 1;',
      'if (move) {', 'const bool moved = SwRename(src, dst);', 'if (moved) ClSrcMoved(src, dst);', 'return moved ? 1 : -1;',
      'if (!PathFmt(part, L"%s.part", dst)) return -1;', 'if (dir) RemoveTree(part); else DeleteFileW(part);',
      'bool ok = dir ? CopyTree(src, part) : CopyFileW(src, part, TRUE) && FlushPath(part);', 'const bool sizeBad = ok && !dir && !SameSize(src, part);',
      'ok = ok && !sizeBad && SwRename(part, dst);', 'const DWORD err = ok || sizeBad ? 0 : GetLastError();',
      'if (!ok && dir) RemoveTree(part);', 'else if (!ok) DeleteFileW(part);', 'if (sizeBad) Log(', '(size mismatch)', 'return ok ? 1 : -1;']),
    ...inOrder('SwLost', method(s, 'static int SwLost('), ['if (what == 3) return DeleteFileW(path) ? 1 : 0;', 'if (add) CreateDirectoryW(dir, NULL);',
      'add ? FILE_APPEND_DATA : GENERIC_READ', 'DWORD done = 0; outN = 0;', "in[n] = L'\\n';", 'size.QuadPart < (1 << 22)']),
    // docs/handoff/urn-save-through-1229, the note ops: nothing missing and no hold = no copy; a covering note = no copy; how 2 only notes hold;
    // rename only for how 1; a failed keep notes hold, a copy notes the source
    ...inOrder('SwUrnMiss', method(s, 'static int SwUrnMiss('), ['if (!id)', 'g_swMiss[g_swMissN++] = id;', 'else g_swMissOver = true;']),
    ...inOrder('SwNoteCovers', method(s, 'static bool SwNoteCovers('), ['sig && !g_swMissOver && sig == SwSig(src)', 'if (!found) return false;']),
    ...inOrder('SwUrnKeep', method(s, 'static int SwUrnKeep('), ['if (op == 35) {', 'if (!g_swMissN) DeleteFileW(path);', 'if (!hold) {', 'if (!g_swMissN) return 0;', 'if (SwNoteCovers(src, note, sig, ids)) return 0;',
      'if (how == 2) {', 'SwNoteWrite(path, 0, false);', 'int r = SwKeepCopy(nhd, t);', 'if (how == 1 && r == -1 && SwKeepCopy(nhd, t, false, true) == 1) r = 2;',
      'if (r == -1) SwNoteWrite(path, 0, false);', 'else if (r == 1) SwNoteWrite(']),
  ];
  const MARK = /^\s*\/\/ mutant: /, marks: string[] = [];
  const masked = sw.split('\n').map(l => MARK.test(l) ? `\u0000M${marks.push(l) - 1}\u0000` : l).join('\n');
  const own: [string, string][] = [];
  for (const l of marks) {
    const [name, from, to] = JSON.parse(l.replace(MARK, '')) as string[];
    const at = masked.indexOf(from);
    check(at >= 0, `savewrite marker matches the code: ${name}`);
    if (at >= 0) own.push([name, (masked.slice(0, at) + to + masked.slice(at + from.length)).replace(/\u0000M(\d+)\u0000/g, (_, i) => marks[+i])]);
  }
  check(own.length >= 36, `savewrite: ${own.length} markers read (36 expected at least)`);
  wiring('savewrite', rules, sw, own);
}

// ---- visa days once: EA counts before it asks for the trip home; held back, the trip that goes counts them once ----
const vd = ['static List<ThDay> ThDaysTake()', 'static void ThDaysApply(List<ThDay> days, int sign)', 'public static void ThHomeAsk(bool traveler)'].map((x) => method(thc, x)).join('\n').replace('public static void ThHomeAsk', 'static void ThHomeAsk');
const vh = method(thc, 'public void DaysHook(WorldName world, int days)');
behaviour('visa-days', (body) => `using System;
using System.Collections.Generic;
namespace Sims3.Gameplay { public class OneShotFunctionTask { public OneShotFunctionTask(Action a) {} } }
enum WorldName { A, China, Egypt, France }
struct ObjectGuid {}
static class T {
  class ThDay { public VisaManager Visa; public WorldName World; public int Days; }
  class VisaManager { public int N; public void DaysOrig(WorldName w, int d) { N += d; } public void UpdateDaysSpentInWorld(WorldName w, int d) { DaysHook(w, d); }
${body.split('//SPLIT')[1]} }
  class Sim { public VisaManager VisaManager = new VisaManager(); }
  class Household { public static Household ActiveHousehold; public List<Sim> AllActors = new List<Sim>(); }
  static class Simulator { public static object Task; public static int Added; public static object GetTask(ObjectGuid g) { return Task; } public static ObjectGuid AddObject(object o) { Added++; Task = o; return new ObjectGuid(); } }
  static List<ThDay> sThDays = new List<ThDay>(), sThHeld = new List<ThDay>(); static List<ThDay> sThNow; static ObjectGuid sThHome; static bool sThOut, on = true, work, boom; static int orig, off;
  static bool ThOn() { return on; } static bool ThWork() { if (boom) throw new Exception(); return work; } static void ThHomeTask() {} static void ThHomeOff() { off++; } static bool SbBusy() { return false; } static void SaveThaw() {} static void ThLog(string s) {} static void HomeOrig() { orig++; } static bool ThTrOn() { return on; } static void ThHomeGo(bool t) { HomeOrig(); } static void HomeHook() { ThHomeAsk(false); } static void ThHomeTrTask() {} static void ThSay(string s) {}
  static int[] counters = new int[10000]; static int[] PatchCounters() { return counters; }
${body.split('//SPLIT')[0]}
  static int Main() {
    Sim stays = new Sim(), early = new Sim(); Household.ActiveHousehold = new Household(); Household.ActiveHousehold.AllActors.Add(stays);
    VisaManager v = stays.VisaManager;
    v.UpdateDaysSpentInWorld(WorldName.A, 9); v.UpdateDaysSpentInWorld(WorldName.China, 0); if (sThDays.Count != 0) return 1;
    v.N = 0; v.UpdateDaysSpentInWorld(WorldName.China, 3); early.VisaManager.UpdateDaysSpentInWorld(WorldName.China, 2);
    HomeHook(); if (v.N != 3 || early.VisaManager.N != 2 || orig != 1 || sThDays.Count != 0 || Simulator.Added != 0) return 2;
    v.N = 0; work = true; v.UpdateDaysSpentInWorld(WorldName.Egypt, 3); early.VisaManager.N = 0; early.VisaManager.UpdateDaysSpentInWorld(WorldName.Egypt, 2);
    HomeHook(); if (v.N != 0 || early.VisaManager.N != 2 || orig != 1 || Simulator.Added != 1 || sThHeld.Count != 1 || sThHeld[0].Days != 3 || sThDays.Count != 0) return 3;
    v.UpdateDaysSpentInWorld(WorldName.Egypt, 4); HomeHook(); if (v.N != 0 || Simulator.Added != 1 || sThHeld.Count != 1 || sThHeld[0].Days != 4) return 4;
    HomeHook(); if (sThHeld.Count != 1 || sThHeld[0].Days != 4 || orig != 1) return 5;
    ThDaysApply(sThHeld, 1); if (v.N != 4 || sThDays.Count != 0) return 6;
    v.N = 0; boom = true; v.UpdateDaysSpentInWorld(WorldName.France, 5); HomeHook(); if (off != 0 || orig != 2 || v.N != 5) return 7;   // a throw goes anyway
    on = false; boom = false; v.N = 0; v.UpdateDaysSpentInWorld(WorldName.France, 5); HomeHook(); return v.N == 5 && orig == 3 && sThDays.Count == 0 ? 0 : 8;
  }
}`, vd + '//SPLIT' + vh, ([['not-taken-off', 'ThDaysApply(now, -1);', ';'], ['not-given-back', '}\n                    ThDaysApply(sThNow, 1);', '}\n                    ;'], ['own-call-counted', 'sThDays.Clear();   // our own call', ';   // our own call'],
  ['not-held', 'sThHeld = sThNow;\n', ';\n'], ['lost-on-throw', 'else try { ThDaysApply(sThNow, 1); }', 'else try { }'], ['newest-ignored', 'else if (sThNow.Count > 0) sThHeld = sThNow;', ''], ['other-world', '(world == WorldName.China ||', '(world == WorldName.A || world == WorldName.China ||'],
  ['all-actors-off', 'if (d.Visa == s.VisaManager) now.Add(d);', 'now.Add(d);']] as [string, string, string][]).map(([n, a, b]) => [n, swap(vd + '//SPLIT' + vh, a, b)] as [string, string]));

// ---- travel fare: EA takes it before the boarding check; a Sim reset while it waits in our hold never gets the refund ----
const tfare = method(fix('CloudedTravelHoldCore.cs'), 'public sealed class CloudedTravelFare');
const tf = tfare + '\n' + ['static int ThCost(List<Sim> sims)', 'static void ThPay(Household h, int amount)', 'sealed class ThWatch', 'static int ThFareStart(', 'static void ThFareEnd(', 'static void ThFlagDrop()', 'public static bool BoardHook('].map((x) => method(thc, x)).join('\n').replace('public static bool BoardHook', 'static bool BoardHook');
behaviour('travel-fare', (body) => `using System;
using System.Collections.Generic;
namespace Sims3.Gameplay { public class OneShotFunctionTask { public Action A; public OneShotFunctionTask(Action a) { A = a; } } }
enum WorldName { A }
static class TravelUtil { public static bool PlayerMadeTravelRequest; public class SitInCarToTriggerTravel { public int TravelCost; } public class SitInMovingVanToTriggerTravelToUniversity { public int TravelCost; } }
static class GameStates { public static bool IsWorldShuttingDown, IsGameShuttingDown; }
class SaveRun { public static int Yield() { return 0; } public static void Back(int y) {} }
class Sim { public bool HasBeenDestroyed; public object CurrentInteraction; }
class Household { public int Funds; public void ModifyFamilyFunds(int n) { Funds += n; } }
static class Simulator { public static Action Task; public static Action OnSleep; public static void Sleep(uint t) { OnSleep(); } public static bool CheckYieldingContext(bool b) { return true; } public static void AddObject(Sims3.Gameplay.OneShotFunctionTask t) { Task = t.A; } public static object GetTask(int g) { return null; } }
static class T {
  static void SaveSleep(uint t) { Simulator.Sleep(t); }
  static Dictionary<int, CloudedTravelFare> sThFares = new Dictionary<int, CloudedTravelFare>(); static int sThFareNo;
  static int sThHome; static bool sThOut, work = true, held, boards, boom; static string sThWhy; static Action wait; static int mid;
  static bool ThOn() { return true; } static bool ThWork() { return work; } static bool ThWaitTry(string s, int fare) { wait(); return held; }
  static bool BoardOrig(Household h, List<Sim> s, WorldName w, bool m) { if (boom) throw new Exception(); return boards; }
  static string BoardState(Household h, List<Sim> s) { return ""; } static string BoardRefusal(List<Sim> s, WorldName w) { return ""; }
  public static class CloudedCore { public static bool TripWait; } static void BuUnmark() {} static void ThLog(string s) {} static void ThNotice() {} static void SaveFreeze(string s) {} static void SaveThaw() {} static bool SbLent() { return false; } static bool SbBusy() { return false; }
  static int[] counters = new int[10000]; static int[] PatchCounters() { return counters; }
  ${body}
  // EA has taken 100; the watcher runs for n yields while the Sim waits, the Sim alive or not
  static int Go(bool h, bool b, bool x, int yields, bool alive) {
    Household home = new Household(); home.Funds = -100; held = h; boards = b; boom = x; Simulator.Task = null; mid = 9999;
    List<Sim> sims = new List<Sim> { null, new Sim() }; sims[1].CurrentInteraction = new TravelUtil.SitInCarToTriggerTravel { TravelCost = 100 };
    wait = delegate {
      int left = yields; if (Simulator.Task == null) return;
      Simulator.OnSleep = delegate { if (alive) sThFares[sThFareNo].Beat(); if (--left <= 0) GameStates.IsWorldShuttingDown = true; };
      Simulator.Task(); GameStates.IsWorldShuttingDown = false; mid = home.Funds;
    };
    try { Board(home, sims); } catch (Exception) {}
    return sThFares.Count == 0 && !sThOut ? home.Funds : 9999;
  }
  static void Board(Household h, List<Sim> s) { if (!BoardHook(h, s, WorldName.A, false)) h.Funds += 100; }   // EA's caller refunds a refusal
  static int Main() {
    if (Go(true, true, false, 500, true) != -100) return 1;    // waits long, alive, goes: paid once
    if (Go(true, false, false, 500, true) != 0) return 2;      // EA's check refuses and refunds: nothing from us
    if (Go(false, false, false, 500, true) != 0) return 3;     // held back: we refund once
    if (Go(true, true, false, 500, false) != -100) return 4;   // taken for gone, then goes after all: taken again
    if (Go(true, false, false, 500, false) != 0) return 5;     // taken for gone, then EA refunds: ours taken back
    if (Go(false, false, false, 500, false) != 0 || mid != 0) return 6;    // gone: refunded while it still waits; held back: only once
    if (Go(true, true, true, 1, true) != 0 || Go(true, true, true, 500, false) != 0) return 7;   // EA's check throws: we refund, never twice
    work = false; if (Go(false, false, false, 0, false) != 0) return 8;   // no hold work: nothing tracked, only EA's own refund
    CloudedTravelFare f = new CloudedTravelFare(7);
    for (int i = 1; i < CloudedTravelFare.kIdleYields; i++) if (f.Watch() != 0) return 9;
    if (f.Watch() != 7 || f.Watch() != 0 || !f.Over) return 10;   // the Sim is reset and never comes back: refunded, once
    f = new CloudedTravelFare(7); for (int i = 0; i < 99; i++) f.Watch(); f.Beat(); if (f.Watch() != 0 || f.Watch() != 0) return 11;
    Household u = new Household(); int n = 0;   // a fare number this session does not know (a frame from a loaded save): never paid
    Simulator.OnSleep = delegate { if (++n > 500) GameStates.IsWorldShuttingDown = true; };
    ThWatch w = new ThWatch(); w.Home = u; w.Fare = new CloudedTravelFare(7); w.No = 12345; w.Run(); GameStates.IsWorldShuttingDown = false;
    if (u.Funds != 0 || n != 1) return 13;
    TravelUtil.SitInMovingVanToTriggerTravelToUniversity van = new TravelUtil.SitInMovingVanToTriggerTravelToUniversity { TravelCost = 40 };
    Sim v = new Sim(); v.CurrentInteraction = van; Sim dead = new Sim { HasBeenDestroyed = true, CurrentInteraction = new TravelUtil.SitInCarToTriggerTravel { TravelCost = 5 } };
    return ThCost(new List<Sim> { dead, v }) == 40 && ThCost(new List<Sim> { new Sim() }) == 0 && ThCost(null) == 0 ? 0 : 12;
  }
}`, tf, ([['no-refund-when-gone', 'mBack = true;\n            return mCost;\n        }\n\n        // the boarding', 'mBack = true;\n            return 0;\n        }\n\n        // the boarding'],
  ['beat-ignored', 'mSeen = mBeat; mIdle = 0; return 0;', 'mSeen = mBeat;'], ['not-taken-again', 'if (returned) return mBack ? -mCost : 0;', 'if (returned) return 0;'],
  ['double-refund', 'if (mBack) return 0;\n', '\n'], ['throw-kept', 'returned = true;\n', '\n'], ['returned-early', 'int fare = 0;\n', 'int fare = 0; returned = true;\n'],
  ['no-watcher', 'Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(w.Run));', ''], ['no-end', 'ThPay(household, fare.End(returned));', ''],
  ['watch-unpaid', 'ThPay(Home, Fare.Watch());', 'Fare.Watch();'], ['unknown-fare-paid', 'if (!sThFares.ContainsKey(No)) return;', ''], ['dead-sim-cost', ' || s.HasBeenDestroyed', ''], ['van-free', 'if (van != null) return van.TravelCost;', '']] as [string, string, string][]).map(([n, a, b]) => [n, swap(tf, a, b)] as [string, string]));

// ---- travel flag: another trip's finally clears EA's PlayerMadeTravelRequest while ours still waits ----
const tg = tf + '\n' + ['static bool ThWait(string why, int fare)', 'static bool ThOnce(string why)', 'static bool ThWaitTry(string why, int fare)', 'static void ThBeat(int no)'].map((x) => method(thc, x)).join('\n');
behaviour('travel-flag', (body) => `using System;
using System.Collections.Generic;
namespace Sims3.SimIFace { public class ResetException : Exception { } }
namespace Sims3.Gameplay { public class OneShotFunctionTask { public Action A; public OneShotFunctionTask(Action a) { A = a; } } }
enum WorldName { A }
struct ObjectGuid { public int N; }
static class TravelUtil { public static bool PlayerMadeTravelRequest; public class SitInCarToTriggerTravel { public int TravelCost; } public class SitInMovingVanToTriggerTravelToUniversity { public int TravelCost; } }
static class GameStates { public static bool IsWorldShuttingDown, IsGameShuttingDown; }
class SaveRun { public static SaveRun Cur = new SaveRun(); public static int Saves; public SaveRun ForHold() { return this; } public static int Hold() { return 0; } public static int Yield() { return 0; } public static void Back(int y) {} }
class Sim { public bool HasBeenDestroyed; public object CurrentInteraction; }
class Household { public int Funds; public void ModifyFamilyFunds(int n) { Funds += n; } }
static class Simulator { public static List<Action> Added = new List<Action>(); public static Action OnSleep; public static void Sleep(uint t) { OnSleep(); } public static bool CheckYieldingContext(bool b) { return true; }
  public static ObjectGuid AddObject(Sims3.Gameplay.OneShotFunctionTask t) { Added.Add(t.A); return new ObjectGuid(); } public static object GetTask(ObjectGuid g) { return g.N == 1 && !homeRuns ? null : ""; } public static bool homeRuns; }
static class T {
  static void SaveSleep(uint t) { Simulator.Sleep(t); }
  static Dictionary<int, CloudedTravelFare> sThFares = new Dictionary<int, CloudedTravelFare>(); static int sThFareNo, sSgSave;
  static bool sThAsked, sThOut, sThBusy, sThOk, boards, boom; static string sThWhy; static ObjectGuid sThTask, sThHome = new ObjectGuid { N = 1 };
  static bool ThOn() { return true; } static bool ThWork() { return true; } static void SgTripCheck() {} static void SgTripLoss() {} static bool ThAttempt() { return true; } static void ThTask() {}
  static bool BoardOrig(Household h, List<Sim> s, WorldName w, bool m) { if (boom) throw new Exception(); return boards; }
  static string BoardState(Household h, List<Sim> s) { return ""; } static string BoardRefusal(List<Sim> s, WorldName w) { return ""; }
  static void BuUnmark() {} static void ThLog(string s) {} static void ThNotice() {} static void SaveFreeze(string s) {} static void SaveThaw() {} static bool SbLent() { return false; } static bool SbBusy() { return false; }
  static int[] counters = new int[10000]; static int[] PatchCounters() { return counters; }
  public static class CloudedCore { public static bool TripWait; public delegate void TripSignFn(out int objects, out long stamp); public static TripSignFn TripSign; public static void TripStart() { TripWait = true; } }
  static void ThTripSign(out int objects, out long stamp) { objects = 0; stamp = 0; }
  ${body}
  // three sleeps, another trip's finally clears the flag during each
  static int sleeps, unset;
  static void Arm(bool ok) { sleeps = unset = 0; sThBusy = false; Simulator.OnSleep = delegate { if (!TravelUtil.PlayerMadeTravelRequest) unset++; if (++sleeps == 3) { sThOk = ok; sThBusy = false; } else TravelUtil.PlayerMadeTravelRequest = false; }; }
  static bool Board(bool asked, bool ok, bool go, bool x) {
    Arm(ok); boards = go; boom = x; TravelUtil.PlayerMadeTravelRequest = asked;
    try { BoardHook(new Household(), new List<Sim>(), WorldName.A, false); } catch (Exception) {}
    return sleeps == 3;
  }
  static int Main() {
    if (!Board(true, true, true, false) || unset != 0) return 1;    // cleared mid-hold: set again before every sleep
    TravelUtil.PlayerMadeTravelRequest = false;
    foreach (bool[] c in new bool[][] { new bool[] { true, true, false }, new bool[] { true, false, false }, new bool[] { false, false, false }, new bool[] { true, true, true } }) {
      Simulator.Added.Clear(); if (!Board(false, c[0], c[1], c[2]) || TravelUtil.PlayerMadeTravelRequest || Simulator.Added.Count != 2) return 2;   // a caller that never asked: go, EA refuses, held back, throw
    }
    Arm(true); TravelUtil.PlayerMadeTravelRequest = false; ThWait("edit other town", 0); if (sleeps != 3 || TravelUtil.PlayerMadeTravelRequest || unset != 3) return 3;
    Arm(true); GameStates.IsWorldShuttingDown = true; TravelUtil.PlayerMadeTravelRequest = false; ThWait("travel", 0); GameStates.IsWorldShuttingDown = false; if (unset != 3) return 4;   // quitting: EA's clear stands
    foreach (int cost in new int[] { 0, 100 }) {
      Household h = new Household(); Simulator.Added.Clear(); int no = ThFareStart(h, cost), n = 0;
      TravelUtil.PlayerMadeTravelRequest = true; Simulator.OnSleep = delegate { if (++n > 500) GameStates.IsWorldShuttingDown = true; };
      Simulator.Added[0](); GameStates.IsWorldShuttingDown = false;
      if (TravelUtil.PlayerMadeTravelRequest || h.Funds != cost) return 5;   // the waiter is reset and no finally runs: cleared, paid once
      ThFareEnd(no, h, false); if (h.Funds != cost) return 6;
    }
    Household a = new Household(); Simulator.Added.Clear(); ThFareStart(a, 100); int m = 0;
    TravelUtil.PlayerMadeTravelRequest = true; Simulator.OnSleep = delegate { sThFares[sThFareNo].Beat(); if (++m > 500) GameStates.IsWorldShuttingDown = true; };
    Simulator.Added[0](); GameStates.IsWorldShuttingDown = false;
    if (!TravelUtil.PlayerMadeTravelRequest || a.Funds != 0) return 7;   // alive: left set, nothing paid
    // two held trips, each waiter beats its own fare: B free or paid, joining paid A
    foreach (int cost in new int[] { 0, 70 }) {
      sThFares.Clear(); Simulator.Added.Clear(); Household p = new Household(), q = new Household();
      int na = ThFareStart(p, 100), nb = ThFareStart(q, cost), k = 0; CloudedTravelFare fa = sThFares[na], fb = sThFares[nb];
      sThBusy = false; Simulator.OnSleep = delegate { fa.Watch(); fb.Watch(); if (++k == 300) { sThOk = true; sThBusy = false; } };
      ThWait("travel", na);
      if (fa.Over || !fb.Over) return 8;   // A waits and beats A only
      k = 0; fb = new CloudedTravelFare(cost); fa = new CloudedTravelFare(100); sThFares[na] = fa; sThFares[nb] = fb; sThBusy = false;
      ThWait("travel", nb);
      if (fb.Over || !fa.Over) return 9;
    }
    // a gone waiter while another held trip is alive: the flag stays until that one is off too
    sThFares.Clear(); Simulator.Added.Clear(); Household g = new Household(); ThFareStart(g, 100); int other = ThFareStart(g, 0), z = 0;
    TravelUtil.PlayerMadeTravelRequest = true; Simulator.OnSleep = delegate { sThFares[other].Beat(); if (++z > 500) GameStates.IsWorldShuttingDown = true; };
    Simulator.Added[0](); GameStates.IsWorldShuttingDown = false;
    if (!TravelUtil.PlayerMadeTravelRequest || g.Funds != 100) return 10;
    ThFareEnd(other, g, false); ThFlagDrop(); if (TravelUtil.PlayerMadeTravelRequest) return 11;   // the gone one does not count: not set for good
    // the same while the trip home is held
    sThFares.Clear(); Simulator.Added.Clear(); ThFareStart(g, 0); Simulator.homeRuns = true; z = 0;
    TravelUtil.PlayerMadeTravelRequest = true; Simulator.OnSleep = delegate { if (++z > 500) GameStates.IsWorldShuttingDown = true; };
    Simulator.Added[0](); GameStates.IsWorldShuttingDown = false; Simulator.homeRuns = false;
    if (!TravelUtil.PlayerMadeTravelRequest) return 12;
    // a second board that never asked reads the first waiter's set, then that waiter is gone and its watcher has run
    foreach (bool go in new bool[] { false, true }) {
      sThFares.Clear(); Simulator.Added.Clear(); int first = ThFareStart(g, 0); sThFares[first].Watch(); 
      for (int i = 0; i < CloudedTravelFare.kIdleYields; i++) sThFares[first].Watch();
      if (!Board(true, true, go, false) || TravelUtil.PlayerMadeTravelRequest != go) return 13;   // off: cleared; going: the trip is under way
    }
    // a second board that never asked and is off leaves the flag to the live first one
    sThFares.Clear(); ThFareStart(g, 0); Board(true, true, false, false); Arm(true); 
    return TravelUtil.PlayerMadeTravelRequest ? 0 : 14;
  }
}`, tg, ([['flag-not-kept', 'TravelUtil.PlayerMadeTravelRequest = true;\n', ';\n'], ['flag-any-hold', 'why == "travel" && ', ''], ['flag-at-quit', ' && !GameStates.IsWorldShuttingDown && !GameStates.IsGameShuttingDown) Travel', ') Travel'],
  ['flag-left-unasked', 'if (!asked || paid && !go) ThFlagDrop();', 'if (paid && !go) ThFlagDrop();'], ['flag-left-asked-off', 'if (!asked || paid && !go) ThFlagDrop();', 'if (!asked) ThFlagDrop();'], ['flag-left-gone', 'if (Fare.Gone) ThFlagDrop();', ''],
  ['beats-nothing', 'ThBeat(fare);   //', ';   //'], ['beats-newest', 'ThBeat(fare);   //', 'ThBeat(sThFareNo);   //'], ['drop-under-live', 'if (!f.Over) return;', 'if (f == null) return;'], ['gone-counts-live', 'if (!f.Over) return;', 'return;'], ['drop-under-home', 'if (Simulator.GetTask(sThHome) == null) Travel', 'Travel'],
  ['free-unwatched', 'fare = ThFareStart(household, ThCost(sims)); paid', 'paid']] as [string, string, string][]).map(([n, a, b]) => [n, swap(tg, a, b)] as [string, string]));

process.exit(failures() === 0 ? 0 : 1);
