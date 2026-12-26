using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.Objects.Vehicles;

namespace Ts3Agent
{
    // Forced repros for docs/6000 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   joinboatlot_force: an NPC of a household of two or more with a home lot, and a speed boat made for the test, owned by
    //                      another lot and reserved by the Sim; trigger takes the Sim out of the household and adds it back
    //                      (EA's Household.Add). BROKEN = the boat keeps the other lot (would up); FIXED = the home lot.
    //   resvehdead_force:  an NPC with no reserved vehicle reserves a limo made for the test (owned by nobody, as NPC cars are);
    //                      trigger destroys it. BROKEN = the Sim still reserves the destroyed car (would up); FIXED = none.
    // undo gives back the old boat reservation and destroys what the test made.
    public static partial class Handlers
    {
        static void RegisterForceVehOwnership()
        {
            Dispatcher.Register("joinboatlot_force", delegate (Args a) { return VofRun(a, 0); });
            Dispatcher.Register("resvehdead_force", delegate (Args a) { return VofRun(a, 1); });
        }

        static readonly string[] kVofSwitch = { "joinboatlot", "resvehdead" };
        static readonly int[] kVofWould = { 49600, 49603 };
        const BindingFlags kVofAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sVofBase;
        static bool sVofSet;
        static Sim sVofSim;
        static Vehicle sVofCar;
        static BoatOwnable sVofBoat;
        static Boat sVofOldBoat;
        static Household sVofHh;

        static object VofRun(Args a, int part)
        {
            RequireLive();
            string sw = kVofSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { VofUndo(); sVofSet = true; VofSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sVofSet; VofUndo(); return r; }
            if (!sVofSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 49605) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sVofBase = (int[])c.Clone(); VofTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sVofBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kVofWould[part];
            int would = c[ws] - sVofBase[ws], fixd = c[ws + 1] - sVofBase[ws + 1], err = c[ws + 2] - sVofBase[ws + 2];
            bool bug;
            string detail = VofRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void VofSetup(int part, Dictionary<string, object> r)
        {
            foreach (Household h in Household.sHouseholdList)
            {
                if (h == null || h.IsActive || h.IsSpecialHousehold || h.LotHome == null || h.AllSimDescriptions.Count < 2) continue;
                foreach (Sim s in h.Sims)
                    if (s != null && !s.HasBeenDestroyed && s.InWorld && !s.IsSelectable && s.SimDescription.TeenOrAbove && (part == 0 || s.GetReservedVehicle() == null)) { sVofSim = s; sVofHh = h; break; }
                if (sVofSim != null) break;
            }
            if (sVofSim == null) throw new McpException(kVofSwitch[part] + "_force: no instantiated NPC in a household of two or more with a home lot");
            r["sim"] = sVofSim.FullName;
            if (part == 1)
            {
                sVofCar = GlobalFunctions.CreateObjectOutOfWorld("CarLimo") as Vehicle;
                if (sVofCar == null) throw new McpException("resvehdead_force: CarLimo could not be created");
                sVofSim.SetReservedVehicle(sVofCar);
                if (sVofSim.GetReservedVehicle() != sVofCar) throw new McpException("resvehdead_force: the car was not reserved");
                return;
            }
            sVofBoat = GlobalFunctions.CreateObjectOutOfWorld("BoatSpeedBoat", ProductVersion.EP10) as BoatOwnable;
            if (sVofBoat == null) throw new McpException("joinboatlot_force: BoatSpeedBoat could not be created (EP10 needed)");
            Lot other = null;
            foreach (Lot l in LotManager.AllLots) if (l != null && !l.IsWorldLot && l.IsResidentialLot && l != sVofHh.LotHome) { other = l; break; }
            if (other == null) throw new McpException("joinboatlot_force: no second residential lot");
            sVofOldBoat = sVofSim.GetReservedBoat();
            sVofBoat.SetOwnerLot(other);
            sVofSim.SetReservedBoat(sVofBoat);
            r["boatLot"] = other.Name; r["home"] = sVofHh.LotHome.Name;
        }

        static void VofTrigger(int part, Dictionary<string, object> r)
        {
            if (part == 1) { sVofCar.Destroy(); r["destroyed"] = sVofCar.HasBeenDestroyed; return; }
            SimDescription d = sVofSim.SimDescription;
            sVofHh.RemoveSimKeepHousehold(d);
            sVofHh.Add(d);
            r["back"] = d.Household == sVofHh;
        }

        static string VofRead(int part, out bool bug)
        {
            if (part == 1)
            {
                Vehicle v = sVofSim.GetReservedVehicle();
                bug = v != null && v.HasBeenDestroyed;
                return sVofSim.FullName + ", reserved vehicle after the destroy " + (v == null ? "none" : bug ? "the destroyed car" : v.GetType().Name);
            }
            bug = sVofBoat.GetOwnerLot() != sVofHh.LotHome;
            return sVofSim.FullName + ", boat owner lot " + (bug ? "still the other lot" : "the new home");
        }

        static void VofUndo()
        {
            if (sVofSim != null && !sVofSim.HasBeenDestroyed)
            {
                if (sVofBoat != null) sVofSim.SetReservedBoat(sVofOldBoat);
                if (sVofCar != null && sVofSim.GetReservedVehicle() == sVofCar) sVofSim.SetReservedVehicle(null);
                if (sVofHh != null && sVofSim.SimDescription.Household == null) sVofHh.Add(sVofSim.SimDescription);
            }
            if (sVofBoat != null && !sVofBoat.HasBeenDestroyed) sVofBoat.Destroy();
            if (sVofCar != null && !sVofCar.HasBeenDestroyed) sVofCar.Destroy();
            sVofSim = null; sVofCar = null; sVofBoat = null; sVofOldBoat = null; sVofHh = null;
            sVofSet = false; sVofBase = null;
        }
    }
}
