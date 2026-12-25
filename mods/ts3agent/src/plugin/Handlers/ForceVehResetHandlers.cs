using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // vehreset_force (repros vehresetpockethh-force, vehresetpocket-force, ageupvehkeep-force; docs/2662): test set-up only.
    //   {op: "setup", case: "hh" | "npc"}: a household Sim (hh) or an instantiated resident NPC adult (npc), a new "CarSedan"
    //     owned by that Sim's home lot placed in the world at the Sim, with PendingUse set as EA's Sim.GetVehicle sets it.
    //   {op: "setup", case: "ageup"}: an adult household Sim, a child's bike ("BicycleChildStreet") owned by the home lot placed
    //     at a community lot's entry, reserved by the Sim (the state of a child that rode there and then aged up).
    //   {op: "trigger"}: hh / npc: EA's PutInDriver seats the Sim, then the Sim is reset (EA's SittingInVehicle.OnReset, the
    //     fix's hook when on at load). ageup: EA's Sim.SetReservedVehicle(null), the call AgingState makes for a new teen.
    //   {op: "run", case: "hh"}: SIMULATED, one command: the hh set-up, PutInDriver, then EA's Posture.OnReset(sim) called directly
    //     (the line Sim's reset runs, with the fix's hook), the line below read at once, and everything removed again. Read later, the
    //     state is another one: getting in reserves the car, and when the Sim arrives on the home lot EA parks a reserved car.
    //   {op: "read"}: the line: the flag, where the vehicle is, counter deltas; then what was made here is removed.
    public static partial class Handlers
    {
        static void RegisterForceVehReset() { Dispatcher.Register("vehreset_force", ForceVehReset); }

        static string sFvrCase = "";
        static Sim sFvrSim;
        static Vehicle sFvrVeh;
        static int[] sFvrBase;
        static bool sFvrRan;
        static readonly int[] kFvrSlots = { 29522, 29521, 29523, 29528, 29531, 29530, 29525 };
        static readonly string[] kFvrNames = { "would", "fixed", "household would", "household fixed", "ageup would", "ageup fixed", "errors" };

        static object ForceVehReset(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "run")
            {
                if (a.Str("case", "hh") != "hh") throw new McpException("vehreset_force run: only case hh");
                try
                {
                    FvrSetup(a, r);
                    sFvrVeh.PutInDriver(sFvrSim);
                    if (sFvrVeh.Driver != sFvrSim || !(sFvrSim.Posture is SittingInVehicle)) throw new McpException("vehreset_force run: EA's PutInDriver did not seat the Sim");
                    sFvrSim.Posture = sFvrSim.Posture.OnReset(sFvrSim);  // EA's Sim reset does the same; OnReset also asks for the Sim's full reset
                    sFvrRan = true;
                    return FvrRead(r);
                }
                finally { FvrUndo(); }
            }
            if (op == "setup") return FvrSetup(a, r);
            if (op == "trigger")
            {
                if (sFvrSim == null || sFvrVeh == null) throw new McpException("vehreset_force trigger: no setup");
                if (sFvrCase == "ageup") sFvrSim.SetReservedVehicle(null);
                else
                {
                    sFvrVeh.PutInDriver(sFvrSim);
                    if (sFvrVeh.Driver != sFvrSim) throw new McpException("vehreset_force trigger: EA's PutInDriver did not seat the Sim");
                    sFvrSim.SetObjectToReset();
                }
                sFvrRan = true;
                return r;
            }
            if (op != "read") throw new McpException("vehreset_force: op must be run, setup, trigger or read");
            return FvrRead(r);
        }

        static object FvrSetup(Args a, Dictionary<string, object> r)
        {
            FvrUndo();
            sFvrCase = a.Str("case", "hh");
            if (sFvrCase != "hh" && sFvrCase != "npc" && sFvrCase != "ageup") throw new McpException("vehreset_force setup: case must be hh, npc or ageup");
            Household active = Household.ActiveHousehold;
            if (active == null || active.LotHome == null) throw new McpException("vehreset_force setup: no active household with a home lot");
            sFvrSim = null;
            if (sFvrCase == "npc")
            {
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || s.SimDescription == null || s.IsPet || s.IsSelectable || s.Household == null || s.Household == active) continue;
                    if (s.LotHome == null || s.Household.IsServiceNpcHousehold || !s.SimDescription.YoungAdultOrAdult || s.Parent != null || s.Inventory == null) continue;
                    sFvrSim = s;
                    break;
                }
            }
            else
            {
                foreach (Sim s in active.Sims)
                {
                    if (s == null || s.HasBeenDestroyed || s.SimDescription == null || s.Inventory == null || s.Parent != null) continue;
                    if (!s.SimDescription.YoungAdultOrAdult) continue;
                    if (sFvrCase == "hh" && s.GetReservedVehicle() != null) continue;  // getting in would replace it
                    sFvrSim = s;
                    break;
                }
            }
            if (sFvrSim == null) throw new McpException("vehreset_force setup: no " + (sFvrCase == "npc" ? "instantiated resident NPC adult" : "adult household Sim") + " on foot");
            Lot home = sFvrSim.LotHome;
            Vector3 pos = sFvrSim.Position;
            if (sFvrCase == "ageup")
            {
                sFvrVeh = GlobalFunctions.CreateObjectOutOfWorld("BicycleChildStreet", ProductVersion.BaseGame) as Vehicle;
                // a place at home must exist for the bike: a rack, or a household Sim whose inventory takes a child's bike
                bool place = Sims3.Gameplay.Queries.GetObjects<BikeRack>(home).Length > 0;
                foreach (Sim m in active.Sims) if (m != null && m.SimDescription != null && m.SimDescription.Child) place = true;
                if (!place) { FvrUndo(); throw new McpException("vehreset_force setup: the household has no child and no bike rack at home, so no place can take a child's bike"); }
                Lot away = null;
                foreach (Lot l in LotManager.AllLots) { if (l != null && l.IsCommunityLot && l != home) { away = l; break; } }
                if (away == null) { FvrUndo(); throw new McpException("vehreset_force setup: no community lot"); }
                pos = away.EntryPoint();
            }
            else sFvrVeh = GlobalFunctions.CreateObjectOutOfWorld("CarSedan", ProductVersion.BaseGame) as Vehicle;
            IOwnableVehicle ov = sFvrVeh as IOwnableVehicle;
            if (ov == null) { FvrUndo(); throw new McpException("vehreset_force setup: EA's vehicle could not be made"); }
            sFvrVeh.SetOwnerLot(home);
            sFvrVeh.SetPosition(pos);
            sFvrVeh.AddToWorld();
            if (sFvrCase == "ageup")
            {
                if (ov.CanBeUsedBy(sFvrSim, true)) { FvrUndo(); throw new McpException("vehreset_force setup: the adult can use the child's bike"); }
                if (sFvrVeh.LotCurrent == home) { FvrUndo(); throw new McpException("vehreset_force setup: the bike is on the home lot"); }
                if (sFvrSim.GetReservedVehicle() != null) { FvrUndo(); throw new McpException("vehreset_force setup: the Sim already has a reserved vehicle"); }
                sFvrSim.SetReservedVehicle(sFvrVeh);
                if (sFvrSim.GetReservedVehicle() != sFvrVeh) { FvrUndo(); throw new McpException("vehreset_force setup: the reservation did not take"); }
            }
            else ov.PendingUse = true;
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 29532) { FvrUndo(); throw new McpException("vehreset_force setup: ts3fixes counters missing or too short"); }
            sFvrBase = new int[kFvrSlots.Length];
            for (int i = 0; i < kFvrSlots.Length; i++) sFvrBase[i] = c[kFvrSlots[i]];
            sFvrRan = false;
            r["case"] = sFvrCase;
            return r;
        }

        static object FvrRead(Dictionary<string, object> r)
        {
            if (!sFvrRan || sFvrBase == null) throw new McpException("vehreset_force read: no trigger since setup");
            string sw = sFvrCase == "hh" ? "vehresetpockethh" : sFvrCase == "npc" ? "vehresetpocket" : "ageupvehkeep";
            bool? on = ModOn(sw);
            int[] cc = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            string deltas = "";
            for (int i = 0; i < kFvrSlots.Length; i++)
            {
                int d = cc[kFvrSlots[i]] - sFvrBase[i];
                r[kFvrNames[i]] = d;
                deltas += ", " + kFvrNames[i] + " +" + d;
            }
            bool gone = sFvrVeh.HasBeenDestroyed;
            bool flagged = !gone && ((IOwnableVehicle)sFvrVeh).PendingUse;
            bool inInv = !gone && sFvrVeh.InInventory, loose = !gone && !inInv && sFvrVeh.Parent == null;
            bool seated = !gone && sFvrVeh.Driver != null;
            bool notHome = !gone && !inInv && sFvrVeh.LotCurrent != sFvrSim.LotHome;
            string where = gone ? "destroyed" : sFvrCase == "ageup" ? (notHome ? "still away from home" : "brought home") : inInv ? "in an inventory" : loose ? "loose in the world" : "parked";
            string verdict, line;
            if (sFvrCase == "ageup")
            {
                verdict = gone ? "NOBUG" : notHome ? "BROKEN" : "FIXED";
                line = "ageupvehkeep force (switch " + (on == true ? "on" : "off") + "): the child's bike after its reservation was cleared: " + where + deltas + "; verdict: " + verdict;
            }
            else
            {
                verdict = gone || seated ? "NOBUG" : flagged && loose ? "BROKEN" : !flagged && !loose ? "FIXED" : "NOBUG";
                line = sw + " force (switch " + (on == true ? "on" : "off") + "): the car after its driver was reset: " + (flagged ? "still flagged in use" : "flag clear") + ", " + where + deltas + "; verdict: " + verdict;
            }
            r["line"] = line;
            FvrUndo();
            return r;
        }

        static void FvrUndo()
        {
            if (sFvrSim != null && !sFvrSim.HasBeenDestroyed && sFvrVeh != null && sFvrSim.GetReservedVehicle() == sFvrVeh) sFvrSim.SetReservedVehicle(null);
            if (sFvrVeh != null && !sFvrVeh.HasBeenDestroyed)
            {
                if (sFvrVeh.Driver != null) sFvrVeh.GetOut(sFvrVeh.Driver, true);
                if (sFvrVeh.InInventory && sFvrVeh.ItemComp != null && sFvrVeh.ItemComp.InventoryParent != null) sFvrVeh.ItemComp.InventoryParent.RemoveByForce(sFvrVeh);
                sFvrVeh.Destroy();
            }
            sFvrVeh = null;
            sFvrSim = null;
            sFvrRan = false;
        }
    }
}
