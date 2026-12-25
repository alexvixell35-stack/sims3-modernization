using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // travel_car and trip_watch: setup and read-outs for repros that run a real trip (travel-newcar, docs/2217).
    //   travel_car {op: "add", label, days, family?, sim?}  a car of a type the household has no car of yet (the game's
    //       purchasable list, cheapest first), owner lot = home, into the Sim's inventory (default the active Sim, or an adult
    //       of the household when the active Sim is a child: EA lets only teens and older carry a car) or the
    //       family inventory; TimeOfPurchase = now - days. The label is kept per car type: a trip creates every packed car
    //       again (new object id), so the type is what finds the car on the other side.
    //   travel_car {op: "age"}  every labelled car of the household back to its days (the next trip of the same load).
    //   travel_car {op: "check", arm: "off" | "on"}  every labelled car with its age and IsNewCar, and a verdict: BROKEN =
    //       the "old" car counts as new; FIXED = it does not, and the "fresh" car (the control: bought days ago, before the
    //       trip) is still new with about its days. "(switch <arm>)" names the arm set by the step before.
    //   trip_watch {op: "report"}  per household Sim: Energy, the moodlets with minutes left, New Car Smell / New Stuff;
    //       the household's funds and unpaid bills (raw data across a trip).
    //   trip_watch {op: "bills", add}  adds to the active household's unpaid bills (on a trip: the travel household's).
    public static partial class Handlers
    {
        static void RegisterTravelCar()
        {
            Dispatcher.Register("travel_car", TravelCar);
            Dispatcher.Register("trip_watch", TripWatch);
        }

        static readonly Dictionary<string, string> sTcLabel = new Dictionary<string, string>();  // car type -> label
        static readonly Dictionary<string, float> sTcDays = new Dictionary<string, float>();     // label -> days since purchase

        // every car of the active household: Sim inventories, the family inventory, the home lot
        static List<KeyValuePair<CarOwnable, string>> TcCars(Household hh)
        {
            List<KeyValuePair<CarOwnable, string>> list = new List<KeyValuePair<CarOwnable, string>>();
            if (hh == null) return list;
            foreach (Sim s in hh.AllActors)
                if (s.Inventory != null)
                    foreach (CarOwnable c in s.Inventory.FindAll<CarOwnable>(false)) list.Add(new KeyValuePair<CarOwnable, string>(c, "a Sim's inventory"));
            if (hh.SharedFamilyInventory != null && hh.SharedFamilyInventory.Inventory != null)
                foreach (CarOwnable c in hh.SharedFamilyInventory.Inventory.FindAll<CarOwnable>(false)) list.Add(new KeyValuePair<CarOwnable, string>(c, "family inventory"));
            if (hh.LotHome != null)
                foreach (CarOwnable c in hh.LotHome.GetObjects<CarOwnable>()) list.Add(new KeyValuePair<CarOwnable, string>(c, "home lot"));
            return list;
        }

        // op find: the test cars in the whole town. Read-only. Cars are told apart by type and by the lot they belong to: "driven" = one of
        // the household's is in use, "elsewhere" = it is on another lot, on the road or in somebody else's inventory, "gone" = no car of
        // this type belongs to the household; cars of the same type that belong to others are only counted.
        static string TcFind(string arm, string when, Household hh)
        {
            List<KeyValuePair<CarOwnable, string>> all = new List<KeyValuePair<CarOwnable, string>>(TcCars(hh));
            Dictionary<CarOwnable, bool> seen = new Dictionary<CarOwnable, bool>();
            foreach (KeyValuePair<CarOwnable, string> kv in all) seen[kv.Key] = true;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s.Inventory != null && s.Household != hh)
                    foreach (CarOwnable c in s.Inventory.FindAll<CarOwnable>(false)) if (!seen.ContainsKey(c)) { seen[c] = true; all.Add(new KeyValuePair<CarOwnable, string>(c, "another Sim's inventory")); }
            foreach (Household h in Household.sHouseholdList)
                if (h != hh && h.SharedFamilyInventory != null && h.SharedFamilyInventory.Inventory != null)
                    foreach (CarOwnable c in h.SharedFamilyInventory.Inventory.FindAll<CarOwnable>(false)) if (!seen.ContainsKey(c)) { seen[c] = true; all.Add(new KeyValuePair<CarOwnable, string>(c, "another family's inventory")); }
            foreach (CarOwnable c in Sims3.Gameplay.Queries.GetObjects<CarOwnable>())
                if (!seen.ContainsKey(c)) { seen[c] = true; all.Add(new KeyValuePair<CarOwnable, string>(c, c.InInventory ? "an inventory" : c.LotCurrent == null || c.LotCurrent.IsWorldLot ? "on the road" : "another lot")); }
            List<string> parts = new List<string>();
            foreach (KeyValuePair<string, string> lab in sTcLabel)
            {
                string best = null;
                int others = 0;
                foreach (KeyValuePair<CarOwnable, string> kv in all)
                {
                    CarOwnable c = kv.Key;
                    if (c.HasBeenDestroyed || c.GetType().FullName != lab.Key) continue;
                    bool home = kv.Value == "a Sim's inventory" || kv.Value == "family inventory";
                    if (!home && (hh.LotHome == null || c.GetOwnerLot() != hh.LotHome)) { others++; continue; }
                    string at = (c.InUse ? "driven" : home || kv.Value == "home lot" ? "at home" : "elsewhere") + " (" + kv.Value + ", age " + TcAge(c).ToString("0.00") + " d)";
                    best = best == null ? at : best + " + " + at;
                }
                parts.Add(lab.Value + " car " + (best ?? "gone") + ", same type of others " + others);
            }
            if (parts.Count == 0) throw new McpException("no labelled car (travel_car add first)");
            string line = "travel_car find (switch " + arm + ", " + when + "): " + string.Join("; ", parts.ToArray()) + "; cars in town " + all.Count + "; world " + GameUtils.GetCurrentWorld();
            return line;
        }

        static float TcAge(CarOwnable c) { return SimClock.ElapsedTime(TimeUnit.Days, c.TimeOfPurchase); }

        static object TravelCar(Args a)
        {
            RequireLive();
            Household hh = Household.ActiveHousehold;
            if (hh == null) throw new McpException("no active household");
            string op = a.Str("op", "check");
            if (op == "add") return TcAdd(a, hh);
            if (op == "find") return TcFind(a.Str("arm", "?"), a.Str("when", "now"), hh);
            if (op == "age")
            {
                int n = 0;
                foreach (KeyValuePair<CarOwnable, string> kv in TcCars(hh))
                {
                    string label;
                    if (!sTcLabel.TryGetValue(kv.Key.GetType().FullName, out label)) continue;
                    kv.Key.TimeOfPurchase = SimClock.Subtract(SimClock.CurrentTime(), TimeUnit.Days, sTcDays[label]);
                    n++;
                }
                if (n == 0) throw new McpException("no labelled car in the household (travel_car add first)");
            }
            else if (op != "check") throw new McpException("op must be add, age, check or find");
            return TcCheck(a.Str("arm", "?"), hh);
        }

        // CarOwnable.CanAddToInventory takes only the inventory of a teen or older.
        static Sim TcCarrier(Household hh)
        {
            Sim s = Util.ActiveSim();
            if (s.SimDescription.TeenOrAbove) return s;
            foreach (Sim o in hh.AllActors)
                if (o.SimDescription.IsHuman && o.SimDescription.YoungAdultOrAbove && o.Inventory != null) return o;
            throw new McpException("no Sim of the household may carry a car (teen or older)");
        }

        static object TcAdd(Args a, Household hh)
        {
            string label = a.Str("label");
            float days = (float)a.Double("days");
            Sim s = a.Has("sim") ? Util.FindSim(a, "sim") : TcCarrier(hh);
            if (s.LotHome == null) throw new McpException("the Sim has no home lot");
            Dictionary<string, bool> have = new Dictionary<string, bool>();
            foreach (KeyValuePair<CarOwnable, string> kv in TcCars(hh)) have[kv.Key.GetType().FullName] = true;
            List<Vehicle.VehicleInfo> infos = new List<Vehicle.VehicleInfo>(ParkingSpace.sPurchasableVehicleInfo);
            infos.Sort(delegate (Vehicle.VehicleInfo x, Vehicle.VehicleInfo y) { return x.Cost.CompareTo(y.Cost); });
            List<string> log = new List<string>();
            CarOwnable car = null;
            foreach (Vehicle.VehicleInfo vi in infos)
            {
                GameObject go;
                try { go = GlobalFunctions.CreateObjectOutOfWorld(vi.MedatorName, vi.ProdVersion) as GameObject; }
                catch (Exception e) { log.Add(vi.MedatorName + ": " + e.GetType().Name); continue; }
                if (go == null) continue;
                CarOwnable c = go as CarOwnable;
                if (c == null || have.ContainsKey(c.GetType().FullName) || sTcLabel.ContainsKey(c.GetType().FullName)) { go.Destroy(); continue; }
                car = c;
                break;
            }
            if (car == null) throw new McpException("no car type the household does not own yet: " + string.Join("; ", log.ToArray()));
            car.SetOwnerLot(s.LotHome);
            bool family = a.Bool("family", false);
            Inventory inv = family ? (hh.SharedFamilyInventory != null ? hh.SharedFamilyInventory.Inventory : null) : s.Inventory;
            if (inv == null || !inv.TryToAdd(car)) { car.Destroy(); throw new McpException("the " + (family ? "family" : "Sim's") + " inventory refused the car (Sim a teen or older " + s.SimDescription.TeenOrAbove + ")"); }
            car.TimeOfPurchase = SimClock.Subtract(SimClock.CurrentTime(), TimeUnit.Days, days);
            sTcLabel[car.GetType().FullName] = label;
            sTcDays[label] = days;
            Dictionary<string, object> r = Util.Obj();
            r["label"] = label;
            r["type"] = car.GetType().Name;
            r["where"] = family ? "family inventory" : "a Sim's inventory";
            r["age_days"] = Math.Round(TcAge(car), 2);
            r["is_new"] = car.IsNewCar;
            return r;
        }

        static string TcCheck(string arm, Household hh)
        {
            List<string> parts = new List<string>();
            float oldAge = -1f, freshAge = -1f;
            bool oldNew = false, freshNew = false;
            int other = 0, otherNew = 0;
            foreach (KeyValuePair<CarOwnable, string> kv in TcCars(hh))
            {
                CarOwnable c = kv.Key;
                string label;
                if (!sTcLabel.TryGetValue(c.GetType().FullName, out label)) { other++; if (c.IsNewCar) otherNew++; continue; }
                float age = TcAge(c);
                parts.Add(label + " car " + c.GetType().Name + " (" + kv.Value + ") age " + age.ToString("0.00") + " d, new " + c.IsNewCar);
                if (label == "old") { oldAge = age; oldNew = c.IsNewCar; }
                else if (label == "fresh") { freshAge = age; freshNew = c.IsNewCar; }
            }
            string verdict;
            if (oldAge < 0f) verdict = "NO CASE (the old car is not in the household)";
            else if (oldNew) verdict = "BROKEN";
            else if (freshAge < 0f) verdict = "NO CASE (the fresh car is not in the household)";
            else if (freshNew && freshAge >= 0.75f * sTcDays["fresh"]) verdict = "FIXED";
            else verdict = "WRONG (control: the fresh car lost its remaining new days)";
            return "travel_car (switch " + arm + "): " + string.Join("; ", parts.ToArray()) + "; other cars " + other + ", new " + otherNew
                + "; world " + GameUtils.GetCurrentWorld() + ", travelling " + GameStates.IsTravelling + "; verdict: " + verdict;
        }

        static object TripWatch(Args a)
        {
            RequireLive();
            Household hh = Household.ActiveHousehold;
            if (hh == null) throw new McpException("no active household");
            string op = a.Str("op", "report");
            if (op == "bills") hh.UnpaidBills += (int)a.Long("add");
            else if (op != "report") throw new McpException("op must be report or bills");
            Dictionary<string, object> r = Util.Obj();
            r["world"] = GameUtils.GetCurrentWorld().ToString();
            r["clock"] = SimClock.CurrentTime().ToString();
            r["funds"] = hh.FamilyFunds;
            r["unpaid_bills"] = hh.UnpaidBills;
            int smell = 0, stuff = 0;
            Dictionary<string, object> sims = Util.Obj();
            foreach (Sim s in hh.AllActors)
            {
                Dictionary<string, object> d = Util.Obj();
                if (s.Motives != null && s.Motives.HasMotive(CommodityKind.Energy)) d["energy"] = Util.Round(s.Motives.GetValue(CommodityKind.Energy));
                if (s.BuffManager != null)
                {
                    if (s.BuffManager.HasElement(BuffNames.NewCarSmell)) smell++;
                    if (s.BuffManager.HasElement(BuffNames.NewStuff)) stuff++;
                }
                d["moodlets"] = BuffList(s);
                sims["Sim " + (sims.Count + 1) + ", " + s.SimDescription.Age] = d;
            }
            r["new_car_smell"] = smell;
            r["new_stuff"] = stuff;
            r["sims"] = sims;
            return r;
        }
    }
}
