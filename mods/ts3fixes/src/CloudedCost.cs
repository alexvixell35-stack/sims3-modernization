using System.Collections.Generic;

namespace Ts3Fixes
{
    // docs/389 R2: light cost lines for the clouded scans (S2). Per-frame / per-second pollers add to a per-step sum; one summary
    // line per step per 60 s, at most 200 lines per step per session:
    // "clouded: cost <step> lot=0x0 n=<objects> cmp=<compares> icalls=<n> us=<n> calls=<runs> skipped=<skips>"
    // Only reached from code that already runs with clouding live (CbStep and what it calls); Log is a no-op otherwise.
    public static partial class Fixes
    {
        sealed class CxRec { public long Calls, Skips, N, Cmp, Icalls, Us, Starts, Floors, FloorSliced, FloorWhole, FloorReadSliced; public int Lines; }   // FloorSliced / FloorWhole: docs/370 §154; FloorReadSliced: §155 (stream read sliced)
        static readonly Dictionary<string, CxRec> sCx = new Dictionary<string, CxRec>();
        static long sCxNext;
        const int kCxMaxLines = 200;

        static CxRec Cx(string step) { CxRec r; if (!sCx.TryGetValue(step, out r)) sCx[step] = r = new CxRec(); return r; }
        static void CxSkip(string step) { Cx(step).Skips++; }
        static void CxStart(string step, bool floor) { CxRec r = Cx(step); r.Starts++; if (floor) r.Floors++; }   // CloudedCore.SlackGo starts
        static void CxAdd(string step, long n, long cmp, long icalls, long us) { CxRec r = Cx(step); r.Calls++; r.N += n; r.Cmp += cmp; r.Icalls += icalls; r.Us += us; }

        // once a frame from CbStep: the summaries when 60 s passed
        static void CxTick(long nowUs)
        {
            if (nowUs < sCxNext) return;
            bool first = sCxNext == 0;
            sCxNext = nowUs + 60000000;
            if (first) return;
            foreach (KeyValuePair<string, CxRec> kv in sCx)
            {
                CxRec r = kv.Value;
                if (r.Calls + r.Skips + r.Starts + r.FloorSliced + r.FloorWhole + r.FloorReadSliced == 0) continue;
                string slack = kv.Key == "fill" || kv.Key == "preload" ? " started=" + r.Starts + " floor-started=" + r.Floors + " floor-lots-per-min=" + CloudedCore.kSlackFloorLotsPerMin
                    + " floor-sliced=" + r.FloorSliced + " floor-whole=" + r.FloorWhole + " floor-read-sliced=" + r.FloorReadSliced : "";
                if (r.Lines < kCxMaxLines) { r.Lines++; CloudedIc.Log(CxLine(kv.Key, 0, r.N, r.Cmp, r.Icalls, r.Us) + " calls=" + r.Calls + " skipped=" + r.Skips + slack); }
                r.Calls = r.Skips = r.N = r.Cmp = r.Icalls = r.Us = r.Starts = r.Floors = r.FloorSliced = r.FloorWhole = r.FloorReadSliced = 0;
            }
        }

        // one line for one lot's step (per page-in), same cap
        static void CxLot(string step, ulong lot, long n, long cmp, long icalls, long us)
        {
            CxRec r = Cx(step + "/lot");
            if (r.Lines >= kCxMaxLines) return;
            r.Lines++;
            CloudedIc.Log(CxLine(step, lot, n, cmp, icalls, us));
        }

        static string CxLine(string step, ulong lot, long n, long cmp, long icalls, long us)
        {
            return "clouded: cost " + step + " lot=0x" + lot.ToString("X") + " n=" + n + " cmp=" + cmp + " icalls=" + icalls + " us=" + us;
        }

        static void CxReset() { sCx.Clear(); sCxNext = 0; }
    }
}
