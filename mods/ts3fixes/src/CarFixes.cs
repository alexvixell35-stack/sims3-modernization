using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Rewards;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Cars of the base game (docs/9302). Eleven switches, all ON by default. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   caridlesound      [80060-80062] the engine idles with sound on every trip, not only on the first one
    //   carprefinventory  [80063-80065] "Set as preferred" also for a car in the inventory
    //   carvisitwith      [80066-80068] "Visit Lot With..." also for a car in the inventory
    //   carschoolnull     [80069-80071] the menu of a car, bike or broom opens for a student whose school has no building
    //   oppworkplacenull  [80072-80074] opportunities at or away from the workplace are looked up without an error when there is none
    //   ecocarpool        [80075-80077] an eco-friendly Sim with company in the car is not told off for driving alone
    //   forcecardist      [80078-80080] the shortest trip by car goes back to the world's value also after an error
    //   svcleavenow       [80081-80083] a service Sim who is done walks to the car at once; the wait before driving off is spent in it
    //   svcarrivesmooth   [80084-80086] a service car or bus in view finishes its drive in place of jumping to the curb
    //   npcteencab        [80087-80089] an unseen teen without a licence gets the cab without a driver that other NPCs get
    //   labortrip         [80090-80092] the first contraction waits until the car ride is over
    public static partial class Fixes
    {
        const int kCarSound = 80060, kCarPref = 80063, kCarVisit = 80066, kCarSchool = 80069, kCarOpp = 80072, kCarEco = 80075, kCarDist = 80078, kCarLeave = 80081, kCarArrive = 80084, kCarCab = 80087, kCarLabor = 80090;
        const BindingFlags kCarAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). CarDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool CarTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void CarDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool CarHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sCarHandle = typeof(Vehicle).GetField("mIdleAudioHandle", kCarAll), sCarJob = typeof(CareerManager).GetField("mJob", kCarAll), sCarOnWay = typeof(CarNpcManager).GetField("mTeleportCarHelpers", kCarAll);
        static readonly Type sCarVisitDef = typeof(CarOwnable.VisitLotWith).GetNestedType("Definition", kCarAll), sCarWorkDef = typeof(CarOwnable).GetNestedType("GoToWorkOrSchoolProxy", kCarAll),
            sCarPort = typeof(Teleporter).GetNestedType("TeleportToWorkOrSchool", kCarAll), sCarHelper = typeof(CarNpcManager).GetNestedType("TeleportCarHelper", kCarAll), sCarPain = typeof(Pregnancy).GetNestedType("HaveContraction", kCarAll);
        static readonly MethodInfo sCarLots = typeof(CarOwnable).GetMethod("GetValidResidentialLots", kCarAll), sCarSet = sCarHelper != null ? sCarHelper.GetMethod("Callback", kCarAll) : null;
        static readonly FieldInfo sCarGuid = sCarHelper != null ? sCarHelper.GetField("mCarGuid", kCarAll) : null;
        static Type CarDef(Type t) { return t != null ? t.GetNestedType("Definition", kCarAll) : null; }

        static void ApplyCarFixes()
        {
            if (ShortcutOn("caridlesound") && CarHave("caridlesound", sCarHandle, "Vehicle.mIdleAudioHandle"))
                Patch(typeof(Vehicle), "IdleAudio", new Type[] { typeof(bool) }, typeof(CarSoundHook), "IdleHook", "IdleOrig");
            if (ShortcutOn("carprefinventory"))
                Patch(typeof(CarOwnable), "OnStartup", Type.EmptyTypes, typeof(CarPrefHook), "StartHook", "StartOrig");
            if (ShortcutOn("carvisitwith") && CarHave("carvisitwith", sCarVisitDef, "VisitLotWith.Definition") && CarHave("carvisitwith", sCarLots, "GetValidResidentialLots"))
                Patch(sCarVisitDef, "Test", null, typeof(CarVisitHook), "TestHook", "TestOrig");
            if (ShortcutOn("carschoolnull") && CarHave("carschoolnull", CarDef(sCarWorkDef), "GoToWorkOrSchoolProxy.Definition"))
            {
                Patch(CarDef(sCarWorkDef), "AddInteractions", null, typeof(CarMenuHook), "MenuHook", "MenuOrig");
                if (CarHave("carschoolnull", CarDef(sCarPort), "TeleportToWorkOrSchool.Definition")) Patch(CarDef(sCarPort), "Test", null, typeof(CarPortHook), "TestHook", "TestOrig");
            }
            if (ShortcutOn("oppworkplacenull") && CarHave("oppworkplacenull", sCarJob, "CareerManager.mJob"))
                Patch(typeof(OpportunityManager), "GetSetupObject", null, typeof(CarOppHook), "SetupHook", "SetupOrig");
            if (ShortcutOn("ecocarpool"))
                Patch(typeof(Vehicle), "OnCarEntered", new Type[] { typeof(Sim) }, typeof(CarEcoHook), "EnterHook", "EnterOrig");
            if (ShortcutOn("forcecardist"))
                Patch(typeof(DriveToLotInServiceCar), "Run", Type.EmptyTypes, typeof(CarDistHook), "RunHook", "RunOrig");
            if (ShortcutOn("svcleavenow"))
                Patch(typeof(CarNpcManager), "DriveAwayInNpcCar", new Type[] { typeof(CarNpc), typeof(Sim), typeof(Lot) }, typeof(CarAwayHook), "AwayHook", "AwayOrig");
            if (ShortcutOn("svcarrivesmooth") && CarHave("svcarrivesmooth", sCarSet, "TeleportCarHelper.Callback") && CarHave("svcarrivesmooth", sCarGuid, "TeleportCarHelper.mCarGuid") && CarHave("svcarrivesmooth", sCarOnWay, "mTeleportCarHelpers"))
            {
                Patch(sCarHelper, "Callback", Type.EmptyTypes, typeof(CarSetHook), "SetHook", "SetOrig");
                Patch(typeof(CarNpcManager), "DriveFromPointToMatrixWithinTime", new Type[] { typeof(CarNpc), typeof(Vector3), typeof(Matrix44), typeof(float) }, typeof(CarTimeHook), "TimeHook", "TimeOrig");
            }
            if (ShortcutOn("npcteencab"))
                Patch(typeof(Sim), "GetNpcVehicle", Type.EmptyTypes, typeof(CarCabHook), "CabHook", "CabOrig");
            if (ShortcutOn("labortrip") && CarHave("labortrip", CarDef(sCarPain), "HaveContraction.Definition"))
                Patch(CarDef(sCarPain), "Test", null, typeof(CarLaborHook), "TestHook", "TestOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // May a late car drive on? It must be on the way, in view, not on an emergency, and within one more travel time.
        internal static bool CarDriveOn(bool onWay, bool routing, bool seen, bool siren, float now, float until) { return onWay && routing && seen && !siren && now < until; }

        // Is a kept sound handle one that plays? 0 = no sound yet; a handle this session did not start is left over from a save.
        internal static bool CarStale(uint kept, bool startedHere) { return kept != 0u && !startedHere; }

        // ---- caridlesound ------------------------------------------------------------------------------------------------

        static readonly Dictionary<ObjectGuid, uint> sCarPlays = new Dictionary<ObjectGuid, uint>();

        public class CarSoundHook
        {
            public void IdleHook(bool enable)
            {
                Vehicle v = (Vehicle)(object)this;
                uint had = 0u;
                try
                {
                    had = (uint)sCarHandle.GetValue(v);
                    uint here;
                    if (enable && CarStale(had, sCarPlays.TryGetValue(v.ObjectId, out here) && here == had) && CarTry("caridlesound", kCarSound))
                    {
                        sCarHandle.SetValue(v, 0u);
                        had = 0u;
                        CarDone((uint)sCarHandle.GetValue(v) == 0u, kCarSound);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCarSound + 2]++; }
                IdleOrig(enable);
                try
                {
                    if (enable)
                    {
                        uint now = (uint)sCarHandle.GetValue(v);
                        if (now == 0u || now == had) return;
                        if (sCarPlays.Count > 512) sCarPlays.Clear();
                        sCarPlays[v.ObjectId] = now;
                    }
                    else if (had != 0u)
                    {
                        sCarPlays.Remove(v.ObjectId);
                        if (!CarTry("caridlesound", kCarSound)) return;
                        sCarHandle.SetValue(v, 0u);  // EA stops the sound and keeps the handle, and starts only without one
                        CarDone((uint)sCarHandle.GetValue(v) == 0u, kCarSound);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCarSound + 2]++; }
            }
            public void IdleOrig(bool enable) { }
        }

        // ---- carprefinventory --------------------------------------------------------------------------------------------

        public class CarPrefHook
        {
            public void StartHook()
            {
                StartOrig();
                try
                {
                    if (!CarTry("carprefinventory", kCarPref)) return;
                    ((GameObject)(object)this).AddInventoryInteraction(CarOwnable.SetOwner.Singleton);
                    CarDone(true, kCarPref);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCarPref + 2]++; }
            }
            public void StartOrig() { }
        }

        // ---- carvisitwith ------------------------------------------------------------------------------------------------

        delegate ICollection<Lot> CarLotsFn(Sim actor);

        public class CarVisitHook
        {
            public bool TestHook(Sim a, IOwnableVehicle target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback)) return true;
                try
                {
                    // EA counts who is on the lot of the car; a car in a pocket is on none. VisitCommunityLotWith asks for the lot of the Sim.
                    if (a == null || a.Household == null || target == null || !target.InInventory || target is Stroller || a.IsInGroupingSituation() || a.LotCurrent == null || a.LotCurrent == target.LotCurrent || !a.Inventory.Contains(target)) return false;
                    int n = 0;
                    foreach (Sim s in a.Household.Sims) if (s.LotCurrent == a.LotCurrent) n++;
                    if (n < 2 || ((CarLotsFn)Bind(typeof(CarLotsFn), null, sCarLots))(a).Count == 0) return false;
                    if (!a.CanUseVehicleRightNow(target, ref greyedOutTooltipCallback) || !CarTry("carvisitwith", kCarVisit)) return false;
                    CarDone(true, kCarVisit);
                    return true;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCarVisit + 2]++; }
                return false;
            }
            public bool TestOrig(Sim a, IOwnableVehicle target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        // ---- carschoolnull -----------------------------------------------------------------------------------------------

        static bool CarNoSchool(Sim a) { return a != null && a.SimDescription != null && a.SimDescription.CareerManager != null && a.School != null && a.School.CareerLoc == null; }

        public class CarMenuHook
        {
            public void MenuHook(InteractionObjectPair iop, Sim actor, IOwnableVehicle target, List<InteractionObjectPair> results)
            {
                CareerManager m = null;
                School school = null;
                try
                {
                    if (CarNoSchool(actor) && target != null && target.CanBeUsedBy(actor, false) && CarTry("carschoolnull", kCarSchool))
                    {
                        m = actor.SimDescription.CareerManager;
                        school = actor.School;
                        m.School = null;  // for this call only, it does not yield: EA's method then goes on with the job
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCarSchool + 2]++; }
                try { MenuOrig(iop, actor, target, results); }
                finally { if (school != null) { m.School = school; CarDone(m.School == school, kCarSchool); } }
            }
            public void MenuOrig(InteractionObjectPair iop, Sim actor, IOwnableVehicle target, List<InteractionObjectPair> results) { }
        }

        public class CarPortHook
        {
            // the teleporter offers the way to a school without a building and then fails
            public bool TestHook(Sim a, Teleporter target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (!TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback)) return false;
                try
                {
                    FieldInfo work = GetType().GetField("mbWork", kCarAll);
                    if (work == null || (bool)work.GetValue(this) || !CarNoSchool(a) || !CarTry("carschoolnull", kCarSchool)) return true;
                    CarDone(true, kCarSchool);
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCarSchool + 2]++; }
                return true;
            }
            public bool TestOrig(Sim a, Teleporter target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        // ---- oppworkplacenull --------------------------------------------------------------------------------------------

        public class CarOppHook
        {
            public GameObject SetupHook(Opportunity toAdd, Sim Actor, OpportunityTargetTypes setupType, string setupData, ref object setupCustomObject)
            {
                CareerManager m = null;
                School school = null;
                Occupation job = null;
                try
                {
                    if (setupData != null && setupData.IndexOf("Workplace", StringComparison.Ordinal) >= 0 && Actor != null && Actor.SimDescription != null && Actor.SimDescription.CareerManager != null)
                    {
                        bool noSchool = CarNoSchool(Actor), noJob = Actor.Occupation != null && Actor.Occupation.CareerLoc == null;  // every active career and self-employed Sim
                        if ((noSchool || noJob) && CarTry("oppworkplacenull", kCarOpp))
                        {
                            m = Actor.SimDescription.CareerManager;
                            // for this call only, it does not yield: EA's own tests for a Sim without school or job then answer
                            if (noSchool) { school = Actor.School; m.School = null; }
                            if (noJob) { job = Actor.Occupation; sCarJob.SetValue(m, null); }
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCarOpp + 2]++; }
                try { return SetupOrig(toAdd, Actor, setupType, setupData, ref setupCustomObject); }
                finally
                {
                    if (school != null) m.School = school;
                    if (job != null) sCarJob.SetValue(m, job);
                    if (school != null || job != null) CarDone((school == null || m.School == school) && (job == null || m.Occupation == job), kCarOpp);
                }
            }
            public GameObject SetupOrig(Opportunity toAdd, Sim Actor, OpportunityTargetTypes setupType, string setupData, ref object setupCustomObject) { return null; }
        }

        // ---- ecocarpool --------------------------------------------------------------------------------------------------

        public class CarEcoHook
        {
            // EA decides at the door, from a list of orders. Here the second rider decides: the moodlets are paused until they get out.
            public void EnterHook(Sim s)
            {
                EnterOrig(s);
                try
                {
                    Car car = (object)this as Car;
                    if (car == null) return;
                    List<Sim> aboard = new List<Sim>();
                    foreach (Sim o in car.Occupants) if (o != null && o.BuffManager != null && o.TraitManager != null && !CarNpcManager.Singleton.NpcDriversManager.IsNpcDriver(o)) aboard.Add(o);
                    if (aboard.Count < 2) return;
                    foreach (Sim o in aboard)
                    {
                        if (!o.TraitManager.HasElement(TraitNames.EnvironmentallyConscious)) continue;
                        BuffInstance b = o.BuffManager.GetElement(BuffNames.WastingNaturalResources);
                        if (b == null || !b.mTimeoutPaused || b.BuffOrigin != Origin.FromDrivingAlone || !CarTry("ecocarpool", kCarEco)) continue;
                        o.BuffManager.RemoveElement(BuffNames.WastingNaturalResources);
                        o.BuffManager.AddElementPaused(BuffNames.Carpooling, Origin.FromCarpooling);
                        CarDone(!o.BuffManager.HasElement(BuffNames.WastingNaturalResources), kCarEco);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCarEco + 2]++; }
            }
            public void EnterOrig(Sim s) { }
        }

        // ---- forcecardist ------------------------------------------------------------------------------------------------

        public class CarDistHook
        {
            public bool RunHook()
            {
                bool ended = false;
                try
                {
                    bool r = RunOrig();
                    ended = true;
                    return r;
                }
                finally
                {
                    // EA sets the shortest trip by car to 10 m around one plan, for the whole town, and back after it
                    if (!ended && CarTry("forcecardist", kCarDist))
                    {
                        Route.SetMinimumDistanceForCarTravel(Car.GetWorldDrivingMinimumDistance());
                        CarDone(true, kCarDist);
                    }
                }
            }
            public bool RunOrig() { return false; }
        }

        // ---- svcleavenow -------------------------------------------------------------------------------------------------

        // Somebody is still on the way into this car.
        static bool CarAwaits(CarNpc car)
        {
            foreach (Sim s in new List<Sim>(car.ReferenceList))
            {
                GetInCarPassenger g = s != null && !s.HasBeenDestroyed ? s.CurrentInteraction as GetInCarPassenger : null;
                if (g != null && g.Target == car && (s.Posture == null || s.Posture.Container != car)) return true;
            }
            return false;
        }

        public class CarAwayHook
        {
            public bool AwayHook(CarNpc carNpc, Sim serviceSim, Lot lot)
            {
                try
                {
                    if (carNpc != null && serviceSim != null && serviceSim.Posture != null && serviceSim.Posture.Container != carNpc && CarNpcManager.kWaitTimeBeforeDrivingOff > 0f && CarTry("svcleavenow", kCarLeave))
                    {
                        // EA waits first and walks then. The wait (time for others to get in and out) follows in EA's method, with the driver seated.
                        bool seated = carNpc.RouteToAndGetIn(serviceSim, true);
                        float t = SimClock.ElapsedTime(TimeUnit.Minutes);
                        while (seated && !serviceSim.HasExitReason(ExitReason.Canceled) && SimClock.ElapsedTime(TimeUnit.Minutes) - t < CarpoolManager.kExtraMinutesToWait && CarAwaits(carNpc)) Simulator.Sleep(5u);
                        if (seated) CarDone(serviceSim.Posture.Container == carNpc, kCarLeave);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCarLeave + 2]++; }
                return AwayOrig(carNpc, serviceSim, lot);
            }
            public bool AwayOrig(CarNpc carNpc, Sim serviceSim, Lot lot) { return false; }
        }

        // ---- svcarrivesmooth ---------------------------------------------------------------------------------------------

        static readonly Dictionary<ObjectGuid, float> sCarTravel = new Dictionary<ObjectGuid, float>(), sCarUntil = new Dictionary<ObjectGuid, float>();

        static bool CarOnWay(object helper)
        {
            System.Collections.IList l = CarNpcManager.Singleton != null ? sCarOnWay.GetValue(CarNpcManager.Singleton) as System.Collections.IList : null;
            return l != null && l.Contains(helper);
        }

        // asks again after a sim-minute; nothing to do when the drive has ended by then
        sealed class CarLater
        {
            public object Helper;
            public void Again() { if (CarOnWay(Helper)) ((AlarmTimerCallback)Bind(typeof(AlarmTimerCallback), Helper, sCarSet))(); }
        }

        public class CarSetHook
        {
            public void SetHook()
            {
                try
                {
                    ObjectGuid id = (ObjectGuid)sCarGuid.GetValue(this);
                    Car car = GameObject.GetObject<Car>(id);
                    float travel, until, now = SimClock.ElapsedTime(TimeUnit.Minutes);
                    if (car != null && car.RoutingComponent != null && sCarTravel.TryGetValue(id, out travel))
                    {
                        bool first = !sCarUntil.TryGetValue(id, out until);
                        if (first) until = now + travel;
                        if (CarDriveOn(CarOnWay(this), car.RoutingComponent.IsRouting, car.InWorld && World.IsObjectOnScreen(id), car is CarServiceWithSiren || car is SirenEnabledVehicle, now, until) && CarTry("svcarrivesmooth", kCarArrive))
                        {
                            sCarUntil[id] = until;
                            CarLater l = new CarLater();
                            l.Helper = this;
                            AlarmHandle h = AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, l.Again, "Late car", AlarmType.NeverPersisted, car);
                            if (first) CarDone(h != AlarmHandle.kInvalidHandle, kCarArrive);
                            if (h != AlarmHandle.kInvalidHandle) return;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCarArrive + 2]++; }
                SetOrig();
            }
            public void SetOrig() { }
        }

        public class CarTimeHook
        {
            public bool TimeHook(CarNpc carService, Vector3 startPoint, Matrix44 targetMat, float travelTimeInMinutes)
            {
                ObjectGuid id = carService != null ? carService.ObjectId : ObjectGuid.InvalidObjectGuid;
                sCarUntil.Remove(id);
                sCarTravel[id] = travelTimeInMinutes;
                try { return TimeOrig(carService, startPoint, targetMat, travelTimeInMinutes); }
                finally { sCarTravel.Remove(id); sCarUntil.Remove(id); }
            }
            public bool TimeOrig(CarNpc carService, Vector3 startPoint, Matrix44 targetMat, float travelTimeInMinutes) { return false; }
        }

        // ---- npcteencab --------------------------------------------------------------------------------------------------

        public class CarCabHook
        {
            public Vehicle CabHook()
            {
                try
                {
                    Sim s = (Sim)(object)this;
                    if (!IsPlayerSim(s) && !s.SimDescription.CanDrive && !Vehicle.WorldHasSpecialCarRules(GameUtils.GetCurrentWorld()) && !World.IsObjectOnScreen(s.ObjectId) && CarTry("npcteencab", kCarCab))
                    {
                        Vehicle v = CarNpcManager.Singleton.CreateNpcCar(CarNpcManager.NpcCars.Taxi);  // EA's cab for every other NPC
                        CarDone(v != null, kCarCab);
                        if (v != null) return v;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCarCab + 2]++; }
                return CabOrig();
            }
            public Vehicle CabOrig() { return null; }
        }

        // ---- labortrip ---------------------------------------------------------------------------------------------------

        public class CarLaborHook
        {
            // The first contraction outranks every order: it ends the ride in the middle of the road and the order with it. EA asks for the
            // next one every 5 minutes as soon as she has nothing to do, so the pain comes when she has arrived. The birth itself is not held back.
            public bool TestHook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                bool r = TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
                try
                {
                    if (!r || a == null || !(a.Posture is SittingInVehicle || a.Posture is SittingInBoat) || !CarTry("labortrip", kCarLabor)) return r;
                    CarDone(true, kCarLabor);
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCarLabor + 2]++; }
                return r;
            }
            public bool TestOrig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }
    }
}
