using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // homecountmemo (tuning kHomeCountMemo, ON by default, performance; docs/4304; docs/59 §3.7 A5, docs/04a #10).
    //
    // [verified, decompiled] Autonomy.ScoreInteractionsForMetaAutonomy calls Sim.CalculateNumSimsAtHomeOrGoingHome at the start
    // of every meta search: a loop over every Sim in the world (Sim.VisibleActors = LotManager.Actors) that counts the ones at
    // home (LotCurrent == LotHome, an IC per Sim) or running GoHome, into the static sNumSimsAtHomeOrGoingHome. Its only reader
    // is GoHome's and GoToVirtualHomeMeta's meta score (GetCachedNumSimsAtHomeOrGoingHome), which feeds the
    // GoHomeToFillQuota curve: a town-wide head count that moves slowly.
    // docs/97 §1 measured that "once per tick" saves about nothing (the manager runs one search per tick), so the memo here
    // keeps the count for one sim-minute instead: the first search in a sim-minute counts, later searches in the same
    // sim-minute reuse that count, as long as the actor list is the same list with the same length. Difference from EA: the
    // count can be up to one sim-minute old (a Sim that walked in its door in that minute is counted at the next minute). The
    // curve's input is a whole-town count compared with a desired count; one minute of staleness does not change which
    // way it pushes. Applies to all Sims (a cached answer, not a teleport, fake or save change; CLAUDE.md, docs/1024).
    //
    // Counters: [39440] counts reused (on), [39441] would (counts the memo would have reused, switch off), [39442] errors (EA's
    // count ran). Check: HomeCountMemoChecks.cs.
    public static partial class Fixes
    {
        const int kHcmHits = 39440, kHcmWould = 39441, kHcmErrors = 39442;
        const long kHcmTicksPerMinute = 38;  // SimClock: 37.5 simulator ticks per sim-minute; a bucket of 38 ticks is "one sim-minute"
        static long sHcmBucket = long.MinValue;
        static object sHcmList;
        static int sHcmCount = -1;

        static void ApplyHomeCountMemo()
        {
            if (!ShortcutOn("homecountmemo")) return;
            Patch(typeof(Sim), "CalculateNumSimsAtHomeOrGoingHome", Type.EmptyTypes, typeof(HcmHook), "CountHook", "CountOrig");
        }

        // Pure (also used by the check): can the last count be reused?
        internal static bool HcmReuse(long lastBucket, long bucket, bool sameList, int lastCount, int count)
        {
            return lastBucket == bucket && sameList && lastCount == count && count >= 0;
        }

        internal static long HcmBucket(long ticks) { return ticks / kHcmTicksPerMinute; }

        public class HcmHook
        {
            public static void CountHook()
            {
                int[] c = PatchCounters();
                bool reuse = false;
                long bucket = long.MinValue;
                IList<Sim> actors = null;
                try
                {
                    actors = Sim.VisibleActors;
                    bucket = HcmBucket(SimClock.CurrentTicks);
                    reuse = actors != null && HcmReuse(sHcmBucket, bucket, ReferenceEquals(actors, sHcmList), sHcmCount, actors.Count);
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kHcmErrors]++; reuse = false; actors = null; }
                if (reuse)
                {
                    if (ShortcutOn("homecountmemo")) { c[kHcmHits]++; return; }  // the static still holds this minute's count
                    c[kHcmWould]++;
                }
                CountOrig();
                if (actors != null) { sHcmBucket = bucket; sHcmList = actors; sHcmCount = actors.Count; }
            }
            public static void CountOrig() { } // the original
        }
    }
}
