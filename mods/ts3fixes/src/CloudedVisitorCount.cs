// docs/12387: counts the lots that stay loaded only because of strays, wild animals, service or role Sims. Test only, switch
// cloudedvisitorcount (off). Read-only: its own pass over every lot (the trigger's round stops at its first ready lot), the trigger's
// own facts (RtLotRefusal) with the holders left out; no NPC cancel, no trigger state written.
using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    public static partial class Fixes
    {
        const long kRvEveryUs = 60000000, kRvRetryUs = 5000000;

        sealed class RvRound
        {
            public RtRound P; public int[] S = new int[CloudedVisitorCountCore.kCols];
            public int Clouded, Cand, Unreadable; public long MaxUs;
        }
        static RvRound sRvRound;
        static long sRvNext;
        static int sRvDropped, sRvDeferred;   // rounds dropped half way / not started: the gate was shut (bias toward quiet times)
        static bool sRvQuiet;   // set while the counter runs: the shared checks it reuses note, count and log nothing
        static CloudedVisitorCountCore.Sum sRvSum = new CloudedVisitorCountCore.Sum();

        static void RvReset() { sRvRound = null; sRvNext = 0; sRvDropped = sRvDeferred = 0; sRvSum = new CloudedVisitorCountCore.Sum(); }

        static void RvStep()
        {
            if (!ShortcutOn("cloudedvisitorcount")) return;
            long t0 = CbNowUs(), walk = sRtWalkUs, scan = sRtScanUs;
            RvRound r = sRvRound;
            try { sRvQuiet = true; RvBody(t0); }
            catch (Exception x) { sRvRound = null; DiagLine("visitor-count: round threw " + x.GetType().Name); }
            finally
            {
                sRvQuiet = false;
                sRtWalkUs = walk; sRtScanUs = scan;   // the trigger's step-max line keeps only its own time
                RvRound timed = r ?? sRvRound;   // r is null on the setup step, which built the round
                if (timed != null) timed.MaxUs = Math.Max(timed.MaxUs, CbNowUs() - t0);
            }
        }

        // one phase or a slice of lots per sim step
        static void RvBody(long now)
        {
            RvRound r = sRvRound;
            if (r == null)
            {
                if (now < sRvNext) return;
                sRvNext = now + kRvRetryUs;
                Household hh = Household.ActiveHousehold;
                if (!RtGate(now, false) || hh == null) { sRvDeferred++; return; }
                List<Vector3> anchors = RtAnchors();
                if (anchors == null) return;
                sRvNext = now + kRvEveryUs;
                r = new RvRound(); r.P = new RtRound(); r.P.Anchors = anchors;
                r.P.Cam = CameraController.GetTarget(); r.P.Eye = CameraController.GetPosition();
                r.P.Lots = new List<Lot>(); foreach (Lot l in LotManager.AllLots) r.P.Lots.Add(l);
                RtWalks(r.P, hh);
                sRvRound = r;
                return;
            }
            RtRound p = r.P;
            if (!RtGate(now, false)) { sRvRound = null; sRvDropped++; sRvNext = now + kRvRetryUs; return; }   // the sample is dropped, not half counted
            long until = now + RecloudTriggerCore.kSliceUs;
            if (p.W < p.Walks.Count)
            {
                int st = p.Walks[p.W].Step(until);
                if (st < 0) return;
                if (st == 0) p.Complete = false;
                p.W++;
                return;
            }
            if (!p.Complete) { sRvRound = null; DiagLine("visitor-count: a household walk hit its cap, no sample"); return; }
            if (p.Sims == null)
            {
                p.Sims = Sims3.Gameplay.Queries.GetObjects<Sim>();
                RkScanBegin();
                try { p.Refs = CldSimRefs(p.Sims, out p.RefsKnown); } finally { sRkScan = null; }
                p.ScriptRefs = CldScriptRefs(out p.ScriptKnown);
                return;
            }
            if (p.Movers == null) { p.Movers = RtScan(p.Sims); return; }
            // shortcut: the slice bound applies between lots only; one visitor-held lot can overrun it (docs/12387), slice inside RvLot before this is ever armed
            p.Next = CloudedVisitorCountCore.Slice(p.Next, p.Lots.Count, CbNowUs, until, i =>
            {
                try { RvLot(r, p.Lots[i]); }
                catch (Exception) { r.Unreadable++; }
            });
            if (p.Next < p.Lots.Count) return;
            sRvRound = null;
            r.MaxUs = Math.Max(r.MaxUs, CbNowUs() - now);   // this last step, before it is printed
            string cols = sRvSum.Take(r.S);
            DiagLine("visitor-count: sample=" + sRvSum.Samples + " clouded=" + r.Clouded + " cand=" + r.Cand + cols + " unreadable=" + r.Unreadable + " max-us=" + r.MaxUs + " dropped=" + sRvDropped + " deferred=" + sRvDeferred);
        }

        static void RvLot(RvRound r, Lot lot)
        {
            RtRound p = r.P;
            if (lot == null || lot.IsWorldLot) return;
            ulong id = lot.LotId;
            if (CbIndex(id) >= 0 || RcIsOut(id)) { r.Clouded++; return; }
            if (PlHeld(id) || FarLotExempt(lot) || RtSeen(lot)) return;
            float dA = float.MaxValue;
            foreach (Vector3 a in p.Anchors) dA = Math.Min(dA, CldDist(a, lot));
            if (!RecloudTriggerCore.Far(dA, CldDist(p.Cam, lot), CldDist(p.Eye, lot), RtOutM(), RtCamM())) return;
            r.Cand++;
            float[] b = new float[4];
            float[] box = HpBox(lot, out b[0], out b[1], out b[2], out b[3]) ? b : null;
            List<Sim> holders = new List<Sim>();
            int mask = 0; bool hh = false, tied = false, onLot = false, crossOnly = true;
            RkScanBegin();
            try
            {
                // the holder tests of RtNpcHold, without its cancel bookkeeping and its far counter
                foreach (RtMover x in p.Movers.L)
                {
                    Sim s = x.S;
                    if (s.HasBeenDestroyed) continue;
                    if (CloudedRhCloudCore.StaysInside(RkHiddenOn(s, lot), false, RkStays(id, s))) continue;
                    string why = s.LotCurrent == lot ? "on" : RcSimUses(s, lot);
                    bool far = why == null && box != null && (x.Routing || x.V != null) && !RecloudTriggerCore.BlindHolds(x.At.x, x.At.z, box, x.Hh, kCldFarM);
                    if (why == null && !far && RtRouteTo(x, lot, CbNowUs() + RecloudTriggerCore.kSliceUs)) why = "route";
                    if (why == null && !(!far && (RtCrossOn() || x.Hh) && RtCrosses(x, box))) continue;
                    holders.Add(s);
                    if (why != null) crossOnly = false;
                    if (why == "on") onLot = true;
                    if (x.Hh || UdPlayer(s)) { hh = true; continue; }
                    SimDescription d = s.SimDescription;
                    if (RvTied(d)) tied = true;
                    mask |= 1 << CloudedVisitorCountCore.Class(d.IsDeer, d.IsRaccoon, d.IsUnicorn, WildHorses.IsWildHorse(d), d.IsStray, d.AssignedRole != null, d.IsServicePerson);
                }
            }
            finally { sRkScan = null; }
            int v = CloudedVisitorCountCore.Verdict(mask, hh, tied);
            if (v == CloudedVisitorCountCore.kNone) return;
            bool free = false, freeNoScript = false;
            if (v == CloudedVisitorCountCore.kVisitors)
            {
                p.Census = holders;
                p.NoScript = false; free = RtLotRefusal(p, id) == null;
                if (!free) { p.NoScript = true; freeNoScript = RtLotRefusal(p, id) == null; }
            }
            CloudedVisitorCountCore.Add(r.S, v, mask, free, freeNoScript, onLot, crossOnly);
        }

        // a relationship with any household member; Get with false creates none
        static bool RvTied(SimDescription d)
        {
            foreach (SimDescription m in Household.ActiveHousehold.AllSimDescriptions)
                if (m != null && Relationship.Get(d, m, false) != null) return true;
            return false;
        }
    }
}
