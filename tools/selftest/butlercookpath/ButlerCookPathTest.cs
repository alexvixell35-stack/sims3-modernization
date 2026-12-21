using System;
using Ts3Fixes;

// Offline self-check of ButlerCookPathCore (docs/2493).
static class ButlerCookPathTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }
    // preparingFood, toddler, shouldStart, food, wanting, eaAttends, eaWouldCook, cookFailed
    static int A(bool p, bool tod, bool start, int food, int want, bool ea, bool eaCook, bool failed)
    { return ButlerCookPathCore.Attend(p, tod, start, food, want, ea, eaCook, failed); }

    static void Main()
    {
        Check(ButlerCookPathCore.UseButlerRules(true, true, false, "ParentsAreStillHome"), "working butler: its rules");
        Check(ButlerCookPathCore.UseButlerRules(true, true, false, "ButlerCook"), "cooking butler: its rules (PrepareFood refuses)");
        Check(!ButlerCookPathCore.UseButlerRules(true, true, false, "LeaveLot`1"), "leaving: EA");
        Check(!ButlerCookPathCore.UseButlerRules(true, true, false, "NPCIsFired"), "fired: EA");
        Check(!ButlerCookPathCore.UseButlerRules(true, true, true, "ParentsAreStillHome"), "exited: EA");
        Check(!ButlerCookPathCore.UseButlerRules(true, false, false, "ParentsHaveLeft"), "babysitter: EA");
        Check(!ButlerCookPathCore.UseButlerRules(false, true, false, "ParentsAreStillHome"), "off: EA");
        Check(ButlerCookPathCore.CanAttend(true, false, false), "EA's yes stays");
        Check(ButlerCookPathCore.CanAttend(false, false, true), "adult at home: butler attends");
        Check(!ButlerCookPathCore.CanAttend(false, true, true), "pet: never");
        Check(!ButlerCookPathCore.CanAttend(false, false, false), "away: no");
        Check(A(false, false, true, 0, 2, false, false, false) == ButlerCookPathCore.kCook, "hungry adults, no food: cook");
        Check(A(false, false, true, 2, 2, false, false, false) == ButlerCookPathCore.kNone, "enough food, adult: nothing");
        Check(A(false, false, true, 0, 2, false, false, true) == ButlerCookPathCore.kNone, "cooldown, adult: no chat");
        Check(A(false, false, false, 0, 0, true, false, false) == ButlerCookPathCore.kEaLonely, "child not hungry enough: EA's lonely branch");
        Check(A(false, false, false, 0, 0, true, true, true) == ButlerCookPathCore.kNone, "child EA would cook for, butler rule says no: nothing");
        Check(A(true, false, true, 0, 2, true, false, false) == ButlerCookPathCore.kEaLonely, "already cooking: no new meal, EA");
        Check(A(false, true, true, 0, 2, true, false, false) == ButlerCookPathCore.kEaLonely, "toddler: not cooked for, EA");
        Console.WriteLine(sFails == 0 ? "butlercookpath selftest: ok" : "butlercookpath selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
