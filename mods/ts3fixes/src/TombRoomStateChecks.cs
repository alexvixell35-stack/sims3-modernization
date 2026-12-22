using Sims3.Gameplay.ActorSystems;

namespace Ts3Fixes
{
    // tombroomstate harness check (docs/4600). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // TombRoomStateCheck run: pure rows (TrsKeepsBuff, TrsUnfogCase).
        //   result  one line "tombroomstate result (switches on|off): tombadvbuff would 41201=n, fixed 41200=n; tombunfogguard
        //           would 41204=n, fixed 41203=n; tombunfogactive would 41207=n, fixed 41206=n; errors n" (also to ts3native.log)
        public static object TombRoomStateCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                bool a = ShortcutOn("tombadvbuff"), g = ShortcutOn("tombunfogguard"), v = ShortcutOn("tombunfogactive");
                string line = "tombroomstate result (switches " + (a && g && v ? "on" : !a && !g && !v ? "off" : "mixed") + "): tombadvbuff would 41201=" + c[kTrsAdvWould]
                    + ", fixed 41200=" + c[kTrsAdvKept] + "; tombunfogguard would 41204=" + c[kTrsGuardWould] + ", fixed 41203=" + c[kTrsGuard]
                    + "; tombunfogactive would 41207=" + c[kTrsActiveWould] + ", fixed 41206=" + c[kTrsActive]
                    + "; errors " + (c[kTrsAdvErr] + c[kTrsGuardErr] + c[kTrsActiveErr]);
                DiagLine(line);
                return line;
            }
            if (what != "run") return "tombroomstate <run|result>";
            bool rows = TrsKeepsBuff(true, Origin.FromTravel, false) && !TrsKeepsBuff(true, Origin.FromTombRoom, false) && !TrsKeepsBuff(true, Origin.FromTravel, true)
                && !TrsKeepsBuff(false, Origin.FromTravel, false)
                && TrsUnfogCase(false, true, true, false) == 1 && TrsUnfogCase(true, false, true, false) == 1 && TrsUnfogCase(true, true, false, true) == 2
                && TrsUnfogCase(true, true, false, false) == 0 && TrsUnfogCase(true, true, true, true) == 0;
            return "tombroomstate check: rows=" + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED");
        }
    }
}
