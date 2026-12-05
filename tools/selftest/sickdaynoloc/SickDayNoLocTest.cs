using System;
using Ts3Fixes;

// Offline self-check of SickDayNoLocCore (docs/968).
static class SickDayNoLocTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }
    static bool Near(float a, float b) { return Math.Abs(a - b) < 0.0005f; }

    static void Main()
    {
        // the call: on, has occupation, has workplace, sick or fake, stopped
        Check(SickDayNoLocCore.CallNeedsFix(true, true, false, true, false), "active career, sick call: finished by the hook");
        Check(!SickDayNoLocCore.CallNeedsFix(true, true, true, true, false), "control: rabbit-hole career runs EA's body");
        Check(!SickDayNoLocCore.CallNeedsFix(true, true, false, false, false), "control: unpaid time off runs EA's body");
        Check(!SickDayNoLocCore.CallNeedsFix(true, true, false, true, true), "control: cancelled call / exit reason runs EA's body (which returns)");
        Check(!SickDayNoLocCore.CallNeedsFix(true, false, false, true, false), "control: no occupation runs EA's body (which returns)");
        Check(!SickDayNoLocCore.CallNeedsFix(false, true, false, true, false), "control: switch off");
        // the day end: on, has workplace, EA flag, ours
        Check(SickDayNoLocCore.EndNeedsFix(true, false, false, true), "recorded fake sick day: handled");
        Check(SickDayNoLocCore.EndNeedsFix(true, false, true, false), "EA flag left by a vanilla call: handled");
        Check(!SickDayNoLocCore.EndNeedsFix(true, true, true, false), "control: rabbit-hole career keeps EA's roll");
        Check(!SickDayNoLocCore.EndNeedsFix(true, false, false, false), "control: no fake sick day");
        Check(!SickDayNoLocCore.EndNeedsFix(false, false, true, true), "control: switch off");
        Check(SickDayNoLocCore.Rolls(false, true) && !SickDayNoLocCore.Rolls(true, true) && !SickDayNoLocCore.Rolls(false, false), "EA's roll condition");
        // EA's defaults: base 0.15, trait 0.05, left home 0.1, 0.02 per sick day capped at 0.2
        Check(Near(SickDayNoLocCore.CaughtChance(0.15f, 0.05f, false, false, false, 0.1f, 0, 0.02f, 0.2f), 0.15f), "base chance");
        Check(Near(SickDayNoLocCore.CaughtChance(0.15f, 0.05f, true, false, false, 0.1f, 0, 0.02f, 0.2f), 0.20f), "greater-chance trait");
        Check(Near(SickDayNoLocCore.CaughtChance(0.15f, 0.05f, false, true, false, 0.1f, 0, 0.02f, 0.2f), 0.10f), "lesser-chance trait");
        Check(Near(SickDayNoLocCore.CaughtChance(0.15f, 0.05f, true, true, false, 0.1f, 0, 0.02f, 0.2f), 0.15f), "both trait lists cancel");
        Check(Near(SickDayNoLocCore.CaughtChance(0.15f, 0.05f, false, false, true, 0.1f, 5, 0.02f, 0.2f), 0.35f), "left home + 5 sick days");
        Check(Near(SickDayNoLocCore.CaughtChance(0.15f, 0.05f, false, false, false, 0.1f, 50, 0.02f, 0.2f), 0.35f), "sick-day part capped");
        Check(Near(SickDayNoLocCore.CaughtChance(0.95f, 0.05f, true, false, true, 0.1f, 50, 0.02f, 0.2f), 1f), "clamped to 1");
        Check(Near(SickDayNoLocCore.CaughtChance(0f, 0.05f, false, true, false, 0.1f, 0, 0.02f, 0.2f), 0f), "clamped to 0");

        if (sFails > 0) { Console.WriteLine("sickdaynoloc selftest: " + sFails + " FAIL"); Environment.Exit(1); }
        Console.WriteLine("sickdaynoloc selftest: ok");
    }
}
