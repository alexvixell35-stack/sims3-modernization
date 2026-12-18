using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline self-check of SocialJigMemoCore (docs/1027).
static class SocialJigMemoTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    const int NoDest = SocialJigMemoCore.kNoDestination, NoPath = SocialJigMemoCore.kNoPath;

    static int[] K(float jx, float jz, float sx, float sz)
    {
        return SocialJigMemoCore.Cells(new float[] { jx, 0f, jz, 0f, 1f, sx, 0f, sz, 500f, 0f });
    }

    // Our own model of a three-step placement (not EA code): each step yields a spot (or none); a spot's slot plan
    // fails or succeeds by a fixed table (the world does not change inside the placement). Returns the picked step or -1,
    // and the number of plans made (2 per planned spot: the plan and the replan ignoring the starter).
    static int Place(string[] steps, Dictionary<string, int> world, bool memo, out int plans, out int answered)
    {
        SocialJigMemoCore m = new SocialJigMemoCore();
        plans = 0; answered = 0;
        for (int step = 0; step < steps.Length; step++)
        {
            string spot = steps[step];
            if (spot == null) continue;  // no spot found or past the limit
            int[] c = K(spot[0], spot.Length > 1 ? spot[1] : 0, 1f, 1f);
            object known = memo ? m.Find(7UL, 0, c) : null;
            int result;
            if (known != null) { result = (int)known; answered++; }
            else { plans += 2; result = world[spot]; m.Store(7UL, 0, c, result, result); }
            if (result == 1) return step;
        }
        return -1;
    }

    static void Main()
    {
        SocialJigMemoCore m = new SocialJigMemoCore();
        int[] a = K(10f, 20f, 11f, 21f);
        Check(a != null && m.Find(5UL, 0, a) == null, "empty memo answers nothing");
        Check(SocialJigMemoCore.Fails(NoDest) && SocialJigMemoCore.Fails(NoPath), "no destination and no path are stored");
        Check(!SocialJigMemoCore.Fails(1) && !SocialJigMemoCore.Fails(17) && !SocialJigMemoCore.Fails(18) && !SocialJigMemoCore.Fails(3) && !SocialJigMemoCore.Fails(2),
            "success, Sim blocker, locked door, aborted, plain failure are not stored");
        Check(m.Store(5UL, 0, a, 1, "ok") == SocialJigMemoCore.kNotFail && m.Count == 0, "a success is never stored");
        Check(m.Store(5UL, 0, a, 17, "blocked") == SocialJigMemoCore.kNotFail && m.Count == 0, "a Sim blocker (transient) is never stored");
        Check(m.Store(5UL, 0, a, NoDest, "nd") == SocialJigMemoCore.kStored && m.Count == 1, "no destination stored");
        Check((string)m.Find(5UL, 0, a) == "nd", "same key: the stored result");
        Check(m.Store(5UL, 0, a, NoPath, "np") == SocialJigMemoCore.kKnown && (string)m.Find(5UL, 0, a) == "nd", "a known key keeps its first result");
        Check(m.Find(6UL, 0, a) == null, "another jig: plan it");
        Check(m.Find(5UL, 1, a) == null, "the other slot role: plan it");
        Check(m.Find(5UL, 0, K(10.02f, 20f, 11f, 21f)) == null, "jig moved 2 cm: plan it");
        Check(m.Find(5UL, 0, K(10f, 20f, 11.5f, 21f)) == null, "the walking Sim moved: plan it");
        Check(m.Find(5UL, 0, SocialJigMemoCore.Cells(new float[] { 10f, 0f, 20f, 0f, 1f, 11f, 0f, 21f, 499f, 0f })) == null, "the starter moved: plan it");
        Check(m.Find(5UL, 0, SocialJigMemoCore.Cells(new float[] { 10f, 0f, 20f, 0.7f, 0.7f, 11f, 0f, 21f, 500f, 0f })) == null, "jig turned: plan it");
        Check(m.Find(5UL, 0, K(10.001f, 20.002f, 11f, 21f)) != null, "float noise under half a centimetre: same key");
        Check(SocialJigMemoCore.Cells(new float[] { float.NaN, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f }) == null, "NaN: no key");
        Check(SocialJigMemoCore.Cells(new float[] { float.PositiveInfinity, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f }) == null, "infinity: no key");
        Check(SocialJigMemoCore.Cells(new float[] { 1e12f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f }) == null, "out of range: no key");
        Check(SocialJigMemoCore.Cells(new float[3]) == null, "wrong length: no key");
        Check(m.Store(0UL, 0, a, NoDest, "x") == SocialJigMemoCore.kBadKey && m.Store(5UL, 0, null, NoDest, "x") == SocialJigMemoCore.kBadKey
            && m.Store(5UL, 0, K(1f, 1f, 1f, 1f), NoDest, null) == SocialJigMemoCore.kBadKey, "no jig id, no key, no payload: not stored");
        Check(m.Find(0UL, 0, a) == null && m.Find(5UL, 0, null) == null, "no jig id or no key: plan it");
        int[] mine = (int[])a.Clone(); a[0] = 999;
        Check(m.Find(5UL, 0, mine) != null, "the memo keeps its own copy of the key");

        // bound
        SocialJigMemoCore b = new SocialJigMemoCore();
        for (int i = 0; i < SocialJigMemoCore.kMax; i++) b.Store(1UL, 0, K(i, 0f, 0f, 0f), NoPath, i);
        Check(b.Count == SocialJigMemoCore.kMax, "full memo");
        Check(b.Store(1UL, 0, K(500f, 0f, 0f, 0f), NoPath, 1) == SocialJigMemoCore.kFull && b.Count == SocialJigMemoCore.kMax, "past the bound: refused, nothing dropped");
        Check(b.Find(1UL, 0, K(3f, 0f, 0f, 0f)) != null, "full memo still answers its keys");

        // the placement model: the memo never changes the pick, only the plan count
        Dictionary<string, int> world = new Dictionary<string, int>();
        world["P"] = NoDest; world["Q"] = NoPath; world["R"] = 1; world["S"] = 1;
        string[][] cases = {
            new string[] { "P", null, "P" },   // the player's case: starter far, steps 0 and 2 on one spot
            new string[] { "P", "P", "P" },    // starter near: one spot three times (6 plans in EA)
            new string[] { "P", "R", "P" },    // a later step succeeds
            new string[] { "P", "P", "R" },
            new string[] { "R", "P", "P" },    // the first succeeds
            new string[] { "Q", "Q", "S" },
            new string[] { null, null, null },
            new string[] { "P", "Q", "P" },
        };
        int[] wantPlansOff = { 4, 6, 4, 6, 2, 6, 0, 6 }, wantPlansOn = { 2, 2, 4, 4, 2, 4, 0, 4 };
        for (int i = 0; i < cases.Length; i++)
        {
            int pOff, pOn, aOff, aOn;
            int off = Place(cases[i], world, false, out pOff, out aOff), on = Place(cases[i], world, true, out pOn, out aOn);
            Check(off == on, "case " + i + ": same pick with and without the memo (" + off + " / " + on + ")");
            Check(pOff == wantPlansOff[i] && pOn == wantPlansOn[i], "case " + i + ": plans " + pOff + " -> " + pOn);
            Check(aOff == 0 && (pOff - pOn) == 2 * aOn, "case " + i + ": each answer saves a plan and its replan");
        }

        Console.WriteLine(sFails == 0 ? "socialjigmemo selftest: ok" : "socialjigmemo selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
