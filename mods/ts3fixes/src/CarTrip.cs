using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Routing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/693 cartrip / cartriplog: an NPC's car drive that nobody can see is ended at its planned end, mid-trip.
    //
    // Where: VehicleFollowSubPathRouteAction.PerformAction (RouteSources.cs VehicleLegHook, the existing swap; no new patch).
    // GetInVehicleRouteAction has spawned or fetched the car (Sim.GetVehicle), placed it at the leg start, seated the Sim and
    // inserted this action, whose routing object is the car. At its start the drive is tracked (CtBegin); a pass every
    // kCarTripCheckMin sim-minutes (an alarm, NeverPersisted) asks camsafe about every tracked drive. A drive that is unseen
    // with at least kCarTripMinM metres of the leg left is ended through EA's own call, FollowRouteAction.Kill(Success,
    // kStop_Hard) (what RoutingComponent.KillRoute(true) does): the steering stops, PostRoute runs as for any finished drive
    // (OnRouteFinished, the car-sequence events canes / backpacks / GoHereWith listen to), PerformRoute returns
    // ContinueAndPopPath. Back in the hook (CtAfter, the Sim's own task) the car is set at the leg's planned end, facing the
    // way the plan has it stop, with Car.PlaceAt (the call EA's get-in uses to put a car on the road). DoRoute then pops the
    // leg and pushes the next path: the Sim gets out through EA's GetOutOfVehicle at the curb the plan picked, EA releases
    // or keeps the car (an NPC car / taxi is released and destroyed, a taxi's pool driver drives off through
    // DriveOffscreenAndRelease, an owned car stays), and the Sim walks EA's planned last path to the lot. The end state is
    // EA's arrival, only minutes earlier.
    //
    // Camera: each pass decides through camsafe's CsDecideRider (CamSafe.cs: CsDecide's NPC rule for a Sim seated in a
    // vehicle; camsafe off = TownieUnseen's old camera test, UcOnScreen + FarFromViewers): the Sim (where the car is), the car
    // off screen, the leg end and the route end away from every viewer. Before the car is moved, CsSnap(sim, leg end): with
    // camsafe on, the Sim or the end came into view since the decision, so the move happens behind a fade (counted).
    //
    // Scope (CarTripCore.Track): a human NPC (never household or selected: IsPlayerSim) driving a Car: an NPC car, a taxi with
    // EA's pool driver, an NPC's owned car. Not: bicycles, UFOs, carpools / limos / school buses (CarpoolWithDriver: they serve
    // household Sims), service cars (CarService), moving vans, driverless traffic (unseentraffic's), a Sim created by a service,
    // a car with any other rider than a pool driver, a Sim with followers or in a GoHereWith group, a car-only route (no walk
    // after the leg). Each pass: the car, the leg end and the route end off the active lot and the active household's lot.
    //
    // cartriplog alone = compare mode: tracks the same drives, counts what it would cut and measures every tracked drive
    // (real s, sim-minutes, metres, concurrent drives, car spawn time in Sim.GetVehicle); behaviour unchanged.
    // Not touched: motives, the interaction, EA's car pools, saves (the table is not saved: a load starts it empty).
    // Counters 4960-4979 (registry). Check: CarTripCheck result | run.
    public static partial class Fixes
    {
        const int kCtLegs = 4960, kCtNotCar = 4961, kCtClass = 4962, kCtRiders = 4963, kCtNoWalk = 4964, kCtTracked = 4965,
            kCtChecks = 4966, kCtShort = 4967, kCtActiveLot = 4968, kCtSeen = 4969, kCtWould = 4970, kCtCut = 4971, kCtPlaced = 4972,
            kCtKillLost = 4973, kCtLateSeen = 4974, kCtSkippedM = 4975, kCtDriveS = 4976, kCtDriveMin10 = 4977, kCtDriven = 4978,
            kCtErrors = 4979;
        const int kCtMax = 64;

        sealed class CtDrive
        {
            public Sim Sim; public Vehicle Car; public FollowRouteAction Act; public Route R;
            public Vector3 End, Dir, RouteEnd;
            public float LegM, SimMin0; public int T0, Passes; public bool Done, Cut;
        }

        static readonly Dictionary<FollowRouteAction, CtDrive> sCtDrives = new Dictionary<FollowRouteAction, CtDrive>();
        static readonly List<CtDrive> sCtPass = new List<CtDrive>();
        static readonly Dictionary<ulong, int> sCtAudit = new Dictionary<ulong, int>();  // Sim id -> real ms of the move
        static readonly List<ulong> sCtAuditDone = new List<ulong>();
        static AlarmHandle sCtAlarm = AlarmHandle.kInvalidHandle;
        static AlarmManager sCtAlarmOwner;
        static bool sCtAny;  // cartrip or cartriplog, read at each drive start (VlGetVehicleHook's spawn timing reads it too)
        // side statistics (not counters): spawns, spawn us, metres driven, would at the first pass / later, concurrent drives
        // summed over passes, passes with drives, snaps, household car legs, hook us
        static long sCtSpawns, sCtSpawnUs, sCtDrivenM, sCtWouldFirst, sCtWouldLater, sCtConc, sCtPasses, sCtSnapped, sCtHhLegs, sCtHookUs;
        static string sCtLast = "", sCtLastError = "";
        static readonly long[] sCtLostRes = new long[6];  // lost kills by EA's ActionResult (Terminate, Continue, PopPath, PopPathAndReplan, FollowPath, Restart)
        static long sCtLostGone, sCtLostOff, sCtLostNoParent;
        // docs/693 §5.3 lockguard: drives of a Sim with a FailedBecauseDestinationPortalLocked plan in the last kCtLockMin
        // sim-minutes are left to EA (the drive keeps EA's spacing between its retries). Side statistics: drives kept,
        // locked plan fails of NPCs seen (humans / pets), of them by a Sim cut / a pet whose household had a cut in the last
        // kCtLockMin sim-minutes, lines written.
        const float kCtLockMin = 30f;
        const int kCtLockLines = 300;
        static long sCtLockKept, sCtLockFails, sCtLockFailsPet, sCtLockAfterCut, sCtLockPetAfterCut, sCtLockLines;
        static readonly Dictionary<ulong, float> sCtCutSim = new Dictionary<ulong, float>();  // SimDescriptionId -> sim-min of its last cut
        static readonly Dictionary<ulong, float> sCtCutHh = new Dictionary<ulong, float>();   // household id -> sim-min of a member's last cut

        static void CtError(Exception e)
        {
            sCtLastError = e.GetType().Name + ": " + e.Message;
            if (PatchCounters()[kCtErrors]++ < 5) DiagLine("cartrip: error " + sCtLastError + " " + e.StackTrace);
        }

        // VehicleLegHook, before EA's PerformAction. Null = not tracked.
        static CtDrive CtBegin(FollowSubPathRouteAction act, Route r)
        {
            sCtAny = ShortcutOn("cartrip") || ShortcutOn("cartriplog");
            if (!sCtAny) return null;
            uint t = SrcNowUs();
            try
            {
                Vehicle car = act.RoutingObject as Vehicle;
                Sim sim = act.AssociatedSim;
                if (sim == null || car == null || r == null || sim.HasBeenDestroyed || !sim.IsHuman) return null;
                if (IsPlayerSim(sim)) { sCtHhLegs++; return null; }
                int[] c = PatchCounters();
                c[kCtLegs]++;
                bool isCar = car is Car && !(car is CarUFO);
                bool classOk = isCar && !(car is CarpoolWithDriver) && !(car is CarService) && !(car is CarNpcWithNoDriver) && !(car is CarMovingVanWithDriver)
                    && sim.SimDescription != null && sim.SimDescription.CreatedByService == null;
                uint n = r.GetNumPaths();
                uint p0 = n > 0 ? (uint)r.GetPathData(0).PathType : 0u;
                int v = CarTripCore.Track(isCar, classOk, CtRidersOk(sim, car), p0, n);
                if (v != CarTripCore.kTrack)
                {
                    c[v == CarTripCore.kNotCar ? kCtNotCar : v == CarTripCore.kCarClass ? kCtClass : v == CarTripCore.kRiders ? kCtRiders : kCtNoWalk]++;
                    return null;
                }
                CtDrive d = new CtDrive();
                d.Sim = sim; d.Car = car; d.Act = act; d.R = r;
                r.GetPathEndPoint(0, ref d.End);
                r.GetPathEndDirection(0, ref d.Dir);
                r.GetPathEndPoint(n - 1, ref d.RouteEnd);
                d.LegM = r.GetPathLength(0);
                d.T0 = System.Environment.TickCount;
                d.SimMin0 = SimClock.ElapsedTime(TimeUnit.Minutes);
                if (!BuValid(d.End)) { c[kCtNoWalk]++; return null; }
                if (sCtDrives.Count >= kCtMax) CtSweep();
                if (sCtDrives.Count >= kCtMax) return null;
                sCtDrives[act] = d;
                c[kCtTracked]++;
                CtEnsureAlarm();
                return d;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { CtError(e); return null; }
            finally { sCtHookUs += unchecked(SrcNowUs() - t); }
        }

        // Only the Sim and EA's pool drivers aboard; no followers, no GoHereWith group (as alibiwalk).
        static bool CtActiveLot(Lot l) { return l != null && !l.IsWorldLot && (l == LotManager.ActiveLot || l == Household.ActiveHouseholdLot); }

        static bool CtRidersOk(Sim sim, Vehicle car)
        {
            NpcDriversManager pool = CarNpcManager.Singleton != null ? CarNpcManager.Singleton.NpcDriversManager : null;
            foreach (Sim o in car.Occupants)
                if (o != null && o != sim && (pool == null || !pool.IsNpcDriver(o) || IsPlayerSim(o))) return false;
            InteractionInstance inst = sim.CurrentInteraction;
            List<Sim> fol = inst is Sims3.Gameplay.Abstracts.RabbitHole.IRabbitHoleFollowers ? ((Sims3.Gameplay.Abstracts.RabbitHole.IRabbitHoleFollowers)inst).SimFollowers
                : inst is GoHome ? ((GoHome)inst).SimFollowers : inst is GoToLot ? ((GoToLot)inst).Followers : null;
            if ((fol != null && fol.Count > 0) || (inst != null && inst.PartOfGoHereSituation)) return false;
            return sim.Autonomy != null && sim.Autonomy.SituationComponent != null && !sim.Autonomy.SituationComponent.InSituationOfType(typeof(GoHereWithSituation));
        }

        // VehicleLegHook, after EA's PerformAction, in the Sim's task: the cut drive's car is set at the leg end.
        static RouteAction.ActionResult CtAfter(CtDrive d, RouteAction.ActionResult res)
        {
            sCtDrives.Remove(d.Act);
            int[] c = PatchCounters();
            try
            {
                if (!d.Cut)
                {
                    if (res == RouteAction.ActionResult.ContinueAndPopPath || res == RouteAction.ActionResult.ContinueAndPopPathAndReplan)
                    {
                        c[kCtDriven]++;
                        c[kCtDriveS] += unchecked(System.Environment.TickCount - d.T0) / 1000;
                        c[kCtDriveMin10] += (int)((SimClock.ElapsedTime(TimeUnit.Minutes) - d.SimMin0) * 10f);
                        sCtDrivenM += (long)d.LegM;
                    }
                    return res;
                }
                // why a kill is lost, as plain numbers
                bool notPlace = !CarTripCore.Placeable((int)res), gone = d.Car.HasBeenDestroyed || d.Sim.HasBeenDestroyed;
                float simOff = gone ? -1f : (d.Sim.Position - d.End).Length();
                bool off = !gone && d.Sim.Parent != d.Car && !(simOff <= kCtNearEndM);
                if (notPlace || gone || off)
                {
                    int ri = (int)res;
                    if (ri >= 0 && ri < sCtLostRes.Length) sCtLostRes[ri]++;
                    if (gone) sCtLostGone++;
                    if (off) { sCtLostOff++; if (d.Sim.Parent == null) sCtLostNoParent++; }
                    c[kCtKillLost]++;
                    return res;
                }
                if (d.Sim.Parent == d.Car) { if ((d.Car.Position - d.End).Length() > 1f) CtPlace(d); sCtEndSeated++; }
                else sCtEndOut++;  // EA's stop got the Sim out beside the car, at the leg end
                c[kCtPlaced]++;
                if (sCtAudit.Count < 128) sCtAudit[d.Sim.ObjectId.Value] = System.Environment.TickCount;
                sCtLast = d.Sim.FullName + ": drive ended " + (int)(d.End - d.Car.Position).Length() + " m from its end, set at " + BuAt(d.End) + " (" + d.Car.GetType().Name + ")";
            }
            catch (ResetException) { throw; }
            catch (Exception e) { CtError(e); }
            return res;
        }

        const float kCtNearEndM = 15f;  // a Sim out of the car this close to the leg end is where EA's get-out would set it
        static long sCtEndSeated, sCtEndOut;

        // The car (and the seated Sim) set at the leg end, facing the planned stop direction: Car.PlaceAt, EA's get-in call.
        // With camsafe on, a Sim or end that came into view since the decision gets the move behind a fade (CsSnap).
        static void CtPlace(CtDrive d)
        {
            Vector3 dir = d.Dir;
            dir.y = 0f;
            if (dir.LengthSqr() < 1e-4f) dir = d.Car.ForwardVector;
            bool snap = CsSnap(d.Sim, d.End);
            if (snap) { sCtSnapped++; d.Car.FadeOut(false, false, 0.3f); }
            d.Car.PlaceAt(d.End, dir, d.Sim);
            if (snap) d.Car.FadeIn(false, 0.3f);
        }

        static void CtEnsureAlarm()
        {
            AlarmManager g = AlarmManager.Global;
            if (g == null || (sCtAlarm != AlarmHandle.kInvalidHandle && ReferenceEquals(sCtAlarmOwner, g))) return;
            sCtDrives.Clear(); sCtAudit.Clear();  // a new world's alarm manager: the old world's drives are gone
            sCtAlarmOwner = g;
            float m = Instantiator.kCarTripCheckMin > 0.05f ? Instantiator.kCarTripCheckMin : 0.05f;
            sCtAlarm = g.AddAlarmRepeating(m, TimeUnit.Minutes, delegate { CtPass(); }, m, TimeUnit.Minutes, "Ts3Fixes.CarTrip", AlarmType.NeverPersisted, null);
        }

        // Drop drives whose Sim task never came back (a reset, a delete): no longer the Sim's current route action.
        static void CtSweep()
        {
            sCtPass.Clear();
            foreach (CtDrive d in sCtDrives.Values) if (!CtCurrent(d)) sCtPass.Add(d);
            foreach (CtDrive d in sCtPass) sCtDrives.Remove(d.Act);
            sCtPass.Clear();
        }

        static bool CtCurrent(CtDrive d)
        {
            return d.Sim != null && !d.Sim.HasBeenDestroyed && d.Car != null && !d.Car.HasBeenDestroyed && d.Sim.RoutingComponent != null
                && d.Sim.RoutingComponent.GetCurrentRouteAction() == d.Act && d.Act.RouteKillType == FollowRouteAction.KillType.None;
        }

        static void CtPass()
        {
            if (sCtDrives.Count == 0 && sCtAudit.Count == 0) return;
            bool act = ShortcutOn("cartrip");
            int[] c = PatchCounters();
            try
            {
                CtAuditPass();
                sCtPass.Clear();
                sCtPass.AddRange(sCtDrives.Values);
                if (sCtPass.Count > 0) { sCtConc += sCtPass.Count; sCtPasses++; }
                foreach (CtDrive d in sCtPass)
                {
                    bool cur = CtCurrent(d);
                    if (!cur) { if (!d.Cut) sCtDrives.Remove(d.Act); continue; }
                    c[kCtChecks]++;
                    float left = d.R.GetPathDistanceRemaining(0);
                    if (!(left > 0f) || left > d.LegM + 1f) left = (d.End - d.Car.Position).Length();
                    bool lot = false, unseen = false;
                    if (!d.Done && left >= Instantiator.kCarTripMinM)
                    {
                        lot = CtActiveLot(LotManager.GetLotAtPoint(d.Car.Position)) || CtActiveLot(LotManager.GetLotAtPoint(d.End)) || CtActiveLot(LotManager.GetLotAtPoint(d.RouteEnd));
                        if (!lot) unseen = CsDecideRider(d.Sim, d.Car, d.End, d.RouteEnd);
                    }
                    int v = CarTripCore.Check(true, d.Done, left, Instantiator.kCarTripMinM, lot, unseen);
                    d.Passes++;
                    if (v == CarTripCore.kCut && CtRecentLock(d.Sim))
                    {
                        d.Done = true;  // lockguard: EA drives it (its target refused the Sim lately; the drive spaces the retries)
                        sCtLockKept++;
                        continue;
                    }
                    if (v == CarTripCore.kShort) c[kCtShort]++;
                    else if (v == CarTripCore.kActiveLot) c[kCtActiveLot]++;
                    else if (v == CarTripCore.kSeen) c[kCtSeen]++;
                    if (v != CarTripCore.kCut) continue;
                    d.Done = true;
                    c[kCtSkippedM] += (int)left;
                    if (d.Passes == 1) sCtWouldFirst++; else sCtWouldLater++;
                    if (!act) { c[kCtWould]++; continue; }
                    d.Cut = true;
                    c[kCtCut]++;
                    CtNoteCut(d.Sim);
                    // s675: after the kill the Sim is no longer parented to the car (EA's stop gets it out where the car stands),
                    // so the car, with the Sim seated, is set at the leg end first; the kill then ends the drive there.
                    CtPlace(d);
                    d.Act.Kill(FollowRouteAction.KillType.Success, StopMode.kStop_Hard);  // RoutingComponent.KillRoute(true)'s call
                }
                sCtPass.Clear();
            }
            catch (ResetException) { throw; }
            catch (Exception e) { CtError(e); }
        }

        // Late-seen audit: a Sim whose car was moved and that is on screen within kCamSafeAuditS real s.
        static void CtAuditPass()
        {
            if (sCtAudit.Count == 0) return;
            int now = System.Environment.TickCount, ms = (int)(Instantiator.kCamSafeAuditS * 1000f);
            sCtAuditDone.Clear();
            foreach (KeyValuePair<ulong, int> kv in sCtAudit)
            {
                if (unchecked(now - kv.Value) > ms) { sCtAuditDone.Add(kv.Key); continue; }
                if (!World.IsObjectOnScreen(new ObjectGuid(kv.Key))) continue;
                PatchCounters()[kCtLateSeen]++;
                sCtAuditDone.Add(kv.Key);
            }
            foreach (ulong id in sCtAuditDone) sCtAudit.Remove(id);
        }

        // lockguard: a FailedBecauseDestinationPortalLocked plan of this Sim in the last kCtLockMin sim-minutes (sAfcLock,
        // AutonomyFailCooldown.cs: recorded for every Sim's plan, whatever the switches).
        static bool CtRecentLock(Sim sim)
        {
            long t;
            if (!sAfcLock.TryGetValue(sim.ObjectId.Value, out t)) return false;
            return SimClock.ConvertFromTicks(SimClock.CurrentTicks - t, TimeUnit.Minutes) < kCtLockMin;
        }

        static void CtNoteCut(Sim sim)
        {
            float now = SimClock.ElapsedTime(TimeUnit.Minutes);
            if (sCtCutSim.Count >= 512) sCtCutSim.Clear();
            sCtCutSim[sim.SimDescription.SimDescriptionId] = now;
            Household h = sim.Household;
            if (h != null) { if (sCtCutHh.Count >= 256) sCtCutHh.Clear(); sCtCutHh[h.HouseholdId] = now; }
        }

        // RflPlan (RouteFailLog.cs): an NPC's FailedBecauseDestinationPortalLocked plan while cartrip or cartriplog is on.
        // One line per fail (up to kCtLockLines): species, the head interaction and its target lot, the Sim's lot, the doors
        // of that lot locked to the Sim (EA's CommonDoor.IsAllowedThrough(Sim)), sim-minutes since
        // this Sim's last cut and since its household's last cut. Logging only.
        internal static void CtPlanLocked(Sim sim)
        {
            if (!sCtAny || sim == null || sim.SimDescription == null || IsPlayerSim(sim)) return;
            try
            {
                float now = SimClock.ElapsedTime(TimeUnit.Minutes), cutAgo = -1f, hhAgo = -1f, at;
                bool pet = !sim.IsHuman;
                sCtLockFails++;
                if (pet) sCtLockFailsPet++;
                if (sCtCutSim.TryGetValue(sim.SimDescription.SimDescriptionId, out at)) cutAgo = now - at;
                Household h = sim.Household;
                if (h != null && sCtCutHh.TryGetValue(h.HouseholdId, out at)) hhAgo = now - at;
                if (cutAgo >= 0f && cutAgo < kCtLockMin) sCtLockAfterCut++;
                if (pet && hhAgo >= 0f && hhAgo < kCtLockMin) sCtLockPetAfterCut++;
                if (sCtLockLines >= kCtLockLines) return;
                sCtLockLines++;
                InteractionInstance head = sim.InteractionQueue != null ? sim.InteractionQueue.GetHeadInteraction() : null;
                Lot target = head != null ? head.Target as Lot : null;
                Lot lot = target ?? sim.LotCurrent;
                int doors = 0, locked = 0;
                if (lot != null && !lot.IsWorldLot)
                    foreach (CommonDoor door in lot.GetObjects<CommonDoor>())
                    {
                        doors++;
                        if (!door.IsAllowedThrough(sim)) locked++;  // EA's own test (either way through, DoorRestriction)
                    }
                DiagLine("cartrip locked: " + sim.FullName + " " + sim.SimDescription.Species + " " + sim.SimDescription.Age
                    + ", head " + (head != null ? head.GetType().Name : "none") + (target != null ? " target " + CtLotName(target) : "")
                    + ", at " + CtLotName(sim.LotCurrent) + (sim.LotCurrent != null && sim.LotCurrent == sim.LotHome ? " (home)" : "")
                    + ", doors locked to it " + locked + "/" + doors + (target == null && lot != null ? " (current lot)" : "")
                    + ", since own cut " + (cutAgo < 0f ? "never" : cutAgo.ToString("0.0")) + ", since household cut " + (hhAgo < 0f ? "never" : hhAgo.ToString("0.0"))
                    + ", sim-min " + now.ToString("0.0"));
            }
            catch (ResetException) { throw; }
            catch (Exception e) { CtError(e); }
        }

        static string CtLotName(Lot l)
        {
            if (l == null) return "none";
            if (l.IsWorldLot) return "world";
            return "0x" + l.LotId.ToString("X") + " " + (l.IsResidentialLot ? "res" : "com") + " '" + l.Name + "'";
        }

        // VlGetVehicleHook (VehicleLeaks.cs): the car spawn / fetch time of an NPC's get-in, measured while cartrip(log) is on.
        internal static void CtSpawnTimed(uint us)
        {
            sCtSpawns++;
            sCtSpawnUs += us;
        }

        public static object CarTripCheck(string what)
        {
            try
            {
                int[] c = PatchCounters();
                string sw = "cartrip " + (ShortcutOn("cartrip") ? "on" : "off") + ", cartriplog " + (ShortcutOn("cartriplog") ? "on" : "off")
                    + ", camsafe " + (ShortcutOn("camsafe") ? "on" : "off") + ", min " + Instantiator.kCarTripMinM + " m, pass " + Instantiator.kCarTripCheckMin + " sim-min";
                string counts = "NPC car legs " + c[kCtLegs] + " (household legs " + sCtHhLegs + "), refused: not a car " + c[kCtNotCar] + ", class / service " + c[kCtClass]
                    + ", riders / group " + c[kCtRiders] + ", no walk after " + c[kCtNoWalk] + "; tracked " + c[kCtTracked] + " (now " + sCtDrives.Count + "), checks " + c[kCtChecks]
                    + " (short " + c[kCtShort] + ", active lot " + c[kCtActiveLot] + ", seen " + c[kCtSeen] + "); would cut " + c[kCtWould] + ", cut " + c[kCtCut]
                    + " (first pass " + sCtWouldFirst + ", later " + sCtWouldLater + "), placed " + c[kCtPlaced] + " (snaps " + sCtSnapped + "), kill lost " + c[kCtKillLost]
                    + ", late-seen " + c[kCtLateSeen] + ", lockguard kept " + sCtLockKept + ", NPC locked plan fails " + sCtLockFails + " (pets " + sCtLockFailsPet + "; within " + kCtLockMin + " sim-min of own cut " + sCtLockAfterCut + ", pet after household cut " + sCtLockPetAfterCut + ")" + ", skipped " + c[kCtSkippedM] + " m; driven uncut " + c[kCtDriven] + " (" + c[kCtDriveS] + " real s, "
                    + (c[kCtDriveMin10] / 10f).ToString("0.0") + " sim-min, " + sCtDrivenM + " m), concurrent drives "
                    + (sCtPasses > 0 ? ((double)sCtConc / sCtPasses).ToString("0.0") : "0") + " per pass (" + sCtPasses + " passes), NPC spawns " + sCtSpawns + " ("
                    + (sCtSpawns > 0 ? (sCtSpawnUs / sCtSpawns).ToString() : "0") + " us each, " + (sCtSpawnUs / 1000) + " ms), hook " + (sCtHookUs / 1000) + " ms, errors " + c[kCtErrors];
                if (what == "result")
                    return "cartrip result (" + sw + "): " + "ends seated " + sCtEndSeated + " out " + sCtEndOut + ", LOST res " + sCtLostRes[0] + "/" + sCtLostRes[1] + "/" + sCtLostRes[2] + "/" + sCtLostRes[3] + "/" + sCtLostRes[4] + "/" + sCtLostRes[5] + " gone " + sCtLostGone + " off " + sCtLostOff + " noparent " + sCtLostNoParent + "; " + counts + (sCtLast.Length > 0 ? "; last " + sCtLast : "") + (sCtLastError.Length > 0 ? "; error " + sCtLastError : "");
                bool ok = CarTripCore.Track(true, true, true, CarTripCore.kVehiclePath, 3) == CarTripCore.kTrack
                    && CarTripCore.Track(false, true, true, CarTripCore.kVehiclePath, 3) == CarTripCore.kNotCar
                    && CarTripCore.Track(true, true, true, CarTripCore.kVehiclePath, 1) == CarTripCore.kNoWalkAfter
                    && CarTripCore.Check(true, false, 200f, 80f, false, true) == CarTripCore.kCut
                    && CarTripCore.Check(true, false, 200f, 80f, false, false) == CarTripCore.kSeen
                    && CarTripCore.Placeable((int)RouteAction.ActionResult.ContinueAndPopPath)
                    && CarTripCore.Placeable((int)RouteAction.ActionResult.ContinueAndPopPathAndReplan)
                    && !CarTripCore.Placeable((int)RouteAction.ActionResult.Terminate);
                return "cartrip check (" + sw + "): rules " + (ok ? "ok" : "BAD") + "; " + counts;
            }
            catch (Exception e) { return "CarTripCheck: " + e.GetType().Name + ": " + e.Message; }
        }
    }
}
