namespace Ts3Fixes
{
    // Harness checks of PartyRules.cs (docs/9502). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object NpcpartycrashCheck(string what) { return PtyCheck("npcpartycrash", what, kPtyCrash); }
        public static object PartynexthostCheck(string what) { return PtyCheck("partynexthost", what, kPtyHost); }
        public static object SocialiteinviteCheck(string what) { return PtyCheck("socialiteinvite", what, kPtySocial); }
        public static object InvitelateCheck(string what) { return PtyCheck("invitelate", what, kPtyLate); }
        public static object PoolpartylateCheck(string what) { return PtyCheck("poolpartylate", what, kPtyPool); }
        public static object PartyleavecancelCheck(string what) { return PtyCheck("partyleavecancel", what, kPtyLeave); }
        public static object FeastcancelCheck(string what) { return PtyCheck("feastcancel", what, kPtyFeast); }
        public static object SlumbervisitnullCheck(string what) { return PtyCheck("slumbervisitnull", what, kPtySlumber); }
        public static object GiftpilenodoorCheck(string what) { return PtyCheck("giftpilenodoor", what, kPtyGift); }
        public static object PromdatenullCheck(string what) { return PtyCheck("promdatenull", what, kPtyProm); }

        // would / fixed / errors are three slots in a row
        static object PtyCheck(string sw, string what, int would)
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
            bool rows = PtyStopped(false, 3, 2, 10) && !PtyStopped(true, 3, 2, 10) && !PtyStopped(false, 0, 2, 10) && !PtyStopped(false, 3, 10, 10)
                && PtyTooSoon(false, 20.5f, 20, 5L, 9L) && PtyTooSoon(true, 1f, 20, 5L, 9L) && !PtyTooSoon(false, 19f, 20, 5L, 9L) && !PtyTooSoon(false, 20.5f, 20, 9L, 9L);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
