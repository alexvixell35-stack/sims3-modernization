namespace Ts3Fixes
{
    // whackwatchnull, horsejumploop and errfirstlog (Stab1205.cs, docs/993): the game-independent rules, checked offline by
    // tools/selftest/stab1205.
    public static class Stab1205Core
    {
        // whackwatchnull: end Watch.Run the way EA's loop condition would? Only for the NullReferenceException of the
        // owner read after the loop's wait, i.e. when the machine has no owner Sim any more.
        public static bool WwAbsorb(bool on, bool nullRef, bool ownerGone) { return on && nullRef && ownerGone; }

        // horsejumploop: run EA's Jump.Cleanup without its "jump another cavaletti" continuation? Only for an instance that
        // never claimed its jump (its Run did not get that far) and holds no route callback, when EA's own condition
        // would push. An instance that jumped (claimed) always takes EA's Cleanup.
        public static bool HjSkip(bool on, bool claimedJump, bool hasActiveRoute, bool wouldPush) { return on && !claimedJump && !hasActiveRoute && wouldPush; }

        public const int kEfMsg = 160;   // characters kept of each message
        public const int kEfLine = 460;  // a log line holds 470 (UserDiag.cs DiagLine)

        // one line: "errfirst: #n Type: message <- InnerType: inner message [target T]"; ASCII-safe text is the sender's job
        public static string EfLine(int n, string type, string msg, string innerType, string innerMsg, string target)
        {
            string s = "errfirst: #" + n + " " + (type ?? "?") + ": " + EfCut(msg);
            if (innerType != null) s += " <- " + innerType + ": " + EfCut(innerMsg);
            if (target != null) s += " [target " + target + "]";
            return s.Length > kEfLine ? s.Substring(0, kEfLine) : s;
        }

        // one line of text, at most kEfMsg characters
        public static string EfCut(string s)
        {
            if (s == null) return "";
            if (s.Length > kEfMsg) s = s.Substring(0, kEfMsg);
            return s.Replace('\r', ' ').Replace('\n', ' ');
        }
    }
}
