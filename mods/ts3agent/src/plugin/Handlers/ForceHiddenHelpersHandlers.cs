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
                default: return HdnfWormRun();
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
            if (c == null || c.Length <= 117756) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void HdnfMark() { sHdnfBase = (int[])HdnfCounters().Clone(); }

        static int HdnfMoved(int which)
        {
            string sw = sHdnfSwitch;
            int slot = (sw == "plannerwatchjig" ? 117751 : 117754) + which;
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

        // What EA's test says to an order the queue refused.
        static string HdnfWhy(InteractionInstance i)
        {
            GreyedOutTooltipCallback tip = null;
            InteractionInstanceParameters q = i.GetInteractionParameters();
            InteractionTestResult why = i.InteractionDefinition.Test(ref q, ref tip);
            return " (EA's test: " + why + (tip == null ? "" : ", " + tip()) + ")";
        }

        static InteractionInstance HdnfOrder(InteractionDefinition def, GameObject target, Sim s)
        {
            InteractionInstance i = def.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (i == null || !s.InteractionQueue.Add(i)) throw new McpException("setup: the queue refused EA's order" + (i == null ? "" : HdnfWhy(i)));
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

        // The helpers made since "had" that fit: only the run's own ones, whatever other Sims in the world do meanwhile.
        delegate bool HdnfFits(SocialJigOnePerson j);
        static List<SocialJigOnePerson> HdnfNew(List<SocialJigOnePerson> had, HdnfFits fits)
        {
            List<SocialJigOnePerson> found = new List<SocialJigOnePerson>();
            foreach (SocialJigOnePerson j in Sims3.Gameplay.Queries.GetObjects<SocialJigOnePerson>())
                if (j != null && !j.HasBeenDestroyed && !had.Contains(j) && fits(j)) found.Add(j);
            return found;
        }

        static List<SocialJigOnePerson> HdnfAll() { return new List<SocialJigOnePerson>(Sims3.Gameplay.Queries.GetObjects<SocialJigOnePerson>()); }

        // A helper in the hands of somebody else, for the controls: registered with the Sim; hidden as EA's PlaceJig does it, or not.
        static SocialJigOnePerson HdnfForeign(Sim s, bool hidden)
        {
            SocialJigOnePerson j = SocialJigOnePerson.CreateOutOfWorld();
            sHdnfBack.Add(delegate { HdnfDestroy(j); });
            j.RegisterParticipants(s, null);
            j.SetPosition(s.Position);
            j.AddToWorld();
            j.SetHiddenFlags(hidden ? HiddenFlags.Model | HiddenFlags.Footprint : HiddenFlags.Footprint);  // no footprint: it must not be in the Sim's way
            return j;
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

        // The first distance that has a free place; the numbers are ours.
        static void HdnfStandNear(Sim s, GameObject by)
        {
            foreach (float dist in new float[] { 9f, 6f, 4f })
                try { HdnfStand(s, by, dist); return; }
                catch (McpException) { if (dist == 4f) throw; }
        }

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
            TstgPlace(presenter, presenter.LotHome);  // in the open: beside a Sim in a small room there is no place for the planner and a watcher
            AcademicBusinessPlanner p = HdnfPlanner(presenter, presenter);
            HdnfStandNear(s, p);
            yield return "the presentation is set up";
            if (HdnfCount(s) != 0) throw new McpException("setup: the watcher has a helper object already");
            if (!HdnfHeal().EndsWith(": 0")) throw new McpException("setup: old leftovers in this save");
            // Controls that must outlive the whole run: the second place of a social (another helper owns it) of a Sim with nothing to do,
            // and a helper of the watcher himself that some other user made (a dance floor's stays visible).
            SocialJigOnePerson owner = HdnfForeign(presenter, false), second = HdnfForeign(presenter, true), dance = HdnfForeign(s, false);
            typeof(SocialJigOnePerson).GetField("mSimBJig", kHdnfAll).SetValue(owner, second);
            HdnfMark();
            InteractionInstance watch = HdnfWatch(p, s);
            foreach (string w in HdnfUntil("he walks to his place", 60f, delegate { return HdnfCount(s) > 1 && !s.IsRouting || !HdnfQueued(s, watch); })) yield return w;
            foreach (string w in HdnfRest("he watches", 5)) yield return w;
            if (!HdnfQueued(s, watch) || HdnfCount(s) != 2) throw new McpException("setup: he does not watch, helpers " + (HdnfCount(s) - 1));
            HdnfHeal();
            foreach (string w in HdnfRest("the look after a load, while he watches", 2)) yield return w;
            HdnfControl("the helper of a Sim who still watches stays", HdnfCount(s) == 2);
            if (presenter.InteractionQueue.Count != 0) throw new McpException("setup: the Sim of the control got an order meanwhile");
            HdnfControl("the second place of a social stays", !second.HasBeenDestroyed && !owner.HasBeenDestroyed);
            p.RemoveFromUseList(presenter);  // the presentation is over
            foreach (string w in HdnfUntil("he stops watching", 60f, delegate { return s.InteractionQueue.Count == 0; })) yield return w;
            foreach (string w in HdnfRest("the end of the order", 2)) yield return w;
            HdnfTake();
            if (dance.HasBeenDestroyed || second.HasBeenDestroyed || owner.HasBeenDestroyed) throw new McpException("control failed: a helper of somebody else went with the order");
            int left = HdnfCount(s) - 1;
            sHdnfBug = left == 1; sHdnfGood = left == 0;
            sHdnfWhat = "helper objects of the watcher left after the presentation " + left + ", others' in use kept 3";
        }

        // ---- wormholejig

        static Sim sHdnfJumper;
        const BuffNames kHdnfJumpMood = (BuffNames)5462585249724625664UL;  // EA's order asks for this moodlet of the stasis chamber, by number

        // Stands in for EA's window with the map (ChooseLocation), for the test's Sim only: he jumps to where he stands.
        public class HdnfChooseHook
        {
            public bool Hook(out Vector3 pos, out Vector3 forward)
            {
                Sim s = ((InteractionInstance)(object)this).InstanceActor as Sim;
                if (s == null || !object.ReferenceEquals(s, sHdnfJumper)) return Orig(out pos, out forward);
                pos = s.Position; forward = s.ForwardVector;
                sHdnfJumpFrom = pos;
                sHdnfHad = HdnfAll();  // EA makes the jump's helper right after this call
                return true;
            }
            public bool Orig(out Vector3 pos, out Vector3 forward) { pos = forward = Vector3.Zero; return false; }
        }

        static bool sHdnfChooseIn;
        static Vector3 sHdnfJumpFrom;
        static List<SocialJigOnePerson> sHdnfHad;  // null until EA's jump has asked where to

        // SIMULATED: the chamber's moodlet is in the data of the Store set only; without them EA's AddElement gives nothing. EA's jump asks only whether
        // he has one of this number, so a plain moodlet lies under that number for the test. Taken out by hand: it was never given by EA's step.
        static void HdnfLendMood(Sim s, BuffNames as0)
        {
            BuffInstance plain;
            if (!BuffManager.BuffDictionary.TryGetValue((ulong)BuffNames.Comfy, out plain)) throw new McpException("setup: no plain moodlet");
            Type t = typeof(BuffManager);
            FieldInfo f = null;
            for (; t != null && f == null; t = t.BaseType) f = t.GetField("mValues", kHdnfAll | BindingFlags.DeclaredOnly);
            Dictionary<ulong, BuffInstance> has = f == null ? null : f.GetValue(s.BuffManager) as Dictionary<ulong, BuffInstance>;
            if (has == null) throw new McpException("setup: the Sim's moodlets cannot be read");
            BuffInstance lent = plain.Clone();
            lent.mTimeoutPaused = true;
            has[(ulong)as0] = lent;
            sHdnfBack.Add(delegate { has.Remove((ulong)as0); });
        }

        static IEnumerable<string> HdnfWormRun()
        {
            if (!sHdnfChooseIn)
            {
                MethodInfo patch = HdnfFixes().GetMethod("Patch", kHdnfAll, null, new Type[] { typeof(Type), typeof(string), typeof(Type[]), typeof(Type), typeof(string), typeof(string) }, null);
                if (patch == null) throw new McpException("setup: Fixes.Patch not found");
                patch.Invoke(null, new object[] { typeof(StasisChamber.WormholeSelf), "ChooseLocation", new Type[] { typeof(Vector3).MakeByRefType(), typeof(Vector3).MakeByRefType() }, typeof(HdnfChooseHook), "Hook", "Orig" });
                sHdnfChooseIn = true;
            }
            Sim s = HdnfPick(delegate (Sim x) { return !x.BuffManager.HasElement(kHdnfJumpMood); });
            HdnfSweepLater();
            s.BuffManager.AddElement(kHdnfJumpMood, Origin.None);
            sHdnfBack.Add(delegate { if (!s.HasBeenDestroyed) s.BuffManager.RemoveElement(kHdnfJumpMood); });
            if (!s.BuffManager.HasElement(kHdnfJumpMood)) HdnfLendMood(s, kHdnfJumpMood);
            if (!s.BuffManager.HasElement(kHdnfJumpMood)) throw new McpException("setup: the Sim has no moodlet for the jump");
            sHdnfJumper = s;
            sHdnfBack.Add(delegate { sHdnfJumper = null; });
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
            // Two helpers of the jumping Sim that other users made: one as EA's PlaceJig leaves it, one the second place of a social.
            SocialJigOnePerson hidden = HdnfForeign(s, true), owner = HdnfForeign(s, true), second = HdnfForeign(s, false);
            typeof(SocialJigOnePerson).GetField("mSimBJig", kHdnfAll).SetValue(owner, second);
            // EA's helper names nobody (switch off) or him (on) and is put beside him in the same step as ChooseLocation returns. Other Sims' orders make
            // such helpers too, so only the nearest new one of the first look counts.
            HdnfFits fits = delegate (SocialJigOnePerson j)
            {
                object a = HdnfGet(j, typeof(SocialJig), "SimA");
                return a == null || object.ReferenceEquals(a, s);
            };
            SocialJigOnePerson own = null;
            sHdnfHad = null;
            InteractionInstance jump = HdnfOrder((InteractionDefinition)StasisChamber.WormholeSelf.Singleton, s, s);
            foreach (string w in HdnfUntil("the jump", 90f, delegate
            {
                if (own == null && sHdnfHad != null)
                    foreach (SocialJigOnePerson j in HdnfNew(sHdnfHad, fits))
                        if (own == null || (j.Position - sHdnfJumpFrom).Length() < (own.Position - sHdnfJumpFrom).Length()) own = j;
                return !HdnfQueued(s, jump);
            })) yield return w;
            foreach (string w in HdnfRest("the end of the order", 2)) yield return w;
            HdnfTake();
            if (hidden.HasBeenDestroyed || owner.HasBeenDestroyed || second.HasBeenDestroyed) throw new McpException("control failed: a helper of somebody else went with the order");
            if (own == null) throw new McpException("setup: the jump's helper was not seen (EA's jump asked where to: " + (sHdnfHad != null) + ")");
            bool left = !own.HasBeenDestroyed;
            sHdnfBug = left; sHdnfGood = !left;
            sHdnfWhat = "helper object of the jump left after it: " + (left ? "yes" : "no") + ", others' in use kept 3";
        }

        // ---- a real save and load: an old leftover of an idle Sim and a watcher in the middle of a presentation

        static ulong sHdnfIdle, sHdnfBusy;
        static AcademicBusinessPlanner sHdnfSavedPlanner;
        static int sHdnfSavedTries;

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
                sHdnfSavedPlanner = p; sHdnfSavedTries = 0;  // the order comes with op ready, as in the forced repro: here he still ends his old one, and EA's object lists lack the planner
                SocialJigOnePerson j = SocialJigOnePerson.CreateOutOfWorld();  // as EA's RouteToEmptyZoneNearObject leaves it
                j.RegisterParticipants(idle, null);
                j.SetPosition(idle.Position);
                j.AddToWorld();
                j.SetHiddenFlags(HiddenFlags.Model);
                sHdnfIdle = idle.SimDescription.SimDescriptionId; sHdnfBusy = busy.SimDescription.SimDescriptionId;
                r["line"] = "before the save: a leftover and a watcher are set";
                return r;
            }
            if (a.Str("op", "") == "ready")
            {
                Sim sits = HdnfById(sHdnfIdle), goes = HdnfById(sHdnfBusy);
                int old = HdnfCount(sits), his0 = HdnfCount(goes);
                r["done"] = old == 1 && his0 == 1;
                r["state"] = "helpers of the idle Sim " + old + ", of the watcher " + his0 + ", his orders " + goes.InteractionQueue.Count + ", asked " + sHdnfSavedTries + " times, exit reason " + goes.ExitReason;
                if (his0 == 0 && goes.InteractionQueue.Count == 0 && goes.CurrentInteraction == null)
                {
                    if (sHdnfSavedTries >= 3)  // three times: our own number. The leftover alone decides then, the helper in use is not shown
                    {
                        if (old != 1) throw new McpException("setup: the leftover is not there: " + r["state"]);
                        r["done"] = true; r["state"] = "no watcher this time, only the leftover: " + r["state"];
                        return r;
                    }
                    sHdnfSavedTries++;
                    HdnfWatch(sHdnfSavedPlanner, goes);
                }
                return r;
            }
            if (a.Str("op", "") != "loaded") throw new McpException("hiddenhelpers_saved: op setup|ready|loaded");
            Sim was = HdnfById(sHdnfIdle), watcher = HdnfById(sHdnfBusy);
            int left = HdnfCount(was), his = HdnfCount(watcher), orders = watcher.InteractionQueue.Count;
            bool watches = false;
            foreach (InteractionInstance i in watcher.InteractionQueue.InteractionList) if (i.GetType().Name == "WatchPresentation") watches = true;
            // Still watching: his helper has to be there. The load may end his order: with nothing else to do it has to be gone. Busy with
            // another order it may stay (by design), which proves nothing.
            string verdict = left != 0 || (watches ? his != 1 : orders == 0 && his != 0) ? "NOT HEALED" : !watches && orders > 0 ? "UNCLEAR" : "HEALED";
            r["line"] = "after the load: helpers of the idle Sim " + left + ", of the watcher " + his + " (watches " + watches + ", orders " + orders + (sHdnfSavedTries >= 3 && his == 0 ? ", perhaps no watcher from the start" : "") + "); verdict: " + verdict;
            r["done"] = verdict == "HEALED";
            return r;
        }
    }
}
