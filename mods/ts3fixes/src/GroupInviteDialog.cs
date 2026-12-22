using System;
using System.Collections.Generic;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // groupinvitedialog (tuning kGroupInviteDialog, ON by default, UX fix from EA's own sibling; docs/3606).
    //
    // [verified, decompiled Phone.Call.DetermineOutcomeForMultipleSims / DetermineCallOutcome /
    // DetermineSimAvailabilityAndShowFailDialogIfNecessary] A group Invite Over or Invite to Lot (2 or more Sims) asks each
    // invitee with showFailDialog: true, so every unavailable invitee opens its own modal "too late" / "too early" / "at work"
    // dialog (7 invitees at 23:00 = 7 dialogs in a row, then EA's summary). EA already reports who declined in its summary
    // (RejectedTns notice, or the RejectedAll dialog), and its other group path, DetermineOutcomeForInviteOver, asks every
    // invitee with showFailDialog: false.
    // Fix: inside one group call, the first unavailable invitee still shows EA's availability dialog (the reason stays
    // visible); the later ones are asked without it, as in DetermineOutcomeForInviteOver. The answers, the liking hits and
    // EA's summary are unchanged. Single-Sim calls are untouched.
    //
    // Counters: [35260] would (a second availability dialog shown, runtime switch off), [35261] repeat dialogs left out,
    // [35262] errors.
    public static partial class Fixes
    {
        const int kGdWould = 35260, kGdFixed = 35261, kGdErrors = 35262;
        static int sGdDepth;     // > 0 inside a group call (2+ invitees)
        static bool sGdShown;    // an availability dialog was shown in this group call

        static void ApplyGroupInviteDialog()
        {
            if (!ShortcutOn("groupinvitedialog")) return;
            Patch(typeof(Phone.Call), "DetermineOutcomeForMultipleSims", typeof(GroupInviteDialogHook), "MultiHook", "MultiOrig");
            Patch(typeof(Phone.Call), "DetermineSimAvailabilityAndShowFailDialogIfNecessary", typeof(GroupInviteDialogHook), "AvailHook", "AvailOrig");
        }

        // Pure (also used by the check): show EA's availability dialog for this invitee?
        internal static bool GdShowDialog(bool eaShow, bool inGroup, bool alreadyShown, bool on)
        {
            return eaShow && !(on && inGroup && alreadyShown);
        }

        public class GroupInviteDialogHook
        {
            // customAcceptanceTest is EA's protected CustomAcceptanceTestDelegate, passed through as an object
            public Phone.Call.ConversationBehavior MultiHook(string localizationPrefix, float ltrThresholdMin, float ltrThresholdMax, float chanceAtMin, float chanceAtMax, float ltrHitForFailure, object customAcceptanceTest, List<SimDescription> simsToCall, SimDescription simDirectlyCalled, out bool bProceed)
            {
                bool group = simsToCall != null && simsToCall.Count > 1;
                bool outerShown = sGdShown;
                if (group) { sGdDepth++; sGdShown = false; }
                try { return MultiOrig(localizationPrefix, ltrThresholdMin, ltrThresholdMax, chanceAtMin, chanceAtMax, ltrHitForFailure, customAcceptanceTest, simsToCall, simDirectlyCalled, out bProceed); }
                finally { if (group) { sGdDepth--; sGdShown = outerShown; } }
            }
            public Phone.Call.ConversationBehavior MultiOrig(string localizationPrefix, float ltrThresholdMin, float ltrThresholdMax, float chanceAtMin, float chanceAtMax, float ltrHitForFailure, object customAcceptanceTest, List<SimDescription> simsToCall, SimDescription simDirectlyCalled, out bool bProceed) { bProceed = false; return Phone.Call.ConversationBehavior.JustHangUp; } // the original

            public Phone.Call.SimAvailability AvailHook(SimDescription selected, bool showFailDialog, out float ltrHit)
            {
                if (sGdDepth == 0 || !showFailDialog) return AvailOrig(selected, showFailDialog, out ltrHit);
                bool on = true, show = showFailDialog;
                try { on = ShortcutOn("groupinvitedialog"); show = GdShowDialog(true, true, sGdShown, on); }
                catch (Exception) { PatchCounters()[kGdErrors]++; }
                Phone.Call.SimAvailability r = AvailOrig(selected, show, out ltrHit);
                if (r != Phone.Call.SimAvailability.Available)
                {
                    if (sGdShown) PatchCounters()[on ? kGdFixed : kGdWould]++;
                    sGdShown = true;
                }
                return r;
            }
            public Phone.Call.SimAvailability AvailOrig(SimDescription selected, bool showFailDialog, out float ltrHit) { ltrHit = 0f; return Phone.Call.SimAvailability.Available; } // the original
        }

        // GroupInviteDialogCheck run: the pure rows; result: the counter line (also to ts3native.log).
        public static object GroupInviteDialogCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = "groupinvitedialog result (switch " + (ShortcutOn("groupinvitedialog") ? "on" : "off") + "): would 35260=" + c[kGdWould]
                    + ", fixed 35261=" + c[kGdFixed] + ", errors 35262=" + c[kGdErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "groupinvitedialog <run|result>";
            bool on = ShortcutOn("groupinvitedialog");
            bool rows = GdShowDialog(true, true, false, true) && !GdShowDialog(true, true, true, true) && GdShowDialog(true, true, true, false)
                && GdShowDialog(true, false, true, true) && !GdShowDialog(false, true, false, true);
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "groupinvitedialog check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + verdict + "; would 35260=" + c[kGdWould]
                + ", fixed 35261=" + c[kGdFixed] + ", errors 35262=" + c[kGdErrors];
        }
    }
}
