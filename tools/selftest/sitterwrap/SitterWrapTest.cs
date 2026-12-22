using System;
using Ts3Fixes;

// Offline self-check of SitterWrapCore (docs/2491). EndTime 23 as shipped, sunrise 6; the rows use a minimum of 3 h
// (the code default; shipped 10 h) because it separates the cases better.
static class SitterWrapTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }
    static float H(int h, bool on) { return SitterWrapCore.LeaveHours(h, 23, 3f, 6f, on); }

    static void Main()
    {
        Check(H(0, false) == 23f && H(3, false) == 20f, "off: EA's wrap (00:00 23 h, 03:00 20 h)");
        Check(H(0, true) == 3f && H(3, true) == 3f && H(5, true) == 3f, "on: before sunrise the minimum");
        Check(H(6, true) == 17f && H(6, false) == 17f, "sunrise: EA's value");
        Check(H(14, true) == 9f && H(14, false) == 9f, "afternoon: until 23:00");
        Check(H(21, true) == 3f && H(23, true) == 3f && H(23, false) == 3f, "late evening: the minimum, as EA");
        Check(SitterWrapCore.LeaveHours(2, 23, 3f, 30f, true) == 21f, "nonsense sunrise after the end time: EA's value");
        for (int h = 0; h < 24; h++) Check(H(h, true) <= H(h, false) && H(h, true) >= 3f, "on never longer than EA, never under the minimum at " + h);
        Console.WriteLine(sFails == 0 ? "sitterwrap selftest: ok" : "sitterwrap selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
