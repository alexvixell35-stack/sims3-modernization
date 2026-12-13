using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // docs/384 page-in request seam (owned by stage P4 until P1/P3 publish theirs). Interface the ring codes against:
    //   PsRequest(lot, reason, etaS): ask for a page-in; an earlier ETA moves the lot up. Returns false when the lot is not clouded.
    //   PsCancel(lot): drop a request that has not started (a started page-in always finishes).
    //   PsStep(tickMs): CbStep's per-frame call; true = a page-in started this frame.
    // Fallback until P1/P3 lands: requests wait in an ETA-ordered list and start through today's one-call CbPageIn(lot, "preload"),
    // one per frame within their own slack bank (CloudedCore.SlackStep, as the fill). shortcut: one-call page-in (P1/P3's sliced
    // request replaces these three bodies at merge; the callers stay).
    public static partial class Fixes
    {
        sealed class PsReq { public ulong Id; public string Reason; public double EtaS; }
        static readonly List<PsReq> sPsQueue = new List<PsReq>();
        static double sPsBank;
        static long sPsLastUs;   // CloudedCore.SlackGo floor clock

        static bool PsRequest(ulong id, string reason, double etaS)
        {
            if (CbIndex(id) < 0) return false;
            PsReq q = sPsQueue.Find(x => x.Id == id);
            if (q == null) { q = new PsReq(); q.Id = id; sPsQueue.Add(q); q.EtaS = etaS; }
            q.Reason = reason; q.EtaS = Math.Min(q.EtaS, etaS);
            return true;
        }

        static void PsCancel(ulong id) { sPsQueue.RemoveAll(x => x.Id == id); }

        static void PsReset() { sPsQueue.Clear(); sPsBank = 0; sPsLastUs = 0; }

        static bool PsStep(double tickMs)
        {
            sPsQueue.RemoveAll(x => CbIndex(x.Id) < 0);   // in by another path (must-load, fill, save)
            if (sPsQueue.Count == 0) return false;
            // docs/384 §13.2: this one-call fallback cannot hide a lot, so in a pause it starts nothing (requests wait); P1's sliced queue
            // (SpiRequest) loads in a player pause and keeps the lot hidden until unpause
            if (!SpiOn() && (sSpiFlight != 0 || sSpiQueue.Count != 0)) return false;   // docs/370 §154: a floor lot slicing, one lot at a time
            if (Sims3.Gameplay.Gameflow.CurrentGameSpeed == Sims3.SimIFace.Gameflow.GameSpeed.Pause) return false;
            PsReq best = null;
            foreach (PsReq q in sPsQueue) if (!CbBackedOff(q.Id) && (best == null || q.EtaS < best.EtaS)) best = q;
            if (best == null) return false;
            bool floor; long now = CbNowUs();
            if (!CloudedCore.SlackGo(ref sPsBank, ref sPsLastUs, tickMs, CloudedCore.EstimateMs((int)CloudedIc.Expect(Lo(best.Id), Hi(best.Id), 0)), now, SlackFloorLive(), out floor)) return false;
            CxStart("preload", floor);
            sPsQueue.Remove(best);
            if (floor) { SlackFloorNote("preload", now); SpiFloorStart(best.Id, best.Reason, "preload", tickMs, 0); return true; }   // docs/370 §154: sliced
            long t0 = CbNowUs();
            CbPageIn(best.Id, best.Reason);
            sPsBank -= (CbNowUs() - t0) / 1000.0;
            return true;
        }
    }
}
