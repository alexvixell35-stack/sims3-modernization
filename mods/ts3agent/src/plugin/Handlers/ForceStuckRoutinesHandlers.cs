using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // stuckroutines_force (docs/2323, ts3fixes StuckRoutines.cs). For a scratch save. {"case": "bus"|"ghost"|"board", "op": ...}
    //   bus: setup = two teens join the household and share the school ride; read = the one whose school the ride asks leaves that school on a snow day, next morning the riders are counted.
    //   ghost: setup = up to 8 graves let their ghost out; ready = watches them for 4.5 hours; read = who left; the ghosts are put back.
    //   board: setup = the boarding school car fetches a teen; ready = the teen waits in the car; fail = the driver is reset; read = what the teen does.
    public static partial class Handlers
    {
        static void RegisterForceStuckRoutines() { Dispatcher.Register("stuckroutines_force", StuckRoutinesForce); }

        static readonly List<SimDescription> sSrTeens = new List<SimDescription>();
        static readonly List<Urnstone> sSrGraves = new List<Urnstone>();
        static readonly Dictionary<Urnstone, string> sSrLeft = new Dictionary<Urnstone, string>();
        static DateAndTime sSrSince;
        static BoardingSchoolPickUpSituation sSrPickup;

        static object StuckRoutinesForce(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            bool? bad = null;
            switch (a.Str("case") + " " + a.Str("op"))
            {
                case "bus setup":
                    for (int i = 0; i < 2; i++) SrTeen();
                    r["line"] = "two teens live in the household";
                    break;
                case "bus ready":
                {
                    string line = "";
                    bool ready = true;
                    foreach (SimDescription d in sSrTeens)
                    {
                        Sim s = d.CreatedSim;
                        bool ok = s != null && s.School != null && s.School.PickUpCarpool != null;
                        line += (s == null ? "no body" : s.School == null ? "no school" : s.School.PickUpCarpool == null ? "no ride" : "a ride") + "; ";
                        ready = ready && ok;
                    }
                    r["line"] = line;
                    r["ready"] = ready;
                    break;
                }
                case "bus read": r["line"] = SrBus(out bad); break;
                case "ghost setup": r["line"] = SrGhostsOut(); break;
                case "ghost ready":
                {
                    float hours = SimClock.ElapsedTime(TimeUnit.Hours, sSrSince);
                    foreach (Urnstone u in sSrGraves)
                    {
                        Sim g = u.DeadSimsDescription.CreatedSim;
                        if (sSrLeft.ContainsKey(u)) continue;
                        if (g == null || g.HasBeenDestroyed) { if (hours < 4.5f) sSrLeft[u] = "gone"; continue; }
                        InteractionInstance i = g.CurrentInteraction;
                        string n = i == null ? "nothing" : i.GetType().Name;
                        if (g.LotCurrent != u.LotCurrent || n.StartsWith("GoToVirtualHome") || n.StartsWith("VisitCommunityLot")) sSrLeft[u] = n + " at hour " + hours.ToString("0.0");
                    }
                    r["ready"] = hours >= 4.5f;
                    r["line"] = sSrLeft.Count + " left, hour " + hours.ToString("0.0");
                    break;
                }
                case "ghost read": r["line"] = SrGhostsRead(out bad); break;
                case "board setup": r["line"] = SrBoard(); break;
                case "board ready":
                {
                    Sim s = sSrPickup.Student;
                    r["line"] = s.CurrentInteraction == null ? "nothing" : s.CurrentInteraction.GetType().Name;
                    r["ready"] = s.CurrentInteraction is PoliceSituation.Wait && sSrPickup.Car != null && sSrPickup.Car.Driver != null;
                    break;
                }
                case "board fail":
                    sSrPickup.Car.Driver.SetObjectToReset();
                    r["line"] = "the driver is reset";
                    break;
                case "board read":
                {
                    Sim s = sSrPickup.Student;
                    bool waits = s.InteractionQueue.HasInteractionOfType(PoliceSituation.Wait.Singleton) || s.InteractionQueue.HasInteractionOfType(BoardingSchoolPickUpSituation.GetInCar.Singleton);
                    if (s.SimDescription.IsEnrolledInBoardingSchool()) throw new McpException("the pupil is still enrolled: the pickup did not fail");
                    bad = waits;
                    r["line"] = s.FullName + " is out of the boarding school and " + (waits ? "still waits in a car that is gone" : "is free") + ", current action " + (s.CurrentInteraction == null ? "none" : s.CurrentInteraction.GetType().Name);
                    if (waits) s.SetObjectToReset();
                    break;
                }
                default: throw new McpException("stuckroutines_force: unknown case or op");
            }
            if (bad.HasValue) r["verdict"] = bad.Value ? "verdict: BROKEN" : "verdict: FIXED";
            return r;
        }

        static void SrTeen()
        {
            Household h = Household.ActiveHousehold;
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.Teen, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) throw new McpException("no test teen");
            d.FirstName = "Pupil" + (sSrTeens.Count + 1);
            d.LastName = "Test";
            h.Add(d);
            sSrTeens.Add(d);
            if (d.Instantiate(h.LotHome) == null) throw new McpException("the test teen got no body");
            if (d.CareerManager.School == null) d.AssignSchool();
        }

        static string SrBus(out bool? bad)
        {
            Sim one = sSrTeens[0].CreatedSim, two = sSrTeens[1].CreatedSim;
            CarpoolManager.CarpoolData ride = one.School.PickUpCarpool;
            if (two.School.PickUpCarpool != ride) throw new McpException("the two teens do not share a ride");
            School asked = ride.RiderDelegate.Target as School;
            if (asked == null) throw new McpException("the ride asks no school");
            Lot home = one.LotHome;
            FieldInfo any = typeof(Occupation).GetField("mIsSpecialWorkTime", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            foreach (Sim s in Household.ActiveHousehold.Sims) if (s.School != null) any.SetValue(s.School, true);   // a school day at any hour
            SimDescription owner = asked.OwnerDescription;
            if (owner == null || owner.CareerManager.School != asked)
            {
                bool flag = asked.IsSnowDay;
                int now = ride.RiderDelegate(home, null, false).Count;
                bad = now == 0;
                if (!flag) throw new McpException("the old school of the ride has no snow day: no case");
                return "the ride still asks the old school with its snow day; the bus takes " + now + " pupils";
            }
            int before = ride.RiderDelegate(home, null, false).Count;
            if (before < 2) throw new McpException("the bus would take " + before + " pupils on a normal day: no case");
            asked.IsSnowDay = true;
            asked.LeaveJob(false, Career.LeaveJobReason.kJobBecameInvalid);   // as for boarding school
            List<Sim> riders = null;
            Sim left = null;
            foreach (Sim s in Household.ActiveHousehold.Sims) if (s.School != null && s.School.PickUpCarpool == ride) { s.School.IsSnowDay = false; left = s; }   // the next morning
            if (left == null) throw new McpException("nobody is left for the ride");
            bool stale = ride.RiderDelegate.Target == asked;
            riders = ride.RiderDelegate(home, null, false);
            bad = riders.Count == 0;
            owner.AssignSchool();
            return "the bus takes " + before + " pupils; " + owner.FullName + " leaves the school on a snow day, the ride asks " + (stale ? "the old school" : "another school") + "; on the next school day the bus takes " + riders.Count;
        }

        static string SrGhostsOut()
        {
            sSrGraves.Clear();
            sSrLeft.Clear();
            foreach (Urnstone u in Sims3.Gameplay.Queries.GetObjects<Urnstone>())
            {
                if (sSrGraves.Count >= 8) break;
                if (u.DeadSimsDescription == null || u.DeadSimsDescription.CreatedSim != null || u.InInventory || u.LotCurrent == null || u.LotCurrent.IsWorldLot || u.DeadSimsDescription.ChildOrBelow) continue;
                if (u.GhostSpawn(false)) sSrGraves.Add(u);
            }
            sSrSince = SimClock.CurrentTime();
            if (sSrGraves.Count < 3) throw new McpException("only " + sSrGraves.Count + " ghosts came out");
            return sSrGraves.Count + " ghosts came out at hour " + SimClock.HoursPassedOfDay.ToString("0.0") + ", may plan trips: " + SrTrips();
        }

        static int SrTrips()
        {
            int n = 0;
            foreach (Urnstone u in sSrGraves) { Sim g = u.DeadSimsDescription.CreatedSim; if (g != null && g.Autonomy.AllowedToRunMetaAutonomy) n++; }
            return n;
        }

        static string SrGhostsRead(out bool? bad)
        {
            int may = SrTrips();
            string acts = "";
            foreach (string s in sSrLeft.Values) acts += " " + s + ";";
            foreach (Urnstone u in sSrGraves)
            {
                Sim g = u.DeadSimsDescription.CreatedSim;
                if (g == null || g.HasBeenDestroyed) continue;
                u.GhostCleanup(g, true);
                g.Destroy();
            }
            bad = sSrLeft.Count > 0;
            return "in their 4.5 hours " + sSrLeft.Count + " of " + sSrGraves.Count + " ghosts left the lot of their grave; may plan trips: " + may + "." + acts;
        }

        static string SrBoard()
        {
            SimDescription d = sSrTeens[sSrTeens.Count - 1];
            Sim s = d.CreatedSim;
            BoardingSchool.BoardingSchoolData data = null;
            foreach (BoardingSchool.BoardingSchoolData x in BoardingSchool.BoardingSchoolData.sBoardingSchoolDataList.Values) { data = x; break; }
            if (data == null) throw new McpException("no boarding schools");
            d.BoardingSchool = new BoardingSchool.BoardingSchoolInfo(d, data);   // EA's SchedulePickUp without the question
            if (s.School != null) s.School.LeaveJob(false, Career.LeaveJobReason.kJobBecameInvalid);
            s.InteractionQueue.CancelAllInteractions();
            sSrPickup = BoardingSchoolPickUpSituation.Create(s.LotHome, s, data);
            return "a car fetches " + s.FullName + " for " + data.SchoolType;
        }
    }
}
