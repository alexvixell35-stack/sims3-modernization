using Sims3.UI.Controller;

namespace Ts3Fixes
{
    // Harness checks of GenieLampFix.cs (docs/7200). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object LampKeepCheck(string what) { return GlCheck("lampkeep", what, kGlKeep); }
        public static object ItemStateKeepCheck(string what) { return GlCheck("itemstatekeep", what, kGlItem); }
        public static object ShowLampGiftCheck(string what) { return GlCheck("showlampgift", what, kGlGift); }
        public static object LampQuestAgainCheck(string what) { return GlCheck("lampquestagain", what, kGlQuest); }
        public static object RaiseDeadListCheck(string what) { return GlCheck("raisedeadlist", what, kGlDead); }
        public static object LtrOrderCheck(string what) { return GlCheck("ltrorder", what, kGlLtr); }
        public static object GenieFreeHomeCheck(string what) { return GlCheck("geniefreehome", what, kGlFree); }

        // would / fixed / errors are three slots in a row
        static object GlCheck(string sw, string what, int would)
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
            bool rows = GlReaches(LongTermRelationshipTypes.BestFriend, 0f, LongTermRelationshipTypes.GoodFriend, 60f) && !GlReaches(LongTermRelationshipTypes.Enemy, -80f, LongTermRelationshipTypes.GoodFriend, 60f)
                && GlReaches(LongTermRelationshipTypes.Ex, 70f, LongTermRelationshipTypes.GoodFriend, 60f) && !GlReaches(LongTermRelationshipTypes.Friend, 90f, LongTermRelationshipTypes.GoodFriend, 60f)
                && GlLink(false, false, true) == 0 && GlLink(true, true, false) == 1 && GlLink(true, false, true) == 2 && GlLink(false, false, false) == 2;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
