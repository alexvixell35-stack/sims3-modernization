// Offline self-check of the far child / beeper census rules (mods/ts3fixes/src/FarCbCensusCore.cs, docs/1041 §16).
using System;
using Ts3Fixes;

static class FarCbCensusTest
{
    static int fails, n;
    static void Check(bool ok, string what) { n++; if (!ok) { fails++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        FarCbCensusCore.DriftSum s = new FarCbCensusCore.DriftSum();
        Check(!FarCbCensusCore.Drift(10, 1.0, 20, 1.04, ref s) && s.N == 0, "gap under 0.05 day: not counted");
        Check(!FarCbCensusCore.Drift(10, 2.0, 20, 1.0, ref s) && s.N == 0, "clock went back: not counted");
        Check(!FarCbCensusCore.Drift(10, double.NaN, 20, 1.0, ref s) && s.N == 0, "NaN day: not counted");
        Check(FarCbCensusCore.Drift(10, 1.0, 20, 1.05, ref s) && s.N == 1, "gap of exactly 0.05 day counts");
        s = new FarCbCensusCore.DriftSum();
        FarCbCensusCore.Drift(10, 1, 14, 3, ref s);    // +2 / day
        FarCbCensusCore.Drift(50, 1, 44, 3, ref s);    // -3 / day
        Check(s.N == 2 && Math.Abs(s.Signed + 1) < 1e-9 && Math.Abs(s.Abs - 5) < 1e-9, "signed and absolute sums");
        Check(Math.Abs(FarCbCensusCore.Mean(s.Abs, s.N) - 2.5) < 1e-9 && FarCbCensusCore.Mean(5, 0) == 0, "mean, empty mean 0");

        Check(FarCbCensusCore.NoSim("LawEnforcement.ReportsCallback", false), "reports callback, any owner");
        Check(FarCbCensusCore.NoSim("Occupation.RegularWorkDayTwoHourBeforeStartAlarmHandler", true), "school: two hours before");
        Check(FarCbCensusCore.NoSim("Career.RegularWorkDayStartAlarmHandler", true), "school: start");
        Check(FarCbCensusCore.NoSim("Career.RegularWorkDayEndAlarmHandler", true), "school: end");
        Check(FarCbCensusCore.NoSim("School.RegularWorkDayStartAlarmHandler", true) && FarCbCensusCore.NoSim("School.RegularWorkDayEndAlarmHandler", true)
            && FarCbCensusCore.NoSim("School.RegularWorkDayTwoHourBeforeStartAlarmHandler", true), "school: School's own overrides (ldvirtftn)");
        Check(!FarCbCensusCore.NoSim("School.RegularWorkDayStartAlarmHandler", false), "School name without a School owner wakes");
        Check(!FarCbCensusCore.NoSim("Career.RegularWorkDayStartAlarmHandler", false), "a job's start handler wakes");
        Check(!FarCbCensusCore.NoSim("Career.RegularWorkDayEndAlarmHandler", false), "a job's end handler wakes");
        Check(!FarCbCensusCore.NoSim("Occupation.RegularWorkDayTwoHourBeforeStartAlarmHandler", false), "a job's two hours before wakes");
        Check(!FarCbCensusCore.NoSim("Career.RegularWorkDayHourAfterStartAlarmHandler", true), "hour-after is not on the list");
        Check(!FarCbCensusCore.NoSim("LawEnforcement.RegularWorkDayEndAlarmHandler", false), "cop shift end wakes");
        Check(!FarCbCensusCore.NoSim("lawenforcement.reportscallback", false) && !FarCbCensusCore.NoSim(null, true) && !FarCbCensusCore.NoSim("?", true),
            "exact match only, null and unknown wake");

        Check(FarCbCensusCore.AddSat(5, 7) == 12, "plain add");
        Check(FarCbCensusCore.AddSat(5, -3) == 5 && FarCbCensusCore.AddSat(5, 0) == 5, "negative or zero step adds nothing");
        Check(FarCbCensusCore.AddSat(int.MaxValue - 1, 5) == int.MaxValue && FarCbCensusCore.AddSat(0, long.MaxValue) == int.MaxValue, "saturates");

        Check(Math.Abs(FarCbCensusCore.MsPerS(2000, 1000000) - 2.0) < 1e-9, "2000 us in 1 s = 2 ms/s");
        Check(FarCbCensusCore.MsPerS(2000, 0) == 0 && FarCbCensusCore.MsPerS(2000, -5) == 0, "no elapsed time: 0");

        // LogLines: far-cb-census-bp 12-22 logged the census cut at DiagLine's 470 characters inside the alarm names, so the
        // queue's log check (child= ... | grade children=N n=N perDay=) found no line. Shapes as the Bridgeport run printed them.
        string head = "farcbcensus: child=0 classmate=0 schoolModded=0 daycare=0 service=0 | career medical=2 law=2 pageRunning=0 | wake hhKids=0 classmatePool=0 homeSchoolDaily=0 | alarms24h noSim=0 wake=48 top";
        string tail = " | grade children=11 n=11 perDay=-0.012 absPerDay=0.030 days=3.84 | cost frames=123456 ft4=0.120 fctick=0.050 fhsdue=0.010 settle(in fctick)=0.004 ms/s settles=1234 held mean=31.6 max=44 | reflect failed=0";
        System.Collections.Generic.List<string> top = new System.Collections.Generic.List<string>(new string[] {
            "Career.RegularWorkDayFastWalkAlarmHandler=4", "Career.RegularWorkDayHourAfterStartAlarmHandler=4", "Career.RegularWorkDayRunAlarmHandler=4",
            "Career.RegularWorkDayStartAlarmHandler=4", "CelebrityManager.FalselyAccuseCheck=4", "CelebrityManager.ResetCallOverPaparazziCount=4",
            "HealthManager.TimedSicknessCallback=4", "Occupation.RegularWorkDayTwoHourBeforeStartAlarmHandler=4" });
        string whole = head + " " + string.Join(" ", top.ToArray()) + tail;
        System.Text.RegularExpressions.Regex need = new System.Text.RegularExpressions.Regex(@"^farcbcensus: child=[0-9]+ .* \| grade children=[0-9]+ n=[0-9]+ perDay=");
        Check(whole.Length > FarCbCensusCore.kLogMax && !need.IsMatch(whole.Substring(0, FarCbCensusCore.kLogMax)), "the one-line census is cut before its grade part (the 12-22 bug)");
        System.Collections.Generic.List<string> ls = FarCbCensusCore.LogLines(head, tail, top);
        bool fit = true; foreach (string x in ls) fit &= x.Length <= FarCbCensusCore.kLogMax;
        Check(ls.Count >= 2 && fit, "every log line within DiagLine's 470 characters");
        Check(need.IsMatch(ls[0]) && ls[0] == head + tail && ls[0].EndsWith("| reflect failed=0"), "first line: whole census without the names, grade and cost kept");
        string names = "";
        for (int i = 1; i < ls.Count; i++) { Check(ls[i].StartsWith("farcbcensus: top ") && !need.IsMatch(ls[i]), "name line " + i + " is a top line"); names += ls[i].Substring("farcbcensus: top".Length); }
        Check(names == " " + string.Join(" ", top.ToArray()), "every name once, in order");
        System.Collections.Generic.List<string> one = FarCbCensusCore.LogLines(head, tail, new System.Collections.Generic.List<string>());
        Check(one.Count == 1 && one[0] == head + tail, "no names: one line, no empty top line");
        System.Collections.Generic.List<string> big = new System.Collections.Generic.List<string>();
        for (int i = 0; i < 8; i++) big.Add(new string('N', 300) + i + "=1");
        ls = FarCbCensusCore.LogLines(head, tail, big); fit = true; foreach (string x in ls) fit &= x.Length <= FarCbCensusCore.kLogMax;
        Check(ls.Count == 1 + 8 && fit, "long names: one per line, none past the cap");

        Console.WriteLine(fails == 0 ? "farcbcensus: " + n + " checks OK" : "farcbcensus: " + fails + " of " + n + " FAILED");
        return fails == 0 ? 0 : 1;
    }
}
