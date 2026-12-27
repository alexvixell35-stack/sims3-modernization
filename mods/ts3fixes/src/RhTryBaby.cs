using System;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // rhtrybaby (tuning kRhTryBaby, ON by default, restores EA intent; docs/5001). Rabbit-hole Try for Baby rolls twice and
    // skips every ShouldImpregnate gate.
    //
    // [verified, decompiled RabbitHole.VisitRabbitHoleBase<T>.InRabbitHole and WooHooInRabbitHoleWithBase<T>.Run] The start
    // interaction sets IsGettingItOn, WooHooer, WooHooee and RomanticType on BOTH Sims' visit instances. After the visit loop
    // (DoLoop, then EndCommodityUpdates) each instance runs "RomanticType == TryForBaby && RandomChance(VisitTryForBabySuccessRate)
    // -> Pregnancy.Start(WooHooer, WooHooee)", outside the "Actor == WooHooer" block: two rolls (50% tuned gives about 75%),
    // and Pregnancy.Start directly, so none of ShouldImpregnate's gates (due to age up, vampire bite, transformed, EP11 bot,
    // university world) or bonuses (fertility, full moon, Magic in the Air, Wished for Large Family) apply.
    // EA intent: ResortTower's WooHooInResortTower, the same kind of rabbit-hole WooHoo, rolls once on the master through
    // ShouldImpregnate(Actor, mWooHooee, kTryForBabySuccessRate); every object Try for Baby uses ShouldImpregnate.
    // Fix (no generic method is swapped): InteractionInstance.EndCommodityUpdates is the last call EA makes on the visit
    // instance before its roll. After it, a visit instance getting it on as TryForBaby gets RomanticType WooHoo, so EA's own
    // roll on the next line skips it (WooHoo and TryForBaby take the same first-WooHoo and WooHoo-bit paths above it; nothing
    // else reads the field). The WooHooer's instance then rolls once, EA's way: ShouldImpregnate(WooHooer, WooHooee,
    // VisitTryForBabySuccessRate) && Pregnancy.Start. Same tuning value. The partner's instance never rolls.
    // Counters: [43610] a visit instance whose unguarded roll was replaced (on), [43611] would (the partner instance's second
    // roll, runtime switch off), [43612] errors, [43613] conceived through ShouldImpregnate, [43614] refused by ShouldImpregnate.
    // Check: RhTryBabyChecks.cs.
    public static partial class Fixes
    {
        const int kRtbFixed = 43610, kRtbWould = 43611, kRtbErrors = 43612, kRtbConceived = 43613, kRtbRefused = 43614;

        static void ApplyRhTryBaby()
        {
            if (!ShortcutOn("rhtrybaby")) return;
            Patch(typeof(InteractionInstance), "EndCommodityUpdates", new Type[] { typeof(bool) }, typeof(RtbHook), "EndHook", "EndOrig");
        }

        // Pure (also used by the check): what happens to one visit instance. 0 nothing, 1 would (off, the partner's
        // second roll), 2 drop EA's roll only (partner), 3 drop EA's roll and roll once through ShouldImpregnate (WooHooer).
        internal static int RtbAction(bool on, bool gettingItOn, bool tryForBaby, bool actorIsWooHooer)
        {
            if (!gettingItOn || !tryForBaby) return 0;
            if (!on) return actorIsWooHooer ? 0 : 1;
            return actorIsWooHooer ? 3 : 2;
        }

        static void RtbVisit<T>(RabbitHole.VisitRabbitHoleBase<T> v) where T : InteractionInstance, new()
        {
            Sim er = v.WooHooer, ee = v.WooHooee;
            if (er == null || ee == null) return;
            int[] c = PatchCounters();
            int act = RtbAction(ShortcutOn("rhtrybaby"), v.IsGettingItOn, v.RomanticType == RabbitHoleRomanticType.TryForBaby, v.Actor == er);
            if (act == 0) return;
            if (act == 1) { c[kRtbWould]++; return; }
            v.RomanticType = RabbitHoleRomanticType.WooHoo;  // EA's own roll, right after this call, now skips this instance
            c[kRtbFixed]++;
            if (act != 3) return;
            RabbitHole.VisitRabbitHoleBase<T>.BaseDefinition d = v.InteractionDefinition as RabbitHole.VisitRabbitHoleBase<T>.BaseDefinition;
            if (d == null || d.VisitTuning == null) return;
            if (Pregnancy.ShouldImpregnate(er, ee, d.VisitTuning.VisitTryForBabySuccessRate) && Pregnancy.Start(er, ee)) c[kRtbConceived]++;
            else c[kRtbRefused]++;
        }

        public class RtbHook
        {
            public void EndHook(bool succeeded)
            {
                EndOrig(succeeded);
                InteractionInstance ii = (InteractionInstance)(object)this;
                if (!(ii is RabbitHole.VisitRabbitHole) && !(ii is EiffelTower.TakeElevatorToTop)) return;  // cheap test first: this runs at every interaction end
                try
                {
                    RabbitHole.VisitRabbitHole vr = ii as RabbitHole.VisitRabbitHole;
                    if (vr != null) RtbVisit<RabbitHole.VisitRabbitHole>(vr);
                    else RtbVisit<EiffelTower.TakeElevatorToTop>((EiffelTower.TakeElevatorToTop)ii);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRtbErrors]++; }
            }
            public void EndOrig(bool succeeded) { } // InteractionInstance.EndCommodityUpdates
        }
    }
}
