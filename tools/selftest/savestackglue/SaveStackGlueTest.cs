using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Game;
using ScriptCore;
using Sims3.SimIFace;
using Ts3Fixes;

namespace Ts3Fixes
{
    // The parts of Fixes that SaveStackHooks.cs uses, as stand-ins.
    public static partial class Fixes
    {
        class WaitDepth { public int Tasks; } static readonly WaitDepth sRoutableDepth = new WaitDepth(); static bool sCheckHold;  // stand-ins, UnseenFallback.cs and SpotEdgeMemo.cs
        public class VnInst { } public class FvRouteHook { } public class RwRadialHook { } public class SrSetupHook { }
        public class ReceiveHook { public bool H(object who) { return true; } public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        public class SyncWaitHook { public bool H(object who) { return true; } public bool Orig(object who) { return true; } }
        public class LoopIdleHook { public bool H(object who) { return true; } public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        public class SfHook { public bool H(object who) { return true; } public bool Orig(object who) { return true; } }
        public class BuRouteHook { public bool H(Route r, object who) { return true; } public bool Orig(Route r, object who) { return true; } public bool Helper(Route r, object who) { return true; } }
        public class BadHook { public bool H(object who) { return true; } public bool Orig(object who) { return true; } }
        public class OddHook { public bool H(object who) { return true; } public bool Orig(string who) { return true; } public int Orig2(object who) { return 1; } }
        public class Mine { public void Say(object o) { } public static void Swapped(object o) { } }
        // The hooks reviewed in docs/1016 §13 (SaveStackHooks.cs sSmAllowed): one body stub and one helper each, on Sim.Go.
        public class UfFinishActionHook { public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        public class SflRouteHook { public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        public class TsRouteHook { public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        public class LaneSnapHook { public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        public class LaneSnapTraversalHook { public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        public class PortalAdaptorHook { public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        public class ShlLaneHook { public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        public class ShlAcquireHook { public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        public class LdsQueueHook { public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        public class SwePortalHook { public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        public class LkpHook { public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        public class SnrBlockedHook { public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        public class PortalReplanHook { public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        public class VisitLotHook { public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        public class GoToLotHook { public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        public class GoToCommunityLotHook { public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        public class VisitCommunityLotHook { public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        public class VclSubHook0 { public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        public class VclSubHook1 { public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        public class VclSubHook2 { public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        public class VclSubHook3 { public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        public class VclSubHook4 { public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        public class VclSubHook5 { public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        // reviewed in docs/1016 §14
        public class BouncerRunHook { public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        public class VehicleLegHook { public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        public class VlGetInCarHook { public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        public class PpcHook { public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        public class SvcRunHook { public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        public class SncPlayHook { public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        public class PrHook { public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        public class SwStepHook { public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        // reviewed in docs/1016 §16 (the next deciding hooks)
        public class CpExitHook { public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        public class RheEnterHook { public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        public class CbTruckHook { public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        public class IceCreamHook { public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        public class DanceFloorDiagHook { public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        public class EpkApproachHook { public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        // reviewed in docs/1016 §15: mapped only when the walk style was handed to the interaction (WalkHand.cs SmWalkFree)
        public class GoHomeHook { public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        public class VirtualHomeHook { public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        // R12 venue gate (CloudedVenueGate.cs, CloudedVenues.cs): nothing after the body
        public class VnTestGate { public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        public class VnQueue { public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        // Not reviewed (docs/1016 §13.4, §14): a stack under them stays as today.
        public class SlrSlotsHook { public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        public class SlrPartsHook { public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        public class RouteBackoffHook { public bool Orig(object who) { return true; } public bool Helper(object who) { return true; } }
        // WalkHand.cs SmWalkFree: the `this` objects whose walk style is handed (or that asked for none); anything else is held
        static readonly List<object> sWalkFree = new List<object>();
        static bool sWalkFreeThrows;
        static bool SmWalkFree(object self) { if (sWalkFreeThrows) throw new InvalidOperationException("walk"); return sWalkFree.Contains(self); }
        public class MySim : Sim { }

        static bool sOn, sSwitchThrows, sLogThrows, sTwin, sFindThrows, sNamesThrow;
        static bool sNames, sInner;  // savenames runs on the delegates of a save; its writer is ours (SmWriter), not the engine's
        static string sRefuse;
        static int sDumps;
        static readonly List<string> sLog = new List<string>();
        static readonly List<string> sPatches = new List<string>();
        static bool ShortcutOn(string n) { if (sSwitchThrows) throw new InvalidOperationException("switch"); if (n == "swapdelegates" && sNamesThrow) throw new InvalidOperationException("names"); return n == "savestackmap" ? sOn : n == "swapdelegates" && sNames; }
        static void SnLost(bool load, string why, string name) { }
        static readonly List<string> sFail = new List<string>();  // the savefail detector's lines, kept apart from the map's
        static void DiagLine(string s) { if (sLogThrows) throw new InvalidOperationException("log"); if (s.StartsWith("savefail:")) sFail.Add(s); else sLog.Add(s); }
        static void SaveStackDump(ulong id, ref TaskContext c) { sDumps++; }
        // SaveStackDump.cs SmWho: task id -> "name/scope"; not listed = no Sim found
        static readonly Dictionary<ulong, string> sWho = new Dictionary<ulong, string>();
        static bool sWhoThrows;
        static string SmWho(ulong id, TaskFrame[] fs, out string scope)
        {
            if (sWhoThrows) throw new InvalidOperationException("who");
            string v;
            if (!sWho.TryGetValue(id, out v)) { scope = "unknown"; return "?"; }
            scope = v.Substring(v.IndexOf('/') + 1);
            return v.Substring(0, v.IndexOf('/'));
        }
        static bool SsFinds(RuntimeMethodHandle h, uint sum) { if (sFindThrows) throw new InvalidOperationException("find"); return !sTwin; }
        static bool Patch(Type target, string method, Type[] args, Type hook, string replacement, string stub)
        {
            sPatches.Add(target.Name + "." + method + "=" + hook.GetMethod(replacement).Name + "/" + hook.GetMethod(stub).Name);
            return method != sRefuse;
        }

        class Out : IPersistWriter
        {
            public readonly List<string> Lines;
            public readonly List<string> Names = new List<string>();
            public Out(List<string> l) { Lines = l; }
            public bool WriteReference(object o)
            {
                MethodInfo m = o as MethodInfo;
                string s = "ref " + (o == null ? "null" : o is Delegate ? "delegate" : o.ToString());
                if (m != null)
                {
                    s = "method " + m.DeclaringType.FullName + "." + m.Name;
                    foreach (ParameterInfo p in m.GetParameters()) s += "," + p.ParameterType.Name;
                    Names.Add(s);
                }
                Lines.Add(s);
                return true;
            }
            public void WriteField(object o, Type t) { Lines.Add("field " + o + " " + t.Name); }
            public bool WriteTypedField(object o) { Lines.Add("typed " + (o == null ? "null" : o.GetType().Name + " " + o)); if (sDelegates && o is Delegate) new SnOneHook().WriteHook(o, null, sInner && sSmSave != null ? (IPersistWriter)new SmWriter(this, sSmSave) : this); return true; }
        }

        static bool sDelegates;  // the engine writes a delegate with its formatter: SnOneHook from SaveNames.cs

        // One frame of a stack to build. Extra values after the parameters are locals.
        class F
        {
            public MethodBase M; public object This; public object[] Vals, Stack = new object[0]; public uint Depth, Sum;
            public F(Type t, string name, uint sum, object me, uint depth, params object[] vals) { M = t.GetMethod(name); Sum = sum; This = me; Depth = depth; Vals = vals; }
            public F On(params object[] s) { Stack = s; return this; }
        }

        static FakeTask Task(ulong id, params F[] fs)
        {
            FakeTask t = new FakeTask();
            t.Id = id;
            t.C.mSleepTicks = (int)id + 5;
            t.C.mYieldedMethodHandle = typeof(Sim).GetMethod("Sleep").MethodHandle;
            t.C.mFrames = new TaskFrame[fs.Length];
            t.Values = new object[fs.Length][];
            for (int i = 0; i < fs.Length; i++)
            {
                TaskFrame f = new TaskFrame();
                ParameterInfo[] ps = fs[i].M.GetParameters();
                f.mMethodHandle = fs[i].M.MethodHandle;
                f.mMethodChecksum = fs[i].Sum;
                f.mIPOffset = fs[i].Sum + 1; f.mVTSPOffset = fs[i].Sum + 2;
                f.mSPOffset = fs[i].Depth;
                f.mThisObj = fs[i].This;
                f.mEvalStack = fs[i].Stack;
                if (i > 0)
                {
                    f.mArgsOffset = (uint)(SaveStackMap.ArgArea(fs[i - 1].M.GetParameters()) + 8 * fs[i - 1].Depth + 8);
                    f.mRetValOffset = f.mArgsOffset + (uint)(8 * ps.Length);
                }
                t.Values[i] = fs[i].Vals;
                f.mFields = new TaskFieldInfo[fs[i].Vals.Length];
                for (int k = 0; k < f.mFields.Length; k++)
                {
                    object v = fs[i].Vals[k];
                    Type ft = k < ps.Length ? ps[k].ParameterType : v is TaskFieldReference ? typeof(int).MakeByRefType() : typeof(object);
                    f.mFields[k].mTypeHandle = ft.TypeHandle;
                }
                t.C.mFrames[i] = f;
            }
            return t;
        }

        static TaskFieldReference Ref(int frame, int field) { TaskFieldReference r = new TaskFieldReference(); r.mFrameIndex = frame; r.mFieldIndex = field; return r; }

        static int sCases, sFailed;
        static void Ok(bool ok, string what) { sCases++; if (!ok) { sFailed++; Console.WriteLine("FAIL " + what); } }

        static readonly Sim Me = new Sim();
        static readonly Route R = new Route();

        // Sim asleep in Walk under BuRouteHook (with a reference from the inner frame into the body), and the same without the mod.
        static F Outer() { return new F(typeof(Sim), "Loop", 10, Me, 2, 7).On("a", Me); }
        static FakeTask Walk(ulong id, bool mod) { return Walk(id, mod, R, "who"); }
        static FakeTask Walk(ulong id, bool mod, object r, object who, params object[] top)  // top: the hook's locals
        {
            int at = mod ? 2 : 1;
            F inner = new F(typeof(Sim), "Sleep", 30, Me, 1, Ref(at, 2), "what").On(Ref(at, 0));
            if (!mod) return Task(id, Outer(), new F(typeof(Sim), "Walk", 100, Me, 3, r, who, 55).On(1, 2, 3), inner);
            return Task(id, Outer(), new F(typeof(Sim), "Walk", 900, Me, 1, new List<object> { r, who, "ours" }.Concat(top).ToArray()).On(Me), new F(typeof(BuRouteHook), "Orig", 100, Me, 3, r, who, 55).On(1, 2, 3), inner);
        }
        // Wait has two hooks, ReceiveHook first, SyncWaitHook over it, with a helper of ours between (both may have one, as the real
        // ones do). who and local: values of the body.
        static FakeTask Wait(ulong id, bool mod, object who, object local, params object[] top)  // top: SyncWaitHook's locals after its two parameters
        {
            F inner = new F(typeof(Sim), "Called", 31, Me, 0, "x");
            F body = new F(mod ? typeof(ReceiveHook) : typeof(Sim), mod ? "Orig" : "Wait", 200, Me, 1, who, local).On(local);
            if (!mod) return Task(id, Outer(), body, inner);
            return Task(id, Outer(), new F(typeof(Sim), "Wait", 901, Me, 0, new List<object> { who }.Concat(top).ToArray()), new F(typeof(SyncWaitHook), "Orig", 902, Me, 2, who).On(1, 2),
                new F(typeof(ReceiveHook), "Helper", 903, Me, 1, who).On(new Mine()), body, inner);
        }
        static FakeTask Plain(ulong id) { return Task(id, Outer(), new F(typeof(Sim), "Called", 31, Me, 0, "x")); }
        // Walk's body run by a helper of BuRouteHook with route r (a rule's own walk).
        static FakeTask WalkVia(ulong id, Route r)
        {
            F inner = new F(typeof(Sim), "Sleep", 30, Me, 1, Ref(3, 2), "what").On(Ref(3, 0));
            return Task(id, Outer(), new F(typeof(Sim), "Walk", 900, Me, 1, R, "who", "ours").On(Me), new F(typeof(BuRouteHook), "Helper", 905, Me, 1, R, "who").On(1),
                new F(typeof(BuRouteHook), "Orig", 100, Me, 3, r, "who", 55).On(1, 2, 3), inner);
        }

        static void Swap(bool hooks)
        {
            if (hooks) { TaskControl.Context = SmReadHook.ContextHook; TaskControl.Value = SmReadHook.ValueHook; TaskControl.Resolve = SmReadHook.ResolveHook; }
            else { TaskControl.Context = TaskControl.GetTaskContext; TaskControl.Value = TaskControl.GetFieldValue; TaskControl.Resolve = TaskControl.ResolveFieldReference; }
        }

        static void Set(params FakeTask[] ts) { TaskControl.Tasks.Clear(); TaskControl.Tasks.AddRange(ts); }

        static SmWriteHook sCol;
        static Out sOut;
        static string Save() { return Save(null, false); }
        static string Save(Action between, bool fail)
        {
            FastStreamWriter w = new FastStreamWriter();
            sOut = new Out(w.Out);
            sCol = new SmWriteHook();
            sCol.Between = between; sCol.Throw = fail;
            sCol.WriteHook(w, sOut);
            return string.Join("\n", w.Out.ToArray());
        }
        // What the game writes for these tasks with no hook in the way.
        static string Ea(params FakeTask[] ts)
        {
            FakeTask[] keep = TaskControl.Tasks.ToArray();
            if (ts.Length != 0) Set(ts);
            bool on = sOn; int dumps = sDumps;
            sOn = false; Swap(false);
            string s = Save();
            sOn = on; sDumps = dumps; Swap(true); Set(keep);
            return s;
        }

        static string Last() { return sLog.Count == 0 ? "" : sLog[sLog.Count - 1]; }
        static bool Clean() { return sSmSave == null && !sSmWriting; }

        // Nothing of the stack may reach the save in another form, and the line names the reason.
        static void Left(FakeTask t, string reason)
        {
            Set(t);
            string want = Ea(), got = Save();
            Ok(got == want, reason + ": not as today");
            Ok(Last() == "savestackmap: written=1, mapped=0, no hook frame=0, left as today=1, " + reason + "=1, refused=0", reason + ": " + Last());
            Ok(Clean(), reason + ": state left behind");
        }
        static void Mapped(FakeTask mod, FakeTask vanilla, string what)
        {
            Set(mod);
            string want = Ea(vanilla), got = Save();
            Ok(got == want, what + ": not the unmodded save:\n" + got + "\n--- wanted\n" + want);
            Ok(Last() == "savestackmap: written=1, mapped=1, no hook frame=0, left as today=0, refused=0", what + ": " + Last());
            Ok(Clean(), what + ": state left behind");
        }

        // The record Patch makes. The hooks go in as in the game: the older one first.
        static void Hook(string method, Type hook, string stub)
        {
            MethodInfo t = typeof(Sim).GetMethod(method);
            SaveNames.Target sn = SaveNames.Record(t, typeof(Sim), hook.FullName);
            SmRecord(t, hook, stub == null ? null : hook.GetMethod(stub), sn.Types);
        }
        static void Rehook()
        {
            sSmTargets.Clear(); sSmStubs.Clear();
            Hook("Walk", typeof(BuRouteHook), "Orig");
            Hook("Wait", typeof(ReceiveHook), "Orig");
            Hook("Wait", typeof(SyncWaitHook), "Orig");
        }

        static string Shape(FakeTask t)
        {
            string s = t.C.mFrames.Length + " ";
            foreach (TaskFrame f in t.C.mFrames)
            {
                s += f.mMethodHandle.Value + "," + f.mRetValOffset + "," + f.mArgsOffset + "[";
                foreach (object o in f.mEvalStack) s += o + ",";
            }
            return s;
        }

        static void Thrown(Action a, string what)
        {
            bool threw = false;
            try { a(); } catch (InvalidOperationException) { threw = true; }
            Ok(threw, what + ": the game's own exception was swallowed");
            Ok(Clean(), what + ": state left behind");
        }

        public static int Glue()
        {
            ApplySaveStacks();
            Ok(SaveStackMap.Refused == 0 && string.Join(" ", sPatches.ToArray()) == "TaskStateCollection.Write=WriteHook/WriteOrig TaskControl.GetTaskContext=ContextHook/ContextOrig"
                + " TaskControl.GetFieldValue=ValueHook/ValueOrig TaskControl.ResolveFieldReference=ResolveHook/ResolveOrig", "swaps: " + string.Join(" ", sPatches.ToArray()));
            Rehook();
            Swap(true);

            // off: the game's writer object, its frames, no line
            FakeTask walk = Walk(1, true), wait = Wait(2, true, "who", 5);
            Set(walk, wait, Plain(3));
            string today = Ea(), shape = Shape(walk) + Shape(wait);
            Ok(Save() == today && ReferenceEquals(sCol.Got, sOut) && sLog.Count == 0, "switch off changes something");
            Ok(sDumps == 3 && Clean(), "dump without the map: " + sDumps);
            Ok(today.Contains("BuRouteHook"), "the stand-in save of today does not name the stub");

            sOn = true;
            string vanilla = Ea(Walk(1, false), Wait(2, false, "who", 5), Plain(3));
            Ok(Save() == vanilla, "three tasks: not the unmodded save");
            Ok(Last() == "savestackmap: written=3, mapped=2, no hook frame=1, left as today=0, refused=0", "three tasks: " + Last());
            Ok(Shape(walk) + Shape(wait) == shape, "a running stack was changed");
            // a second save right after: the same, its own counts
            Ok(Save() == vanilla && Last() == "savestackmap: written=3, mapped=2, no hook frame=1, left as today=0, refused=0", "second save: " + Last());
            // the Sim has moved on: nothing of the first plan is used
            Set(Plain(1));
            Ok(Save() == Ea() && Last() == "savestackmap: written=1, mapped=0, no hook frame=1, left as today=0, refused=0", "save after the Sim moved on: " + Last());
            Mapped(Walk(1, true), Walk(1, false), "one hook");
            Mapped(Wait(1, true, "who", 5), Wait(1, false, "who", 5), "two hooks and a helper");
            Mapped(Wait(1, true, null, null), Wait(1, false, null, null), "nothing in the fields");

            // names: only the stubs of mapped stacks, and a game's method stays itself
            Set(Walk(1, true));
            Save();
            Ok(sOut.Names.Contains("method Game.Sim.Walk,Route,Object") && sOut.Names.Contains("method Game.Sim.Sleep,Int32&,Object"), "names: " + string.Join(" ", sOut.Names.ToArray()));
            Ok(!string.Join(" ", sOut.Names.ToArray()).Contains("Hook"), "a hook's name in the save");

            // a context read outside the writer, or for the methods only, is the real one
            TaskContext c;
            SmReadHook.ContextHook(1, false, out c);
            Ok(c.mFrames.Length == 4, "context outside a save changed");
            Set(Walk(1, true), Plain(2));
            int only = 0; object far = null; bool same = false;
            Save(delegate
            {
                TaskContext m;
                SmReadHook.ContextHook(1, true, out m); only = m.mFrames.Length;
                far = SmReadHook.ValueHook(1, Ref(3, 1));  // a number the written stack does not have: the real one
                SmReadHook.ContextHook(1, false, out m); same = m.mFrames.Length == 3;
            }, false);
            Ok(only == 4 && "what".Equals(far) && same, "readers during a save: " + only + " " + far + " " + same);

            Nested();
            Both();
            SaveFail();
            Reviewed();
            Reasons();
            Faults();
            StackLines();

            Console.WriteLine("savestackglue: " + (sFailed == 0 ? "PASS" : "FAIL " + sFailed) + ", " + sCases + " checks");
            return sFailed == 0 ? 0 : 1;
        }

        // savefail detector: every save logs its line, a failed task is ours or the game's, the handler never reaches the save
        static string Sf() { return sFail.Count == 0 ? "" : sFail[sFail.Count - 1]; }
        static void SaveFail()
        {
            bool on = sOn; sOn = false;
            Set(Plain(1), Plain(2));
            string today = Ea();
            sFail.Clear(); sSfOursAll = sSfGameAll = sSfUnkAll = sSfLines = 0;
            Ok(Save() == today && sFail.Count == 1 && Sf() == "savefail: savefail_ours 0 savefail_game 0 savefail_unknown 0 (session: ours 0 game 0 unknown 0) routable_waiting 0", "no failure: line " + Sf());
            Ok(sCol.Listeners == 0, "listener left behind after a save");
            // a game task (frames and values of the game) and tasks of ours (a hook frame, a value of ours in a field)
            Set(Plain(1), Walk(2, true), Wait(3, false, new Mine(), 5), Wait(4, false, "who", 5));
            string want = Ea();
            sFail.Clear(); sSfOursAll = sSfGameAll = sSfUnkAll = 0;
            FastStreamWriter w = new FastStreamWriter(); sOut = new Out(w.Out); sCol = new SmWriteHook(); sCol.Fail.AddRange(new ulong[] { 1, 2, 3, 4 });
            sCol.WriteHook(w, sOut);
            Ok(string.Join("\n", w.Out.ToArray()) == want, "save changed by the detector");
            Ok(sFail.Count == 5 && sFail[4] == "savefail: savefail_ours 2 savefail_game 2 savefail_unknown 0 (session: ours 2 game 2 unknown 0) routable_waiting 0", "split: " + string.Join(" | ", sFail.ToArray()));
            Ok(sFail[0].Contains("task=1 ") && sFail[0].Contains("ours=no why=none") && sFail[0].Contains("frames=Sim::Loop>"), "game task: " + sFail[0]);
            Ok(sFail[1].Contains("ours=yes why=method") && sFail[1].Contains("BuRouteHook::Orig"), "hook frame: " + sFail[1]);
            Ok(sFail[2].Contains("ours=yes why=field"), "value of ours: " + sFail[2]);
            Ok(sFail[3].Contains("ours=no"), "game values: " + sFail[3]);
            Ok(sCol.Listeners == 0 && Clean(), "listener or state left behind");
            // the handler cannot read the task, or its log throws: the save is complete and the task counts as the game's
            Set(Plain(1), Plain(2)); want = Ea();
            sFail.Clear(); sSfOursAll = sSfGameAll = sSfUnkAll = 0;
            w = new FastStreamWriter(); sOut = new Out(w.Out); sCol = new SmWriteHook(); sCol.Fail.Add(1);
            sCol.Between = delegate { TaskControl.ThrowContext = 1; };  // after task 1 is written, before the event: the handler cannot read it
            sCol.WriteHook(w, sOut);
            TaskControl.ThrowContext = 0;
            Ok(sFail.Count == 2 && sFail[0].Contains("why=unreadable") && sFail[1].Contains("savefail_unknown 1") && sFail[1].Contains("savefail_game 0"), "unreadable task: " + string.Join(" | ", sFail.ToArray()));
            sLogThrows = true;
            w = new FastStreamWriter(); sOut = new Out(w.Out); sCol = new SmWriteHook(); sCol.Fail.Add(1);
            sCol.WriteHook(w, sOut);
            sLogThrows = false;
            Ok(sCol.Listeners == 0 && string.Join("\n", w.Out.ToArray()) == want, "a log that throws in the handler");
            // the game's writer throws: still unsubscribed, still a line
            sFail.Clear();
            w = new FastStreamWriter(); sOut = new Out(w.Out); sCol = new SmWriteHook(); sCol.Throw = true; sCol.Fail.Add(1);
            bool threw = false; try { sCol.WriteHook(w, sOut); } catch (InvalidOperationException) { threw = true; }
            Ok(threw && sCol.Listeners == 0 && sFail.Count == 1 && Sf().StartsWith("savefail: savefail_ours 0"), "game exception: " + sFail.Count);
            // a swap that did not land: no frames, the task still counts
            sFail.Clear(); SaveStackMap.Refused = 1;
            w = new FastStreamWriter(); sOut = new Out(w.Out); sCol = new SmWriteHook(); sCol.Fail.Add(1); sCol.WriteHook(w, sOut);
            SaveStackMap.Refused = 0;
            Ok(sFail.Count == 2 && sFail[0].Contains("why=unreadable") && sFail[1].Contains("savefail_unknown 1") && sFail[1].Contains("savefail_game 0"), "refused swap: " + string.Join(" | ", sFail.ToArray()));
            // the lines are capped per session
            sFail.Clear(); sSfLines = 50;
            w = new FastStreamWriter(); sOut = new Out(w.Out); sCol = new SmWriteHook(); sCol.Fail.Add(1); sCol.WriteHook(w, sOut);
            Ok(sFail.Count == 1 && sFail[0].Contains("savefail_game 1"), "line cap: " + sFail.Count);
            sSfLines = 0; sOn = on;
        }

        static void Nested()
        {
            Set(Walk(1, true), Wait(2, true, "who", 5));
            string today = Ea(), vanilla = Ea(Walk(1, false), Wait(2, false, "who", 5)), inner = null;
            bool plain = false;
            int lines = sLog.Count;
            FastStreamWriter w = new FastStreamWriter();
            Out o = new Out(w.Out);
            SmWriteHook outer = new SmWriteHook();
            outer.Between = delegate { inner = Save(); plain = ReferenceEquals(sCol.Got, sOut); };
            outer.WriteHook(w, o);
            Ok(inner == today && plain, "nested save is not the game's own");
            Ok(string.Join("\n", w.Out.ToArray()) == vanilla, "outer save after a nested one");
            Ok(sLog.Count == lines + 3 && Last() == "savestackmap: written=2, mapped=2, no hook frame=0, left as today=0, nested=1, refused=0" && Clean(), "nested: " + Last());
            Ok(sLog[lines].StartsWith("savestackmap stack: n=1 ") && sLog[lines + 1].StartsWith("savestackmap stack: n=2 "), "nested: the outer save's lines " + sLog[lines]);
            Ok(Save() == vanilla && !Last().Contains("nested"), "save after a nested one: " + Last());
        }

        // savestackmap and savenames in one save (docs/1016 §9): the map gives the stack, savenames gives the hooked delegate on it
        // the game's name. One works without the other, and an error in one leaves the other alone.
        static void Both()
        {
            Action<object> swapped = Mine.Swapped;  // after a swap a method of the game answers with the hook's class
            MethodInfo live = typeof(Mine).GetMethod("Swapped");
            SaveNames.Record(live, typeof(Sim), typeof(SfHook).FullName);
            SmRecord(live, typeof(SfHook), null, null);
            const string ours = "method Ts3Fixes.Fixes+Mine.Swapped,Object", game = "method Game.Sim.Swapped,Object";
            sDelegates = true;
            foreach (bool inner in new bool[] { false, true })
            {
                string at = inner ? "both, our writer: " : "both, the engine's writer: ";
                sInner = inner; sNames = false;
                Set(Wait(1, true, swapped, 5));
                string today = Ea(), vanilla = Ea(Wait(1, false, swapped, 5));
                Ok(today != vanilla && vanilla.Contains(ours) && Save() == vanilla, at + "the map alone");
                sNames = true;
                string got = Save();
                Ok(got == vanilla.Replace(ours, game) && !got.Contains("Ts3Fixes") && Last().Contains("mapped=1") && Clean(), at + "not the unmodded save:\n" + got);
                sOn = false; Ok(Save() == today.Replace(ours, game), at + "savenames alone"); sOn = true;
                int errors = SaveNames.Errors;
                sNamesThrow = true; Ok(Save() == vanilla && SaveNames.Errors > errors && Last().Contains("mapped=1") && Clean(), at + "an error in savenames"); sNamesThrow = false;
            }
            sDelegates = sNames = sInner = false;
            Rehook();
        }

        // A Sim asleep in EA's body of Sim.Go under one hook: mapped for each class of docs/1016 §13, left as today for the classes
        // §13.4 leaves out. A helper of ours between the hook and the body is refused for all of them (none is on sSmHelpers).
        static FakeTask Go(ulong id, Type hook, bool helper)
        {
            F inner = new F(typeof(Sim), "Called", 31, Me, 0, "x");
            F body = new F(hook ?? typeof(Sim), hook != null ? "Orig" : "Go", 300, Me, 1, "who", 7).On(7);
            if (hook == null) return Task(id, Outer(), body, inner);
            F top = new F(typeof(Sim), "Go", 907, Me, 0, "who");
            return helper ? Task(id, Outer(), top, new F(hook, "Helper", 908, Me, 0, "who"), body, inner) : Task(id, Outer(), top, body, inner);
        }
        static void Reviewed()
        {
            Type[] listed = { typeof(UfFinishActionHook), typeof(SflRouteHook), typeof(TsRouteHook), typeof(LaneSnapHook), typeof(LaneSnapTraversalHook),
                typeof(PortalAdaptorHook), typeof(ShlLaneHook), typeof(ShlAcquireHook), typeof(LdsQueueHook), typeof(SwePortalHook), typeof(LkpHook),
                typeof(SnrBlockedHook), typeof(PortalReplanHook), typeof(VisitLotHook), typeof(GoToLotHook), typeof(GoToCommunityLotHook),
                typeof(VisitCommunityLotHook), typeof(VclSubHook0), typeof(VclSubHook1), typeof(VclSubHook2), typeof(VclSubHook3), typeof(VclSubHook4),
                typeof(VclSubHook5), typeof(BouncerRunHook), typeof(VehicleLegHook), typeof(VlGetInCarHook), typeof(PpcHook), typeof(SvcRunHook),
                typeof(SncPlayHook), typeof(PrHook), typeof(SwStepHook), typeof(CpExitHook), typeof(RheEnterHook), typeof(CbTruckHook),
                typeof(IceCreamHook), typeof(DanceFloorDiagHook), typeof(EpkApproachHook), typeof(VnTestGate), typeof(VnQueue) };
            Type[] not = { typeof(SlrSlotsHook), typeof(SlrPartsHook), typeof(RouteBackoffHook) };
            foreach (Type h in listed)
            {
                sSmTargets.Clear(); sSmStubs.Clear();
                Hook("Go", h, "Orig");
                Mapped(Go(1, h, false), Go(1, null, false), h.Name);
                Left(Go(1, h, true), "our helper calls the body");
            }
            foreach (Type h in not)
            {
                sSmTargets.Clear(); sSmStubs.Clear();
                Hook("Go", h, "Orig");
                Left(Go(1, h, false), "hook not reviewed");
            }
            // walks home (docs/1016 §15): held while the finally still has a walk style to release, mapped once it is handed
            foreach (Type h in new Type[] { typeof(GoHomeHook), typeof(VirtualHomeHook) })
            {
                sSmTargets.Clear(); sSmStubs.Clear();
                Hook("Go", h, "Orig");
                sWalkFree.Clear();
                Left(Go(1, h, false), "hook holds a change");
                sWalkFree.Add(Me);
                Mapped(Go(1, h, false), Go(1, null, false), h.Name + " handed");
                Left(Go(1, h, true), "our helper calls the body");
                sWalkFree.Clear(); sWalkFree.Add(new Sim());
                Left(Go(1, h, false), "hook holds a change");  // another object's hand-over says nothing about this frame
                sWalkFree.Clear();
            }
            // a hook not on the walk list never asks: BouncerRunHook maps with nothing handed
            sSmTargets.Clear(); sSmStubs.Clear();
            Hook("Go", typeof(BouncerRunHook), "Orig");
            sWalkFreeThrows = true;
            Mapped(Go(1, typeof(BouncerRunHook), false), Go(1, null, false), "no walk question for other hooks");
            sWalkFreeThrows = false;
            // two reviewed hooks on one walk (UfFinishActionHook over the route action, SflRouteHook over PerformRoute): both mapped
            sSmTargets.Clear(); sSmStubs.Clear();
            Hook("Go", typeof(UfFinishActionHook), "Orig");
            Hook("Wait", typeof(SflRouteHook), "Orig");
            F waitBody = new F(typeof(SflRouteHook), "Orig", 200, Me, 1, "who", 5).On(5), go = new F(typeof(UfFinishActionHook), "Orig", 300, Me, 1, "who", 7).On(7);
            FakeTask both = Task(1, Outer(), new F(typeof(Sim), "Go", 907, Me, 0, "who"), go, new F(typeof(Sim), "Wait", 909, Me, 0, "who"), waitBody,
                new F(typeof(Sim), "Called", 31, Me, 0, "x"));
            FakeTask plain = Task(1, Outer(), new F(typeof(Sim), "Go", 300, Me, 1, "who", 7).On(7), new F(typeof(Sim), "Wait", 200, Me, 1, "who", 5).On(5),
                new F(typeof(Sim), "Called", 31, Me, 0, "x"));
            Mapped(both, plain, "a walk under two reviewed hooks");
            // two reviewed hooks on one method (IceCreamTruck.OneShotRouteToLot: IceCreamHook went in first, CbTruckHook over it): the
            // newest hook's frame and the older hook's code under CbTruckHook's stub are left out, EA's body under IceCreamHook's stub stays
            sSmTargets.Clear(); sSmStubs.Clear();
            Hook("Go", typeof(IceCreamHook), "Orig");
            Hook("Go", typeof(CbTruckHook), "Orig");
            FakeTask truck = Task(1, Outer(), new F(typeof(Sim), "Go", 907, Me, 0, "who"), new F(typeof(CbTruckHook), "Orig", 908, Me, 0, "who"),
                new F(typeof(IceCreamHook), "Orig", 300, Me, 1, "who", 7).On(7), new F(typeof(Sim), "Called", 31, Me, 0, "x"));
            Mapped(truck, Go(1, null, false), "two reviewed hooks on one method");
            Rehook();
        }

        static void Reasons()
        {
            Mine mine = new Mine();
            // an allowed hook with one that is not, on one method and on two
            Hook("Wait", typeof(BadHook), "Orig");
            FakeTask t = Wait(1, true, "who", 5);
            F[] two = { Outer(), new F(typeof(Sim), "Wait", 904, Me, 0, "who"), new F(typeof(BadHook), "Orig", 901, Me, 0, "who"), new F(typeof(SyncWaitHook), "Orig", 902, Me, 0, "who"),
                new F(typeof(ReceiveHook), "Orig", 200, Me, 0, "who") };
            Left(Task(1, two), "hook not reviewed");
            F[] nest = { Outer(), new F(typeof(Sim), "Walk", 900, Me, 0, R, "w"), new F(typeof(BuRouteHook), "Orig", 100, Me, 0, R, "w"), new F(typeof(Sim), "Wait", 904, Me, 0, "who"),
                new F(typeof(BadHook), "Orig", 901, Me, 0, "who"), new F(typeof(SyncWaitHook), "Orig", 902, Me, 0, "who"), new F(typeof(ReceiveHook), "Orig", 200, Me, 0, "who") };
            Left(Task(1, nest), "hook not reviewed");
            Rehook();
            // a refused stack beside a mapped one: each gets its own form, the method table names the shared stub as the game's
            Set(Walk(1, true), Walk(2, true, R, mine));
            string s = Save();
            Ok(Last() == "savestackmap: written=2, mapped=1, no hook frame=0, left as today=1, object of ours=1, refused=0", "mapped beside refused: " + Last());
            Ok(s.StartsWith(Ea(Walk(1, false)).Split(new string[] { "\nmethod Game.Sim.Loop" }, StringSplitOptions.None)[0]), "mapped beside refused: first task");
            Ok(Count(s, "frame ") == 3 + 4, "mapped beside refused: " + Count(s, "frame ") + " frames");

            Route held = new Route(); held.DoRouteFail = false;
            // docs/1016 §14.2: only a flag BuRouteHook's quiet walk cleared (its local show is true) is held; one the game cleared
            // has nothing of ours to put back
            Mapped(Walk(1, true, held, "who", 0, false, false), Walk(1, false, held, "who"), "a flag the game cleared");
            Left(Walk(1, true, held, "who", 3, true, false), "hook holds a change");
            Mapped(Walk(1, true, R, "who", 3, true, false), Walk(1, false, R, "who"), "a quiet route whose flag is set again");
            Mapped(Walk(1, true, null, "who"), Walk(1, false, null, "who"), "no route");
            Mapped(Wait(1, true, held, 5), Wait(1, false, held, 5), "a route under another hook");
            Mapped(Wait(1, true, held, 5, true), Wait(1, false, held, 5), "a cleared route and a true bool under another hook");
            // F1: BuRouteHook's rules run DoRoute's body from a helper of ours, on a route of their own (Near, Walk, Out) or on the
            // hook's own route with options changed until after the body (F2). Both are written as today.
            Route near = new Route();
            Left(WalkVia(1, near), "our helper calls the body");
            Left(WalkVia(1, R), "our helper calls the body");
            // a hook that may have helpers stacked with one that may not: the target may not
            sSmTargets.Clear(); sSmStubs.Clear();
            Hook("Wait", typeof(ReceiveHook), "Orig");
            Hook("Wait", typeof(SfHook), "Orig");
            Left(Task(1, Outer(), new F(typeof(Sim), "Wait", 901, Me, 0, "who"), new F(typeof(SfHook), "Orig", 902, Me, 2, "who").On(1, 2),
                new F(typeof(ReceiveHook), "Helper", 903, Me, 1, "who"), new F(typeof(ReceiveHook), "Orig", 200, Me, 1, "who", 5).On(5),
                new F(typeof(Sim), "Called", 31, Me, 0, "x")), "our helper calls the body");
            Rehook();

            // ours in the body: a field, a list of ours, an array of ours, a callback, this, the evaluation stack
            Left(Wait(1, true, mine, 5), "object of ours");
            Left(Wait(1, true, "who", mine), "object of ours");
            Left(Wait(1, true, new List<Mine>(), 5), "object of ours");
            Left(Wait(1, true, new Mine[1], 5), "object of ours");
            Left(Wait(1, true, new Action<object>(mine.Say), 5), "object of ours");
            Left(Wait(1, true, new Action<object>(Me.Called) + new Action<object>(mine.Say), 5), "object of ours");
            Left(Wait(1, true, new Action<object>(mine.Say) + new Action<object>(Me.Called), 5), "object of ours");
            Left(Wait(1, true, new Action<object>(new MySim().Called), 5), "object of ours");  // the game's method on an object of ours
            Left(Wait(1, true, new List<Mine>[1], 5), "object of ours");
            Left(Wait(1, true, new Action<Mine>(Me.Called), 5), "object of ours");
            // after a swap a hooked method of the game answers with the hook's class: here a method of ours with a record
            Action<object> swapped = Mine.Swapped;
            Left(Wait(1, true, swapped, 5), "object of ours");
            SmRecord(typeof(Mine).GetMethod("Swapped"), typeof(SfHook), null, null);
            Mapped(Wait(1, true, swapped, 5), Wait(1, false, swapped, 5), "a callback to a swapped method");
            Mapped(Wait(1, true, new Action<object>(Me.Called), 5), Wait(1, false, new Action<object>(Me.Called), 5), "a callback of the game");
            Func<object, bool> hooked = Me.Wait;  // a hooked method of the game is the game's
            Mapped(Wait(1, true, hooked, 5), Wait(1, false, hooked, 5), "a callback to a hooked method");
            t = Wait(1, true, "who", 5); t.C.mFrames[4].mEvalStack = new object[] { mine }; Left(t, "object of ours");
            t = Wait(1, true, "who", 5); t.C.mFrames[0].mThisObj = mine; Left(t, "object of ours");
            t = Wait(1, true, "who", 5); t.C.mYieldCallback = new Action<object>(mine.Say); Left(t, "object of ours");
            t = Wait(1, true, "who", 5); t.C.mYieldedMethodHandle = typeof(Mine).GetMethod("Say").MethodHandle; Left(t, "object of ours");
            t = Wait(1, true, "who", 5); t.C.mYieldedMethodHandle = new RuntimeMethodHandle();
            FakeTask v = Wait(1, false, "who", 5); v.C.mYieldedMethodHandle = new RuntimeMethodHandle(); Mapped(t, v, "no yielded method");

            t = Walk(1, true); t.Values[3][0] = Ref(1, 2); Left(t, "reference into a left-out frame");
            t = Walk(1, true); t.C.mFrames[3].mEvalStack = new object[] { Ref(1, 0) }; Left(t, "reference into a left-out frame");
            t = Walk(1, true); t.Values[2][0] = "text"; Left(t, "argument type differs");
            t = Wait(1, true, "who", 5); t.C.mFrames[4].mThisObj = new Sim(); Left(t, "other object");
            t = Walk(1, true); t.C.mFrames[1].mArgsOffset += 8; Left(t, "wrong position");
            sTwin = true; Left(Walk(1, true), "same code twice"); sTwin = false;
            // under a hook that may have no helpers (BuRouteHook) our frame below it is a helper; under one that may (ReceiveHook) it sleeps
            Left(Task(1, Outer(), new F(typeof(Sim), "Walk", 900, Me, 0, R, "w"), new F(typeof(Mine), "Say", 1, mine, 0, "x")), "our helper calls the body");
            Left(Task(1, Outer(), new F(typeof(Sim), "Wait", 901, Me, 0, "who"), new F(typeof(Mine), "Say", 1, mine, 0, "x")), "our code sleeps");
            Left(Task(1, Outer(), new F(typeof(Mine), "Say", 1, mine, 0, "x")), "our code in the stack");
            // a method of a generic class cannot be looked up: doubt, also between hook and body
            F gen = new F(typeof(Sim), "Called", 1, Me, 0, "x");
            gen.M = typeof(Gen<string>).GetMethod("Run"); gen.Vals = new object[0];
            Left(Task(1, Outer(), gen), "game body without its hook");
            t = Wait(1, true, "who", 5); t.C.mFrames[3].mMethodHandle = gen.M.MethodHandle; Left(t, "another method between");

            foreach (string stub in new string[] { "Orig", "Orig2" })
            {
                sSmTargets.Clear(); sSmStubs.Clear();
                Hook("Wait", typeof(LoopIdleHook), null);
                sSmTargets.Clear();
                Hook("Wait", typeof(OddHook), stub);
                sSmTargets[typeof(Sim).GetMethod("Wait").MethodHandle.Value].Reviewed = true;
                Left(Task(1, Outer(), new F(typeof(Sim), "Wait", 901, Me, 0, "who"), new F(typeof(OddHook), stub, 200, Me, 0, "who")), "signature differs");
            }
            Rehook();
        }

        static int Count(string s, string what) { int n = 0; for (int i = s.IndexOf(what); i >= 0; i = s.IndexOf(what, i + 1)) n++; return n; }

        // the k-th line per stack from the end
        static string Stack(int k)
        {
            for (int i = sLog.Count - 1; i >= 0; i--) if (sLog[i].StartsWith("savestackmap stack: n=") && k-- == 0) return sLog[i];
            return "";
        }

        // savestackmap stack: one line per stack, with the Sim, its scope, the method, the hooks, the result and the hook that decided
        static void StackLines()
        {
            Rehook();
            sWho.Clear();
            sWho[1] = "Bo SaveSm/household"; sWho[2] = "Gale SaveSm/household"; sWho[3] = "Pat Town/other";
            Set(Walk(1, true), Wait(2, true, "who", 5), Plain(3), Plain(4));
            int lines = sLog.Count;
            Save();
            Ok(sLog.Count == lines + 5, "a line per stack and the count: " + (sLog.Count - lines));
            Ok(Stack(3) == "savestackmap stack: n=1 sim=Bo SaveSm scope=household method=Sim.Walk hooks=BuRouteHook result=mapped by=BuRouteHook", Stack(3));
            Ok(Stack(2) == "savestackmap stack: n=2 sim=Gale SaveSm scope=household method=Sim.Wait hooks=ReceiveHook,SyncWaitHook result=mapped by=SyncWaitHook", Stack(2));
            Ok(Stack(1) == "savestackmap stack: n=3 sim=Pat Town scope=other method=Sim.Called hooks=none result=no hook frame by=none", Stack(1));
            Ok(Stack(0) == "savestackmap stack: n=4 sim=? scope=unknown method=Sim.Called hooks=none result=no hook frame by=none", Stack(0));
            // not reviewed: the first hook not on the list decides, though a later one (SlrSlotsHook) is not listed either
            Hook("Wait", typeof(BadHook), "Orig");
            Hook("Wait", typeof(SlrSlotsHook), "Orig");
            Set(Task(2, Outer(), new F(typeof(Sim), "Wait", 904, Me, 0, "who"), new F(typeof(SlrSlotsHook), "Orig", 905, Me, 0, "who"), new F(typeof(BadHook), "Orig", 901, Me, 0, "who"),
                new F(typeof(SyncWaitHook), "Orig", 902, Me, 0, "who"), new F(typeof(ReceiveHook), "Orig", 200, Me, 0, "who")));
            Save();
            Ok(Stack(0) == "savestackmap stack: n=1 sim=Gale SaveSm scope=household method=Sim.Wait hooks=ReceiveHook,SyncWaitHook,BadHook,SlrSlotsHook result=hook not reviewed by=BadHook", Stack(0));
            // a walk with BuRouteHook outside it: the line names the hook that stopped the stack, not the outer one
            Set(Task(1, Outer(), new F(typeof(Sim), "Walk", 900, Me, 0, R, "w"), new F(typeof(BuRouteHook), "Orig", 100, Me, 0, R, "w"), new F(typeof(Sim), "Wait", 904, Me, 0, "who"),
                new F(typeof(SlrSlotsHook), "Orig", 905, Me, 0, "who"), new F(typeof(BadHook), "Orig", 901, Me, 0, "who"), new F(typeof(SyncWaitHook), "Orig", 902, Me, 0, "who"),
                new F(typeof(ReceiveHook), "Orig", 200, Me, 0, "who")));
            Save();
            Ok(Stack(0) == "savestackmap stack: n=1 sim=Bo SaveSm scope=household method=Sim.Wait hooks=BuRouteHook,ReceiveHook,SyncWaitHook,BadHook,SlrSlotsHook result=hook not reviewed by=BadHook", Stack(0));
            Rehook();
            // holds a change, our helper calls the body, our code in the stack
            Route held = new Route(); held.DoRouteFail = false;
            Set(Walk(1, true, held, "who", 3, true, false), WalkVia(3, new Route()), Task(4, Outer(), new F(typeof(Mine), "Say", 1, new Mine(), 0, "x")));
            Save();
            Ok(Stack(2) == "savestackmap stack: n=1 sim=Bo SaveSm scope=household method=Sim.Walk hooks=BuRouteHook result=hook holds a change by=BuRouteHook", Stack(2));
            Ok(Stack(1) == "savestackmap stack: n=2 sim=Pat Town scope=other method=Sim.Walk hooks=BuRouteHook result=our helper calls the body by=BuRouteHook", Stack(1));
            Ok(Stack(0) == "savestackmap stack: n=3 sim=? scope=unknown method=Sim.Loop hooks=none result=our code in the stack by=none", Stack(0));
            // a walk home whose walk style is still on the Sim: held, and the line names the walk hook
            Hook("Go", typeof(GoHomeHook), "Orig");
            sWalkFree.Clear();
            Set(Go(1, typeof(GoHomeHook), false));
            Save();
            Ok(Stack(0) == "savestackmap stack: n=1 sim=Bo SaveSm scope=household method=Sim.Go hooks=GoHomeHook result=hook holds a change by=GoHomeHook", Stack(0));
            Rehook();
            // a lookup that throws loses the line, not the save
            Set(Walk(1, true));
            sWhoThrows = true; lines = sLog.Count;
            Ok(Save() == Ea(Walk(1, false)) && sLog.Count == lines + 1 && Clean(), "a Sim lookup that throws");
            sWhoThrows = false;
            // the cap: 400 lines a save, household always, the rest counted in the last line
            FakeTask[] many = new FakeTask[SaveStackMap.kStackLines + 3];
            for (int i = 0; i < many.Length; i++) many[i] = Plain((ulong)(10 + i));
            many[many.Length - 1] = Walk(1, true);
            Set(many);
            lines = sLog.Count;
            Save();
            Ok(sLog.Count == lines + SaveStackMap.kStackLines + 1 + 2, "cap: " + (sLog.Count - lines));
            Ok(Stack(0).StartsWith("savestackmap stack: n=403 sim=Bo SaveSm scope=household ") && Last() == "savestackmap stack: more=2", "cap: " + Stack(0) + " | " + Last());
            sWho.Clear();
        }

        static void Faults()
        {
            // each exception of ours: the game's context, counted once
            FakeTask t = Walk(1, true);
            TaskControl.ThrowValue = 1;
            Set(t);
            TaskContext c;
            sSmWriting = true; sSmSave = new SmSave(); SaveStackMap.StartSave();
            SmReadHook.ContextHook(1, false, out c);
            Ok(c.mFrames.Length == 4 && sSmSave.Plans.Count == 0 && SaveStackMap.Seen[(int)SaveStackMap.Reason.Error] == 1, "a field read that throws");
            sSmWriting = false; sSmSave = null; TaskControl.ThrowValue = 0;
            sFindThrows = true; Left(Walk(1, true), "error"); sFindThrows = false;
            t = Walk(1, true); t.C.mFrames[0].mFields = null; t.C.mFrames[0].mEvalStack = null; Set(t);
            SaveStackMap.StartSave(); SmMap(new SmSave(), 1, ref t.C);
            Ok(t.C.mFrames.Length == 3 && t.C.mFrames[0].mEvalStack == null, "no fields, no stack");
            // no name for the stub (its method is not in SaveNames): mapped is taken back
            sSmTargets[typeof(Sim).GetMethod("Walk").MethodHandle.Value].Live = typeof(Sim).GetMethod("Called");
            Left(Walk(1, true), "error");
            Ok(Stack(0).EndsWith(" result=error by=BuRouteHook"), "line of a plan taken back: " + Stack(0));
            Rehook();
            // F3: Walk's body, Wait's body inside it. Walk's stub gets its name first, then Wait's stub has none: the stack is
            // written as today, and Walk's stub keeps its own name in the method table (no name of a failed stack stays).
            sSmTargets[typeof(Sim).GetMethod("Wait").MethodHandle.Value].Live = typeof(Sim).GetMethod("Called");
            t = Task(1, Outer(), new F(typeof(Sim), "Walk", 900, Me, 1, R, "who", "ours"), new F(typeof(BuRouteHook), "Orig", 100, Me, 2, R, "who", 55).On(1, 2),
                new F(typeof(Sim), "Wait", 901, Me, 0, "who"), new F(typeof(SyncWaitHook), "Orig", 902, Me, 2, "who").On(1, 2),
                new F(typeof(ReceiveHook), "Helper", 903, Me, 1, "who"), new F(typeof(ReceiveHook), "Orig", 200, Me, 1, "who", 5).On(5),
                new F(typeof(Sim), "Sleep", 30, Me, 1, Ref(6, 1), "what").On(Ref(6, 0)));
            Left(t, "error");
            SmSave failed = new SmSave();
            SaveStackMap.StartSave(); SmMap(failed, 1, ref TaskControl.Tasks[0].C);
            Ok(failed.Stubs.Count == 0 && failed.Plans.Count == 0 && TaskControl.Tasks[0].C.mFrames.Length == 8, "F3: a failed stack left " + failed.Stubs.Count + " names");
            Rehook();
            Mapped(Task(1, Outer(), new F(typeof(Sim), "Walk", 900, Me, 1, R, "who", "ours"), new F(typeof(BuRouteHook), "Orig", 100, Me, 2, R, "who", 55).On(1, 2),
                    new F(typeof(Sim), "Wait", 901, Me, 0, "who"), new F(typeof(SyncWaitHook), "Orig", 902, Me, 2, "who").On(1, 2),
                    new F(typeof(ReceiveHook), "Helper", 903, Me, 1, "who"), new F(typeof(ReceiveHook), "Orig", 200, Me, 1, "who", 5).On(5),
                    new F(typeof(Sim), "Sleep", 30, Me, 1, Ref(6, 1), "what").On(Ref(6, 0))),
                Task(1, Outer(), new F(typeof(Sim), "Walk", 100, Me, 2, R, "who", 55).On(1, 2), new F(typeof(Sim), "Wait", 200, Me, 1, "who", 5).On(5),
                    new F(typeof(Sim), "Sleep", 30, Me, 1, Ref(2, 1), "what").On(Ref(2, 0))), "two bodies, one in the other");
            // asked twice in one save, and the stack is another one: the first plan is gone
            Set(Walk(1, true));
            string field = null;
            SmSave two = sSmSave = new SmSave();
            SmMap(two, 1, ref TaskControl.Tasks[0].C);
            Ok(two.Plans.Count == 1, "no plan");
            Set(Plain(1));
            SmMap(two, 1, ref TaskControl.Tasks[0].C);
            field = (string)SmReadHook.ValueHook(1, Ref(1, 0));
            Ok(two.Plans.Count == 0 && field == "x", "plan of the first stack used: " + field);
            sSmSave = null;
            // no frames at all
            t = Plain(1); t.C.mFrames = new TaskFrame[0]; t.Values = new object[0][]; Set(t);
            Ok(Save() == Ea() && Last() == "savestackmap: written=0, mapped=0, no hook frame=0, left as today=0, refused=0", "no frames: " + Last());

            // the game's own exceptions go through, and the next save is right
            Set(Walk(1, true));
            TaskControl.ThrowContext = 1; Thrown(delegate { Save(); }, "GetTaskContext"); TaskControl.ThrowContext = 0;
            Thrown(delegate { Save(null, true); }, "Write");
            sSmSave = new SmSave(); SaveStackMap.Result r = new SaveStackMap.Result(); r.Kept = new int[] { 0 }; sSmSave.Plans[1] = r;
            TaskControl.ThrowValue = 1;
            bool threw = false; try { SmReadHook.ValueHook(1, Ref(0, 0)); } catch (InvalidOperationException) { threw = true; }
            Ok(threw, "GetFieldValue: the game's own exception was swallowed");
            TaskControl.ThrowValue = 0;
            TaskFieldReference f = Ref(0, 0);
            Ok(!SmReadHook.ResolveHook(1, ref f) && f.mFrameIndex == 0, "a reference the game cannot resolve");
            sSmSave = null;
            Mapped(Walk(1, true), Walk(1, false), "after the exceptions");

            // the switch or the log throws: the save is complete
            Set(Walk(1, true));
            string today = Ea();
            sSwitchThrows = true; Ok(Save() == today && Clean(), "a switch that throws"); sSwitchThrows = false;
            sLogThrows = true; Ok(Save() == Ea(Walk(1, false)) && Clean(), "a log that throws"); sLogThrows = false;

            // one hook that did not go in: nothing is mapped
            foreach (string m in new string[] { "Write", "GetTaskContext", "GetFieldValue", "ResolveFieldReference" })
            {
                SaveStackMap.Refused = 0; sRefuse = m;
                ApplySaveStacks();
                int lines = sLog.Count;
                Ok(SaveStackMap.Refused == 1 && Save() == today && sLog.Count == lines, m + " refused");
            }
            SaveStackMap.Refused = 0; sRefuse = null;

            // the writer passes the rest on
            List<string> l = new List<string>();
            SmWriter w = new SmWriter(new Out(l), new SmSave());
            w.WriteField(5, typeof(int)); w.WriteTypedField("x"); w.WriteReference(null);
            Ok(string.Join("|", l.ToArray()) == "field 5 Int32|typed String x|ref null", "writer: " + string.Join("|", l.ToArray()));
        }
    }
}

static class Program { static int Main() { return Fixes.Glue(); } }
