using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Island;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Clouded lever 2 (docs/370 §44, tuning kCloudedHouseboats, default off; needs cloudedborn): a port lot (dock), the Houseboat hull
    // moored at its Gangway and the hull's houseboat lot are one unit. The hull is a product of the dock's mooring-post block (§40),
    // bound to its houseboat lot and the gangway by world-builder data (HouseboatLotId, PortGangwayId), and the houseboat lot is parented
    // to the hull (Lot.ParentToHouseboat), so a dock born alone leaves a houseboat lot without its hull (§30). Here the members are
    // marked only whole (unit number in the row flags, CloudedHouseboatsCore), paged in whole (dock first, so the §27 replay binds the
    // fresh hull to the lot and gangway before the houseboat lot's layer loads), and a unit split at load (one member refused by native)
    // pages its born members in at once.
    // Household: a houseboat of the household or of unknown scope, or driven, never clouds; while the household lives on or stands on
    // any houseboat every port unit stays loaded or pages in (EA's port pickers list loaded gangways only). NPC houseboat households
    // go through UnloadDesim (docs/370 §42) exactly as a static NPC home: the mark sets DesimClear, the live scan calls UdLive.
    // docs/370 §174: a household port lot, the selected Sim on any houseboat and a departure due within the page-in lead also refuse.
    public static partial class Fixes
    {
        static bool HbOn() { return ShortcutOn("cloudedborn") && Instantiator.kCloudedHouseboats; }

        // mark-time only: lot id -> unit number; hull and gangway ids whose pins the unit lifts (CldFacts skips them). Cleared after the mark.
        static readonly Dictionary<ulong, int> sHbUnit = new Dictionary<ulong, int>();
        static readonly Dictionary<ObjectGuid, bool> sHbObj = new Dictionary<ObjectGuid, bool>();
        static readonly Dictionary<int, int> sHbMembers = new Dictionary<int, int>();
        static readonly Dictionary<int, ulong> sHbHull = new Dictionary<int, ulong>();   // unit -> hull id (docs/394 §14 visual capture)
        static readonly List<HbRow> sHbRows = new List<HbRow>();
        sealed class HbRow { public int Unit; public Lot Lot; public CbLotState St; public uint Flags, Ext; }
        static bool sHbPaging;
        static int sHbSplitEpoch = -1, sHbLines;

        static void HbLog(string s) { if (sHbLines++ < 120) CbLogBoth(s); }
        static void CbLogBoth(string s) { ShortcutLog(s); CbDiag(s); }   // uncapped: rare lines a queue reads (docs/370 §174)

        // household on any houseboat (home or standing on one), or unknown: every port must stay loaded
        static bool HbHouseholdSails()
        {
            try
            {
                Household hh = Household.ActiveHousehold;
                if (hh == null) return true;   // unknown scope counts as household
                if (hh.LotHome != null && hh.LotHome.IsHouseboatLot()) return true;
                foreach (Sim s in hh.Sims) if (s == null || (s.LotCurrent != null && s.LotCurrent.IsHouseboatLot())) return true;
                Sim sel = PlumbBob.SelectedActor;   // docs/370 §174: the selected Sim counts even outside the household list
                return sel != null && sel.LotCurrent != null && sel.LotCurrent.IsHouseboatLot();
            }
            catch (Exception) { return true; }
        }

        // before the mark loop: number the candidate units, lift their hull and gangway pins for the mark
        static void HbBuildUnits()
        {
            sHbUnit.Clear(); sHbObj.Clear(); sHbMembers.Clear(); sHbRows.Clear(); sHbHull.Clear(); sHsSail.Clear(); sHbLines = 0;
            if (!HbOn()) return;
            bool sails = HbHouseholdSails();
            int units = 0, refused = 0;
            Houseboat[] hulls = HbLiveHulls();
            Dictionary<ObjectGuid, bool> helmQ = HbHelmQueued();   // null = unreadable: every hull counts as departing
            foreach (Lot dock in LotManager.AllLots)
            {
                if (dock == null || dock.IsWorldLot) continue;
                try
                {
                    if (!dock.IsPortLot()) continue;
                    Gangway g = dock.GetGangway();
                    bool twoHulls;
                    Houseboat hull = HbHullAt(g, hulls, out twoHulls);   // docs/394 I-749-12: paired from the live hull's own port
                    Lot hbLot = hull == null ? null : hull.GetHouseboatLot();
                    bool hullHh = hull != null && HbHullHousehold(hull);   // unknown scope counts as household (sails already refuses it)
                    bool busy = hull != null && (hull.InUse || hull.GetDriver() != null);
                    int w = CloudedHouseboatsCore.Candidate(sails, g != null, hull != null, hullHh, hull != null && hull.IsDocked,
                        hull != null && hull.LotCurrent == dock, hbLot != null && hbLot.GetHouseboat() == hull, busy, units, twoHulls,
                        HbPortHousehold(dock), hull != null && HbDepartSoon(hull, helmQ));
                    if (w != CloudedHouseboatsCore.kCandidate)
                    {
                        refused++;
                        HbLog("cloudedhouseboats: port lot=0x" + dock.LotId.ToString("X16") + " stays loaded: " + CloudedHouseboatsCore.Why(w));
                        continue;
                    }
                    int u = ++units;
                    sHbUnit[dock.LotId] = u; sHbObj[g.ObjectId] = true; sHbMembers[u] = 1;
                    if (hull != null) { sHbUnit[hbLot.LotId] = u; sHbObj[hull.ObjectId] = true; sHbMembers[u] = 2; sHbHull[u] = hull.ObjectId.Value; HsMarkUnit(u, hull, g, hbLot, hullHh); }
                }
                catch (Exception x) { refused++; HbLog("cloudedhouseboats: port lot=0x" + dock.LotId.ToString("X16") + " threw " + x.GetType().Name + " (stays loaded)"); }
            }
            HbLog("cloudedhouseboats: candidates units=" + units + " ports refused=" + refused + " household sails " + sails);
        }

        // the hull's houseboat lot belongs to the player's household, or the scope is unknown
        static bool HbHullHousehold(Houseboat hull)
        {
            Household hh = Household.ActiveHousehold;
            Lot l = hull.GetHouseboatLot();
            Household owner = l == null ? null : l.Household;
            return CloudedHouseboatsCore.HullHousehold(hh == null, owner == null, owner != null && (owner == hh || owner.IsActive));
        }

        // docs/370 §174: the dock lot's own household is the player's, or the scope is unknown
        static bool HbPortHousehold(Lot dock)
        {
            Household hh = Household.ActiveHousehold;
            Household owner = dock.Household;
            return CloudedHouseboatsCore.HullHousehold(hh == null, owner == null, owner != null && (owner == hh || owner.IsActive));
        }

        // docs/370 §174: hulls with an interaction queued on their helm or on the hull itself (any Sim): a departure in the making
        static Dictionary<ObjectGuid, bool> HbHelmQueued()
        {
            Dictionary<ObjectGuid, bool> q = new Dictionary<ObjectGuid, bool>();
            try
            {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.InteractionQueue == null) continue;
                foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                {
                    Helm helm = i == null ? null : i.Target as Helm;
                    Houseboat h = helm != null ? (helm.LotCurrent == null ? null : helm.LotCurrent.GetHouseboat()) : i == null ? null : i.Target as Houseboat;   // EA Helm.GetHouseboat = LotCurrent.GetHouseboat (private)
                    if (h != null) q[h.ObjectId] = true;
                }
            }
            }
            catch (Exception) { return null; }   // unknown: HbDepartSoon refuses every hull
            return q;
        }

        // docs/370 §174: EA's NPC move alarm (Houseboat.mNpcMoveAlarmHandle, NeverPersisted, armed at OnStartup on the hull's lot
        // manager, or Global with no lot) due within the page-in lead; unreadable = departing
        static FieldInfo sHbMoveAlarm;
        static bool HbDepartSoon(Houseboat hull, Dictionary<ObjectGuid, bool> helmQ)
        {
            bool known = false, armed = false;
            double minutes = 0;
            try
            {
                if (sHbMoveAlarm == null) sHbMoveAlarm = typeof(Houseboat).GetField("mNpcMoveAlarmHandle", BindingFlags.NonPublic | BindingFlags.Instance);
                if (sHbMoveAlarm != null)
                {
                    AlarmHandle a = (AlarmHandle)sHbMoveAlarm.GetValue(hull);
                    armed = a != AlarmHandle.kInvalidHandle;
                    AlarmManager m = hull.LotCurrent != null && hull.LotCurrent.AlarmManager != null ? hull.LotCurrent.AlarmManager : AlarmManager.Global;
                    if (armed) { minutes = m.GetTimeLeft(a, TimeUnit.Minutes); if (minutes <= 0) minutes = AlarmManager.Global.GetTimeLeft(a, TimeUnit.Minutes); }
                    known = true;   // 0 from both managers (not found) reads as due now: refuses
                }
            }
            catch (Exception) { known = false; }
            Lot l = hull.GetHouseboatLot();
            Household owner = l == null ? null : l.Household;
            // no owner = a vacant boat (EA's callback returns at once for it); a household or unknown owner never reaches here
            // (Candidate refuses kHouseholdBoat first). helmQ null = the queue scan threw: departing.
            bool soon = CloudedHouseboatsCore.DepartSoon(helmQ == null || helmQ.ContainsKey(hull.ObjectId), known, armed, minutes, owner != null && !owner.IsActive);
            if (soon) CbLogBoth("cloudedhouseboats: hull=0x" + hull.ObjectId.Value.ToString("X16") + " departure gate: queued " + (helmQ != null && helmQ.ContainsKey(hull.ObjectId))
                + " alarm " + (!known ? "unreadable" : armed ? minutes.ToString("0") + " min" : "none") + " household " + (owner == null ? "none" : "npc"));
            return soon;
        }

        // harness (docs/370 §174, queue clouded-hbdock-ip-1209), reflect_call Ts3Fixes.Fixes.CloudedHouseboatCheck:
        //   "pairing": every live hull: docked, its port gangway on the lot it stands on, the gangway's back-reference, the houseboat
        //     lot parented to it, EA's NPC move alarm armed (a paged-in hull re-arms it at OnStartup). Read-only.
        //   "ports": the ports EA lists for every NPC houseboat household (Helm.GetValidPortsForHousehold): none may be clouded. Read-only.
        //   "depart-soon:<minutes>": the first docked NPC hull's NPC move alarm re-armed to fire in <minutes> (EA's own callback;
        //     test forcing, switch on only; a boat every other unit gate passes), then the unit re-cloud of that boat
        //     (recloud-unit:<port>), which must refuse with the departure reason.
        public static string CloudedHouseboatCheck(string op)
        {
            try
            {
                if (op == "pairing")
                {
                    int n = 0, ok = 0, armed = 0; string bad = "";
                    foreach (Houseboat h in Sims3.Gameplay.Queries.GetObjects<Houseboat>())
                    {
                        if (h == null || h.HasBeenDestroyed) continue;
                        n++;
                        Gangway pg = h.GetPortGangway();
                        Lot hb = h.GetHouseboatLot();
                        bool good = !h.IsDocked || (pg != null && pg.LotCurrent == h.LotCurrent && pg.GetHouseboat() == h && hb != null && hb.GetHouseboat() == h);
                        if (good) ok++; else if (bad.Length < 300) bad += " 0x" + h.ObjectId.Value.ToString("X16") + ":" + (pg == null ? "port" : pg.LotCurrent != h.LotCurrent ? "lot" : pg.GetHouseboat() != h ? "backref" : "parent");   // the first failing part
                        if (sHbMoveAlarm == null) sHbMoveAlarm = typeof(Houseboat).GetField("mNpcMoveAlarmHandle", BindingFlags.NonPublic | BindingFlags.Instance);
                        if (sHbMoveAlarm != null && (AlarmHandle)sHbMoveAlarm.GetValue(h) != AlarmHandle.kInvalidHandle) armed++;
                    }
                    return "cloudedhouseboats: pairing hulls=" + n + " ok=" + ok + " bad=" + (n - ok) + " alarm armed=" + armed + (bad.Length > 0 ? " bad hulls" + bad : "");
                }
                if (op == "household-boat")   // the played family: boats it owns, and whether it lives on one (the live-feed repro needs 0 / land); unknown household counts as owning
                {
                    Household ah = Household.ActiveHousehold;
                    if (ah == null) return "cloudedhouseboats: household boats unknown owned=1 home=unknown";
                    int owned = 0;
                    foreach (Houseboat h in Sims3.Gameplay.Queries.GetObjects<Houseboat>())
                    {
                        Lot hb = h == null || h.HasBeenDestroyed ? null : h.GetHouseboatLot();
                        if (hb != null && hb.Household == ah) owned++;
                    }
                    return "cloudedhouseboats: household boats owned=" + owned + " home=" + (ah.LotHome != null && ah.LotHome.IsHouseboatLot() ? "boat" : "land");
                }
                if (op == "units-out")   // unit members still out, and the out houseboat lots of an NPC household (read-only)
                {
                    int n = 0, npc = 0;
                    Household ah = Household.ActiveHousehold;
                    for (int i = 0; i < CloudedIc.Count(); i++)
                    {
                        ulong id = CloudedIc.Id(i);
                        if (HbUnitBorn(id) <= 0 || !RcIsOut(id)) continue;
                        n++;
                        Lot l = LotManager.GetLot(id);
                        Household o = l == null || !l.IsHouseboatLot() ? null : l.Household;
                        if (ah != null && o != null && o != ah && !o.IsActive) npc++;
                    }
                    return "cloudedhouseboats: units out=" + n + " npc=" + npc;
                }
                if (op == "ports")
                {
                    int hh = 0, listed = 0, clouded = 0;
                    foreach (Household h in Household.sHouseholdList)
                    {
                        if (h == null || h.IsActive || h.LotHome == null || !h.LotHome.IsHouseboatLot()) continue;
                        hh++;
                        foreach (Lot p in Helm.GetValidPortsForHousehold(h)) { listed++; if (p != null && CbIndex(p.LotId) >= 0) clouded++; }
                    }
                    return "cloudedhouseboats: ports npc households=" + hh + " listed=" + listed + " clouded=" + clouded;
                }
                if (op.StartsWith("depart-soon:"))
                {
                    if (!HbOn()) return "cloudedhouseboats: depart-soon REFUSED switch off";
                    float min = float.Parse(op.Substring(12), System.Globalization.CultureInfo.InvariantCulture);
                    if (sHbMoveAlarm == null) sHbMoveAlarm = typeof(Houseboat).GetField("mNpcMoveAlarmHandle", BindingFlags.NonPublic | BindingFlags.Instance);
                    MethodInfo cb = typeof(Houseboat).GetMethod("NpcMovePortCallback", BindingFlags.NonPublic | BindingFlags.Instance);
                    foreach (Houseboat h in Sims3.Gameplay.Queries.GetObjects<Houseboat>())
                    {
                        Lot hb = h == null || h.HasBeenDestroyed ? null : h.GetHouseboatLot();
                        if (hb == null || hb.Household == null || hb.Household.IsActive || !h.IsDocked || h.LotCurrent == null || CbIndex(h.LotCurrent.LotId) >= 0) continue;
                        Gangway g2; Houseboat h2; Lot hb2;   // a boat every other unit gate passes, so only the departure can refuse it
                        if (RcUnitGate(h.LotCurrent, out g2, out h2, out hb2) != null || h2 != h || CbIndex(hb.LotId) >= 0) continue;
                        if (sHbMoveAlarm == null || cb == null) return "cloudedhouseboats: depart-soon FAIL EA alarm members not found";
                        h.RemoveAlarm((AlarmHandle)sHbMoveAlarm.GetValue(h));
                        AlarmHandle a = h.AddAlarm(min, TimeUnit.Minutes, (AlarmTimerCallback)Fixes.Bind(typeof(AlarmTimerCallback), h, cb), "Npc move port alarm", AlarmType.NeverPersisted);
                        sHbMoveAlarm.SetValue(h, a);
                        string port = "0x" + h.LotCurrent.LotId.ToString("X16");
                        // the unit re-cloud of this very boat must refuse now (the departure gate); off: the op's own refusal
                        return "cloudedhouseboats: depart-soon hull=0x" + h.ObjectId.Value.ToString("X16") + " port=" + port + " in " + min + " min; " + RcUnitRun("recloud-unit:" + port);
                    }
                    return "cloudedhouseboats: depart-soon REFUSED no docked NPC hull on a loaded port";
                }
                return "cloudedhouseboats: unknown op " + op;
            }
            catch (Exception x) { return "cloudedhouseboats: check " + op + " threw " + x.GetType().Name; }
        }

        static Houseboat[] HbLiveHulls() { return Instantiator.kCloudedHouseboats ? Sims3.Gameplay.Queries.GetObjects<Houseboat>() : null; }

        // docs/394 I-749-12: the hull docked at gangway g, paired from the live hulls' own port (mPortGangwayId, the save state)
        // rather than the gangway's back-reference, which can still name the world-file hull after a vanilla port move and a
        // reload. No live hull claims g: the back-reference, only when its hull names no other port. Switch off or no hull list:
        // the back-reference as before. twoHulls: more than one live hull claims g (vanilla double booking): the port stays loaded.
        static Houseboat HbHullAt(Gangway g, Houseboat[] hulls, out bool twoHulls)
        {
            twoHulls = false;
            if (g == null) return null;
            Houseboat back = g.GetHouseboat();
            if (!Instantiator.kCloudedHouseboats || hulls == null) return back;
            Houseboat claim = null;
            int claims = 0;
            foreach (Houseboat h in hulls)
            {
                if (h == null || h.HasBeenDestroyed || h.GetPortGangway() != g) continue;
                claims++;
                if (claim == null || HbHullHousehold(h)) claim = h;   // a household claimer is the one the household rule sees
            }
            bool backLive = back != null && !back.HasBeenDestroyed;
            Gangway backPort = backLive ? back.GetPortGangway() : null;
            int p = CloudedHouseboatsCore.PairHull(claims, backLive, backPort != null && backPort != g);
            twoHulls = p == CloudedHouseboatsCore.kPairConflict;
            if (p != CloudedHouseboatsCore.kPairBackRef && back != claim)
                HbLog("cloudedhouseboats: pairing gangway=0x" + g.ObjectId.Value.ToString("X16") + " hull=" + (claim == null ? "none" : "0x" + claim.ObjectId.Value.ToString("X16"))
                    + " from the live hull's port (back-ref " + (back == null ? "none" : "0x" + back.ObjectId.Value.ToString("X16")) + ", claims " + claims + ")");
            return p == CloudedHouseboatsCore.kPairBackRef ? back : claim;
        }

        // docs/370 §217.7 r2: the lots queued Sims send a hull to (Helm.MoveToPort.Definition.DestinationPort, or the target lot of the
        // MoveToPortLotProxy; key 0 = a port move naming no lot, which reads as unknown). null = the queues are unreadable.
        static Dictionary<ulong, bool> HbPortHeading()
        {
            Dictionary<ulong, bool> q = new Dictionary<ulong, bool>();
            try
            {
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.InteractionQueue == null) continue;
                    foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                    {
                        if (i == null) continue;
                        Helm.MoveToPort.Definition d = i.InteractionDefinition as Helm.MoveToPort.Definition;
                        Lot dest = d != null ? d.DestinationPort : i is Helm.MoveToPortLotProxy ? i.Target as Lot : null;
                        if (d != null || i is Helm.MoveToPortLotProxy) q[dest == null ? 0UL : dest.LotId] = true;
                    }
                }
            }
            catch (Exception) { return null; }
            return q;
        }

        // docs/370 §217.7: CloudedHouseboatsCore.EmptyPort on the live world; a read that throws reaches the caller's catch (unit: refused).
        // The hull list is read whatever kCloudedHouseboats says, so a hull that claims this port always counts. A hull bound to this
        // port is the hull input (docked, leaving or returning); a boat elsewhere only counts when it is heading here or unreadable.
        static bool HbEmptyPort(Lot dock, Dictionary<ulong, bool> kept)
        {
            Gangway g = dock.GetGangway();
            if (g == null || kept == null) return false;
            Dictionary<ulong, bool> heading = HbPortHeading();
            bool hull = g.GetHouseboat() != null, movingUnbound = false;
            int claims = 0;
            foreach (Houseboat h in Sims3.Gameplay.Queries.GetObjects<Houseboat>())
            {
                if (h == null || h.HasBeenDestroyed) continue;
                Gangway hp = h.GetPortGangway();
                if (hp == g) { hull = true; claims++; }
                if (hp == null && (h.GetDriver() != null || h.InUse)) movingUnbound = true;
            }
            bool underway = CloudedHouseboatsCore.PortHeading(heading == null, heading != null && heading.ContainsKey(0UL), heading != null && heading.ContainsKey(dock.LotId), movingUnbound);
            return CloudedHouseboatsCore.EmptyPort(kept.ContainsKey(g.ObjectId.Value), hull, claims > 1, underway, HbHouseholdSails(), HbPortHousehold(dock));
        }

        static int HbUnitAtMark(ulong id) { int u; return sHbUnit.TryGetValue(id, out u) ? u : 0; }

        // a unit member's decision, as a static lot's (docs/370 §174): the houseboat-lot rule is the unit's (lifted); NPC homes as
        // static NPC homes: the mark already set DesimClear under UdOn (CbMark), the live scan clears the Sims with UdLive only for
        // the rules UnloadDesim lifts (CbStep's static branch). Never a de-sim at the mark.
        static int HbMember(Lot lot, CloudedCore.LotFacts f, bool vacantOn, int r, bool live)
        {
            if (lot.IsHouseboatLot()) { f.Houseboat = CloudedCore.kNo; r = CloudedCore.Decide(f, vacantOn, VnOn()); }
            return live && r != CloudedCore.kCloudable && UdOn() && UnloadDesimCore.Lifts(r) ? UdLive(lot, f, vacantOn, r) : r;
        }

        static void HbDefer(int unit, Lot lot, CbLotState st, uint flags, uint ext) { sHbRows.Add(new HbRow { Unit = unit, Lot = lot, St = st, Flags = flags, Ext = ext }); }

        // after the mark loop: mark whole units only (every member deferred), with the unit number in the row ext word (docs/370 §55)
        static int HbMarkUnits(Dictionary<ulong, bool> markSp, int rows)
        {
            int added = 0, whole = 0, part = 0;
            Dictionary<int, int> got = new Dictionary<int, int>();
            foreach (HbRow r in sHbRows) { int k; got.TryGetValue(r.Unit, out k); got[r.Unit] = k + 1; }
            foreach (KeyValuePair<int, int> m in sHbMembers)
            {
                int k; got.TryGetValue(m.Key, out k);
                if (CloudedHouseboatsCore.Whole(m.Value, k))
                {
                    // every member's row must fit before the first member loses a spawn
                    if (CloudedHouseboatsCore.RowsFit(rows, m.Value)) { rows += m.Value; whole++; }
                    else { sHbRows.RemoveAll(r => r.Unit == m.Key); HbLog("cloudedhouseboats: unit=" + m.Key + " mark table full: stays loaded"); }
                }
                else { part++; if (k > 0) HbLog("cloudedhouseboats: unit=" + m.Key + " not whole (" + k + " of " + m.Value + " markable): stays loaded"); }
            }
            // the whole units' gated spawns go only now (a unit that stays loaded keeps its objects); the row is then read again
            foreach (HbRow r in sHbRows)
            {
                int k; got.TryGetValue(r.Unit, out k);
                if (!CloudedHouseboatsCore.Whole(sHbMembers[r.Unit], k)) continue;
                try { SgClear(r.Lot, markSp, "born", null); r.St = CbStateMk(r.Lot, r.Lot.LotId, markSp, "mark"); }
                catch (Exception x) { got[r.Unit] = -1; HbLog("cloudedhouseboats: unit=" + r.Unit + " clear threw " + x.GetType().Name + ": stays loaded"); }
            }
            foreach (HbRow r in sHbRows)
            {
                int k; got.TryGetValue(r.Unit, out k);
                if (!CloudedHouseboatsCore.Whole(sHbMembers[r.Unit], k)) continue;
                ulong id = r.Lot.LotId;
                ulong[] sail;   // docs/394 §15: an NPC sailing unit keeps its hull and gangway live on the clouded port lot
                bool sailPort = sHsSail.TryGetValue(r.Unit, out sail) && r.Lot.IsPortLot();
                if (CloudedIc.Mark(1, Lo(id), Hi(id), (uint)r.St.Count, r.St.Census, r.St.Worth, r.Flags | (sailPort ? CloudedCore.kFlagKeeps : 0u)) > 0)
                {
                    if (sailPort) HsKeepDock(r.Lot, id, sail);
                    CloudedIc.MarkExt(Lo(id), Hi(id), CloudedCore.EnsurePack(r.Ext | CloudedHouseboatsCore.UnitBits(r.Unit), r.St.Gate));
                    CiMark(id, r.St.Ids);   // docs/370 sec. 65
                    added++;
                    sCbMarkClasses[id] = r.St.Classes; sCbMarkLv[id] = r.St.Lv; sCbMarkOut[id] = r.St.Outside; sCbMarkNoScript[id] = r.St.NoScript; sCbMarkGate[id] = r.St.Gate; sCbMarkIds[id] = r.St.Ids;
                    FpMark(r.Lot, id, markSp);   // docs/370 §145.7: unit rows get the identity basis too (kCloudedBornIdentity; nothing when off)
                    // docs/394 §14: native captures the docked hull's model key and pose for [Clouded] HouseboatVisual (off: -1, nothing kept)
                    ulong hullId;
                    if (r.Lot.IsHouseboatLot() && sail == null && sHbHull.TryGetValue(r.Unit, out hullId))   // a sailing unit's hull stays live: no stand-in visual
                        HbLog("cloudedhouseboats: visual capture unit=" + r.Unit + " lot=0x" + id.ToString("X16") + " rc=" + CloudedIc.Mark(10, Lo(id), Hi(id), (uint)hullId, (uint)(hullId >> 32), 0, 0));
                    HbLog("cloudedhouseboats: marked unit=" + r.Unit + " lot=0x" + id.ToString("X16") + " objects=" + r.St.Count + " classes " + CloudedCore.ClassList(r.St.Classes));
                }
                else HbLog("cloudedhouseboats: mark refused unit=" + r.Unit + " lot=0x" + id.ToString("X16") + " (stays loaded)");
            }
            HbLog("cloudedhouseboats: mark units whole=" + whole + " not whole=" + part + " lots=" + added);
            sHbUnit.Clear(); sHbObj.Clear(); sHbMembers.Clear(); sHbRows.Clear(); sHbHull.Clear(); sHsSail.Clear();
            return added;
        }

        static int HbUnitBorn(ulong id) { return CloudedHouseboatsCore.UnitOf(CloudedIc.Expect(Lo(id), Hi(id), 5)); }

        // live scan of a born unit member: household on a houseboat pages every unit in; else the unit's houseboat-lot lift
        static int HbLive(Lot lot, CloudedCore.LotFacts f, bool vacant, int r)
        {
            if (!HbOn() || HbHouseholdSails()) return CloudedCore.kHouseboat;
            return r == CloudedCore.kCloudable && !lot.IsHouseboatLot() ? r : HbMember(lot, f, vacant, r, true);
        }

        // page a whole unit in (any trigger: fill, must-load, move dialog, destination): port lot first
        static bool HbPageUnit(ulong id, int unit, string why)
        {
            List<ulong> ids = new List<ulong>();
            for (int i = 0; i < CloudedIc.Count(); i++) { ulong x = CloudedIc.Id(i); if (HbUnitBorn(x) == unit) ids.Add(x); }
            if (ids.IndexOf(id) < 0) ids.Add(id);
            // a unit pages in whole: while one member's drop is not finished, all wait for that member
            foreach (ulong x in ids) if (RcSinceFlushUs(x) < RecloudCore.kFlushSettleUs) { sCbAfterFlush.Defer(x, why); return false; }
            bool[] port = new bool[ids.Count];
            for (int i = 0; i < ids.Count; i++) { Lot l = LotManager.GetLot(ids[i]); port[i] = l != null && l.IsPortLot(); }
            bool ok = true;
            sHbPaging = true;
            try { foreach (int i in CloudedHouseboatsCore.PageOrder(port)) ok &= CbPageIn(ids[i], why + " (unit " + unit + ")"); }
            finally { sHbPaging = false; }
            HbLog("cloudedhouseboats: pagein unit=" + unit + " lots=" + ids.Count + " why=" + why + " ok=" + ok);
            return ok;
        }

        // once per world session in live mode: a unit with born and loaded members (native refused one at load) pages its born ones in
        static void HbSplitCheck()
        {
            if (sHbSplitEpoch == sCbEpoch) return;
            sHbSplitEpoch = sCbEpoch;
            Dictionary<int, int> listed = new Dictionary<int, int>(), born = new Dictionary<int, int>();
            Dictionary<int, ulong> anyBorn = new Dictionary<int, ulong>();
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || l.IsWorldLot) continue;
                int u = CloudedHouseboatsCore.UnitOf(CloudedIc.ListRow(Lo(l.LotId), Hi(l.LotId), 5));
                if (u == 0) continue;
                int k; listed.TryGetValue(u, out k); listed[u] = k + 1;
                if (CbIndex(l.LotId) >= 0) { born.TryGetValue(u, out k); born[u] = k + 1; anyBorn[u] = l.LotId; }
            }
            foreach (KeyValuePair<int, int> m in listed)
            {
                int b; born.TryGetValue(m.Key, out b);
                if (CloudedHouseboatsCore.Split(m.Value, b)) { HbLog("cloudedhouseboats: unit=" + m.Key + " split at load (born " + b + " of " + m.Value + ")"); HbPageUnit(anyBorn[m.Key], m.Key, "unit split"); }
            }
        }
    }
}
