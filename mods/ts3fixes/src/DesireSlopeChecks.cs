using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // desireslope harness check (docs/3206), on the sim thread.
    //   force   the active Sim's InteractionScorer: HowMuchCommodityChangeIsDesired for Hunger, Energy, Bladder, Hygiene, Fun
    //           and Social with change 10, 500 rounds in one tick, timed; every answer compared with EA's formula over EA's own
    //           desire map (DsSlope * change * 0.005, or the swap chain's answer for Energy at slope 0). Line "desireslope check
    //           (switch off|on): calls 3000, same answer <bool>, us <t>; memo +a, computed +b, chained +c, would +w, errors +e;
    //           verdict: BROKEN|FIXED|UNEXPECTED". BROKEN = EA's body ran for each call (would +3000); FIXED = memo answers.
    //   result  one line "desireslope result (switch on|off): memo 32864=, computed 32865=, chained 32866=, would 32867=, errors 32868="
    public static partial class Fixes
    {
        public static object DesireSlopeCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("desireslope");
            string sw = "(switch " + (on ? "on" : "off") + ")";
            string counts = "memo 32864=" + c[kDslMemo] + ", computed 32865=" + c[kDslComputed] + ", chained 32866=" + c[kDslChained] + ", would 32867=" + c[kDslWould] + ", errors 32868=" + c[kDslErrors];
            string line;
            if (what == "result") { line = "desireslope result " + sw + ": " + counts; DiagLine(line); return line; }
            if (what != "force") return "desireslope <force|result>";
            if (sDsMap == null) return "desireslope check: not installed (switch off at load)";
            Sim s = Sim.ActiveActor;
            FieldInfo fs = s == null ? null : typeof(Sims3.Gameplay.Autonomy.Autonomy).GetField("mInteractionScorer", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            InteractionScorer sc = fs == null ? null : fs.GetValue(s.Autonomy) as InteractionScorer;
            if (sc == null) return "desireslope check: no active Sim scorer";
            tDsCalls = 0; // re-read the switch at the first call
            CommodityKind[] ks = { CommodityKind.Hunger, CommodityKind.Energy, CommodityKind.Bladder, CommodityKind.Hygiene, CommodityKind.Fun, CommodityKind.Social };
            float[] want = new float[ks.Length];
            for (int i = 0; i < ks.Length; i++)
            {
                float sl = DsSlope(sc, ks[i]);
                want[i] = float.IsNaN(sl) ? 0f : sl == 0f && ks[i] == CommodityKind.Energy ? float.NaN : sl * 10f * 0.005f; // NaN: the chain decides
            }
            int m0 = c[kDslMemo], k0 = c[kDslComputed], h0 = c[kDslChained], w0 = c[kDslWould], e0 = c[kDslErrors];
            bool same = true;
            StopWatch t = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            t.Restart();
            for (int r = 0; r < 500; r++)
                for (int i = 0; i < ks.Length; i++)
                {
                    float got = sc.HowMuchCommodityChangeIsDesired(ks[i], 10f);
                    if (!float.IsNaN(want[i])) same &= Math.Abs(got - want[i]) <= 1e-6f * Math.Max(1f, Math.Abs(want[i]));
                }
            t.Stop();
            int m = c[kDslMemo] - m0, k = c[kDslComputed] - k0, h = c[kDslChained] - h0, w = c[kDslWould] - w0, e = c[kDslErrors] - e0;
            string v = e > 0 || !same ? "UNEXPECTED" : !on && w == 3000 ? "BROKEN" : on && w == 0 && m > 0 && m + k == 3000 ? "FIXED" : "UNEXPECTED";
            line = "desireslope check " + sw + ": calls 3000, same answer " + same + ", us " + t.GetElapsedTimeFloat().ToString("F0") + "; memo +" + m + ", computed +" + k + ", chained +" + h + ", would +" + w + ", errors +" + e + "; verdict: " + v;
            DiagLine(line);
            return line;
        }
    }
}
