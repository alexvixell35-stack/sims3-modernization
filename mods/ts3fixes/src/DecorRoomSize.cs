using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // decorroomsize (tuning kDecorRoomSize, ON by default, restores EA intent; docs/2111). Room decor: the weight of a
    // room's best decorative object follows EA's tuning from the small-room value to the large-room value.
    //
    // [verified, decompiled SimUpdate.CalculateContributingObjectScore + shipped EnvironmentScore tuning] The best object in
    // a room counts with a "contribution percentage" that depends on the room's size: kContributionPercentageSmallRoom (1,
    // "best object in the smallest room") at sqrt(area) <= kTilePartsOfSmallRoom (5), kContributionPercentageLargeRoom (0.6,
    // "best object in the largest room") at sqrt(area) >= kTilePartsOfLargeRoom (15). Between the two EA interpolates with
    // Min(small, large) + t * (Max - Min), t = 0 at the small room. That is only right when the small-room value is the
    // lower one. It is for the object count (5 -> 15) but not for the percentage (1 -> 0.6): the percentage runs from 0.6
    // just above the small room UP to 1 just below the large room, the reverse of both end points, with a jump at each end
    // (25 tiles: 1 -> 0.6; 225 tiles: 1 -> 0.6). A 6x6 room weights its best object 0.64 instead of 0.96, a 14x14 room
    // 0.96 instead of 0.64.
    // Fix: for inside rooms between the two sizes the hook interpolates from the small-room value to the large-room value
    // (percentage and count), then adds up the objects with EA's own formula. Outside, small and large rooms run EA's body.
    // EA's tunables are read at use; no value changes. All Sims (the Decoration score is a mood input, not a teleport, a
    // fake or a save change). The same static also serves InteriorDesigner's room scoring and the autonomy offload worker
    // (docs/208); the hook has no state beyond its counters. The hook goes in only when the switch is on at load.
    //
    // Counters: [28420] room scores computed with EA's intended weights, [28421] would (a between-size room seen with the
    // runtime switch off: EA's result kept), [28422] errors. Check: DecorRoomSizeChecks.cs.
    public static partial class Fixes
    {
        const int kDrsFixed = 28420, kDrsWould = 28421, kDrsErrors = 28422;

        static void ApplyDecorRoomSize()
        {
            if (!ShortcutOn("decorroomsize")) return;
            Patch(typeof(SimUpdate), "CalculateContributingObjectScore", null, typeof(DrsHook), "ScoreHook", "ScoreOrig");
        }

        // Pure: the weights for an inside room of this area. ea = EA's Min/Max form, else small -> large. False when the
        // room is not between the two sizes (EA's end branches apply).
        internal static bool DrsWeights(float tileArea, float smallSide, float largeSide, float pctSmall, float pctLarge, int nSmall, int nLarge, bool ea, out float pct, out int count)
        {
            pct = 0f; count = 0;
            float side = (float)Math.Sqrt(tileArea);
            if (side <= smallSide || side >= largeSide) return false;
            float t = (side - smallSide) / (largeSide - smallSide);
            float p0 = ea ? Math.Min(pctSmall, pctLarge) : pctSmall, p1 = ea ? Math.Max(pctSmall, pctLarge) : pctLarge;
            int n0 = ea ? Math.Min(nSmall, nLarge) : nSmall, n1 = ea ? Math.Max(nSmall, nLarge) : nLarge;
            pct = p0 + t * (p1 - p0);
            count = (int)Math.Round((float)n0 + t * (float)(n1 - n0));
            return true;
        }

        // Pure: EA's sum. Scores sorted best first; object i counts with Max(pct - pct * i / count, minPct); a zero weight ends it.
        internal static float DrsSum(List<float> scores, float start, float pct, int count, float minPct)
        {
            scores.Sort();
            scores.Reverse();
            uint i = 0u;
            float sum = start;
            foreach (float s in scores)
            {
                float w = Math.Max((0f - pct) * (float)i / (float)count + pct, minPct);
                if (w == 0f) break;
                sum += s * w;
                i++;
            }
            return sum;
        }

        // The weights EA's tuning asks for, when they differ from what EA's body computes for this room.
        static bool DrsDiffers(float tileArea, out float pct, out int count)
        {
            float eaPct; int eaCount;
            float s = EnvironmentScore.TilePartsOfSmallRoom, l = EnvironmentScore.TilePartsOfLargeRoom;
            float ps = EnvironmentScore.ContributionPercentageSmallRoom, pl = EnvironmentScore.ContributionPercentageLargeRoom;
            int ns = EnvironmentScore.NumberOfObjectsSmallRoom, nl = EnvironmentScore.NumberOfObjectsLargeRoom;
            if (!DrsWeights(tileArea, s, l, ps, pl, ns, nl, false, out pct, out count)) return false;
            DrsWeights(tileArea, s, l, ps, pl, ns, nl, true, out eaPct, out eaCount);
            return pct != eaPct || count != eaCount;
        }

        public class DrsHook
        {
            public static void ScoreHook(List<float> positiveEnvironmentList, ref float positiveEnvironment, ref float negativeEnvironment, float tileArea, bool isOutside)
            {
                float pct = 0f; int count = 0;
                bool differs = false;
                int[] c = PatchCounters();
                try { differs = !isOutside && positiveEnvironmentList != null && DrsDiffers(tileArea, out pct, out count); }
                catch (Exception) { c[kDrsErrors]++; differs = false; }
                if (differs && !ShortcutOn("decorroomsize")) { c[kDrsWould]++; differs = false; }
                if (!differs) { ScoreOrig(positiveEnvironmentList, ref positiveEnvironment, ref negativeEnvironment, tileArea, isOutside); return; }
                positiveEnvironment = MathUtils.Clamp(DrsSum(positiveEnvironmentList, positiveEnvironment, pct, count, EnvironmentScore.MinimumContributionPercentage), 0f, 100f);
                negativeEnvironment = MathUtils.Clamp(negativeEnvironment, -100f, 0f);
                c[kDrsFixed]++;
            }
            public static void ScoreOrig(List<float> positiveEnvironmentList, ref float positiveEnvironment, ref float negativeEnvironment, float tileArea, bool isOutside) { } // receives the original body
        }
    }
}
