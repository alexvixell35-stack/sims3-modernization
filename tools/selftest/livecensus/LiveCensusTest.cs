using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline self-check of LiveCensusCore (docs/1002 §4): sample sums and peaks, peak hours, first arrival per stay,
// ratio rule, end line.
static class LiveCensusTest
{
    static int sFail;
    static void Eq(string what, object want, object got)
    {
        if (!Equals(want, got)) { sFail++; Console.WriteLine("FAIL " + what + ": want " + want + " got " + got); }
    }

    static List<ulong> L(params ulong[] a) { return new List<ulong>(a); }

    static int Main()
    {
        Eq("peak 11.99", false, LiveCensusCore.PeakHour(11.99f));
        Eq("peak 12", true, LiveCensusCore.PeakHour(12f));
        Eq("peak 13.9", true, LiveCensusCore.PeakHour(13.9f));
        Eq("peak 14", false, LiveCensusCore.PeakHour(14f));
        Eq("peak 17.9", false, LiveCensusCore.PeakHour(17.9f));
        Eq("peak 18", true, LiveCensusCore.PeakHour(18f));
        Eq("peak 19.9", true, LiveCensusCore.PeakHour(19.9f));
        Eq("peak 20", false, LiveCensusCore.PeakHour(20f));

        LiveCensusCore c = new LiveCensusCore();
        c.Sample(4, 1, 30, 5, false, 9);
        c.Sample(6, 3, 34, 7, true, 8);
        c.Sample(2, 0, 32, 6, true, 4);
        Eq("samples", 3L, c.K[LiveCensusCore.Samples]);
        Eq("near sum", 12L, c.K[LiveCensusCore.Near]);
        Eq("near peak", 6L, c.K[LiveCensusCore.NearPeak]);
        Eq("street peak", 3L, c.K[LiveCensusCore.StreetPeak]);
        Eq("venue only at peak", 12L, c.K[LiveCensusCore.Venue]);
        Eq("venue samples", 2L, c.K[LiveCensusCore.VenueSamples]);
        Eq("actors", 96L, c.K[LiveCensusCore.Actors]);
        Eq("far", 18L, c.K[LiveCensusCore.FarHeld]);

        Eq("arrive first", 2, c.PollArrivals(L(5, 3, 3)));
        Eq("stay counts once", 0, c.PollArrivals(L(3, 5)));
        Eq("one new", 1, c.PollArrivals(L(5, 9)));
        Eq("left and back", 1, c.PollArrivals(L(3, 5, 9)));
        Eq("arrivals sum", 4L, c.K[LiveCensusCore.Arrivals]);
        Eq("empty", 0, c.PollArrivals(L()));
        Eq("after empty", 1, c.PollArrivals(L(9)));
        Eq("visits apart", 1, c.PollVisits(L(9)));
        Eq("visit sum", 1L, c.K[LiveCensusCore.VisitStarts]);

        Eq("mean", 4.0, LiveCensusCore.Mean(12, 3));
        Eq("mean 0", 0.0, LiveCensusCore.Mean(12, 0));
        Eq("perday", 2.5, LiveCensusCore.PerDay(5, 2.0));
        Eq("perday 0", 0.0, LiveCensusCore.PerDay(5, 0.0));
        Eq("ratio at bar", true, LiveCensusCore.RatioOk(9.0, 10.0, 0.9));
        Eq("ratio below", false, LiveCensusCore.RatioOk(8.99, 10.0, 0.9));
        Eq("ratio off 0", true, LiveCensusCore.RatioOk(0.0, 0.0, 0.9));

        string line = c.Line("end", 2.0);
        Eq("line", "livecensus end: days 2.00 samples 3 near 4.00 nearPeak 6 street 1.33 streetPeak 3 arrivals 5 arrivalsPerDay 2.50 visitStarts 1 visitsPerDay 0.50 venue 6.00 venueSamples 2 actors 32.00 farHeld 6.00", line);
        Eq("hour line starts as every other", "livecensus hour: days 2.00 samples 3 near 4.00 ", c.Line("hour", 2.0).Substring(0, 47));
        c.Reset();
        Eq("reset", 0L, c.K[LiveCensusCore.Samples]);
        Eq("reset sets", 1, c.PollArrivals(L(9)));

        Console.WriteLine(sFail == 0 ? "livecensus selftest: PASS" : "livecensus selftest: FAIL " + sFail);
        return sFail == 0 ? 0 : 1;
    }
}
