using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // recitalbus_force (repro recitalbus-force, docs/2813): an after-school activity whose recital is done stays in
    // School.AfterschoolActivities; School.PickUpYoungsters (school bus riders) and DoesJobConflictWithActivities (teen job
    // test) still count it.
    //   {op: "setup"}   job part: a teen (NPC first) with a school, a teen activity and a career whose first level works on
    //                   that activity's days at an overlapping hour. Bus part (only when the active household has a child
    //                   or teen with a school and no car): that Sim, with an activity of its age that meets today.
    //   {op: "trigger"} gives each Sim the activity (EA's AfterschoolActivity object) and marks its recital done (EA's
    //                   AddCompletedRecitalType), calls EA's DoesJobConflictWithActivities(teen, career) and, for the bus
    //                   part, EA's PickUpYoungsters(home lot, home lot, false, age) on that Sim's school; then puts every
    //                   activity list, completed list and visit field back. The counters are taken right before.
    //   {op: "read"}    line "recitalbus force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the counter deltas.
    //                   BROKEN = job refused (and rider missing) with would up; FIXED = job allowed (and rider in) with fixed up.
    public static partial class Handlers
    {
        delegate List<Sim> RbfPickFn(Lot startLot, Lot destLot, bool checkCurrentLot, CASAgeGenderFlags age);
        static void RegisterForceRecitalBus() { Dispatcher.Register("recitalbus_force", ForceRecitalBus); }

        static Sim sRbfTeen, sRbfKid;
        static Career sRbfCareer;
        static AfterschoolActivityType sRbfTeenType, sRbfKidType;
        static string sRbfJob = "-", sRbfBus = "n/a";
        static int[] sRbfBase, sRbfAfter;
        const int kRbfWould = 30230, kRbfFixed = 30231, kRbfErr = 30232;

        static int[] RbfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kRbfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool RbfSchool(Sim s) { return s != null && !s.HasBeenDestroyed && s.SimDescription != null && s.School != null && s.School.CurLevel != null; }

        // a career whose first level overlaps the teen activity type t on day and hour (EA's DoesJobConflictWithActivities rule)
        static Career RbfCareerFor(School school, AfterschoolActivityType t)
        {
            float end = school.CurLevel.FinishTime() + AfterschoolActivity.kAfterschoolActivityLength + AfterschoolActivity.kBufferTimeBetweenActivityAndJobStarting;
            foreach (Occupation o in CareerManager.OccupationList)
            {
                Career c = o as Career;
                if (c == null || c is School || c.Level1 == null) continue;
                float start = GameUtils.IsDowntownWorld() ? c.Level1.DowntownStartTime : c.Level1.StartTime;
                if ((AfterschoolActivity.GetDaysForActivityType(t) & c.Level1.DaysToWork) != 0 && end > start) return c;
            }
            return null;
        }

        static object ForceRecitalBus(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                sRbfTeen = sRbfKid = null; sRbfCareer = null;
                for (int pass = 0; pass < 2 && sRbfTeen == null; pass++)  // pass 0: NPCs only
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    {
                        if (!RbfSchool(s) || !s.SimDescription.Teen || (pass == 0 && (s.IsSelectable || s.Household == Household.ActiveHousehold))) continue;
                        foreach (AfterschoolActivityType t in Enum.GetValues(typeof(AfterschoolActivityType)))
                        {
                            if (!AfterschoolActivity.IsTeenActivity(t)) continue;
                            Career c = RbfCareerFor(s.School, t);
                            if (c != null) { sRbfTeen = s; sRbfTeenType = t; sRbfCareer = c; break; }
                        }
                        if (sRbfTeen != null) break;
                    }
                if (sRbfTeen == null) throw new McpException("recitalbus_force: no teen with a school and an overlapping teen activity and career");
                if (Sim.ActiveActor != null && Sim.ActiveActor.Household != null)
                    foreach (Sim s in Sim.ActiveActor.Household.Sims)
                    {
                        if (!RbfSchool(s) || (!s.SimDescription.Child && !s.SimDescription.Teen) || s.Inventory == null) continue;
                        if (s.Inventory.Find<Sims3.Gameplay.Objects.Vehicles.IOwnableVehicle>((Sims3.Gameplay.Interfaces.IGameObject v, object d) => !(v is Sims3.Gameplay.Objects.Vehicles.BoatOwnable)) != null) continue;  // EA's car branch queues a drive home
                        foreach (AfterschoolActivityType t in Enum.GetValues(typeof(AfterschoolActivityType)))
                        {
                            bool teenType = AfterschoolActivity.IsTeenActivity(t);
                            if (teenType != s.SimDescription.Teen || (AfterschoolActivity.GetDaysForActivityType(t) & SimClock.CurrentDayOfWeek) == 0) continue;
                            sRbfKid = s; sRbfKidType = t; break;
                        }
                        if (sRbfKid != null) break;
                    }
                sRbfBase = (int[])RbfCounters().Clone();
                sRbfAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["teen"] = sRbfTeen.FullName; r["teen_activity"] = sRbfTeenType.ToString(); r["career"] = sRbfCareer.GetType().Name;
                r["bus_sim"] = sRbfKid == null ? "n/a (no school-age Sim without a car in the active household)" : sRbfKid.FullName + " " + sRbfKidType;
                return r;
            }
            if (sRbfTeen == null || sRbfBase == null) throw new McpException("recitalbus_force: run op setup first");
            if (op == "trigger")
            {
                if (!RbfSchool(sRbfTeen) || (sRbfKid != null && !RbfSchool(sRbfKid))) throw new McpException("recitalbus_force: the setup no longer holds (run op setup again)");
                School ts = sRbfTeen.School, ks = sRbfKid == null ? null : sRbfKid.School;
                List<AfterschoolActivity> tAct = ts.AfterschoolActivities, kAct = ks == null ? null : ks.AfterschoolActivities;
                List<AfterschoolActivityType> tDone = ts.CompletedAfterschoolActivityRecitals, kDone = ks == null ? null : ks.CompletedAfterschoolActivityRecitals;
                Sim kVisit = ks == null ? null : ks.SimToVisit, kBring = ks == null ? null : ks.SimToBringOver;
                sRbfBase = (int[])RbfCounters().Clone();  // deltas of these synchronous calls only
                try
                {
                    ts.AfterschoolActivities = new List<AfterschoolActivity>(); ts.AfterschoolActivities.Add(new AfterschoolActivity(sRbfTeenType));
                    ts.CompletedAfterschoolActivityRecitals = tDone == null ? null : new List<AfterschoolActivityType>(tDone);
                    AfterschoolActivity.AddCompletedRecitalType(ts, sRbfTeenType);
                    sRbfJob = AfterschoolActivity.DoesJobConflictWithActivities(sRbfTeen, sRbfCareer) ? "refused" : "allowed";
                    sRbfBus = "n/a";
                    if (ks != null)
                    {
                        if (ks != ts)
                        {
                            ks.AfterschoolActivities = new List<AfterschoolActivity>();
                            ks.CompletedAfterschoolActivityRecitals = kDone == null ? null : new List<AfterschoolActivityType>(kDone);
                        }
                        ks.AfterschoolActivities.Add(new AfterschoolActivity(sRbfKidType));
                        AfterschoolActivity.AddCompletedRecitalType(ks, sRbfKidType);
                        ks.SimToVisit = null; ks.SimToBringOver = null;
                        MethodInfo pick = typeof(School).GetMethod("PickUpYoungsters", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                        if (pick == null) throw new McpException("recitalbus_force: School.PickUpYoungsters not found");
                        Lot home = sRbfKid.LotHome;
                        List<Sim> riders = ((RbfPickFn)Delegate.CreateDelegate(typeof(RbfPickFn), ks, pick))(home, home, false, sRbfKid.SimDescription.Age);  // bind-ok: concrete; hooked, so Invoke would throw
                        sRbfBus = riders != null && riders.Contains(sRbfKid) ? "rides" : "left";
                    }
                }
                finally
                {
                    sRbfAfter = (int[])RbfCounters().Clone();
                    ts.AfterschoolActivities = tAct; ts.CompletedAfterschoolActivityRecitals = tDone;
                    if (ks != null) { ks.AfterschoolActivities = kAct; ks.CompletedAfterschoolActivityRecitals = kDone; ks.SimToVisit = kVisit; ks.SimToBringOver = kBring; }
                }
                Dictionary<string, object> t = Util.Obj();
                t["job"] = sRbfJob; t["bus"] = sRbfBus;
                return t;
            }
            if (op != "read") throw new McpException("recitalbus_force: op setup|trigger|read");
            if (sRbfAfter == null) throw new McpException("recitalbus_force: run op trigger before read");
            int would = sRbfAfter[kRbfWould] - sRbfBase[kRbfWould], fix = sRbfAfter[kRbfFixed] - sRbfBase[kRbfFixed], err = sRbfAfter[kRbfErr] - sRbfBase[kRbfErr];
            bool? on = ModOn("recitalbus");
            bool busOff = sRbfBus == "n/a" || sRbfBus == "left", busOn = sRbfBus == "n/a" || sRbfBus == "rides";
            string verdict = err > 0 ? "NOBUG" : sRbfJob == "refused" && busOff && would >= 1 && fix == 0 ? "BROKEN" : sRbfJob == "allowed" && busOn && fix >= 1 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "recitalbus force (switch " + (on == true ? "on" : "off") + "): teen " + sRbfTeen.FullName + " with " + sRbfTeenType + " done: job "
                + sRbfCareer.GetType().Name + " " + sRbfJob + "; bus " + sRbfBus + (sRbfKid == null ? "" : " (" + sRbfKid.FullName + ", " + sRbfKidType + " done)")
                + "; kept " + would + ", fixed " + fix + ", errors " + err + "; verdict: " + verdict;
            res["would_30230"] = would; res["fixed_30231"] = fix; res["errors_30232"] = err;
            return res;
        }
    }
}
