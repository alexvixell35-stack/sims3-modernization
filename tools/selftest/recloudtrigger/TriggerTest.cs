using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline check of the in-play re-cloud trigger rules (mods/ts3fixes/src/RecloudTriggerCore.cs, docs/416).
static class TriggerTest
{
    static int fails;
    static void Eq(object want, object got, string what) { if (!Equals(want, got)) { fails++; Console.WriteLine("FAIL " + what + ": want " + want + " got " + got); } }

    static bool Scope(bool[] household, int ask, params int[] links)
    {
        RecloudTriggerCore.SimGroups g = new RecloudTriggerCore.SimGroups();
        foreach (bool h in household) g.Add(h, false);
        for (int i = 0; i < links.Length; i += 2) g.Link(links[i], links[i + 1]);
        return g.Household(ask);
    }
    static string Stage(float[] seg, float x, float z, float len, float[] box, bool anywhere)
    {
        int st; string why = RecloudTriggerCore.RouteHolds(new RecloudTriggerCore.RoutePath(seg, x, z, len), box, anywhere, out st);
        return st + " " + (why ?? "free");
    }
    // a route as a polyline, sampled by arc length like EA's GetPointAtDistanceOnRoute
    static RecloudTriggerCore.SampleFacts Facts(params float[] p)
    {
        float len = 0;
        for (int i = 2; i < p.Length; i += 2) len += (float)Math.Sqrt((p[i] - p[i - 2]) * (p[i] - p[i - 2]) + (p[i + 1] - p[i - 1]) * (p[i + 1] - p[i - 1]));
        RecloudTriggerCore.SampleFacts f = new RecloudTriggerCore.SampleFacts();
        f.FirstAction = f.Planned = f.NotLoop = f.NoSpiral = f.LegsReadable = true; f.Paths = 1; f.Len = f.Left = len;
        f.DestX = p[p.Length - 2]; f.DestZ = p[p.Length - 1]; f.Ends = p;
        f.At = delegate(float d, out float x, out float z, ref int node)
        {
            node = 0; x = p[0]; z = p[1];
            for (int i = 2; i < p.Length; i += 2)
            {
                float l = (float)Math.Sqrt((p[i] - x) * (p[i] - x) + (p[i + 1] - z) * (p[i + 1] - z));
                if (d <= l) { if (l > 0) { x += (p[i] - x) * d / l; z += (p[i + 1] - z) * d / l; } return true; }
                d -= l; x = p[i]; z = p[i + 1];
            }
            return true;
        };
        return f;
    }
    static string Sampled(RecloudTriggerCore.SampleFacts f, float[] box)
    {
        int how; string why = RecloudTriggerCore.SampledHolds(RecloudTriggerCore.Sample(f), box, out how);
        return how + " " + (why ?? "free");
    }
    // the skip in SampledHolds answers as SegHitsBox alone does, for pairs all around the box and on its padded edges
    static void SkipIsExact()
    {
        float[] box = { 100, 100, 140, 140 }; Random rnd = new Random(1); int differ = 0, hits = 0;
        for (int n = 0; n < 200000; n++)
        {
            RecloudTriggerCore.Sampled s = new RecloudTriggerCore.Sampled(); s.Pts = new float[4];
            for (int i = 0; i < 4; i++) s.Pts[i] = n % 2 == 0 ? rnd.Next(70, 171) : (float)(70 + rnd.NextDouble() * 100);
            int how; bool held = RecloudTriggerCore.SampledHolds(s, box, out how) != null;
            bool want = CloudedHouseholdCore.SegHitsBox(s.Pts[0], s.Pts[1], s.Pts[2], s.Pts[3], box[0], box[1], box[2], box[3], RecloudTriggerCore.kSamplePadM);
            if (held != want) differ++; if (want) hits++;
        }
        Eq(0, differ, "skipped sample pairs: same answer as SegHitsBox");
        Eq(true, hits > 1000 && hits < 199000, "skip test sees hits and misses");
    }
    static void SampleCases()
    {
        float[] bx = { 100, 100, 140, 140 };
        Eq("0 free", Sampled(Facts(1, 1, 1, 200, 300, 200), bx), "curved route passing beside the lot: released");
        Eq("1 sampled", Sampled(Facts(1, 1, 1, 120, 300, 120, 300, 1), bx), "curved route crossing the lot, straight gap misses it: held");
        Eq("1 sampled", Sampled(Facts(1, 96, 97, 96, 97, 1), bx), "corner clip: held");
        Eq("1 sampled", Sampled(Facts(1, 1, 120, 1, 120, 120), bx), "route ends on the lot: held");
        Eq("0 free", Sampled(Facts(1, 80, 300, 80), bx), "20 m beside: released");
        Eq("1 sampled", Sampled(Facts(1, 92, 300, 92), bx), "8 m beside: held (pad 10)");
        SkipIsExact();
        RecloudTriggerCore.SampleFacts f;
        f = Facts(1, 1, 300, 1); f.FirstAction = false; Eq("2 longer-than-segments sample=action", Sampled(f, bx), "guard: first action");
        f = Facts(1, 1, 300, 1); f.Planned = false; Eq("2 longer-than-segments sample=plan", Sampled(f, bx), "guard: plan");
        f = Facts(1, 1, 300, 1); f.Paths = 0; Eq("2 longer-than-segments sample=paths", Sampled(f, bx), "guard: paths");
        f = Facts(1, 1, 300, 1); f.NotLoop = false; Eq("2 longer-than-segments sample=loop", Sampled(f, bx), "guard: loop");
        f = Facts(1, 1, 300, 1); f.NoSpiral = false; Eq("2 longer-than-segments sample=spiral", Sampled(f, bx), "guard: spiral stair");
        f = Facts(1, 1, 300, 1); f.LegsReadable = false; Eq("2 longer-than-segments sample=legs", Sampled(f, bx), "guard: legs");
        f = Facts(1, 1, 300, 1); f.Len = float.NaN; Eq("2 longer-than-segments sample=length", Sampled(f, bx), "guard: length");
        f = Facts(1, 1, 300, 1); f.Left = f.Len + 2; Eq("2 longer-than-segments sample=remaining", Sampled(f, bx), "guard: distance remaining");
        f = Facts(1, 1, 300, 1); f.At = delegate(float d, out float x, out float z, ref int node) { x = z = 1; return true; }; Eq("2 longer-than-segments sample=node", Sampled(f, bx), "guard: node left -1");
        f = Facts(1, 1, 300, 1); f.At = delegate(float d, out float x, out float z, ref int node) { x = z = 0; node = 0; return true; }; Eq("2 longer-than-segments sample=point", Sampled(f, bx), "guard: zero point");
        f = Facts(1, 1, 300, 1); f.DestX = 298; Eq("2 longer-than-segments sample=dest", Sampled(f, bx), "guard: last sample 2 m off the destination");
        f = Facts(1, 1, 300, 1); f.DestX = float.NaN; Eq("2 longer-than-segments sample=dest", Sampled(f, bx), "guard: destination unreadable");
        f = Facts(1, 1, 300, 1); f.Ends = new float[] { 1, 1, 150, 150, 300, 1 }; Eq("2 longer-than-segments sample=leg-end", Sampled(f, bx), "guard: samples skip a middle leg");
        f = Facts(1, 1, 300, 1); f.Ends = new float[] { 1, 1, 320, 1, 300, 1 }; Eq("2 longer-than-segments sample=leg-end", Sampled(f, bx), "guard: a leg end past the samples");
        f = Facts(1, 1, 300, 1); f.Ends = new float[] { 1, 1, 151, 10, 300, 1 }; Eq("0 free", Sampled(f, bx), "leg end 9 m off a sample: still sampled");
        f = Facts(1, 1, 300, 1); f.Ends = new float[] { 1, float.NaN }; Eq("2 longer-than-segments sample=leg-end", Sampled(f, bx), "guard: leg end not a number");
        f = Facts(1, 1, 300, 1); f.Ends = null; Eq("2 longer-than-segments sample=leg-end", Sampled(f, bx), "guard: leg ends not read");
        Eq("0 free", Sampled(Facts(1, 1, 1496, 1), bx), "300 samples: still sampled");
        Eq("2 longer-than-segments sample=too-long", Sampled(Facts(1, 1, 1501, 1), bx), "over 300 samples: falls back");
        Eq(true, RecloudTriggerCore.Samples("longer-than-segments", false), "not anywhere: sampled");
        Eq(false, RecloudTriggerCore.Samples("longer-than-segments", true), "anywhere (household carpool or service vehicle): old hold");
        foreach (string hold in new string[] { "segment", "gap", "at-lot", "no-segments", "length-unreadable", "dest-lot", null })
            Eq(false, RecloudTriggerCore.Samples(hold, false), "never sampled away: " + (hold ?? "null"));
        // the group's scope decides, as RtScan does: Unknown = anywhere
        RecloudTriggerCore.SimGroups g = new RecloudTriggerCore.SimGroups();
        int hh = g.Add(true, false), npc = g.Add(false, false), unk = g.Add(true, true), rider = g.Add(true, false), odd = g.Add(true, false);
        g.Link(rider, unk); g.Unreadable(odd);
        Eq(true, g.Household(hh) && RecloudTriggerCore.Samples("longer-than-segments", g.Unknown(hh)), "known household or selected Sim: sampled");
        Eq(true, RecloudTriggerCore.Samples("longer-than-segments", g.Unknown(npc)), "NPC: sampled");
        Eq(false, RecloudTriggerCore.Samples("longer-than-segments", g.Unknown(unk)), "unknown scope: old hold");
        Eq(false, RecloudTriggerCore.Samples("longer-than-segments", g.Unknown(rider)), "household Sim riding with an unknown one: old hold");
        Eq(false, RecloudTriggerCore.Samples("longer-than-segments", g.Unknown(odd)), "household Sim with an unreadable carrier: old hold");
        Eq("0 free", Sampled(Facts(1, 1, 801, 1), bx), "the 800 m drive of rerun2: under the length cap");
        object route = new object();
        Eq(true, RecloudTriggerCore.OnlyAction(1, route, route), "one queued action, the read route");
        Eq(false, RecloudTriggerCore.OnlyAction(2, route, route), "Count == 2: not the only action");
        Eq(false, RecloudTriggerCore.OnlyAction(1, new object(), route), "another route");
        Eq(null, RecloudTriggerCore.DriveRefusal(true, 1, true, true, true), "drive: one drive action of this car on this route");
        Eq("drive-kind", RecloudTriggerCore.DriveRefusal(false, 1, true, true, true), "drive: not a car");
        Eq("drive-actions", RecloudTriggerCore.DriveRefusal(true, 2, true, true, true), "drive: a second action");
        Eq("drive-actions", RecloudTriggerCore.DriveRefusal(true, 0, true, true, true), "drive: no action");
        Eq("drive-type", RecloudTriggerCore.DriveRefusal(true, 1, false, true, true), "drive: another action type");
        Eq("drive-vehicle", RecloudTriggerCore.DriveRefusal(true, 1, true, false, true), "drive: another vehicle");
        Eq("drive-route", RecloudTriggerCore.DriveRefusal(true, 1, true, true, false), "drive: another route");
        f = Facts(1, 1, 300, 1); f.Drive = "drive-type"; f.FirstAction = false; Eq("2 longer-than-segments sample=drive-type", Sampled(f, bx), "a refused drive is not sampled and says why");
        f = Facts(1, 1, 300, 1); f.FirstAction = RecloudTriggerCore.OnlyAction(2, route, route); Eq("2 longer-than-segments sample=action", Sampled(f, bx), "Count == 2 falls back");
        Dictionary<object, RecloudTriggerCore.Sampled> cache = new Dictionary<object, RecloudTriggerCore.Sampled>();
        int reads = 0, how;
        RecloudTriggerCore.ReadFacts read = delegate { reads++; return Facts(1, 1, 1, 200, 300, 200); };
        float[] on = { 100, 180, 140, 220 };
        Eq(null, RecloudTriggerCore.SampledHolds(RecloudTriggerCore.SampleOnce(cache, route, read), bx, out how), "first lot: released");
        Eq("sampled", RecloudTriggerCore.SampledHolds(RecloudTriggerCore.SampleOnce(cache, route, read), on, out how), "second lot, on the line: held");
        Eq(1, reads, "one route sampled once for several lots");
        RecloudTriggerCore.ReadFacts bad = delegate { throw new Exception(); };
        Eq("threw", RecloudTriggerCore.SampleOnce(cache, new object(), bad).Why, "a throw falls back");
        cache.Clear();
        for (int i = 0; i < RecloudTriggerCore.kSampleRoutes; i++) RecloudTriggerCore.SampleOnce(cache, new object(), read);
        Eq("cap", RecloudTriggerCore.SampleOnce(cache, new object(), read).Why, "past the cap: not sampled, so held");
    }
    static int Main()
    {
        const float F = 250f, X = float.MaxValue;
        const int K = RecloudTriggerCore.kSkip, B = RecloudTriggerCore.kBusy, W = RecloudTriggerCore.kWait, R = RecloudTriggerCore.kReady;
        double q = RecloudTriggerCore.kHarnessQuietS;
        // world gate
        Eq(true, RecloudTriggerCore.Runs(true, true, false, false, false, false, true, q), "all clear: runs");
        Eq(false, RecloudTriggerCore.Runs(false, true, false, false, false, false, true, q), "switch off");
        Eq(false, RecloudTriggerCore.Runs(true, false, false, false, false, false, true, q), "not live");
        Eq(false, RecloudTriggerCore.Runs(true, true, true, false, false, false, true, q), "paused");
        Eq(false, RecloudTriggerCore.Runs(true, true, false, true, false, false, true, q), "saving");
        Eq(false, RecloudTriggerCore.Runs(true, true, false, false, true, false, true, q), "job busy");
        Eq(false, RecloudTriggerCore.Runs(true, true, false, false, false, true, true, q), "damaged");
        Eq(false, RecloudTriggerCore.Runs(true, true, false, false, false, false, false, q), "unknown household scope");
        Eq(false, RecloudTriggerCore.Runs(true, true, false, false, false, false, true, q - 1), "harness op within the quiet time");
        // distance settings: default, invalid = default, larger as is, smaller raised to the page-in ring in force + 20 m
        float D = RecloudTriggerCore.kOutM, C = RecloudTriggerCore.kCamOutM, N = float.NaN, P = float.PositiveInfinity;
        float ring = RecloudTriggerCore.RingM(F), cam70 = RecloudTriggerCore.CamRingM(F, 250f), cam300 = RecloudTriggerCore.CamRingM(F, 456.5f);
        Eq(370f, D, "default household distance"); Eq(390f, C, "default camera distance");
        Eq(310f, ring, "household ring = preload ring"); Eq(330f, cam70, "camera ring, vanilla Lot LOD = preload ring");
        Eq(456.5f, cam300, "camera ring, Lot LOD 300 = must-load ring");
        Eq(370f, RecloudTriggerCore.DistM(370f, D, ring), "household default used");
        Eq(390f, RecloudTriggerCore.DistM(390f, C, cam70), "camera default used");
        foreach (float bad in new float[] { N, P, float.NegativeInfinity, 0f, -5f }) Eq(370f, RecloudTriggerCore.DistM(bad, D, ring), "invalid " + bad + ": default");
        Eq(330f, RecloudTriggerCore.DistM(200f, D, ring), "household under the bound: 330");
        Eq(330f, RecloudTriggerCore.DistM(1f, D, ring), "household far under the bound: 330");
        Eq(331f, RecloudTriggerCore.DistM(331f, D, ring), "household just over the bound: kept");
        Eq(350f, RecloudTriggerCore.DistM(200f, C, cam70), "camera under the bound: 350");
        Eq(900f, RecloudTriggerCore.DistM(900f, D, ring), "larger: used as it is");
        Eq(476.5f, RecloudTriggerCore.DistM(390f, C, cam300), "Lot LOD 300: the default is raised past the 456 m ring");
        Eq(476.5f, RecloudTriggerCore.DistM(N, C, cam300), "Lot LOD 300, invalid: default, then raised");
        Eq(600f, RecloudTriggerCore.DistM(600f, C, cam300), "Lot LOD 300, larger setting: kept");
        // the distances in use decide
        Eq(true, RecloudTriggerCore.Far(370f, 390f, 390f, 370f, 390f), "exactly at the distances: far");
        Eq(false, RecloudTriggerCore.Far(369.9f, X, X, 370f, 390f), "anchor inside");
        Eq(false, RecloudTriggerCore.Far(X, 389.9f, X, 370f, 390f), "camera target inside");
        Eq(false, RecloudTriggerCore.Far(X, X, 389.9f, 370f, 390f), "camera eye inside");
        Eq(false, RecloudTriggerCore.Far(X, 400f, 400f, 370f, 476.5f), "Lot LOD raised in mid-game: the same camera is now inside");
        Eq(true, RecloudTriggerCore.Far(X, X, X, 370f, 390f), "nothing near");
        // minimum live time after a page-in, and at most 3 triggered outs in a rolling hour
        Eq(300.0, RecloudTriggerCore.LiveLeftS(0, false), "just paged in: 300 s left");
        Eq(1.0, RecloudTriggerCore.LiveLeftS(299, false), "299 s: 1 s left");
        Eq(0.0, RecloudTriggerCore.LiveLeftS(300, false), "300 s: none left");
        Eq(0.0, RecloudTriggerCore.LiveLeftS(0, true), "harness now: waived");
        const long Sec = 1000000;
        long H = 10000 * Sec;
        Eq(0.0, RecloudTriggerCore.CapLeftS(new long[0], H), "no out yet: free");
        Eq(0.0, RecloudTriggerCore.CapLeftS(new long[] { H, H }, H), "two outs: free");
        Eq(3590.0, RecloudTriggerCore.CapLeftS(new long[] { H - 10 * Sec, H, H }, H), "three outs: until the oldest is an hour old");
        Eq(1.0, RecloudTriggerCore.CapLeftS(new long[] { H - 3599 * Sec, H, H }, H), "oldest 3599 s ago: 1 s");
        Eq(0.0, RecloudTriggerCore.CapLeftS(new long[] { H - 3600 * Sec, H, H }, H), "oldest an hour ago: free");
        Eq(3500.0, RecloudTriggerCore.CapLeftS(new long[] { H - 3600 * Sec, H - 100 * Sec, H, H }, H), "only the last three count");
        Eq(2, RecloudTriggerCore.InHour(new long[] { H - 3600 * Sec, H - 3599 * Sec, H }, H), "outs in the last hour");
        // verdicts
        double I = RecloudTriggerCore.kIdleS, T = RecloudTriggerCore.kIdleTightS;
        Eq(120.0, I, "idle = preload dwell");
        Eq(30.0, T, "tight idle 30 s");
        Eq(R, RecloudTriggerCore.Verdict(false, false, false, false, false, true, I, false, 0), "idle far unseen: ready");
        Eq(K, RecloudTriggerCore.Verdict(true, false, false, false, false, true, I, false, 0), "exempt (household / selected / unknown): skip");
        Eq(K, RecloudTriggerCore.Verdict(false, true, false, false, false, true, I, false, 0), "NPC home: skip");
        Eq(K, RecloudTriggerCore.Verdict(false, false, true, false, false, true, I, false, 0), "already clouded: skip");
        Eq(B, RecloudTriggerCore.Verdict(false, false, false, true, false, true, I, false, 0), "held by ring / check: busy");
        Eq(B, RecloudTriggerCore.Verdict(false, false, false, false, true, true, I, false, 0), "seen: busy");
        Eq(B, RecloudTriggerCore.Verdict(false, false, false, false, false, false, I, false, 0), "near: busy");
        Eq(W, RecloudTriggerCore.Verdict(false, false, false, false, false, true, I - 1, false, 0), "not idle long enough: wait");
        Eq(W, RecloudTriggerCore.Verdict(false, false, false, false, false, true, I, false, 1), "cooldown: wait");
        Eq(W, RecloudTriggerCore.Verdict(false, false, false, false, false, true, T - 1, true, 0), "tight, under the tight idle: wait");
        Eq(R, RecloudTriggerCore.Verdict(false, false, false, false, false, true, T, true, 0), "tight idle 30 s: ready");
        Eq(W, RecloudTriggerCore.Verdict(false, false, false, false, false, true, T, false, 0), "loose, 30 s idle: wait");
        Eq(K, RecloudTriggerCore.Verdict(true, false, false, true, true, false, 0, true, 9), "exempt wins over everything");
        // cooldown after the job
        Eq(600.0, RecloudTriggerCore.CooldownS(1), "refused: 10 min");
        Eq(30.0, RecloudTriggerCore.CooldownS(2), "retry: 3 scans");
        // rank: ready lots only, farthest first, ties by index
        Eq("", string.Join(",", RecloudTriggerCore.Rank(new int[] { W, B, K }, new float[] { 900f, 800f, 700f }).ConvertAll(i => i.ToString()).ToArray()), "no ready lot");
        Eq("2,0", string.Join(",", RecloudTriggerCore.Rank(new int[] { R, W, R }, new float[] { 400f, 999f, 500f }).ConvertAll(i => i.ToString()).ToArray()), "farthest ready first, waiting lot left out");
        Eq("0,1,2", string.Join(",", RecloudTriggerCore.Rank(new int[] { R, R, R }, new float[] { 500f, 500f, 500f }).ConvertAll(i => i.ToString()).ToArray()), "ties: index order");
        Eq("1,0,2", string.Join(",", RecloudTriggerCore.Rank(new int[] { R, R, R }, new float[] { 500f, 600f, 500f }).ConvertAll(i => i.ToString()).ToArray()), "tie after a farther lot");
        // tight-early: only a tight, unforced start under the loose idle
        Eq(true, RecloudTriggerCore.TightEarly(true, false, I - 1), "tight, 119 s: early");
        Eq(false, RecloudTriggerCore.TightEarly(true, false, I), "tight, 120 s: not early");
        Eq(false, RecloudTriggerCore.TightEarly(false, false, T), "loose: never early");
        Eq(false, RecloudTriggerCore.TightEarly(true, true, 0), "forced: not early");
        // generation stamp: order-sensitive word mix, every byte counts
        long m0 = RecloudTriggerCore.Mix(0, 5);
        Eq(true, m0 == RecloudTriggerCore.Mix(0, 5), "mix is a function");
        Eq(false, m0 == RecloudTriggerCore.Mix(0, 6), "mix: value low byte");
        Eq(false, RecloudTriggerCore.Mix(0, 1L << 56) == RecloudTriggerCore.Mix(0, 0), "mix: value high byte");
        Eq(false, RecloudTriggerCore.Mix(1, 5) == m0, "mix: seed counts");
        Eq(false, RecloudTriggerCore.Mix(RecloudTriggerCore.Mix(0, 1), 2) == RecloudTriggerCore.Mix(RecloudTriggerCore.Mix(0, 2), 1), "mix: order counts");
        Eq(false, RecloudTriggerCore.Mix(0, 0x0102) == RecloudTriggerCore.Mix(0, 0x0201), "mix: byte order within a word counts");
        // stamp bands (refusal inputs, not positions): 20 m inside the distances in use (350 m / 370 m at the defaults)
        Eq(20f, RecloudTriggerCore.kStampMarginM, "stamp margin 20 m");
        Eq(true, RecloudTriggerCore.Near(349.9f, D), "anchor 349.9 m: near");
        Eq(false, RecloudTriggerCore.Near(350f, D), "anchor 350 m: band edge, far");
        Eq(RecloudTriggerCore.Near(360f, D), RecloudTriggerCore.Near(1000f, D), "walking about between 360 m and 1 km: no flip");
        Eq(true, RecloudTriggerCore.CamNear(369.9f, X, C), "camera target 369.9 m: near");
        Eq(true, RecloudTriggerCore.CamNear(X, 369.9f, C), "camera eye 369.9 m: near");
        Eq(false, RecloudTriggerCore.CamNear(370f, 370f, C), "camera band edge: far");
        Eq(true, RecloudTriggerCore.CamNear(400f, 400f, 476.5f), "Lot LOD raised during a job: the camera band flips (stale, retry)");
        long w = RecloudTriggerCore.SimWord(7, false, RecloudTriggerCore.kEndFar, false, false, false);
        Eq(true, w == RecloudTriggerCore.SimWord(7, false, RecloudTriggerCore.kEndFar, false, false, false), "sim word is a function");
        Eq(false, w == RecloudTriggerCore.SimWord(8, false, RecloudTriggerCore.kEndFar, false, false, false), "sim word: Sim id");
        Eq(false, w == RecloudTriggerCore.SimWord(7, true, RecloudTriggerCore.kEndFar, false, false, false), "sim word: distance band");
        Eq(false, w == RecloudTriggerCore.SimWord(7, false, RecloudTriggerCore.kEndNear, false, false, false), "sim word: route end band");
        Eq(false, w == RecloudTriggerCore.SimWord(7, false, RecloudTriggerCore.kEndNone, false, false, false), "sim word: route ended, switch off");
        Eq(true, RecloudTriggerCore.WalkHeld(true, 0), "walk hold: held");
        Eq(false, RecloudTriggerCore.WalkHeld(false, 0), "walk hold: released");
        Eq(false, RecloudTriggerCore.WalkHeld(true, 60000000L), "walk hold: capped");
        Eq(RecloudTriggerCore.kEndNone, RecloudTriggerCore.StampEnd(RecloudTriggerCore.kEndFar, true), "stamp end: far route = no route");
        Eq(RecloudTriggerCore.kEndFar, RecloudTriggerCore.StampEnd(RecloudTriggerCore.kEndFar, false), "stamp end: switch off, far stays");
        Eq(RecloudTriggerCore.kEndNear, RecloudTriggerCore.StampEnd(RecloudTriggerCore.kEndNear, true), "stamp end: near route still counts");
        Eq(RecloudTriggerCore.kEndUnknown, RecloudTriggerCore.StampEnd(RecloudTriggerCore.kEndUnknown, true), "stamp end: unreadable end still counts");
        Eq(false, w == RecloudTriggerCore.SimWord(7, false, RecloudTriggerCore.kEndUnknown, false, false, false), "sim word: route end unreadable");
        Eq(false, w == RecloudTriggerCore.SimWord(7, false, RecloudTriggerCore.kEndFar, true, false, false), "sim word: on the lot");
        Eq(false, w == RecloudTriggerCore.SimWord(7, false, RecloudTriggerCore.kEndFar, false, true, false), "sim word: queued target on the lot");
        Eq(false, w == RecloudTriggerCore.SimWord(7, false, RecloudTriggerCore.kEndFar, false, false, true), "sim word: posture container on the lot");
        Eq(false, RecloudTriggerCore.SimWord(7, true, 0, false, false, false) == RecloudTriggerCore.SimWord(7, false, 0, true, false, false), "sim word: flags distinct");
        Eq(false, RecloudTriggerCore.SimWord(7, false, 0, false, true, false) == RecloudTriggerCore.SimWord(7, false, 0, false, false, true), "sim word: target vs posture distinct");
        Eq("near=0 on-lot=0 target=0 posture=0 route-end=none", RecloudTriggerCore.SimText(false, 0, false, false, false), "sim text: all clear");
        Eq("near=1 on-lot=1 target=1 posture=1 route-end=far", RecloudTriggerCore.SimText(true, RecloudTriggerCore.kEndFar, true, true, true), "sim text: all set");
        Eq("near=0 on-lot=1 target=0 posture=0 route-end=near", RecloudTriggerCore.SimText(false, RecloudTriggerCore.kEndNear, true, false, false), "sim text: near end");
        Eq("near=0 on-lot=0 target=0 posture=1 route-end=unknown", RecloudTriggerCore.SimText(false, RecloudTriggerCore.kEndUnknown, false, false, true), "sim text: unreadable end");
        Dictionary<string, string> t0 = new Dictionary<string, string>(), t1 = new Dictionary<string, string>();
        t0["a"] = "1"; t1["a"] = "1"; t0["b"] = "x"; t1["b"] = "y"; t0["gone"] = "g"; t1["new"] = "n";
        Eq("b [x] -> [y]; gone [g] -> [absent]; new [absent] -> [n]", RecloudTriggerCore.Changed(t0, t1), "stale parts: changed, gone, new; equal left out");
        Eq("nothing listed", RecloudTriggerCore.Changed(t0, t0), "stale parts: equal");
        for (int i = 0; i < 8; i++) { t0["p" + i] = "0"; t1["p" + i] = "1"; }
        Eq(true, RecloudTriggerCore.Changed(t0, t1).EndsWith("; +5 more"), "stale parts: capped at 6");
        // docs/416 sec. 8: box (100,100)-(140,140); a path is segments ax, az, bx, bz
        float[] bx = { 100f, 100f, 140f, 140f };
        Eq(false, RecloudTriggerCore.PathHolds(new float[] { 0, 0, 200, 0 }, 0, 0, 200, bx, false) != null, "path passes 100 m away: free");
        Eq(false, RecloudTriggerCore.PathHolds(new float[] { 0, 94, 200, 94 }, 0, 94, 200, bx, false) != null, "path passes 6 m away: free");
        Eq(true, RecloudTriggerCore.PathHolds(new float[] { 0, 96, 200, 96 }, 0, 96, 200, bx, false) != null, "path passes 4 m away: holds");
        Eq(true, RecloudTriggerCore.PathHolds(new float[] { 0, 120, 200, 120 }, 0, 120, 200, bx, false) != null, "path over the lot, both ends outside: holds");
        Eq(true, RecloudTriggerCore.PathHolds(new float[] { 0, 0, 0, 120, 0, 120, 120, 120 }, 0, 0, 240, bx, false) != null, "second segment ends on the lot: holds");
        Eq(true, RecloudTriggerCore.PathHolds(new float[] { 0, 120, 90, 120, 160, 120, 200, 120 }, 0, 120, 130, bx, false) != null, "the gap between two segments crosses: holds");
        Eq(true, RecloudTriggerCore.PathHolds(new float[] { 0, 0, 50, 0 }, 120, 120, 50, bx, false) != null, "the Sim stands in the box: holds");
        Eq(false, RecloudTriggerCore.PathHolds(new float[] { 0, 0, 50, 0 }, 0, 0, 80, bx, false) != null, "household route longer than its segments, lot out of reach: free");
        Eq(true, RecloudTriggerCore.PathHolds(new float[] { 0, 0, 50, 0 }, 0, 0, 80, bx, true) != null, "the same route, unknown scope or a carpool: holds");
        Eq(false, RecloudTriggerCore.PathHolds(new float[] { 0, 0, 50, 0 }, 0, 0, 20, bx, false) != null, "length left shorter than the whole path: free");
        Eq(true, RecloudTriggerCore.PathHolds(new float[0], 0, 0, 0, bx, false) != null, "no segments: holds");
        Eq(true, RecloudTriggerCore.PathHolds(new float[] { 0, 0, 50, 0 }, 0, 0, float.NaN, bx, false) != null, "length unreadable: holds");
        // the segments say less than the length: the lot holds only within len + 5 m of the Sim, a household Sim's too; unknown scope and carpool or service vehicles hold at any distance
        float[] shortSeg = { 0, 120, 10, 120 };
        Eq("longer-than-segments", RecloudTriggerCore.PathHolds(shortSeg, 0, 120, 95, bx, false), "short segments, lot at len + 5 m: holds");
        Eq(null, RecloudTriggerCore.PathHolds(shortSeg, 0, 120, 94, bx, false), "short segments, lot past len + 5 m: free");
        Eq("longer-than-segments", RecloudTriggerCore.PathHolds(shortSeg, 0, 120, 94, bx, true), "short segments, far lot, unknown scope or carpool: holds");
        Eq("at-lot", RecloudTriggerCore.PathHolds(shortSeg, float.NaN, 120, 94, bx, false), "short segments, position not a number: holds");
        // the planned destination of a household group
        Eq(true, RecloudTriggerCore.DestHolds(120, 120, bx), "destination on the lot: holds");
        Eq(true, RecloudTriggerCore.DestHolds(120, 95, bx), "destination 5 m before the lot: holds");
        Eq(false, RecloudTriggerCore.DestHolds(120, 94, bx), "destination 6 m before the lot: free");
        Eq(false, RecloudTriggerCore.DestHolds(4000, 120, bx), "destination far away: free");
        Eq(true, RecloudTriggerCore.DestHolds(float.NaN, 120, bx), "destination not a number: holds");
        Eq("longer-than-segments", RecloudTriggerCore.PathHolds(shortSeg, 0, 120, float.PositiveInfinity, bx, false), "endless length: holds");
        Eq(null, RecloudTriggerCore.PathHolds(new float[] { 0, 0, 50, 0 }, 0, 0, 50, bx, true), "any-distance route, whole path read, passes by: free as before");
        Eq("no-segments", RecloudTriggerCore.PathHolds(new float[0], 0, 0, 10, bx, false), "branch name: no segments, far lot");
        Eq("length-unreadable", RecloudTriggerCore.PathHolds(shortSeg, 0, 120, float.NaN, bx, false), "branch name: length");
        // a route that cannot be read: a known NPC holds the lots within 250 m, everyone else every lot
        Eq(true, RecloudTriggerCore.BlindHolds(120, 120, bx, false, 250), "blind NPC on the lot: holds");
        Eq(true, RecloudTriggerCore.BlindHolds(120, -149, bx, false, 250), "blind NPC 249 m away: holds");
        Eq(false, RecloudTriggerCore.BlindHolds(120, -150, bx, false, 250), "blind NPC 250 m away: free");
        Eq(false, RecloudTriggerCore.BlindHolds(120, 1200, bx, false, 250), "blind NPC 1 km away (run sv-rcauto-hh): free");
        Eq(true, RecloudTriggerCore.BlindHolds(120, 1200, bx, true, 250), "blind household, selected or unknown-scope Sim 1 km away: holds");
        Eq(true, RecloudTriggerCore.BlindHolds(float.NaN, 0, bx, false, 250), "blind NPC, position unreadable: holds");
        // the far rule (RtFar passes kCldFarM = 250 m): a plain NPC with an unreadable route or in a parked vehicle, 250 m or more away, holds nothing
        Eq(false, RecloudTriggerCore.BlindHolds(120, 4000, bx, false, 250), "NPC in a car 4 km away: free (no distance promises a car's arrival)");
        Eq(true, RecloudTriggerCore.BlindHolds(120, -149, bx, false, 250), "the same car 249 m away at the last check: holds");
        Eq(true, RecloudTriggerCore.BlindHolds(120, 25000, bx, true, 250), "household group at any distance: holds");
        // groups: 0 NPC, 1 toddler, 2 car or horse, 3 household Sim, 4 another NPC
        Eq(true, Scope(new bool[] { false, true }, 0, 1, 0), "household toddler in an NPC's arms on foot: the NPC counts as household");
        Eq(true, Scope(new bool[] { false, true, false, false }, 2, 1, 0, 0, 2, 3, 2), "household toddler in the arms of an NPC in a car: the car");
        Eq(true, Scope(new bool[] { false, true, false, false }, 3, 1, 0, 0, 2, 3, 2), "household toddler in a taxi: its NPC driver too");
        Eq(true, Scope(new bool[] { false, true }, 0, 1, 0), "household Sim on an NPC's horse: the horse");
        Eq(true, Scope(new bool[] { true, false }, 1, 1, 0), "NPC on a household horse: the NPC");
        Eq(false, Scope(new bool[] { false, false }, 0, 1, 0), "NPC with an NPC toddler: an NPC group");
        Eq(false, Scope(new bool[] { false, false, true }, 0, 1, 0), "a household Sim outside the group changes nothing");
        Eq(true, Scope(new bool[] { false, true, false, false }, 3, 0, 1, 2, 3, 0, 2), "four levels, joined last");
        RecloudTriggerCore.SimGroups ug = new RecloudTriggerCore.SimGroups(); int ua = ug.Add(false, false), ub = ug.Add(false, false), uc = ug.Add(false, false);
        ug.Link(ua, ub); ug.Unreadable(ub);
        Eq(true, ug.Household(ua) && ug.Household(ub), "a group that cannot be read counts as household");
        Eq(false, ug.Household(uc), "and only that group");
        Eq(true, ug.Unknown(ua) && ug.Unknown(ub), "a group that cannot be read is of unknown scope");
        Eq(false, ug.Unknown(uc), "and only that group is unknown");
        int uh = ug.Add(true, false), uu = ug.Add(false, true), un = ug.Add(false, false);
        Eq(false, ug.Unknown(uh), "a known household Sim is not unknown");
        Eq(true, ug.Household(uu), "an unknown-scope Sim counts as household");
        ug.Link(uh, un);
        Eq(false, ug.Unknown(un), "NPC with a known household Sim: known");
        ug.Link(un, uu);
        Eq(true, ug.Unknown(uh), "one unknown member makes the group unknown");
        // box, then segments
        Eq("2 segment", Stage(new float[] { -900, 120, 900, 120 }, -900, 120, 1800, bx, false), "NPC 1 km away, its route crosses the lot: holds");
        Eq("1 free", Stage(new float[] { 0, 0, 90, 0 }, 0, 0, 90, bx, false), "near NPC passes outside the box: free without the segments");
        Eq("2 free", Stage(new float[] { 0, 0, 200, 0, 200, 0, 200, 200 }, 0, 0, 400, bx, false), "near NPC goes round the lot: the segments free it");
        Eq("2 segment", Stage(new float[] { 90, 120, 150, 120 }, 90, 120, 60, bx, false), "near NPC crosses: holds");
        Eq("2 segment", Stage(new float[] { -9000, 120, 900, 120 }, -9000, 120, 9900, bx, false), "household Sim 9 km away with a route through the lot: holds");
        Eq("1 free", Stage(new float[] { -9000, 0, 900, 0 }, -9000, 0, 9900, bx, false), "household Sim 9 km away, its whole route passes by: free");
        Eq("2 free", Stage(new float[] { 0, 0, 50, 0 }, 0, 0, 80, bx, false), "household route with points missing, lot out of reach: the length frees it");
        Eq("2 longer-than-segments", Stage(new float[] { 0, 0, 50, 0 }, 0, 0, 200, bx, false), "household route with points missing, lot within reach: holds");
        Eq("2 longer-than-segments", Stage(new float[] { 0, 0, 50, 0 }, 0, 0, 80, bx, true), "unknown scope or carpool, points missing: the box does not free it");
        Eq("2 at-lot", Stage(new float[] { 0, 0, 50, 0 }, 120, 120, 50, bx, false), "the Sim stands in the box, its route lies elsewhere: holds");
        Eq("2 segment", Stage(new float[] { 0, 120, 96, 120 }, 0, 120, 96, bx, false), "route ends 4 m before the lot: the box keeps the 5 m");
        Eq("a planned route crosses the lot", RecloudTriggerCore.Reason("a planned route crosses the lot: A B held=blind (retry)"), "reason: the branch stays out of the summary key");
        Eq("out", RecloudTriggerCore.Reason(null), "reason: out");
        Eq("a Sim routes to the lot", RecloudTriggerCore.Reason("recloud: recloud refused lot=0x6C11001CC6D05A30: a Sim routes to the lot: sim=A B route=near (retry)"), "reason: job answer");
        Eq("a Sim is on the lot or heads there", RecloudTriggerCore.Reason("a Sim is on the lot or heads there: A B on the lot (retry)"), "reason: pre-check");
        Eq("REFUSED lot", RecloudTriggerCore.Reason("recloud: REFUSED lot 0x6C11001CC6D05A30 is held by the preload ring (docs/384 sec. 4)"), "reason: id cut");
        Eq("other", RecloudTriggerCore.Reason(""), "reason: empty");
        System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<ulong>> sm = new System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<ulong>>();
        sm["out"] = new System.Collections.Generic.List<ulong>(new ulong[] { 1, 2 }); sm["x"] = new System.Collections.Generic.List<ulong>(new ulong[] { 3, 3, 4 });
        Eq("sum min=10 out=2 refused=3 asks/lots: x=3/2", RecloudTriggerCore.SumLine(sm, 10), "summary line");
        {
            int cR = RecloudTriggerCore.kReady, cW = RecloudTriggerCore.kWait, cB = RecloudTriggerCore.kBusy, cS = RecloudTriggerCore.kSkip;
            Eq(null, RecloudTriggerCore.SkipCause(cR, false, false, false, false, false, true, false), "cause: ready");
            Eq(null, RecloudTriggerCore.SkipCause(cS, false, false, true, false, false, true, false), "cause: out already");
            Eq("household", RecloudTriggerCore.SkipCause(cS, true, true, false, true, false, false, false), "cause: household first");
            Eq("home-off", RecloudTriggerCore.SkipCause(cS, false, true, false, true, false, false, false), "cause: homes switch off");
            Eq("held", RecloudTriggerCore.SkipCause(cB, false, false, false, true, false, false, false), "cause: held");
            Eq("near", RecloudTriggerCore.SkipCause(cB, false, false, false, false, false, false, false), "cause: near");
            Eq("view", RecloudTriggerCore.SkipCause(cB, false, false, false, false, true, true, false), "cause: in view");
            Eq("occupied", RecloudTriggerCore.SkipCause(cW, false, false, false, false, false, true, true), "cause: a Sim on it");
            Eq("wait", RecloudTriggerCore.SkipCause(cW, false, false, false, false, false, true, false), "cause: idle or cooldown");
            Eq("home-gate", RecloudTriggerCore.SkipCause(cS, false, false, false, false, false, true, false), "cause: home gate");
            var sk = new System.Collections.Generic.Dictionary<string, System.Collections.Generic.Dictionary<ulong, int>>();
            Eq(" skipped lots/objects: none", RecloudTriggerCore.SkipLine(sk), "skip line empty");
            sk["view"] = new System.Collections.Generic.Dictionary<ulong, int>(); sk["view"][1] = 100; sk["view"][2] = 201;
            sk["near"] = new System.Collections.Generic.Dictionary<ulong, int>(); sk["near"][3] = 7;
            Eq(" skipped lots/objects: near=1/7; view=2/150", RecloudTriggerCore.SkipLine(sk), "skip line");
        }
        Eq("ready", RecloudTriggerCore.Name(R), "name");
        SampleCases();
        if (fails == 0) Console.WriteLine("recloudtrigger rules ok");
        return fails == 0 ? 0 : 1;
    }
}
