// FO-15 self-check (mods/ts3fixes/src/FarWorldLotCore.cs; docs/358 §17): the census rules for AlarmManager.Global, each
// table with mutations it must catch. The world lot's own exclusion (X9: no record, never parked) is in FarObjTest.cs.
using System;
using Ts3Fixes;

static class FarWorldLotTest
{
    static int fails;
    static void Check(bool ok, string what) { if (!ok) { fails++; Console.WriteLine("FAIL " + what); } }

    // owner 0 null / 1 Sim / 2 live object / 3 other or destroyed, lot 0 none / 1 world lot / 2 real lot
    static string Kinds(Func<int, int, int> f)
    {
        string s = "";
        for (int o = 0; o < 4; o++) for (int l = 0; l < 3; l++) s += f(o, l);
        return s;
    }
    static string Lates(Func<long, long, long, bool> f)
    {
        string s = "";
        foreach (long now in new long[] { 90, 100, 105, 110, 111 }) s += f(100, now, 10) ? "1" : "0";
        return s;
    }
    static string Rates(Func<long, long, long> f) { return f(0, 1440) + "," + f(60, 1440) + "," + f(1440, 1440) + "," + f(2000, 1440); }

    public static int Run()
    {
        const int N = FarWorldLotCore.None, S = FarWorldLotCore.Sim, L = FarWorldLotCore.Lotless, O = FarWorldLotCore.OnLot, X = FarWorldLotCore.Other;
        string want = "" + N + N + N + S + S + S + L + L + O + X + X + X;
        Check(Kinds(FarWorldLotCore.KindOf) == want, "owner kind table");
        Func<int, int, int>[] km = {
            (o, l) => o == 0 ? N : o == 1 ? S : o == 2 ? (l == 0 ? L : O) : X,   // an object on the world lot counted as on a lot
            (o, l) => o == 0 ? L : FarWorldLotCore.KindOf(o, l),                  // no owner counted as lot-less
            (o, l) => o == 3 ? L : FarWorldLotCore.KindOf(o, l),                  // a destroyed owner counted as lot-less
            (o, l) => o == 1 && l != 2 ? L : FarWorldLotCore.KindOf(o, l) };     // a Sim on the street counted as an object
        for (int i = 0; i < km.Length; i++) Check(Kinds(km[i]) != want, "kind mutation " + i + " is caught");

        Check(Lates(FarWorldLotCore.Late) == "00001", "late only past the tolerance");
        Func<long, long, long, bool>[] lm = { (d, n, t) => n - d >= t, (d, n, t) => d < n, (d, n, t) => d - n > t };
        for (int i = 0; i < lm.Length; i++) Check(Lates(lm[i]) != "00001", "late mutation " + i + " is caught");

        Check(Rates(FarWorldLotCore.PerDay) == "0,24,1,0", "fires per day");
        Func<long, long, long>[] rm = { (p, d) => p <= 0 ? 1 : d / p, (p, d) => p <= 0 ? 0 : Math.Max(1, d / p) };
        for (int i = 0; i < rm.Length; i++) Check(Rates(rm[i]) != "0,24,1,0", "rate mutation " + i + " is caught");

        Console.WriteLine(fails == 0 ? "farobj FO-15 (world-lot census rules): all passed" : "farobj FO-15: " + fails + " failed");
        return fails;
    }
}
