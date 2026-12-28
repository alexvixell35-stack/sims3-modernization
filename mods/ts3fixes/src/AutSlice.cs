using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Autonomy;
using Sims3.SimIFace;
using AutonomyT = Sims3.Gameplay.Autonomy.Autonomy;

namespace Ts3Fixes
{
    // docs/2973: a Sim's action search on its lot can pause.
    // EA's search has two halves. The town half (ScoreInteractionsForMetaAutonomy) pauses after 1 ms of work (YieldIfPossible). The lot half
    // (ScoreInteractionsForLocalAutonomy) never pauses, and it is the longer one. The pause here sits between two pairs of
    // Autonomy.ScoreInteractions(map) and follows the rules of EA's YieldIfPossible: search type Autonomy only, in a task that may sleep.
    //   - Same pairs, same scores. EA looks at the head of the queue again before it adds the pick, so an order the player gives in the pause wins,
    //     as with a pause in the town half.
    //   - The commodity keys are copied first: a motive update in the pause would break EA's foreach. Pair lists are read live.
    //   - Interrupted, or the Sim is gone: EA's lot half has no way to stop, so AslStop unwinds it to our hook on ScoreInteractionsOnObjects
    //     (AutLocalHook), which returns EA's own result value.
    // autsliceown (kAutSliceOwn): a search on the Sim's own task (nextplan runs one there) pauses after kAslSliceUs; it holds up only that Sim. NPC
    // searches share kAslTickUs per tick and wait at most kAslMaxWait ticks more for it, household Sims never.
    // autqlong (kAutQLong): with autqpace, a search of the town's queue pauses after kAslLongUs of its own. A shorter limit would hold up the queue.
    public static partial class Fixes
    {
        const uint kAslSliceUs = 6000, kAslTickUs = 12000, kAslLongUs = 15000;
        const int kAslMaxWait = 4;
        static readonly int kSlAutSliceOwn = SwSlot("autsliceown"), kSlAutQLong = SwSlot("autqlong");

        class AslStop : Exception { public int Result; public AslStop(int r) { Result = r; } }

        static FieldInfo sAslInterrupted;
        static StopWatch sAslWatch;
        static object sAslOwner;             // the search whose slice runs
        static uint sAslStart, sAslLast;     // us: its first and latest check
        static long sAslTick;
        static uint sAslUsed;                // us of search work closed in this tick
        static int sAslPauses, sAslStopped;

        public class AutSliceHook
        {
            public void ScoreHook(CommodityInteractionMap map)
            {
                AutonomyT a = (AutonomyT)(object)this;
                if (map == null || a.CurrentSearchType != AutonomySearchType.Autonomy) { ScoreOrig(map); return; }
                bool own = a.Actor != null && Simulator.CurrentTask == a.Actor.ObjectId;
                if (!(own ? SwOn(kSlAutSliceOwn) : sAqpSearch && sAqpOn && SwOn(kSlAutQLong)) || !AslReady()) { ScoreOrig(map); return; }
                AslScore(a, map, own);
            }
            public void ScoreOrig(CommodityInteractionMap map) { } // receives Autonomy.ScoreInteractions(CommodityInteractionMap)'s original header
        }

        static bool AslReady()
        {
            if (sAslWatch != null) return sAslInterrupted != null;
            sAslWatch = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            if (sAslWatch == null) return false;
            sAslWatch.Start();
            sAslInterrupted = typeof(AutonomyT).GetField("mAutonomySearchWasInterrupted", kInstAll);
            if (sAslInterrupted == null) AppliedLog().Add("autsliceown: Autonomy.mAutonomySearchWasInterrupted not found, searches stay whole");
            return sAslInterrupted != null;
        }

        // EA's ScoreInteractions(map), same order
        static void AslScore(AutonomyT a, CommodityInteractionMap map, bool own)
        {
            InteractionScorer s = a.InteractionScorer;
            List<int> keys = new List<int>();
            foreach (KeyValuePair<int, float> kv in s.UseValues)
                if (kv.Value > 0f && map.InteractionsForCommodity((CommodityKind)kv.Key) != null) keys.Add(kv.Key);
            object[] desires = s.mDesires.ToArray();
            for (int i = 0; i < keys.Count; i++) AslPairs(a, map, (CommodityKind)keys[i], own);
            for (int i = 0; i < desires.Length; i++)
            {
                Desire d = (Desire)desires[i];
                if (s.GetDesireValue(d) < d.MaxY || (d.Commodity == CommodityKind.Energy && a.ConsiderSleepingEvenWhenNotSleepy())) AslPairs(a, map, d.Commodity, own);
            }
        }

        // EA's ScoreInteractionsForCommodity: a pair that throws leaves the map
        static void AslPairs(AutonomyT a, CommodityInteractionMap map, CommodityKind c, bool own)
        {
            List<InteractionObjectPair> list = map.InteractionsForCommodity(c);
            if (list == null) return;
            int n = 0;
            while (n < list.Count)
            {
                InteractionObjectPair iop = list[n];
                try { a.CalculateScoreAndAddToCandidates(iop); n++; }
                catch (ResetException) { throw; }
                catch (Exception) { map.RemoveInteractionForObject(iop); }
                AslCheck(a, own);
            }
        }

        static void AslCheck(AutonomyT a, bool own)
        {
            uint now = sAslWatch.GetElapsedTime();
            long tick = Simulator.TicksElapsed();
            if (tick != sAslTick) { sAslTick = tick; sAslUsed = 0; sAslOwner = null; }
            if ((object)a != sAslOwner)
            {
                if (sAslOwner != null) sAslUsed += unchecked(sAslLast - sAslStart);
                sAslOwner = a; sAslStart = now;
            }
            sAslLast = now;
            uint ran = unchecked(now - sAslStart);
            if (own ? ran < kAslSliceUs && sAslUsed + ran < kAslTickUs : ran < kAslLongUs) return;
            bool npc = own && !IsPlayerSim(a.Actor);
            if (own && !npc && ran < kAslSliceUs) return;
            sAslUsed += ran; sAslOwner = null;
            sAslPauses++;
            for (int waited = 0; ; waited++)
            {
                int r = AslYield(a, own);
                if (r != 0) { sAslStopped++; throw new AslStop(r); }
                if (!npc || waited >= kAslMaxWait || Simulator.TicksElapsed() != sAslTick || sAslUsed < kAslTickUs) return;
            }
        }

        // EA's YieldIfPossible (private; written out, since a sleep must not cross a reflection call). 0 go on, 1 interrupted, 2 destroyed
        static int AslYield(AutonomyT a, bool own)
        {
            if (!own) AqpPause();
            if (Simulator.CheckYieldingContext(false)) Simulator.Sleep(0u);
            if (!own) AqpResume();
            if ((bool)sAslInterrupted.GetValue(a)) { sAslInterrupted.SetValue(a, false); return 1; }
            return a.Actor == null || a.Actor.HasBeenDestroyed ? 2 : 0;
        }
    }
}
