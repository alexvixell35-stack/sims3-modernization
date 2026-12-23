using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.Store.Objects;

namespace Ts3Agent
{
    // Forced repros for docs/12343, one agent step per switch: ops start, step, read, undo. "start" prepares the run, every "step" carries
    // it on until it has to wait (done = true at the end), "read" prints "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    // Every run also makes its controls, in which no counter may move: a control that goes wrong ends the run with "error"; an error that
    // begins with "setup:" says nothing about the fix. Never save afterwards.
    public static partial class Handlers
    {
        static void RegisterForceHiddenHelpers()
        {
            Dispatcher.Register("plannerwatchjig_force", HdnfWatchCmd);
            Dispatcher.Register("wormholejig_force", HdnfWormCmd);
            Dispatcher.Register("stormjig_force", HdnfStormCmd);
            Dispatcher.Register("hiddenhelpers_saved", HdnfSaved);
        }

        const BindingFlags kHdnfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate bool HdnfCond();
        delegate bool HdnfWant(Sim s);
        delegate void HdnfBack();

        static IEnumerator<string> sHdnfRun;
        static string sHdnfSwitch, sHdnfState, sHdnfError, sHdnfWhat;
        static bool sHdnfDone, sHdnfBug, sHdnfGood;
        static int[] sHdnfBase;
        static int sHdnfWould, sHdnfFixed;
        static readonly List<HdnfBack> sHdnfBack = new List<HdnfBack>();  // what undo has to take back, the newest first
        static readonly List<Sim> sHdnfPicked = new List<Sim>();

        // Each command asks for live mode itself: tools/harness/realism.ts reads the gate from the registered method.
        static object HdnfWatchCmd(Args a)
        {
            RequireLive();
            return HdnfOp(a, "plannerwatchjig");
        }

        static object HdnfWormCmd(Args a)
        {
            RequireLive();
            return HdnfOp(a, "wormholejig");
        }

        static object HdnfStormCmd(Args a)
        {
            RequireLive();
            return HdnfOp(a, "stormjig");
        }

        static object HdnfOp(Args a, string sw)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = HdnfUndo(); return r; }
            if (op == "start")
            {
                HdnfUndo();
                sHdnfSwitch = sw;
                sHdnfRun = HdnfRunOf(sw).GetEnumerator();
                op = "step";
            }
            if (sHdnfSwitch != sw) throw new McpException(sw + "_force: run op start first");
            if (op == "step")
            {
                if (sHdnfRun != null)
                {
                    try
                    {
                        if (sHdnfRun.MoveNext()) sHdnfState = sHdnfRun.Current;
                        else { sHdnfRun = null; sHdnfDone = true; sHdnfState = "done"; }
                    }
                    catch (Exception e) { sHdnfRun = null; sHdnfError = sHdnfState + ": " + e.Message; }
                }
                r["done"] = sHdnfDone; r["state"] = sHdnfState;
                if (sHdnfError != null) r["error"] = sHdnfError;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op start|step|read|undo");
            if (!sHdnfDone) throw new McpException(sw + "_force: the run is not finished: " + (sHdnfError ?? sHdnfState));
            string verdict = sHdnfBug && !sHdnfGood && sHdnfWould > 0 && sHdnfFixed == 0 ? "BROKEN" : sHdnfGood && !sHdnfBug && sHdnfFixed > 0 && sHdnfWould == 0 ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sHdnfWhat + "; controls ok; would " + sHdnfWould + ", fixed " + sHdnfFixed + "; verdict: " + verdict;
            return r;
        }

        static IEnumerable<string> HdnfRunOf(string sw)
        {
            switch (sw)
            {
                case "plannerwatchjig": return HdnfWatchRun();
                case "wormholejig": return HdnfWormRun();
                default: return HdnfStormRun();
            }
        }

        static int HdnfUndo()
        {
            int n = sHdnfBack.Count;
            sHdnfRun = null; sHdnfSwitch = null; sHdnfState = null; sHdnfError = null; sHdnfWhat = null; sHdnfBase = null;
            sHdnfDone = sHdnfBug = sHdnfGood = false; sHdnfWould = sHdnfFixed = 0;
            for (int i = n - 1; i >= 0; i--)
                try { sHdnfBack[i](); }
                catch (Exception e) { sAsyncLog.Add("hidden helpers undo: " + e.Message); }
            sHdnfBack.Clear();
            return n;
        }

        // ---- counters: would, fixed, errors ------------------------------------------------------------------------------

        static int[] HdnfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 117759) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void HdnfMark() { sHdnfBase = (int[])HdnfCounters().Clone(); }

        static int HdnfMoved(int which)
        {
            string sw = sHdnfSwitch;
            int slot = (sw == "plannerwatchjig" ? 117751 : sw == "wormholejig" ? 117754 : 117757) + which;
            return HdnfCounters()[slot] - sHdnfBase[slot];
        }

        // The end of the case under test: its counters, and no errors.
        static void HdnfTake()
        {
            sHdnfWould = HdnfMoved(0); sHdnfFixed = HdnfMoved(1);
            if (HdnfMoved(2) != 0) throw new McpException("errors counted: " + HdnfMoved(2));
        }

        static void HdnfControl(string name, bool ok)
        {
            if (!ok) throw new McpException("control failed: " + name);
            if (HdnfMoved(0) != 0 || HdnfMoved(1) != 0 || HdnfMoved(2) != 0) throw new McpException("control failed, a counter moved: " + name);
        }

        // ---- waiting, orders, Sims, objects --------------------------------------------------------------------------------

        static IEnumerable<string> HdnfRest(string what, int steps) { for (int i = 0; i < steps; i++) yield return what; }

        static object HdnfGet(object o, Type t, string f) { return t.GetField(f, kHdnfAll).GetValue(o); }

        static IEnumerable<string> HdnfUntil(string what, float minutes, HdnfCond ready)
        {
            DateAndTime from = SimClock.CurrentTime();
            while (!ready())
            {
                if (SimClock.ElapsedTime(TimeUnit.Minutes, from) > minutes) throw new McpException("not within " + minutes + " Sim minutes");
                yield return what;
            }
        }

        static InteractionInstance HdnfOrder(InteractionDefinition def, GameObject target, Sim s)
        {
            InteractionInstance i = def.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (i == null || !s.InteractionQueue.Add(i)) throw new McpException("the queue refused EA's order");
            return i;
        }

        // An idle grown-up resident nobody plays, from another family than those picked before. Undo puts him back.
        static Sim HdnfPick(HdnfWant want)
        {
            if (sHdnfPicked.Count == 0) sHdnfBack.Add(delegate { sHdnfPicked.Clear(); });
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || s.Household == null || s.Household.IsSpecialHousehold || s.LotHome == null || s.Parent != null || s.IsSleeping
                    || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.Elder || s.SimDescription.IsPregnant || s.SimDescription.IsGhost || s.SimDescription.IsRobot || s.SimDescription.IsMummy
                    || s.SimDescription.IsVampire || s.Service != null || s.SimDescription.AssignedRole != null || want != null && !want(s)) continue;
                if (sHdnfPicked.Exists(delegate (Sim x) { return x.Household == s.Household; })) continue;
                Sim me = s;
                Vector3 was = me.Position;
                sHdnfPicked.Add(me);
                me.InteractionQueue.CancelAllInteractions();
                me.Autonomy.IncrementAutonomyDisabled();
                sHdnfBack.Add(delegate
                {
                    if (me.HasBeenDestroyed) return;
                    me.InteractionQueue.CancelAllInteractions();
                    me.Autonomy.DecrementAutonomyDisabled();
                    me.SetPosition(was);
                });
                return me;
            }
            throw new McpException("no idle grown-up resident left");
        }

        // Puts a Sim about this far from a thing, on the same lot and out of doors.
        static void HdnfStand(Sim s, GameObject by, float dist)
        {
            for (int i = 0; i < 16; i++)
            {
                double w = Math.PI * i / 8;
                Vector3 p = by.Position + new Vector3((float)(dist * Math.Cos(w)), 0f, (float)(dist * Math.Sin(w))), fwd = Vector3.UnitZ;
                p.y = World.GetTerrainHeight(p.x, p.z);
                if (!GlobalFunctions.FindGoodLocationNearby(s, ref p, ref fwd)) continue;
                float d = (p - by.Position).Length();
                if (d < dist * 0.6f || d > dist * 1.5f || LotManager.GetLotAtPoint(p) != by.LotCurrent) continue;
                s.SetPosition(p);
                if (s.GetRoomId(eRoomDefinition.LightBlocking) == 0) return;
            }
            throw new McpException("no free place " + dist + " m from the " + by.GetType().Name);
        }

        static void HdnfDestroy(GameObject o) { if (o != null && !o.HasBeenDestroyed) o.Destroy(); }

        static bool HdnfQueued(Sim s, InteractionInstance i) { return new List<InteractionInstance>(s.InteractionQueue.InteractionList).Contains(i); }

        // Puts a new thing on free ground near the Sim; undo takes it away.
        static GameObject HdnfPut(IGameObject made, Sim near)
        {
            GameObject o = made as GameObject;
            if (o == null || o is FailureObject) throw new McpException("setup: the game does not make this object (pack or Store content missing?)");
            sHdnfBack.Add(delegate { HdnfDestroy(o); });
            Vector3 p = near.Position, fwd = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(o, ref p, ref fwd)) throw new McpException("setup: no free place near the Sim");
            o.SetPosition(p);
            o.SetForward(fwd);
            o.AddToWorld();
            return o;
        }

        // ---- the helper objects ------------------------------------------------------------------------------------------------

        // EA's one-person helpers in the world: all of them (s == null) or those that name this Sim.
        static int HdnfCount(Sim s)
        {
            int n = 0;
            foreach (SocialJigOnePerson j in Sims3.Gameplay.Queries.GetObjects<SocialJigOnePerson>())
                if (j != null && !j.HasBeenDestroyed && (s == null || object.ReferenceEquals(HdnfGet(j, typeof(SocialJig), "SimA"), s))) n++;
            return n;
        }

        // The helpers of a run go at the end, whoever left them.
        static void HdnfSweepLater()
        {
            List<SocialJigOnePerson> had = new List<SocialJigOnePerson>(Sims3.Gameplay.Queries.GetObjects<SocialJigOnePerson>());
            sHdnfBack.Add(delegate { foreach (SocialJigOnePerson j in Sims3.Gameplay.Queries.GetObjects<SocialJigOnePerson>()) if (!had.Contains(j)) HdnfDestroy(j); });
        }

        static Type HdnfFixes()
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                if (t != null) return t;
            }
            throw new McpException("setup: ts3fixes is not loaded");
        }

        static string HdnfHeal() { return (string)HdnfFixes().GetMethod("HiddenHelpersCheck", kHdnfAll).Invoke(null, new object[] { "heal" }); }

        // ---- plannerwatchjig

        // A planner in the state of a running presentation: somebody uses it and its kind is "present a business plan".
        static AcademicBusinessPlanner HdnfPlanner(Sim near, Sim presenter)
        {
            AcademicBusinessPlanner p = HdnfPut(GlobalFunctions.CreateObjectOutOfWorld("businessPlanner", ProductVersion.EP9), near) as AcademicBusinessPlanner;
            if (p == null) throw new McpException("setup: no business planner (University Life missing?)");
            FieldInfo kind = typeof(AcademicBusinessPlanner).GetField("mCurrentBusinessPlanningType", kHdnfAll);
            kind.SetValue(p, Enum.Parse(kind.FieldType, "PresentBusinessPlan"));
            p.AddToUseList(presenter);
            sHdnfBack.Add(delegate { if (!p.HasBeenDestroyed) p.RemoveFromUseList(presenter); });
            return p;
        }

        static InteractionInstance HdnfWatch(AcademicBusinessPlanner p, Sim s)
        {
            return HdnfOrder((InteractionDefinition)typeof(AcademicBusinessPlanner).GetNestedType("WatchPresentation", kHdnfAll).GetField("Singleton", kHdnfAll).GetValue(null), p, s);
        }

        static IEnumerable<string> HdnfWatchRun()
        {
            Sim presenter = HdnfPick(null), s = HdnfPick(null);
            HdnfSweepLater();
            AcademicBusinessPlanner p = HdnfPlanner(presenter, presenter);
            HdnfStand(s, p, 9f);
            yield return "the presentation is set up";
            int all = HdnfCount(null), mine = HdnfCount(s);
            if (mine != 0) throw new McpException("setup: the watcher has a helper object already");
            HdnfMark();
            InteractionInstance watch = HdnfWatch(p, s);
            foreach (string w in HdnfUntil("he walks to his place", 60f, delegate { return HdnfCount(s) > 0 && !s.IsRouting || !HdnfQueued(s, watch); })) yield return w;
            foreach (string w in HdnfRest("he watches", 5)) yield return w;
            if (!HdnfQueued(s, watch) || HdnfCount(s) != 1) throw new McpException("setup: he does not watch, helpers " + HdnfCount(s));
            HdnfHeal();
            yield return "the look after a load, while he watches";
            HdnfControl("the helper of a Sim who still watches stays", HdnfCount(s) == 1);
            p.RemoveFromUseList(presenter);  // the presentation is over
            foreach (string w in HdnfUntil("he stops watching", 60f, delegate { return s.InteractionQueue.Count == 0; })) yield return w;
            foreach (string w in HdnfRest("the end of the order", 2)) yield return w;
            HdnfTake();
            int left = HdnfCount(s);
            sHdnfBug = left == 1; sHdnfGood = left == 0;
            sHdnfWhat = "helper objects before " + all + ", after one watcher " + HdnfCount(null) + ", his own left " + left;
        }

        // ---- wormholejig

        static Sim sHdnfJumper;

        // Stands in for EA's window with the map (ChooseLocation), for the test's Sim only: he jumps to where he stands.
        public class HdnfChooseHook
        {
            public bool Hook(out Vector3 pos, out Vector3 forward)
            {
                Sim s = ((InteractionInstance)(object)this).InstanceActor as Sim;
                if (s == null || !object.ReferenceEquals(s, sHdnfJumper)) return Orig(out pos, out forward);
                pos = s.Position; forward = s.ForwardVector;
                return true;
            }
            public bool Orig(out Vector3 pos, out Vector3 forward) { pos = forward = Vector3.Zero; return false; }
        }

        static bool sHdnfChooseIn;

        static IEnumerable<string> HdnfWormRun()
        {
            if (!sHdnfChooseIn)
            {
                MethodInfo patch = HdnfFixes().GetMethod("Patch", kHdnfAll, null, new Type[] { typeof(Type), typeof(string), typeof(Type[]), typeof(Type), typeof(string), typeof(string) }, null);
                if (patch == null) throw new McpException("setup: Fixes.Patch not found");
                patch.Invoke(null, new object[] { typeof(StasisChamber.WormholeSelf), "ChooseLocation", new Type[] { typeof(Vector3).MakeByRefType(), typeof(Vector3).MakeByRefType() }, typeof(HdnfChooseHook), "Hook", "Orig" });
                sHdnfChooseIn = true;
            }
            Sim s = HdnfPick(null);
            HdnfSweepLater();
            sHdnfJumper = s;
            sHdnfBack.Add(delegate { sHdnfJumper = null; });
            int all = HdnfCount(null);
            HdnfMark();
            // Control: the same kind of helper of another order (none is running) is not touched by the hook on its route.
            SocialJigOnePerson other = SocialJigOnePerson.CreateOutOfWorld();
            other.SetPosition(s.Position);
            other.AddToWorld();
            other.RouteToJigA(s);
            yield return "a helper of no wormhole order";
            HdnfControl("a helper of another order stays", !other.HasBeenDestroyed && HdnfCount(s) == 0);
            HdnfDestroy(other);
            foreach (string w in HdnfRest("the control's helper goes", 2)) yield return w;
            InteractionInstance jump = HdnfOrder((InteractionDefinition)StasisChamber.WormholeSelf.Singleton, s, s);
            foreach (string w in HdnfUntil("the jump", 90f, delegate { return !HdnfQueued(s, jump); })) yield return w;
            foreach (string w in HdnfRest("the end of the order", 2)) yield return w;
            HdnfTake();
            int left = HdnfCount(null) - all;
            sHdnfBug = left == 1; sHdnfGood = left == 0;
            sHdnfWhat = "helper objects before " + all + ", after one jump " + (all + left);
        }

        // ---- stormjig

        delegate Vector3 HdnfSpot(GameObject placeObj);

        static IEnumerable<string> HdnfStormRun()
        {
            Sim s = HdnfPick(null);
            HdnfSweepLater();
            // EA's own object, without the alarms that bring stones and fire (MeteorShower.StartAlarm is not called).
            MeteorShower m = HdnfPut(GlobalFunctions.CreateObject("MeteorImpactShadowEP11", ProductVersion.EP11, Vector3.OutOfWorld, 0, Vector3.UnitZ, "Sims3.Gameplay.Objects.Miscellaneous.MeteorShower", null), s) as MeteorShower;
            if (m == null) throw new McpException("setup: no meteor shower (Into the Future missing?)");
            yield return "the shower is there";
            HdnfMark();
            // Control: the search for the stones of the shower, whose callers remove their helper themselves.
            SocialJigOnePerson stone = SocialJigOnePerson.CreateOutOfWorld();
            sHdnfBack.Add(delegate { HdnfDestroy(stone); });
            ((HdnfSpot)Delegate.CreateDelegate(typeof(HdnfSpot), m, typeof(MeteorShower).GetMethod("GetRandomPositionInBlastZone", kHdnfAll)))(stone);  // bind-ok
            yield return "a search that is not for a bolt";
            HdnfControl("the helper of another search stays", !stone.HasBeenDestroyed);
            HdnfDestroy(stone);
            foreach (string w in HdnfRest("the control's helper goes", 2)) yield return w;
            int all = HdnfCount(null);
            Simulator.AddObject(new OneShotFunctionTask(new Sims3.Gameplay.Function(m.MeteorShowerLightningCallback)));
            foreach (string w in HdnfRest("the bolt", 4)) yield return w;
            HdnfTake();
            int left = HdnfCount(null) - all;
            sHdnfBug = left == 1; sHdnfGood = left == 0;
            sHdnfWhat = "helper objects before " + all + ", after one bolt " + (all + left);
        }

        // ---- a real save and load: an old leftover of an idle Sim and a watcher in the middle of a presentation

        static ulong sHdnfIdle, sHdnfBusy;

        static Sim HdnfById(ulong id)
        {
            SimDescription d = SimDescription.Find(id);
            if (d == null || d.CreatedSim == null) throw new McpException("setup: a Sim of the test is not there after the load");
            return d.CreatedSim;
        }

        static object HdnfSaved(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            if (a.Str("op", "") == "setup")
            {
                Sim idle = HdnfPick(null), busy = HdnfPick(null);
                AcademicBusinessPlanner p = HdnfPlanner(busy, idle);
                HdnfStand(busy, p, 9f);
                HdnfWatch(p, busy);
                SocialJigOnePerson j = SocialJigOnePerson.CreateOutOfWorld();  // as EA's RouteToEmptyZoneNearObject leaves it
                j.RegisterParticipants(idle, null);
                j.SetPosition(idle.Position);
                j.AddToWorld();
                j.SetHiddenFlags(HiddenFlags.Model);
                sHdnfIdle = idle.SimDescription.SimDescriptionId; sHdnfBusy = busy.SimDescription.SimDescriptionId;
                r["line"] = "before the save: a leftover and a watcher are set";
                return r;
            }
            if (a.Str("op", "") == "ready") { r["done"] = HdnfCount(HdnfById(sHdnfIdle)) == 1 && HdnfCount(HdnfById(sHdnfBusy)) == 1; return r; }
            if (a.Str("op", "") != "loaded") throw new McpException("hiddenhelpers_saved: op setup|ready|loaded");
            Sim was = HdnfById(sHdnfIdle), watcher = HdnfById(sHdnfBusy);
            int left = HdnfCount(was), his = HdnfCount(watcher), orders = watcher.InteractionQueue.Count;
            // The load may end his order; then his helper has to be gone too, else it has to be there.
            r["line"] = "after the load: helpers of the idle Sim " + left + ", of the watcher " + his + " (orders " + orders + "); verdict: " + (left == 0 && (orders > 0 || his == 0) ? "HEALED" : "NOT HEALED");
            return r;
        }
    }
}
