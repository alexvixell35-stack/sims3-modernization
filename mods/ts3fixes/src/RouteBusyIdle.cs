using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // idlebusydefer / idlebusydeferhh, carpoolbusydefer / carpoolbusydeferhh (default off; docs/657 §6, log leads 1209b
    // #9 and #10). Same shape as safespotdefer (docs/657 §2): an EA query on the sim thread that takes the routing lock
    // world+0x918 waits for the whole route-worker job when the worker holds it.
    //
    // idlebusydefer [verified, ilspycmd Sim.RunIdleLogic / QueueIdleLogic; 1209b stall watch: 7 stalls 1,494 ms from the
    // alarm Sim.RunIdleLogic, 3 of them lock918 hitches 822 ms]. RunIdleLogic is a one-shot alarm (no Sleep there), and its
    // Route.IsOkToIdleAtCurrentLocation takes +0x918. Switch on: while ts3native's ROUTEHELD (op 4, jobyield.cpp, no yield
    // context needed, nothing served) says the worker holds the lock, the alarm is skipped and re-armed with EA's own
    // QueueIdleLogic (EA's next idle alarm, EA's delay); at most 3 alarms in a row per Sim, then EA's body runs. Not
    // deferred: a Sim with a queued interaction (EA returns at once), a Sim whose re-arm did not take (autonomy off for
    // all), household / selected / unknown-scope Sims unless idlebusydeferhh. No ts3native or an older one: never held.
    //
    // carpoolbusydefer [verified, ilspycmd CarpoolManager.CarpoolData.DoCarpoolPickupAndDropoff.Run /
    // CheckIfSimShouldSkipCarpool; 1209b: 3 stalls 504 ms under World_ArePointsConnectedByLand, 2 lock918 hitches 404 ms].
    // The check runs in the driver's Run (its own task). Switch on: before the Run's first check, the driver's task sleeps
    // one tick at a time while ROUTEBUSY (op 3) says busy, at most 8 ticks, then EA's check runs. Same answer, a few ticks
    // later. Riders are the active household as a rule, so a household rider needs carpoolbusydeferhh. Works with
    // carpoolskipmemo (post/searchstalls-1209): a memo answer never reaches this hook; carpoolschoolskip's CsRun calls the
    // check through the same swapped method.
    // Counters [9020] idle alarms skipped, [9021] idle alarms run at the cap (worker still holding), [9022] idle household
    // skipped (hh off), [9023] carpool first checks deferred, [9024] carpool ticks slept, [9025] carpool checks at the tick
    // cap, [9026] carpool household skipped (hh off), [9027] errors; 9028-9029 spare.
    //
    // carpoolactornull [verified, decompiled CarpoolManager.CarpoolData.DoCarpoolPickupAndDropoff.Run; docs/657 lead]. After
    // the car reaches the start lot, the Run builds GetInCarpool.Definition(list, key, lot == Sim.ActiveActor.LotHome) with
    // no null check: with no active Sim (the last household Sim died, Urnstone / social worker game over call
    // PlumbBob.ForceSelectActor(null), the activeactornull shape of docs/746) the driver's Run throws a
    // NullReferenceException and the driver is reset with the car still parked. The read sits in the middle of the Run, so
    // the hook cannot test it first without copying EA's body: switch on, a NullReferenceException out of the Run while the
    // active Sim is null is taken as EA's own "no riders" exit (Target.DriveOffscreenAndRelease(start lot), Run false);
    // with an active Sim, or any other exception, EA's error goes on unchanged. No household behaviour (no active household
    // exists then): no hh variant. Counters [9080] Runs ended as no-riders, [9081] errors in that exit; 9082-9089 spare.
    public static partial class Fixes
    {
        const int kRbi = 9020;
        static readonly Sims3.SimIFace.Route.RouteOption2 kRouteHeld = unchecked((Sims3.SimIFace.Route.RouteOption2)0x8500000000000004UL);
        static readonly FieldInfo sRbiTimer = typeof(Sim).GetField("mIdleLogicTimer", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly Dictionary<ulong, int> sRbiSkipped = new Dictionary<ulong, int>();
        static object sRbiCarpoolRun;  // the Run whose first check already went

        static void ApplyIdleBusyDefer()
        {
            if (!Instantiator.kIdleBusyDefer) return;
            bool ok = sRbiTimer != null && Patch(typeof(Sim), "RunIdleLogic", Type.EmptyTypes, typeof(RbiIdleHook), "IdleHook", "IdleOrig");
            if (sRbiTimer == null) AppliedLog().Add("idlebusydefer: not found: Sim.mIdleLogicTimer");
            TunedLog("kIdleBusyDefer", ok, "idlebusydefer hook (Sim.RunIdleLogic)");
        }

        static void ApplyCarpoolBusyDefer()
        {
            if (!Instantiator.kCarpoolBusyDefer) return;
            Type t = typeof(CarpoolManager.CarpoolData).GetNestedType("DoCarpoolPickupAndDropoff", BindingFlags.Public | BindingFlags.NonPublic);
            bool ok = t != null && Patch(t, "CheckIfSimShouldSkipCarpool", new Type[] { typeof(Sim), typeof(Lot), typeof(Lot) }, typeof(RbiCarpoolHook), "SkipHook", "SkipOrig");
            if (t == null) AppliedLog().Add("carpoolbusydefer: not found: CarpoolData.DoCarpoolPickupAndDropoff");
            TunedLog("kCarpoolBusyDefer", ok, "carpoolbusydefer hook (DoCarpoolPickupAndDropoff.CheckIfSimShouldSkipCarpool)");
        }

        static FieldInfo sCanData;  // DoCarpoolPickupAndDropoff.mData

        static void ApplyCarpoolActorNull()
        {
            if (!Instantiator.kCarpoolActorNull) return;
            Type t = typeof(CarpoolManager.CarpoolData).GetNestedType("DoCarpoolPickupAndDropoff", BindingFlags.Public | BindingFlags.NonPublic);
            sCanData = t != null ? t.GetField("mData", BindingFlags.Instance | BindingFlags.NonPublic) : null;
            bool ok = sCanData != null && Patch(t, "Run", Type.EmptyTypes, typeof(CanRunHook), "RunHook", "RunOrig");
            if (sCanData == null) AppliedLog().Add("carpoolactornull: not found: CarpoolData.DoCarpoolPickupAndDropoff.mData");
            TunedLog("kCarpoolActorNull", ok, "carpoolactornull hook (DoCarpoolPickupAndDropoff.Run)");
        }

        public class CanRunHook
        {
            public bool RunHook()
            {
                if (!ShortcutOn("carpoolactornull")) return RunOrig();
                try { return RunOrig(); }
                catch (NullReferenceException)
                {
                    if (Sim.ActiveActor != null) throw;
                    return CarpoolNoActorExit(this);
                }
            }
            public bool RunOrig() { return false; }  // receives DoCarpoolPickupAndDropoff.Run
        }

        // EA's "no riders" exit of the Run: the car drives off from the start lot and is released.
        static bool CarpoolNoActorExit(object run)
        {
            int[] c = PatchCounters();
            c[kRbi + 60]++;
            try
            {
                Sims3.Gameplay.Interactions.InteractionInstance ia = run as Sims3.Gameplay.Interactions.InteractionInstance;
                CarNpcWithNpcDriver car = ia != null ? ia.Target as CarNpcWithNpcDriver : null;
                CarpoolManager.CarpoolData data = sCanData.GetValue(run) as CarpoolManager.CarpoolData;
                if (car != null && data != null) car.DriveOffscreenAndRelease(LotManager.GetLot(data.StartLotId));
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kRbi + 61]++; }
            return false;
        }

        public class RbiIdleHook : Sim
        {
            public void IdleHook()
            {
                if (IdleSkip(this)) return;
                sRbiSkipped.Remove(ObjectId.Value);
                IdleOrig();
            }
            public void IdleOrig() { }  // receives Sim.RunIdleLogic
        }

        static bool IdleSkip(Sim sim)
        {
            if (!ShortcutOn("idlebusydefer")) return false;
            int[] c = PatchCounters();
            try
            {
                if (!sYieldProbe.GetOption2(kRouteHeld)) return false;
                bool exempt = HouseholdExempt(sim), hh = exempt && ShortcutOn("idlebusydeferhh");
                ulong id = sim.ObjectId.Value;
                int skipped;
                sRbiSkipped.TryGetValue(id, out skipped);
                bool queued = sim.InteractionQueue == null || sim.InteractionQueue.GetHeadInteraction() != null;
                if (!RouteBusyIdleCore.IdleDefer(true, exempt, hh, queued, skipped))
                {
                    if (exempt && !hh) c[kRbi + 2]++;
                    else if (!queued) c[kRbi + 1]++;
                    return false;
                }
                sRbiTimer.SetValue(sim, AlarmHandle.kInvalidHandle);  // as EA's first line: this alarm has fired
                sim.QueueIdleLogic();
                if ((AlarmHandle)sRbiTimer.GetValue(sim) == AlarmHandle.kInvalidHandle) return false;  // not re-armed: EA's body now
                sRbiSkipped[id] = skipped + 1;
                c[kRbi]++;
                return true;
            }
            catch (Exception) { c[kRbi + 7]++; return false; }
        }

        public class RbiCarpoolHook
        {
            public bool SkipHook(Sim sim, Lot startLot, Lot destLot)
            {
                CarpoolDefer(this, sim);
                return SkipOrig(sim, startLot, destLot);
            }
            public bool SkipOrig(Sim sim, Lot startLot, Lot destLot) { return false; }  // receives CheckIfSimShouldSkipCarpool
        }

        static void CarpoolDefer(object run, Sim rider)
        {
            if (!ShortcutOn("carpoolbusydefer") || ReferenceEquals(run, sRbiCarpoolRun)) return;
            sRbiCarpoolRun = run;
            int[] c = PatchCounters();
            try
            {
                Sims3.Gameplay.Interactions.InteractionInstance ia = run as Sims3.Gameplay.Interactions.InteractionInstance;
                Sim driver = ia != null ? ia.InstanceActor as Sim : null;
                bool mayYield = driver != null && Simulator.CurrentTask == driver.ObjectId && MayYield();
                bool exempt = rider == null || HouseholdExempt(rider), hh = exempt && ShortcutOn("carpoolbusydeferhh");
                if (exempt && !hh) { c[kRbi + 6]++; return; }
                int slept = 0;
                while (RouteBusyIdleCore.CarpoolSleep(true, mayYield, exempt, hh, sYieldProbe.GetOption2(kRouteBusy), slept))
                {
                    if (slept == 0) c[kRbi + 3]++;
                    slept++;
                    c[kRbi + 4]++;
                    Simulator.Sleep(0);
                    if (driver.HasBeenDestroyed) return;
                }
                if (slept >= RouteBusyIdleCore.kCarpoolDeferTicks) c[kRbi + 5]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kRbi + 7]++; }
        }
    }
}
