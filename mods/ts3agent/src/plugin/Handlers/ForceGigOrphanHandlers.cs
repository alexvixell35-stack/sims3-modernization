using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // giganorphan_force (repro giganorphan-force, docs/2063): PerformanceCareer.CreateGigFromSpec builds a Gig (its constructor
    // sets the timeout alarm) and drops it when the booking fails, without its Cleanup; at the gig's end Gig.OnJobTimeout sends
    // kOccupationJobMissed for a gig no career holds.
    //   {op: "setup"}   picks an NPC Sim in the world with a PerformanceCareer (Singer, Magician, Acrobat); if none has one,
    //                   gives one jobless adult NPC the SingerCareer with EA's AcquireOccupation (undone by "undo"). Builds the
    //                   gig CreateGigFromSpec drops: a Gig made without its constructor (so no real alarm is left behind), its
    //                   Specification naming that career, start now, 3 hours; no career job list holds it. Remembers the counters.
    //   {op: "trigger"} EA's Gig.OnJobTimeout on that gig (the alarm callback, through the hook), with a kOccupationJobMissed listener.
    //   {op: "read"}    line "giganorphan force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the trigger's counter deltas.
    //                   BROKEN = the dropped gig sent a missed-job event (would counter up); FIXED = no event, EA's Cleanup only.
    //   {op: "undo"}    leaves the SingerCareer setup gave.
    public static partial class Handlers
    {
        static void RegisterForceGigOrphan() { Dispatcher.Register("giganorphan_force", ForceGigOrphan); }

        delegate void GoVoidFn();  // EA's protected Gig.OnJobTimeout called like the game calls it, so the swapped hook runs
        static SimDescription sGoSd;
        static bool sGoAdded;
        static Gig sGoGig;
        static int[] sGoBase, sGoAfter;
        static int sGoMissed;
        const int kGoWould = 24480, kGoFixed = 24481, kGoFixedHh = 24482, kGoErr = 24483;

        static int[] GoCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kGoErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static ListenerAction OnGoMissed(Event e)
        {
            OccupationJobEvent oe = e as OccupationJobEvent;
            if (oe != null && sGoGig != null && object.ReferenceEquals(oe.Job, sGoGig)) sGoMissed++;
            return ListenerAction.Keep;
        }

        static object ForceGigOrphan(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                SimDescription pick = null, spare = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.SimDescription == null) continue;
                    SimDescription sd = s.SimDescription;
                    if (sd.Household != null && sd.Household == Household.ActiveHousehold) continue;
                    if (sd.Occupation is PerformanceCareer) { pick = sd; break; }
                    if (spare == null && sd.Occupation == null && sd.IsHuman && sd.YoungAdultOrAbove) spare = sd;
                }
                if (pick == null && spare == null) throw new McpException("giganorphan_force: no NPC Sim in the world has a performance career or could take one");
                if (pick == null && sGoSd == spare && sGoAdded && spare.Occupation is PerformanceCareer) pick = spare; // second arm reuses it
                else if (pick == null)
                {
                    AcquireOccupationParameters p = new AcquireOccupationParameters(OccupationNames.SingerCareer, false, true);
                    p.CharacterImportRequest = false;
                    if (!spare.CreatedSim.AcquireOccupation(p) || !(spare.Occupation is PerformanceCareer))
                        throw new McpException("giganorphan_force: the game refused the SingerCareer for " + spare.FullName);
                    pick = spare; sGoAdded = true;
                }
                PerformanceCareer pc = (PerformanceCareer)pick.Occupation;
                JobCreationSpec spec = new JobCreationSpec(pc, JobId.Invalid);
                spec.mStartTime = Sims3.Gameplay.Utilities.SimClock.CurrentTime();
                spec.mHoursAvailable = 3;
                spec.mLot = pick.CreatedSim != null ? pick.CreatedSim.LotCurrent : null;
                Gig g = (Gig)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(Gig));
                FieldInfo fs = typeof(Job).GetField("Specification", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (fs == null) throw new McpException("giganorphan_force: Job.Specification not found");
                fs.SetValue(g, spec);
                if (pc.Jobs != null) foreach (Job j in pc.Jobs) if (object.ReferenceEquals(j, g)) throw new McpException("giganorphan_force: the gig is in its career's job list");
                sGoSd = pick; sGoGig = g; sGoMissed = 0;
                sGoBase = (int[])GoCounters().Clone();
                sGoAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = pick.FullName; r["career"] = pc.Guid.ToString(); r["career_added"] = sGoAdded;
                return r;
            }
            if (op == "undo")
            {
                bool had = sGoAdded;
                if (sGoAdded && sGoSd != null && sGoSd.Occupation is PerformanceCareer) sGoSd.Occupation.LeaveJob(Career.LeaveJobReason.kQuit);
                sGoAdded = false;
                Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u;
            }
            if (sGoGig == null || sGoBase == null) throw new McpException("giganorphan_force: run op setup first");
            if (op == "trigger")
            {
                MethodInfo mi = typeof(Gig).GetMethod("OnJobTimeout", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
                if (mi == null) throw new McpException("giganorphan_force: Gig.OnJobTimeout not found");
                EventListener l = EventTracker.AddListener(EventTypeId.kOccupationJobMissed, OnGoMissed);
                sGoMissed = 0;
                sGoBase = (int[])GoCounters().Clone();
                GoVoidFn timeout = (GoVoidFn)Delegate.CreateDelegate(typeof(GoVoidFn), sGoGig, mi);  // bind-ok: protected override declared on Gig, the target's exact class; MethodInfo.Invoke on the swapped body throws TargetException
                try { timeout(); }
                finally { EventTracker.RemoveListener(l); }
                sGoAfter = (int[])GoCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["missed_events"] = sGoMissed;
                return t;
            }
            if (op != "read") throw new McpException("giganorphan_force: op setup|trigger|read|undo");
            if (sGoAfter == null) throw new McpException("giganorphan_force: run op trigger before read");
            int[] c = sGoAfter;
            int would = c[kGoWould] - sGoBase[kGoWould], fix = c[kGoFixed] - sGoBase[kGoFixed] + c[kGoFixedHh] - sGoBase[kGoFixedHh], err = c[kGoErr] - sGoBase[kGoErr];
            bool? on = ModOn("giganorphan");
            string verdict = err > 0 ? "NOBUG" : sGoMissed > 0 && would > 0 && fix == 0 ? "BROKEN" : sGoMissed == 0 && fix > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "giganorphan force (switch " + (on == true ? "on" : "off") + "): " + sGoSd.FullName + " (" + sGoSd.Occupation
                + (sGoAdded ? ", career added" : "") + "), dropped gig timed out: missed-job events " + sGoMissed + ", orphan seen and EA's body kept "
                + would + ", cleanup only " + fix + ", errors " + err + "; verdict: " + verdict;
            res["would_24480"] = would; res["fixed_24481_24482"] = fix; res["errors_24483"] = err; res["missed_events"] = sGoMissed;
            return res;
        }
    }
}
