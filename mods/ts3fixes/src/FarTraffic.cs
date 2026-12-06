using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // FO-12, traffic and seasons lot effects (docs/358 §16; decisions in §16.1, EA reads 2026-12-04, decompiled, not copied).
    // A park skips only the lot's own alarm manager (FO-4), so world-driven effects (traffic, snow and leaf layers, frost,
    // season events) reach a parked lot as EA writes them, and a timer they add ends the park through Hook A's count check.
    // This file closes the three gaps the read found. No new switch: everything acts only on a lot farobjlot parked.
    //  - Wake: EA's nightly Lot.MagicallyCleanUp (LotManager.CleanUpLotsAndInventories at 3 AM, every NPC lot) throws away
    //    food, dishes and trash, removes puddles and burnt tiles and arms the 1-minute season kick (Lot.ChangeSeason:
    //    seasonal decorations and festival objects through SeasonalLotMarker) on the lot's own manager [verified]. A parked
    //    lot is promoted before the body runs (FarObjModel.Wake): skipped rows are applied before EA throws their objects
    //    away, and a kick that replaces a removed puddle timer (same count) cannot fire late.
    //  - X5, vehicles: a lot holding a vehicle of the active household (or of unknown scope) does not park. Read at the park
    //    only. shortcut: a household vehicle that reaches an already parked lot without a household Sim is not seen until
    //    the lot promotes; [inferred] no EA path moves one there without its Sim (X3 / X4 then exclude the lot).
    //  - Counts: a refused park whose blocking timer has no named FO-6 model is counted by FO-12 kind (FarTrafficCore.KindOf).
    // Household rule: the wake only ever promotes (the household's lots are never parked); X5 only refuses parks.
    // Counters [5380-5399] (fixes-5380): 5380 wakes before the clean-up, 5381 parks refused by X5 vehicles, 5382 household
    // vehicles found on parked lots (must be 0), 5383 vehicles that left a lot that stayed parked (must be 0), 5384 vehicles
    // looked at on parked lots, 5385 traffic-car timers found on a parked lot's manager (must be 0), 5386 errors (must be 0),
    // 5387-5392 refused parks by FO-12 kind (Other, Puddle, SnowAngel, Sculpture, SeasonKick, Vehicle), 5393-5399 spare.
    public static partial class Fixes
    {
        const int kFt = 5380;
        static bool sFtIn;
        static int sFtWake, sFtHhVeh, sFtVehHhParked, sFtVehGone, sFtVehSeen, sFtTrafficAlarm, sFtErrors;
        static readonly int[] sFtBlock = new int[FarTrafficCore.kKinds];

        static void ApplyFarTraffic()
        {
            Type[] a = { typeof(bool), typeof(bool) };
            string late = NotPatchable(typeof(Lot), "MagicallyCleanUp", a);
            if (late != null) { AppliedLog().Add("farobj: " + late + ", no wake before the nightly clean-up (a parked lot then promotes on its changed timer count only)"); return; }
            sFtIn = Patch(typeof(Lot), "MagicallyCleanUp", a, typeof(FtLotHook), "CleanHook", "CleanOrig");
        }

        public class FtLotHook
        {
            public void CleanHook(bool bAlsoRepair, bool checkLots)
            {
                try { if (FarObjModel.ParkedLots != 0 && FarObjModel.Wake(((Lot)(object)this).LotId, SimClock.CurrentTicks)) sFtWake++; }
                catch (Exception) { sFtErrors++; }
                CleanOrig(bAlsoRepair, checkLots);
            }
            public void CleanOrig(bool bAlsoRepair, bool checkLots) { }  // receives Lot.MagicallyCleanUp(bool, bool)
        }

        static bool FtHhVehicle(Vehicle v, Household hh)
        {
            CarOwnable c = v as CarOwnable;
            BoatOwnable b = v as BoatOwnable;
            Lot home = c != null ? c.LotHome : b != null ? b.LotHome : null;
            return FarTrafficCore.HouseholdVehicle(c != null || b != null, VlNpcGenerated(v), home == null ? 0 : home == hh.LotHome ? 1 : 2);
        }

        // X5, vehicles, at the park (FoJudge). True = the lot holds a household vehicle (or scope is unknown): no park.
        static bool FtParkRefused(Lot lot)
        {
            try
            {
                Household hh = Household.ActiveHousehold;
                if (hh == null) return true;
                foreach (Vehicle v in lot.GetObjects<Vehicle>()) if (v != null && FtHhVehicle(v, hh)) { sFtHhVeh++; return true; }
                return false;
            }
            catch (Exception) { sFtErrors++; return true; }
        }

        // FmBlockClass: the blocking timer has no named FO-6 model.
        static void FtBlockKind(Type ty, string method) { sFtBlock[FarTrafficCore.KindOf(ty == null ? null : ty.Name, method)]++; }

        static void FtCounters(int[] c)
        {
            c[kFt] = sFtWake; c[kFt + 1] = sFtHhVeh; c[kFt + 2] = sFtVehHhParked; c[kFt + 3] = sFtVehGone; c[kFt + 4] = sFtVehSeen;
            c[kFt + 5] = sFtTrafficAlarm; c[kFt + 6] = sFtErrors;
            for (int i = 0; i < FarTrafficCore.kKinds; i++) c[kFt + 7 + i] = sFtBlock[i];
        }

        // The lots the machine really parked (not shadow), in lot id order.
        static List<ulong> FtParked()
        {
            List<ulong> ids = new List<ulong>();
            FarHoldCore.CopyLots(ids);
            ids.RemoveAll(delegate(ulong id) { FarObjModel.Rec r = FarObjModel.Get(id); return !FarHoldCore.IsModel(id) || r == null || r.State != FarObjModel.FarParked || r.Shadow; });
            ids.Sort();
            return ids;
        }

        sealed class FtVeh { public Vehicle V; public ulong Lot; public long ParkStart; }
        static readonly List<FtVeh> sFtVehs = new List<FtVeh>();

        // Harness entry (reflect_call), diagnostics only. "" / "counts": the read-back line. "cleanup": EA's
        // Lot.MagicallyCleanUp(false) on the first parked lot (through the wake). "puddle": EA's PuddleManager.AddPuddle at the
        // first parked lot's centre (its timer is added to the parked manager: Hook A must promote on the count). "traffic":
        // every parked lot's timers read; a traffic car's timer there counts 5385. "vehicles": the vehicles on parked lots;
        // a household one counts 5382, and one seen by the previous call on a lot that stayed parked since and now gone or
        // elsewhere counts 5383.
        public static string FarTrafficCheck(string what)
        {
            string r = "";
            try
            {
                if (sFoGen != FarSwGen()) FoRefresh();
                List<ulong> parked = FtParked();
                Lot first = parked.Count == 0 ? null : LotManager.GetLot(parked[0]);
                if (what == "cleanup" || what == "puddle")
                {
                    if (first == null) r = "no parked lot";
                    else if (what == "cleanup")
                    {
                        int w = FarObjModel.Wakes;
                        first.MagicallyCleanUp(false);
                        r = "lot 0x" + first.LotId.ToString("X") + ", woke " + (FarObjModel.Wakes - w) + ", state " + FarObjModel.State(first.LotId) + ", held " + FarHoldCore.IsModel(first.LotId);
                    }
                    else
                    {
                        FarObjModel.Rec rec = FarObjModel.Get(first.LotId);
                        int before = FoReadTimers(first, false);
                        LotLocation loc = PuddleManager.AddPuddle(new Vector3(rec.X, rec.Y, rec.Z));
                        r = "lot 0x" + first.LotId.ToString("X") + ", puddle " + (loc != LotLocation.Invalid) + ", timers " + before + " -> " + FoReadTimers(first, false) + ", state " + FarObjModel.State(first.LotId);
                    }
                }
                else if (what == "traffic")
                {
                    int timers = 0;
                    foreach (ulong id in parked)
                    {
                        Lot lot = LotManager.GetLot(id);
                        System.Collections.IDictionary d = lot == null || sFpTimers == null ? null : sFpTimers.GetValue(lot.AlarmManager) as System.Collections.IDictionary;
                        if (d == null) continue;
                        foreach (object v in d.Values)
                        {
                            System.Collections.IList l = v as System.Collections.IList;
                            if (l == null) continue;
                            foreach (object t in l)
                            {
                                if (t == null) continue;
                                if (sFmCallBack == null) sFmCallBack = t.GetType().GetField("CallBack");
                                Delegate cb = sFmCallBack == null ? null : sFmCallBack.GetValue(t) as Delegate;
                                timers++;
                                if (cb != null && cb.Target is CarNpcWithNoDriver) sFtTrafficAlarm++;
                            }
                        }
                    }
                    int cars = 0;
                    if (TrafficManager.sGeneratedCarCount != null) foreach (KeyValuePair<string, int> kv in TrafficManager.sGeneratedCarCount) cars += kv.Value;
                    r = "parked " + parked.Count + ", timers read " + timers + ", traffic timers on parked " + sFtTrafficAlarm + ", traffic on " + TrafficManager.Enabled + ", traffic cars " + cars;
                }
                else if (what == "vehicles")
                {
                    int gone = 0, kept = 0;
                    foreach (FtVeh x in sFtVehs)
                    {
                        FarObjModel.Rec rec = FarObjModel.Get(x.Lot);
                        if (rec == null || rec.State != FarObjModel.FarParked || rec.ParkStart != x.ParkStart) continue;  // promoted since: a Sim may have driven it away
                        Lot at = x.V.HasBeenDestroyed ? null : x.V.LotCurrent;
                        if (at == null || at.LotId != x.Lot) gone++; else kept++;
                    }
                    sFtVehGone += gone;
                    sFtVehs.Clear();
                    Household hh = Household.ActiveHousehold;
                    int seen = 0, hhv = 0;
                    foreach (ulong id in parked)
                    {
                        Lot lot = LotManager.GetLot(id);
                        if (lot == null) continue;
                        foreach (Vehicle v in lot.GetObjects<Vehicle>())
                        {
                            if (v == null) continue;
                            seen++;
                            if (hh == null || FtHhVehicle(v, hh)) hhv++;
                            FtVeh x = new FtVeh(); x.V = v; x.Lot = id; x.ParkStart = FarObjModel.Get(id).ParkStart;
                            sFtVehs.Add(x);
                        }
                    }
                    sFtVehSeen += seen; sFtVehHhParked += hhv;
                    r = "parked " + parked.Count + ", vehicles " + seen + ", household " + hhv + ", still parked from last call: kept " + kept + ", gone " + gone;
                }
            }
            catch (Exception e) { sFtErrors++; r = "error " + e.GetType().Name; }
            FoCounters();
            r = "fartraffic: " + what + (r.Length > 0 ? ": " + r : "") + "; hook " + sFtIn + ", wakes " + sFtWake + ", x5 vehicle refusals " + sFtHhVeh + ", hh vehicles parked " + sFtVehHhParked
                + ", vehicles gone " + sFtVehGone + ", traffic timers parked " + sFtTrafficAlarm + ", errors " + sFtErrors + ", blocks by kind";
            for (int i = 0; i < FarTrafficCore.kKinds; i++) r += " " + FarTrafficCore.KindNames[i] + " " + sFtBlock[i];
            DiagLine(r);
            return r;
        }
    }
}
