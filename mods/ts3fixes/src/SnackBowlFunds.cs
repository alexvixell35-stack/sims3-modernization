using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Counters;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // snackbowlfunds (tuning kSnackBowlFunds, ON by default, restores EA intent; docs/2141).
    //
    // [verified, decompiled BarAdvanced+PlaceSnackBowl] "Put out snack bowl" on the professional bars: the Definition's Test
    // only asks that the bar has no snack bowl and stands on the Sim's home lot. Run then starts with "household funds
    // below SnackBowl.kRefillEmptyCost: return false". So with less money than the bowl costs the option is offered, the
    // Sim does nothing, and there is no tooltip.
    // [verified, decompiled Bar+PlaceSnackBowl, CounterIsland] EA's sibling Tests ask for the funds first and grey the
    // option out with the SnackBowl "NotEnoughMoney" tooltip.
    // Fix: after EA's Test passes, the same funds test and the same tooltip as the sibling bars. Only an option that
    // could never run is greyed out, with EA's own reason. All Sims.
    //
    // Counters: [28612] would (offered without the funds, runtime switch off: EA's answer kept), [28613] fixed (greyed
    // out with the tooltip), [28614] errors. Check: SnackBowlFundsChecks.cs.
    public static partial class Fixes
    {
        const int kSbfWould = 28612, kSbfFixed = 28613, kSbfErrors = 28614;

        static void ApplySnackBowlFunds()
        {
            if (!ShortcutOn("snackbowlfunds")) return;
            Type place = typeof(BarAdvanced).GetNestedType("PlaceSnackBowl", BindingFlags.NonPublic | BindingFlags.Public);
            Type def = place == null ? null : place.GetNestedType("Definition", BindingFlags.NonPublic | BindingFlags.Public);
            if (def == null) { AppliedLog().Add("snackbowlfunds: not found: BarAdvanced+PlaceSnackBowl+Definition (not patched)"); return; }
            Patch(def, "Test", null, typeof(SbfHook), "TestHook", "TestOrig");
        }

        // Pure (also used by the check): is the option offered? EA's yes stands unless the funds are short and the switch is on.
        internal static bool SbfOffer(bool ea, int funds, int cost, bool on)
        {
            return ea && !(funds < cost && on);
        }

        public class SbfHook
        {
            public bool TestHook(Sim a, BarAdvanced target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                bool r = TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
                if (!r || a == null) return r;
                int[] c = PatchCounters();
                try
                {
                    int funds = a.FamilyFunds, cost = SnackBowl.kRefillEmptyCost;
                    if (funds >= cost) return true;
                    bool on = ShortcutOn("snackbowlfunds");
                    if (!on) { c[kSbfWould]++; return true; }
                    greyedOutTooltipCallback = InteractionInstance.CreateTooltipCallback(SnackBowl.LocalizeString("NotEnoughMoney"));
                    c[kSbfFixed]++;
                    return SbfOffer(true, funds, cost, true);
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kSbfErrors]++; }
                return r;
            }
            public bool TestOrig(Sim a, BarAdvanced target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives the Definition's Test
        }
    }
}
