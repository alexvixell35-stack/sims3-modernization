using Sims3.Gameplay.Socializing;

namespace Ts3Fixes
{
    // lostfriendorigin / hauntedbothsides harness check (docs/3010). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // LtrUpdatesCheck run: the rule rows (EA's lose-a-friend branch test and the A-has-no-Sim case).
        //   result  one line "ltrupdates result (lostfriendorigin on|off, hauntedbothsides on|off): would 31680=, fixed 31681=,
        //           errors 31682=; would 31684=, fixed 31685=, errors 31686=" (also to ts3native.log for the queue's logRequire)
        public static object LtrUpdatesCheck(string what)
        {
            int[] c = PatchCounters();
            bool lfo = ShortcutOn("lostfriendorigin"), hbs = ShortcutOn("hauntedbothsides");
            string counters = "would 31680=" + c[kLfoWould] + ", fixed 31681=" + c[kLfoFixed] + ", errors 31682=" + c[kLfoErrors]
                + "; would 31684=" + c[kHbsWould] + ", fixed 31685=" + c[kHbsFixed] + ", errors 31686=" + c[kHbsErrors];
            string sw = "lostfriendorigin " + (lfo ? "on" : "off") + ", hauntedbothsides " + (hbs ? "on" : "off");
            if (what == "result")
            {
                string line = "ltrupdates result (" + sw + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "ltrupdates <run|result>";
            LongTermRelationship.InteractionBits friends = LongTermRelationship.InteractionBits.HaveBeenFriends;
            LongTermRelationship.InteractionBits lost = friends | LongTermRelationship.InteractionBits.HaveLostFriendship;
            bool rows = LfoLoseBranch(false, false, friends) && !LfoLoseBranch(true, false, friends) && !LfoLoseBranch(false, true, friends)
                && !LfoLoseBranch(false, false, lost) && !LfoLoseBranch(false, false, LongTermRelationship.InteractionBits.None)
                && LfoCase(false, true, true) && !LfoCase(true, true, true) && !LfoCase(false, false, true) && !LfoCase(false, true, false);
            return "ltrupdates check (" + sw + "): rows=" + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED") + "; " + counters;
        }
    }
}
