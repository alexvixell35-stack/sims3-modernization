using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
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

namespace Ts3Fixes
{
    // carpoolreload (docs/2287, tuning kCarpoolReload, on). A school bus or carpool that is under way when the game is saved is lost by the load: the
    // driver's ride ends as soon as the clock runs, and its clean-up deletes car and driver. Besides, every household Sim "becomes selectable" at a load,
    // and Career.OnOwnerBecameSelectable drops the loaded carpool and plans an equal new one. Its daily pickup alarm has passed for today, and a household
    // Sim with a carpool gets no other push to go. The children stay home.
    // For half a sim hour after a load, a ride that was under way is watched; when it is gone it is sent again with EA's own PickupSims. When it could not be there before the
    // drop-off time, the riders get EA's own go-to-school or go-to-work action instead.
    // One-shot rides (friend visit after school, field trip) are only known to their driver: their riders are sent on their own, as EA does with a rider
    // who missed the car (the carpool's arrived delegate).
    public static partial class Fixes
    {
        static readonly FieldInfo sCrlOffer = typeof(CarpoolManager.CarpoolData).GetNestedType("DoCarpoolPickupAndDropoff", BindingFlags.Public | BindingFlags.NonPublic) == null ? null
            : typeof(CarpoolManager.CarpoolData).GetNestedType("DoCarpoolPickupAndDropoff", BindingFlags.Public | BindingFlags.NonPublic).GetField("mGetInDefinition", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo sCrlData = sCrlOffer == null ? null : sCrlOffer.DeclaringType.GetField("mData", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo sCrlRiderList = sCrlOffer == null ? null : sCrlOffer.DeclaringType.GetField("mRiderList", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo sCrlArrived = typeof(CarpoolManager.CarpoolData).GetField("mArrivedDelegate", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly Dictionary<CarpoolManager.CarpoolData, List<Sim>> sCrlOneShots = new Dictionary<CarpoolManager.CarpoolData, List<Sim>>();
        static readonly List<CarpoolManager.CarpoolData> sCrlRides = new List<CarpoolManager.CarpoolData>();
        static int sCrlLooks;
        static string sCrlLast = "not run yet";

        static void ApplyCarpoolReload()
        {
            World.OnWorldLoadFinishedEventHandler -= CrlWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += CrlWorldLoaded;
        }

        static void CrlWorldLoaded(object sender, EventArgs e)
        {
            sCrlRides.Clear(); sCrlOneShots.Clear();
            sCrlLast = "carpoolreload: off";
            if (!ShortcutOn("carpoolreload")) return;
            try
            {
                foreach (CarpoolManager.CarpoolData d in CarpoolManager.sScheduledCarpools)
                    if (d.Car != null && !CrlDeclined(d.Car)) sCrlRides.Add(d);
                if (sCrlData != null && sCrlRiderList != null && sCrlArrived != null)
                    foreach (CarpoolWithDriver car in Sims3.Gameplay.Queries.GetObjects<CarpoolWithDriver>())
                    {
                        InteractionInstance ride = car.Driver == null ? null : car.Driver.CurrentInteraction;
                        if (ride == null || ride.GetType() != sCrlOffer.DeclaringType) continue;
                        CarpoolManager.CarpoolData d = sCrlData.GetValue(ride) as CarpoolManager.CarpoolData;
                        List<Sim> riders = sCrlRiderList.GetValue(ride) as List<Sim>;
                        if (d == null || !d.IsOneShot || riders == null || CrlDeclined(car)) continue;
                        sCrlRides.Add(d); sCrlOneShots[d] = new List<Sim>(riders);
                    }
                sCrlLast = "carpoolreload: " + sCrlRides.Count + " ride(s) under way at the load";
                sCrlLooks = 0;
                CrlLater();
            }
            catch (Exception ex) { DiagLine("carpoolreload: error " + ex.GetType().Name); }
        }

        // The car stood at the lot, everybody was told to get in, and nobody is in it or on the way: the player cancelled the ride.
        // shortcut: per car, not per Sim: with two riders and one cancelled, both are asked again
        static bool CrlDeclined(CarpoolWithDriver car)
        {
            Sim driver = car.Driver;
            InteractionInstance ride = driver == null ? null : driver.CurrentInteraction;
            if (sCrlOffer == null || ride == null || ride.GetType() != sCrlOffer.DeclaringType || sCrlOffer.GetValue(ride) == null || car.Passengers.Length > 0) return false;
            if (Household.ActiveHousehold != null)
                foreach (Sim s in Household.ActiveHousehold.Sims)
                    foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                        if (i is CarpoolManager.GetInCarpool && i.Target == car) return false;
            return true;
        }

        static void CrlLater() { if (sCrlRides.Count > 0) AlarmManager.Global.AddAlarm(5f, TimeUnit.Minutes, CrlCheck, "ts3fixes carpoolreload", AlarmType.NeverPersisted, null); }

        static float CrlHours(float from, float to) { return (to - from + 48f) % 24f; }

        static void CrlCheck()
        {
            try
            {
                sCrlLooks++;
                foreach (CarpoolManager.CarpoolData old in new List<CarpoolManager.CarpoolData>(sCrlRides))
                {
                    if (old.IsOneShot)
                    {
                        if (old.Car != null && !old.Car.HasBeenDestroyed) { if (sCrlLooks >= 6) sCrlRides.Remove(old); continue; }
                        sCrlRides.Remove(old);
                        DiagLine(sCrlLast = "carpoolreload: one-shot " + old.CarType + " is gone, " + CrlArrive(old) + " Sim(s) sent on their own (look " + sCrlLooks + ")");
                        continue;
                    }
                    CarpoolManager.CarpoolData d = CarpoolManager.sScheduledCarpools.Contains(old) ? old : CarpoolManager.sScheduledCarpools.Find(x => x.IsEqualTo(old));
                    if (d == null) { sCrlRides.Remove(old); DiagLine(sCrlLast = "carpoolreload: " + old.CarType + " is no longer planned"); continue; }
                    if (old.Car != null && !old.Car.HasBeenDestroyed && sCrlLooks < 6) continue;   // not lost yet: look again
                    sCrlRides.Remove(old);
                    float travel = d.TravelTimeInMinutes / 60f, start = d.PickupTime - travel, gone = CrlHours(start, SimClock.CurrentTime().Hour), left = CrlHours(start, d.DropoffTime) - gone;
                    string did;
                    if (old.Car != null && !old.Car.HasBeenDestroyed) did = "is still there";
                    else if (d.Car != null && !d.Car.HasBeenDestroyed) did = "was lost by the load, another is on its way";
                    else if (d.RiderDelegate == null) did = "was lost by the load, nobody rides";
                    else if (gone > 12f) did = "was lost by the load, EA's own pickup is still to come";
                    else if (left > travel) { d.PickupSims(); did = "was lost by the load, sent again"; }
                    else did = "was lost by the load, too late for another, " + CrlPush(d) + " Sim(s) sent on their own";
                    sCrlLast = "carpoolreload: " + d.CarType + " " + did + " (" + gone.ToString("0.00") + " h after its start, " + left.ToString("0.00") + " h to the drop-off, look " + sCrlLooks + ")";
                    DiagLine(sCrlLast);
                }
            }
            catch (Exception ex) { sCrlRides.Clear(); DiagLine(sCrlLast = "carpoolreload: error " + ex.GetType().Name + " " + ex.Message); }
            CrlLater();
        }

        static int CrlArrive(CarpoolManager.CarpoolData d)
        {
            OnArrivedDelegate arrived = sCrlArrived.GetValue(d) as OnArrivedDelegate;
            Lot dest = LotManager.GetLot(d.DestLotId);
            int n = 0;
            if (arrived == null || dest == null) return n;
            foreach (Sim s in sCrlOneShots[d])
            {
                if (s == null || s.HasBeenDestroyed || s.LotCurrent == dest) continue;
                // school and the chaperone's wait for the bus end with this reason, as when the bus comes; a trip that still runs ends by itself
                if (FieldTripSituation.GetFieldTripSituation(s) != null && !(s.CurrentInteraction is FieldTripSituation.RabbitHoleFieldTrip)) s.AddExitReason(ExitReason.StageComplete);
                if (arrived(s, dest, false)) n++;
            }
            return n;
        }

        static int CrlPush(CarpoolManager.CarpoolData d)
        {
            int n = 0;
            foreach (Sim s in d.RiderDelegate(LotManager.GetLot(d.StartLotId), LotManager.GetLot(d.DestLotId), false))
            {
                Career c = s.School != null && s.School.PickUpCarpool == d ? s.School : s.OccupationAsCareer;
                if (c == null || c.PickUpCarpool != d || c.IsAtWork || !c.IsAllowedToWork()   // a ride home: EA sends the Sim itself
                    || s.InteractionQueue.HasInteractionOfType(GoToSchoolInRabbitHole.Singleton) || s.InteractionQueue.HasInteractionOfType(WorkInRabbitHole.Singleton)) continue;
                InteractionInstance go = c.CreateWorkInteractionInstance();
                if (go != null && s.InteractionQueue.Add(go)) n++;
            }
            return n;
        }

        // Check: reflect_call Ts3Fixes.Fixes.CarpoolReloadState
        public static string CarpoolReloadState() { return sCrlLast; }
    }
}
