using System;
using Ts3Fixes;

// Offline checks of StrayCapCore (mods/ts3fixes/src/StrayCap.cs, docs/2051). The mutant rows are EA's own behaviour:
// each one must give the result the fix is there to change.
static class StrayCapTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    // EA: a spawn goes ahead whenever the pool has a free member (StrayPetHelper, GetNPCAnimalDescription, SpawnNPCUnicorn)
    static bool EaMaySpawn(int poolCount, int active) { return active < poolCount; }

    // One herd tick over pool horses 0..p-1 (lead = l): EA's loop calls SpawnWildHorse for every horse not in the world,
    // with the straycap gate when fixed. Returns the horses in the world after the tick.
    static bool[] Tick(bool[] inWorld, int cap, int l, bool fixedGate)
    {
        bool[] w = (bool[])inWorld.Clone();
        int p = w.Length;
        for (int k = 0; k < p; k++)
        {
            if (w[k]) continue;
            int others = 0;
            for (int j = 0; j < p; j++) if (j != k && w[j]) others++;
            if (!fixedGate || StrayCapCore.HerdMay(cap, p, others, l >= 0 && !w[l], k == l)) w[k] = true;
        }
        return w;
    }

    // the herd trim before EA's tick: the newest horses out go home (the lead kept while cap > 0)
    static bool[] Trim(bool[] inWorld, int cap, int l)
    {
        bool[] w = (bool[])inWorld.Clone();
        int p = w.Length, inst = 0;
        for (int k = 0; k < p; k++) if (w[k]) inst++;
        bool keepLead = cap > 0 && l >= 0;
        int need = StrayCapCore.Excess(cap, p, inst, 0, keepLead && !w[l] ? 1 : 0);
        for (int k = p - 1; k >= 0 && need > 0; k--)
        {
            if (!w[k] || (keepLead && k == l)) continue;
            w[k] = false;
            need--;
        }
        return w;
    }

    static int Count(bool[] w) { int n = 0; foreach (bool b in w) if (b) n++; return n; }

    static int Main()
    {
        // 1. the cap
        Check(StrayCapCore.Cap(true, 4, false) == 4, "cap = EA's (or Register's) pool maximum");
        Check(StrayCapCore.Cap(true, 4, true) == 0, "kMaxStraysInWorld 0 / kChanceOfSpawningUnicorn 0: cap 0");
        Check(StrayCapCore.Cap(false, 4, false) == -1, "no pool config: no cap known (EA's behaviour)");
        Check(StrayCapCore.Cap(true, -2, false) == 0, "a negative maximum counts as 0");

        // 2. the cheap test: a pool within its cap can never put more than the cap in the world (stock caps)
        Check(StrayCapCore.Within(4, 3) && StrayCapCore.Within(4, 4) && StrayCapCore.Within(0, 0) && StrayCapCore.Within(-1, 9), "pool <= cap, or no cap: EA as it is");
        Check(!StrayCapCore.Within(0, 2) && !StrayCapCore.Within(2, 5), "pool over its cap: checked");

        // 3. spawn gate
        Check(EaMaySpawn(3, 0), "mutant (EA): cap 0 with members left in the pool still spawns");
        Check(!StrayCapCore.MaySpawn(0, 3, 0), "cap 0: no spawn");
        Check(!StrayCapCore.MaySpawn(2, 5, 2) && StrayCapCore.MaySpawn(2, 5, 1), "pool over its cap: spawn only under the cap");
        bool never = true;
        for (int cap = 0; cap <= 6; cap++)
            for (int pool = 0; pool <= 9; pool++)
                for (int active = 0; active < pool; active++)
                    if (StrayCapCore.MaySpawn(cap, pool, active) && active + 1 > Math.Max(cap, pool <= cap ? pool : cap)) never = false;
        Check(never, "no spawn ever takes the type past its cap (cap 0..6, pool 0..9)");
        bool same = true;
        for (int cap = 0; cap <= 6; cap++)
            for (int pool = 0; pool <= cap; pool++)
                for (int active = 0; active < pool; active++)
                    if (StrayCapCore.MaySpawn(cap, pool, active) != EaMaySpawn(pool, active)) same = false;
        Check(same, "pool within its cap (stock): every spawn EA makes still happens");

        // 4. herd tick: EA respawns every pool horse; fixed, only up to the cap, the lead first when it is out
        bool[] none5 = new bool[5];
        Check(Count(Tick(none5, 2, 3, false)) == 5, "mutant (EA): the herd tick respawns all 5 horses past a cap of 2");
        Check(Count(Tick(none5, 0, 3, true)) == 0, "cap 0: no horse");
        bool[] t2 = Tick(none5, 2, 3, true);
        Check(Count(t2) == 2 && t2[3], "cap 2 of 5: 2 horses, the lead among them");
        Check(Count(Tick(none5, 5, 3, true)) == 5 && Count(Tick(new bool[3], 4, 0, true)) == 3, "pool within its cap: EA's full herd");
        bool herd = true;
        for (int p = 1; p <= 7; p++)
            for (int cap = 0; cap <= 8; cap++)
                for (int l = -1; l < p; l++)
                    for (int mask = 0; mask < (1 << p); mask++)
                    {
                        bool[] w = new bool[p];
                        for (int k = 0; k < p; k++) w[k] = (mask & (1 << k)) != 0;
                        bool[] a = Tick(Trim(w, cap, l), cap, l, true);
                        bool[] b = Tick(Trim(a, cap, l), cap, l, true);  // a second tick changes nothing
                        int want = p <= cap ? p : cap;
                        if (Count(a) != want || Count(b) != want) herd = false;
                        if (p > cap && cap > 0 && l >= 0 && !a[l]) herd = false;
                        if (p <= cap && Count(Trim(w, cap, l)) != Count(w)) herd = false;
                    }
        Check(herd, "trim + tick, every start (pool 1..7, cap 0..8, any lead): min(pool, cap) horses out, the lead among them, stable");

        // 5. over-cap trim
        Check(StrayCapCore.Excess(2, 5, 5, 1, 0) == 2, "5 out, 1 leaving, cap 2: 2 more go home");
        Check(StrayCapCore.Excess(0, 3, 3, 0, 0) == 3, "cap 0: every one goes home");
        Check(StrayCapCore.Excess(4, 4, 4, 0, 0) == 0 && StrayCapCore.Excess(-1, 9, 9, 0, 0) == 0, "within the cap or no cap: none");
        Check(StrayCapCore.Excess(2, 5, 2, 0, 1) == 1 && StrayCapCore.Excess(0, 3, 3, 0, 1) == 3, "a slot kept for a lead horse that is out");

        // 6. deer and raccoons at role time
        Check(StrayCapCore.RoleKeep(2, 3, true, 0, 3) && StrayCapCore.RoleKeep(2, 3, true, 1, 3) && !StrayCapCore.RoleKeep(2, 3, true, 2, 3), "cap 2: the first two role holders stay, the third ends its role");
        Check(!StrayCapCore.RoleKeep(0, 1, true, 0, 1), "mutant (EA keeps the role at cap 0): fixed, the role ends");
        Check(StrayCapCore.RoleKeep(2, 2, true, 1, 2), "pool within its cap: EA's roles stay");
        Check(!StrayCapCore.RoleKeep(0, 0, false, 0, 0) && !StrayCapCore.RoleKeep(1, 1, false, 0, 1) && StrayCapCore.RoleKeep(2, 1, false, 0, 1), "an animal in a role but in no pool stays only while the pool leaves room");
        Check(StrayCapCore.RoleKeep(-1, 5, false, 4, 5), "no cap known: EA's");

        // 7. orphan sweep: only all seven conditions
        int yes = 0;
        for (int m = 0; m < 128; m++)
        {
            bool r = StrayCapCore.Orphan((m & 1) != 0, (m & 2) != 0, (m & 4) != 0, (m & 8) != 0, (m & 16) != 0, (m & 32) != 0, (m & 64) != 0);
            if (r) { yes++; if (m != 3) yes += 100; }
        }
        Check(yes == 1, "orphan: an animal in the pet household, in no pool, not player, not in a live role, not busy, not leaving; nothing else");

        Console.WriteLine((sFail == 0 ? "ok " : "FAILED ") + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
