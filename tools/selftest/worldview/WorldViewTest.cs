// Usage: node tools/selftest/worldview/run.ts  (compiles this with mods/ts3agent/src/plugin/WorldView.cs)
// Offline self-check of camera {world}: the picked target keeps >= 250 m + back + pad from every lot centre when a spot exists,
// sits in the gap of a ring of lots, and falls back to the clearest point when lots fill the area. Exit code 1 on failure.
using System;
using Ts3Agent;

static class WorldViewTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL: " + what); } }

    static float MinDist(float[] xs, float[] zs, float x, float z)
    {
        float m = float.MaxValue;
        for (int i = 0; i < xs.Length; i++) m = Math.Min(m, (float)Math.Sqrt((xs[i] - x) * (xs[i] - x) + (zs[i] - z) * (zs[i] - z)));
        return m;
    }

    static int Main()
    {
        // ring of 12 lots, radius 700 m, empty middle: the target lands in the middle
        float[] xs = new float[12], zs = new float[12];
        for (int i = 0; i < 12; i++) { double a = i * Math.PI / 6; xs[i] = 1000 + (float)(700 * Math.Cos(a)); zs[i] = 1000 + (float)(700 * Math.Sin(a)); }
        float tx, tz, clear;
        WorldView.Pick(xs, zs, 60f, out tx, out tz, out clear);
        Check(Math.Abs(tx - 1000) < 120 && Math.Abs(tz - 1000) < 120, "ring: target near the middle (" + tx + "," + tz + ")");
        Check(MinDist(xs, zs, tx, tz) - WorldView.LotPadM >= 330f && clear >= 330f, "ring: clear " + clear);
        // dense grid, 100 m spacing: no spot is 330 m clear: the clearest point is still returned and clear is honest
        int n = 0; float[] gx = new float[100], gz = new float[100];
        for (int i = 0; i < 10; i++) for (int j = 0; j < 10; j++) { gx[n] = i * 100; gz[n] = j * 100; n++; }
        WorldView.Pick(gx, gz, 60f, out tx, out tz, out clear);
        Check(clear < 330f && Math.Abs(MinDist(gx, gz, tx, tz) - WorldView.LotPadM - clear) < 1f, "dense: clearest, clear " + clear);
        // one lot, empty list
        WorldView.Pick(new float[] { 5f }, new float[] { 5f }, 60f, out tx, out tz, out clear);
        Check(tx == 5f && tz == 5f, "single lot: bbox is a point");
        WorldView.Pick(new float[0], new float[0], 60f, out tx, out tz, out clear);
        Check(tx == 0 && tz == 0, "empty: origin");
        // the picked spot is deterministic
        float tx2, tz2, c2; WorldView.Pick(xs, zs, 60f, out tx2, out tz2, out c2);
        WorldView.Pick(xs, zs, 60f, out tx, out tz, out clear);
        Check(tx == tx2 && tz == tz2, "deterministic");
        // Aim: from a clear eye the target faces the centroid and stays >= NearM from every lot
        float ax, az;
        WorldView.Aim(xs, zs, 1000f, -400f, out ax, out az);
        Check(Math.Abs(ax - 1000f) < 1f && az > -400f && WorldView.Clear(xs, zs, ax, az) >= WorldView.NearM, "aim: toward centroid, clear (" + ax + "," + az + ")");
        Check(WorldView.Clear(xs, zs, ax, az + 10f) < WorldView.NearM + 10f, "aim: farthest clear point");
        // margin: lots on a line (no clear spot in their thin bbox) get a clear eye outside it
        float[] lx = { 0, 100, 200, 300 }, lz = { 0, 0, 0, 0 };
        WorldView.Pick(lx, lz, 0f, 400f, out tx, out tz, out clear);
        Check(clear >= WorldView.NearM + 20f && Math.Abs(tz) > 300f, "margin: eye outside the lot strip (" + tx + "," + tz + ") clear " + clear);
        WorldView.Pick(lx, lz, 0f, out tx, out tz, out clear);
        Check(clear < WorldView.NearM, "no margin: strip has no clear spot");
        Console.WriteLine(sFails == 0 ? "worldview selftest OK" : sFails + " FAIL");
        return sFails == 0 ? 0 : 1;
    }
}
