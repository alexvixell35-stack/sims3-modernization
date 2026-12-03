using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/890 carpoollog: where the sim-thread cost of Sim.GetVehicle goes (docs/693 §6: ~3 ms per NPC get-in). Behaviour
    // unchanged. Timed with the route-source watch (SrcNowUs): the whole NPC call (VehicleLeaks' GetVehicle swap), car
    // objects made inside it (JobYieldRoad's CreateObjectOutOfWorld(string, ProductVersion) swap: EA's generated NPC
    // CarOwnable; CarNpcManager.CreateNpcCar; CreateNpcCarWithDriver: taxi / limo with its pool driver), EA's driver pick by
    // the state of its description pool (NpcDriverPool's CreateNpcDriver swap), the owned-car search and the NPC car park.
    // Result (s900-s902, docs/890 §3): 75 % of the cost is EA's taxi, mostly the pool driver's Sim instantiation (~13 ms);
    // the car object itself is ~2 ms. A taxi pool was built and measured (docs/890 §4) and dropped: low reuse, and NRaas
    // Overwatch / ErrorTrap clean the kept taxis and drivers up.
    // Counters 5200-5205 (5200-5209 reserved by hand 2026-12-02, branch post/carpool-1202). CarPoolCheck result.
    public static partial class Fixes
    {
        const int kCplCalls = 5200, kCplUs = 5201, kCplNew = 5202, kCplNewUs = 5203, kCplCreateUs = 5204, kCplErrors = 5205;

        static int sCplDepth;            // > 0 inside a GetVehicle (sim thread only)
        static bool sCplTimed;           // the outermost call is timed (NPC, carpoollog)
        static bool sCplInWithDriver;    // inside CreateNpcCarWithDriver (its CreateNpcCar is not counted twice)
        static uint sCplCreateUs;        // us of car objects made in the current call
        static string sCplMade;          // what the current call made
        static uint sCplT0;              // start of the current call
        // per kind: [0] calls, [1] us whole call, [2] us in object creation (driver rows: largest pool), [3] first-call us
        static readonly Dictionary<string, long[]> sCplBy = new Dictionary<string, long[]>();
        static readonly Dictionary<ulong, int> sCplNewPerSim = new Dictionary<ulong, int>();  // NPC -> generated cars made this session
        static string sCplLastError = "";

        static bool CplLogOn() { return ShortcutOn("carpoollog"); }
        static string CplPer(int us, int n) { return n > 0 ? (us / n) + " us" : "-"; }
        static void CplAdd(string k, uint us, long extra)
        {
            long[] a;
            if (!sCplBy.TryGetValue(k, out a)) { a = new long[4]; a[3] = us; sCplBy[k] = a; }
            a[0]++; a[1] += us; a[2] += extra;
        }
        static void CplError(Exception e)
        {
            PatchCounters()[kCplErrors]++;
            if (sCplLastError.Length == 0) sCplLastError = e.GetType().Name + ": " + e.Message;
        }

        // VehicleLeaks' VlGetVehicleHook: before / after EA's GetVehicle
        static void CplGetBegin(Sim s)
        {
            if (sCplDepth++ > 0) return;
            sCplCreateUs = 0u; sCplMade = null;
            sCplTimed = s != null && CplLogOn() && !IsPlayerSim(s);
            if (sCplTimed) sCplT0 = SrcNowUs();
        }

        static void CplGetEnd(Sim s, Vehicle v)
        {
            if (sCplDepth == 0 || --sCplDepth > 0) return;
            if (!sCplTimed) return;
            sCplTimed = false;
            try
            {
                uint us = unchecked(SrcNowUs() - sCplT0);
                int[] c = PatchCounters();
                c[kCplCalls]++; c[kCplUs] += (int)us;
                string k;
                if (sCplMade != null)
                {
                    c[kCplNew]++; c[kCplNewUs] += (int)us; c[kCplCreateUs] += (int)sCplCreateUs;
                    k = "new " + sCplMade;
                    if (v is CarOwnable && s.SimDescription != null)
                    {
                        int n; sCplNewPerSim.TryGetValue(s.SimDescription.SimDescriptionId, out n);
                        sCplNewPerSim[s.SimDescription.SimDescriptionId] = n + 1;
                    }
                }
                else k = v == null ? "none" : "existing " + (v is CarOwnable ? "owned car" : v.GetType().Name);
                CplAdd(k, us, sCplCreateUs);
            }
            catch (Exception e) { CplError(e); }
        }

        // NpcDriverPool's CreateNpcDriver swap: what EA's driver pick costs, by the state of the pool EA reads (it reuses
        // only the top description, and only when that one has no Sim; else it builds a new description)
        static string CplDriverState(Stack<SimDescription> pool)
        {
            if (pool == null || pool.Count == 0) return "empty pool";
            if (pool.Peek() != null && pool.Peek().CreatedSim == null) return "top reused";
            int free = 0;
            foreach (SimDescription d in pool) if (d != null && d.CreatedSim == null) free++;
            return free > 0 ? "top busy, " + (free > 3 ? "4+" : free.ToString()) + " free below" : "none free";
        }
        static void CplDriverTimed(string state, uint us, int poolSize)
        {
            try
            {
                long[] a;
                string k = "driver " + state;
                if (!sCplBy.TryGetValue(k, out a)) { a = new long[4]; a[3] = us; sCplBy[k] = a; }
                a[0]++; a[1] += us; a[2] = Math.Max(a[2], poolSize);  // [2] = largest pool seen
            }
            catch (Exception) { }
        }

        // JobYieldRoad's TrafficCreateHook and CplNpcCarHook: an object made inside the current NPC GetVehicle
        static void CplCreated(string what, uint us)
        {
            sCplCreateUs += us;
            sCplMade = sCplMade == null ? what : sCplMade + "+" + what;
        }

        public class CplNpcCarHook
        {
            public CarNpcWithNpcDriver CreateHook(CarNpcManager.NpcCars car)
            {
                if (!sCplTimed || sCplInWithDriver) return CreateOrig(car);
                uint t = SrcNowUs();
                CarNpcWithNpcDriver r = CreateOrig(car);
                CplCreated(car.ToString(), unchecked(SrcNowUs() - t));
                return r;
            }
            public CarNpcWithNpcDriver CreateOrig(CarNpcManager.NpcCars car) { return null; } // receives CarNpcManager.CreateNpcCar's original header
        }

        // CarNpcManager.CreateNpcCarWithDriver: car + pool driver timed as one (its CreateNpcCar is not counted twice)
        public class CplWithDriverHook
        {
            public CarNpcWithNpcDriver WithHook(CarNpcManager.NpcCars car)
            {
                if (!sCplTimed) return WithOrig(car);
                uint t = SrcNowUs();
                CarNpcWithNpcDriver r;
                sCplInWithDriver = true;
                try { r = WithOrig(car); }
                finally { sCplInWithDriver = false; }
                CplCreated(car + " with driver", unchecked(SrcNowUs() - t));
                return r;
            }
            public CarNpcWithNpcDriver WithOrig(CarNpcManager.NpcCars car) { return null; } // receives CarNpcManager.CreateNpcCarWithDriver's original header
        }

        public class CplSearchHook
        {
            public Vehicle SearchHook(Lot lot, bool bAddPending, bool bAllowBikes, bool bIgnoreCanDrive, bool bAllowUFO)
            {
                if (!sCplTimed) return SearchOrig(lot, bAddPending, bAllowBikes, bIgnoreCanDrive, bAllowUFO);
                uint t = SrcNowUs();
                Vehicle r = SearchOrig(lot, bAddPending, bAllowBikes, bIgnoreCanDrive, bAllowUFO);
                CplAdd("~owned-car search", unchecked(SrcNowUs() - t), 0);
                return r;
            }
            public Vehicle SearchOrig(Lot lot, bool bAddPending, bool bAllowBikes, bool bIgnoreCanDrive, bool bAllowUFO) { return null; } // receives Sim.GetOwnedAndUsableVehicle(Lot, bool, bool, bool, bool)'s original header
        }

        public class CplParkHook
        {
            public void ParkHook(Lot targetlot, Sim driver)
            {
                CarOwnable car = (CarOwnable)(object)this;
                if (!car.GeneratedOwnableForNpc || !CplLogOn()) { ParkOrig(targetlot, driver); return; }
                uint t = SrcNowUs();
                ParkOrig(targetlot, driver);
                CplAdd("~NPC car park", unchecked(SrcNowUs() - t), 0);
            }
            public void ParkOrig(Lot targetlot, Sim driver) { } // receives CarOwnable.Park(Lot, Sim)'s original header
        }

        static void ApplyCarPool()
        {
            Patch(typeof(CarNpcManager), "CreateNpcCar", new Type[] { typeof(CarNpcManager.NpcCars) }, typeof(CplNpcCarHook), "CreateHook", "CreateOrig");
            Patch(typeof(CarNpcManager), "CreateNpcCarWithDriver", new Type[] { typeof(CarNpcManager.NpcCars) }, typeof(CplWithDriverHook), "WithHook", "WithOrig");
            Patch(typeof(Sim), "GetOwnedAndUsableVehicle", new Type[] { typeof(Lot), typeof(bool), typeof(bool), typeof(bool), typeof(bool) }, typeof(CplSearchHook), "SearchHook", "SearchOrig");
            Patch(typeof(CarOwnable), "Park", new Type[] { typeof(Lot), typeof(Sim) }, typeof(CplParkHook), "ParkHook", "ParkOrig");
        }

        // CarPoolCheck("result"): counters, the split by result kind, and NPCs that got more than one generated car.
        public static object CarPoolCheck(string what)
        {
            try
            {
                int[] c = PatchCounters();
                
                string s = "carpool result (carpoollog " + (CplLogOn() ? "on" : "off") + "): NPC GetVehicle " + c[kCplCalls] + " (" + (c[kCplUs] / 1000) + " ms, " + CplPer(c[kCplUs], c[kCplCalls])
                    + " each), made a car " + c[kCplNew] + " (" + (c[kCplNewUs] / 1000) + " ms, " + CplPer(c[kCplNewUs], c[kCplNew]) + " each, of it creation " + (c[kCplCreateUs] / 1000) + " ms), existing "
                    + (c[kCplCalls] - c[kCplNew]) + " (" + ((c[kCplUs] - c[kCplNewUs]) / 1000) + " ms), errors " + c[kCplErrors];
                List<KeyValuePair<string, long[]>> l = new List<KeyValuePair<string, long[]>>(sCplBy);
                l.Sort(delegate (KeyValuePair<string, long[]> a, KeyValuePair<string, long[]> b) { return b.Value[1].CompareTo(a.Value[1]); });
                System.Text.StringBuilder sb = new System.Text.StringBuilder();
                for (int i = 0, shown = 0; i < l.Count; i++)
                {
                    long[] a = l[i].Value;
                    if (!l[i].Key.StartsWith("~") && shown++ >= 24) continue;  // every "~" row (drops, skips, timings), the 24 costliest others
                    sb.Append((i > 0 ? "; " : "") + l[i].Key + " " + a[0] + " x " + (a[1] / Math.Max(1L, a[0])) + " us (" + (l[i].Key.StartsWith("driver") ? "pool max " + a[2] : "create " + (a[2] / Math.Max(1L, a[0])) + " us") + ", first " + a[3] + " us)");
                }
                int sims = 0, repeat = 0, cars = 0;
                foreach (int n in sCplNewPerSim.Values) { sims++; cars += n; if (n > 1) repeat++; }
                return s + "; by kind: " + sb + "; generated cars " + cars + " for " + sims + " NPCs (" + repeat + " got more than one)"
                    + (sCplLastError.Length > 0 ? "; error " + sCplLastError : "");
            }
            catch (Exception e) { return "CarPoolCheck: " + e.GetType().Name + ": " + e.Message; }
        }
    }
}
