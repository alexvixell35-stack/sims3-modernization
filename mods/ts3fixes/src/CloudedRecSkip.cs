using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.Objects.RabbitHoles;

namespace Ts3Fixes
{
    // Internal calls of ts3native clouded-recskip.inl ([Clouded] RecordSkip, docs/370 §57). Registered with CloudedNative, so
    // call none of them before CbLive().
    public static class RecSkipNative
    {
        // op 0 reset pick, 1 add (lot, obj), 2 write the pick file (rows), 3 row exists (lot, obj), 4 rows of lot,
        // 5 census row (lot, count, xor32), 6 expected count now (-1 none), 7 expected xor32 now
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int Pick(int op, uint lotLo, uint lotHi, uint a, uint b);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int PageIn(uint lotLo, uint lotHi);              // every record of the lot not live now; created count or < 0
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int Out(uint lotLo, uint lotHi, uint oLo, uint oHi);  // after a managed destroy: page it back in later
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int Stat(int what);  // 0 rows 1 skipped 2 outstanding 3 paged in 4 seeked 5 on 6 refused 7 mismatch 10 skipped record bytes
    }

    // recskip (docs/370 §57): harness half of the per-record skip. reflect_call Ts3Fixes.Fixes.CloudedRecSkip with
    // "pick" (game 1, after the measuring load: 3 community lots, one with a rabbit hole; every other record object, never a
    // rabbit hole, Sim, object in use, or anything on a household / active lot), "census" (each picked lot: live record objects
    // vs vanilla minus the records not live now), "pagein" (page every picked lot's records back in), "pageout"
    // (one object destroyed, census; a later "pagein" brings it back), "status"; census after a page-in is a later call (objects join a tick later).
    // Never picks a record with slotted children. Needs kCloudedRecordSkip and native RecordSkip.
    public static partial class Fixes
    {
        static bool RsNative() { try { return CbLive() && RecSkipNative.Stat(5) == 1; } catch (Exception) { return false; } }   // the save check: a pick list skips whatever the XML says
        static bool RsOn() { try { return Instantiator.kCloudedRecordSkip && RsNative() && CloudedIc.Version() >= 20; } catch (Exception) { return false; } }   // picks only with a native that guards its save (20)

        static bool RsLotOk(Lot l)
        {
            if (l == null || l.IsWorldLot || !l.IsCommunityLot || l.Household != null) return false;   // household / unknown scope: untouched
            return l != LotManager.ActiveLot;
        }

        static bool sRsOld;   // "pickold": the proof arm picks parents and slotted children again (the pre-1220 picker) and still declares the list closed

        static bool RsObjOk(GameObject o, Dictionary<ulong, bool> parents)
        {
            if (sRsOld) return o != null && !(o is Sim) && !(o is RabbitHole) && !o.InUse;
            return o != null && !(o is Sim) && !(o is RabbitHole) && !o.InUse && o.Parent == null && !RsHasKids(o, parents);
        }

        // before the write (CloudedSaveBarrier write delegate): reconcile, page in and judge natively; every short lot goes to the save guard
        // (refused once for a game save, then written after a copy; a travel save only logs)
        static readonly List<ulong> sRsShortIds = new List<ulong>();   // shortcut: kept over a world quit (a stale id has no asked entry, so it only matters while one lot is asked)
        static void RsSaveCheck()
        {
            try
            {
                if (!RsNative()) return;
                int n = RecSkipNative.Pick(12, 0, 0, 0, 0);
                if (n < -1) throw new InvalidOperationException("native rc=" + n);   // -1 = no world file: nothing was skipped
                for (int i = 0; i < n; i++)
                {
                    ulong id = ((ulong)(uint)RecSkipNative.Pick(14, 0, 0, (uint)i, 0) << 32) | (uint)RecSkipNative.Pick(13, 0, 0, (uint)i, 0);
                    RsShort(id, "record skip: records of the lot are missing, see recskip: save-short");
                }
                // an older native still loads a pick list and does not guard its save: erase it (takes effect at the next load)
                if (CloudedIc.Version() < 20) { RecSkipNative.Pick(0, 0, 0, 0, 0); RecSkipNative.Pick(2, 0, 0, 0, 0); }
            }
            catch (Exception x)
            {
                ShortcutLog("recskip: save check threw " + x.GetType().Name + ": " + x.Message);
                RsShort(ulong.MaxValue, "record skip: the save check threw " + x.GetType().Name + ", its lots are unknown");   // no lot's id; 0 is SgOutRefuse's "not known"
            }
            // one refusal for all short lots together: a lot found short after the player was asked is already asked
            CloudedSaveGuardCore.AskedTogether(sRsShortIds, sSgNoScriptAsked);
        }
        static void RsShort(ulong id, string why)
        {
            SgNoScript(id, why);
            if (!sRsShortIds.Contains(id)) sRsShortIds.Add(id);
        }

        // ids of every lot object that is some object's Parent (slotted or attached without a containment slot)
        static Dictionary<ulong, bool> RsParents(GameObject[] objs)
        {
            Dictionary<ulong, bool> r = new Dictionary<ulong, bool>();   // no HashSet in the game's mscorlib profile
            foreach (GameObject o in objs)
                try { if (o != null && o.Parent != null) r[o.Parent.ObjectId.Value] = true; } catch (Exception) { }
            return r;
        }

        // A record with slotted children (candles on a bistro table, fruit on an auto-plant) is never skipped: the children's
        // records are created at load without their parent and dropped, and no page-in brings them back (recskip census 1220).
        static bool RsHasKids(GameObject o, Dictionary<ulong, bool> parents)
        {
            try
            {
                if (parents.ContainsKey(o.ObjectId.Value)) return true;
                List<GameObject> kids = o.GetContainedObjectList<GameObject>(o.GetContainmentSlots());
                return kids != null && kids.Count > 0;
            }
            catch (Exception) { return true; }   // unknown: keep it
        }

        // live record objects of the lot: count and the u32 fold of their ids
        static int RsCensus(Lot l, out uint xor)
        {
            xor = 0;
            int n = 0;
            ulong lot = l.LotId;
            foreach (GameObject o in l.GetObjects<GameObject>())
            {
                if (o == null || o.HasBeenDestroyed) continue;
                ulong id = o.ObjectId.Value;
                if (RecSkipNative.Pick(3, Lo(lot), Hi(lot), Lo(id), Hi(id)) != 1) continue;
                n++;
                xor ^= Lo(id) ^ Hi(id);
            }
            return n;
        }

        static string RsCensusAll()
        {
            int lots = 0, equal = 0;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null) continue;
                ulong lot = l.LotId;
                if (RecSkipNative.Pick(6, Lo(lot), Hi(lot), 0, 0) >= 0) RecSkipNative.Pick(10, Lo(lot), Hi(lot), 0, 0);   // reconcile, once per lot, at the first settled census
                int want = RecSkipNative.Pick(6, Lo(lot), Hi(lot), 0, 0);
                if (want < 0) continue;
                uint wantX = (uint)RecSkipNative.Pick(7, Lo(lot), Hi(lot), 0, 0), xor;
                int now = RsCensus(l, out xor);
                bool eq = now == want && xor == wantX;
                lots++;
                if (eq) equal++;
                DiagLine("recskip: census lot=0x" + lot.ToString("X16") + " objects=" + now + " expect=" + want + (eq ? " equal" : " differs"));
                if (!eq) RsCensusExtra(l);
            }
            string r = "recskip: census lots=" + lots + " equal=" + equal + " differs=" + (lots - equal);
            DiagLine(r);
            return r;
        }

        // random spawns (fruit, shrooms, ...) per picked lot, as the born mark line counts them: the harness
        // subtracts them from both saves so a picked-lot compare across two games judges fixed objects only
        static string RsRandomAll()
        {
            int lots = 0;
            string pairs = "";
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null) continue;
                ulong lot = l.LotId;
                if (RecSkipNative.Pick(6, Lo(lot), Hi(lot), 0, 0) < 0) continue;
                int n = 0, rand = 0;
                foreach (GameObject o in l.GetObjects<GameObject>())
                {
                    if (o == null || o.HasBeenDestroyed) continue;
                    n++;
                    if (CbRandomObj(o)) rand++;
                }
                lots++;
                DiagLine("recskip: random lot=0x" + lot.ToString("X16") + " objects=" + (n - rand) + " random=" + rand);
                pairs += (pairs.Length > 0 ? "," : "") + "0x" + lot.ToString("X16") + ":" + rand;
            }
            string r = "recskip: random lots=" + lots + " " + pairs;
            DiagLine(r);
            return r;
        }

        // differs: name the lot objects that are not records (a paged-in record under a new id shows up here)
        static void RsCensusExtra(Lot l)
        {
            ulong lot = l.LotId;
            int n = 0;
            foreach (GameObject o in l.GetObjects<GameObject>())
            {
                if (o == null || o.HasBeenDestroyed || n >= 8) continue;
                ulong id = o.ObjectId.Value;
                if (RecSkipNative.Pick(3, Lo(lot), Hi(lot), Lo(id), Hi(id)) == 1) continue;
                n++;
                DiagLine("recskip: census non-record lot=0x" + lot.ToString("X16") + " obj=0x" + id.ToString("X16") + " class " + o.GetType().Name);
            }
        }

        static string RsPick()
        {
            RecSkipNative.Pick(0, 0, 0, 0, 0);
            RecSkipNative.Pick(8, 0, 0, 0, 0);   // records dead in this vanilla load (nothing is skipped yet): never resurrected
            RecSkipNative.Pick(9, 0, 0, 0, 0);
            RecSkipNative.Pick(11, 0, 0, 20, 0);   // the picker declares the list closed, with the IC version it was built for
            int picked = 0, skips = 0;
            bool rabbit = false;
            string ids = "";   // the harness compares only these lots in the save (repro keep "picked", lot-check only=)
            foreach (Lot l in LotManager.AllLots)
            {
                if (picked >= 3) break;
                if (!RsLotOk(l)) continue;
                ulong lot = l.LotId;
                bool hasRh = l.GetObjects<RabbitHole>().Length > 0;
                if (!rabbit && !hasRh && picked == 2) continue;   // the third pick waits for a rabbit-hole lot
                List<GameObject> cand = new List<GameObject>();
                GameObject[] objs = l.GetObjects<GameObject>();
                Dictionary<ulong, bool> parents = RsParents(objs);
                foreach (GameObject o in objs)
                    if (RsObjOk(o, parents) && RecSkipNative.Pick(3, Lo(lot), Hi(lot), Lo(o.ObjectId.Value), Hi(o.ObjectId.Value)) == 1) cand.Add(o);
                if (cand.Count < 4) continue;
                uint xor;
                int count = RsCensus(l, out xor);
                RecSkipNative.Pick(5, Lo(lot), Hi(lot), (uint)count, xor);
                int k = 0;
                for (int i = 0; i < cand.Count && k < 20; i += 2, k++)
                    RecSkipNative.Pick(1, Lo(lot), Hi(lot), Lo(cand[i].ObjectId.Value), Hi(cand[i].ObjectId.Value));
                skips += k;
                picked++;
                rabbit |= hasRh;
                ids += (ids.Length > 0 ? "," : "") + "0x" + lot.ToString("X16");
                DiagLine("recskip: pick lot=0x" + lot.ToString("X16") + " objects=" + count + " skip=" + k + (hasRh ? " rabbithole" : ""));
            }
            int rows = RecSkipNative.Pick(2, 0, 0, 0, 0);
            string r = "recskip: pick lots=" + picked + " skips=" + skips + " rabbithole=" + rabbit + " written=" + rows + " ids=" + ids;
            DiagLine(r);
            return r;
        }

        // player path (docs/handoff/recskip-player-path-1224.md), once a second from CbStep, live and unpaused only:
        // after a measuring load writes the list (same ops and rules as "pick"), after a skip load pages one lot back in
        static int sRsEp = -1;
        static long sRsNext;
        static string sRsLine;
        static void RsTick(long now)
        {
            if (now < sRsNext) return;
            sRsNext = now + 1000000;
            if (!RsOn() || !GameStates.IsLiveState || GameStates.IsCasState || GameStates.IsBuildBuyLikeState || GameStates.IsEditTownState || GameStates.IsTravelling
                || Sims3.Gameplay.Gameflow.CurrentGameSpeed == Sims3.SimIFace.Gameflow.GameSpeed.Pause) return;
            RsReportGates();
            RsRefreshPaged();   // ahead of the next page-in: the last one's objects have joined
            if (sRsGates && sRsEp != sCbEpoch) { sRsEp = sCbEpoch; RsWritePlayer(); }
            Lot a = LotManager.ActiveLot;
            ulong id = a != null ? a.LotId : 0;
            int left = RecSkipNative.Pick(16, Lo(id), Hi(id), 0, 0);
            int skipped = RecSkipNative.Stat(1), paged = RecSkipNative.Stat(3), rejected = RecSkipNative.Stat(6) + RecSkipNative.Stat(7);
            PatchCounters()[9708] = skipped; PatchCounters()[9709] = paged; PatchCounters()[9710] = rejected;
            string s = "recskip: player skipped=" + skipped + " pagedin=" + paged + " rejected=" + rejected + " left=" + left + " bytes=" + RecSkipNative.Stat(10);
            if (s != sRsLine) { sRsLine = s; ShortcutLog(s); DiagLine(s); }
        }

        static bool RsHasPlayerSim(Lot l)
        {
            try
            {
                foreach (Sim s in l.GetSims()) if (IsPlayerSim(s)) return true;
                return false;
            }
            catch (Exception) { return true; }   // unknown scope counts as household
        }

        static void RsWritePlayer()
        {
            if (RecSkipNative.Pick(15, 0, 0, 0, 0) != 0) return;   // not a measuring load
            int lots = 0, rows = 0;
            foreach (Lot l in LotManager.AllLots)
            {
                if (!RsLotOk(l)) continue;
                ulong lot = l.LotId;
                GameObject[] objs = l.GetObjects<GameObject>();
                Dictionary<ulong, bool> parents = RsParents(objs);
                int before = rows;
                foreach (GameObject o in objs)
                    if (RsObjOk(o, parents) && !CbRandomObj(o) && RecSkipNative.Pick(3, Lo(lot), Hi(lot), Lo(o.ObjectId.Value), Hi(o.ObjectId.Value)) == 1
                        && RecSkipNative.Pick(1, Lo(lot), Hi(lot), Lo(o.ObjectId.Value), Hi(o.ObjectId.Value)) == 1) rows++;
                if (rows > before) lots++;
            }
            DiagLine("recskip: player list lots=" + lots + " records=" + rows + " written=" + RecSkipNative.Pick(2, 0, 0, 0, 0));
        }

        static string RsPageInAll()
        {
            int lots = 0, created = 0, fail = 0;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || RecSkipNative.Pick(6, Lo(l.LotId), Hi(l.LotId), 0, 0) < 0) continue;
                int rc = RecSkipNative.PageIn(Lo(l.LotId), Hi(l.LotId));
                lots++;
                if (rc < 0) fail++; else created += rc;
                DiagLine("recskip: pagein lot=0x" + l.LotId.ToString("X16") + " rc=" + rc);
            }
            string r = "recskip: pagein lots=" + lots + " created=" + created + " fail=" + fail;
            DiagLine(r);
            return r;   // no census here: the created objects join the lot's object list a tick later (the repro censuses after a wait)
        }

        static string RsPageOutOne()
        {
            foreach (Lot l in LotManager.AllLots)
            {
                if (!RsLotOk(l) || RecSkipNative.Pick(6, Lo(l.LotId), Hi(l.LotId), 0, 0) < 0) continue;
                ulong lot = l.LotId;
                GameObject[] objs = l.GetObjects<GameObject>();
                Dictionary<ulong, bool> parents = RsParents(objs);
                foreach (GameObject o in objs)
                {
                    if (!RsObjOk(o, parents)) continue;
                    ulong id = o.ObjectId.Value;
                    if (RecSkipNative.Pick(3, Lo(lot), Hi(lot), Lo(id), Hi(id)) != 1) continue;
                    string name = o.GetType().Name;
                    o.Destroy();
                    int rc = RecSkipNative.Out(Lo(lot), Hi(lot), Lo(id), Hi(id));
                    string r = "recskip: pageout lot=0x" + lot.ToString("X16") + " obj=0x" + id.ToString("X16") + " class " + name + " rc=" + rc;
                    DiagLine(r);
                    RsCensusAll();
                    return r;   // page-in is a later "pagein" call: paged in the same tick as the destroy, the census missed it (fix2 r1)
                }
            }
            DiagLine("recskip: pageout none");
            return "recskip: pageout none";
        }

        // test only (queue arm "play delete"): a play-style delete of one live record object on a picked lot, after the reconcile; never recorded out
        // (a household or active lot, a Sim, a rabbit hole and an object in use are refused: RsLotOk / RsObjOk)
        static string RsPlayDelete()
        {
            foreach (Lot l in LotManager.AllLots)
            {
                if (!RsLotOk(l) || RecSkipNative.Pick(6, Lo(l.LotId), Hi(l.LotId), 0, 0) < 0) continue;
                ulong lot = l.LotId;
                GameObject[] objs = l.GetObjects<GameObject>();
                Dictionary<ulong, bool> parents = RsParents(objs);
                foreach (GameObject o in objs)
                {
                    if (!RsObjOk(o, parents)) continue;
                    ulong id = o.ObjectId.Value;
                    if (RecSkipNative.Pick(3, Lo(lot), Hi(lot), Lo(id), Hi(id)) != 1) continue;
                    string name = o.GetType().Name;
                    o.Destroy();
                    string r = "recskip: playdelete lot=0x" + lot.ToString("X16") + " obj=0x" + id.ToString("X16") + " class " + name;
                    DiagLine(r);
                    return r;
                }
            }
            DiagLine("recskip: playdelete none");
            return "recskip: playdelete none";
        }

        public static string CloudedRecSkip(string op)
        {
            if (!RsOn()) { DiagLine("recskip: REFUSED off"); return "recskip: REFUSED off"; }
            try
            {
                if (op == "pick" || op == "pickold") { sRsOld = op == "pickold"; try { return RsPick(); } finally { sRsOld = false; } }
                if (op == "census") return RsCensusAll();
                if (op == "random") return RsRandomAll();
                if (op == "pagein") return RsPageInAll();
                if (op == "pageout") return RsPageOutOne();
                if (op == "playdelete") return RsPlayDelete();
                if (op == "gatebuy" || op == "gatebulldoze") return RsGateTest(op == "gatebulldoze");
            }
            catch (Exception e) { DiagLine("recskip: " + op + " threw " + e.GetType().Name + ": " + e.Message); return "recskip: threw"; }
            string s = "recskip: status rows " + RecSkipNative.Stat(0) + " skipped " + RecSkipNative.Stat(1) + " outstanding " + RecSkipNative.Stat(2)
                + " pagedin " + RecSkipNative.Stat(3) + " seeked " + RecSkipNative.Stat(4) + " refused " + RecSkipNative.Stat(6) + " mismatch " + RecSkipNative.Stat(7) + " orphans " + RecSkipNative.Stat(8) + " save_short " + RecSkipNative.Stat(9);
            DiagLine(s);
            return s;
        }
    }
}
