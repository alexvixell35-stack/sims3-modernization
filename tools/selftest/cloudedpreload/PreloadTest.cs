using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline check of the preload ring rules (mods/ts3fixes/src/CloudedPreloadCore.cs, docs/384 §4 P4).
static class PreloadTest
{
    static int fails;
    static void Eq(object want, object got, string what) { if (!Equals(want, got)) { fails++; Console.WriteLine("FAIL " + what + ": want " + want + " got " + got); } }

    static int Main()
    {
        const float F = 250f, X = float.MaxValue;
        const int N = PreloadCore.kNone, R = PreloadCore.kRequested, L = PreloadCore.kLoaded;
        const int S = PreloadCore.kStay, J = PreloadCore.kJoin, C = PreloadCore.kCancel, V = PreloadCore.kLeave;
        Eq(310f, PreloadCore.InM(F, false), "in radius = must radius + 60");
        Eq(330f, PreloadCore.InM(F, true), "camera in radius + 20");
        Eq(370f, PreloadCore.OutM(F), "out radius = must radius + 120");
        // join
        Eq(J, PreloadCore.Verdict(N, 300f, X, F, 0, false), "household anchor inside the ring: join");
        Eq(S, PreloadCore.Verdict(N, 320f, X, F, 0, false), "household anchor outside the ring: no join");
        Eq(J, PreloadCore.Verdict(N, X, 320f, F, 0, false), "camera inside its wider ring: join");
        Eq(S, PreloadCore.Verdict(N, 300f, X, F, 0, true), "memory tight: no new join");
        // hysteresis: between in and out nothing changes
        Eq(S, PreloadCore.Verdict(R, 350f, X, F, 0, false), "requested, between in and out: stays");
        Eq(C, PreloadCore.Verdict(R, 380f, X, F, 0, false), "requested, beyond out: cancel (turned away)");
        Eq(S, PreloadCore.Verdict(R, 300f, X, F, 0, true), "requested + memory tight: finishes");
        Eq(S, PreloadCore.Verdict(L, 380f, X, F, 30, false), "loaded, beyond out, inside dwell: held");
        Eq(V, PreloadCore.Verdict(L, 380f, X, F, 121, false), "loaded, beyond out, dwell over: leaves");
        Eq(S, PreloadCore.Verdict(L, 360f, X, F, 500, false), "loaded, inside out: held past the dwell");
        Eq(S, PreloadCore.Verdict(L, X, 360f, F, 500, false), "loaded, camera inside out: held");
        // ETA
        Eq(0.0, PreloadCore.EtaS(200f, F, 0), "inside the must radius: eta 0");
        Eq(25.0, PreloadCore.EtaS(300f, F, 0), "50 m to the must radius at 2 m/s");
        Eq(35.0, PreloadCore.EtaS(300f, F, 10), "route end adds the Sim's own travel");
        // cap, ETA order
        List<int> a = PreloadCore.Admit(new List<double> { 9, 3, 5, 1 }, 1, 3);
        Eq("3,1", string.Join(",", a.ConvertAll(i => i.ToString()).ToArray()), "cap 3 with 1 member: the 2 earliest ETAs");
        Eq(0, PreloadCore.Admit(new List<double> { 1 }, 30, 30).Count, "cap full: none");
        Eq(0, PreloadCore.Admit(new List<double> { 1 }, 40, 30).Count, "over the cap: none, never negative");
        Eq(0, PreloadCore.Admit(new List<double> { 1 }, 0, 0).Count, "Level=off: none");
        Eq("0,1", string.Join(",", PreloadCore.Admit(new List<double> { 2, 2 }, 0, 5).ConvertAll(i => i.ToString()).ToArray()), "equal ETAs keep scan order");
        // native cap bits
        Eq(30, PreloadCore.CapFromBits(0), "no native answer: 30");
        Eq(15, PreloadCore.CapFromBits(0x100 | 15), "aggressive 15");
        Eq(0, PreloadCore.CapFromBits(0x100), "Level=off: 0");
        // harness walk (rerun-tail 1209): candidates stay between the must-load radius and the ring, straight line first
        Eq(false, PreloadCore.WalkInBand(258f, F), "8 m outside the must radius: too close");
        Eq(true, PreloadCore.WalkInBand(259f, F), "just past the edge margin: in band");
        Eq(true, PreloadCore.WalkInBand(301f, F), "just inside the ring margin: in band");
        Eq(false, PreloadCore.WalkInBand(302f, F), "8 m inside the ring: too close to the ring");
        List<float[]> w = PreloadCore.WalkTargets(F);
        Eq(21, w.Count, "7 bearings x 3 distances");
        if (w.Count == 21)   // else the count FAIL above stands; indexing a short list would crash the test (no kill)
        {
            Eq("0@280", w[0][0] + "@" + w[0][1], "first candidate = the first design's straight-line point");
            Eq("0@265", w[1][0] + "@" + w[1][1], "then nearer on the same line");
            Eq("15@280", w[3][0] + "@" + w[3][1], "then the next bearing");
            Eq("-45@295", w[20][0] + "@" + w[20][1], "widest bearing last");
        }
        bool allIn = true, bothSides = false; float maxAbs = 0f;
        foreach (float[] x in w) { allIn &= PreloadCore.WalkInBand(x[1], F); maxAbs = Math.Max(maxAbs, Math.Abs(x[0])); if (x[0] < 0f) bothSides = true; }
        Eq(true, allIn, "every candidate in band");
        Eq(45f, maxAbs, "bearings up to 45 degrees");
        Eq(true, bothSides, "bearings on both sides");
        float rx, rz;
        PreloadCore.Rot(1f, 0f, 90f, out rx, out rz);
        Eq("0,1", Math.Round(rx, 4) + "," + Math.Round(rz, 4), "rotate +90: x -> z");
        PreloadCore.Rot(0f, 1f, 90f, out rx, out rz);
        Eq("-1,0", Math.Round(rx, 4) + "," + Math.Round(rz, 4), "rotate +90: z -> -x");
        PreloadCore.Rot(3f, 4f, -30f, out rx, out rz);
        Eq(5.0, Math.Round(Math.Sqrt(rx * rx + rz * rz), 4), "rotation keeps length");
        // ray: a 40 m lot half-width, distance to its rectangle along the axis = t - 40
        PreloadCore.DistAt rect = t => Math.Max(0f, t - 40f);
        Eq(319f, PreloadCore.RayT(459f, 280f, rect), "first point within 280 m coming from the Sim (459 m, 5 m steps)");
        Eq(459f, PreloadCore.RayT(459f, 500f, rect), "Sim already within: its own spot");
        Eq(-1f, PreloadCore.RayT(30f, -1f, rect), "never close enough: none");
        Eq(-1f, PreloadCore.RayT(0f, 280f, rect), "no ray: none");
        if (fails == 0) Console.WriteLine("cloudedpreload rules ok");
        return fails == 0 ? 0 : 1;
    }
}
