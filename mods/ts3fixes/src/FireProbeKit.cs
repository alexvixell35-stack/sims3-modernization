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
        static readonly FieldInfo sFlStationLot = typeof(ActiveFireFighter).GetField("mLotId", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        static readonly FieldInfo sFlSetupState = typeof(FireFightingJob).GetField("mSetupState", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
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

        // Why a job set up without what the probe needs. spots left -1: mPossiblePlacementPositions was never assigned, i.e.
        // FindPossiblePositions (the first route the LargeFires / Earthquake setup plans) did not finish. state is EA's
        // mSetupState: FinishedSetupFailure with no exception here means a setup on another task already failed this job.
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
            object state = sFlSetupState == null ? null : sFlSetupState.GetValue(job);
            return "state " + (state == null ? "?" : state.ToString()) + ", tasks [" + tasks + "], spots left " + (spots == null ? -1 : spots.Count) + ", trapped " + (trapped == null ? 0 : trapped.Count)
                + ", rubble " + (rubble == null ? 0 : rubble.Count) + ", pending " + (pend == null ? 0 : pend.Count);
        }

        // The active Sim as a firefighter: EA's hire with the change forced and no UI (no Yes/No dialog a task cannot answer).
        // note says what the hire left to repair, or is empty.
        //
        // Second in-game run (2026-12-12): every setup threw a NullReferenceException in ActiveFireFighter.GetVehicle, reached
        // from the first route the setup plans (FindPossiblePositions -> Lot.GetRoutableIndoorPositions -> Sim.CreateRoute ->
        // SimRoutingComponent.SetRouteOptions -> Sim.GetOwnedAndUsableVehicle). With a job current and no fire engine at hand,
        // GetVehicle reads LotManager.GetLot(mLotId).CommercialLotSubType, and the lot was null: mLotId, the firefighter's
        // station, is set at the very end of ActiveFireFighter.SetAttributesForNewJob, after XpBasedCareer has already made
        // the career the Sim's occupation (AssignOccupation). A hire that throws on the way leaves a firefighter with station
        // lot 0, and the old probe swallowed that exception whenever the occupation had changed. Now the hire's exception is
        // always reported, and a firefighter whose station lot does not exist is moved to one with EA's TransferToLot (a fire
        // station, as SetAttributesForNewJob picks it, else the Sim's home lot, EA's choice in a world without a station).
        static ActiveFireFighter FlFirefighter(Sim actor, out string err, out string note)
        {
            err = null;
            note = "";
            SimDescription sd = actor.SimDescription;
            ActiveFireFighter occ = sd.Occupation as ActiveFireFighter;
            if (occ == null)
            {
                try
                {
                    AcquireOccupationParameters p = new AcquireOccupationParameters(OccupationNames.Firefighter, false, false);
                    p.ForceAutomaticChange = true;
                    sd.AcquireOccupation(p);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { note = "hire threw " + FlExc(e); }
                occ = sd.Occupation as ActiveFireFighter;
                if (occ == null)
                {
                    err = "could not make " + actor.FullName + " a firefighter: occupation now " + (sd.Occupation == null ? "none" : sd.Occupation.GetType().Name) + (note.Length > 0 ? " (" + note + ")" : "");
                    return null;
                }
            }
            if (sFlStationLot == null) return occ;
            ulong id = (ulong)sFlStationLot.GetValue(occ);
            if (LotManager.GetLot(id) != null) return occ;
            List<Lot> stations = LotManager.GetCommercialLots(CommercialLotSubType.kEP2_FireStation);
            Lot to = stations != null && stations.Count > 0 ? stations[0] : actor.LotHome;
            if (to == null) { err = "firefighter station lot " + id + " does not exist and there is no station or home lot to use" + (note.Length > 0 ? " (" + note + ")" : ""); return null; }
            try { occ.TransferToLot(to); }
            catch (ResetException) { throw; }
            catch (Exception e) { sFlStationLot.SetValue(occ, to.LotId); note += (note.Length > 0 ? "; " : "") + "TransferToLot threw " + FlExc(e) + ", station set directly"; }
            note += (note.Length > 0 ? "; " : "") + "station lot " + id + " did not exist, now " + to.Name;
            return occ;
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
            string hire;
            ActiveFireFighter occ = FlFirefighter(actor, out err, out hire);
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
                bool set = false, ok = false;
                string why;
                try
                {
                    // before may sleep: the job only becomes the current one (EA's sActiveJob) once nothing else can run
                    // ahead of SetupTasks.
                    if (before != null) before(l);
                    if (ActiveFireFighter.sActiveJob == null) ActiveFireFighter.sActiveJob = job;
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
            err = "no lot gave a " + id + " job (" + actor.FullName + " at " + (actor.LotCurrent == null ? "no lot" : actor.LotCurrent.Name) + ", in world " + actor.InWorld
                + (hire.Length > 0 ? ", " + hire : "") + "): " + tried;
            return null;
        }
    }
}
