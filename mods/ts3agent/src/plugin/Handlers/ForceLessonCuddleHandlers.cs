using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;
using System.Collections.Generic;
using System.Reflection;
using System;
using ChildSleep = Sims3.Gameplay.ActorSystems.Children.Sleep;

namespace Ts3Agent
{
    // Forced repros for docs/12357: op run prints "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG", op undo clears up.
    // "setup:" errors say nothing about the fix, "control failed" ends the run. Never save afterwards.
    public static partial class Handlers
    {
        static void RegisterForceLessonCuddle()
        {
            Dispatcher.Register("cuddletimestuck_force", LcdfCuddle);
            Dispatcher.Register("daycarestormhome_force", LcdfStorm);
        }

        const BindingFlags kLcdfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate void LcdfBack();
        static readonly List<LcdfBack> sLcdfBack = new List<LcdfBack>();

        static Dictionary<string, object> LcdfUndo()
        {
            Dictionary<string, object> r = Util.Obj();
            r["undone"] = sLcdfBack.Count;
            for (int i = sLcdfBack.Count - 1; i >= 0; i--)
                try { sLcdfBack[i](); }
                catch (Exception e) { sAsyncLog.Add("lessoncuddle undo: " + e.Message); }
            sLcdfBack.Clear();
            return r;
        }

        static void LcdfClear(Sim s)
        {
            foreach (InteractionInstance i in new List<InteractionInstance>(s.InteractionQueue.InteractionList)) i.InteractionObjectPair.ClearCallbacks();
            s.InteractionQueue.CancelAllInteractions();
        }

        static List<Sim> LcdfPick(int n)
        {
            List<Sim> r = new List<Sim>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (r.Count == n) break;
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || s.IsSleeping || s.LotHome == null || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.IsGhost
                    || s.Service != null || s.SimDescription.AssignedRole != null || s.BuffManager.HasElement(BuffNames.CuddleTime) || r.Exists(delegate (Sim x) { return x.Household == s.Household; })) continue;
                r.Add(s);
            }
            if (r.Count < n) throw new McpException("setup: not enough grown-up residents awake");
            foreach (Sim s in r)
            {
                Sim me = s;
                LcdfClear(me);
                me.Autonomy.IncrementAutonomyDisabled();
                sLcdfBack.Add(delegate { if (!me.HasBeenDestroyed) { LcdfClear(me); me.Autonomy.DecrementAutonomyDisabled(); } });
            }
            return r;
        }

        static int LcdfCount(int slot) { return (int)((int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters"))[slot]; }

        static object LcdfVerdict(string sw, int slot, int would, int fixedN, bool bug, bool good, string what)
        {
            would = LcdfCount(slot) - would; fixedN = LcdfCount(slot + 1) - fixedN;
            string verdict = bug && !good && would > 0 && fixedN == 0 ? "BROKEN" : good && !bug && fixedN > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + what + "; controls ok; would " + would + ", fixed " + fixedN + "; verdict: " + verdict;
            return r;
        }

        static void LcdfControl(string what, bool ok, int slot, int would, int fixedN)
        {
            if (!ok || LcdfCount(slot) != would || LcdfCount(slot + 1) != fixedN) throw new McpException("control failed: " + what);
        }

        static bool LcdfStopped(Sim s, BuffNames b)
        {
            BuffInstance i = s.BuffManager.GetElement(b);
            if (i == null) throw new McpException("setup: the moodlet " + b + " is not there");
            return i.mTimeoutPaused;
        }

        // The end a reset gives a sleep: only Cleanup of the order runs. Called directly, for each kind of sleep that can be made here.
        static object LcdfCuddle(Args a)
        {
            RequireLive();
            Dictionary<string, object> undone = LcdfUndo();
            if (a.Str("op", "run") == "undo") return undone;
            const int slot = 118201;
            Sim s = LcdfPick(1)[0];
            sLcdfBack.Add(delegate { if (!s.HasBeenDestroyed) { s.SetIsSleeping(false); s.BuffManager.RemoveElement(BuffNames.CuddleTime); s.BuffManager.RemoveElement(BuffNames.NoMonsters); } });
            InteractionPriority p = new InteractionPriority(InteractionPriorityLevel.UserDirected);
            List<InteractionInstance> orders = new List<InteractionInstance>();
            orders.Add(ChildSleep.Singleton.CreateInstance(s, s, p, false, true));
            foreach (Bed b in Sims3.Gameplay.Queries.GetObjects<Bed>())
                if (!(b is BedDreamPod)) { orders.Add(BedSleep.Singleton.CreateInstance(b, s, p, false, true)); break; }
            foreach (BedDreamPod b in Sims3.Gameplay.Queries.GetObjects<BedDreamPod>()) { orders.Add(BedDreamPod.DreamPodSleep.Singleton.CreateInstance(b, s, p, false, true)); break; }
            int w = LcdfCount(slot), f = LcdfCount(slot + 1);
            s.BuffManager.AddElement(BuffNames.CuddleTime, Origin.FromStuffedAnimal);
            orders[0].Cleanup();
            LcdfControl("a sleep that ended normally: the clock runs, nothing to do", !LcdfStopped(s, BuffNames.CuddleTime), slot, w, f);
            s.BuffManager.AddElementPaused(BuffNames.NoMonsters, Origin.None);
            if (!LcdfStopped(s, BuffNames.NoMonsters)) throw new McpException("setup: the second moodlet was not stopped");
            int stuck = 0;
            foreach (InteractionInstance i in orders)
            {
                s.BuffManager.RemoveElement(BuffNames.CuddleTime);
                s.BuffManager.AddElementPaused(BuffNames.CuddleTime, Origin.FromStuffedAnimal);
                if (!LcdfStopped(s, BuffNames.CuddleTime)) throw new McpException("setup: the clock was not stopped");
                i.Cleanup();
                if (LcdfStopped(s, BuffNames.CuddleTime)) stuck++;
            }
            if (!LcdfStopped(s, BuffNames.NoMonsters)) throw new McpException("control failed: another stopped moodlet was started");
            // the pass after a load: a sleeper is left alone, a Sim awake is not
            s.BuffManager.RemoveElement(BuffNames.CuddleTime);
            s.BuffManager.AddElementPaused(BuffNames.CuddleTime, Origin.FromStuffedAnimal);
            int w2 = LcdfCount(slot), f2 = LcdfCount(slot + 1);
            s.SetIsSleeping(true);
            LcdfHeal();
            bool slept = LcdfStopped(s, BuffNames.CuddleTime);
            s.SetIsSleeping(false);
            if (!slept) throw new McpException("control failed: the clock of a sleeping Sim was started");
            LcdfHeal();
            bool load = LcdfStopped(s, BuffNames.CuddleTime);
            if (LcdfCount(slot) - w2 + LcdfCount(slot + 1) - f2 == 0) throw new McpException("control failed: the pass after a load did not see the Sim awake");
            return LcdfVerdict("cuddletimestuck", slot, w, f, stuck == orders.Count && load, stuck == 0 && !load,
                "clock still stopped after " + stuck + " of " + orders.Count + " broken-off sleeps, after a load " + (load ? "still stopped" : "running"));
        }

        static void LcdfHeal()
        {
            foreach (Assembly m in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = m.GetType("Ts3Fixes.Fixes", false);
                if (t == null) continue;
                t.GetMethod("LessonCuddleCheck").Invoke(null, new object[] { "heal" });
                return;
            }
            throw new McpException("setup: ts3fixes not found");
        }

        static object LcdfNew(Daycare job, Sim adult, Sim child)
        {
            Type t = typeof(DaycareToddlerDropoffSituation);
            DaycareToddlerDropoffSituation d = (DaycareToddlerDropoffSituation)Activator.CreateInstance(t, kLcdfAll, null, new object[] { job, child.SimDescription }, null);
            typeof(DaycareToddlerTransportSituation).GetField("mAdultSimDescId", kLcdfAll).SetValue(d, adult.SimDescription.SimDescriptionId);
            sLcdfBack.Add(delegate { LcdfClear(adult); if (!d.SituationExited) d.Exit(); });
            return d;
        }

        // A day care of a clone of EA's career, a grown-up resident as the parent. Another resident stands in for the toddler, so nobody is carried.
        static object LcdfStorm(Args a)
        {
            RequireLive();
            Dictionary<string, object> undone = LcdfUndo();
            if (a.Str("op", "run") == "undo") return undone;
            const int slot = 118204;
            Daycare job = CareerManager.GetStaticOccupation(OccupationNames.Daycare) as Daycare;
            if (job == null) throw new McpException("setup: no day care career (Generations is not installed)");
            List<Sim> p = LcdfPick(3);
            job = (Daycare)job.Clone();
            job.OwnerDescription = p[0].SimDescription;
            typeof(Daycare).GetField("mDaycareChildManagers", kLcdfAll).SetValue(job, new Dictionary<ulong, DaycareChildManager>());
            FieldInfo missed = typeof(Daycare).GetField("mMissedAppointmentsRecordsHistory", kLcdfAll);
            object history = Activator.CreateInstance(missed.FieldType);
            ((System.Collections.IList)history).Add(0);
            missed.SetValue(job, history);
            sLcdfBack.Add(delegate { p[0].BuffManager.RemoveElement(BuffNames.MissingAppointment); });
            int w = LcdfCount(slot), f = LcdfCount(slot + 1);
            DaycareToddlerDropoffSituation c = (DaycareToddlerDropoffSituation)LcdfNew(job, p[1], p[2]);
            typeof(DaycareToddlerDropoffSituation).GetMethod("OnPutDownChildSucceeded", kLcdfAll).Invoke(c, new object[] { p[1], 0f });
            LcdfControl("a normal drop-off ends with EA's way home", c.Child is DaycareToddlerTransportSituation.MakeAdultSimGoHome, slot, w, f);
            LcdfClear(p[1]);
            c.Exit();
            DaycareToddlerDropoffSituation d = (DaycareToddlerDropoffSituation)LcdfNew(job, p[1], p[2]);
            d.SetState(new DaycareToddlerDropoffSituation.RouteIn(d));
            LcdfClear(p[1]);
            d.OnStormOff();
            bool home = d.Child is DaycareToddlerTransportSituation.MakeAdultSimGoHome, visit = d.Child is DaycareToddlerDropoffSituation.RouteIn;
            int orders = 0;  // what he did before the test is called off but stays in the queue until his own task ends it
            foreach (InteractionInstance i in p[1].InteractionQueue.InteractionList) if (!i.Cancelled) orders++;
            int noted = (int)((System.Collections.IList)history)[0];
            if (noted != 1) throw new McpException("control failed: missed appointments " + noted + ", expected 1");
            return LcdfVerdict("daycarestormhome", slot, w, f, visit, home && orders == 1, "after storming off the step is " + (d.Child == null ? "none" : d.Child.GetType().Name) + ", orders not called off " + orders);
        }
    }
}
