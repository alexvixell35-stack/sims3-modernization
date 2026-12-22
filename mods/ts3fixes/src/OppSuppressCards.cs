using System;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.UI;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // oppsuppresscards (tuning kOppSuppressCards, ON by default: the "suppress opportunity dialogs" option keeps career chance
    // cards at EA's rate; docs/3503).
    //
    // [verified, decompiled CareerEventManager.RollForEvent, Career.EventOpportunity.IsEligible / RunEvent,
    // OpportunityManager.AddOpportunityNow(guid, allowReject, allowSuppression)] the daily roll puts every eligible event in one
    // weighted pick, EventOpportunity included. EventOpportunity.RunEvent calls AddOpportunityNow(..., allowSuppression: true),
    // which returns false at once when the option SupressOpportunityDialogs is 1. So with the option on, every day the roll
    // lands on an opportunity event is a day with no event at all; on careers where most daily events are opportunity
    // events, the player gets few chance cards.
    // Fix: a swap of EventOpportunity.IsEligible (installed only when on at load): with the option on it returns false, so the
    // roll runs over the real cards with EA's weights and EA's 1 - prod(1 - L) chance. The other callers of the opportunity
    // events (CrystalBall, the career-event cheat) got nothing from them with the option on anyway.
    //
    // Counters: [34624] would (an opportunity event left in the roll with the option on, runtime switch off), [34625] left out
    // of the roll, [34626] errors. 34627-34631 spare. Check: OppSuppressCardsChecks.cs.
    public static partial class Fixes
    {
        const int kOscWould = 34624, kOscOut = 34625, kOscErrors = 34626;

        static void ApplyOppSuppressCards()
        {
            if (!ShortcutOn("oppsuppresscards")) return;
            Patch(typeof(Career.EventOpportunity), "IsEligible", new Type[] { typeof(Career) }, typeof(OscHook), "EligibleHook", "EligibleOrig");
        }

        // Pure (also used by the check): leave the opportunity event out of the roll? (EA's own suppression test: option == 1.)
        internal static bool OscLeaveOut(bool haveOption, uint value) { return haveOption && value == 1; }

        static bool OscSuppressed()
        {
            uint v;
            bool have = OptionsModel.GetOptionSetting("SupressOpportunityDialogs", out v);
            return OscLeaveOut(have, v);
        }

        public class OscHook
        {
            public bool EligibleHook(Career c)
            {
                bool sup = false;
                try { sup = OscSuppressed(); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kOscErrors]++; }
                if (!sup) return EligibleOrig(c);
                if (!ShortcutOn("oppsuppresscards")) { bool r = EligibleOrig(c); if (r) PatchCounters()[kOscWould]++; return r; }
                PatchCounters()[kOscOut]++;
                return false;
            }
            public bool EligibleOrig(Career c) { return false; } // receives Career.EventOpportunity.IsEligible's body
        }
    }
}
