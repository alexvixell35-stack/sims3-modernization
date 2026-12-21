using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // travelnewcar / travelnewcarhh (kTravelNewCar / kTravelNewCarHh, default off; docs/2217). [verified, decompiled] A trip
    // packs the travellers' and the family inventory (GameStates.SwitchWorlds -> Bin.ExportHouseholdForTravel) and creates
    // every packed object again on the other side (InWorldState -> GameStates.ImportTravellingHousehold / PostTravelingFixUp
    // -> Bin.ImportSim / ImportHouseholdInventories, only while GameStates.IsTravelling). CarOwnable.OnCreation sets
    // TimeOfPurchase = now and CarOwnable exports nothing of its own (only CreateSound in ImportContent), so every car that
    // travelled counts as bought this minute: IsNewCar (TimeOfPurchase within BuffNewCarSmell.DaysOfNewCarSmell, 4 days) gives
    // New Car Smell to everyone who gets in (OnCarEntered -> AddElementPaused, unpaused while driving: the "16 m" moodlet)
    // and the "New Car" topic on placement, after every trip, there and back, with nothing bought.
    // Fix: BuffManager.StoreBuffsForTravel (already hooked by BfxStoreHook, BuffFix.cs; runs for each traveller before the
    // household is packed) records the age of each car in the traveller's and the family inventory, by car type in packing
    // order; a car created while GameStates.IsTravelling takes the oldest record of its type back (TimeOfPurchase = now -
    // age). A car bought before the trip keeps its remaining new-car days; a car with no record stays EA's. No save or
    // export hook. Household rule: travelnewcar acts for non-household travellers, travelnewcarhh widens it to household,
    // selected and unknown-scope Sims (records are made only for Sims the switches cover). Installed only when travelnewcar
    // is on at load (ApplyTuned). Counters: [12050] car ages recorded, [12051] travelled cars given their age back,
    // [12052] cars created during travel with no record (EA's purchase time kept), [12053] errors, [16254] would (a car of a
    // traveller the switches do not cover created during travel: EA's fresh purchase time kept, counted only).
    // Check: reflect_call Ts3Fixes.Fixes.TravelNewCarCheck.
    public static partial class Fixes
    {
        const int kTncRecorded = 12050, kTncRestored = 12051, kTncNoRecord = 12052, kTncErrors = 12053, kTncWould = 16254;  // block 12050-12099 (docs/registry.md)
        // car type -> ages (sim minutes since purchase) of the travellers' cars, oldest record first
        static readonly Dictionary<string, Queue<float>> sTncAges = new Dictionary<string, Queue<float>>();
        // car type -> cars of travellers the switches do not cover (switch off): counted as would on the other side, never changed
        static readonly Dictionary<string, int> sTncOff = new Dictionary<string, int>();
        static readonly Dictionary<ulong, bool> sTncFamily = new Dictionary<ulong, bool>();  // households whose family inventory is recorded
        static DateAndTime sTncStamp;  // sim time of the last record; records older than an hour belong to an earlier trip
        static bool sTncHave, sTravelNewCarReady;

        static void ApplyTravelNewCar()
        {
            if (!Instantiator.kTravelNewCar) return;
            sTravelNewCarReady = Patch(typeof(CarOwnable), "OnCreation", Type.EmptyTypes, typeof(TncCarHook), "CreateHook", "CreateOrig");
            if (!sTravelNewCarReady) AppliedLog().Add("travelnewcar: off");
        }

        // From BfxStoreHook.StoreHook, before the buffs are stored (bm: the traveller's BuffManager).
        internal static void TncRecord(BuffManager bm)
        {
            if (!sTravelNewCarReady || bm == null) return;
            try
            {
                Sim sim = bm.Actor;
                if (sim == null) return;
                bool apply = BuffFixCore.Applies(ShortcutOn("travelnewcar"), ShortcutOn("travelnewcarhh"), IsPlayerSim(sim));
                DateAndTime now = SimClock.CurrentTime();
                if (!sTncHave || Math.Abs(SimClock.ElapsedTime(TimeUnit.Hours, sTncStamp, now)) > 1f) { sTncAges.Clear(); sTncFamily.Clear(); sTncOff.Clear(); }
                sTncStamp = now;
                sTncHave = true;
                TncAdd(sim.Inventory, apply);  // switch off for this Sim: read-only, counted as would on arrival
                Household hh = sim.Household;
                if (hh != null && hh.SharedFamilyInventory != null && !sTncFamily.ContainsKey(hh.HouseholdId))
                {
                    sTncFamily[hh.HouseholdId] = true;
                    TncAdd(hh.SharedFamilyInventory.Inventory, apply);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kTncErrors]++; }
        }

        static void TncCountOff(Inventory inv)
        {
            if (inv == null) return;
            foreach (CarOwnable car in inv.FindAll<CarOwnable>(false))
            {
                string k = car.GetType().FullName;
                int n;
                sTncOff.TryGetValue(k, out n);
                sTncOff[k] = n + 1;
            }
        }

        static void TncAdd(Inventory inv, bool apply)
        {
            if (inv == null) return;
            if (!apply) { TncCountOff(inv); return; }
            foreach (CarOwnable car in inv.FindAll<CarOwnable>(false))
            {
                string k = car.GetType().FullName;
                Queue<float> q;
                if (!sTncAges.TryGetValue(k, out q)) sTncAges[k] = q = new Queue<float>();
                q.Enqueue(Math.Max(0f, SimClock.ElapsedTime(TimeUnit.Minutes, car.TimeOfPurchase)));
                PatchCounters()[kTncRecorded]++;
            }
        }

        public class TncCarHook
        {
            public void CreateHook()
            {
                CreateOrig();
                if (!sTncHave || !GameStates.IsTravelling) return;
                try
                {
                    CarOwnable car = (CarOwnable)(object)this;
                    Queue<float> q;
                    string k = car.GetType().FullName;
                    int off;
                    if (!sTncAges.TryGetValue(k, out q) || q.Count == 0)
                    {
                        if (sTncOff.TryGetValue(k, out off) && off > 0) { sTncOff[k] = off - 1; PatchCounters()[kTncWould]++; return; }  // EA's fresh purchase time kept
                        PatchCounters()[kTncNoRecord]++;
                        return;
                    }
                    car.TimeOfPurchase = SimClock.Subtract(SimClock.CurrentTime(), TimeUnit.Minutes, q.Dequeue());
                    PatchCounters()[kTncRestored]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTncErrors]++; }
            }
            public void CreateOrig() { } // receives CarOwnable.OnCreation's original header
        }

        // Check: the household's cars that count as new, its Sims' New Car Smell and New Stuff moodlets, and the counters.
        public static string TravelNewCarCheck()
        {
            int[] c = PatchCounters();
            int cars = 0, newCars = 0, smell = 0, stuff = 0;
            Household hh = Household.ActiveHousehold;
            if (hh != null)
            {
                List<Inventory> invs = new List<Inventory>();
                if (hh.SharedFamilyInventory != null) invs.Add(hh.SharedFamilyInventory.Inventory);
                foreach (Sim s in hh.Sims)
                {
                    invs.Add(s.Inventory);
                    if (s.BuffManager == null) continue;
                    if (s.BuffManager.HasElement(BuffNames.NewCarSmell)) smell++;
                    if (s.BuffManager.HasElement(BuffNames.NewStuff)) stuff++;
                }
                foreach (Inventory inv in invs)
                {
                    if (inv == null) continue;
                    foreach (CarOwnable car in inv.FindAll<CarOwnable>(false)) { cars++; if (car.IsNewCar) newCars++; }
                }
                if (hh.LotHome != null)
                    foreach (CarOwnable car in hh.LotHome.GetObjects<CarOwnable>()) { cars++; if (car.IsNewCar) newCars++; }
            }
            return "travelnewcar: household cars " + cars + ", new " + newCars + "; Sims with NewCarSmell " + smell + ", NewStuff " + stuff
                + "; switch " + ShortcutOn("travelnewcar") + "/" + ShortcutOn("travelnewcarhh") + ", ready " + sTravelNewCarReady
                + ", travelling " + GameStates.IsTravelling + "; recorded " + c[kTncRecorded] + ", restored " + c[kTncRestored]
                + ", no record " + c[kTncNoRecord] + ", errors " + c[kTncErrors];
        }
    }
}
