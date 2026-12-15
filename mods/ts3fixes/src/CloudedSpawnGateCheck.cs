using System;
using System.Collections;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/370 §111, test-only forced repro of the spawn gate (§106): reflect_call Ts3Fixes.Fixes.CloudedSpawnGateCheck(op), one line
    // "cloudedborn: spawngate check <op> ok|FAIL ..." per call. Needs kCloudedSpawnGate on; every op refuses otherwise (the helper
    // is never reached with the switch off). Natural play seldom has a spawn on a lot that clouds (OL run: 74 lines "cleared 0
    // oneshot 0", blocked 0), so the repro forces each path with EA's own calls:
    //   seed          on a loaded community lot RecloudDecide accepts: EA's ForceAnUnscheduledSpawnAttempt on a spawner there until its
    //                 set holds a spawn (class A), plus one AshPile (class B); remembers the lot and its spawner position
    //   verify-clear  after the re-cloud (recloud-kind:spawnseed): the clear line of that lot has cleared >= 1, oneshot >= 1 when one was
    //                 seeded, and native-drop = cleared + oneshot
    //   block         while the lot is out: another spawner is moved onto the lot's spawner position for one attempt (restored at once)
    //                 and EA's ForceAnUnscheduledSpawnAttempt places into the clouded lot; counter 6021 must rise
    //   verify-block  after page-in: the page-in line of the lot counted blocked >= 1
    //   hh            a spawner is moved onto the active household's lot for one attempt: the spawn is placed and stays (never blocked,
    //                 never cleared, the lot is not clouded and RecloudDecide refuses it); the test spawn is destroyed again
    //   seed-keep     docs/370 §223: one AshPile on a vehicle-keep NPC home the §187 second pass listed and whose re-cloud has not begun
    //                 (placed before the pass, the changed object count makes the pass skip the lot); "wait" until the pass has run
    //   verify-keep   that lot's clear line took the AshPile (oneshot >= 1, native-drop = the sum) and no step left the world damaged
    //   in-keep       pages that lot in when it is still out (a must-load may have done it already)
    //   back-keep     the lot is loaded again, its page-in check is done, the AshPile is gone, still not damaged
    // Unknown-scope: no active household = every op FAILs, nothing is touched.
    public static partial class Fixes
    {
        static ulong sSgChkLot, sSgBlockLot;
        static Vector3 sSgChkPos;
        static int sSgChkSpawns, sSgChkOnce, sSgBlockWorldDelta = -1;
        static readonly Dictionary<ulong, int[]> sSgLast = new Dictionary<ulong, int[]>();      // lot -> {cleared, oneshot, native-drop} of its last clear
        static readonly Dictionary<ulong, int[]> sSgPagedBlocked = new Dictionary<ulong, int[]>(); // lot -> {A, B} of its last page-in line

        // docs/370 §114 item 3: the block step needs a lot that stays clouded. A festival, dive or beach lot that is due (or an
        // adventure-key lot) pages back in at once ("special due", SV Central Park 12-07: blocked 0), so recloud-kind:spawnblock takes
        // the community lot with the most objects that is not the seed lot, not special due and that RecloudDecide accepts
        static ulong SgPickBlockLot()
        {
            ulong best = 0;
            int most = -1;
            foreach (Lot lot in LotManager.AllLots)
            {
                try
                {
                    if (lot == null || lot.IsWorldLot || !lot.IsCommunityLot || lot.Household != null || lot.LotId == sSgChkLot || CbIndex(lot.LotId) >= 0 || RcIsOut(lot.LotId)) continue;
                    if (CbSpecialMust(lot, lot.LotId) != CloudedCore.kCloudable) continue;
                    List<ulong> ids = new List<ulong>();
                    RcCensus(lot.LotId, ids);
                    if (ids.Count <= most || CloudedCore.RecloudDecide(RcFacts(lot, ids)) != CloudedCore.kCloudable || RcObjectsRefusal(lot, ids) != null) continue;
                    best = lot.LotId; most = ids.Count;
                }
                catch (Exception) { }
            }
            sSgBlockLot = best;
            if (best != 0) DiagLine("cloudedborn: spawngate block-lot pick lot=0x" + best.ToString("X16") + " objects=" + most);
            return best;
        }

        public static string CloudedSpawnGateCheck(string op)
        {
            string r;
            try { r = SgCheck(op); } catch (Exception x) { r = "FAIL threw " + x.GetType().Name + ": " + x.Message; }
            r = "cloudedborn: spawngate check " + op + " " + r;
            DiagLine(r);
            return r;
        }

        // Every ObjectSpawner of the world, no InWorld filter: the interface query alone found none on the first run (hh "spawners tried 0",
        // spawngate-repro-sv-1207). Union of the class query, the interface query and every lot's own query; sSgEnum names the counts.
        static bool SgSeen(Dictionary<ObjectSpawner, bool> d, ObjectSpawner s) { if (d.ContainsKey(s)) return false; d[s] = true; return true; }
        static string sSgEnum = "";
        static List<ObjectSpawner> SgSpawners()
        {
            List<ObjectSpawner> l = new List<ObjectSpawner>();
            Dictionary<ObjectSpawner, bool> seen = new Dictionary<ObjectSpawner, bool>();
            int a = 0, b = 0, c = 0;
            try { foreach (ObjectSpawner s in Sims3.Gameplay.Queries.GetObjects<ObjectSpawner>()) if (s != null && !s.HasBeenDestroyed && SgSeen(seen, s)) { l.Add(s); a++; } } catch (Exception) { }
            try { foreach (ICauseEffectSpawner i in Sims3.Gameplay.Queries.GetObjects<ICauseEffectSpawner>()) { ObjectSpawner s = i as ObjectSpawner; if (s != null && !s.HasBeenDestroyed && SgSeen(seen, s)) { l.Add(s); b++; } } } catch (Exception) { }
            try { foreach (Lot lot in LotManager.AllLots) { if (lot == null) continue; foreach (ObjectSpawner s in lot.GetObjects<ObjectSpawner>()) if (s != null && !s.HasBeenDestroyed && SgSeen(seen, s)) { l.Add(s); c++; } } } catch (Exception) { }
            sSgEnum = " (found: class query " + a + ", interface query +" + b + ", lot queries +" + c + ")";
            return l;
        }

        static IDictionary SgSet(ObjectSpawner s)
        {
            if (sSgSet == null) sSgSet = typeof(ObjectSpawner).GetField("mObjectSet", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            return sSgSet == null ? null : sSgSet.GetValue(s) as IDictionary;
        }

        static int SgSetCount(ObjectSpawner s) { IDictionary d = SgSet(s); return d == null ? 0 : d.Count; }

        static ulong sSgKeepLot;
        static GameObject sSgKeepAsh;

        // null = the AshPile is on the lot and in its drop list, else why this lot is not used (nothing is left on it)
        static string SgSeedKeep(ulong id, Household hh)
        {
            string kinds;
            if (!sRcKeepWant.TryGetValue(id, out kinds) || kinds != "vehicle") return "not a vehicle keep lot";
            Lot lot = LotManager.GetLot(id);
            if (lot == null || !lot.IsResidentialLot || lot.Household == null) return "not an NPC home";
            if (RkHouseholdLot(lot, hh) || RkExemptSimOn(lot)) return "household, selected or unknown scope";
            if (CbIndex(id) >= 0 || RcIsOut(id)) return "clouded";
            List<ulong> ids = new List<ulong>();
            RcCensus(id, ids);
            string pre = RcPreDecide(lot, ids);
            if (pre != null) return pre;
            GameObject a = GlobalFunctions.CreateObjectOutOfWorld("AshPile") as GameObject;
            if (a == null) return "no AshPile";
            string why;
            try
            {
                if (GlobalFunctions.PlaceAtGoodLocation(a, new World.FindGoodLocationParams(lot.GetCenterPosition()), false)) a.AddToWorld();
                if (!a.InWorld || SgLotAt(a.Position) != id) why = "AshPile not placed on the lot";
                else
                {
                    Dictionary<ulong, bool> kept;
                    ids.Clear();
                    RcCensus(id, ids);
                    why = RkPlan(lot, ids, out kept, out kinds);
                    if (why == null && (!ids.Contains(a.ObjectId.Value) || kept.ContainsKey(a.ObjectId.Value))) why = "AshPile not in the drop list";
                }
            }
            catch (Exception x) { why = "threw " + x.GetType().Name; }
            if (why != null) { try { a.Destroy(); } catch (Exception) { } return why; }
            sSgKeepLot = id; sSgKeepAsh = a;
            return null;
        }

        static string SgCheck(string op)
        {
            if (!SgOn()) return "FAIL gate off";
            Household hh = Household.ActiveHousehold;
            if (hh == null) return "FAIL no active household (unknown scope)";
            int[] c = PatchCounters();
            switch (op)
            {
                case "seed":
                {
                    foreach (ObjectSpawner s in SgSpawners())
                    {
                        ulong id = SgLotAt(s.Position);
                        Lot lot = id == 0 ? null : LotManager.GetLot(id);
                        if (lot == null || !lot.IsCommunityLot || lot.Household != null || CbIndex(id) >= 0 || RcIsOut(id)) continue;
                        // the seed lot must stay out until recloud-in: a special-due lot (SV Central Park, festival) paged back in at once
                        // (spawngate-repro-sv-1207 rerun2: recloud-in asked 0)
                        if (CbSpecialMust(lot, id) != CloudedCore.kCloudable) continue;
                        int n = SgSetCount(s);
                        for (int i = 0; i < 6 && n == 0; i++) { try { s.ForceAnUnscheduledSpawnAttempt(); } catch (Exception) { } n = SgSetCount(s); }
                        if (n == 0) continue;
                        int once = 0;
                        GameObject a = null;
                        try { a = GlobalFunctions.CreateObjectOutOfWorld("AshPile") as GameObject; } catch (Exception) { }
                        if (a != null)
                        {
                            bool placed = false;
                            try { placed = GlobalFunctions.PlaceAtGoodLocation(a, new World.FindGoodLocationParams(s.Position), false); } catch (Exception) { }
                            if (placed) { try { a.AddToWorld(); } catch (Exception) { } }
                            if (a.InWorld && SgLotAt(a.Position) == id) once = 1; else { try { a.Destroy(); } catch (Exception) { } }
                        }
                        List<ulong> ids = new List<ulong>();
                        RcCensus(id, ids);
                        if (CloudedCore.RecloudDecide(RcFacts(lot, ids)) != CloudedCore.kCloudable || RcObjectsRefusal(lot, ids) != null)
                        {
                            if (a != null && !a.HasBeenDestroyed) { try { a.Destroy(); } catch (Exception) { } }
                            continue;   // the spawn stays (R2b lists it); the next lot
                        }
                        sSgChkLot = id; sSgChkPos = s.Position; sSgChkSpawns = n; sSgChkOnce = once;
                        return "ok lot=0x" + id.ToString("X16") + " spawns=" + n + " oneshot=" + once + " spawner=" + s.GetType().Name;
                    }
                    return "FAIL no community lot with a spawner that RecloudDecide accepts" + sSgEnum;
                }
                case "seed-keep":
                {
                    if (sCb2Pending) return "wait: the second pass has not run";
                    string last = "feed list empty";
                    // from the end of the feed: the longest time before its re-cloud begins; the running lot is off the list already
                    for (int i = sCb2Feed.Count - 1; i >= 0; i--)
                    {
                        ulong id = sCb2Feed[i];
                        string why = SgSeedKeep(id, hh);
                        if (why == null) return "ok lot=0x" + id.ToString("X16") + " oneshot=1 feed-left=" + sCb2Feed.Count + " ahead=" + i;
                        if (why != "not a vehicle keep lot") last = "lot=0x" + id.ToString("X16") + " " + why;
                    }
                    return "FAIL no fed vehicle keep lot to seed (last: " + last + ")";
                }
                case "verify-keep":
                {
                    int[] k;
                    if (sSgKeepLot == 0 || !sSgLast.TryGetValue(sSgKeepLot, out k)) return "FAIL no clear line for the keep seed lot damaged=" + (sRcDamaged ? 1 : 0);
                    bool ok = k[1] >= 1 && k[2] == k[0] + k[1] && !sRcDamaged;
                    return (ok ? "ok" : "FAIL") + " lot=0x" + sSgKeepLot.ToString("X16") + " cleared=" + k[0] + " oneshot=" + k[1] + " native-drop=" + k[2] + " damaged=" + (sRcDamaged ? 1 : 0);
                }
                case "in-keep":
                {
                    if (sSgKeepLot == 0) return "FAIL no keep seed lot";
                    return RcIsOut(sSgKeepLot) ? "ok " + RcHarness("recloud-in:0x" + sSgKeepLot.ToString("X16")) : "ok already in";
                }
                case "back-keep":
                {
                    if (sSgKeepLot == 0 || sSgKeepAsh == null) return "FAIL no keep seed lot";
                    if (RcIsOut(sSgKeepLot) || CbNotDone(sSgKeepLot)) return "wait: page-in not done";
                    bool gone = sSgKeepAsh.HasBeenDestroyed;
                    return (gone && !sRcDamaged ? "ok" : "FAIL") + " lot=0x" + sSgKeepLot.ToString("X16") + " litter-gone=" + (gone ? 1 : 0) + " damaged=" + (sRcDamaged ? 1 : 0);
                }
                case "verify-clear":
                {
                    int[] k;
                    if (sSgChkLot == 0 || !sSgLast.TryGetValue(sSgChkLot, out k)) return "FAIL no clear line for the seed lot";
                    bool ok = k[0] >= 1 && k[0] >= sSgChkSpawns && (sSgChkOnce == 0 || k[1] >= 1) && k[2] == k[0] + k[1];
                    return (ok ? "ok" : "FAIL") + " lot=0x" + sSgChkLot.ToString("X16") + " seeded=" + sSgChkSpawns + "+" + sSgChkOnce + " cleared=" + k[0] + " oneshot=" + k[1] + " native-drop=" + k[2] + " sum=" + (k[0] + k[1]);
                }
                case "block":
                {
                    ulong bl = sSgBlockLot != 0 ? sSgBlockLot : sSgChkLot;   // §114: the block lot (recloud-kind:spawnblock) when one was picked
                    if (bl == 0 || !HpClouded(bl)) return "FAIL block lot is not clouded" + (bl == 0 ? "" : " lot=0x" + bl.ToString("X16"));
                    Lot blot = LotManager.GetLot(bl);
                    Vector3 at0 = bl == sSgChkLot ? sSgChkPos : blot.GetCenterPosition();
                    int tried = 0;
                    foreach (ObjectSpawner s in SgSpawners())
                    {
                        ulong at = SgLotAt(s.Position);
                        Lot sl = at == 0 ? null : LotManager.GetLot(at);
                        if (at == bl || sl == null || sl.Household != null || HpClouded(at)) continue;   // another community lot's spawner only
                        if (++tried > 8) break;
                        int b0 = c[6021];
                        Vector3 orig = s.Position;
                        int w0 = (int)Sims3.Gameplay.Queries.CountObjects<GameObject>();   // §116: a blocked spawn leaves nothing in the world
                        try
                        {
                            s.SetPosition(at0);
                            for (int i = 0; i < 4 && c[6021] == b0; i++) { try { s.ForceAnUnscheduledSpawnAttempt(); } catch (Exception) { } }
                        }
                        finally { try { s.SetPosition(orig); } catch (Exception) { } }
                        if (c[6021] > b0)
                        {
                            sSgBlockWorldDelta = (int)Sims3.Gameplay.Queries.CountObjects<GameObject>() - w0;
                            return (sSgBlockWorldDelta == 0 ? "ok" : "FAIL") + " lot=0x" + bl.ToString("X16") + " blocked-delta=" + (c[6021] - b0) + " world-delta=" + sSgBlockWorldDelta + " spawner=" + s.GetType().Name;
                        }
                    }
                    return "FAIL no spawn was blocked, spawners tried " + tried + sSgEnum;
                }
                case "held":   // §116: after the block and 30 s at ultra the block lot is still clouded and never paged in
                {
                    ulong hb = sSgBlockLot != 0 ? sSgBlockLot : sSgChkLot;
                    if (hb == 0) return "FAIL no block lot";
                    bool cl = HpClouded(hb), paged = sSgPagedBlocked.ContainsKey(hb);
                    return (cl && !paged && sSgBlockWorldDelta == 0 ? "ok" : "FAIL") + " lot=0x" + hb.ToString("X16") + " clouded=" + (cl ? 1 : 0) + " paged-in=" + (paged ? 1 : 0) + " world-delta=" + sSgBlockWorldDelta;
                }
                case "verify-block":
                {
                    int[] k;
                    ulong vb = sSgBlockLot != 0 ? sSgBlockLot : sSgChkLot;
                    if (vb == 0 || !sSgPagedBlocked.TryGetValue(vb, out k)) return "FAIL no page-in line for the block lot";
                    return (k[0] >= 1 ? "ok" : "FAIL") + " lot=0x" + vb.ToString("X16") + " blocked=" + k[0] + " oneshot=" + k[1];
                }
                case "hh":
                {
                    Lot home = null;
                    foreach (Lot l in LotManager.AllLots) if (l != null && !l.IsWorldLot && l.Household == hh) { home = l; break; }
                    if (home == null) return "FAIL no household lot";
                    ulong hid = home.LotId;
                    List<ulong> ids = new List<ulong>();
                    RcCensus(hid, ids);
                    bool cloudable = CloudedCore.RecloudDecide(RcFacts(home, ids)) == CloudedCore.kCloudable;
                    int tried = 0;
                    foreach (ObjectSpawner s in SgSpawners())
                    {
                        if (SgLotAt(s.Position) == hid) continue;
                        if (++tried > 8) break;
                        List<object> before = new List<object>();
                        IDictionary d0 = SgSet(s);
                        if (d0 == null) continue;
                        foreach (object k in d0.Keys) before.Add(k);
                        int a0 = c[6020], b0 = c[6021];
                        Vector3 orig = s.Position;
                        try
                        {
                            s.SetPosition(home.Position);
                            for (int i = 0; i < 4 && SgSetCount(s) <= before.Count; i++) { try { s.ForceAnUnscheduledSpawnAttempt(); } catch (Exception) { } }
                        }
                        finally { try { s.SetPosition(orig); } catch (Exception) { } }
                        GameObject fresh = null;
                        foreach (object k in SgSet(s).Keys) { GameObject g = k as GameObject; if (g != null && !before.Contains(k) && !g.HasBeenDestroyed) fresh = g; }
                        if (fresh == null) continue;
                        bool inHome = SgLotAt(fresh.Position) == hid;
                        bool alive = !fresh.HasBeenDestroyed;
                        int da = c[6020] - a0, db = c[6021] - b0;
                        try { fresh.Destroy(); } catch (Exception) { }   // the test spawn goes again: EA's own removal, the household lot ends as it began
                        bool ok = inHome && alive && da == 0 && db == 0 && !cloudable && !HpClouded(hid) && CbIndex(hid) < 0;
                        return (ok ? "ok" : "FAIL") + " lot=0x" + hid.ToString("X16") + " spawned=1 in-household-lot=" + (inHome ? 1 : 0) + " alive=" + (alive ? 1 : 0) + " cleared-delta=" + da + " blocked-delta=" + db + " cloudable=" + (cloudable ? 1 : 0) + " clouded=" + (HpClouded(hid) ? 1 : 0);
                    }
                    return "FAIL no spawn placed on the household lot, spawners tried " + tried + sSgEnum;
                }
            }
            return "FAIL unknown op";
        }
    }
}
