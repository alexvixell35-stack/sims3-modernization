using System.Collections.Generic;

namespace Ts3Fixes
{
    // Game-independent rules of ErrText.cs (docs/12111). Self-check: tools/selftest/errtext.
    public static class ErrTextCore
    {
        // Our own numbers, not EA's: kinds of error written per switch, and in all, in one session.
        public const int kPerSwitch = 4, kAll = 60;

        // True once per switch and kind, while both limits allow it. seen: "<switch>\n<kind>" -> 1, "<switch>" -> its kinds.
        public static bool First(Dictionary<string, int> seen, string sw, string kind)
        {
            string key = sw + "\n" + kind;
            if (seen.ContainsKey(key)) return false;
            int n, all;
            seen.TryGetValue(sw, out n);
            seen.TryGetValue("", out all);
            if (n >= kPerSwitch || all >= kAll) return false;
            seen[key] = 1;
            seen[sw] = n + 1;
            seen[""] = all + 1;
            return true;
        }

        public static string Line(string sw, string what, string message)
        {
            return sw + ": error (counted, once per kind): " + what + (string.IsNullOrEmpty(message) ? "" : ": " + message.Replace('\r', ' ').Replace('\n', ' '));
        }
    }
}
