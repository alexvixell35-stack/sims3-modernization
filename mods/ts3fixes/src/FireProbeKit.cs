using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Test aids shared by the firefighter probes (FireRescueCountCheck / FireLeadsCheck probe, docs/2001). Probe code only:
    // nothing here runs unless a probe is asked for.
    //
    // First in-game run (2026-12-12) failed before any verdict:
    // - AcquireOccupation was called with the UI on and no forced change. A selectable Sim with a job gets EA's Yes/No
    //   "leave your old career?" dialog (CareerManager.AcquireOccupation), which a background task cannot answer (one arm:
    //   no firefighter; the other: a NullReferenceException out of the hire path).
    // - The job's SetupTasks ran on a OneShotFunctionTask. EA runs it from the firefighter's own interaction
    //   (GoToOccupationJobLocation.Run), and its setup plans routes from that Sim (FindPossiblePositions,
    //   FindIsolatedFirePosition). From a plain task every lot set up with no task ("setup False").
    // Now: the hire forces the change with no UI; the probe body runs inside a probe interaction on the active Sim (that
    // Sim's own task, as in EA's flow); lots whose household is at home come first (FindSimToTrap's first branch); each
    // lot's failure says why (static tasks, spots, trapped Sims, or the exception and where it was thrown); and a probe that
    // cannot set up answers NOT-REPRODUCED instead of throwing.
    public static partial class Fixes
    {
        static readonly PropertyInfo sFlStaticTasks = typeof(Job).GetProperty("StaticTasks", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        static readonly FieldInfo sFlRubbleSims = typeof(FireFightingJob).GetField("mRubbleTrappedSims", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        // An exception with its first frames, for a probe line.
        static string FlExc(Exception e)
        {
            string st = e.StackTrace ?? "";
            string[] lines = st.Split('\n');
            string where = "";
            for (int i = 0; i < lines.Length && i < 3; i++) where += (i > 0 ? " < " : "") + lines[i].Trim();
            return e.GetType().Name + " " + e.Message + (where.Length > 0 ? " at " + where : "");
        }

        // Runs body on the active Sim's own task (a probe interaction pushed to the front of its queue); without an active
        // Sim, or when the push is refused, on a plain task. Returns where it went.
        static string FlStart(Function body)
        {
            Sim actor = Sim.ActiveActor;
            if (actor != null && actor.InteractionQueue != null)
            {
                try
                {
                    FlProbeRun ia = FlProbeRun.Singleton.CreateInstance(actor, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as FlProbeRun;
                    if (ia != null)
                    {
                        ia.Body = body;
                        actor.InteractionQueue.CancelAllInteractions();
                        if (actor.InteractionQueue.Add(ia)) return "(on " + actor.FullName + "'s own task)";
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { }
            }
            Simulator.AddObject(new OneShotFunctionTask(body));
            return "(on a plain task)";
        }

        [DoesntRequireTuning]
        public class FlProbeRun : Interaction<Sim, Sim>
        {
            public Function Body;
            public static readonly InteractionDefinition Singleton = new Definition();

            [DoesntRequireTuning]
            public sealed class Definition : InteractionDefinition<Sim, Sim, FlProbeRun>
            {
                protected override string GetInteractionName(Sim a, Sim target, InteractionObjectPair iop) { return "Firefighter probe"; }
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return a == target && !isAutonomous; }
            }

            protected override bool Run()
            {
                if (Body != null) Body();
                return true;
            }
        }

        // The active Sim as a firefighter: EA's hire with the change forced and no UI (no Yes/No dialog a task cannot answer).
        static ActiveFireFighter FlFirefighter(Sim actor, out string err)
        {
            err = null;
            SimDescription sd = actor.SimDescription;
            ActiveFireFighter occ = sd.Occupation as ActiveFireFighter;
            if (occ != null) return occ;
            string thrown = "";
            try
            {
                AcquireOccupationParameters p = new AcquireOccupationParameters(OccupationNames.Firefighter, false, false);
                p.ForceAutomaticChange = true;
                sd.AcquireOccupation(p);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { thrown = " (hire threw " + FlExc(e) + ")"; }
            occ = sd.Occupation as ActiveFireFighter;
            if (occ == null) err = "could not make " + actor.FullName + " a firefighter: occupation now " + (sd.Occupation == null ? "none" : sd.Occupation.GetType().Name) + thrown;
            return occ;
        }

        // Why a job set up without what the probe needs.
        static string FlWhy(FireFightingJob job)
        {
            string tasks = "";
            try
            {
                TaskCreationStaticData[] st = sFlStaticTasks == null ? null : sFlStaticTasks.GetValue(job, null) as TaskCreationStaticData[];
                if (st == null) tasks = "none";
                else foreach (TaskCreationStaticData t in st) tasks += (tasks.Length > 0 ? " " : "") + t.Id + " " + t.LowerBound + "-" + t.UpperBound;
            }
            catch (Exception) { tasks = "?"; }
            Dictionary<Vector3, Vector3> spots = sFtcPositions.GetValue(job) as Dictionary<Vector3, Vector3>;
            List<Sim> trapped = sFtcTrapped.GetValue(job) as List<Sim>;
            List<Sim> rubble = sFlRubbleSims == null ? null : sFlRubbleSims.GetValue(job) as List<Sim>;
            List<TaskId> pend = job.PendingTasks;
            return "tasks [" + tasks + "], spots left " + (spots == null ? -1 : spots.Count) + ", trapped " + (trapped == null ? 0 : trapped.Count)
                + ", rubble " + (rubble == null ? 0 : rubble.Count) + ", pending " + (pend == null ? 0 : pend.Count);
        }

        static int FlAtHome(Lot l)
        {
            int n = 0;
            foreach (Sim s in l.Household.Sims) if (s != null && s.IsAtHome && !s.IsAtWork && s.SimDescription != null && !s.SimDescription.ToddlerOrBelow) n++;
            return n;
        }

        // Creates a job of this id on an occupied residential lot (not the active household's, no job yet; lots with household
        // Sims at home first) and runs EA's FireFightingJob.SetupTasks. A lot whose setup fails or lacks what want asks for is
        // left (LeaveJob) and the next one tried, at most 8. before runs just ahead of SetupTasks (null: nothing). Null with err
        // set (each lot's reason) when no lot gave one. Run it on the active Sim's own task (FlStart).
        static FireFightingJob FlMakeJob(JobId id, Predicate<FireFightingJob> want, Action<Lot> before, out Lot lot, out string err)
        {
            lot = null;
            Sim actor = Sim.ActiveActor;
            if (actor == null) { err = "no active Sim"; return null; }
            ActiveFireFighter occ = FlFirefighter(actor, out err);
            if (occ == null) return null;
            List<Lot> lots = new List<Lot>();
            foreach (object lo in LotManager.AllLots)
            {
                Lot l = lo as Lot;
                if (l == null || l.IsWorldLot || !l.IsResidentialLot || l.Household == null || l.Household.IsActive || l == actor.LotHome
                    || l.HasVirtualResidentialSlots || l.Household.Sims.Count == 0) continue;
                lots.Add(l);
            }
            lots.Sort(delegate(Lot x, Lot y) { return FlAtHome(y).CompareTo(FlAtHome(x)); });
            string tried = "";
            int n = 0;
            foreach (Lot l in lots)
            {
                if (n >= 8) break;
                JobCreationSpec spec;
                if (!occ.TryCreateJobCreationSpec(id, l, out spec)) continue;
                spec.mStartTime = Sims3.Gameplay.Utilities.SimClock.CurrentTime();
                Job j;
                if (!occ.TryCreateJobForCustomer(spec, occ.GetCurrentLevelStaticData(), out j)) continue;
                FireFightingJob job = j as FireFightingJob;
                if (job == null) continue;
                n++;
                if (ActiveFireFighter.sActiveJob == null) ActiveFireFighter.sActiveJob = job;
                bool set = false, ok = false;
                string why;
                try
                {
                    if (before != null) before(l);
                    set = job.SetupTasks();
                    ok = set && (want == null || want(job));
                    why = FlWhy(job);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { why = "setup threw " + FlExc(e); }
                tried += l.Name + " (at home " + FlAtHome(l) + ", setup " + set + ", wanted " + ok + ": " + why + "); ";
                if (!ok)
                {
                    if (ActiveFireFighter.sActiveJob == job) ActiveFireFighter.sActiveJob = null;
                    try { job.LeaveJob(Career.LeaveJobReason.kDebug); } catch (ResetException) { throw; } catch (Exception) { }
                    continue;
                }
                lot = l;
                err = null;
                return job;
            }
            err = "no lot gave a " + id + " job (" + actor.FullName + " at " + (actor.LotCurrent == null ? "no lot" : actor.LotCurrent.Name) + ", in world " + actor.InWorld + "): " + tried;
            return null;
        }
    }
}
