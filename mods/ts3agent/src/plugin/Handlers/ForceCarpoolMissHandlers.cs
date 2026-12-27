using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repro of ts3fixes carpoolmisshh (repro carpoolmisshh-force, docs/962 case A): a household Sim's carpool ride from
    // home fails before the Sim holds the car (the route to the car fails). Test set-up only.
    // carpoolmisshh_force {op: "setup"}: picks an idle household Sim on its home lot whose career (car) or school (school bus)
    //   has a work day today and no work interaction queued, boxes it in with box_in (eight fridges, so every route plan fails)
    //   and snapshots the counters and the career's go-to-work alarm. A second setup reuses the same Sim and box.
    // {op: "trigger"}: one of EA's NPC cars (CarNpcManager.CreateNpcCar: a sedan, or the school bus for a school ride) put 15 m
    //   away on land connected to the Sim, and EA's own GetInCarpool (Definition: riders = the Sim, pick-up from home) queued for
    //   the Sim, as DoCarpoolPickupAndDropoff.Run queues it.
    // {op: "poll"}: "done" true once that ride ended; the facts are taken at that moment (seated, work queued, alarm set).
    // {op: "read"}: "line" = "carpoolmisshh force (switch off|on): <facts>; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    // {op: "cleanup"}: the Sim's queue cancelled, its autonomy back on, the car and the box removed.
    public static partial class Handlers
    {
        static void RegisterForceCarpoolMiss() { Dispatcher.Register("carpoolmisshh_force", ForceCarpoolMiss); }

        static Sim sFcmSim;
        static Career sFcmJob;
        static bool sFcmSchool, sFcmDone, sFcmRan;
        static CarNpcWithNpcDriver sFcmCar;
        static List<object> sFcmBox;
        static InteractionInstance sFcmRide;
        static int[] sFcmC0;
        static AlarmHandle sFcmAlarm0;
        static string sFcmFacts = "", sFcmVerdict = "";

        static int[] FcmCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 6928) throw new McpException("carpoolmisshh_force: ts3fixes counters 6920-6928 missing (ts3fixes without carpoolmisshh loaded?)");
            return c;
        }

        static AlarmHandle FcmAlarm(Career job)
        {
            FieldInfo f = typeof(Occupation).GetField("mRegularWorkDayGoToWorkHandle", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (f == null) throw new McpException("carpoolmisshh_force: Occupation.mRegularWorkDayGoToWorkHandle not found");
            return (AlarmHandle)f.GetValue(job);
        }

        // the career (or school) the ride is for, when the fix's case can hold: a work day, a place of work, nothing queued
        static Career FcmJob(Sim x, out bool school)
        {
            school = false;
            if (x == null || x.HasBeenDestroyed || !x.InWorld || x.SimDescription == null || !x.SimDescription.IsHuman || !x.IsSelectable
                || x.Household != Household.ActiveHousehold || x.LotHome == null || x.LotCurrent != x.LotHome || x.Posture != x.Standing
                || x.InteractionQueue == null || PromSituation.IsHeadedToProm(x)) return null;
            Career job = x.OccupationAsCareer;
            if (!FcmJobOk(x, job)) { job = x.School; school = true; }
            if (!FcmJobOk(x, job)) return null;
            InteractionInstance w = job.CreateWorkInteractionInstance();
            if (w == null || x.InteractionQueue.HasInteractionOfType(w.InteractionDefinition)) return null;
            return job;
        }

        static bool FcmJobOk(Sim x, Career job)
        {
            return job != null && job.CareerLoc != null && job.CareerLoc.Owner != null && job.CurLevel != null && job.OwnerDescription == x.SimDescription
                && !job.IsDayOff && !job.SpecialWorkDay;
        }

        // every exit reason the Sim gets while the ride is on, with the state of the car at that moment
        static string sFcmLog = "";
        static void FcmOnExitReason(ExitReason reason)
        {
            try
            {
                string t = reason + " (car " + FcmCarState() + (sFcmRide != null && sFcmRide.Cancelled ? ", ride cancelled" : "") + ")";
                if (sFcmLog.Length < 300 && !sFcmLog.EndsWith(t)) sFcmLog += (sFcmLog.Length > 0 ? " > " : "") + t;
            }
            catch (Exception) { }
        }

        // The pushed way to work starts at once and fails too (the Sim is still walled in), so it is gone again before a poll
        // can see it: this looks at the queue on every tick until the test ends.
        static bool sFcmSaw;
        static void FcmWatch()
        {
            InteractionInstance ride = sFcmRide;
            Career job = sFcmJob;
            for (int i = 0; i < 6000 && ride != null && sFcmRide == ride && !sFcmSaw; i++)
            {
                Sim s = sFcmSim;
                if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null) return;
                InteractionInstance w = job.CreateWorkInteractionInstance(), cur = s.CurrentInteraction;
                if (w != null && (s.InteractionQueue.HasInteractionOfType(w.InteractionDefinition) || (cur != null && cur.InteractionDefinition != null && cur.InteractionDefinition.GetType() == w.InteractionDefinition.GetType()))) sFcmSaw = true;
                Simulator.Sleep(1);
            }
        }

        static string FcmCarState()
        {
            return sFcmCar == null ? "none" : sFcmCar.HasBeenDestroyed ? "destroyed" : !sFcmCar.InWorld ? "out of world" : sFcmCar.Driver == null ? "no driver" : "with driver";
        }

        static object ForceCarpoolMiss(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            int[] c = FcmCounters();
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                bool school;
                Sim pick = sFcmSim != null && FcmJob(sFcmSim, out school) != null ? sFcmSim : null;
                if (pick == null)
                {
                    FcmRemove();
                    foreach (Sim x in new List<Sim>(LotManager.Actors))
                        if (FcmJob(x, out school) != null) { pick = x; break; }
                }
                if (pick == null) throw new McpException("carpoolmisshh_force setup: no household Sim at home with a work or school day today and no work queued (weekend or day off in this save?)");
                sFcmSim = pick;
                sFcmJob = FcmJob(pick, out sFcmSchool);
                pick.InteractionQueue.CancelAllInteractions();
                Dictionary<string, object> au = new Dictionary<string, object>();
                au["sim"] = pick.FullName; au["enabled"] = false;
                AutonomyCmd(new Args(au));  // as setup_sims autonomy:false: nothing autonomous queues ahead of or behind the ride
                if (sFcmBox == null)
                {
                    Dictionary<string, object> q = new Dictionary<string, object>();
                    q["sim"] = pick.FullName;
                    Dictionary<string, object> b = BoxIn(new Args(q)) as Dictionary<string, object>;
                    sFcmBox = b["ids"] as List<object>;
                    if (!(bool)b["boxed"]) { FcmRemove(); throw new McpException("carpoolmisshh_force setup: the fridge ring did not box the Sim in (plan out " + b["plan_out"] + ")"); }
                }
                sFcmC0 = (int[])c.Clone();
                sFcmAlarm0 = FcmAlarm(sFcmJob);
                sFcmRide = null; sFcmDone = false; sFcmFacts = ""; sFcmVerdict = "";
                r["sim"] = "household Sim";
                r["ride"] = sFcmSchool ? "school bus" : "carpool";
                r["allowed_now"] = sFcmJob.IsAllowedToWork();
                r["boxed"] = true;
                return r;
            }
            if (op == "trigger")
            {
                Sim s = sFcmSim;
                bool school;
                if (s == null || sFcmC0 == null || FcmJob(s, out school) != sFcmJob) throw new McpException("carpoolmisshh_force trigger: run setup first (the picked Sim is gone, busy or off work)");
                if (sFcmCar == null || sFcmCar.HasBeenDestroyed)
                {
                    sFcmCar = CarNpcManager.Singleton.CreateNpcCar(sFcmSchool ? CarNpcManager.NpcCars.CarBusSchool : sFcmJob.CarpoolType);
                    // CarSedan is a CarOwnable, no NPC car: a job level without its own car pool type gets EA's taxi
                    if (sFcmCar == null && !sFcmSchool) sFcmCar = CarNpcManager.Singleton.CreateNpcCar(CarNpcManager.NpcCars.Taxi);
                    if (sFcmCar == null) throw new McpException("carpoolmisshh_force trigger: EA's NPC car could not be created");
                    Vector3 at = Vector3.Invalid;
                    float[] dirs = { 15f, 0f, -15f, 0f, 0f, 15f, 0f, -15f };
                    for (int i = 0; i < dirs.Length && at == Vector3.Invalid; i += 2)
                    {
                        Vector3 p = new Vector3(s.Position.x + dirs[i], 0f, s.Position.z + dirs[i + 1]);
                        p.y = World.GetTerrainHeight(p.x, p.z);
                        if (Terrain.ArePointsConnectedByLand(s.Position, p)) at = p;
                    }
                    if (at == Vector3.Invalid) { FcmRemove(); throw new McpException("carpoolmisshh_force trigger: no land 15 m from the Sim connected to him (GetInCarpool would teleport)"); }
                    sFcmCar.SetPosition(at);
                    sFcmCar.AddToWorld();
                    // as EA's CreateNpcCarWithDriver: a car that comes for a rider has a driver
                    Sim driver = sFcmCar.CreateDriver();
                    if (driver != null) sFcmCar.PutInDriver(driver);
                }
                // EA's own ride, as DoCarpoolPickupAndDropoff.Run builds it: riders = the Sim, pick-up (the Sim's home lot)
                CarpoolManager.GetInCarpool.Definition def = new CarpoolManager.GetInCarpool.Definition(new List<Sim>(new Sim[] { s }), "Gameplay/Careers/Career:GoToWork", true);
                InteractionInstance ride = def.CreateInstance(sFcmCar, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                sFcmRan = false;
                r["routing"] = sFcmCar.CarRoutingComponent == null ? "no routing component" : sFcmCar.CarRoutingComponent.IsRouting ? "car still routing" : "car stands";
                r["passengers"] = sFcmCar.Passengers == null ? 0 : sFcmCar.Passengers.Length;
                r["test"] = ride.Test();   // EA asks this again when the ride comes up; false = GetInCarpool.Run never runs
                if (!s.InteractionQueue.Add(ride)) throw new McpException("carpoolmisshh_force trigger: the queue refused GetInCarpool");
                sFcmRide = ride;
                sFcmLog = "";
                sFcmSaw = false;
                Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(FcmWatch));
                s.OnExitReasonsAdded -= FcmOnExitReason;
                s.OnExitReasonsAdded += FcmOnExitReason;
                r["car_state"] = FcmCarState();
                r["sim"] = "household Sim";
                r["car"] = sFcmCar.GetType().Name;
                r["metres"] = Math.Round((sFcmCar.Position - s.Position).Length(), 1);
                return r;
            }
            if (op == "poll")
            {
                Sim s = sFcmSim;
                if (sFcmRide == null || s == null) throw new McpException("carpoolmisshh_force poll: run trigger first");
                if (s.CurrentInteraction == sFcmRide) sFcmRan = true;
                if (!sFcmDone && !s.HasBeenDestroyed && !s.InteractionQueue.HasInteraction(sFcmRide) && s.CurrentInteraction != sFcmRide)
                {
                    // the ride ended: the fix (on) has already run inside GetInCarpool.Run, before the queue dropped the ride
                    bool work = sFcmSaw;  // FcmWatch
                    AlarmHandle h = FcmAlarm(sFcmJob);
                    bool alarm = h != AlarmHandle.kInvalidHandle && h != sFcmAlarm0;
                    bool seated = s.Posture is SittingInVehicle;
                    sFcmFacts = "a Sim (household, " + (sFcmSchool ? "school bus" : "carpool") + ") boxed in at home: ride " + (sFcmRan ? "ran and" : "never seen running,") + " ended " + (seated ? "seated in the car" : "without a seat")
                        + ", exit " + s.ExitReason + " [" + sFcmLog + "; car now " + FcmCarState() + "], work queued since " + work + ", go-to-work alarm set " + alarm;
                    sFcmVerdict = seated ? "NOBUG" : work || alarm ? "FIXED" : "BROKEN";
                    s.OnExitReasonsAdded -= FcmOnExitReason;
                    sFcmDone = true;
                }
                r["done"] = sFcmDone;
                r["facts"] = sFcmFacts;
                return r;
            }
            if (op == "cleanup")
            {
                r["removed"] = FcmRemove();
                return r;
            }
            if (sFcmC0 == null) throw new McpException("carpoolmisshh_force read: run setup and trigger first");
            int dWould = c[6921] - sFcmC0[6921], dFixed = c[6920] - sFcmC0[6920], dAlarm = c[6926] - sFcmC0[6926], dErr = c[6928] - sFcmC0[6928];
            int dChosen = c[6922] - sFcmC0[6922], dNotWork = c[6923] - sFcmC0[6923];
            bool on = ModOn("carpoolmisshh") == true;
            // the hook must have seen the failed ride (would, fixed or alarm), else the case was not made
            string verdict = !sFcmDone || dWould + dFixed + dAlarm == 0 ? "NOBUG" : sFcmVerdict;
            string line = "carpoolmisshh force (switch " + (on ? "on" : "off") + "): " + (sFcmFacts.Length > 0 ? sFcmFacts : "ride not ended")
                + ", counters would +" + dWould + " fixed +" + dFixed + " alarm +" + dAlarm + " chosen +" + dChosen + " not work +" + dNotWork + " errors +" + dErr + "; verdict: " + verdict;
            DiagLine(line);
            r["line"] = line;
            r["would"] = dWould; r["fixed"] = dFixed; r["alarm"] = dAlarm; r["errors"] = dErr;
            return r;
        }

        static int FcmOpenBox()
        {
            int n = 0;
            if (sFcmBox != null)
                foreach (object id in sFcmBox)
                {
                    Dictionary<string, object> t = new Dictionary<string, object>();
                    t["target"] = id;
                    try { GameObject g = FindTarget(new Args(t), "target"); if (g != null && !g.HasBeenDestroyed) { g.Destroy(); n++; } }
                    catch (McpException) { }
                }
            sFcmBox = null;
            return n;
        }

        // test restore: the Sim's queue cancelled, the car and the box removed
        static int FcmRemove()
        {
            int n = 0;
            if (sFcmSim != null && !sFcmSim.HasBeenDestroyed && sFcmSim.InteractionQueue != null)
            {
                sFcmSim.InteractionQueue.CancelAllInteractions();
                Dictionary<string, object> au = new Dictionary<string, object>();
                au["sim"] = sFcmSim.FullName; au["enabled"] = true;
                try { AutonomyCmd(new Args(au)); } catch (McpException) { }
            }
            if (sFcmSim != null) sFcmSim.OnExitReasonsAdded -= FcmOnExitReason;
            if (sFcmCar != null && !sFcmCar.HasBeenDestroyed)
            {
                Sim driver = sFcmCar.Driver;
                if (driver != null && CarNpcManager.Singleton.NpcDriversManager.IsNpcDriver(driver))
                {
                    CarNpcManager.Singleton.NpcDriversManager.ReleaseNpcDriver(driver);
                    if (!driver.HasBeenDestroyed) driver.Destroy();
                }
                sFcmCar.Destroy(); n++;
            }
            sFcmCar = null;
            n += FcmOpenBox();
            sFcmRide = null;
            return n;
        }
    }
}
