// Offline self-check of the save-load deferred catch-up (docs/418 §4.1): a held object's alarm, parked at the hold and restored
// at page-in with CloudedCore.CslAlarmLeftH (+ CslDueAtT0 -> CatchUpAlarm.AtOff), replays exactly the steps vanilla would have
// fired from the save clock: N days give N steps (not 1, not N+1). The fake manager follows CloudedCensusTest's RunFake.
using System;
using System.Collections.Generic;
using Ts3Fixes;

static class CslDeferredCatchUpTest
{
    static int sFail;
    static void Check(bool ok, string what) { if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    sealed class Fake { public string Key; public double Left, Period, ChainH; public bool AtOff; }

    // vH = saved fire - save clock (h), dt = now - save clock (h). chainH > 0: a one-shot that sets the next one chainH after it fires.
    static int Replay(double vH, double periodH, double dtH, double chainH, List<string> order)
    {
        List<Fake> live = new List<Fake>();
        Fake f0 = new Fake(); f0.Key = "a0"; f0.Period = periodH; f0.ChainH = chainH;
        f0.Left = CloudedCore.CslAlarmLeftH(vH, periodH, dtH); f0.AtOff = CloudedCore.CslDueAtT0(vH, periodH);
        live.Add(f0);
        int n = 0;
        CloudedCore.CatchUpSnapshot snap = delegate
        {
            List<CloudedCore.CatchUpAlarm> l = new List<CloudedCore.CatchUpAlarm>();
            foreach (Fake f in live) { CloudedCore.CatchUpAlarm a = new CloudedCore.CatchUpAlarm(); a.Key = f.Key; a.Name = f.Key; a.LeftH = f.Left; a.PeriodH = f.Period; a.Allowed = true; a.AtOff = f.AtOff; l.Add(a); }
            return l;
        };
        CloudedCore.CatchUpFire fire = delegate(CloudedCore.CatchUpAlarm a)
        {
            order.Add(a.Next.ToString("F0"));
            Fake f = live.Find(delegate(Fake x) { return x.Key == (string)a.Key; });
            if (f == null || f.Period > 0) return;
            live.Remove(f);
            if (f.ChainH > 0) { Fake g = new Fake(); g.Key = "a" + (++n); g.Left = f.ChainH; g.ChainH = f.ChainH; live.Add(g); }   // set at the fire: counts its length
        };
        bool capped; Dictionary<object, double> sh = new Dictionary<object, double>();
        return CloudedCore.CatchUpRun(snap, fire, dtH, 1000, sh, out capped);
    }

    // vanilla: fires at v0 = max(vH, 0) (due at or before the save = fired by the first Simulate after the load), then every step
    static int Vanilla(double vH, double stepH, double dtH)
    {
        double t = Math.Max(vH, 0); int c = 0;
        while (t <= dtH) { c++; if (stepH <= 0) break; t += stepH; }
        return c;
    }

    static void Main()
    {
        List<string> o = new List<string>();
        for (int N = 1; N <= 5; N++)
        {
            // plant growth: daily (AddAlarmDay), saved fire 9 h after the save; dt N whole days
            o.Clear(); int got = Replay(9, 24, 24 * N, 0, o);
            Check(got == N, "plant daily vH 9 dt " + (24 * N) + ": " + got + " steps, want " + N + " (" + string.Join(",", o.ToArray()) + ")");
            if (N == 2) Check(string.Join(",", o.ToArray()) == "9,33", "plant fires at the saved hour: " + string.Join(",", o.ToArray()));
            // spoil: one-shot chain, 8 h after the save then every 8 h
            o.Clear(); got = Replay(8, 0, 8 * N, 8, o);
            Check(got == N, "spoil chain dt " + (8 * N) + ": " + got + " want " + N);
            // honey: 5 h repeating
            o.Clear(); got = Replay(5, 5, 5 * N, 0, o);
            Check(got == N, "honey 5 h dt " + (5 * N) + ": " + got + " want " + N);
            // nectar: daily, saved fire a whole day after the save (its fire at the save moment was already made)
            o.Clear(); got = Replay(24, 24, 24 * N, 0, o);
            Check(got == N, "nectar daily vH 24 dt " + (24 * N) + ": " + got + " want " + N);
            // the edge: a daily alarm due exactly at the save moment (or before it) fires at virtual 0, then daily: N steps in 24N - 1
            o.Clear(); got = Replay(0, 24, 24 * N - 1, 0, o);
            Check(got == N && o[0] == "0", "daily due at the save, dt " + (24 * N - 1) + ": " + got + " want " + N + " first " + (o.Count > 0 ? o[0] : "-"));
            o.Clear(); got = Replay(-3, 24, 24 * N - 1, 0, o);
            Check(got == N, "daily due before the save, dt " + (24 * N - 1) + ": " + got + " want " + N);
            o.Clear(); got = Replay(-2, 0, 24 * N, 0, o);
            Check(got == 1 && o[0] == "0", "one-shot due before the save fires once at 0: " + got);
        }
        // grid: replay == vanilla, restored time left never < 0
        double[] vs = { -5, 0, 0.5, 3, 9, 23.5, 24, 30 }; double[] ps = { 0, 5, 24, 168 }; double[] ds = { 1, 9, 24, 47, 48, 49, 100, 169 };
        int grid = 0;
        foreach (double p in ps) foreach (double v in vs) foreach (double d in ds)
        {
            if (p > 0 && v > p) continue;   // a saved repeating alarm is due within one period of the save
            double left = CloudedCore.CslAlarmLeftH(v, p, d);
            Check(left >= 0, "leftH >= 0: v " + v + " p " + p + " dt " + d + " -> " + left);
            o.Clear(); int got = Replay(v, p, d, 0, o); int want = Vanilla(v, p, d);
            Check(got == want, "grid v " + v + " p " + p + " dt " + d + ": " + got + " want " + want + " (" + string.Join(",", o.ToArray()) + ")");
            grid++;
        }
        // not due yet: a day alarm keeps its saved fire; a non-day one sits at virtual vH (> dt, not fired; CatchUpShifts moves it to vanilla's)
        Check(Math.Abs(CloudedCore.CslAlarmLeftH(30, 0, 10) - 30) < 1e-9 && Math.Abs(CloudedCore.CslAlarmLeftH(20, 24, 10) - 10) < 1e-9, "not due yet: virtual fire at vH");
        {
            CloudedCore.CatchUpSnapshot one = delegate
            {
                List<CloudedCore.CatchUpAlarm> l = new List<CloudedCore.CatchUpAlarm>();
                CloudedCore.CatchUpAlarm a = new CloudedCore.CatchUpAlarm(); a.Key = "x"; a.Allowed = true; a.LeftH = CloudedCore.CslAlarmLeftH(30, 0, 10); l.Add(a);
                return l;
            };
            bool capped; Dictionary<object, double> sh = new Dictionary<object, double>();
            int f = CloudedCore.CatchUpRun(one, delegate(CloudedCore.CatchUpAlarm a) { }, 10, 100, sh, out capped);
            Check(f == 0 && sh.ContainsKey("x") && Math.Abs(sh["x"] + 10) < 1e-9, "not-due one-shot moved back to its saved fire (now + 20)");
        }
        Check(CloudedCore.CslDueAtT0(0, 24) && CloudedCore.CslDueAtT0(-1, 24) && !CloudedCore.CslDueAtT0(24, 24) && !CloudedCore.CslDueAtT0(0, 5) && !CloudedCore.CslDueAtT0(0, 0), "due at T0 = whole-day and vH <= 0 only");
        // the born-lot rule is unchanged: an alarm set at off whose phase lands on off fires a period later
        Check(Math.Abs(CloudedCore.CatchUpFirst(20, 24, 0, 52) - 24) < 1e-9 && Math.Abs(CloudedCore.CatchUpFirst(20, 24, 0, 52, true) - 0) < 1e-9, "CatchUpFirst: atOff only moves the exact-phase case");
        // T0: the save clock wins over the born clock and day 0
        Check(CloudedCore.CatchUpT0(500, 100, 10) == 500 && CloudedCore.CatchUpT0(-1, 100, 10) == 100 && CloudedCore.CatchUpT0(-1, -1, 10) == 30, "CatchUpT0 order: save clock, born clock, day 0 3:00");
        if (sFail > 0) { Console.WriteLine(sFail + " FAIL"); Environment.Exit(1); }
        Console.WriteLine("csldeferredcatchup ok (" + grid + " grid cases)");
    }
}
