using System;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.TuningValues;
using Sims3.SimIFace;
using AutonomyT = Sims3.Gameplay.Autonomy.Autonomy;

namespace Ts3Fixes
{
    // docs/3207 lonerroom (tuning kLonerRoom, ON, EA intent). Autonomy.CalculateScoreForObjectInteraction's Loner crowd
    //   penalty counts the Sims on the target's lot that are in the LONER'S room (item.RoomId == mActor.RoomId), while the
    //   tuning's TunableComment for kLonerTraitAdvertisingMultiplierForSims says "for each Sim in the same room as the object
    //   being considered". Every object on a lot gets the same penalty, so a Loner is never steered away from a crowded room
    //   (and for a target on another lot, room ids of two lots are compared).
    //   Fix, targeted (EA's 200-line body is not rewritten): a post-swap rescales EA's score by the ratio of the Loner term
    //   with the object's-room count to the Loner term EA used. The Loner term is EA's (1 + outdoor trait term + own-bed bonus
    //   - min(n * per-Sim, max), floored at 0); every other factor of the score is EA's, multiplied in after it. Not exact in
    //   two rare cases: additive party/group/teen-BFF terms that EA adds after the Loner term, and the check-score part
    //   (ComputeCheckScore) that EA does not multiply; both are left as EA computed them. Runs on whatever thread scores
    //   (the AutShadow worker too); only reads EA already does here. Switch re-read every 256 calls. Counters [32872] scores
    //   corrected, [32873] would (switch off), [32874] Loner pairs seen, [32875] errors (EA's score kept).
    // Check: LonerRoomChecks.cs.
    public static partial class Fixes
    {
        const int kLrFixed = 32872, kLrWould1520 = 32873, kLrSeen = 32874, kLrErrors = 32875;
        static int sLrCalls;
        static bool sLrOn;

        static void ApplyLonerRoom()
        {
            if (!ShortcutOn("lonerroom")) return;
            Patch(typeof(AutonomyT), "CalculateScoreForObjectInteraction", new Type[] { typeof(InteractionObjectPair), typeof(ScoreDebugInfo).MakeByRefType() }, typeof(LrHook), "ScoreHook", "ScoreOrig");
        }

        // Pure: the factor that turns EA's score into the object's-room score. b = the Loner term before the crowd penalty.
        // 1 when nothing changes or EA's term is 0 (no ratio from zero).
        internal static float LrFactor(float b, int nEa, int nObj, float perSim, float max)
        {
            float pEa = Math.Min(nEa * perSim, max), pObj = Math.Min(nObj * perSim, max);
            if (pEa == pObj) return 1f;
            float lEa = Math.Max(0f, b - pEa), lObj = Math.Max(0f, b - pObj);
            return lEa <= 0f ? 1f : lObj / lEa;
        }

        // The correction for one scored pair; returns the score to use. Public for the check.
        public static float LrCorrect(AutonomyT a, InteractionObjectPair iop, float score)
        {
            if ((sLrCalls++ & 255) == 0) sLrOn = ShortcutOn("lonerroom");
            if (score == 0f || a == null || iop == null) return score;
            int[] c = PatchCounters();
            try
            {
                Sim actor = a.Actor;
                if (actor == null || actor.TraitManager == null || !actor.TraitManager.HasElement(TraitNames.Loner)) return score;
                IGameObject target = iop.Target;
                Lot lot = target == null ? null : target.LotCurrent;
                if (lot == null) return score; // EA: no count either way
                c[kLrSeen]++;
                int ar = actor.RoomId, tr = target.RoomId;
                if (ar == tr) return score;      // same count
                int nEa = 0, nObj = 0;
                foreach (Sim s in lot.GetAllActors())
                {
                    if (s == actor) continue;
                    int r = s.RoomId;
                    if (r == ar) nEa++;
                    if (r == tr) nObj++;
                }
                if (nEa == nObj) return score;
                float b = 1f;
                if (target.IsOutside)
                {
                    if (actor.TraitManager.HasElement(TraitNames.HatesOutdoors)) b -= TraitTuning.HatesOutdoorsTraitAdvertisingMultiplier;
                    else if (actor.TraitManager.HasElement(TraitNames.LovesTheOutdoors)) b += TraitTuning.LovesOutdoorsTraitAdvertisingMultiplier;
                }
                IGameObject bed = actor.Bed;
                if (bed != null && bed.LotCurrent == lot && bed.RoomId == tr) b += TraitTuning.LonerTraitAdvertisingMultiplier;
                float f = LrFactor(b, nEa, nObj, TraitTuning.LonerTraitAdvertisingMultiplierForSims, TraitTuning.LonerTraitAdvertisingMultiplierForSimsMax);
                if (f == 1f) return score;
                if (!sLrOn) { c[kLrWould1520]++; return score; }
                c[kLrFixed]++;
                return score * f;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kLrErrors]++; return score; }
        }

        public class LrHook
        {
            public float ScoreHook(InteractionObjectPair iop, out ScoreDebugInfo tradeoffScore)
            {
                float s = ScoreOrig(iop, out tradeoffScore);
                return LrCorrect((AutonomyT)(object)this, iop, s);
            }
            public float ScoreOrig(InteractionObjectPair iop, out ScoreDebugInfo tradeoffScore) { tradeoffScore = null; return 0f; } // receives Autonomy.CalculateScoreForObjectInteraction(iop, out)'s body
        }
    }
}
