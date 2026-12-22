using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // careerlimo and careerlimosweep (tunings kCareerLimo / kCareerLimoSweep, both ON: car fixes come first, user rule
    // 2026-12-22; docs/4700). EA bug, every Sim with a limo career and no car of its own.
    //
    // [verified, decompiled 1.67] SimRoutingComponent.SetRouteOptions runs for every route a Sim creates (CreateRoute,
    // CreateRoute(flags), CreateRouteAsAdult: route plans and every IsPointRoutable test). With Seasons installed it calls
    // OwnerSim.GetOwnedAndUsableVehicle(LotHome, false, false, false, true) only to test `is CarUFO`, and drops the answer.
    // When the Sim has no usable car of its own, that call ends in Sim.GetCareerCar: Political, Business and Criminal at
    // kLevelForLimo, Music at its limo level (and its rock tour bus), the same for a retired career, each build a new
    // out-of-world car with GlobalFunctions.CreateObjectOutOfWorld and DestroyOnRelease set. The performer careers
    // (PerformanceCareer.GetCareerCar, earlier in the same method) do the same at kLevelForALimoRide. Nothing ever releases
    // these cars: one leaks per route the Sim creates. EA's own load cleanup for them (CarpoolWithDriver is
    // IDeletedIfOutOfWorldOnLoad; LotManager.CleanupObjectsNotOnLot) has no caller, so they also stay in saves.
    //
    // careerlimo: while EA's SetRouteOptions runs for a Sim (RouteOptionsHook, RouteFixes.cs), Sim.GetCareerCar answers
    // null for that Sim instead of building a car. GetCareerCar is the method's last branch and a career car is never a
    // CarUFO, so the UFO test gets the same answer and no car is built. A performer's car (an earlier branch, so it
    // cannot be skipped without changing which branch answers) is built as EA does and destroyed when SetRouteOptions
    // returns, if it is still out of the world, has no driver and is not the Sim's reserved vehicle (EA's other callers
    // destroy a DestroyOnRelease answer they do not use the same way). The scam-artist limo (a third branch, inline in
    // GetOwnedAndUsableVehicle) is the existing limoleak fix's case (post/rworld-1204, docs/984 s6); careerlimosweep
    // below also collects it. Hooks go in only when careerlimo is on at load.
    // With simler90's core mod GetOwnedAndUsableVehicle asks the career branches only with bAddPending true, so this test
    // never reaches them: no leak there and the hooks only pass EA's answer through (docs/4700).
    //
    // careerlimosweep: once per sim-hour (VehicleLeaks.cs VlHourly) every CarLimo and HoverCarLimo is checked. A limo is
    // an orphan when it is out of the world, not in an inventory, has no parent, no driver, no user, interactions on, is
    // DestroyOnRelease (built to be thrown away) and is no Sim's reserved vehicle. An orphan seen in two passes in a row
    // (an hour apart in play) is destroyed: at most kClSweepCap per pass, the rest in a follow-up pass 5 sim-minutes
    // later. That is EA's own rule for these cars (IDeletedIfOutOfWorldOnLoad), only stricter. Limos already in a save
    // go in the first two passes after the load. A car in use, driven, parked, held or reserved is never touched.
    //
    // Counters: [41800] career cars not built (careerlimo on), [41801] career cars built and dropped in SetRouteOptions
    // (switch off, would), [41802] errors, [41803] performer cars destroyed when SetRouteOptions returned, [41804]
    // SetRouteOptions calls that reached GetCareerCar, [41805] orphan limos destroyed (careerlimosweep), [41806] orphan
    // limos the sweep would destroy (switch off), [41807] orphan limos first seen (marked), [41808] sweep passes.
    // Check: CareerLimoChecks.cs.
    public static partial class Fixes
    {
        const int kClFixed = 41800, kClWould = 41801, kClErrors = 41802, kClPerfDestroyed = 41803, kClReached = 41804;
        const int kClSwFixed = 41805, kClSwWould = 41806, kClSwMarked = 41807, kClSwPasses = 41808;
        const int kClSweepCap = 500;

        static Sim sClProbe;                                   // the Sim whose SetRouteOptions is running
        static readonly List<Vehicle> sClPerf = new List<Vehicle>();  // performer cars answered during it
        static Dictionary<ulong, bool> sClSeen = new Dictionary<ulong, bool>();  // orphan limo ids of the last pass
        static AlarmHandle sClMore = AlarmHandle.kInvalidHandle;

        static void ApplyCareerLimo()
        {
            if (!ShortcutOn("careerlimo")) return;
            Patch(typeof(Sim), "GetCareerCar", Type.EmptyTypes, typeof(ClSimCarHook), "CarHook", "CarOrig");
            Patch(typeof(PerformanceCareer), "GetCareerCar", Type.EmptyTypes, typeof(ClPerfCarHook), "CarHook", "CarOrig");
        }

        // Pure (also used by the check): a performer car answered inside SetRouteOptions is dropped when the call returns.
        internal static bool ClDrop(bool inWorld, bool hasDriver, bool reserved, bool destroyOnRelease)
        {
            return !inWorld && !hasDriver && !reserved && destroyOnRelease;
        }

        // Pure: a limo the sweep may count as an orphan.
        internal static bool ClOrphan(bool inWorld, bool inInventory, bool hasParent, bool hasDriver, int users, bool interactionsOff, bool destroyOnRelease, bool reserved)
        {
            return !inWorld && !inInventory && !hasParent && !hasDriver && users == 0 && !interactionsOff && destroyOnRelease && !reserved;
        }

        // Pure: 0 = mark only (first sighting or the pass is full), 1 = would destroy (switch off), 2 = destroy.
        internal static int ClSweepAnswer(bool seenLastPass, int destroyedThisPass, bool on)
        {
            if (!seenLastPass || destroyedThisPass >= kClSweepCap) return 0;
            return on ? 2 : 1;
        }

        // RouteOptionsHook (RouteFixes.cs), around EA's SetRouteOptions.
        internal static int ClEnter(Sim s, out Sim prev)
        {
            prev = sClProbe;
            sClProbe = s;
            return sClPerf.Count;
        }

        internal static void ClLeave(int mark, Sim prev)
        {
            Sim s = sClProbe;
            sClProbe = prev;
            if (sClPerf.Count <= mark) return;
            int[] c = PatchCounters();
            try
            {
                bool on = ShortcutOn("careerlimo");
                Vehicle reserved = s != null && !s.HasBeenDestroyed ? s.GetReservedVehicle() : null;
                for (int i = mark; i < sClPerf.Count; i++)
                {
                    Vehicle v = sClPerf[i];
                    if (v == null || v.HasBeenDestroyed) continue;
                    if (!ClDrop(v.InWorld, v.Driver != null, ReferenceEquals(v, reserved), v.DestroyOnRelease)) continue;
                    if (!on) { c[kClWould]++; continue; }
                    v.Destroy();
                    c[kClPerfDestroyed]++;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kClErrors]++; }
            finally { sClPerf.RemoveRange(mark, sClPerf.Count - mark); }
        }

        // Sims and the vehicle each has reserved (VehicleLeaks' hourly pass; Sims only, a few hundred).
        static Dictionary<Vehicle, bool> ClReserved()
        {
            Dictionary<Vehicle, bool> r = new Dictionary<Vehicle, bool>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed) continue;
                Vehicle v = s.GetReservedVehicle();
                if (v != null) r[v] = true;
            }
            return r;
        }

        // VlHourly (VehicleLeaks.cs) and the check. Returns the limos destroyed.
        internal static int ClSweep()
        {
            int[] c = PatchCounters();
            c[kClSwPasses]++;
            bool on = ShortcutOn("careerlimosweep");
            Dictionary<Vehicle, bool> reserved = ClReserved();
            Dictionary<ulong, bool> now = new Dictionary<ulong, bool>();
            int destroyed = 0;
            bool full = false;
            foreach (CarpoolWithDriver v in Sims3.Gameplay.Queries.GetObjects<CarpoolWithDriver>())
            {
                try
                {
                    if (v == null || v.HasBeenDestroyed || !(v is CarLimo || v is HoverCarLimo)) continue;
                    if (!ClOrphan(v.InWorld, v.InInventory, v.Parent != null, v.Driver != null, v.UseCount, v.InteractionsDisabled, v.DestroyOnRelease, reserved.ContainsKey(v))) continue;
                    ulong id = v.ObjectId.Value;
                    int a = ClSweepAnswer(sClSeen.ContainsKey(id), destroyed, on);
                    if (a == 0) { now[id] = true; if (!sClSeen.ContainsKey(id)) c[kClSwMarked]++; else full = true; continue; }
                    if (a == 1) { now[id] = true; c[kClSwWould]++; continue; }
                    v.Destroy();
                    destroyed++;
                    c[kClSwFixed]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kClErrors]++; }
            }
            sClSeen = now;
            if (full && on && AlarmManager.Global != null && sClMore == AlarmHandle.kInvalidHandle)
                sClMore = AlarmManager.Global.AddAlarm(5f, TimeUnit.Minutes, delegate { sClMore = AlarmHandle.kInvalidHandle; Simulator.AddObject(new LoopTask(ClSweepTask)); }, "Ts3Fixes.CareerLimoSweep", AlarmType.NeverPersisted, null);
            return destroyed;
        }

        static void ClSweepTask()
        {
            try { ClSweep(); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kClErrors]++; }
        }

        // VehicleLeaksWorldLoad: a new world has none of the last one's ids.
        internal static void ClWorldLoad()
        {
            sClSeen = new Dictionary<ulong, bool>();
            sClProbe = null;
            sClPerf.Clear();
            sClMore = AlarmHandle.kInvalidHandle;
        }

        public class ClSimCarHook
        {
            public Car CarHook()
            {
                Sim s = (object)this as Sim;
                if (s == null || !ReferenceEquals(s, sClProbe)) return CarOrig();
                int[] c = PatchCounters();
                c[kClReached]++;
                if (ShortcutOn("careerlimo")) { c[kClFixed]++; return null; }
                Car r = CarOrig();
                if (r != null && r.DestroyOnRelease) c[kClWould]++;
                return r;
            }
            public Car CarOrig() { return null; } // receives Sim.GetCareerCar's original header
        }

        public class ClPerfCarHook
        {
            public Car CarHook()
            {
                Car r = CarOrig();
                try
                {
                    PerformanceCareer p = (object)this as PerformanceCareer;
                    if (r != null && sClProbe != null && p != null && ReferenceEquals(p.OwnerSim, sClProbe) && !sClPerf.Contains(r)) sClPerf.Add(r);
                }
                catch (Exception) { PatchCounters()[kClErrors]++; }
                return r;
            }
            public Car CarOrig() { return null; } // receives PerformanceCareer.GetCareerCar's original header
        }
    }
}
