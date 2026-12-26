using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/3206 desireslope (tuning kDesireSlope, ON, performance beyond EA). InteractionScorer.HowMuchCommodityChangeIsDesired
    //   runs for every output of every scored pair: a desire-map lookup, Commodities.GetValue and the desire curve's
    //   GetDYFromDX(value, 100 - value), a walk over the curve points. That slope depends only on the commodity (and the
    //   actor's current value), not on the pair. The swap keeps the slope per (scorer, commodity) for the current sim tick
    //   (sim thread only; other threads, such as the AutShadow worker, take the chain) and returns EA's slope * change * 0.005. The one special case,
    //   slope 0 for Energy (EA's kDesireToGoToSleepWhenSleepy branch, which AutonomyFix's AfxDesireHook adjusts), goes down
    //   the chain (DesireOrig: AfxDesireHook when installed, then EA's body), so both swaps keep working in either order.
    //   Switch re-read every 256 calls. Counters [32864] memo answers, [32865] slopes computed, [32866] chained
    //   (Energy at slope 0), [32867] would (switch off), [32868] errors (the chain runs instead).
    // Check: DesireSlopeChecks.cs.
    public static partial class Fixes
    {
        const int kDslMemo = 32864, kDslComputed = 32865, kDslChained = 32866, kDslWould = 32867, kDslErrors = 32868;
        static FieldInfo sDsMap, sDsActor;
        // sim thread only (the game's Mono has no thread statics): other threads (the AutShadow worker) take the chain
        static InteractionScorer tDsScorer;
        static long tDsTick;
        static readonly Dictionary<int, float> tDsSlope = new Dictionary<int, float>(); // NaN = no desire for this commodity (EA returns 0)
        static int tDsCalls;
        static bool tDsOn;

        static void ApplyDesireSlope()
        {
            if (!ShortcutOn("desireslope")) return;
            sDsMap = typeof(InteractionScorer).GetField("mCommodityDesireMap", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            sDsActor = typeof(InteractionScorer).GetField("mActor", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (sDsMap == null || sDsActor == null) { AppliedLog().Add("DesireSlope: InteractionScorer fields missing, desireslope not patched"); return; }
            Patch(typeof(InteractionScorer), "HowMuchCommodityChangeIsDesired", new Type[] { typeof(CommodityKind), typeof(float) }, typeof(DsHook), "DesireHook", "DesireOrig");
        }

        // EA's slope for commodity c of the scorer's actor; NaN when the scorer has no desire for c.
        internal static float DsSlope(InteractionScorer s, CommodityKind c)
        {
            Dictionary<int, Desire> map = (Dictionary<int, Desire>)sDsMap.GetValue(s);
            Desire d;
            if (map == null || !map.TryGetValue((int)c, out d)) return float.NaN;
            Sim actor = (Sim)sDsActor.GetValue(s);
            float num = Commodities.GetValue(actor, c);
            float dx = 100f - num;
            if (c == CommodityKind.Temperature)
            {
                if (num > 0f) { dx = num; num = 0f; }
                else dx = 0f - num;
            }
            return d.GetDYFromDX(num, dx);
        }

        public class DsHook
        {
            public float DesireHook(CommodityKind c, float change)
            {
                if (!OnSimThread()) return DesireOrig(c, change);
                if ((tDsCalls++ & 255) == 0) tDsOn = ShortcutOn("desireslope");
                int[] k = PatchCounters();
                if (!tDsOn) { k[kDslWould]++; return DesireOrig(c, change); }
                InteractionScorer s = (InteractionScorer)(object)this;
                float slope;
                try
                {
                    long tick = SimClock.CurrentTicks;
                    if (!ReferenceEquals(tDsScorer, s) || tDsTick != tick) { tDsSlope.Clear(); tDsScorer = s; tDsTick = tick; }
                    if (tDsSlope.TryGetValue((int)c, out slope)) k[kDslMemo]++;
                    else { slope = DsSlope(s, c); tDsSlope[(int)c] = slope; k[kDslComputed]++; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { k[kDslErrors]++; return DesireOrig(c, change); }
                if (float.IsNaN(slope)) return 0f;
                if (slope == 0f && c == CommodityKind.Energy) { k[kDslChained]++; return DesireOrig(c, change); }
                return slope * change * 0.005f;
            }
            public float DesireOrig(CommodityKind c, float change) { return 0f; } // receives the previous HowMuchCommodityChangeIsDesired (AfxDesireHook or EA's body)
        }
    }
}
