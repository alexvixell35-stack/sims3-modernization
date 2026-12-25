using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;

namespace Ts3Agent
{
    // carhomepark_force (repros carhomeparkhh-force, carhomepark-force; docs/2663): test set-up only.
    //   {op: "run", case: "hh"}: SIMULATED, one command, no Sim needs to be at home: a household adult with no vehicle in the
    //     inventory, a new home-owned "CarSedan" put there, a free parking space at home (one of its own, else a catalogue one
    //     put on the lot), then the fix's listener on EA's Sim.OnLotChangedEvent called with (another lot -> home), the line
    //     below read, and the car and the space made here removed again.
    //   {op: "setup", case: "hh" | "npc"}: a household Sim (hh) or a resident NPC (npc), adult, standing on its home lot,
    //     whose home has a parking space with no car and no reservation; a new "CarSedan" owned by the home lot is put in
    //     the Sim's inventory (the state after a taxi ride home with the car in the pocket).
    //   {op: "trigger"}: raises EA's Sim.OnLotChangedEvent for the Sim with (another lot -> home), the call the last
    //     lines of Sim.InternalOnSetLotCurrent make on an arrival. The fix listens to that event when on at load.
    //   {op: "read"}: the line: where the car is, counter deltas; then the car is removed and its space freed.
    public static partial class Handlers
    {
        static void RegisterForceCarHomePark() { Dispatcher.Register("carhomepark_force", ForceCarHomePark); }

        static string sFchCase = "";
        static Sim sFchSim;
        static Vehicle sFchCar;
        static ParkingSpace sFchSpace;  // made by op run, null when the home has a free one
        static int[] sFchBase;
        static bool sFchRan;
        static readonly int[] kFchSlots = { 29551, 29550, 29553, 29552, 29555 };
        static readonly string[] kFchNames = { "would", "fixed", "household would", "household fixed", "errors" };

        static bool FchFreeSpace(Lot home)
        {
            foreach (ParkingSpace ps in Sims3.Gameplay.Queries.GetObjects<ParkingSpace>(home))
                if (ps != null && ps.ReservedVehicle == null && ps.GetParkedVehicle() == null && !(ps is LargeParkingSpace) && !(ps is WideParkingSpace)) return true;
            return false;
        }

        static object ForceCarHomePark(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "run")
            {
                if (a.Str("case", "hh") != "hh") throw new McpException("carhomepark_force run: only case hh");
                try { return FchRunHh(r); }
                finally { FchUndo(); }
            }
            if (op == "setup")
            {
                FchUndo();
                sFchCase = a.Str("case", "hh");
                if (sFchCase != "hh" && sFchCase != "npc") throw new McpException("carhomepark_force setup: case must be hh or npc");
                Household active = Household.ActiveHousehold;
                sFchSim = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || s.SimDescription == null || s.IsPet || s.Inventory == null || s.Household == null || s.LotHome == null) continue;
                    if ((s.Household == active) != (sFchCase == "hh") || (sFchCase == "npc" && (s.IsSelectable || s.Household.IsServiceNpcHousehold))) continue;
                    if (!s.SimDescription.YoungAdultOrAdult || s.LotCurrent != s.LotHome || !FchFreeSpace(s.LotHome)) continue;
                    sFchSim = s;
                    break;
                }
                if (sFchSim == null) throw new McpException("carhomepark_force setup: no " + (sFchCase == "hh" ? "household" : "resident NPC") + " adult standing on a home lot that has a free parking space");
                sFchCar = GlobalFunctions.CreateObjectOutOfWorld("CarSedan", ProductVersion.BaseGame) as Vehicle;
                if (!(sFchCar is CarOwnable)) { FchUndo(); throw new McpException("carhomepark_force setup: EA's CarSedan could not be made"); }
                sFchCar.SetOwnerLot(sFchSim.LotHome);
                if (!sFchSim.Inventory.TryToAdd(sFchCar)) { FchUndo(); throw new McpException("carhomepark_force setup: the Sim's inventory refused the car"); }
                int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                if (c == null || c.Length <= 29556) { FchUndo(); throw new McpException("carhomepark_force setup: ts3fixes counters missing or too short"); }
                sFchBase = new int[kFchSlots.Length];
                for (int i = 0; i < kFchSlots.Length; i++) sFchBase[i] = c[kFchSlots[i]];
                sFchRan = false;
                r["case"] = sFchCase;
                return r;
            }
            if (op == "trigger")
            {
                if (sFchSim == null || sFchCar == null) throw new McpException("carhomepark_force trigger: no setup");
                Lot other = null;
                foreach (Lot l in LotManager.AllLots) { if (l != null && l != sFchSim.LotHome && l.IsCommunityLot) { other = l; break; } }
                if (other == null) throw new McpException("carhomepark_force trigger: no other lot");
                FieldInfo f = typeof(Sim).GetField("sOnLotChangedDelegates", BindingFlags.Static | BindingFlags.NonPublic);
                if (f == null) throw new McpException("carhomepark_force trigger: Sim.sOnLotChangedDelegates not found");
                Sim.OnLotChanged d = f.GetValue(null) as Sim.OnLotChanged;
                if (d != null) d(sFchSim, other, sFchSim.LotHome);
                r["listeners"] = d == null ? 0 : d.GetInvocationList().Length;
                sFchRan = true;
                return r;
            }
            if (op != "read") throw new McpException("carhomepark_force: op must be run, setup, trigger or read");
            if (!sFchRan || sFchBase == null) throw new McpException("carhomepark_force read: no trigger since setup");
            return FchRead(r);
        }

        // The household case in one command.
        static object FchRunHh(Dictionary<string, object> r)
        {
            FchUndo();
            sFchCase = "hh";
            Household active = Household.ActiveHousehold;
            Lot home = active == null ? null : active.LotHome, other = null;
            if (home == null) throw new McpException("carhomepark_force run: no active household with a home lot");
            foreach (Sim s in active.Sims)
            {
                if (s == null || s.HasBeenDestroyed || s.SimDescription == null || s.IsPet || s.Inventory == null || !s.SimDescription.YoungAdultOrAdult) continue;
                if (s.Inventory.FindAll<IOwnableVehicle, Vehicle>(false).Count > 0) continue;  // the fix would park that one too
                sFchSim = s;
                break;
            }
            if (sFchSim == null) throw new McpException("carhomepark_force run: no household adult without a vehicle in the inventory");
            foreach (Lot l in LotManager.AllLots) { if (l != null && l != home && l.IsCommunityLot) { other = l; break; } }
            if (other == null) throw new McpException("carhomepark_force run: no other lot");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 29556) throw new McpException("carhomepark_force run: ts3fixes counters missing or too short");
            FieldInfo f = typeof(Sim).GetField("sOnLotChangedDelegates", BindingFlags.Static | BindingFlags.NonPublic);
            Sim.OnLotChanged all = f == null ? null : f.GetValue(null) as Sim.OnLotChanged, ours = null;
            if (all != null) foreach (Delegate d in all.GetInvocationList()) if (d.Method.Name == "ChpLotChanged") ours = (Sim.OnLotChanged)d;
            if (ours == null) throw new McpException("carhomepark_force run: the fix is not listening to EA's Sim.OnLotChangedEvent");
            if (!FchFreeSpace(home))
            {
                sFchSpace = FchMakeSpace();
                if (sFchSpace == null) throw new McpException("carhomepark_force run: no free parking space at home and none in the Buy catalogue");
                sFchSpace.SetPosition(home.GetCenterPosition());
                sFchSpace.AddToWorld();
                if (!FchFreeSpace(home)) throw new McpException("carhomepark_force run: the parking space put on the home lot is not counted there");
            }
            sFchCar = GlobalFunctions.CreateObjectOutOfWorld("CarSedan", ProductVersion.BaseGame) as Vehicle;
            if (!(sFchCar is CarOwnable)) throw new McpException("carhomepark_force run: EA's CarSedan could not be made");
            sFchCar.SetOwnerLot(home);
            if (!sFchSim.Inventory.TryToAdd(sFchCar)) throw new McpException("carhomepark_force run: the Sim's inventory refused the car");
            sFchBase = new int[kFchSlots.Length];
            for (int i = 0; i < kFchSlots.Length; i++) sFchBase[i] = c[kFchSlots[i]];
            ours(sFchSim, other, home);
            sFchRan = true;
            return FchRead(r);
        }

        static ParkingSpace FchMakeSpace()
        {
            foreach (BuildBuyProduct p in Catalog())
            {
                string nm = ((p.ObjectInstanceName ?? "") + "|" + (p.CatalogName ?? "")).ToLowerInvariant();
                if (nm.IndexOf("parking", StringComparison.Ordinal) < 0 && nm.IndexOf("driveway", StringComparison.Ordinal) < 0) continue;
                GameObject g = null;
                try { g = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                if (g == null) continue;
                if (g is ParkingSpace && !(g is LargeParkingSpace) && !(g is WideParkingSpace)) return (ParkingSpace)g;
                try { g.Destroy(); } catch (Exception) { }
            }
            return null;
        }

        static object FchRead(Dictionary<string, object> r)
        {
            string sw = sFchCase == "hh" ? "carhomeparkhh" : "carhomepark";
            bool? on = ModOn(sw);
            int[] cc = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            string deltas = "";
            for (int i = 0; i < kFchSlots.Length; i++)
            {
                int d = cc[kFchSlots[i]] - sFchBase[i];
                r[kFchNames[i]] = d;
                deltas += ", " + kFchNames[i] + " +" + d;
            }
            bool gone = sFchCar.HasBeenDestroyed;
            bool inInv = !gone && sFchCar.InInventory, parked = !gone && !inInv && sFchCar.Parent is ParkingSpace && sFchCar.Parent.LotCurrent == sFchSim.LotHome;
            string where = gone ? "destroyed" : inInv ? "still in the inventory" : parked ? "parked in a home space" : "loose";
            string verdict = inInv ? "BROKEN" : parked ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): the pocketed household car after the Sim arrived home with a free space: " + where + deltas + "; verdict: " + verdict;
            FchUndo();
            return r;
        }

        static void FchUndo()
        {
            if (sFchCar != null && !sFchCar.HasBeenDestroyed)
            {
                ParkingSpace ps = sFchCar.Parent as ParkingSpace;
                if (ps != null) { ps.UnReserveSpot(sFchCar as IUsesParkingSpace); sFchCar.UnParent(); }
                if (sFchCar.InInventory && sFchCar.ItemComp != null && sFchCar.ItemComp.InventoryParent != null) sFchCar.ItemComp.InventoryParent.RemoveByForce(sFchCar);
                sFchCar.Destroy();
            }
            if (sFchSpace != null && !sFchSpace.HasBeenDestroyed) sFchSpace.Destroy();
            sFchSpace = null;
            sFchCar = null;
            sFchSim = null;
            sFchRan = false;
        }
    }
}
