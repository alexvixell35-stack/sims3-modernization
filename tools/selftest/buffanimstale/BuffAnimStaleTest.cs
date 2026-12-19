using System;
using Ts3Fixes;

// Offline self-check of BuffAnimStaleCore (docs/2113).
static class BuffAnimStaleTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        const int L = BuffAnimStaleCore.kLeave, D = BuffAnimStaleCore.kDrop, H = BuffAnimStaleCore.kHhLeft;
        // the bug: SoCold removed (hug) while its animation waits in the queue
        Check(BuffAnimStaleCore.Decide(true, false, false, true, false, true) == D, "NPC, stale listed buff: callbacks dropped");
        Check(BuffAnimStaleCore.Decide(false, true, true, true, false, true) == D, "household, hh on: dropped");
        Check(BuffAnimStaleCore.Decide(true, false, true, true, false, true) == H, "household, hh off: left to EA (counted)");
        Check(BuffAnimStaleCore.Decide(false, false, true, true, false, true) == L && BuffAnimStaleCore.Decide(false, false, false, true, false, true) == L, "both off: EA");
        Check(BuffAnimStaleCore.Decide(false, true, false, true, false, true) == L, "NPC with only hh on: EA");
        Check(BuffAnimStaleCore.Decide(true, true, false, true, true, true) == L && BuffAnimStaleCore.Decide(true, true, true, true, true, true) == L, "buff still on the Sim: EA");
        Check(BuffAnimStaleCore.Decide(true, true, false, false, false, true) == L, "unlisted buff (Spicy, Itchy, mods): EA");
        Check(BuffAnimStaleCore.Decide(true, true, false, true, false, false) == L, "no callbacks: nothing to drop");
        Check(BuffAnimStaleCore.Install(true, false) && BuffAnimStaleCore.Install(false, true) && !BuffAnimStaleCore.Install(false, false), "install only when a switch is on");
        // mutant guard: only listed + stale + callbacks + switch drops
        for (int m = 0; m < 64; m++)
        {
            bool on = (m & 1) != 0, onHh = (m & 2) != 0, hh = (m & 4) != 0, listed = (m & 8) != 0, current = (m & 16) != 0, cb = (m & 32) != 0;
            bool want = listed && !current && cb && (hh ? onHh : on);
            Check((BuffAnimStaleCore.Decide(on, onHh, hh, listed, current, cb) == D) == want, "truth table m=" + m);
        }

        Console.WriteLine(sFails == 0 ? "buffanimstale selftest: ok" : "buffanimstale selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
