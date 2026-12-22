using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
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
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int Stat(int what);  // 0 rows 1 skipped 2 outstanding 3 paged in 4 seeked 5 on 6 refused 7 mismatch
    }

    // recskip (docs/370 §57): harness half of the per-record skip. reflect_call Ts3Fixes.Fixes.CloudedRecSkip with
    // "pick" (game 1, after the measuring load: 3 community lots, one with a rabbit hole; every other record object, never a
    // rabbit hole, Sim, object in use, or anything on a household / active lot), "census" (each picked lot: live record objects
    // vs vanilla minus the records not live now), "pagein" (page every picked lot's records back in, then census), "pageout"
    // (one object destroyed and paged back in, census after each), "status". Needs kCloudedRecordSkip and native RecordSkip.
    public static partial class Fixes
    {
        static bool RsOn() { try { return Instantiator.kCloudedRecordSkip && CbLive() && RecSkipNative.Stat(5) == 1; } catch (Exception) { return false; } }

        static bool RsLotOk(Lot l)
        {
            if (l == null || l.IsWorldLot || !l.IsCommunityLot || l.Household != null) return false;   // household / unknown scope: untouched
            return l != LotManager.ActiveLot;
        }

        static bool RsObjOk(GameObject o)
        {
            return o != null && !(o is Sim) && !(o is RabbitHole) && !o.InUse && o.Parent == null;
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
                int want = RecSkipNative.Pick(6, Lo(lot), Hi(lot), 0, 0);
                if (want < 0) continue;
                uint wantX = (uint)RecSkipNative.Pick(7, Lo(lot), Hi(lot), 0, 0), xor;
                int now = RsCensus(l, out xor);
                bool eq = now == want && xor == wantX;
                lots++;
                if (eq) equal++;
                DiagLine("recskip: census lot=0x" + lot.ToString("X16") + " objects=" + now + " expect=" + want + (eq ? " equal" : " differs"));
            }
            string r = "recskip: census lots=" + lots + " equal=" + equal + " differs=" + (lots - equal);
            DiagLine(r);
            return r;
        }

        static string RsPick()
        {
            RecSkipNative.Pick(0, 0, 0, 0, 0);
            int picked = 0, skips = 0;
            bool rabbit = false;
            foreach (Lot l in LotManager.AllLots)
            {
                if (picked >= 3) break;
                if (!RsLotOk(l)) continue;
                ulong lot = l.LotId;
                bool hasRh = l.GetObjects<RabbitHole>().Length > 0;
                if (!rabbit && !hasRh && picked == 2) continue;   // the third pick waits for a rabbit-hole lot
                List<GameObject> cand = new List<GameObject>();
                foreach (GameObject o in l.GetObjects<GameObject>())
                    if (RsObjOk(o) && RecSkipNative.Pick(3, Lo(lot), Hi(lot), Lo(o.ObjectId.Value), Hi(o.ObjectId.Value)) == 1) cand.Add(o);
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
                DiagLine("recskip: pick lot=0x" + lot.ToString("X16") + " objects=" + count + " skip=" + k + (hasRh ? " rabbithole" : ""));
            }
            int rows = RecSkipNative.Pick(2, 0, 0, 0, 0);
            string r = "recskip: pick lots=" + picked + " skips=" + skips + " rabbithole=" + rabbit + " written=" + rows;
            DiagLine(r);
            return r;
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
            DiagLine("recskip: pagein lots=" + lots + " created=" + created + " fail=" + fail);
            return RsCensusAll();
        }

        static string RsPageOutOne()
        {
            foreach (Lot l in LotManager.AllLots)
            {
                if (!RsLotOk(l) || RecSkipNative.Pick(6, Lo(l.LotId), Hi(l.LotId), 0, 0) < 0) continue;
                ulong lot = l.LotId;
                foreach (GameObject o in l.GetObjects<GameObject>())
                {
                    if (!RsObjOk(o)) continue;
                    ulong id = o.ObjectId.Value;
                    if (RecSkipNative.Pick(3, Lo(lot), Hi(lot), Lo(id), Hi(id)) != 1) continue;
                    string name = o.GetType().Name;
                    o.Destroy();
                    int rc = RecSkipNative.Out(Lo(lot), Hi(lot), Lo(id), Hi(id));
                    DiagLine("recskip: pageout lot=0x" + lot.ToString("X16") + " obj=0x" + id.ToString("X16") + " class " + name + " rc=" + rc);
                    RsCensusAll();
                    return RsPageInAll();
                }
            }
            DiagLine("recskip: pageout none");
            return "recskip: pageout none";
        }

        public static string CloudedRecSkip(string op)
        {
            if (!RsOn()) { DiagLine("recskip: REFUSED off"); return "recskip: REFUSED off"; }
            try
            {
                if (op == "pick") return RsPick();
                if (op == "census") return RsCensusAll();
                if (op == "pagein") return RsPageInAll();
                if (op == "pageout") return RsPageOutOne();
            }
            catch (Exception e) { DiagLine("recskip: " + op + " threw " + e.GetType().Name + ": " + e.Message); return "recskip: threw"; }
            string s = "recskip: status rows " + RecSkipNative.Stat(0) + " skipped " + RecSkipNative.Stat(1) + " outstanding " + RecSkipNative.Stat(2)
                + " pagedin " + RecSkipNative.Stat(3) + " seeked " + RecSkipNative.Stat(4) + " refused " + RecSkipNative.Stat(6) + " mismatch " + RecSkipNative.Stat(7);
            DiagLine(s);
            return s;
        }
    }
}
