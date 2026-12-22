using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Beds;

namespace Ts3Agent
{
    // Forced repros for docs/6002 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   bedownmove_force:   an NPC household whose home has a bed, one member who owns it through EA's ClaimOwnership (as after
    //                       a night's sleep), and a free residential lot; trigger moves the household there with EA's
    //                       Lot.MoveOut and Lot.MoveIn. BROKEN = the old bed keeps its owner (would up); FIXED = it is free.
    //   bedstartnull_force: a copy of a bed, made out of the world, owned by an NPC whose household is unset for the length of
    //                       the trigger; trigger runs EA's OnStartup. BROKEN = it throws (would up); FIXED = it completes.
    // undo moves the household back, restores the owners and destroys the copy.
    public static partial class Handlers
    {
        static void RegisterForceBedOwnMove()
        {
            Dispatcher.Register("bedownmove_force", delegate (Args a) { return BofRun(a, 0); });
            Dispatcher.Register("bedstartnull_force", delegate (Args a) { return BofRun(a, 1); });
        }

        static readonly string[] kBofSwitch = { "bedownmove", "bedstartnull" };
        static readonly int[] kBofWould = { 49640, 49644 };
        const BindingFlags kBofAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sBofBase;
        static bool sBofSet;
        static readonly FieldInfo sBofHousehold = typeof(SimDescription).GetField("mHousehold", kBofAll);
        static Household sBofHh;
        static Lot sBofFrom, sBofTo;
        static Bed sBofBed;
        static Sim sBofSim;
        static IGameObject sBofSimBed;
        static List<Sim> sBofOwners;
        static string sBofThrew;

        static List<BedData> BofParts(Bed b)
        {
            List<BedData> l = new List<BedData>();
            foreach (PartData p in b.PartComp.PartDataList.Values) if (p is BedData) l.Add((BedData)p);
            return l;
        }

        static object BofRun(Args a, int part)
        {
            RequireLive();
            string sw = kBofSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { BofUndo(); sBofSet = true; BofSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sBofSet; BofUndo(); return r; }
            if (!sBofSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 49646) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sBofBase = (int[])c.Clone(); BofTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sBofBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kBofWould[part];
            int would = c[ws] - sBofBase[ws], fixd = c[ws + 1] - sBofBase[ws + 1], err = c[ws + 2] - sBofBase[ws + 2];
            bool bug;
            string detail = BofRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void BofSetup(int part, Dictionary<string, object> r)
        {
            foreach (Household h in Household.sHouseholdList)
            {
                if (h == null || h.IsActive || h.IsSpecialHousehold || h.LotHome == null || h.LotHome.IsApartmentLot || !h.LotHome.IsResidentialLot
                    || h.LotHome.IsPlayerHomeLot || h.LotHome.IsHomeLotOfVacationingFamily) continue;
                Bed bed = null;
                foreach (Bed b in h.LotHome.GetObjects<Bed>()) if (b != null && b.InWorld && !b.IsTent && b.PartComp != null && b.UseCount == 0) { bed = b; break; }
                if (bed == null) continue;
                foreach (Sim s in h.Sims) if (s != null && !s.HasBeenDestroyed && s.InWorld && !s.IsSelectable && s.Service == null && s.SimDescription.TeenOrAbove) { sBofSim = s; break; }
                if (sBofSim != null) { sBofHh = h; sBofBed = bed; sBofFrom = h.LotHome; break; }
            }
            if (sBofSim == null) throw new McpException(kBofSwitch[part] + "_force: no NPC household at home with a free bed");
            r["sim"] = sBofSim.FullName; r["bed"] = sBofBed.GetType().Name; r["lot"] = sBofFrom.Name;
            if (part == 1)
            {
                if (sBofHousehold == null) throw new McpException("bedstartnull_force: SimDescription.mHousehold not found");
                Bed copy = sBofBed.Copy(false) as Bed;
                sBofBed = null; sBofFrom = null;
                if (copy == null) throw new McpException("bedstartnull_force: the bed could not be copied");
                sBofBed = copy;
                BofParts(copy)[0].Owner = sBofSim;
                return;
            }
            foreach (Lot l in LotManager.AllLots)
                if (l != null && l.IsResidentialLot && l.Household == null && !l.IsWorldLot && !l.IsReservedForPlayer && !l.IsDormitoryLot && !l.IsApartmentLot && !l.IsBaseCampLotType
                    && !l.IsPlayerHomeLot && !l.IsHomeLotOfVacationingFamily) { sBofTo = l; break; }
            if (sBofTo == null) throw new McpException("bedownmove_force: no free residential lot");
            sBofOwners = new List<Sim>();
            foreach (BedData p in BofParts(sBofBed)) sBofOwners.Add(p.Owner);
            sBofSimBed = sBofSim.Bed;
            sBofBed.ClaimOwnership(sBofSim, BofParts(sBofBed)[0]);
            if (sBofBed.GetPartOwnedBy(sBofSim) == null) throw new McpException("bedownmove_force: ClaimOwnership did not take");
            r["to"] = sBofTo.Name;
        }

        static void BofTrigger(int part, Dictionary<string, object> r)
        {
            if (part == 1)
            {
                sBofThrew = "";
                sBofBed.RemoveComponent<PetSurfaceComponent>();  // as EA's OnLoad does before OnStartup
                SimDescription d = sBofSim.SimDescription;
                object hh = sBofHousehold.GetValue(d);
                try { sBofHousehold.SetValue(d, null); sBofBed.OnStartup(); }
                catch (Exception e) { sBofThrew = e.GetType().Name; }
                finally { sBofHousehold.SetValue(d, hh); }
                r["threw"] = sBofThrew;
                return;
            }
            sBofFrom.MoveOut(sBofHh);
            sBofTo.MoveIn(sBofHh);
            r["home"] = sBofHh.LotHome != null ? sBofHh.LotHome.Name : "none";
        }

        static string BofRead(int part, out bool bug)
        {
            if (part == 1)
            {
                bug = sBofThrew.Length > 0;
                return sBofBed.GetType().Name + " copy owned by a Sim with no household, OnStartup " + (bug ? "threw " + sBofThrew : "completed");
            }
            bug = sBofBed.GetPartOwnedBy(sBofSim) != null || sBofSim.Bed == sBofBed;
            return sBofSim.FullName + " moved from " + sBofFrom.Name + ", old bed " + (bug ? "still owned" : "free");
        }

        static void BofUndo()
        {
            if (sBofFrom != null && sBofTo != null && sBofHh != null)
            {
                if (sBofHh.LotHome == sBofTo) sBofTo.MoveOut(sBofHh);
                if (sBofHh.LotHome == null) sBofFrom.MoveIn(sBofHh);
                if (sBofOwners != null && !sBofBed.HasBeenDestroyed)
                {
                    sBofBed.RelinquishOwnership(sBofSim, sBofHh);
                    List<BedData> parts = BofParts(sBofBed);
                    for (int i = 0; i < parts.Count && i < sBofOwners.Count; i++) parts[i].Owner = sBofOwners[i];
                    foreach (Sim s in sBofOwners) if (s != null && s.Household != null) { s.Household.HouseholdSimsChanged -= sBofBed.HouseholdSimsChanged; s.Household.HouseholdSimsChanged += sBofBed.HouseholdSimsChanged; }
                    sBofSim.Bed = sBofSimBed;
                }
            }
            else if (sBofFrom == null && sBofBed != null && !sBofBed.HasBeenDestroyed)
            {
                foreach (BedData p in BofParts(sBofBed)) p.Owner = null;  // the copy never owned a live link: Dispose must not clear the Sim's own bed
                sBofBed.Destroy();
            }
            sBofHh = null; sBofFrom = null; sBofTo = null; sBofBed = null; sBofSim = null; sBofSimBed = null; sBofOwners = null; sBofThrew = "";
            sBofSet = false; sBofBase = null;
        }
    }
}
