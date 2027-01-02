using Sims3.Gameplay.Interactions;

namespace Ts3Fixes
{
    // Harness checks of PetWeek.cs (docs/11000). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object PetwayoutCheck(string what) { return PwkCheck("petwayout", what, kPwkOut); }
        public static object PetpeeoutsideCheck(string what) { return PwkCheck("petpeeoutside", what, kPwkPee); }
        public static object SniffclockCheck(string what) { return PwkCheck("sniffclock", what, kPwkSniff); }
        public static object TricktraitsCheck(string what) { return PwkCheck("tricktraits", what, kPwkTrick); }
        public static object LedhorsestaysCheck(string what) { return PwkCheck("ledhorsestays", what, kPwkLed); }
        public static object PuppybowlsoundCheck(string what) { return PwkCheck("puppybowlsound", what, kPwkBowl); }
        public static object GrazefullCheck(string what) { return PwkCheck("grazefull", what, kPwkGraze); }
        public static object DogfindpickupCheck(string what) { return PwkCheck("dogfindpickup", what, kPwkFind); }
        public static object FeedpetawayCheck(string what) { return PwkCheck("feedpetaway", what, kPwkAway); }

        // would / fixed / errors are three slots in a row
        static object PwkCheck(string sw, string what, int would)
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
            bool rows = PwkYard(0, true) && PwkYard(1, false) && !PwkYard(1, true) && PwkStaysOut(true, false) && !PwkStaysOut(true, true) && !PwkStaysOut(false, false) && PwkSpent(-10f, 20f) && PwkSpent(19f, 20f) && !PwkSpent(20f, 20f)
                && PwkGain(true, false, 1.25f, 1.15f) == 1.25f && PwkGain(false, true, 1.25f, 1.15f) == 1.15f && PwkGain(false, false, 1.25f, 1.15f) == 1f && PwkGain(true, true, 1.25f, 1.15f) > 1.4f
                && PwkLedStays(true, false, false) && PwkLedStays(false, true, true) && !PwkLedStays(false, true, false) && !PwkLedStays(false, false, true)
                && PwkOrdered(false, InteractionPriorityLevel.Autonomous) && PwkOrdered(true, InteractionPriorityLevel.UserDirected) && !PwkOrdered(true, InteractionPriorityLevel.Autonomous) && !PwkOrdered(true, InteractionPriorityLevel.NonCriticalNPCBehavior)
                && PwkGrazeOn(true, false, true, false) && !PwkGrazeOn(false, false, true, false) && !PwkGrazeOn(true, true, true, false) && !PwkGrazeOn(true, false, false, false) && !PwkGrazeOn(true, false, true, true) && PwkFeedOffered(true, true, false) && PwkFeedOffered(true, false, true) && !PwkFeedOffered(true, false, false) && !PwkFeedOffered(false, true, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
