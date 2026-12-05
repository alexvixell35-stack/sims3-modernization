using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;

namespace Ts3Agent
{
    // ff_emergency (debug step, docs/9xx firelag): forces one firefighter (Ambitions) emergency for the active Sim and
    // times EA's own setup steps on the sim thread, so the hitch before an emergency can be split into its parts.
    //   ff_emergency {"action":"join", "level":10}             make the Sim an ActiveFireFighter (if not) and promote to level
    //   ff_emergency {"action":"create", "job":"EpicScienceRescue"} [, "lot":id]
    //       EA's random-job picker (Occupation.InitializeBaseJobCreationSpec, day check off; or TryCreateJobCreationSpec with a
    //       lot), TryCreateJobForCustomer with the start time now (EA's spawn alarm then runs Job.MakeMapTagForRandomJobVisible
    //       on the next tick; calling it here too would make EA drop the job as a second active one), and one
    //       MapTagManager.Reset (what UpdateMapTag runs when the station alarm rings); ms of each.
    //   ff_emergency {"action":"setup"}      Job.SetupTasks() timed (what GoToOccupationJobLocation.Run calls first); the
    //                                         situation's PlaceSimTask runs on the next tick (hitch_watch sees it).
    //   ff_emergency {"action":"respond"}    pushes EA's go-to-job interaction (CreateGoToActiveCareerJobInteraction).
    //   ff_emergency {"action":"plan"}       times the synchronous Lot.PlanToLot (car allowed) RespondToEmegency.Run starts with.
    //   ff_emergency {"action":"plan_watch", "start":true} / {"action":"plan_watch", "stop":true}   route plans in a window
    //       (count, ms, longest, the firefighter's own, failed), through Route.AboutToPlanCallback / PostPlanCallback
    //   ff_emergency {"action":"station"}    stand the Sim on a fire station lot with a station alarm (natural alarm path)
    //   ff_emergency {"action":"state"}      job id, lot, tasks, victims, Sims on the job lot.
    //   ff_emergency {"action":"end"}        Occupation.RemoveJob(job, cleanup) for every job of the Sim.
    public static partial class Handlers
    {
        static void RegisterFireEmergency() { Dispatcher.Register("ff_emergency", FfEmergency); }

        class FfWatch
        {
            long mStart, mSum;
            public void Start() { mStart = DateTime.UtcNow.Ticks; }
            public void Stop() { mSum += DateTime.UtcNow.Ticks - mStart; }
            public void Reset() { mSum = 0; }
            public double Ms { get { return Math.Round(mSum / 10000.0, 1); } }
        }

        static Lot FfLot(Job j)
        {
            PropertyInfo pi = typeof(Job).GetProperty("Lot", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            return pi != null ? pi.GetValue(j, null) as Lot : null;
        }

        // plan watch: every script route plan (Route.AboutToPlanCallback -> PostPlanCallback, chained onto what is installed)
        // in a window: count, wall ms, longest, and how many of them are the firefighter's own routes.
        static bool sFfPwOn;
        static long sFfPwStart, sFfPwTotal, sFfPwMax;
        static int sFfPwN, sFfPwOwn, sFfPwFail;
        static Sim sFfPwSim;
        static Dictionary<string, int> sFfPwKinds = new Dictionary<string, int>();
        static void FfPwAbout(Sims3.SimIFace.Route rt, string kind, Sims3.SimIFace.Vector3 pt)
        {
            if (!sFfPwOn) return;
            sFfPwStart = DateTime.UtcNow.Ticks;
        }
        static void FfPwPost(Sims3.SimIFace.Route rt, string kind, string result)
        {
            if (!sFfPwOn || sFfPwStart == 0) return;
            long t = DateTime.UtcNow.Ticks - sFfPwStart; sFfPwStart = 0;
            sFfPwN++; sFfPwTotal += t; if (t > sFfPwMax) sFfPwMax = t;
            if (sFfPwSim != null && rt != null && rt.Follower == sFfPwSim.Proxy) sFfPwOwn++;
            if (result != null && result.IndexOf("Succeeded") < 0) sFfPwFail++;
            string key = (sFfPwSim != null && rt != null && rt.Follower == sFfPwSim.Proxy ? "own " : "other ") + (result ?? "null");
            int n; sFfPwKinds.TryGetValue(key, out n); sFfPwKinds[key] = n + 1;
        }
        static bool sFfPwHooked;
        static void FfPwStart(Sim s)
        {
            if (!sFfPwHooked)
            {
                sFfPwHooked = true;
                Sims3.SimIFace.Route.AboutToPlanCallback += FfPwAbout;
                Sims3.SimIFace.Route.PostPlanCallback += FfPwPost;
            }
            sFfPwN = sFfPwOwn = sFfPwFail = 0; sFfPwKinds.Clear(); sFfPwTotal = sFfPwMax = sFfPwStart = 0; sFfPwSim = s; sFfPwOn = true;
        }
        static void FfPwReport(Dictionary<string, object> r)
        {
            r["plans"] = sFfPwN; r["plans_own"] = sFfPwOwn; r["plans_failed"] = sFfPwFail;
            r["plans_ms"] = Math.Round(sFfPwTotal / 10000.0, 1); r["plan_max_ms"] = Math.Round(sFfPwMax / 10000.0, 1);
            Dictionary<string, object> k = Util.Obj();
            foreach (KeyValuePair<string, int> e in sFfPwKinds) k[e.Key] = e.Value;
            r["plan_results"] = k;
        }

        static double FfMs(FfWatch w) { return w.Ms; }

        static object FfEmergency(Args a)
        {
            RequireLive();
            Sim s = a.Has("sim") ? Util.FindSim(a, "sim") : Sim.ActiveActor;
            if (s == null) throw new McpException("no active Sim");
            string action = a.Str("action", "state");
            Dictionary<string, object> r = Util.Obj();
            r["sim"] = s.FullName;
            if (action == "join")
            {
                if (!(s.Occupation is ActiveFireFighter))
                {
                    if (s.Occupation != null) s.Occupation.LeaveJob(Career.LeaveJobReason.kQuit);
                    AcquireOccupationParameters p = new AcquireOccupationParameters(OccupationNames.Firefighter, false, true);
                    p.CharacterImportRequest = false;
                    if (!s.AcquireOccupation(p)) throw new McpException("the game refused the firefighter job");
                }
                int level = (int)a.Long("level", 1);
                for (int i = 0; i < 12 && s.Occupation.CareerLevel < level; i++) s.Occupation.PromoteSim();
                r["level"] = s.Occupation.CareerLevel;
                return r;
            }
            ActiveFireFighter ff = s.Occupation as ActiveFireFighter;
            if (ff == null) throw new McpException(s.FullName + " is not a firefighter (action join first)");
            FireFightingJob job = ff.CurrentJob as FireFightingJob;
            if (job == null && ff.Jobs != null) foreach (Job j in ff.Jobs) { job = j as FireFightingJob; if (job != null) break; }
            FfWatch w = new FfWatch();
            switch (action)
            {
                case "create":
                {
                    if (job != null) throw new McpException("the Sim already has a firefighter job (action end first)");
                    JobId id = Util.ParseEnum<JobId>(a.Str("job"));
                    JobStaticData sd = Occupation.GetJobStaticData(ff.Guid, id);
                    if (sd == null) throw new McpException("no static data for " + id);
                    r["destination"] = sd.DestinationType.ToString();
                    JobCreationSpec spec = null;
                    w.Start();
                    // EA's public picker (Occupation.TryCreateJobCreationSpec -> InitializeBaseJobCreationSpec with the day and
                    // household checks; a mod's swap of it, such as ts3fixes combojob, runs too). A reflection call into the
                    // swapped method itself throws TargetException (s1261), so it is not used.
                    bool picked = ff.TryCreateJobCreationSpec(id, out spec) && spec != null;
                    w.Stop(); r["ms_spec"] = FfMs(w); r["ea_picked"] = picked;
                    if (!picked)
                    {
                        // fallback: the spec EA's RabbitHole branch would build (the building's lot, the rabbit hole or piece),
                        // or TryCreateJobCreationSpec(jobId, lot) for a lot given
                        if (a.Has("lot"))
                        {
                            Lot lot = LotManager.GetLot(a.ULong("lot"));
                            if (lot == null || !ff.TryCreateJobCreationSpec(id, lot, out spec)) throw new McpException("no job spec for that lot");
                        }
                        else if (sd.RabbitHoleType != RabbitHoleType.None)
                        {
                            List<RabbitHole> rhs = RabbitHole.GetRabbitHolesOfType(sd.RabbitHoleType);
                            RabbitHole pick = null;
                            if (rhs != null) foreach (RabbitHole rh in rhs)
                            {
                                Lot l = rh.RabbitHoleProxy != null ? rh.RabbitHoleProxy.LotCurrent : null;
                                if (l == null || l.IsWorldLot) continue;
                                if (pick == null || (a.Bool("piece", true) && rh.RabbitHoleProxy != rh)) pick = rh;
                            }
                            if (pick == null) throw new McpException("no rabbit hole of type " + sd.RabbitHoleType);
                            spec = new JobCreationSpec(ff, id);
                            spec.mLot = pick.RabbitHoleProxy.LotCurrent;
                            spec.mRabbitHole = pick;
                        }
                        else throw new McpException("EA's picker found no lot for " + id);
                    }

                    r["lot"] = Util.LotName(spec.mLot); r["lot_id"] = Util.Id(spec.mLot.LotId);
                    if (spec.mRabbitHole != null)
                    {
                        r["rabbithole"] = spec.mRabbitHole.GetType().Name;
                        r["rabbithole_proxy"] = spec.mRabbitHole.RabbitHoleProxy != null ? spec.mRabbitHole.RabbitHoleProxy.GetType().Name : null;
                    }
                    spec.mStartTime = SimClock.CurrentTime();
                    w.Reset(); w.Start();
                    Job made;
                    bool created = ff.TryCreateJobForCustomer(spec, ff.GetCurrentLevelStaticData(), out made);
                    w.Stop(); r["ms_create"] = FfMs(w);
                    if (!created || made == null) throw new McpException("TryCreateJobForCustomer refused");
                    if (s.MapTagManager != null) { w.Reset(); w.Start(); s.MapTagManager.Reset(); w.Stop(); r["ms_maptag_reset"] = FfMs(w); }
                    r["job"] = made.Id.ToString();
                    return r;
                }
                case "setup":
                {
                    if (job == null) throw new McpException("no firefighter job");
                    FfPwStart(s);
                    w.Start();
                    bool ok = job.SetupTasks();
                    w.Stop();
                    sFfPwOn = false; FfPwReport(r);
                    r["ok"] = ok; r["ms_setup"] = FfMs(w);
                    break;
                }
                case "respond":
                {
                    if (job == null) throw new McpException("no firefighter job");
                    // the Sim may be busy (a horse ride refused the push in s1262): clear its queue first
                    s.InteractionQueue.CancelAllInteractions();
                    w.Start();
                    InteractionInstance ii = ff.CreateGoToActiveCareerJobInteraction(job);
                    bool ok = ii != null && s.InteractionQueue.Add(ii);
                    r["via"] = "go_to_job";
                    if (!ok)
                    {
                        // what GoToOccupationJobLocation.Run does for a job already set up: EA's go-to-work interaction
                        // (RespondToEmegency on the job lot) and the job's current-location bookkeeping
                        InteractionDefinition def; GameObject target;
                        job.GetInteractionDefinitionAndTargetToGoToWork(out def, out target);
                        job.CloseNewJobNotification(); job.OnSimActivatedJob(s); job.SetCurrentJobLocation();
                        ii = def != null && target != null ? def.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) : null;
                        ok = ii != null && s.InteractionQueue.Add(ii);
                        r["via"] = "respond_direct";
                    }
                    w.Stop();
                    r["ok"] = ok; r["ms_push"] = FfMs(w);
                    break;
                }
                case "end":
                {
                    int n = 0;
                    if (ff.Jobs != null) foreach (Job j in new List<Job>(ff.Jobs)) { ff.RemoveJob(j, true); n++; }
                    if (ActiveFireFighter.sActiveJob != null && ActiveFireFighter.sActiveJob.Occupation == ff) ActiveFireFighter.sActiveJob = null;
                    r["removed"] = n;
                    return r;
                }
                case "plan":
                {
                    // the synchronous car-or-foot plan RespondToEmegency.Run makes first (Lot.PlanToLot with EnablePlanningAsCar)
                    if (job == null) throw new McpException("no firefighter job");
                    Sims3.SimIFace.Route route = s.CreateRoute();
                    route.SetOption(Sims3.SimIFace.Route.RouteOption.EnablePlanningAsCar, true);
                    w.Start();
                    FfLot(job).PlanToLot(route);
                    w.Stop();
                    r["ms_plan"] = FfMs(w); r["paths"] = route.GetNumPaths();
                    break;
                }
                case "station":
                {
                    // stand the firefighter on a fire station lot that has a station alarm (where EA's StartAlarms rings and
                    // UpdateMapTag starts the 60 sim-minute respond alarm), like the game's teleport
                    Lot st = null;
                    List<Lot> lots = LotManager.GetCommercialLots(Sims3.SimIFace.CommercialLotSubType.kEP2_FireStation);
                    if (lots != null) foreach (Lot l in lots) if (l.CountObjects<Sims3.Gameplay.Objects.FireFightingObjects.FireStationAlarm>() != 0) { st = l; break; }
                    if (st == null) throw new McpException("no fire station lot with a station alarm in this world");
                    s.InteractionQueue.CancelAllInteractions();
                    Sims3.SimIFace.Vector3 pos = st.GetRandomPosition(false, true);
                    s.SetPosition(pos);
                    r["station"] = Util.LotName(st);
                    return r;
                }
                case "plan_watch":
                    if (a.Bool("start", false)) { FfPwStart(s); r["started"] = true; return r; }
                    FfPwReport(r);
                    if (a.Bool("stop", false)) sFfPwOn = false;
                    return r;
                case "state": break;
                default: throw new McpException("action must be join, create, setup, respond, plan, plan_watch, station, state or end");
            }
            if (job != null)
            {
                r["job"] = job.Id.ToString();
                r["lot"] = Util.LotName(FfLot(job));
                r["setup"] = job.HasBeenSetup;
                r["tasks"] = job.Tasks != null ? job.Tasks.Count : 0;
                FieldInfo f = typeof(FireFightingJob).GetField("mSituation", BindingFlags.Instance | BindingFlags.NonPublic);
                FirefighterEmergencySituation sit = f != null ? f.GetValue(job) as FirefighterEmergencySituation : null;
                r["situation"] = sit != null;
                r["victims"] = sit != null && sit.Victims != null ? sit.Victims.Count : 0;
                int onLot = 0;
                if (FfLot(job) != null) foreach (Sim x in FfLot(job).GetSims()) onLot++;
                r["sims_on_lot"] = onLot;
            }
            r["sim_lot"] = s.LotCurrent != null ? Util.LotName(s.LotCurrent) : null;
            return r;
        }
    }
}
