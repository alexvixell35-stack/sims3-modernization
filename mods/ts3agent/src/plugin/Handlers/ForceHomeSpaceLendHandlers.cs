using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // homespacelend_force (repros homespacelendhh-force, homespacelend-force; docs/2665): test set-up only.
    //   {op: "setup", case: "hh" | "npc"}: a household (the active one, or a resident NPC one) whose home lot has a normal
    //     parking space with no car, and a member of teen age or above in the world. Car X ("CarSedan", owned by the home)
    //     goes into that member's inventory; every empty home space is reserved for X (ParkingSpace.mReservedVehicle, the
    //     state EA's FadeCarIn leaves for a car that later rode off in a pocket). Car Y ("CarNormal1", owned by the home)
    //     stands loose at the home.
    //   {op: "trigger"}: EA's Y.TryParkCarInSpace(home, Y), the call CarOwnable.Park makes.
    //   {op: "read"}: the line: parked or not, counter deltas; then the reservations are put back and the cars removed.
    public static partial class Handlers
    {
        static void RegisterForceHomeSpaceLend() { Dispatcher.Register("homespacelend_force", ForceHomeSpaceLend); }

        static readonly FieldInfo sFhlReserved = typeof(ParkingSpace).GetField("mReservedVehicle", BindingFlags.Instance | BindingFlags.NonPublic);
        static string sFhlCase = "";
        static Lot sFhlHome;
        static Vehicle sFhlX, sFhlY;
        static ParkingSpace sFhlGot;
        static bool sFhlOk;
        static readonly List<ParkingSpace> sFhlHeld = new List<ParkingSpace>();
        static readonly List<IUsesParkingSpace> sFhlWas = new List<IUsesParkingSpace>();
        static int[] sFhlBase;
        static bool sFhlRan;
        static readonly int[] kFhlSlots = { 29571, 29570, 29573, 29572, 29574 };
        static readonly string[] kFhlNames = { "would", "fixed", "household would", "household fixed", "errors" };

        static bool FhlEmptySpace(ParkingSpace ps) { return ps != null && ps.GetParkedVehicle() == null && !(ps is LargeParkingSpace) && !(ps is WideParkingSpace); }

        static object ForceHomeSpaceLend(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                FhlUndo();
                sFhlCase = a.Str("case", "hh");
                if (sFhlCase != "hh" && sFhlCase != "npc") throw new McpException("homespacelend_force setup: case must be hh or npc");
                if (sFhlReserved == null) throw new McpException("homespacelend_force setup: ParkingSpace.mReservedVehicle not found");
                Household active = Household.ActiveHousehold;
                Sim holder = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || s.SimDescription == null || s.IsPet || s.Inventory == null || s.Household == null || s.LotHome == null) continue;
                    if ((s.Household == active) != (sFhlCase == "hh") || (sFhlCase == "npc" && (s.IsSelectable || s.Household.IsServiceNpcHousehold))) continue;
                    if (!s.SimDescription.TeenOrAbove) continue;
                    bool any = false;
                    foreach (ParkingSpace ps in Sims3.Gameplay.Queries.GetObjects<ParkingSpace>(s.LotHome)) if (FhlEmptySpace(ps)) any = true;
                    if (!any) continue;
                    holder = s;
                    break;
                }
                if (holder == null) throw new McpException("homespacelend_force setup: no " + (sFhlCase == "hh" ? "active" : "resident NPC") + " household with a member of teen age or above in the world and a home parking space with no car");
                sFhlHome = holder.LotHome;
                sFhlX = GlobalFunctions.CreateObjectOutOfWorld("CarSedan", ProductVersion.BaseGame) as Vehicle;
                sFhlY = GlobalFunctions.CreateObjectOutOfWorld("CarNormal1", ProductVersion.BaseGame) as Vehicle;
                if (!(sFhlX is CarOwnable) || !(sFhlY is CarOwnable)) { FhlUndo(); throw new McpException("homespacelend_force setup: EA's cars could not be made"); }
                // A household car's LotHome is its home lot (CarOwnable.OnStartup / OnHandToolPlacement set it). EA's SetOwnerLot
                // only moves a LotHome that is already set, and a car made out of the world has none. Without it EA's FadeCarIn
                // (an alarm a few minutes after ParkVehicle) drops the space's reservation for a car whose LotHome is not that
                // lot, so the first run's read found the lent space reserved for nobody: "parked elsewhere".
                ((CarOwnable)sFhlX).LotHome = sFhlHome;
                ((CarOwnable)sFhlY).LotHome = sFhlHome;
                sFhlX.SetOwnerLot(sFhlHome);
                sFhlY.SetOwnerLot(sFhlHome);
                if (!holder.Inventory.TryToAdd(sFhlX)) { FhlUndo(); throw new McpException("homespacelend_force setup: the inventory refused the car"); }
                bool placed = false;
                foreach (ParkingSpace ps in Sims3.Gameplay.Queries.GetObjects<ParkingSpace>(sFhlHome))
                {
                    if (ps == null || ps.GetParkedVehicle() != null) continue;
                    sFhlHeld.Add(ps);
                    sFhlWas.Add(ps.ReservedVehicle);
                    sFhlReserved.SetValue(ps, sFhlX as IUsesParkingSpace);
                    if (!placed) { sFhlY.SetPosition(ps.Position); sFhlY.AddToWorld(); placed = true; }
                }
                int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                if (c == null || c.Length <= 29574) { FhlUndo(); throw new McpException("homespacelend_force setup: ts3fixes counters missing or too short"); }
                sFhlBase = new int[kFhlSlots.Length];
                for (int i = 0; i < kFhlSlots.Length; i++) sFhlBase[i] = c[kFhlSlots[i]];
                sFhlRan = false;
                r["case"] = sFhlCase;
                r["lot"] = sFhlHome.Name;
                r["held"] = sFhlHeld.Count;
                return r;
            }
            if (op == "trigger")
            {
                if (sFhlY == null || sFhlHome == null) throw new McpException("homespacelend_force trigger: no setup");
                sFhlOk = sFhlY.TryParkCarInSpace(sFhlHome, sFhlY as IUsesParkingSpace);
                sFhlGot = sFhlY.Parent as ParkingSpace;
                sFhlRan = true;
                return r;
            }
            if (op != "read") throw new McpException("homespacelend_force: op must be setup, trigger or read");
            if (!sFhlRan || sFhlBase == null) throw new McpException("homespacelend_force read: no trigger since setup");
            string sw = sFhlCase == "hh" ? "homespacelendhh" : "homespacelend";
            bool? on = ModOn(sw);
            int[] cc = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            string deltas = "";
            for (int i = 0; i < kFhlSlots.Length; i++)
            {
                int d = cc[kFhlSlots[i]] - sFhlBase[i];
                r[kFhlNames[i]] = d;
                deltas += ", " + kFhlNames[i] + " +" + d;
            }
            bool lent = sFhlOk && sFhlGot != null && sFhlHeld.Contains(sFhlGot) && sFhlGot.ReservedVehicle == sFhlY as IUsesParkingSpace;
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): EA's park of a household car at home, every empty space held for a car in a pocket: "
                + (!sFhlOk ? "no space" : lent ? "parked in a held space" : "parked elsewhere") + deltas + "; verdict: " + (!sFhlOk ? "BROKEN" : lent ? "FIXED" : "NOBUG");
            FhlUndo();
            return r;
        }

        static void FhlUndo()
        {
            for (int i = 0; i < sFhlHeld.Count; i++)
            {
                ParkingSpace ps = sFhlHeld[i];
                if (ps == null || ps.HasBeenDestroyed || sFhlReserved == null) continue;
                IUsesParkingSpace now = ps.ReservedVehicle;
                if (sFhlY != null && !sFhlY.HasBeenDestroyed && sFhlY.Parent == ps) sFhlY.UnParent();
                if (now == null || now == sFhlX as IUsesParkingSpace || now == sFhlY as IUsesParkingSpace) sFhlReserved.SetValue(ps, sFhlWas[i]);
            }
            sFhlHeld.Clear();
            sFhlWas.Clear();
            foreach (Vehicle v in new Vehicle[] { sFhlX, sFhlY })
            {
                if (v == null || v.HasBeenDestroyed) continue;
                if (v.InInventory && v.ItemComp != null && v.ItemComp.InventoryParent != null) v.ItemComp.InventoryParent.RemoveByForce(v);
                v.Destroy();
            }
            sFhlX = null; sFhlY = null; sFhlGot = null; sFhlHome = null; sFhlOk = false;
            sFhlRan = false;
        }
    }
}
