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
    // deathcar_force (repros deathcarkeep-force and npccarsale-force, docs/2660): test set-up only.
    //   {op: "setup", case: "death"}: a new "CarSedan" owned by the active home lot, put in a household Sim's inventory (the
    //     heir), and an instantiated Sim with no home that is not selectable (the state of a household Sim after
    //     GrimReaperSituation removed it from the household).
    //   {op: "setup", case: "sale"}: an instantiated resident NPC adult (not the active household), every free parking space
    //     on its home lot filled with a spare car through EA's ParkVehicle, and the NPC's car made as EA's Sim.GetNpcVehicle
    //     makes it ("CarSedan" out of the world, GeneratedOwnableForNpc, LotHome = the NPC's home).
    //   {op: "trigger"}: EA's car.OnReservingSimDisposed(that Sim), the call Sim.Dispose makes for a reserved vehicle (the
    //     fix's hook when on at load); the active household's funds are read before and after.
    //   {op: "read"}: the line: where the car is, the funds change, counter deltas; then everything made here is removed and
    //     a funds change is taken back.
    public static partial class Handlers
    {
        static void RegisterForceDeathCar() { Dispatcher.Register("deathcar_force", ForceDeathCar); }

        static string sFdcCase = "";
        static Sim sFdcSim, sFdcHeir;
        static CarOwnable sFdcCar;
        static readonly List<CarOwnable> sFdcFill = new List<CarOwnable>();
        static int[] sFdcBase;
        static int sFdcFunds, sFdcDelta;
        static bool sFdcRan, sFdcLeave;
        static readonly int[] kFdcSlots = { 29502, 29500, 29504, 29503, 29505 };
        static readonly string[] kFdcNames = { "would", "fixed", "sale would", "sale fixed", "errors" };

        static object ForceDeathCar(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                FdcUndo();
                sFdcCase = a.Str("case", "death");
                if (sFdcCase != "death" && sFdcCase != "sale") throw new McpException("deathcar_force setup: case must be death or sale");
                Household active = Household.ActiveHousehold;
                if (active == null || active.LotHome == null) throw new McpException("deathcar_force setup: no active household with a home lot");
                sFdcSim = null;
                int fewest = int.MaxValue;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || s.SimDescription == null || s.IsPet || s.IsSelectable || s.Household == active) continue;
                    if (sFdcCase == "death")
                    {
                        if (s.LotHome != null) continue;
                        sFdcSim = s;
                        break;
                    }
                    if (s.LotHome == null || s.Household == null || s.Household.IsServiceNpcHousehold || !s.SimDescription.YoungAdultOrAdult) continue;
                    int n = Sims3.Gameplay.Queries.GetObjects<ParkingSpace>(s.LotHome).Length;
                    if (n < fewest) { fewest = n; sFdcSim = s; }
                }
                if (sFdcSim == null) throw new McpException("deathcar_force setup: no instantiated " + (sFdcCase == "death" ? "Sim without a home lot" : "resident NPC adult"));
                sFdcCar = GlobalFunctions.CreateObjectOutOfWorld("CarSedan", ProductVersion.BaseGame) as CarOwnable;
                if (sFdcCar == null) throw new McpException("deathcar_force setup: EA's CarSedan could not be made");
                if (sFdcCase == "death")
                {
                    sFdcHeir = null;
                    foreach (Sim s in active.Sims) { if (s != null && !s.HasBeenDestroyed && s.Inventory != null && s.SimDescription != null && s.SimDescription.TeenOrAbove) { sFdcHeir = s; break; } }  // CarOwnable.CanAddToInventory: teen or above
                    if (sFdcHeir == null) { FdcUndo(); throw new McpException("deathcar_force setup: no household Sim of teen age or above to hold the car"); }
                    sFdcCar.SetOwnerLot(active.LotHome);
                    sFdcCar.LotHome = active.LotHome;
                    if (!sFdcHeir.Inventory.TryToAdd(sFdcCar)) { FdcUndo(); throw new McpException("deathcar_force setup: the car did not go into the inventory"); }
                }
                else
                {
                    sFdcCar.GeneratedOwnableForNpc = true;
                    sFdcCar.LotHome = sFdcSim.LotHome;
                    foreach (ParkingSpace ps in Sims3.Gameplay.Queries.GetObjects<ParkingSpace>(sFdcSim.LotHome))
                    {
                        if (ps == null || ps.GetParkedVehicle() != null || ps.ReservedVehicle != null) continue;
                        CarOwnable spare = GlobalFunctions.CreateObjectOutOfWorld("CarSedan", ProductVersion.BaseGame) as CarOwnable;
                        if (spare == null) { FdcUndo(); throw new McpException("deathcar_force setup: a spare car could not be made"); }
                        sFdcFill.Add(spare);
                        ps.ParkVehicle(spare, false);
                    }
                }
                int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                if (c == null || c.Length <= 29505) { FdcUndo(); throw new McpException("deathcar_force setup: ts3fixes counters missing or too short"); }
                sFdcBase = new int[kFdcSlots.Length];
                for (int i = 0; i < kFdcSlots.Length; i++) sFdcBase[i] = c[kFdcSlots[i]];
                sFdcRan = false;
                r["case"] = sFdcCase;
                r["sim"] = sFdcSim.FullName;
                r["filled"] = sFdcFill.Count;
                return r;
            }
            if (op == "trigger")
            {
                if (sFdcSim == null || sFdcCar == null) throw new McpException("deathcar_force trigger: no setup");
                sFdcFunds = Household.ActiveHousehold.FamilyFunds;
                sFdcCar.OnReservingSimDisposed(sFdcSim);
                sFdcDelta = Household.ActiveHousehold.FamilyFunds - sFdcFunds;
                sFdcRan = true;
                r["funds"] = sFdcDelta;
                return r;
            }
            if (op != "read") throw new McpException("deathcar_force: op must be setup, trigger or read");
            if (!sFdcRan || sFdcBase == null) throw new McpException("deathcar_force read: no trigger since setup");
            string sw = sFdcCase == "death" ? "deathcarkeep" : "npccarsale";
            bool? on = ModOn(sw);
            int[] cc = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            string deltas = "";
            for (int i = 0; i < kFdcSlots.Length; i++)
            {
                int d = cc[kFdcSlots[i]] - sFdcBase[i];
                r[kFdcNames[i]] = d;
                deltas += ", " + kFdcNames[i] + " +" + d;
            }
            int would = cc[kFdcSlots[0]] - sFdcBase[0];
            bool gone = sFdcCar.HasBeenDestroyed;
            bool held = !gone && sFdcHeir != null && sFdcHeir.Inventory.Contains(sFdcCar);
            string where = gone ? "destroyed" : sFdcCase == "death" && would > 0 ? "handed to EA's destroy" : held ? "in the heir's inventory" : sFdcCar.Parent is ParkingSpace ? "in a space" : "elsewhere";
            string verdict, line;
            if (sFdcCase == "death")
            {
                // EA's destroy may still be in its fade: the would counter says EA's body ran on the car
                verdict = gone || would > 0 ? "BROKEN" : held ? "FIXED" : "NOBUG";
                sFdcLeave = would > 0;
                line = "deathcarkeep force (switch " + (on == true ? "on" : "off") + "): the car held by " + sFdcHeir.FullName + " after its reserving Sim was disposed: " + where + deltas + "; verdict: " + verdict;
            }
            else
            {
                verdict = sFdcDelta > 0 ? "BROKEN" : sFdcDelta == 0 && where != "in a space" ? "FIXED" : "NOBUG";
                sFdcLeave = where != "in a space";  // sold or destroyed by EA's (or the fix's) own delayed destroy
                line = "npccarsale force (switch " + (on == true ? "on" : "off") + "): the NPC's car with no free space at home: " + where + ", active household funds +" + sFdcDelta + deltas + "; verdict: " + verdict;
            }
            r["line"] = line;
            FdcUndo();
            return r;
        }

        static void FdcUndo()
        {
            if (sFdcDelta != 0 && Household.ActiveHousehold != null) Household.ActiveHousehold.ModifyFamilyFunds(-sFdcDelta);
            sFdcDelta = 0;
            foreach (CarOwnable spare in sFdcFill)
            {
                if (spare == null || spare.HasBeenDestroyed) continue;
                ParkingSpace ps = spare.Parent as ParkingSpace;
                if (ps != null) ps.UnReserveSpot(spare);
                spare.Destroy();
            }
            sFdcFill.Clear();
            if (sFdcCar != null && !sFdcCar.HasBeenDestroyed && !sFdcLeave)
            {
                if (sFdcHeir != null && sFdcHeir.Inventory.Contains(sFdcCar)) sFdcHeir.Inventory.TryToRemove(sFdcCar);
                ParkingSpace ps = sFdcCar.Parent as ParkingSpace;
                if (ps != null) ps.UnReserveSpot(sFdcCar);
                sFdcCar.Destroy();
            }
            sFdcCar = null;
            sFdcHeir = null;
            sFdcSim = null;
            sFdcRan = false;
            sFdcLeave = false;
        }
    }
}
