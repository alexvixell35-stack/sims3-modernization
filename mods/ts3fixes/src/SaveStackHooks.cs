using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using ScriptCore;
using Sims3.SimIFace;
using Route = Sims3.SimIFace.Route;  // ScriptCore has a Route too

namespace Ts3Fixes
{
    // savestackmap (docs/1016 §9, off by default): a Sim that sleeps inside a hooked method is saved with the stack the game
    // without the mod would have, so a load without the mod goes on instead of starting the Sim over. Only what the save gets
    // is changed: the running stacks are never touched. Doubt or an error = the game's own writer, as before.
    // Household Sims are not exempt: the target is the unmodded game's own save, for everyone.
    public static partial class Fixes
    {
        static bool sSmWriting;  // EA's task writer runs: only then do the hooks below do anything
        static SmSave sSmSave;   // the running save, null = the switch is off, or a hook did not go in

        class SmSave
        {
            public readonly Dictionary<ulong, SaveStackMap.Result> Plans = new Dictionary<ulong, SaveStackMap.Result>();  // task -> its written form
            public readonly Dictionary<IntPtr, MethodInfo> Stubs = new Dictionary<IntPtr, MethodInfo>();  // stub in a written stack -> the game's name for it
            public readonly Dictionary<IntPtr, SmMethod> Methods = new Dictionary<IntPtr, SmMethod>();
        }

        // A method as it looks on a stack.
        class SmMethod
        {
            public bool Ours, Top, Same = true;
            public int Target, Level, Args;
            public bool HasThis;
            public Type[] Types;
            public SmTarget On;  // stub or hooked method: the record
        }

        // Filled by Patch, before the swap.
        class SmTarget
        {
            public int Id, Hooks;
            public MethodInfo Live;
            public Type Return;  // the game's
            public bool Reviewed = true, Route, Helpers = true, Walk;  // Walk: GoHomeHook / VirtualHomeHook, whose finally releases a walk style
            // for the log line per stack only (savestackmap stack:): the game's class and name, taken before the swap; the hooks on
            // it in the order they went in (the last runs first); the first hook not on sSmAllowed, the first not on sSmHelpers,
            // and the hook that holds a change while the body runs (BuRouteHook: Route.DoRouteFail)
            public Type Class;
            public string Name;
            public readonly List<Type> HookTypes = new List<Type>();
            public Type Unlisted, NoHelper, Holds;
        }
        class SmStub { public SmTarget On; public int Level; public bool Same; }

        static readonly Dictionary<IntPtr, SmTarget> sSmTargets = new Dictionary<IntPtr, SmTarget>();
        static readonly Dictionary<IntPtr, SmStub> sSmStubs = new Dictionary<IntPtr, SmStub>();

        // Hooks whose code after the game's body may be skipped once (docs/1016 §12 and §13 say why for each). Every other hook:
        // "not reviewed". A mapped stack resumes in the game's body and returns to the game's caller: the hook's lines after the
        // body do not run that one time. Each entry below: what those lines are, and why a household Sim loses nothing by it.
        static readonly Type[] sSmAllowed =
        {
            typeof(VnInst), typeof(FvRouteHook), typeof(RwRadialHook), typeof(SfHook), typeof(LoopIdleHook), typeof(SrSetupHook),
            typeof(ReceiveHook), typeof(SyncWaitHook), typeof(BuRouteHook),
            // every walk (docs/1016 §13.1): only UfFinishPlace, which acts on a route action in sUfFinishing; that list holds
            // unseen Sims only (flagged with UfWhy 0, which IsPlayerSim never gives) and is emptied at each world load
            typeof(UfFinishActionHook),
            typeof(SflRouteHook),        // `return PerformOrig(...)`: nothing after the body
            // Tend Garden (§13.1): counters and tendskip's memo (TsAfter, keyed by the running interaction, not saved): without
            // the entry the next plant is planned as the game does; TcRoute runs the body from a helper, so that stack is refused
            typeof(TsRouteHook),
            // doors, stairs, lanes (§13.2): counters, logs, memos and never-persisted alarms of our own (none saved);
            // answers changed only for Sims in scope (household only with its hh switch); portaladaptorleak's unsubscribe
            // after DoPortal is missed once (EA's own leak). Skipped = the game's answer, for every Sim
            typeof(LaneSnapHook), typeof(LaneSnapTraversalHook), typeof(PortalAdaptorHook), typeof(ShlLaneHook), typeof(ShlAcquireHook),
            typeof(LdsQueueHook), typeof(SwePortalHook), typeof(LkpHook), typeof(SnrBlockedHook), typeof(PortalReplanHook),
            // trips (§13.3): `return RunOrig()` after our lines before it; VisitCommunityLotHook's visitwalkfinish arrival is
            // unseen NPCs only (VisitTripBegin returns null for IsPlayerSim) and its finally forgets our own trip records
            typeof(VisitLotHook), typeof(GoToLotHook), typeof(GoToCommunityLotHook), typeof(VisitCommunityLotHook),
            typeof(VclSubHook0), typeof(VclSubHook1), typeof(VclSubHook2), typeof(VclSubHook3), typeof(VclSubHook4), typeof(VclSubHook5),
            // the EA laptop's dump of 2026-12-14 (§14): bouncerplace's placement runs before the body, `return RunOrig()` is last
            typeof(BouncerRunHook),
            // car legs: CtAfter (cartrip, CtBegin tracks no player Sim) and LegEnd (a replan skipped or a snap, LaneSnapUnseen false
            // for IsPlayerSim); skipped = EA's own leg result, for every Sim
            typeof(VehicleLegHook),
            // get-in: VlGiExit / VlGiLeft act on sVlGiActive (our memory, keyed by the Sim object of this session): after a load
            // the hook's own lines find no entry and do nothing either
            typeof(VlGetInCarHook),
            // paparazzicooldown: PpcAfterRun starts a cooldown, never for an exempt pair; the loop callback ends with the body
            typeof(PpcHook),
            // unseenservice: sSvcDone (our memory) answers for orders our code served, never a player's (tier 0); a load finds none
            typeof(SvcRunHook),
            typeof(SncPlayHook),          // shuffleboardnpccap: the cut runs before the body, `return RunOrig()` is last
            typeof(PrHook),               // paparazziradius: `return RouteOrig()` or our own copy of the walk, nothing after the body
            // the next deciding hooks (docs/1016 §16): crowdport's exit wait runs before the body, every path ends `return ExitOrig(...)`
            typeof(CpExitHook),
            // rhentryrelax: after a failed body an unseen NPC's relaxed entry (Relaxed returns false for IsPlayerSim and the selected
            // Sim before it acts); skipped = EA's failure. With a beforeEntering the body holds our wrapper: refused as "object of ours"
            typeof(RheEnterHook),
            typeof(CbTruckHook), typeof(IceCreamHook),  // food trucks (no Sim): the page-in and icecreamdirect's skip run before the body
            typeof(DanceFloorDiagHook),   // counters after the body; dancefloorlistguard / -diag run EA's steps from a helper: refused
            // elevparked: after the body only the memo of where the column's car stopped (sEpkCarAt, our memory); skipped = the next
            // boarding there waits EA's 7 minutes, or acts on the older memo; household only with elevparkedhh
            typeof(EpkApproachHook),
            // the receiver step log (§14.3): SwStep after SetupTwoPersonSocial and three more social steps, a log and synctime's step
            // record in our memory. Installed always (ApplySocialReplanLog), so without it SrSetupHook's method was never reviewed
            typeof(SwStepHook),
            // walks home (docs/1016 §15): after EA's Run, the finally releases the walk style EA's Run requested (gohomewalk /
            // vhomewalk); GoHomeHook's HgrRun is houseboatgangwayrescue (never IsPlayerSim), VirtualHomeHook's VfwLeave forgets
            // vhomefadewalk's memo (cleared at world quit). A stack is mapped only after the request was handed to the interaction
            // at the save's start (WalkHand.cs), so EA's Cleanup releases it; else "hook holds a change" (SmWalkFree)
            typeof(GoHomeHook), typeof(VirtualHomeHook),
            // the venue gate (R12, docs/370 sec. 237 PROPOSED): a refusal returns before the body; the pass branch ends
            // `return TestOrig(ii)` / `return InsertOrig(entry, index)`, nothing after the body (its page-in and flush run before it)
            typeof(VnTestGate), typeof(VnQueue)
        };

        // Of those, the hooks whose helpers between the hook and the game's body pass the hook's own arguments on and return the
        // body's answer as it is (docs/1016 §12). Every other hook: a helper between = "our helper calls the body". BuRouteHook
        // is not here: its rules walk other routes from helpers (BlockedUse.cs RouteUse, RouteSnap, RouteReach, RouteReach2,
        // RouteView, RouteSocial, RouteStuck) and put route changes back after the body (RouteJig, RouteUse, RouteReach2).
        static readonly Type[] sSmHelpers = { typeof(ReceiveHook), typeof(SyncWaitHook) };

        static void ApplySaveStacks()
        {
            if (!Patch(typeof(TaskStateCollection), "Write", null, typeof(SmWriteHook), "WriteHook", "WriteOrig")) SaveStackMap.Refused++;
            if (!Patch(typeof(TaskControl), "GetTaskContext", null, typeof(SmReadHook), "ContextHook", "ContextOrig")) SaveStackMap.Refused++;
            if (!Patch(typeof(TaskControl), "GetFieldValue", null, typeof(SmReadHook), "ValueHook", "ValueOrig")) SaveStackMap.Refused++;
            if (!Patch(typeof(TaskControl), "ResolveFieldReference", null, typeof(SmReadHook), "ResolveHook", "ResolveOrig")) SaveStackMap.Refused++;
        }

        // Called by Patch right before its swaps: afterwards reflection on t and the stub gives other answers. ea = the game's
        // parameter types, null = not known. A record without a swap is harmless: its body is then never found on a stack.
        static void SmRecord(MethodInfo t, Type hook, MethodInfo stub, Type[] ea)
        {
            SmTarget r;
            if (!sSmTargets.TryGetValue(t.MethodHandle.Value, out r))
            {
                r = new SmTarget();
                r.Id = sSmTargets.Count + 1;
                r.Live = t;
                r.Return = t.ReturnType;
                r.Class = t.DeclaringType;
                r.Name = t.Name;
                sSmTargets[t.MethodHandle.Value] = r;
            }
            if (Array.IndexOf(sSmAllowed, hook) < 0) r.Reviewed = false;
            if (Array.IndexOf(sSmHelpers, hook) < 0) r.Helpers = false;
            if (hook == typeof(BuRouteHook)) r.Route = true;
            r.HookTypes.Add(hook);
            if (r.Unlisted == null && Array.IndexOf(sSmAllowed, hook) < 0) r.Unlisted = hook;
            if (r.NoHelper == null && Array.IndexOf(sSmHelpers, hook) < 0) r.NoHelper = hook;
            if (hook == typeof(BuRouteHook)) r.Holds = hook;
            if (hook == typeof(GoHomeHook) || hook == typeof(VirtualHomeHook)) { r.Walk = true; if (r.Holds == null) r.Holds = hook; }
            if (stub != null)
            {
                SmStub s = new SmStub();
                s.On = r;
                s.Level = r.Hooks;
                s.Same = stub.ReturnType == r.Return && SaveNames.Same(SaveNames.TypesOf(stub), ea);
                sSmStubs[stub.MethodHandle.Value] = s;
            }
            r.Hooks++;
        }

        public class SmWriteHook : TaskStateCollection
        {
            public void WriteOrig(FastStreamWriter writer, IPersistWriter pw) { }  // receives EA's Write (docs/242)
            public void WriteHook(FastStreamWriter writer, IPersistWriter pw)
            {
                SmSave outer = sSmSave, s = null;
                bool nested = sSmWriting;
                if (nested) SaveStackMap.Nested++;  // a save inside a save: written as today, the outer one goes on after it
                else s = SmBegin();
                SfWatch watch = new SfWatch();
                watch.Waiting = sRoutableDepth.Tasks;  // tasks asleep in the routable check as their stacks are written
                try { SaveFailure += watch.OnFail; } catch (Exception) { }  // savefail detector (docs/1041): read-only, no switch
                sSmSave = s;
                sSmWriting = true;
                try { WriteOrig(writer, s == null ? pw : new SmWriter(pw, s)); }
                finally
                {
                    sSmSave = outer;
                    sSmWriting = nested;
                    try { SaveFailure -= watch.OnFail; } catch (Exception) { }
                    watch.Log();
                    sCheckHold = false;  // test hold: the save is written
                    if (s != null) SmLog();
                }
            }

            // WriteHook as released in v0.3.6 and v0.3.7, kept unused: a task saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released (tools/selftest/hookbodies checks it; comments and spacing may change).
            public void WriteHook_v037(FastStreamWriter writer, IPersistWriter pw)
            {
                SmSave outer = sSmSave, s = null;
                bool nested = sSmWriting;
                if (nested) SaveStackMap.Nested++;  // a save inside a save: written as today, the outer one goes on after it
                else s = SmBegin();
                SfWatch watch = new SfWatch();
                try { SaveFailure += watch.OnFail; } catch (Exception) { }  // savefail detector (docs/1041): read-only, no switch
                sSmSave = s;
                sSmWriting = true;
                try { WriteOrig(writer, s == null ? pw : new SmWriter(pw, s)); }
                finally
                {
                    sSmSave = outer;
                    sSmWriting = nested;
                    try { SaveFailure -= watch.OnFail; } catch (Exception) { }
                    watch.Log();
                    if (s != null) SmLog();
                }
            }
        }

        // savefail detector (docs/1041, no switch, read-only): the game raises SaveFailure per task its writer gave up on. Each one
        // is classed ours (a hook method or a value of this assembly is on its stack) or the game's own, and logged with its
        // frames. One line per save, also with 0 and 0, so a test can prove the detector ran. Counters: static, no registry slot.
        const int kSfLines = 50, kSfFrames = 12, kSfName = 80, kSfScan = 64, kSfLine = 700;  // task lines per session, frames / name / values scanned / line length
        static int sSfLines, sSfOursAll, sSfGameAll, sSfUnkAll;

        sealed class SfWatch
        {
            public int Ours, Game, Unk, Waiting;  // Unk: frames could not be read, counted apart from the game's
            // Never throws into the save.
            public void OnFail(ulong id, string message)
            {
                try
                {
                    string line;
                    bool unk;
                    bool ours = SfClassify(id, out line, out unk);
                    if (ours) { Ours++; sSfOursAll++; } else if (unk) { Unk++; sSfUnkAll++; } else { Game++; sSfGameAll++; }
                    if (sSfLines < kSfLines) { sSfLines++; DiagLine(line); }
                }
                catch (Exception) { Unk++; sSfUnkAll++; }
            }

            public void Log()
            {
                try { DiagLine("savefail: savefail_ours " + Ours + " savefail_game " + Game + " savefail_unknown " + Unk + " (session: ours " + sSfOursAll + " game " + sSfGameAll + " unknown " + sSfUnkAll + ") routable_waiting " + Waiting); }
                catch (Exception) { }  // the save itself is done
            }
        }

        static bool SfClassify(ulong id, out string line, out bool unreadable)
        {
            string why = null, names = "?", scope = "unknown", sim = "?";
            TaskFrame[] fs = null;
            try
            {
                TaskContext c;
                // Orig = the game's own call: no mapping, no dump, the frames as the game has them (needs the swap to have landed)
                if (SaveStackMap.Refused == 0 && SmReadHook.ContextOrig(id, false, out c)) fs = c.mFrames;
            }
            catch (Exception) { }
            if (fs != null)
            {
                try { sim = SmWho(id, fs, out scope); } catch (Exception) { }
                StringBuilder b = new StringBuilder();
                for (int i = 0; i < fs.Length && i < kSfScan; i++)
                {
                    MethodBase m = null;
                    try { m = MethodBase.GetMethodFromHandle(fs[i].mMethodHandle); } catch (Exception) { }
                    if (i < kSfFrames)
                    {
                        string n = m == null ? "?" : (m.DeclaringType == null ? "" : m.DeclaringType.Name + "::") + m.Name;
                        b.Append(i == 0 ? "" : ">").Append(n.Length > kSfName ? n.Substring(0, kSfName) : n);
                    }
                    if (why == null) why = SfFrameOurs(id, i, ref fs[i], m);
                }
                if (fs.Length > kSfFrames) b.Append(">+").Append(fs.Length - kSfFrames);
                names = b.ToString();
            }
            line = "savefail: task=" + id.ToString("x") + " scope=" + scope + " sim=" + sim + " ours=" + (why == null ? "no" : "yes") + " why=" + (why ?? (fs == null ? "unreadable" : "none")) + " frames=" + names;
            if (line.Length > kSfLine) line = line.Substring(0, kSfLine);
            unreadable = fs == null;
            return why != null;
        }

        static string SfFrameOurs(ulong id, int i, ref TaskFrame f, MethodBase m)
        {
            try { if (m != null && SmOursMethod(m)) return "method"; } catch (Exception) { }
            try { if (SmOurs(f.mThisObj)) return "this"; } catch (Exception) { }
            try { for (int k = 0; f.mEvalStack != null && k < f.mEvalStack.Length && k < kSfScan; k++) if (SmOurs(f.mEvalStack[k])) return "stack"; } catch (Exception) { }
            for (int k = 0; f.mFields != null && k < f.mFields.Length && k < kSfScan; k++)
            {
                try
                {
                    TaskFieldReference r = new TaskFieldReference();
                    r.mFrameIndex = i; r.mFieldIndex = k;
                    if (SmOurs(SmReadHook.ValueOrig(id, r))) return "field";
                }
                catch (Exception) { }
            }
            return null;
        }

        static SmSave SmBegin()
        {
            try
            {
                if (!ShortcutOn("savestackmap") || SaveStackMap.Refused != 0) return null;
                SaveStackMap.StartSave();
                return new SmSave();
            }
            catch (Exception) { return null; }
        }

        static void SmLog()
        {
            try
            {
                DiagLine(SaveStackMap.Line());
                string more = SaveStackMap.More();
                if (more != null) DiagLine(more);
            }
            catch (Exception) { }  // the save itself is done
        }

        // The method table names a stub by its own class; the game without the mod needs the hooked method's name.
        class SmWriter : IPersistWriter
        {
            readonly IPersistWriter mPw;
            readonly SmSave mSave;
            public SmWriter(IPersistWriter pw, SmSave s) { mPw = pw; mSave = s; }
            public bool WriteReference(object o) { return mPw.WriteReference(SmName(mSave, o)); }
            public void WriteField(object o, Type t) { mPw.WriteField(o, t); }
            public bool WriteTypedField(object o) { return mPw.WriteTypedField(o); }
        }

        static object SmName(SmSave s, object o)
        {
            MethodBase m = o as MethodBase;
            if (m == null || s.Stubs.Count == 0 || m is SaveNames.SavedMethod) return o;
            MethodInfo ea;
            return s.Stubs.TryGetValue(m.MethodHandle.Value, out ea) ? ea : o;
        }

        public class SmReadHook
        {
            public static bool ContextOrig(ulong id, bool methodsOnly, out TaskContext c) { c = new TaskContext(); return false; }  // receives EA's GetTaskContext
            public static bool ContextHook(ulong id, bool methodsOnly, out TaskContext c)
            {
                bool ok = ContextOrig(id, methodsOnly, out c);
                if (ok && sSmWriting && !methodsOnly)
                {
                    Fixes.SaveStackDump(id, ref c);  // Fixes.: check-live-map.ts finds the switch there
                    if (sSmSave != null) SmMap(sSmSave, id, ref c);
                }
                return ok;
            }

            // The writer asks for fields by the frame numbers it was given; the task still has the real ones.
            public static object ValueOrig(ulong id, TaskFieldReference r) { return null; }  // receives EA's GetFieldValue
            public static object ValueHook(ulong id, TaskFieldReference r)
            {
                SaveStackMap.Result p = SmPlan(id, r.mFrameIndex);
                if (p != null) r.mFrameIndex = p.Kept[r.mFrameIndex];
                return ValueOrig(id, r);
            }

            public static bool ResolveOrig(ulong id, ref TaskFieldReference r) { return false; }  // receives EA's ResolveFieldReference
            public static bool ResolveHook(ulong id, ref TaskFieldReference r)
            {
                SaveStackMap.Result p = SmPlan(id, r.mFrameIndex);
                if (p == null) return ResolveOrig(id, ref r);
                TaskFieldReference to = r;
                to.mFrameIndex = p.Kept[r.mFrameIndex];
                if (!ResolveOrig(id, ref to)) return false;
                to.mFrameIndex = p.Written(to.mFrameIndex);  // always found: the plan was refused otherwise (Reason.Reference)
                r = to;
                return true;
            }
        }

        static SaveStackMap.Result SmPlan(ulong id, int frame)
        {
            SaveStackMap.Result p;
            if (sSmSave == null || !sSmSave.Plans.TryGetValue(id, out p)) return null;
            return frame >= 0 && frame < p.Kept.Length ? p : null;
        }

        // c is replaced by the last statement only: whatever fails before it leaves the game's context.
        static void SmMap(SmSave s, ulong id, ref TaskContext c)
        {
            TaskFrame[] fs = c.mFrames;
            s.Plans.Remove(id);
            if (fs == null || fs.Length == 0) return;
            SaveStackMap.Result r = null;
            SaveStackMap.Reason why = SaveStackMap.Reason.Error;
            int at = -1;
            try
            {
                List<KeyValuePair<IntPtr, MethodInfo>> names = null;  // into s.Stubs only once the whole stack is done
                SaveStackMap.Frame[] f = SmFrames(s, id, ref c);
                r = SaveStackMap.Decide(f, out why);
                at = SaveStackMap.At;
                if (r == null) return;
                TaskFrame[] w = new TaskFrame[r.Kept.Length];
                for (int k = 0; k < w.Length; k++)
                {
                    w[k] = fs[r.Kept[k]];
                    w[k].mRetValOffset = checked((uint)r.Ret[k]);
                    w[k].mArgsOffset = checked((uint)r.Args[k]);
                    w[k].mEvalStack = SmStack(w[k].mEvalStack, r);
                    SmStub stub;
                    IntPtr h = w[k].mMethodHandle.Value;
                    if (!sSmStubs.TryGetValue(h, out stub) || s.Stubs.ContainsKey(h)) continue;
                    MethodInfo ea = SaveNames.ForSave(stub.On.Live);
                    if (!(ea is SaveNames.SavedMethod)) throw new InvalidOperationException("no name");
                    if (names == null) names = new List<KeyValuePair<IntPtr, MethodInfo>>();
                    names.Add(new KeyValuePair<IntPtr, MethodInfo>(h, ea));
                }
                if (names != null) foreach (KeyValuePair<IntPtr, MethodInfo> n in names) s.Stubs[n.Key] = n.Value;
                s.Plans[id] = r;
                c.mFrames = w;
            }
            catch (Exception) { SaveStackMap.Failed(r != null); why = SaveStackMap.Reason.Error; }
            finally { SmStackLine(s, id, fs, why, at); }
        }

        // savestackmap stack: one line per stack the writer decided (only with the switch on, only in a save): the Sim, its scope
        // (unknown = no Sim found; that counts as household everywhere, the line only reports it), the game method the reason
        // belongs to (the hooked method, else the newest frame of the game's), every hook of ours on the stack, the result and
        // the hook that decided it. Strings are made only for a line that is printed. Never throws: the save goes on.
        static void SmStackLine(SmSave s, ulong id, TaskFrame[] fs, SaveStackMap.Reason why, int at)
        {
            try
            {
                string scope, sim = SmWho(id, fs, out scope);
                if (!SaveStackMap.StackWanted(scope == "household")) return;
                SmTarget t = at >= 0 && at < fs.Length ? SmMethodOf(s, fs[at].mMethodHandle).On : null;
                string method = t != null ? SmGameName(t) : null;
                List<Type> hooks = new List<Type>();  // outermost first
                for (int i = 0; i < fs.Length; i++)
                {
                    SmTarget o = SmMethodOf(s, fs[i].mMethodHandle).On;
                    if (o != null) foreach (Type h in o.HookTypes) if (!hooks.Contains(h)) hooks.Add(h);
                }
                for (int i = fs.Length - 1; i >= 0 && method == null; i--)
                {
                    SmMethod m = SmMethodOf(s, fs[i].mMethodHandle);
                    if (m.On != null) method = SmGameName(m.On);
                    else if (!m.Ours) { MethodBase b = MethodBase.GetMethodFromHandle(fs[i].mMethodHandle); method = (b.DeclaringType == null ? "?" : b.DeclaringType.Name) + "." + b.Name; }
                }
                string list = null;
                foreach (Type h in hooks) list = (list == null ? "" : list + ",") + h.Name;
                Type by = t == null ? null : why == SaveStackMap.Reason.NotReviewed ? t.Unlisted : why == SaveStackMap.Reason.Held ? t.Holds
                    : why == SaveStackMap.Reason.Helper ? t.NoHelper : t.HookTypes.Count == 0 ? null : t.HookTypes[t.HookTypes.Count - 1];
                DiagLine(SaveStackMap.StackLine(sim, scope, method ?? "?", list ?? "none", why, by == null ? "none" : by.Name));
            }
            catch (Exception) { }  // only the line is lost
        }

        static string SmGameName(SmTarget t) { return (t.Class == null ? "?" : t.Class.Name) + "." + t.Name; }

        // References on the evaluation stack carry frame numbers too. A copy: the array is the game's.
        static object[] SmStack(object[] stack, SaveStackMap.Result r)
        {
            if (stack == null) return null;
            object[] w = (object[])stack.Clone();
            for (int i = 0; i < w.Length; i++)
            {
                if (!(w[i] is TaskFieldReference)) continue;
                TaskFieldReference to = (TaskFieldReference)w[i];
                to.mFrameIndex = r.Written(to.mFrameIndex);
                w[i] = to;
            }
            return w;
        }

        static SaveStackMap.Frame[] SmFrames(SmSave s, ulong id, ref TaskContext c)
        {
            TaskFrame[] fs = c.mFrames;
            SaveStackMap.Frame[] f = new SaveStackMap.Frame[fs.Length];
            SmMethod[] ms = new SmMethod[fs.Length];
            bool hooked = false;
            for (int i = 0; i < fs.Length; i++)
            {
                SmMethod m = ms[i] = SmMethodOf(s, fs[i].mMethodHandle);
                SaveStackMap.Frame x = f[i] = new SaveStackMap.Frame();
                x.Ours = m.Ours;
                x.Target = m.Target;
                x.Level = m.Level;
                x.Top = m.Top;
                x.Reviewed = m.On == null || m.On.Reviewed;
                x.Helpers = m.On == null || m.On.Helpers;
                x.SameSignature = m.Same;
                x.Params = m.Types == null ? 0 : m.Types.Length;
                x.HasThis = m.HasThis;
                x.ArgArea = m.Args;
                x.This = fs[i].mThisObj;
                x.Depth = fs[i].mSPOffset;
                x.Ret = fs[i].mRetValOffset;
                x.Args = fs[i].mArgsOffset;
                hooked |= m.Top;
            }
            if (!hooked) return f;  // a save can hold thousands of tasks: values are read only where they count
            for (int i = 0; i < fs.Length; i++)
            {
                if (ms[i].Ours && ms[i].Target == 0) continue;  // a helper of ours is never written
                SmValues(id, i, ref fs[i], ms[i], f[i]);
                if (ms[i].Top && ms[i].On.Walk && !SmWalkFree(fs[i].mThisObj)) f[i].Held = true;  // the finally still has a walk style to release
                if (ms[i].On != null && !ms[i].Top && ms[i].Level == 0) f[i].Twin = !SsFinds(fs[i].mMethodHandle, fs[i].mMethodChecksum);
            }
            // what the task waits on belongs to the last frame, and the last frame is always written
            if (SmOurs(c.mYieldCallback)) f[f.Length - 1].HasOurs = true;
            if (c.mYieldedMethodHandle.Value != IntPtr.Zero && SmOursMethod(MethodBase.GetMethodFromHandle(c.mYieldedMethodHandle))) f[f.Length - 1].HasOurs = true;
            return f;
        }

        // Field number = parameter number, the locals come after the parameters.
        static void SmValues(ulong id, int frame, ref TaskFrame t, SmMethod m, SaveStackMap.Frame x)
        {
            List<int> refs = new List<int>();
            x.HasOurs = SmOurs(t.mThisObj);
            bool off = false, show = false;
            for (int k = 0; t.mFields != null && k < t.mFields.Length; k++)
            {
                TaskFieldReference r = new TaskFieldReference();
                r.mFrameIndex = frame;
                r.mFieldIndex = k;
                if (Type.GetTypeFromHandle(t.mFields[k].mTypeHandle).IsByRef)
                {
                    refs.Add(SmReadHook.ResolveOrig(id, ref r) ? r.mFrameIndex : -1);
                    continue;
                }
                object v = SmReadHook.ValueOrig(id, r);
                if (SmOurs(v)) x.HasOurs = true;
                if (k >= x.Params) { show |= v is bool && (bool)v; continue; }
                if (v != null && !m.Types[k].IsInstanceOfType(v)) x.TypesFit = false;
                off |= m.Top && m.On.Route && v is Route && !((Route)v).DoRouteFail;
            }
            // BuRouteHook's quiet walk (BlockedUse.cs, viewlenient's kStQuiet) clears Route.DoRouteFail for the body and puts it back
            // after it. While the body is asleep its local `show` is true only then; its other bool is set only on the way out
            // (docs/1016 §14.2). Read from the stack, so RouteHook's own IL stays as in v0.3.5: a save of an older build finds every
            // walking Sim's frame, and a quiet walk that came with the save is still known. A flag the game cleared itself is mapped.
            x.Held = off && show;
            for (int k = 0; t.mEvalStack != null && k < t.mEvalStack.Length; k++)
            {
                object v = t.mEvalStack[k];
                if (v is TaskFieldReference) refs.Add(((TaskFieldReference)v).mFrameIndex);
                else if (SmOurs(v)) x.HasOurs = true;
            }
            x.Refs = refs.ToArray();
        }

        static SmMethod SmMethodOf(SmSave s, RuntimeMethodHandle h)
        {
            SmMethod m;
            if (s.Methods.TryGetValue(h.Value, out m)) return m;
            m = new SmMethod();
            MethodBase b = null;
            try { b = MethodBase.GetMethodFromHandle(h); }
            catch (Exception) { }  // a method of a generic class
            SmStub stub;
            if (b == null) { m.Ours = true; m.Target = -1; }  // doubt: no hook's, so no plan passes it
            else
            {
                ParameterInfo[] ps = b.GetParameters();
                m.Types = new Type[ps.Length];
                for (int i = 0; i < ps.Length; i++) m.Types[i] = ps[i].ParameterType;
                m.HasThis = !b.IsStatic;
                m.Args = SaveStackMap.ArgArea(ps);
                if (sSmStubs.TryGetValue(h.Value, out stub)) { m.On = stub.On; m.Level = stub.Level; m.Same = stub.Same; }
                else if (sSmTargets.TryGetValue(h.Value, out m.On)) { m.Top = true; m.Level = m.On.Hooks; }
                if (m.On != null) { m.Ours = true; m.Target = m.On.Id; }
                else m.Ours = SmOursMethod(b);
            }
            s.Methods[h.Value] = m;
            return m;
        }

        // Is this value something the unmodded game cannot load? Lists and the like are not searched.
        static bool SmOurs(object o)
        {
            if (o == null) return false;
            Delegate d = o as Delegate;
            if (d != null)
                foreach (Delegate x in d.GetInvocationList())
                    if (SmOursMethod(x.Method) || SmOurs(x.Target)) return true;
            return SmOursType(o.GetType());
        }

        // A hooked method of the game reads as ours after the swap, but a save names it as the game's (SaveNames).
        static bool SmOursMethod(MethodBase m)
        {
            if (sSmTargets.ContainsKey(m.MethodHandle.Value)) return false;
            return m.DeclaringType == null || SmOursType(m.DeclaringType);
        }

        static bool SmOursType(Type t)
        {
            while (t.HasElementType) t = t.GetElementType();
            if (t.Assembly == typeof(Fixes).Assembly) return true;
            if (t.IsGenericType) foreach (Type a in t.GetGenericArguments()) if (SmOursType(a)) return true;
            return false;
        }
    }
}
// mutant: ["switch ignored","!ShortcutOn(\"savestackmap\") || ",""]
// mutant: ["refused hook ignored"," || SaveStackMap.Refused != 0",""]
// mutant: ["not reviewed hooks pass","if (Array.IndexOf(sSmAllowed, hook) < 0) r.Reviewed = false;",""]
// mutant: ["any hook may have helpers","if (Array.IndexOf(sSmHelpers, hook) < 0) r.Helpers = false;",""]
// mutant: ["route hook not marked","if (hook == typeof(BuRouteHook)) r.Route = true;",""]
// mutant: ["stub level off by one","s.Level = r.Hooks;","s.Level = r.Hooks + 1;"]
// mutant: ["return type not compared","stub.ReturnType == r.Return && ",""]
// mutant: ["parameter types not compared"," && SaveNames.Same(SaveNames.TypesOf(stub), ea)",""]
// mutant: ["hooks not counted","r.Hooks++;",""]
// mutant: ["nested save mapped","else s = SmBegin();","s = SmBegin();"]
// mutant: ["nested save not counted","if (nested) SaveStackMap.Nested++;  // a save inside a save: written as today, the outer one goes on after it\n                else s","if (!nested) s"]
// mutant: ["nested save runs on the outer plans","sSmSave = s;\n                sSmWriting = true;","if (s != null) sSmSave = s;\n                sSmWriting = true;"]
// mutant: ["outer save forgotten","sSmSave = outer;","sSmSave = null;"]
// mutant: ["plans outlive the save","sSmSave = outer;","if (outer != null) sSmSave = outer;"]
// mutant: ["still writing after the save","sSmWriting = nested;",""]
// mutant: ["outer save ends with the nested one","sSmWriting = nested;","sSmWriting = false;"]
// mutant: ["writer wrapped when off","s == null ? pw : new SmWriter(pw, s)","new SmWriter(pw, s ?? new SmSave())"]
// mutant: ["counts run on","SaveStackMap.StartSave();\n",";\n"]
// mutant: ["log error breaks the save","catch (Exception) { }  // the save itself is done","catch (ArithmeticException) { }"]
// mutant: ["switch error breaks the save","catch (Exception) { return null; }","catch (ArithmeticException) { return null; }"]
// mutant: ["stub keeps its name","mPw.WriteReference(SmName(mSave, o))","mPw.WriteReference(o)"]
// mutant: ["methods-only context mapped","if (ok && sSmWriting && !methodsOnly)","if (ok && sSmWriting)"]
// mutant: ["field read by the written number","if (p != null) r.mFrameIndex = p.Kept[r.mFrameIndex];",""]
// mutant: ["reference read by the written number","to.mFrameIndex = p.Kept[r.mFrameIndex];",""]
// mutant: ["reference keeps the real number","to.mFrameIndex = p.Written(to.mFrameIndex);  // always",";  // always"]
// mutant: ["reference failure hidden","if (!ResolveOrig(id, ref to)) return false;","ResolveOrig(id, ref to);"]
// mutant: ["number outside the written stack","frame >= 0 && frame < p.Kept.Length ? p : null","p"]
// mutant: ["old plan kept","s.Plans.Remove(id);",""]
// mutant: ["return position of the body","w[k].mRetValOffset = checked((uint)r.Ret[k]);",""]
// mutant: ["argument position of the body","w[k].mArgsOffset = checked((uint)r.Args[k]);",""]
// mutant: ["stack references not translated","w[k].mEvalStack = SmStack(w[k].mEvalStack, r);",""]
// mutant: ["running stack changed","(object[])stack.Clone()","stack"]
// mutant: ["no name is fine","if (!(ea is SaveNames.SavedMethod)) throw new InvalidOperationException(\"no name\");",""]
// mutant: ["name not kept","s.Stubs[n.Key] = n.Value;","{ }"]
// mutant: ["name kept before the stack is done","names.Add(new KeyValuePair<IntPtr, MethodInfo>(h, ea));","names.Add(new KeyValuePair<IntPtr, MethodInfo>(h, ea)); s.Stubs[h] = ea;"]
// mutant: ["plan not kept","s.Plans[id] = r;",""]
// mutant: ["context not replaced","c.mFrames = w;",""]
// mutant: ["error not counted","SaveStackMap.Failed(r != null);",""]
// mutant: ["mapped not taken back","SaveStackMap.Failed(r != null);","SaveStackMap.Failed(false);"]
// mutant: ["review not looked at","x.Reviewed = m.On == null || m.On.Reviewed;",""]
// mutant: ["helpers not looked at","x.Helpers = m.On == null || m.On.Helpers;",""]
// mutant: ["signature not looked at","x.SameSignature = m.Same;",""]
// mutant: ["this not compared","x.This = fs[i].mThisObj;",""]
// mutant: ["twin not looked at","f[i].Twin = !SsFinds(fs[i].mMethodHandle, fs[i].mMethodChecksum);",";"]
// mutant: ["wait callback of ours","if (SmOurs(c.mYieldCallback))","if (false)"]
// mutant: ["yielded method of ours","if (c.mYieldedMethodHandle.Value != IntPtr.Zero && ","if (false && "]
// mutant: ["this of ours","x.HasOurs = SmOurs(t.mThisObj);",""]
// mutant: ["field of ours","if (SmOurs(v)) x.HasOurs = true;\n                if","if"]
// mutant: ["stack value of ours","else if (SmOurs(v)) x.HasOurs = true;",""]
// mutant: ["reference fields not listed","refs.Add(SmReadHook.ResolveOrig(id, ref r) ? r.mFrameIndex : -1);",""]
// mutant: ["stack references not listed","if (v is TaskFieldReference) refs.Add(((TaskFieldReference)v).mFrameIndex);\n                else if","if"]
// mutant: ["argument types not compared","!m.Types[k].IsInstanceOfType(v)","false"]
// mutant: ["held route passes","x.Held = off && show;",""]
// mutant: ["every cleared flag held","x.Held = off && show;","x.Held = off;"]
// mutant: ["set flag held","x.Held = off && show;","x.Held = show;"]
// mutant: ["any bool local","show |= v is bool && (bool)v;","show |= v is bool;"]
// mutant: ["every route is held","!((Route)v).DoRouteFail","true"]
// mutant: ["held route of any hook","m.Top && m.On.Route && v is Route","v is Route"]
// mutant: ["unknown method is the game's","m.Ours = true; m.Target = -1;","m.Types = new Type[0];"]
// mutant: ["unknown method is a helper","m.Ours = true; m.Target = -1;","m.Ours = true;"]
// mutant: ["callback target not searched"," || SmOurs(x.Target)",""]
// mutant: ["only the last callback","foreach (Delegate x in d.GetInvocationList())","foreach (Delegate x in new Delegate[] { d })"]
// mutant: ["hooked method is ours","if (sSmTargets.ContainsKey(m.MethodHandle.Value)) return false;",""]
// mutant: ["array of ours","while (t.HasElementType) t = t.GetElementType();",""]
// mutant: ["list of ours","if (SmOursType(a)) return true;",";"]
// mutant: ["line: unlisted hook not named","if (r.Unlisted == null && Array.IndexOf(sSmAllowed, hook) < 0) r.Unlisted = hook;",""]
// mutant: ["line: last unlisted hook named","if (r.Unlisted == null && Array.IndexOf(sSmAllowed, hook) < 0)","if (Array.IndexOf(sSmAllowed, hook) < 0)"]
// mutant: ["line: holding hook not named","if (hook == typeof(BuRouteHook)) r.Holds = hook;",""]
// mutant: ["line: helper hook not named","if (r.NoHelper == null && Array.IndexOf(sSmHelpers, hook) < 0) r.NoHelper = hook;",""]
// mutant: ["line: hooks not listed","r.HookTypes.Add(hook);",""]
// mutant: ["line: none for a decided stack","finally { SmStackLine(s, id, fs, why, at); }",""]
// mutant: ["line: error shown as the plan's reason","SaveStackMap.Failed(r != null); why = SaveStackMap.Reason.Error;","SaveStackMap.Failed(r != null);"]
// mutant: ["line: reason frame not read","at = SaveStackMap.At;",""]
// mutant: ["line: household capped","SaveStackMap.StackWanted(scope == \"household\")","SaveStackMap.StackWanted(false)"]
// mutant: ["line: by for not reviewed is the newest hook","why == SaveStackMap.Reason.NotReviewed ? t.Unlisted","why == SaveStackMap.Reason.NotReviewed ? t.HookTypes[0]"]
// mutant: ["line: by for held is the newest hook","why == SaveStackMap.Reason.Held ? t.Holds","why == SaveStackMap.Reason.Held ? t.Unlisted"]
// mutant: ["line: our helper shown as the method","else if (!m.Ours) {","else {"]
// mutant: ["line: outermost frame named","for (int i = fs.Length - 1; i >= 0 && method == null; i--)","for (int i = 0; i < fs.Length && method == null; i++)"]
// mutant: ["line: more not printed","if (more != null) DiagLine(more);",""]
// mutant: ["line: log error breaks the save","catch (Exception) { }  // only the line is lost","catch (ArithmeticException) { }"]
// mutant: ["UfFinishActionHook not reviewed","typeof(UfFinishActionHook),",""]
// mutant: ["SflRouteHook not reviewed","typeof(SflRouteHook),",""]
// mutant: ["TsRouteHook not reviewed","typeof(TsRouteHook),",""]
// mutant: ["LaneSnapHook not reviewed","typeof(LaneSnapHook),",""]
// mutant: ["LaneSnapTraversalHook not reviewed","typeof(LaneSnapTraversalHook),",""]
// mutant: ["PortalAdaptorHook not reviewed","typeof(PortalAdaptorHook),",""]
// mutant: ["ShlLaneHook not reviewed","typeof(ShlLaneHook),",""]
// mutant: ["ShlAcquireHook not reviewed","typeof(ShlAcquireHook),",""]
// mutant: ["LdsQueueHook not reviewed","typeof(LdsQueueHook),",""]
// mutant: ["SwePortalHook not reviewed","typeof(SwePortalHook),",""]
// mutant: ["LkpHook not reviewed","typeof(LkpHook),",""]
// mutant: ["SnrBlockedHook not reviewed","typeof(SnrBlockedHook),",""]
// mutant: ["PortalReplanHook not reviewed","typeof(PortalReplanHook),",""]
// mutant: ["VisitLotHook not reviewed","typeof(VisitLotHook),",""]
// mutant: ["GoToLotHook not reviewed","typeof(GoToLotHook),",""]
// mutant: ["GoToCommunityLotHook not reviewed","typeof(GoToCommunityLotHook),",""]
// mutant: ["VisitCommunityLotHook not reviewed","typeof(VisitCommunityLotHook),",""]
// mutant: ["VclSubHook0 not reviewed","typeof(VclSubHook0),",""]
// mutant: ["VclSubHook1 not reviewed","typeof(VclSubHook1),",""]
// mutant: ["VclSubHook2 not reviewed","typeof(VclSubHook2),",""]
// mutant: ["VclSubHook3 not reviewed","typeof(VclSubHook3),",""]
// mutant: ["VclSubHook4 not reviewed","typeof(VclSubHook4),",""]
// mutant: ["VclSubHook5 not reviewed",", typeof(VclSubHook5)",""]
// mutant: ["BouncerRunHook not reviewed","typeof(BouncerRunHook),",""]
// mutant: ["VehicleLegHook not reviewed","typeof(VehicleLegHook),",""]
// mutant: ["VlGetInCarHook not reviewed","typeof(VlGetInCarHook),",""]
// mutant: ["PpcHook not reviewed","typeof(PpcHook),",""]
// mutant: ["SvcRunHook not reviewed","typeof(SvcRunHook),",""]
// mutant: ["SncPlayHook not reviewed","typeof(SncPlayHook),",""]
// mutant: ["PrHook not reviewed","typeof(PrHook),",""]
// mutant: ["SwStepHook not reviewed","typeof(SwStepHook),\n            // walks home","typeof(PrHook),\n            // walks home"]
// mutant: ["TsRouteHook may have helpers (TcRoute)","typeof(SyncWaitHook) };","typeof(SyncWaitHook), typeof(TsRouteHook) };"]
// mutant: ["VisitCommunityLotHook may have helpers (Arrive)","typeof(SyncWaitHook) };","typeof(SyncWaitHook), typeof(VisitCommunityLotHook) };"]
// mutant: ["slotretry reviewed","typeof(VisitLotHook),","typeof(VisitLotHook), typeof(SlrSlotsHook),"]
// mutant: ["plan hooks reviewed","typeof(VisitLotHook),","typeof(VisitLotHook), typeof(RouteBackoffHook),"]
// mutant: ["CpExitHook not reviewed","typeof(CpExitHook),",""]
// mutant: ["RheEnterHook not reviewed","typeof(RheEnterHook),",""]
// mutant: ["CbTruckHook not reviewed","typeof(CbTruckHook), ",""]
// mutant: ["IceCreamHook not reviewed"," typeof(IceCreamHook),",""]
// mutant: ["DanceFloorDiagHook not reviewed","typeof(DanceFloorDiagHook),",""]
// mutant: ["EpkApproachHook not reviewed","typeof(EpkApproachHook),",""]
// mutant: ["slotretry parts reviewed","typeof(VisitLotHook),","typeof(VisitLotHook), typeof(SlrPartsHook),"]
// mutant: ["DanceFloorDiagHook may have helpers (DfGuard)","typeof(SyncWaitHook) };","typeof(SyncWaitHook), typeof(DanceFloorDiagHook) };"]
// mutant: ["GoHomeHook not reviewed", "typeof(GoHomeHook), typeof(VirtualHomeHook),", "typeof(VirtualHomeHook),"]
// mutant: ["VirtualHomeHook not reviewed", "typeof(GoHomeHook), typeof(VirtualHomeHook),", "typeof(GoHomeHook),"]
// mutant: ["walk hold ignored","if (ms[i].Top && ms[i].On.Walk && !SmWalkFree(fs[i].mThisObj)) f[i].Held = true;",""]
// mutant: ["walk hold on any hook","if (ms[i].Top && ms[i].On.Walk && !SmWalkFree","if (ms[i].Top && !SmWalkFree"]
// mutant: ["GoHomeHook not marked","hook == typeof(GoHomeHook) || hook == typeof(VirtualHomeHook)","hook == typeof(VirtualHomeHook)"]
// mutant: ["VirtualHomeHook not marked","hook == typeof(GoHomeHook) || hook == typeof(VirtualHomeHook)","hook == typeof(GoHomeHook)"]
// mutant: ["line: walk hold not named","if (r.Holds == null) r.Holds = hook;",""]
// mutant: ["detector not subscribed","try { SaveFailure += watch.OnFail; } catch (Exception) { }",""]
// mutant: ["detector not unsubscribed","try { SaveFailure -= watch.OnFail; } catch (Exception) { }",""]
// mutant: ["no line per save","watch.Log();\n",";\n"]
// mutant: ["ours counted as the game's","if (ours) { Ours++; sSfOursAll++; } else","if (false) { Ours++; sSfOursAll++; } else"]
// mutant: ["game counted as ours", "} else if (unk) { Unk++; sSfUnkAll++; } else { Game++; sSfGameAll++; }", "} else if (unk) { Unk++; sSfUnkAll++; } else { Ours++; sSfOursAll++; }"]
// mutant: ["handler error reaches the save", "catch (Exception) { Unk++; sSfUnkAll++; }", "catch (ArithmeticException) { Unk++; sSfUnkAll++; }"]
// mutant: ["hook method not ours","if (m != null && SmOursMethod(m)) return \"method\";",""]
// mutant: ["value of ours not looked at","if (SmOurs(SmReadHook.ValueOrig(id, r))) return \"field\";",""]
// mutant: ["line cap ignored","if (sSfLines < kSfLines) {","if (true) {"]
// mutant: ["swap refused not checked","SaveStackMap.Refused == 0 && SmReadHook.ContextOrig","SmReadHook.ContextOrig"]
