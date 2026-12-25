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
    // npccarownerlot_force (repro npccarownerlot-force, docs/2527): test set-up only.
    //   {op: "setup"}: an instantiated NPC adult with a home lot (not the active household), a parking space on a community
    //     lot that EA would pick for a car, and the NPC's car made as EA's Sim.GetNpcVehicle makes it ("CarSedan" out of the world,
    //     GeneratedOwnableForNpc, LotHome = the NPC's home, no owner lot); the counters are noted.
    //   {op: "trigger"}: EA's CarOwnable.Park(that community lot, the NPC) (the fix's hook when on at load), the car's owner
    //     lot read, then the car is taken out of its space and destroyed.
    //   {op: "read"}: the line: where the car parked, its owner lot against the NPC's home, counter deltas.
    public static partial class Handlers
    {
        static void RegisterForceNpcCarOwnerLot() { Dispatcher.Register("npccarownerlot_force", ForceNpcCarOwnerLot); }

        static Sim sNcfSim;
        static Lot sNcfLot;
        static CarOwnable sNcfCar;
        static int[] sNcfBase;
        static string sNcfWhere = "", sNcfOwner = "";
        static bool sNcfRan;
        static readonly int[] kNcfSlots = { 14110, 13340, 13344 };
        static readonly string[] kNcfNames = { "would", "fixed", "errors" };

        static object ForceNpcCarOwnerLot(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                NcfUndo();
                sNcfSim = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || s.SimDescription == null || s.IsPet || s.Household == null || !s.IsNPC) continue;
                    if (s.Household == Household.ActiveHousehold || s.Household.IsServiceNpcHousehold || s.LotHome == null || !s.SimDescription.YoungAdultOrAdult) continue;
                    sNcfSim = s;
                    break;
                }
                if (sNcfSim == null) throw new McpException("npccarownerlot_force setup: no instantiated NPC adult with a home lot");
                sNcfCar = GlobalFunctions.CreateObjectOutOfWorld("CarSedan", ProductVersion.BaseGame) as CarOwnable;
                if (sNcfCar == null) throw new McpException("npccarownerlot_force setup: EA's CarSedan could not be made");
                sNcfCar.GeneratedOwnableForNpc = true;
                sNcfLot = null;
                foreach (ParkingSpace ps in Sims3.Gameplay.Queries.GetObjects<ParkingSpace>())
                {
                    Lot l = ps == null ? null : ps.LotCurrent;
                    // EA's own choice of a space: it passes over reserved, fire engine and food truck spaces. Without one, Park puts the car in the
                    // NPC's inventory, and that destroys it (r45-ip01).
                    if (l == null || !l.IsCommunityLot || Vehicle.GetClosestUnreservedParkingSpace(Sims3.Gameplay.Queries.GetObjects<ParkingSpace>(l), sNcfCar) == null) continue;
                    sNcfLot = l;
                    break;
                }
                if (sNcfLot == null) { NcfUndo(); throw new McpException("npccarownerlot_force setup: no free parking space for a car on a community lot"); }
                sNcfCar.LotHome = sNcfSim.LotHome;
                if (sNcfCar.GetOwnerLot() != null) { NcfUndo(); throw new McpException("npccarownerlot_force setup: the new car already has an owner lot"); }
                int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                if (c == null || c.Length <= 14110) { NcfUndo(); throw new McpException("npccarownerlot_force setup: ts3fixes counters missing or too short"); }
                sNcfBase = new int[kNcfSlots.Length];
                for (int i = 0; i < kNcfSlots.Length; i++) sNcfBase[i] = c[kNcfSlots[i]];
                sNcfRan = false;
                r["sim"] = sNcfSim.FullName;
                r["lot"] = sNcfLot.Name;
                return r;
            }
            if (op == "trigger")
            {
                if (sNcfSim == null || sNcfCar == null || sNcfLot == null) throw new McpException("npccarownerlot_force trigger: no setup");
                try
                {
                    sNcfCar.Park(sNcfLot, sNcfSim);
                    if (sNcfCar.HasBeenDestroyed) throw new McpException("setup: EA found no space for the car and took it away");
                    sNcfWhere = sNcfCar.InInventory ? "in an inventory" : sNcfCar.Parent is ParkingSpace ? "in a space" : "elsewhere";
                    Lot own = sNcfCar.GetOwnerLot();
                    sNcfOwner = own == null ? "none" : own == sNcfSim.LotHome ? "the NPC's home" : own == sNcfLot ? "the community lot" : "another lot";
                }
                finally { NcfUndo(); }
                sNcfRan = true;
                r["where"] = sNcfWhere;
                r["owner"] = sNcfOwner;
                return r;
            }
            if (op != "read") throw new McpException("npccarownerlot_force: op must be setup, trigger or read");
            if (!sNcfRan || sNcfBase == null) throw new McpException("npccarownerlot_force read: no trigger since setup");
            bool? on = ModOn("npccarownerlot");
            int[] cc = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            string deltas = "";
            for (int i = 0; i < kNcfSlots.Length; i++)
            {
                int d = cc[kNcfSlots[i]] - sNcfBase[i];
                r[kNcfNames[i]] = d;
                deltas += ", " + kNcfNames[i] + " +" + d;
            }
            bool parked = sNcfWhere == "in a space";
            string verdict = !parked ? "NOBUG" : sNcfOwner == "the NPC's home" ? "FIXED" : "BROKEN";
            r["line"] = "npccarownerlot force (switch " + (on == true ? "on" : "off") + "): the NPC's car parked " + sNcfWhere + ", owner lot " + sNcfOwner + deltas + "; verdict: " + verdict;
            return r;
        }

        static void NcfUndo()
        {
            if (sNcfCar == null) return;
            if (sNcfCar.HasBeenDestroyed) { sNcfCar = null; return; }
            ParkingSpace ps = sNcfCar.Parent as ParkingSpace;
            if (ps != null) ps.UnReserveSpot(sNcfCar);
            sNcfCar.Destroy();
            sNcfCar = null;
        }
    }
}
