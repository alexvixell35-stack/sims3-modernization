// Offline self-check of the far sidecar world block and the world-history ring (mods/ts3fixes/src/FarSidecarCore.cs,
// docs/343 §3, §8, §12 items 1-2; docs/358 §10): line form, sort order, same bytes for any insertion order, household
// refusal, ring cap, CRC-32, read-back of W / K / H.
using System;
using System.Collections.Generic;
using Ts3Fixes;

static class FarSidecarTest
{
    static int fails;
    static void Check(bool ok, string what) { if (!ok) { fails++; Console.WriteLine("FAIL " + what); } }

    static FarSidecarCore.Block Mk(bool reversed)
    {
        FarSidecarCore.Block b = new FarSidecarCore.Block();
        b.World = "Sunset_Valley"; b.Ticks = 1834200; b.Sims = 212; b.Seed = 0x9c41d2e07b53a611UL; b.MvFs = 1; b.MvFo = 1;
        if (!reversed)
        {
            FarSidecarCore.Key(b, "parkEdgeM", 200, "default"); FarSidecarCore.Key(b, "nearEdgeM", 150, "default");
            FarSidecarCore.History(b);
            FarSidecarCore.Event(b, 1834100, 6493412208435789842UL, 1, "FarLight", "FarParked", false);
            FarSidecarCore.Event(b, 1834150, 77, 2, "FarParked", "FarLight", false);
            FarSidecarCore.Event(b, 1834150, 12, 1, "FarLight", "FarParked", false);
        }
        else
        {
            FarSidecarCore.Event(b, 1834150, 12, 1, "FarLight", "FarParked", false);
            FarSidecarCore.Event(b, 1834150, 77, 2, "FarParked", "FarLight", false);
            FarSidecarCore.Event(b, 1834100, 6493412208435789842UL, 1, "FarLight", "FarParked", false);
            FarSidecarCore.History(b);
            FarSidecarCore.Key(b, "nearEdgeM", 150, "default"); FarSidecarCore.Key(b, "parkEdgeM", 200, "default");
        }
        return b;
    }

    static int Main()
    {
        FarSidecarCore.Reset();
        Check(FarSidecarCore.Crc(0, "123456789") == 0xcbf43926u, "CRC-32 check value");

        // ring: change-only, lookup, cap
        Check(FarSidecarCore.HistAdd(100, FarSidecarCore.HSeason, 1, "Spring") && !FarSidecarCore.HistAdd(200, FarSidecarCore.HSeason, 1, "Spring") && FarSidecarCore.HistCount == 1, "ring: an entry only when the value changes");
        FarSidecarCore.HistAdd(100, FarSidecarCore.HTemp, 68, null); FarSidecarCore.HistAdd(300, FarSidecarCore.HTemp, 41, null); FarSidecarCore.HistAdd(250, FarSidecarCore.HWeather, 2, "Rain");
        int v;
        Check(FarSidecarCore.HistAt(FarSidecarCore.HTemp, 299, out v) && v == 68 && FarSidecarCore.HistAt(FarSidecarCore.HTemp, 300, out v) && v == 41 && !FarSidecarCore.HistAt(FarSidecarCore.HTemp, 99, out v) && !FarSidecarCore.HistAt(FarSidecarCore.HHoliday, 500, out v), "ring: value of a kind at a tick");

        // block: exact lines, order, n
        List<string> a = FarSidecarCore.Lines(Mk(false)), r = FarSidecarCore.Lines(Mk(true));
        Check(a.Count == 10 && a[0] == "{\"t\":\"W\",\"w\":\"Sunset_Valley\",\"ticks\":\"1834200\",\"sims\":212,\"seed\":\"9c41d2e07b53a611\",\"mv\":{\"fs\":1,\"fo\":1,\"lz\":0},\"n\":9}", "W line as docs/343 3.4");
        Check(a[1] == "{\"t\":\"K\",\"k\":\"nearEdgeM\",\"v\":150,\"src\":\"default\"}" && a[2].Contains("parkEdgeM"), "K lines by key");
        Check(a[3] == "{\"t\":\"H\",\"ticks\":\"100\",\"k\":\"season\",\"v\":\"Spring\"}" && a[4] == "{\"t\":\"H\",\"ticks\":\"100\",\"k\":\"temp\",\"v\":68}" && a[5].Contains("\"weather\"") && a[6].Contains("\"300\""), "H lines by (ticks, kind), enums by name");
        Check(a[7] == "{\"t\":\"E\",\"ticks\":\"1834100\",\"id\":\"6493412208435789842\",\"ti\":1,\"from\":\"FarLight\",\"to\":\"FarParked\",\"lot\":\"6493412208435789842\"}" && a[8].Contains("\"id\":\"12\"") && a[9].Contains("\"id\":\"77\""), "E lines by (ticks, id, ti), ids as decimal strings");
        bool same = a.Count == r.Count;
        for (int i = 0; same && i < a.Count; i++) same = a[i] == r[i];
        Check(same && FarSidecarCore.Crc(a) == FarSidecarCore.Crc(r) && FarSidecarCore.Blocks == 2, "the same content in another insertion order gives the same bytes");
        Check(FarSidecarCore.ZLine(a) == "{\"t\":\"Z\",\"lines\":10,\"crc\":\"" + FarSidecarCore.Crc(a).ToString("x8") + "\"}" && FarSidecarCore.LastLines == 10 && FarSidecarCore.LastCrc == FarSidecarCore.Crc(a), "Z line");
        foreach (string l in a) Check(l.Length <= FarSidecarCore.kLineMax && l.IndexOf('\n') < 0, "line cap, one line");

        // household refusal, escapes, line cap, event cap
        FarSidecarCore.Block b = new FarSidecarCore.Block();
        Check(!FarSidecarCore.Event(b, 5, 9, 1, "FarLight", "FarParked", true) && FarSidecarCore.HouseholdRefused == 1 && FarSidecarCore.Lines(b).Count == 1, "a household lot's line is refused and counted");
        b = new FarSidecarCore.Block(); b.World = "A\"b\\cé";
        FarSidecarCore.HistClear();
        Check(FarSidecarCore.Lines(b)[0].StartsWith("{\"t\":\"W\",\"w\":\"A\\\"b\\\\c\\u00e9\","), "names: ASCII only, quotes and backslashes escaped");
        Check(!FarSidecarCore.Key(b, new string('k', 5000), 1, "x") && FarSidecarCore.LineTooLong == 1, "a line over 4096 bytes is refused");
        b = new FarSidecarCore.Block();
        for (int i = 0; i < FarSidecarCore.kEventMax + 40; i++) FarSidecarCore.Event(b, i, 5, i, "FarLight", "FarParked", false);
        List<string> capped = FarSidecarCore.Lines(b);
        Check(capped.Count == 1 + FarSidecarCore.kEventMax && capped[1].Contains("\"ticks\":\"40\"") && capped[0].EndsWith("\"n\":" + FarSidecarCore.kEventMax + "}"), "event cap: the newest " + FarSidecarCore.kEventMax + " lines");

        // read-back: W, K, H; then the same lines again
        string world; long ticks; int sims, mvFo, n; ulong seed; string k;
        Check(FarSidecarCore.ReadW(a[0], out world, out ticks, out sims, out seed, out mvFo, out n) && world == "Sunset_Valley" && ticks == 1834200 && sims == 212 && seed == 0x9c41d2e07b53a611UL && mvFo == 1 && n == 9, "read W");
        Check(FarSidecarCore.ReadK(a[2], out k, out v) && k == "parkEdgeM" && v == 200 && !FarSidecarCore.ReadK(a[0], out k, out v) && !FarSidecarCore.ReadW(a[1], out world, out ticks, out sims, out seed, out mvFo, out n) && !FarSidecarCore.ReadW(a[0].Substring(0, 60), out world, out ticks, out sims, out seed, out mvFo, out n), "read K; other and truncated lines refused");
        string[][] names = { new string[] { "Summer", "Spring" }, new string[] { "Sun", "Hail", "Rain" }, null, null };
        FarSidecarCore.HistClear();
        for (int i = 3; i <= 6; i++) Check(FarSidecarCore.ReadH(a[i], names), "read H " + i);
        Check(FarSidecarCore.HistCount == 4 && FarSidecarCore.HistAt(FarSidecarCore.HSeason, 150, out v) && v == 1 && FarSidecarCore.HistAt(FarSidecarCore.HWeather, 260, out v) && v == 2 && !FarSidecarCore.ReadH(a[7], names), "ring restored from H lines; an E line is not an H line");
        List<string> again = FarSidecarCore.Lines(Mk(false));
        same = again.Count == a.Count;
        for (int i = 0; same && i < a.Count; i++) same = a[i] == again[i];
        Check(same, "round trip: lines out, ring in, the same lines out");

        FarSidecarCore.HistClear();
        { int f; Check(FarSidecarCore.HistAdd(100, FarSidecarCore.HFrost, 35, null) && !FarSidecarCore.HistAdd(200, FarSidecarCore.HFrost, 35, null) && FarSidecarCore.HistAt(FarSidecarCore.HFrost, 250, out f) && f == 35, "ring: frost (FO-7) kept on change only"); }
        FarSidecarCore.HistClear();
        for (int i = 0; i < FarSidecarCore.kHistMax + 100; i++) FarSidecarCore.HistAdd(i, FarSidecarCore.HTemp, i, null);
        Check(FarSidecarCore.HistCount == FarSidecarCore.kHistMax && FarSidecarCore.HistDropped == 100 && !FarSidecarCore.HistAt(FarSidecarCore.HTemp, 99, out v) && FarSidecarCore.HistAt(FarSidecarCore.HTemp, 100, out v) && v == 100, "ring cap: the oldest entries go");
        FarSidecarCore.Reset();
        Check(FarSidecarCore.HistCount == 0 && FarSidecarCore.Blocks == 0, "reset: sizes 0");
        Console.WriteLine(fails == 0 ? "farsidecar selftest: ok" : "farsidecar selftest: " + fails + " failed");
        return fails == 0 ? 0 : 1;
    }
}
