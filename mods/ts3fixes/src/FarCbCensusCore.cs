using System;

namespace Ts3Fixes
{
    // Game-independent rules of the far child / beeper census (FarCbCensus.cs, docs/1041 §16). Checked offline by
    // tools/selftest/farcbcensus. Census only: nothing here changes what the game does.
    public static class FarCbCensusCore
    {
        public const double kMinDays = 0.05;   // a grade read closer than this to the first one says nothing about drift

        public struct DriftSum { public int N; public double Signed, Abs; }

        // School grade drift of one live child between two census calls, as performance points per sim day.
        // mutant: ["drift: short gaps counted","if (!(dd >= kMinDays)) return false;","if (!(dd >= 0)) return false;"]
        public static bool Drift(double prevPerf, double prevDay, double perf, double day, ref DriftSum s)
        {
            double dd = day - prevDay;
            if (!(dd >= kMinDays)) return false;   // also NaN and a clock that went back
            double r = (perf - prevPerf) / dd;
            s.N++; s.Signed += r; s.Abs += Math.Abs(r);
            return true;
        }

        public static double Mean(double sum, int n) { return n <= 0 ? 0 : sum / n; }

        // Fire-without-Sim list (docs/1041 B4, C1) as FhsCbName prints a delegate (declaring type + method):
        // LawEnforcement.ReportsCallback, and the school's three work-day handlers. School overrides all three
        // (School.il 1.69 [verified]) and EA binds them with ldvirtftn, so the delegate reports School.<name>; a subclass
        // override (NRaas) reports its own type. So for a School owner only the method name counts.
        // mutant: ["nosim: owner ignored","if (!schoolOwner || cb == null) return false;","if (cb == null) return false;"]
        public static bool NoSim(string cb, bool schoolOwner)
        {
            if (cb == "LawEnforcement.ReportsCallback") return true;
            if (!schoolOwner || cb == null) return false;
            int dot = cb.LastIndexOf('.');
            string m = dot < 0 ? cb : cb.Substring(dot + 1);
            return m == "RegularWorkDayTwoHourBeforeStartAlarmHandler" || m == "RegularWorkDayStartAlarmHandler" || m == "RegularWorkDayEndAlarmHandler";
        }

        // Microsecond sums in int counter slots: saturate instead of wrapping; a negative step (clock reset) adds nothing.
        public static int AddSat(int sum, long add)
        {
            if (add <= 0) return sum;
            long r = (long)sum + add;
            return r > int.MaxValue ? int.MaxValue : (int)r;
        }

        // ms of work per real second since the first measured frame.
        public static double MsPerS(long us, long elapsedUs) { return elapsedUs <= 0 ? 0 : us * 1000.0 / elapsedUs; }

        // The census as ts3native.log lines. DiagLine (UserDiag.cs) keeps kLogMax characters of a line, and the one-line census with
        // its top-8 alarm names ran past that: far-cb-census 12-22 logged it cut inside the names, without its grade and cost parts.
        // So the first line is the census without the names (head ends with " top", tail starts with " | grade"), and the names follow
        // in "farcbcensus: top" lines of at most kLogMax characters. The op's answer stays the one whole line.
        public const int kLogMax = 470;
        const string kTopHead = "farcbcensus: top";
        // mutant: ["census log: names kept in the first line","r.Add(head + tail);","r.Add(head + \" \" + string.Join(\" \", top.ToArray()) + tail);"]
        // mutant: ["census log: a top line runs past the cap","l.Length > kTopHead.Length && l.Length + 1 + t.Length > kLogMax","false"]
        // mutant: ["census log: last top line lost","if (l.Length > kTopHead.Length) r.Add(l);",""]
        public static System.Collections.Generic.List<string> LogLines(string head, string tail, System.Collections.Generic.List<string> top)
        {
            System.Collections.Generic.List<string> r = new System.Collections.Generic.List<string>();
            r.Add(head + tail);
            string l = kTopHead;
            foreach (string t in top)
            {
                if (l.Length > kTopHead.Length && l.Length + 1 + t.Length > kLogMax) { r.Add(l); l = kTopHead; }
                l += " " + t;
            }
            if (l.Length > kTopHead.Length) r.Add(l);
            return r;
        }
    }
}
