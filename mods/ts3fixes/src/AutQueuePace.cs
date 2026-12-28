using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Autonomy;
using Sims3.SimIFace;
using AutonomyT = Sims3.Gameplay.Autonomy.Autonomy;

namespace Ts3Fixes
{
    // autqpace (docs/2973, tuning kAutQPace, on): the town's search queue gets a share of time per pass, not one step per pass.
    // EA runs every idle Sim's action search in one task (AutonomyManager.Simulate), one after the other. The task ends its pass after 1 ms of town
    // scoring (YieldIfPossible) and after every search, however short it was, and all other Sims wait through each pass.
    // Here, still one search at a time and in EA's order (or autqueuehh's):
    //   - EA's pause is left out while this pass has used less than kAutQPaceUs and other Sims wait.
    //   - A search that ends with time left is followed by the next Sim's in the same pass.
    // With nobody waiting both rules are EA's. Chaining stops after a chained search that paused: EA clears the first Sim's InAutonomyManagerQueue only
    // when TryFindBestAction returns, and until then that Sim cannot join the queue again.
    // Many more searches run, so it goes with nopickwait (docs/2972), which keeps a Sim that found nothing from asking again at once.
    public static partial class Fixes
    {
        delegate LinkedList<AutonomyT> AqpNextFn();
        static readonly int kSlAutQPace = SwSlot("autqpace");
        static FieldInfo sAqpInstance, sAqpFHigh, sAqpFLow;
        static object sAqpMgr;
        static AqpNextFn sAqpNext;                     // GetNextAutonomyQueue of sAqpMgr
        static LinkedList<AutonomyT> sAqpHigh, sAqpLow;
        static bool sAqpSearch, sAqpInner, sAqpOn;     // the manager runs a search (also while it sleeps); the chain below runs it; the switch, read at every resume
        static long sAqpTick = -1;
        static uint sAqpStart;                         // us: start of this pass's search work
        static int sAqpPauses, sAqpChained;

        static void ApplyAutQueuePace()
        {
            sAqpInstance = typeof(AutonomyManager).GetField("sInstance", BindingFlags.Static | BindingFlags.NonPublic);
            sAqpFHigh = typeof(AutonomyManager).GetField("mAutonomyQueueHighLOD", kInstAll);
            sAqpFLow = typeof(AutonomyManager).GetField("mAutonomyQueueLowLOD", kInstAll);
            Patch(typeof(AutonomyT), "ScoreInteractions", new Type[] { typeof(CommodityInteractionMap) }, typeof(AutSliceHook), "ScoreHook", "ScoreOrig");  // AutSlice.cs
            if (sAqpInstance == null || sAqpFHigh == null || sAqpFLow == null || !AslReady()) { AppliedLog().Add("autqpace: AutonomyManager fields not found, EA's pace stays"); return; }
            if (!Patch(typeof(AutonomyT), "TryFindBestAction", Type.EmptyTypes, typeof(AqpSearchHook), "TryHook", "TryOrig")) return;
            Patch(typeof(AutonomyT), "YieldIfPossible", Type.EmptyTypes, typeof(AqpYieldHook), "YieldHook", "YieldOrig");
        }

        public class AqpSearchHook
        {
            public void TryHook()
            {
                if (sAqpInner || !AqpInManager()) { TryOrig(); return; }  // chained below, or run by another task (nextplan)
                AqpResume();
                sAqpSearch = true;
                try { TryOrig(); AqpChain(); }
                finally { sAqpSearch = false; }
            }
            public void TryOrig() { }  // receives Autonomy.TryFindBestAction's original header
        }

        public class AqpYieldHook
        {
            public int YieldHook()
            {
                AutonomyT a = (AutonomyT)(object)this;
                if (!sAqpSearch || a.CurrentSearchType != AutonomySearchType.Autonomy || !AqpInManager()) return YieldOrig();
                if (AqpHasShare()) return 0;
                AqpPause();
                int r = YieldOrig();
                AqpResume();
                return r;
            }
            public int YieldOrig() { return 0; }  // receives Autonomy.YieldIfPossible's original header
        }

        static bool AqpInManager()
        {
            AutonomyManager m = AqpManager();
            return m != null && Simulator.CurrentTask == m.ObjectId;
        }

        static AutonomyManager AqpManager()
        {
            AutonomyManager m = sAqpInstance.GetValue(null) as AutonomyManager;
            if ((object)m == sAqpMgr) return m;
            sAqpMgr = m; sAqpNext = null; sAqpHigh = sAqpLow = null; sAqpSearch = sAqpInner = false;
            if (m == null) return null;
            sAqpHigh = sAqpFHigh.GetValue(m) as LinkedList<AutonomyT>;
            sAqpLow = sAqpFLow.GetValue(m) as LinkedList<AutonomyT>;
            MethodInfo next = typeof(AutonomyManager).GetMethod("GetNextAutonomyQueue", kInstAll);
            if (next != null && sAqpHigh != null && sAqpLow != null) sAqpNext = (AqpNextFn)Bind(typeof(AqpNextFn), m, next);
            return m;
        }

        static int AqpWaiting() { return sAqpHigh == null || sAqpLow == null ? 0 : sAqpHigh.Count + sAqpLow.Count; }

        // the manager's task runs again: a new pass. Also after a pause in AutSlice.cs.
        static void AqpResume()
        {
            sAqpOn = SwOn(kSlAutQPace);
            sAqpTick = Simulator.TicksElapsed();
            sAqpStart = sAslWatch.GetElapsedTime();
        }

        static void AqpPause() { sAqpPauses++; }

        static bool AqpHasShare()
        {
            if (!sAqpOn || AqpWaiting() == 0) return false;
            if (Simulator.TicksElapsed() != sAqpTick) { AqpResume(); return true; }  // a sleep of another kind (AutLive's worker wait)
            return unchecked(sAslWatch.GetElapsedTime() - sAqpStart) < (uint)Math.Max(1000, Instantiator.kAutQPaceUs);
        }

        // EA's loop body (AutonomyManager.Simulate) for the Sims that still fit in this pass
        static void AqpChain()
        {
            if (sAqpNext == null) return;
            int pauses = sAqpPauses;
            while (pauses == sAqpPauses && AqpHasShare())
            {
                LinkedList<AutonomyT> q = sAqpNext();
                if (q == null) return;
                AutonomyT v = q.First.Value;
                q.RemoveFirst();
                if (v.Actor.HasBeenDestroyed) continue;
                sAqpInner = true;
                try { v.TryFindBestAction(); }
                finally { sAqpInner = false; v.InAutonomyManagerQueue = false; }
                sAqpChained++;
            }
        }
    }
}
