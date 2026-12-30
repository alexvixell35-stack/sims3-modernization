// Usage: node tools/selftest/eggstate/run.ts  (compiles this with mods/ts3agent/src/plugin/EggStateCore.cs)
// Offline self-check of the egg hatch-state judge: equal passes, time fields may advance by the elapsed sim time only,
// a countdown may only fall, anything else must be equal, a missing egg or field is a problem. Exit code 1 on failure.
using System;
using System.Collections.Generic;
using Ts3Agent;

static class EggStateTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL: " + what); } }

    static EggField F(string n, string t, long ticks, bool isTicks) { return new EggField { Name = n, Text = t, Kind = EggStateCore.KindOf(n), Ticks = ticks, IsTicks = isTicks }; }
    static Dictionary<string, List<EggField>> Eggs(params EggField[] fs) { Dictionary<string, List<EggField>> d = new Dictionary<string, List<EggField>>(); d["7"] = new List<EggField>(fs); return d; }
    static int N(Dictionary<string, List<EggField>> b, Dictionary<string, List<EggField>> a, long el) { return EggStateCore.Judge(b, a, el, 10).Count; }

    static int Main()
    {
        Check(EggStateCore.KindOf("mHatchAlarm") == 0, "alarm is Eq");
        Check(EggStateCore.KindOf("mTimeLeft") == 2, "left is Dec");
        Check(EggStateCore.KindOf("mRemainingTime") == 2, "remaining is Dec");
        Check(EggStateCore.KindOf("mAge") == 1, "age is Adv");
        Check(EggStateCore.KindOf("mHatched") == 0, "plain flag is Eq");
        Check(EggStateCore.KindOf(null) == 0, "null name is Eq");

        Check(N(Eggs(F("mHatchAlarm", "alarm:0", 0, false)), Eggs(F("mHatchAlarm", "alarm:0", 0, false)), 500) == 0, "equal state passes");
        Check(N(Eggs(F("mHatchAlarm", "alarm:0", 0, false)), Eggs(F("mHatchAlarm", "alarm:1", 0, false)), 500) == 1, "alarm appeared is a problem");
        Check(N(Eggs(F("mTimeLeft", "100", 100, true)), Eggs(F("mTimeLeft", "70", 70, true)), 30) == 0, "countdown fell by exactly the elapsed time");
        Check(N(Eggs(F("mTimeLeft", "100", 100, true)), Eggs(F("mTimeLeft", "100", 100, true)), 30) == 0, "countdown unchanged is fine (no time passed on it)");
        Check(N(Eggs(F("mTimeLeft", "100", 100, true)), Eggs(F("mTimeLeft", "100", 100, true)), 0) == 0, "no elapsed time, unchanged");
        Check(N(Eggs(F("mTimeLeft", "100", 100, true)), Eggs(F("mTimeLeft", "20", 20, true)), 30) == 1, "countdown fell more than elapsed");
        Check(N(Eggs(F("mTimeLeft", "100", 100, true)), Eggs(F("mTimeLeft", "110", 110, true)), 30) == 1, "countdown rose");
        Check(N(Eggs(F("mAge", "5", 5, true)), Eggs(F("mAge", "35", 35, true)), 30) == 0, "age advanced by the elapsed time");
        Check(N(Eggs(F("mAge", "5", 5, true)), Eggs(F("mAge", "3", 3, true)), 30) == 1, "age went backwards");
        Check(N(Eggs(F("mAge", "5", 5, true)), Eggs(F("mAge", "90", 90, true)), 30) == 1, "age jumped past elapsed");
        Check(N(Eggs(F("mAge", "5", 5, false)), Eggs(F("mAge", "900", 900, false)), 30) == 0, "unit-unknown number only by direction");
        Check(N(Eggs(F("mAge", "5", 5, false)), Eggs(F("mAge", "4", 4, false)), 30) == 1, "unit-unknown number backwards");
        Check(EggStateCore.Judge(Eggs(F("a", "1", 1, false)), new Dictionary<string, List<EggField>>(), 0, 0).Count == 1, "egg gone");
        Check(N(Eggs(F("a", "1", 1, false)), Eggs(F("b", "1", 1, false)), 0) == 1, "field gone");
        Check(N(Eggs(F("mTimeLeft", "100", 100, true)), Eggs(F("mTimeLeft", "65", 65, true)), 30) == 0, "within tolerance (35 <= 30 + 10)");
        Check(N(Eggs(F("mTimeLeft", "100", 100, true)), Eggs(F("mTimeLeft", "55", 55, true)), 30) == 1, "past tolerance (45 > 40)");
        Console.WriteLine(sFails == 0 ? "OK eggstate" : "eggstate FAILED " + sFails);
        return sFails == 0 ? 0 : 1;
    }
}
