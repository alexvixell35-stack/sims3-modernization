using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // promsteal (tuning kPromSteal, off by default; household twin promstealhh, tuning kPromStealHousehold, off; docs/2546).
    // EA bug fix; nothing is moved, skipped or faked, and the player's choice is never blocked.
    //
    // [verified, decompiled PromSituation] the "Seal the Deal" prom event asks the player (AcceptCancelDialog) whether the
    // actor goes steady with the prom date. Its weight gate HasNoDateOrDateIsNotPartner checks only the actor's side (the
    // actor must have no partner or already be the date's partner); TestAskToProm has no partner test, so the date may be
    // going steady with someone else. On accept EA runs actor.SetPartner(date) and adds MakeCommitment. SetPartner silently
    // ClearPartner()s the date's old partner: no BreakUp bit (the old pair keeps MakeCommitment, so the date now has two
    // going-steady LTRs), no break-up cleanup (engagement buffs, romance topic, mini partner id), no Betrayed reaction, no
    // kBreakUp event, and the LTR stays "Partner".
    // Fix: after EA's SealTheDeal, when the player accepted (the actor's Partner is now the date) and the date had another
    // partner before the event, the old pair gets EA's own off-screen break-up, the one RomanceVisibilityState uses when it
    // cannot push the Break Up social: Relationship.SetInteractionBitsAfterBreakup and SocialCallback.BreakUpDescriptions
    // (date, old partner, isMarriage false), then EA's BreakUpCleanUp on the old partner (BreakUpDescriptionsShared inside
    // BreakUpDescriptions no longer matches once SetPartner cleared the pointers), the date's mini id if it still names the
    // old partner, and UpdateLTR for the old pair. The decline path and every other event are EA's code unchanged.
    // Scope: the old pair only. With either Sim of the old pair household or selected, promstealhh is needed too.
    //
    // Counters: [13450] break-ups NPC, [13451] break-ups household, [13452] household cases left (promstealhh off),
    // [13453] errors, [14200] would (accepted with the date's old partner, switch off at runtime). Check: PromStealChecks.cs.
    public static partial class Fixes
    {
        const int kPsNpc = 13450, kPsHh = 13451, kPsHhLeft = 13452, kPsErrors = 13453, kPsWould = 14200;
        const int kPsSealTheDeal = 1;  // PromSituation.PromEvent.SealTheDeal (private enum, passed as int)
        static readonly MethodInfo sPsGetDate = typeof(PromSituation).GetMethod("GetPromDate", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public, null, new Type[] { typeof(SimDescription) }, null);
        static readonly MethodInfo sPsCleanUp = typeof(SocialCallback).GetMethod("BreakUpCleanUp", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);

        static void ApplyPromSteal()
        {
            if (!ShortcutOn("promsteal")) return;
            if (sPsGetDate == null || sPsCleanUp == null) { AppliedLog().Add("promsteal: PromSituation.GetPromDate or SocialCallback.BreakUpCleanUp not found, not patched"); return; }
            Patch(typeof(PromSituation), "ExecuteEventForActor", typeof(PsHook), "ExecuteHook", "ExecuteOrig");
        }

        // Pure: does the old pair need EA's break-up after the event? (accepted, and the date had another partner)
        internal static bool PsNeedsBreakUp(bool sealTheDeal, bool accepted, bool dateHadOther) { return sealTheDeal && accepted && dateHadOther; }

        public class PsHook
        {
            public void ExecuteHook(int promEvent, Sim actor)
            {
                SimDescription date = null, old = null;
                // Read-only detection (GetPromDate + two Partner reads, a few Seal the Deal events per prom), switch on or off,
                // so the hook counts "would" when the runtime switch was flipped off after load.
                if (promEvent == kPsSealTheDeal && actor != null)
                {
                    try
                    {
                        date = sPsGetDate.Invoke(null, new object[] { actor.SimDescription }) as SimDescription;
                        if (date != null && date.Partner != null && date.Partner != actor.SimDescription) old = date.Partner;
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kPsErrors]++; old = null; }
                }
                ExecuteOrig(promEvent, actor);  // EA's event, the player's dialog included
                if (old == null || !PsNeedsBreakUp(true, actor.SimDescription.Partner == date, true)) return;
                if (!ShortcutOn("promsteal")) { PatchCounters()[kPsWould]++; return; }  // the bug happened, EA's result kept
                PsBreakUp(date, old);
            }
            public void ExecuteOrig(int promEvent, Sim actor) { } // receives PromSituation.ExecuteEventForActor's original body
        }

        // EA's off-screen break-up of the date and their old partner (see the header).
        static void PsBreakUp(SimDescription date, SimDescription old)
        {
            int[] c = PatchCounters();
            try
            {
                if (old.Partner == date) return;  // SetPartner did not clear it (another mod?): nothing to repair
                bool hh = IsPlayerDesc(date) || IsPlayerDesc(old);
                if (hh && !ShortcutOn("promstealhh")) { c[kPsHhLeft]++; return; }
                Relationship rel = Relationship.Get(date, old, false);
                if (rel == null) return;
                rel.SetInteractionBitsAfterBreakup();
                SocialCallback.BreakUpDescriptions(date, old, false);
                sPsCleanUp.Invoke(null, new object[] { old });
                MiniSimDescription m = MiniSimDescription.Find(date.SimDescriptionId);
                if (m != null && m.PartnerSimDescriptionId == old.SimDescriptionId) m.PartnerSimDescriptionId = 0;
                if (rel.LTR != null) rel.LTR.UpdateLTR();
                c[hh ? kPsHh : kPsNpc]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kPsErrors]++; }
        }
    }
}
