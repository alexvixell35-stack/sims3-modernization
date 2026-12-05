namespace Ts3Fixes
{
    // fvstandpick, missingkeyremove, emptylistguard, emptypickend / emptypickendhh (FvStandPick.cs, MissingKeyRemove.cs,
    // EmptyListGuard.cs, EmptyPickEnd.cs, docs/929): the game-independent rules, checked offline by tools/selftest/missingentry.
    public static class MissingEntryCore
    {
        // fvstandpick. FVShoppingRegister.AutonomousBuyItem draws r = RandomUtil.GetInt(count) (0..count, inclusive) and
        // buys list[r - 1] only when r - 1 > 0, so list[0] is never bought and a one-item stand never sells. The fix puts
        // an inert pad at index 0 for the call: index 0 is the one EA never reads, and the real items move to 1..count.
        // Hits per real item over every draw (index = real item, value = draws that buy it); padded or as EA has it.
        // Out-of-range draws would show as a negative entry in [real] (there are none: the last slot counts them).
        public static int[] FvHits(int real, bool padded)
        {
            if (real < 0) return null;
            int[] hits = new int[real + 1];
            int count = padded ? real + 1 : real;
            if (count == 0) return hits;
            for (int r = 0; r <= count; r++)
            {
                int i = r - 1;
                if (!(i > 0)) continue;
                if (i >= count) { hits[real]--; continue; }  // past the end (never: r <= count)
                int item = padded ? i - 1 : i;
                hits[item]++;
            }
            return hits;
        }

        // Pad the stand's list for this call? Only with the switch on and a list that has items.
        public static bool FvPad(bool on, int count) { return on && count > 0; }

        // emptylistguard / telescope. Telescope.GetReacionIndex walks the first n tuned chances and, when the roll (0..99)
        // is past their sum, returns the last chance VALUE where the last INDEX is meant (and reads past a table shorter
        // than n). The fix hands EA's loop a table of n entries whose last one takes the remainder up to 100: a roll past
        // the tuned sum lands on the last reaction, as the fallback intends; tables that already sum to 100 or more are
        // left alone (null).
        public static int[] PadChances(int[] t, int n)
        {
            if (n <= 0) return null;
            int sum = 0;
            bool shortTable = t == null || t.Length < n;
            for (int i = 0; i < n; i++) sum += (t != null && i < t.Length) ? t[i] : 0;
            if (!shortTable && sum >= 100) return null;
            int[] p = new int[n];
            for (int i = 0; i < n; i++) p[i] = (t != null && i < t.Length) ? t[i] : 0;
            if (sum < 100) p[n - 1] += 100 - sum;
            return p;
        }

        // The index EA's loop gives for a roll on table t (n entries read): i, or the fallback t[n - 1] (a value).
        public static int EaReaction(int[] t, int n, int roll)
        {
            int acc = 0;
            for (int i = 0; i < n; i++) { acc += t[i]; if (roll < acc) return i; }
            return t[n - 1];
        }

        // missingkeyremove / emptylistguard: act on a missing entry or an empty list only with the switch on.
        public static bool Guard(bool on, bool missing) { return on && missing; }

        // emptypickend. ArgumentOutOfRangeException is what `list[0]` throws on an empty List (NectarMaker); the other
        // kinds are EmptyPick2Core's (RandomUtil's "The list is empty.").
        public const int kListIndexZero = 10;
        public static bool Matches(int kind, string typeName, string message)
        {
            if (kind == kListIndexZero) return typeName == "ArgumentOutOfRangeException";
            return EmptyPick2Core.Matches(kind, typeName, message);
        }
    }
}
