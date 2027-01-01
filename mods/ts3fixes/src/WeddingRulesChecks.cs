using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Situations;

namespace Ts3Fixes
{
    // Harness checks of WeddingRules.cs (docs/9500). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        // RingsretryCheck menu: see WdfMenuCheck; changes the queues of the test couple.
        public static object RingsretryCheck(string what) { return what == "menu" ? WdfMenuCheck() : WdfCheck("ringsretry", what, kWdfRings); }
        public static object WeddinggatherCheck(string what) { return WdfCheck("weddinggather", what, kWdfGather); }
        public static object MarryrefusedCheck(string what) { return WdfCheck("marryrefused", what, kWdfRefused); }
        public static object WeddingguestpartnerCheck(string what) { return WdfCheck("weddingguestpartner", what, kWdfPartner); }
        public static object WeddingcakepickCheck(string what) { return WdfCheck("weddingcakepick", what, kWdfCake); }

        // An "Exchange Rings" as the menu gives it (EA's callback on both ends), put in the ring giver's queue.
        static InteractionInstance WdfMenuOrder(WdfWatch w)
        {
            Callback done = (Callback)Bind(typeof(Callback), w.State, sWdfRingsM);
            w.State.ForceSituationSpecificInteraction(w.Parent.RingReceiver, w.Parent.RingGiver, new SituationSocial.Definition("Exchange Rings", new string[0], null, false), null, done, done, InteractionPriorityLevel.UserDirected);
            return WdfRingsOf(w.Parent.RingGiver);
        }

        // For a ceremony at its ring step (the trigger of ringsretry_force makes one and asks here in the same moment). The player's own order
        // ends for something more important: our 5-minute look must ask again. Then it ends with the note a click leaves (PlayerClick.cs; the
        // couple are NPCs, so the click itself is not made): our look must stay quiet.
        static string WdfMenuCheck()
        {
            string head = "ringsretry menu result (switch " + (ShortcutOn("ringsretry") ? "on" : "off") + "): ", why;
            if (!ShortcutOn("ringsretry")) return head + "skipped: the ceremony never asks again with the switch off";
            WdfWatch w = sWdfWatches.Count == 0 ? null : sWdfWatches[sWdfWatches.Count - 1];
            if (w == null || w.Parent.SituationExited || w.Parent.Child != w.State) return head + "skipped: no ceremony at its ring step";
            Sim a = w.Parent.RingGiver, b = w.Parent.RingReceiver;
            if (!sPlcIn) return head + "skipped: the click hooks are not in";
            if (WdfMarried(a, b) || !WdfMay(a, b, out why)) return head + "skipped: this couple is married or may not marry now";
            if (w.PlayerStopped) return head + "skipped: the player has stopped this ceremony already";
            int[] c = PatchCounters();
            a.InteractionQueue.CancelAllInteractions(); b.InteractionQueue.CancelAllInteractions();
            if (WdfRingsOf(a) != null) return head + "skipped: a ring exchange is running already";

            InteractionInstance order = WdfMenuOrder(w);
            if (order == null) return head + "skipped: EA did not take the order from the menu";
            int heard = c[kWdfRings + 1];
            a.InteractionQueue.CancelInteraction(order.Id, ExitReason.HigherPriorityNext);
            heard = c[kWdfRings + 1] - heard;
            bool gone = WdfRingsOf(a) == null;
            w.Again();
            bool again = WdfRingsOf(a) != null;

            a.InteractionQueue.CancelAllInteractions();
            order = WdfMenuOrder(w);
            bool quiet = false, second = order != null;
            if (second)
            {
                PlcNote note = PlcMake(order);
                PlcKeep(note);
                a.InteractionQueue.CancelInteraction(order.Id, ExitReason.UserCanceled);
                w.Again();
                quiet = WdfRingsOf(a) == null && w.PlayerStopped;
                sPlcNotes.Remove(note);
                w.PlayerStopped = false;
            }
            string line = head + "order ended for something more important: gone " + gone + ", ceremony told " + heard + ", asks again " + again
                + "; order clicked away: taken " + second + ", stays quiet " + quiet
                + "; verdict: " + (!gone || heard == 0 || !second ? "SKIPPED (the case did not happen)" : again && quiet ? "FIXED" : "BROKEN");
            DiagLine(line);
            return line;
        }

        // would / fixed / errors are three slots in a row
        static object WdfCheck(string sw, string what, int would)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            if (what == "result")
            {
                string line = sw + " result (switch " + (on ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + (would + 1) + "=" + c[would + 1]
                    + ", errors " + (would + 2) + "=" + c[would + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return sw + " <run|result>";
            bool rows = WdfAgain(false, false, false, false, true) && !WdfAgain(true, false, false, false, true) && !WdfAgain(false, true, false, false, true) && !WdfAgain(false, false, true, false, true)
                && !WdfAgain(false, false, false, true, true) && !WdfAgain(false, false, false, false, false) && WdfExpected(true, false, true, true, 9f, 5f) && WdfExpected(true, false, true, false, 1f, 5f)
                && !WdfExpected(true, false, true, true, 4f, 5f) && !WdfExpected(true, false, false, true, 9f, 5f) && !WdfExpected(true, true, true, true, 9f, 5f) && !WdfExpected(false, false, true, true, 9f, 5f)
                && WdfCakeRank(false, false) == 2 && WdfCakeRank(false, true) == 1 && WdfCakeRank(true, false) == 0 && PlcRows();
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + (would == kWdfRings ? " " + PlcState() : "") + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
