using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;

namespace Ts3Fixes
{
    // lettermailnull (tuning kLetterMailNull, ON by default, restores EA intent; docs/2529). Love letters and kraken insurance
    // letters for a Sim with no home or no mailbox are skipped, as EA skips gifts, instead of throwing.
    //
    // [verified, decompiled LoveLetter / KrakenInsuranceLetter.CreateLetterAndPlaceInMailbox] Both make the letter, then call
    // receiver.LotHome.FindMailbox().AddMail(...) with no null check: a receiver with no LotHome (a homeless townie) or a home
    // with no mailbox throws a NullReferenceException, and the letter made just before stays out of the world. EA guards the
    // sibling paths: Gift.SetGiftParametersAndPutInMailbox does LotHome?.FindMailbox() and returns when it is null; the
    // Computer book mail, Skill certificates and RewardsManager check too. Callers that lose work on the throw:
    // AttractionNPCBehaviorController.AttractionLoveLetterAlarm (the throw skips SetLoveLetterAlarm, so love letters stop for
    // that relationship for good), KrakenManager.KrakenHelper.DoKrakenAttack (the boat driver may be a homeless townie: the
    // throw skips PushGetOut for every occupant of the destroyed boat and the payout loop), and Lifeguard's fake-drowning rescue.
    // Fix: before EA's method, when the receiver has no LotHome or no mailbox, skip it (no letter made) as Gift does; the caller
    // then goes on. Everything else is EA's.
    //
    // Counters: [13360] love letters skipped, [13361] kraken letters skipped, [13362] errors, [14130] love / [14131] kraken
    // letters with no home or mailbox seen with the switch off (EA's method ran and threw). Check: LetterMailNullChecks.cs.
    public static partial class Fixes
    {
        const int kLmnLove = 13360, kLmnKraken = 13361, kLmnErrors = 13362, kLmnWouldLove = 14130, kLmnWouldKraken = 14131;

        static void ApplyLetterMailNull()
        {
            if (!ShortcutOn("lettermailnull")) return;
            bool a = Patch(typeof(LoveLetter), "CreateLetterAndPlaceInMailbox", new Type[] { typeof(Sim), typeof(ulong), typeof(bool) }, typeof(LmnHook), "LoveHook", "LoveOrig");
            bool b = Patch(typeof(KrakenInsuranceLetter), "CreateLetterAndPlaceInMailbox", new Type[] { typeof(Sim), typeof(int) }, typeof(LmnHook), "KrakenHook", "KrakenOrig");
            AppliedLog().Add("tuned: kLetterMailNull on: LoveLetter/KrakenInsuranceLetter.CreateLetterAndPlaceInMailbox " + (a && b ? "patched" : "MISSING"));
        }

        // Pure (also used by the check): does EA's method have a mailbox to put the letter in? EA's gift rule.
        internal static bool LmnCanMail(bool receiver, bool hasDescription, bool hasHome, bool hasMailbox)
        {
            return receiver && hasDescription && hasHome && hasMailbox;
        }

        static bool LmnSkip(Sim receiver, int counter)
        {
            int[] c = PatchCounters();
            try
            {
                Lot home = receiver != null ? receiver.LotHome : null;
                if (LmnCanMail(receiver != null, receiver != null && receiver.SimDescription != null, home != null, home != null && home.FindMailbox() != null)) return false;
                // the detection above is read-only and the same on both arms, so the off arm counts what the fix would skip
                if (!ShortcutOn("lettermailnull")) { c[counter == kLmnLove ? kLmnWouldLove : kLmnWouldKraken]++; return false; }
                c[counter]++;
                return true;
            }
            catch (Exception) { c[kLmnErrors]++; return false; }
        }

        public class LmnHook
        {
            public static void LoveHook(Sim receiver, ulong targetSimID, bool isResponse)
            {
                if (LmnSkip(receiver, kLmnLove)) return;
                LoveOrig(receiver, targetSimID, isResponse);
            }
            public static void LoveOrig(Sim receiver, ulong targetSimID, bool isResponse) { } // the original

            public static void KrakenHook(Sim receiver, int boatCost)
            {
                if (LmnSkip(receiver, kLmnKraken)) return;
                KrakenOrig(receiver, boatCost);
            }
            public static void KrakenOrig(Sim receiver, int boatCost) { } // the original
        }
    }
}
