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
    // refuses (CloudedHouseboatsCore.Candidate via HbHouseholdSails), as do a household port lot and a departure due within the
    // page-in lead (docs/370 §174); both members also pass RecloudDecide and every RcOut check.
    // Counters [6000] units out, [6001] units refused, [6002] hull re-parents.
    public static partial class Fixes
    {
        const int kRcUnitOuts = 6000, kRcUnitRefused = 6001, kRcUnitRebinds = 6002;
        // ScOn: without save-complete a save keeps the unit out, and the hull re-parent / re-pair notes below are memory only (lost at reload)
        static bool RcUnitsOn() { return RecloudOn() && ShortcutOn("cloudedrecloudunits") && Instantiator.kCloudedHouseboats && ScOn(); }   // docs/370 §172: units only with houseboat clouding on

        // the unit op in flight: these two lots pass RcUnitRefusal (the houseboat lot also the houseboat rule)
        static ulong sRcUnitHb, sRcUnitPort;
        // houseboat lots unparented at a port page-out: lot id -> hull guid at that time (cleared at re-parent and world quit)
        static readonly Dictionary<ulong, ulong> sRcHbUnparented = new Dictionary<ulong, ulong>();
        // docs/370 §206: unit hulls whose port lot went out: hull guid -> port lot id (cleared at re-pair and world quit)
        static readonly Dictionary<ulong, ulong> sRcHullPort = new Dictionary<ulong, ulong>();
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
                bool twoHulls;
                hull = HbHullAt(g, HbLiveHulls(), out twoHulls);   // docs/394 I-749-12 (kCloudedHouseboats; off: the back-reference)
                hb = hull == null ? null : hull.GetHouseboatLot();
                if (hull == null) return "no houseboat at the gangway";
                Household hh = Household.ActiveHousehold;
                Household owner = hb == null ? null : hb.Household;
                bool hullHh = CloudedHouseboatsCore.HullHousehold(hh == null, owner == null, owner != null && (owner == hh || owner.IsActive));   // unknown scope counts as household
                bool busy = hull.InUse || hull.GetDriver() != null;
                int w = CloudedHouseboatsCore.Candidate(HbHouseholdSails(), g != null, true, hullHh, hull.IsDocked, hull.LotCurrent == dock,
                    hb != null && hb.GetHouseboat() == hull, busy, 0, twoHulls, HbPortHousehold(dock), HbDepartSoon(hull, HbHelmQueued()));   // docs/370 §174
                return w == CloudedHouseboatsCore.kCandidate ? null : CloudedHouseboatsCore.Why(w);
            }
            catch (Exception x) { return "gate threw " + x.GetType().Name + " (unknown scope)"; }
        }

        static int RcUnitFree()
        {
            List<int> used = new List<int>();
            for (int i = 0; i < CloudedIc.Count(); i++) { int u = HbUnitBorn(CloudedIc.Id(i)); if (u > 0) used.Add(u); }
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
            Dictionary<object, bool> house = null; bool houseDone = false;   // npc: the played household's reference walk, once (RcHouseLots)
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
                if (npc && hb.Household != null)
                {
                    // 2026-12-10 (ip-clouded-hbdock-natdefer: "a household lives here" on 0x3A7A005540D45EF0, the pick was not stable): RcFacts keeps the
                    // NPC-home lift (DesimClear) only when the played household's reference walk does not reach the lot, so a unit the walk reaches
                    // always refuses. The same walk filters the pick (unknown household or incomplete walk = reached = skipped).
                    if (house == null) { Household ah = Household.ActiveHousehold; house = ah == null ? null : RcHouseLots(ah, out houseDone); }
                    if (house == null || !houseDone || house.ContainsKey(hb)) { skipped.Add(at + "NPC household, but the played household reaches the lot"); continue; }
                    string kr;
                    if (UdOn() && UdKeepers(hb, out kr)) { skipped.Add(at + "NPC household, but ClearArea keeps a Sim there (" + kr.Trim() + ")"); continue; }   // 2026-12-11 (hbdock-fold-ea169: Tariq Scott kept)
                    return dock;
                }
                if (!npc && hb.Household == null) return dock;
                if (!npc && any == null) any = dock;
                skipped.Add(at + (npc ? "vacant" : "NPC household"));
            }
            if (any == null) why = (npc ? "no docked unit with an NPC household" : "no docked unit candidate") + " (" + (skipped.Count == 0 ? "no port lot" : string.Join(", ", skipped.ToArray())) + ")";
            return any;
        }

        static string RcUnitRun(string op)
        {
            int[] c = PatchCounters();
            if (!RcUnitsOn()) return "recloud: REFUSED switch cloudedrecloudunits off (or houseboats / save-complete off)";
            string why;
            Lot dock = RcUnitPick(op, out why);
            Gangway g = null; Houseboat hull = null; Lot hb = null;
            if (why == null) why = RcUnitGate(dock, out g, out hull, out hb);
            if (why == null && hb == null) why = "hull has no houseboat lot";
            if (why != null)
            {
                RcUnitHalfBack(sRcUnitHalf, 0, "unit gate");   // a retry whose boat or household changed while it waited
                sRcUnitHalf = 0;
                c[kRcUnitRefused]++;
                string rl = "recloud unit refused port lot=0x" + (dock == null ? 0 : dock.LotId).ToString("X16") + ": " + why;
                DiagLine(rl);
                return "recloud: " + rl;
            }
            ulong hbId = hb.LotId, portId = dock.LotId;
            bool hbOut = RcIsOut(hbId);
            int unit = hbOut ? HbUnitBorn(hbId) : RcUnitFree();
            if (unit == 0) { c[kRcUnitRefused]++; DiagLine("recloud unit refused port lot=0x" + portId.ToString("X16") + ": unit numbers full"); return "recloud: unit refused: unit numbers full"; }
            sRcUnitHb = hbId; sRcUnitPort = portId; sRcUnitHalf = 0;
            bool sail = HsLiveOn() && hb.Household != null && RcHullLotId(hull) == hbId;
            ObjectGuid gId = g.ObjectId, hId = hull.ObjectId;
            bool whole = false;   // both lots out and marked as one unit: the finally leaves them out
            try
            {
                if (!hbOut)
                {
                    // docs/370 §174: [Clouded] HouseboatVisual shows this docked boat while the unit is out (native op 11, live list
                    // only; off or unmapped: -1, nothing kept)
                    int vis = sail ? 1 : CloudedIc.Mark(11, Lo(hbId), Hi(hbId), (uint)hId.Value, (uint)(hId.Value >> 32), 0, 0);
                    HbLog("cloudedhouseboats: visual capture live unit=" + unit + " lot=0x" + hbId.ToString("X16") + " rc=" + vis);
                    if (sHlOp == portId && vis <= 0) { c[kRcUnitRefused]++; DiagLine("recloud unit refused port lot=0x" + portId.ToString("X16") + ": no visual"); return "recloud: unit refused: no visual"; }
                    if (!sail) HlNoteDeparture(hull, portId);   // the alarm dies with the hull
                    string a = RcOut(hbId);
                    if (!RcIsOut(hbId)) { if (!a.Contains(" in flight")) c[kRcUnitRefused]++; return a; }   // nothing out: a plain refusal or a retry
                    if (CloudedIc.PagedExt(Lo(hbId), Hi(hbId), CloudedIc.Expect(Lo(hbId), Hi(hbId), 5) | CloudedHouseboatsCore.UnitBits(unit)) <= 0)
                    {
                        CbPageIn(hbId, "unit ext failed");
                        DiagLine("recloud unit fail houseboat lot=0x" + hbId.ToString("X16") + ": PagedExt refused (paged back in)");
                        return "recloud: FAIL unit ext houseboat lot";
                    }
                }
                // the port lot's census pins the hull and gangway unless they are this unit's (CldFacts skip)
                sHbObj[gId] = true; sHbObj[hId] = true;
                if (sail) { HsKeep hk = new HsKeep(); hk.Hull = hId.Value; hk.Gangway = gId.Value; hk.Pos = hull.Position; sHsKeepPort[portId] = hk; }
                string b = RcOut(portId);
                if (!RcIsOut(portId))
                {
                    bool retry = b.Contains(" in flight");   // desim or route cancel (§11.9): the answers RcStep retries
                    if (CloudedHouseboatsCore.UnitKeepsHalf(retry, RtOurs(portId), CbNowUs() - sRcNpcT0)) { sRcUnitHalf = hbId; return b; }   // retried; the houseboat lot waits out
                    CbPageIn(hbId, "unit port refused");
                    c[kRcUnitRefused]++;
                    string ul = "recloud unit refused port lot=0x" + portId.ToString("X16") + " (houseboat lot=0x" + hbId.ToString("X16") + " paged back in): " + b;
                    DiagLine(ul);
                    return CloudedHouseboatsCore.UndoneAnswer("recloud: " + ul);
                }
                if (CloudedIc.PagedExt(Lo(portId), Hi(portId), CloudedIc.Expect(Lo(portId), Hi(portId), 5) | CloudedHouseboatsCore.UnitBits(unit)) <= 0)
                {
                    sRcDamaged = true;   // the hull is gone and the rows cannot say they are one unit: unknown state
                    CbPageIn(portId, "unit ext failed");   // hull first, then its houseboat lot
                    CbPageIn(hbId, "unit ext failed");
                    DiagLine("recloud unit FAIL port lot=0x" + portId.ToString("X16") + ": PagedExt refused");
                    return "recloud: FAIL unit ext port lot";
                }
                whole = true;
                c[kRcUnitOuts]++;
                sRcHullPort[hId.Value] = portId;   // docs/370 §206: EA's Gangway.Dispose cleared a live hull's port; RcHullRebind re-pairs it
                string line = "recloud unit out unit=" + unit + " houseboat=0x" + hbId.ToString("X16") + " port=0x" + portId.ToString("X16")
                    + " household=" + (hb.Household == null ? "none" : "npc");
                DiagLine(line);
                if (sail) HsH0Check();
                return "recloud: " + line;
            }
            finally
            {
                try { if (!whole && sRcUnitHalf != hbId) RcUnitHalfBack(hbId, portId, "unit half"); }   // also a throw between or after the two page-outs
                finally { if (!RcIsOut(portId)) sHsKeepPort.Remove(portId); sRcUnitHb = sRcUnitPort = 0; sHbObj.Remove(gId); sHbObj.Remove(hId); }
            }
        }

        static ulong sRcUnitHalf;   // houseboat lot left out for a retry of its port lot

        // whatever of an unfinished unit is out pages back in, port (hull) first. portId 0 = a held retry: its port lot is in
        static void RcUnitHalfBack(ulong hbId, ulong portId, string why)
        {
            if (hbId == 0) return;
            if (portId != 0 && RcIsOut(portId)) CbPageIn(portId, why);
            if (RcIsOut(hbId)) CbPageIn(hbId, why);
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
            RcHullRepair();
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

        // docs/370 §206 (EA IP hbdock 12-10: pairing bad=1 after the unit page-in, no "hull detached" line): the hull is not in the
        // port lot's native vector, so it stays live while its gangway is destroyed, and EA's Gangway.Dispose -> OnPortGangwayDisposed
        // clears its mPortGangwayId. Once the port lot is back, the gangway that still names the hull is its port again (EA SetPortGangway,
        // as CreateAndDockHouseboat). A hull destroyed and paged in keeps its port: nothing to do. Non-household units only (unit gate).
        static void RcHullRepair()
        {
            if (sRcHullPort.Count == 0) return;
            foreach (ulong hid in new List<ulong>(sRcHullPort.Keys))
            {
                ulong portId = sRcHullPort[hid];
                Lot port = LotManager.GetLot(portId);
                if (port == null || RcIsOut(portId) || CbIndex(portId) >= 0) continue;   // the port lot is not in yet
                sRcHullPort.Remove(hid);
                Houseboat hull = Sims3.Gameplay.Abstracts.GameObject.GetObject<Houseboat>(new ObjectGuid(hid));
                if (hull == null || hull.HasBeenDestroyed || hull.GetPortGangway() != null) continue;
                Gangway g = null;
                foreach (Gangway x in port.GetObjects<Gangway>()) if (x != null && !x.HasBeenDestroyed && x.GetHouseboat() == hull) g = x;
                if (g == null) { DiagLine("recloud unit repair hull=0x" + hid.ToString("X16") + " port=0x" + portId.ToString("X16") + " no gangway names it"); continue; }
                try
                {
                    hull.SetPortGangway(g);
                    PatchCounters()[kRcUnitRebinds]++;
                    DiagLine("recloud unit repair hull=0x" + hid.ToString("X16") + " port gangway=0x" + g.ObjectId.Value.ToString("X16"));
                }
                catch (Exception x) { DiagLine("recloud unit repair hull=0x" + hid.ToString("X16") + " FAIL threw " + x.GetType().Name); }
            }
        }

        static void RcUnitWorldQuit() { HlReset(); sHsKeepPort.Clear(); sRcHbUnparented.Clear(); sRcHullPort.Clear(); sRcUnitHb = sRcUnitPort = sRcUnitHalf = 0; }
    }
}
