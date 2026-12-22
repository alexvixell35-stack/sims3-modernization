using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;

namespace Ts3Fixes
{
    // decorroomsize harness check (docs/2111). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        static bool DrsNear(float a, float b) { return a - b < 0.01f && b - a < 0.01f; }

        static float DrsProbe(float tileArea, bool viaGame, bool ea)
        {
            List<float> one = new List<float>();
            one.Add(100f);
            float pos = 0f, neg = 0f;
            if (viaGame) { SimUpdate.CalculateContributingObjectScore(one, ref pos, ref neg, tileArea, false); return pos; }
            float pct; int count;
            if (!DrsWeights(tileArea, EnvironmentScore.TilePartsOfSmallRoom, EnvironmentScore.TilePartsOfLargeRoom, EnvironmentScore.ContributionPercentageSmallRoom,
                EnvironmentScore.ContributionPercentageLargeRoom, EnvironmentScore.NumberOfObjectsSmallRoom, EnvironmentScore.NumberOfObjectsLargeRoom, ea, out pct, out count)) return -1f;
            return Sims3.SimIFace.MathUtils.Clamp(DrsSum(one, 0f, pct, count, EnvironmentScore.MinimumContributionPercentage), 0f, 100f);
        }

        // DecorRoomSizeCheck force: calls EA's SimUpdate.CalculateContributingObjectScore (our hook when installed) for one
        //   object of score 100 in a 36-tile and a 196-tile inside room, and compares the answers with EA's Min/Max form and
        //   with the small -> large form computed from the live tunables. BROKEN = EA's form, FIXED = the tuning's form.
        //   run     the pure rules with the shipped values (5, 15, 1, 0.6, 5, 15).
        //   result  one line "decorroomsize result (switch on|off): would 28421=, fixed 28420=, errors 28422=" (also to ts3native.log)
        public static object DecorRoomSizeCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("decorroomsize");
            if (what == "result")
            {
                string line = "decorroomsize result (switch " + (on ? "on" : "off") + "): would 28421=" + c[kDrsWould] + ", fixed 28420=" + c[kDrsFixed]
                    + ", errors 28422=" + c[kDrsErrors];
                DiagLine(line);
                return line;
            }
            if (what == "force")
            {
                float g36 = DrsProbe(36f, true, false), ea36 = DrsProbe(36f, false, true), fx36 = DrsProbe(36f, false, false);
                float g196 = DrsProbe(196f, true, false), ea196 = DrsProbe(196f, false, true), fx196 = DrsProbe(196f, false, false);
                string verdict = DrsNear(ea36, fx36) && DrsNear(ea196, fx196) ? "NOCASE" : DrsNear(g36, fx36) && DrsNear(g196, fx196) ? "FIXED" : DrsNear(g36, ea36) && DrsNear(g196, ea196) ? "BROKEN" : "UNEXPECTED";
                return "decorroomsize force (switch " + (on ? "on" : "off") + "): best object 100, 36-tile room scores " + g36 + " (EA's body " + ea36 + ", EA's tuning " + fx36
                    + "), 196-tile room scores " + g196 + " (EA's body " + ea196 + ", EA's tuning " + fx196 + "); verdict: " + verdict;
            }
            if (what != "run") return "decorroomsize <run|force|result>";
            float p; int n;
            bool rows = !DrsWeights(25f, 5f, 15f, 1f, 0.6f, 5, 15, false, out p, out n) && !DrsWeights(225f, 5f, 15f, 1f, 0.6f, 5, 15, false, out p, out n)
                && DrsWeights(36f, 5f, 15f, 1f, 0.6f, 5, 15, false, out p, out n) && p > 0.959f && p < 0.961f && n == 6
                && DrsWeights(36f, 5f, 15f, 1f, 0.6f, 5, 15, true, out p, out n) && p > 0.639f && p < 0.641f && n == 6
                && DrsWeights(196f, 5f, 15f, 1f, 0.6f, 5, 15, false, out p, out n) && p > 0.639f && p < 0.641f && n == 14
                && DrsWeights(100f, 5f, 15f, 0.6f, 1f, 5, 15, false, out p, out n) && p > 0.799f && p < 0.801f;
            List<float> two = new List<float>();
            two.Add(10f); two.Add(100f);
            float sum = DrsSum(two, 0f, 1f, 2, 0.2f);   // 100 * 1 + 10 * 0.5
            rows = rows && sum > 104.99f && sum < 105.01f;
            return "decorroomsize check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED")
                + "; would 28421=" + c[kDrsWould] + ", fixed 28420=" + c[kDrsFixed] + ", errors 28422=" + c[kDrsErrors];
        }
    }
}
