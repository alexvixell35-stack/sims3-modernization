using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Island;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Houseboat unit re-cloud (docs/370 §78.2; switch cloudedrecloudunits, tuning kCloudedRecloudUnits, default off; needs
    // cloudedrecloud). Harness ops recloud-unit[:<port or houseboat lot id>] and recloud-unit-npc (a unit whose houseboat lot has
    // an NPC household). One op: the houseboat lot re-clouds first, then its port lot (hull + gangway ride in the port layer), each
    // page row gets the unit number in its ext word (native PagedExt), so CbPageIn of either member pages the unit in whole, port
    // first (HbPageUnit). Every other re-cloud of a unit member stays refused (RcUnitRefusal).
    // EA Houseboat.Dispose deletes its houseboat lot (DetachAndDestroyHouseboatLot -> World.DeleteHouseboatLot(mHouseboatLotId)),
    // so before the port lot's destroys the hull's mHouseboatLotId is set to 0 (the IC returns false for a lot id it cannot find,
    // docs/51) and the lot is unparented natively only; Lot.mSavedData.mHouseboatParent stays, so a save or reload re-parents as
    // vanilla. After the port lot pages in, the fresh hull (it reads its own mHouseboatLotId back) re-parents the lot through
    // EA's Lot.ParentToHouseboat (the world-builder fixup a page row does not replay).
    // Household: a houseboat of the household or unknown scope, any household Sim on any houseboat, or an unknown active household
    // refuses (CloudedHouseboatsCore.Candidate via HbHouseholdSails); both members also pass RecloudDecide and every RcOut check.
    // Counters [6000] units out, [6001] units refused, [6002] hull re-parents.
    public static partial class Fixes
    {
        const int kRcUnitOuts = 6000, kRcUnitRefused = 6001, kRcUnitRebinds = 6002;
        static bool RcUnitsOn() { return RecloudOn() && ShortcutOn("cloudedrecloudunits"); }

        // the unit op in flight: these two lots pass RcUnitRefusal (the houseboat lot also the houseboat rule)
        static ulong sRcUnitHb, sRcUnitPort;
        // houseboat lots unparented at a port page-out: lot id -> hull guid at that time (cleared at re-parent and world quit)
        static readonly Dictionary<ulong, ulong> sRcHbUnparented = new Dictionary<ulong, ulong>();
        static FieldInfo sRcHullLotField;

        static ulong RcHullLotId(Houseboat h)
        {
            if (sRcHullLotField == null) sRcHullLotField = typeof(Houseboat).GetField("mHouseboatLotId", BindingFlags.NonPublic | BindingFlags.Instance);
            return sRcHullLotField == null ? h.GetHouseboatLotId() : (ulong)sRcHullLotField.GetValue(h);
        }

        static bool RcUnitLifted(ulong id) { return CloudedHouseboatsCore.UnitLift(id, sRcUnitHb, sRcUnitPort, sRcUnitHb != 0 && RcIsOut(sRcUnitHb)); }

        // the unit of a port lot: gangway, docked hull, houseboat lot; null = candidate
        static string RcUnitGate(Lot dock, out Gangway g, out Houseboat hull, out Lot hb)
        {
            g = null; hull = null; hb = null;
            try
            {
                if (dock == null || dock.IsWorldLot || !dock.IsPortLot()) return "not a port lot";
                g = dock.GetGangway();
                hull = g == null ? null : g.GetHouseboat();
                hb = hull == null ? null : hull.GetHouseboatLot();
                if (hull == null) return "no houseboat at the gangway";
                Household hh = Household.ActiveHousehold;
                Household owner = hb == null ? null : hb.Household;
                bool hullHh = hh == null || (owner != null && (owner == hh || owner.IsActive));   // unknown scope counts as household
                bool busy = hull.InUse || hull.GetDriver() != null;
                int w = CloudedHouseboatsCore.Candidate(HbHouseholdSails(), g != null, true, hullHh, hull.IsDocked, hull.LotCurrent == dock,
                    hb != null && hb.GetHouseboat() == hull, busy, 0);
                return w == CloudedHouseboatsCore.kCandidate ? null : CloudedHouseboatsCore.Why(w);
            }
            catch (Exception x) { return "gate threw " + x.GetType().Name + " (unknown scope)"; }
        }

        static int RcUnitFree()
        {
            List<int> used = new List<int>();
            for (int i = 0; i < CloudedNative.Count(); i++) { int u = HbUnitBorn(CloudedNative.Id(i)); if (u > 0) used.Add(u); }
            return CloudedHouseboatsCore.FreeUnit(used.ToArray());
        }

        // recloud-unit: a vacant houseboat first; recloud-unit-npc: one with an NPC household; recloud-unit:<id> port or houseboat lot
        static Lot RcUnitPick(string op, out string why)
        {
            why = null;
            if (op.StartsWith("recloud-unit:"))
            {
                ulong id;
                if (!RcParse(op.Substring(13), out id)) { why = "bad lot id"; return null; }
                Lot l = LotManager.GetLot(id);
                if (l != null && l.IsHouseboatLot()) { Houseboat h = l.GetHouseboat(); Gangway pg = h == null ? null : h.GetPortGangway(); l = pg == null ? null : pg.LotCurrent; }
                if (l == null) why = "lot 0x" + id.ToString("X16") + " not found or houseboat not docked";
                return l;
            }
            bool npc = op == "recloud-unit-npc";
            Lot any = null;
            List<string> skipped = new List<string>();   // why each port lot was passed over: the hollow answer names it (12-06 d1)
            foreach (Lot dock in LotManager.AllLots)
            {
                Gangway g; Houseboat hull; Lot hb;
                if (dock == null || dock.IsWorldLot) continue;
                try { if (!dock.IsPortLot()) continue; } catch (Exception) { continue; }
                string at = "0x" + dock.LotId.ToString("X16") + " ";
                if (CbIndex(dock.LotId) >= 0) { skipped.Add(at + "port clouded"); continue; }
                string w = RcUnitGate(dock, out g, out hull, out hb);
                if (w == null && hb == null) w = "no houseboat lot";
                if (w != null) { skipped.Add(at + w); continue; }
                if (RcIsOut(hb.LotId)) return dock;   // a retry: this unit's houseboat lot is out, its port lot waits
                if (CbIndex(hb.LotId) >= 0) { skipped.Add(at + "houseboat lot clouded"); continue; }
                if (npc ? hb.Household != null : hb.Household == null) return dock;
                if (!npc && any == null) any = dock;
                skipped.Add(at + (npc ? "vacant" : "NPC household"));
            }
            if (any == null) why = (npc ? "no docked unit with an NPC household" : "no docked unit candidate") + " (" + (skipped.Count == 0 ? "no port lot" : string.Join(", ", skipped.ToArray())) + ")";
            return any;
        }

        static string RcUnitRun(string op)
        {
            int[] c = PatchCounters();
            if (!RcUnitsOn()) return "recloud: REFUSED switch cloudedrecloudunits off";
            string why;
            Lot dock = RcUnitPick(op, out why);
            Gangway g = null; Houseboat hull = null; Lot hb = null;
            if (why == null) why = RcUnitGate(dock, out g, out hull, out hb);
            if (why == null && hb == null) why = "hull has no houseboat lot";
            if (why != null)
            {
                c[kRcUnitRefused]++;
                string rl = "recloud unit refused port lot=0x" + (dock == null ? 0 : dock.LotId).ToString("X16") + ": " + why;
                DiagLine(rl);
                return "recloud: " + rl;
            }
            ulong hbId = hb.LotId, portId = dock.LotId;
            bool hbOut = RcIsOut(hbId);
            int unit = hbOut ? HbUnitBorn(hbId) : RcUnitFree();
            if (unit == 0) { c[kRcUnitRefused]++; DiagLine("recloud unit refused port lot=0x" + portId.ToString("X16") + ": unit numbers full"); return "recloud: unit refused: unit numbers full"; }
            sRcUnitHb = hbId; sRcUnitPort = portId;
            ObjectGuid gId = g.ObjectId, hId = hull.ObjectId;
            try
            {
                if (!hbOut)
                {
                    string a = RcOut(hbId);
                    if (!RcIsOut(hbId)) { if (!a.Contains("desim in flight")) c[kRcUnitRefused]++; return a; }   // nothing out: a plain refusal or a retry
                    if (CloudedNative.PagedExt(Lo(hbId), Hi(hbId), CloudedHouseboatsCore.UnitBits(unit)) <= 0)
                    {
                        CbPageIn(hbId, "unit ext failed");
                        DiagLine("recloud unit fail houseboat lot=0x" + hbId.ToString("X16") + ": PagedExt refused (paged back in)");
                        return "recloud: FAIL unit ext houseboat lot";
                    }
                }
                // the port lot's census pins the hull and gangway unless they are this unit's (CldFacts skip)
                sHbObj[gId] = true; sHbObj[hId] = true;
                string b = RcOut(portId);
                if (!RcIsOut(portId))
                {
                    bool retry = b.Contains("desim in flight");
                    if (!CloudedHouseboatsCore.UnitUndo(retry, CbNowUs() - sRcNpcT0)) return b;   // retried; the houseboat lot waits out
                    CbPageIn(hbId, "unit port refused");
                    c[kRcUnitRefused]++;
                    string ul = "recloud unit refused port lot=0x" + portId.ToString("X16") + " (houseboat lot=0x" + hbId.ToString("X16") + " paged back in): " + b;
                    DiagLine(ul);
                    return "recloud: " + ul;
                }
                if (CloudedNative.PagedExt(Lo(portId), Hi(portId), CloudedHouseboatsCore.UnitBits(unit)) <= 0)
                {
                    sRcDamaged = true;   // the hull is gone and the rows cannot say they are one unit: unknown state
                    DiagLine("recloud unit FAIL port lot=0x" + portId.ToString("X16") + ": PagedExt refused");
                    return "recloud: FAIL unit ext port lot";
                }
                c[kRcUnitOuts]++;
                string line = "recloud unit out unit=" + unit + " houseboat=0x" + hbId.ToString("X16") + " port=0x" + portId.ToString("X16")
                    + " household=" + (hb.Household == null ? "none" : "npc");
                DiagLine(line);
                return "recloud: " + line;
            }
            finally { sRcUnitHb = sRcUnitPort = 0; sHbObj.Remove(gId); sHbObj.Remove(hId); }
        }

        // RcOut, after OutWrite and before the destroys of a port lot: a hull's Dispose must not delete its (re-clouded) houseboat lot
        static string RcHullsOut(List<ulong> vector)
        {
            foreach (ulong o in vector)
            {
                Houseboat h = RcObj(o) as Houseboat;
                if (h == null) continue;
                ulong lotId = RcHullLotId(h);
                if (lotId == 0) continue;
                if (!RcIsOut(lotId) && CbIndex(lotId) < 0) return "hull 0x" + o.ToString("X16") + " still bound to live houseboat lot 0x" + lotId.ToString("X16");
                if (sRcHullLotField == null) return "Houseboat.mHouseboatLotId not found";
                sRcHullLotField.SetValue(h, 0UL);
                World.ParentLotToHouseboat(lotId, ObjectGuid.InvalidObjectGuid);
                sRcHbUnparented[lotId] = o;
                DiagLine("recloud unit hull 0x" + o.ToString("X16") + " detached from houseboat lot=0x" + lotId.ToString("X16"));
            }
            return null;
        }

        // RcFinish (any page-in): a houseboat lot unparented at a page-out gets its paged-in hull back (EA ParentToHouseboat)
        static void RcHullRebind()
        {
            if (sRcHbUnparented.Count == 0) return;
            Houseboat[] hulls = Sims3.Gameplay.Queries.GetObjects<Houseboat>();
            foreach (ulong lotId in new List<ulong>(sRcHbUnparented.Keys))
            {
                Houseboat hull = null;
                foreach (Houseboat h in hulls) if (h != null && !h.HasBeenDestroyed && RcHullLotId(h) == lotId) hull = h;
                Lot lot = LotManager.GetLot(lotId);
                if (hull == null || lot == null) continue;   // the port lot is not in yet
                ulong was = sRcHbUnparented[lotId];
                sRcHbUnparented.Remove(lotId);
                try
                {
                    lot.ParentToHouseboat(hull);
                    PatchCounters()[kRcUnitRebinds]++;
                    DiagLine("recloud unit rebind houseboat lot=0x" + lotId.ToString("X16") + " hull=0x" + hull.ObjectId.Value.ToString("X16") + " id=" + (hull.ObjectId.Value == was ? "same" : "new"));
                }
                catch (Exception x) { DiagLine("recloud unit rebind houseboat lot=0x" + lotId.ToString("X16") + " FAIL threw " + x.GetType().Name); }
            }
        }

        static void RcUnitWorldQuit() { sRcHbUnparented.Clear(); sRcUnitHb = sRcUnitPort = 0; }
    }
}
