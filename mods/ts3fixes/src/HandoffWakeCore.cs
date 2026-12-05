using System;

namespace Ts3Fixes
{
    // handoffwake rules (docs/935 §4.1), no game types. A wait loop's fixed exit-reason poll is ended as soon as the loop's
    // own exit condition holds. Edge-triggered: only a condition that was false when the wait began and turned true during
    // it ends the wait, so a predicate that is true at the start (or a site the table names wrongly) can never spin a loop.
    public static class HandoffWakeCore
    {
        public const int kKeep = 0, kEnd = 1, kWould = 2;

        // 0 = EA's wait, 1 = the fix, 2 = compare mode (census on, switches off)
        public static int Mode(bool hh, bool npcOn, bool hhOn, bool census)
        {
            if (hh ? hhOn : npcOn) return 1;
            return census ? 2 : 0;
        }

        // the site's poll length matches the asked wait (float compare with a small tolerance; < 0 = any length)
        public static bool PeriodMatch(float site, float asked)
        {
            if (site < 0f) return asked > 0f && asked < 1e6f;
            return Math.Abs(site - asked) < 1e-4f;
        }

        // after a slice: doneAtStart = the condition at the wait's start, doneNow = now, seen = compare mode counted already
        public static int Step(int mode, bool doneAtStart, bool doneNow, bool seen)
        {
            if (mode == 0 || doneAtStart || !doneNow || seen) return kKeep;
            return mode == 1 ? kEnd : kWould;
        }
    }
}
