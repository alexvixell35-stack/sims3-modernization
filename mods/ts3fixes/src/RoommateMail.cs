using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;

namespace Ts3Fixes
{
    // roommatemail (docs/12348), default ON (EA bug).
    // [verified, IL] Once a day Lot.CheckMail ("Neighbor activity: checking mail") sends the first Sim at home who is not selectable to the
    // mailbox. The timer runs on the played lot too, and an NPC roommate lives there without being selectable. Mailbox.GrabMail then puts
    // the mail into his pocket with Inventory.TryToAdd, and that destroys every item an NPC gets, except the few EA protects: bills
    // are never asked for, gems, presents and orders are lost. Now nobody of the played household is sent; the player does that.
    //
    // Counters: [119971] would (switch off), [119972] not sent, [119973] errors.
    public static partial class Fixes
    {
        const int kRmmWould = 119971, kRmmKept = 119972, kRmmErrors = 119973;

        static void ApplyRoommateMail()
        {
            Patch(typeof(Lot), "MakeSimCheckMail", new Type[] { typeof(Sim) }, typeof(RmmHook), "SendHook", "SendOrig");
        }

        // He lives in the played household and the player can't direct him: a roommate, a new simbot, a ghost.
        internal static bool RmmRule(bool livesHere, bool played, bool selectable) { return livesHere && played && !selectable; }

        static bool RmmStays(Lot lot, Sim sim)
        {
            try
            {
                Household h = sim == null ? null : sim.Household;
                if (h == null || !RmmRule(object.ReferenceEquals(h.LotHome, lot), h.IsActive, sim.IsSelectable)) return false;
                int[] c = PatchCounters();
                if (!ShortcutOn("roommatemail")) { c[kRmmWould]++; return false; }
                c[kRmmKept]++;
                return true;
            }
            catch (Exception e)
            {
                if (PatchCounters()[kRmmErrors]++ < 5) DiagLine("roommatemail: error " + e.GetType().Name + ": " + e.Message);
                return false;
            }
        }

        public class RmmHook
        {
            // EA's caller sets the timer for the next day itself.
            public void SendHook(Sim sim) { if (!RmmStays((Lot)(object)this, sim)) SendOrig(sim); }
            public void SendOrig(Sim sim) { } // receives Lot.MakeSimCheckMail's original body
        }

        // Harness check, read-only. "run": the rule and the hook; "result": the counters, also in ts3native.log.
        public static object RoommateMailCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "would 119971=" + c[kRmmWould] + ", kept 119972=" + c[kRmmKept] + ", errors 119973=" + c[kRmmErrors];
            string head = "roommatemail " + (what == "result" ? "result" : "check") + " (switch " + (ShortcutOn("roommatemail") ? "on" : "off") + "): ";
            if (what == "result") { DiagLine(head + counters); return head + counters; }
            if (what != "run") return "roommatemail <run|result>";
            bool ok = RmmRule(true, true, false) && !RmmRule(true, true, true) && !RmmRule(true, false, false) && !RmmRule(false, true, false) && EpSwapCount(typeof(RmmHook)) == 1;
            return head + "rule and hook " + ok + "; verdict: " + (ok ? "OK" : "UNEXPECTED") + "; " + counters;
        }
    }
}
