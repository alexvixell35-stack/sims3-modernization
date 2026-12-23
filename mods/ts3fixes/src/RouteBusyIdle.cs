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
    // one tick at a time while ROUTEBUSY (op 5) says busy, at most 8 ticks, then EA's check runs. Same answer, a few ticks
    // later. Riders are the active household as a rule, so a household rider needs carpoolbusydeferhh. Works with
    // carpoolskipmemo (post/searchstalls-1209): a memo answer never reaches this hook; carpoolschoolskip's CsRun calls the
    // check through the same swapped method.
    // Counters [9020] idle alarms skipped, [9021] idle alarms run at the cap (worker still holding), [9022] idle household
    // skipped (hh off), [9023] carpool first checks deferred, [9024] carpool ticks slept, [9025] carpool checks at the tick
    // cap, [9026] carpool household skipped (hh off), [9027] errors, [9028] idle would: alarms that the same gate would have
    // skipped with idlebusydefer off (ROUTEHELD is read only, so it is asked off too), [9029] carpool would: first checks
    // past the same gate with carpoolbusydefer off (ROUTEBUSY is NOT asked off: when busy it serves a pending managed call,
    // a side effect the off path must not have; so 9029 counts the checks the fix would have asked about).
    //
    // carpoolactornull [verified, decompiled CarpoolManager.CarpoolData.DoCarpoolPickupAndDropoff.Run; docs/657 lead]. After
    // the car reaches the start lot, the Run builds GetInCarpool.Definition(list, key, lot == Sim.ActiveActor.LotHome) with
    // no null check: with no active Sim (the last household Sim died, Urnstone / social worker game over call
    // PlumbBob.ForceSelectActor(null), the activeactornull shape of docs/746) the driver's Run throws a
    // NullReferenceException and the driver is reset with the car still parked. The read sits in the middle of the Run, so
    // the hook cannot test it first without copying EA's body: switch on, a NullReferenceException out of the Run while the
    // active Sim is null is taken as EA's own "no riders" exit (Target.DriveOffscreenAndRelease(start lot), Run false);
    // with an active Sim, or any other exception, EA's error goes on unchanged. No household behaviour (no active household
    // exists then): no hh variant. Counters [9080] Runs ended as no-riders, [9081] errors in that exit, [9082] would: the
    // same NullReferenceException with no active Sim and the switch off (EA's error goes on); 9083-9089 spare.
    // Agent / log: RouteBusyIdleCheck("result") (one "ts3fixes: <sw> result (switch on|off): would .." line per fix).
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
            int[] c = PatchCounters();
            try
            {
                if (!sYieldProbe.GetOption2(kRouteHeld)) return false;  // ROUTEHELD: read only, nothing served, also asked off
                bool exempt = HouseholdExempt(sim), hh = exempt && ShortcutOn("idlebusydeferhh");
                ulong id = sim.ObjectId.Value;
                int skipped;
                sRbiSkipped.TryGetValue(id, out skipped);
                bool queued = sim.InteractionQueue == null || sim.InteractionQueue.GetHeadInteraction() != null;
                if (!ShortcutOn("idlebusydefer"))
                {
                    if (RouteBusyIdleCore.IdleDefer(true, exempt, hh, queued, 0)) c[kRbi + 8]++;  // would: EA's body runs
                    return false;
                }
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
            catch (ResetException) { throw; }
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
            if (ReferenceEquals(run, sRbiCarpoolRun)) return;
            sRbiCarpoolRun = run;
            int[] c = PatchCounters();
            try
            {
                Sims3.Gameplay.Interactions.InteractionInstance ia = run as Sims3.Gameplay.Interactions.InteractionInstance;
                Sim driver = ia != null ? ia.InstanceActor as Sim : null;
                bool mayYield = driver != null && Simulator.CurrentTask == driver.ObjectId && MayYield();
                bool exempt = rider == null || HouseholdExempt(rider), hh = exempt && ShortcutOn("carpoolbusydeferhh");
                if (!ShortcutOn("carpoolbusydefer"))
                {
                    if (mayYield && (!exempt || hh)) c[kRbi + 9]++;  // would ask ROUTEBUSY (not asked off: it serves a call)
                    return;
                }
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
                try { return RunOrig(); }
                catch (NullReferenceException)
                {
                    if (Sim.ActiveActor != null) throw;
                    if (!ShortcutOn("carpoolactornull")) { PatchCounters()[kRbi + 62]++; throw; }  // would: EA's error goes on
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

        // Counters of the three fixes for the agent (reflect_call Ts3Fixes.Fixes.RouteBusyIdleCheck ["result"]); "result"
        // also writes one ts3native.log line per fix ("ts3fixes: <sw> result (switch on|off): would .., fixed .., errors ..").
        // idlebusydefer / carpoolbusydefer act only when ts3native's ROUTEHELD (op 4) / ROUTEBUSY (op 5) answer held / busy
        // (CI-built native); an older ts3native answers false, so their would and fixed counters stay 0 there.
        public static object RouteBusyIdleCheck(string what)
        {
            if (what != "result") return "routebusyidle <result>";
            int[] c = PatchCounters();
            if (c.Length <= kRbi + 62) return "routebusyidle result: counters missing";
            string a = "idlebusydefer result (switch " + OnOff1038("idlebusydefer") + ", hh " + OnOff1038("idlebusydeferhh") + "): would " + (kRbi + 8) + "=" + c[kRbi + 8]
                + ", fixed " + kRbi + "=" + c[kRbi] + ", errors " + (kRbi + 7) + "=" + c[kRbi + 7] + ", cap " + (kRbi + 1) + "=" + c[kRbi + 1]
                + ", hhskipped " + (kRbi + 2) + "=" + c[kRbi + 2];
            string b = "carpoolbusydefer result (switch " + OnOff1038("carpoolbusydefer") + ", hh " + OnOff1038("carpoolbusydeferhh") + "): would " + (kRbi + 9) + "=" + c[kRbi + 9]
                + ", fixed " + (kRbi + 3) + "=" + c[kRbi + 3] + ", errors " + (kRbi + 7) + "=" + c[kRbi + 7] + ", ticks " + (kRbi + 4) + "=" + c[kRbi + 4]
                + ", cap " + (kRbi + 5) + "=" + c[kRbi + 5] + ", hhskipped " + (kRbi + 6) + "=" + c[kRbi + 6];
            string n = "carpoolactornull result (switch " + OnOff1038("carpoolactornull") + "): would " + (kRbi + 62) + "=" + c[kRbi + 62]
                + ", fixed " + (kRbi + 60) + "=" + c[kRbi + 60] + ", errors " + (kRbi + 61) + "=" + c[kRbi + 61];
            DiagLine(a); DiagLine(b); DiagLine(n);
            return a + "\n" + b + "\n" + n;
        }

        static string OnOff1038(string sw) { return ShortcutOn(sw) ? "on" : "off"; }
    }
}
