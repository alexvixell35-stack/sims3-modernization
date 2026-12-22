using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // vehrespect_force (repros vehrespectownerhh-force, vehrespectowner-force; docs/2664): test set-up only.
    //   {op: "setup", case: "hh" | "npc"}: a household (the active one, or a resident NPC one) with an adult B that holds no
    //     vehicle and has no reserved or preferred vehicle, and another member A. Two new cars ("CarSedan", "CarNormal1")
    //     owned by the home lot go into B's inventory. EA's B.GetOwnedAndUsableVehicle picks one (nothing is claimed yet);
    //     A's preferred vehicle is set to that one with EA's SetPreferredVehicle.
    //   {op: "trigger"}: EA's B.GetOwnedAndUsableVehicle(home) again.
    //   {op: "read"}: the line: which car EA returned, counter deltas; then A's preference is put back and the cars removed.
    public static partial class Handlers
    {
        static void RegisterForceVehRespect() { Dispatcher.Register("vehrespect_force", ForceVehRespect); }

        static string sFvoCase = "";
        static Sim sFvoA, sFvoB;
        static Vehicle sFvoCar1, sFvoCar2, sFvoClaimed, sFvoGot;
        static IOwnableVehicle sFvoOldPref;
        static int[] sFvoBase;
        static bool sFvoRan;
        static readonly int[] kFvoSlots = { 29561, 29560, 29563, 29562, 29564 };
        static readonly string[] kFvoNames = { "would", "fixed", "household would", "household fixed", "errors" };

        static object ForceVehRespect(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                FvoUndo();
                sFvoCase = a.Str("case", "hh");
                if (sFvoCase != "hh" && sFvoCase != "npc") throw new McpException("vehrespect_force setup: case must be hh or npc");
                Household active = Household.ActiveHousehold;
                sFvoA = null;
                sFvoB = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || s.SimDescription == null || s.IsPet || s.Inventory == null || s.Household == null || s.LotHome == null) continue;
                    if ((s.Household == active) != (sFvoCase == "hh") || (sFvoCase == "npc" && (s.IsSelectable || s.Household.IsServiceNpcHousehold))) continue;
                    if (!s.SimDescription.YoungAdultOrAdult || s.GetReservedVehicle() != null || s.GetPreferredVehicle() != null) continue;
                    if (s.Inventory.FindAll<IOwnableVehicle, Vehicle>(false).Count > 0) continue;
                    Sim other = null;
                    foreach (Sim m in s.Household.Sims) { if (m != null && m != s && !m.HasBeenDestroyed && m.SimDescription != null && !m.IsPet) { other = m; break; } }
                    if (other == null) continue;
                    sFvoB = s;
                    sFvoA = other;
                    break;
                }
                if (sFvoB == null) throw new McpException("vehrespect_force setup: no " + (sFvoCase == "hh" ? "active" : "resident NPC") + " household with an adult that holds no vehicle and a second member in the world");
                Lot home = sFvoB.LotHome;
                sFvoCar1 = GlobalFunctions.CreateObjectOutOfWorld("CarSedan", ProductVersion.BaseGame) as Vehicle;
                sFvoCar2 = GlobalFunctions.CreateObjectOutOfWorld("CarNormal1", ProductVersion.BaseGame) as Vehicle;
                if (!(sFvoCar1 is IOwnableVehicle) || !(sFvoCar2 is IOwnableVehicle)) { FvoUndo(); throw new McpException("vehrespect_force setup: EA's cars could not be made"); }
                sFvoCar1.SetOwnerLot(home);
                sFvoCar2.SetOwnerLot(home);
                if (!sFvoB.Inventory.TryToAdd(sFvoCar1) || !sFvoB.Inventory.TryToAdd(sFvoCar2)) { FvoUndo(); throw new McpException("vehrespect_force setup: the inventory refused a car"); }
                sFvoClaimed = sFvoB.GetOwnedAndUsableVehicle(home, false, true, true, true);
                if (sFvoClaimed != sFvoCar1 && sFvoClaimed != sFvoCar2) { FvoUndo(); throw new McpException("vehrespect_force setup: EA picked neither test car (the Sim has another vehicle source)"); }
                sFvoOldPref = sFvoA.GetPreferredVehicle();
                sFvoA.SetPreferredVehicle(sFvoClaimed as IOwnableVehicle);
                if (sFvoA.GetPreferredVehicle() != sFvoClaimed) { FvoUndo(); throw new McpException("vehrespect_force setup: the preference did not take"); }
                int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                if (c == null || c.Length <= 29565) { FvoUndo(); throw new McpException("vehrespect_force setup: ts3fixes counters missing or too short"); }
                sFvoBase = new int[kFvoSlots.Length];
                for (int i = 0; i < kFvoSlots.Length; i++) sFvoBase[i] = c[kFvoSlots[i]];
                sFvoRan = false;
                r["case"] = sFvoCase;
                r["driver"] = sFvoB.FullName;
                r["claimer"] = sFvoA.FullName;
                return r;
            }
            if (op == "trigger")
            {
                if (sFvoB == null || sFvoClaimed == null) throw new McpException("vehrespect_force trigger: no setup");
                sFvoGot = sFvoB.GetOwnedAndUsableVehicle(sFvoB.LotHome, false, true, true, true);
                sFvoRan = true;
                return r;
            }
            if (op != "read") throw new McpException("vehrespect_force: op must be setup, trigger or read");
            if (!sFvoRan || sFvoBase == null) throw new McpException("vehrespect_force read: no trigger since setup");
            string sw = sFvoCase == "hh" ? "vehrespectownerhh" : "vehrespectowner";
            bool? on = ModOn(sw);
            int[] cc = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            string deltas = "";
            for (int i = 0; i < kFvoSlots.Length; i++)
            {
                int d = cc[kFvoSlots[i]] - sFvoBase[i];
                r[kFvoNames[i]] = d;
                deltas += ", " + kFvoNames[i] + " +" + d;
            }
            bool tookClaimed = sFvoGot == sFvoClaimed, tookOther = sFvoGot != null && !tookClaimed && (sFvoGot == sFvoCar1 || sFvoGot == sFvoCar2);
            string got = tookClaimed ? "the car the other member prefers" : tookOther ? "the other car" : "neither test car";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): EA's vehicle pick with two usable cars, one preferred by another household member: " + got + deltas
                + "; verdict: " + (tookClaimed ? "BROKEN" : tookOther ? "FIXED" : "NOBUG");
            FvoUndo();
            return r;
        }

        static void FvoUndo()
        {
            if (sFvoA != null && !sFvoA.HasBeenDestroyed && sFvoClaimed != null && sFvoA.GetPreferredVehicle() == sFvoClaimed) sFvoA.SetPreferredVehicle(sFvoOldPref);
            foreach (Vehicle v in new Vehicle[] { sFvoCar1, sFvoCar2 })
            {
                if (v == null || v.HasBeenDestroyed) continue;
                if (v.InInventory && v.ItemComp != null && v.ItemComp.InventoryParent != null) v.ItemComp.InventoryParent.RemoveByForce(v);
                v.Destroy();
            }
            sFvoCar1 = null; sFvoCar2 = null; sFvoClaimed = null; sFvoGot = null; sFvoOldPref = null;
            sFvoA = null; sFvoB = null;
            sFvoRan = false;
        }
    }
}
