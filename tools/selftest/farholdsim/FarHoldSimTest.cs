// Offline self-check of FS-8 (mods/ts3fixes/src/FarHoldSimCore.cs with FarHoldCore.cs; docs/340 §6.3, docs/355 §8.2):
// the due walk against a binary min-heap with EA's documented rules (0-based, children 2i+1 / 2i+2; a head fires while its
// due tick < now; a repeating timer re-queued at the first period not earlier than now; a re-time queues a clone and
// clears the old one; docs/346 §1), run tick by tick with Sims held and released. Checked: (1) every alarm fires on the
// same tick and in the same order as a run with no hold (no freeze); (2) no alarm fires while its owner is held; (3) a
// cleared clone does not wake (re-timed later), a re-timed earlier alarm wakes at its new tick; (4) the walk never takes a
// node out (heap size unchanged), so a save sees every timer; (5) the walk visits exactly the due nodes; (6) FarHoldSim's
// answers (off, shadow, not ready, player, owner conflict); (7) the save check's verdict (SaveWhy). Mutation case: a walk that reads only the heap head (a held
// timer behind a due timer of another owner) must be caught by checks (2).
using System;
using System.Collections.Generic;
using Ts3Fixes;
using C = Ts3Fixes.FarHoldSimCore;

static class FarHoldSimTest
{
    static int fails;
    static void Check(bool ok, string what) { if (!ok) { fails++; Console.WriteLine("FAIL " + what); } }

    sealed class T { public int Id; public long Due, Period; public ulong Owner; public bool Cleared; }

    // A plain binary min-heap (our own), the shape the walk assumes.
    sealed class Heap : C.IHeap
    {
        public readonly List<long> K = new List<long>();
        public readonly List<T> V = new List<T>();
        public int Count { get { return K.Count; } }
        public long Key(int i) { return K[i]; }
        public ulong Owner(int i) { T t = V[i]; return !t.Cleared && t.Owner != 0 && FarHoldCore.IsSimHeld(t.Owner) ? t.Owner : 0; }
        public void Add(long k, T v)
        {
            K.Add(k); V.Add(v);
            int i = K.Count - 1;
            while (i > 0) { int p = (i - 1) / 2; if (K[p] <= K[i]) break; Swap(i, p); i = p; }
        }
        public T Pop()
        {
            T top = V[0];
            int last = K.Count - 1;
            Swap(0, last); K.RemoveAt(last); V.RemoveAt(last);
            int i = 0;
            while (true)
            {
                int l = 2 * i + 1, r = l + 1, m = i;
                if (l < K.Count && K[l] < K[m]) m = l;
                if (r < K.Count && K[r] < K[m]) m = r;
                if (m == i) break;
                Swap(i, m); i = m;
            }
            return top;
        }
        void Swap(int a, int b) { long k = K[a]; K[a] = K[b]; K[b] = k; T v = V[a]; V[a] = V[b]; V[b] = v; }
    }

    sealed class World
    {
        public readonly Heap H = new Heap();
        public readonly List<string> Fires = new List<string>();
        public int FiredHeld, Wakes, NextId;
        public bool Hold, HeadOnly;
        public Dictionary<int, T> Live = new Dictionary<int, T>();

        public T Add(long due, ulong owner, long period)
        {
            T t = new T(); t.Id = ++NextId; t.Due = due; t.Owner = owner; t.Period = period;
            H.Add(due, t); Live[t.Id] = t;
            return t;
        }
        public T Retime(T t, long due)
        {
            T c = new T(); c.Id = t.Id; c.Due = due; c.Owner = t.Owner; c.Period = t.Period;
            t.Cleared = true; H.Add(due, c); Live[t.Id] = c;
            return c;
        }
        public void Tick(long now)
        {
            if (Hold)
            {
                List<ulong> ids = new List<ulong>();
                int n0 = H.Count;
                if (HeadOnly) { if (H.Count > 0 && H.Key(0) < now && H.Owner(0) != 0) ids.Add(H.Owner(0)); }
                else C.Due(H, now, ids);
                Check(H.Count == n0, "the walk took a node out");
                foreach (ulong id in ids) { FarHoldCore.ReleaseSim(id); Wakes++; }
            }
            while (H.Count > 0)
            {
                T t = H.V[0];
                if (t.Cleared) { H.Pop(); continue; }
                if (H.K[0] >= now) break;
                H.Pop();
                if (t.Period > 0) { long d = t.Due + t.Period; while (d < now) d += t.Period; t.Due = d; H.Add(d, t); }
                else Live.Remove(t.Id);
                Fires.Add(t.Id + "@" + now);
                if (t.Owner != 0 && FarHoldCore.IsSimHeld(t.Owner)) FiredHeld++;
            }
        }
    }

    // A random town: 40 Sims, timers with random dues and periods, re-times both ways, holds by a separate generator so the
    // EA event stream is the same with and without holds.
    static World Run(int seed, bool hold, bool headOnly, int ticks)
    {
        FarHoldCore.Reset();
        World w = new World(); w.Hold = hold; w.HeadOnly = headOnly;
        Random ea = new Random(seed), far = new Random(seed * 7 + 1);
        for (int i = 0; i < 300; i++) w.Add(ea.Next(1, ticks), (ulong)ea.Next(0, 41), ea.Next(4) == 0 ? ea.Next(1, 60) : 0);
        for (long now = 1; now <= ticks; now++)
        {
            if (ea.Next(3) == 0) w.Add(now + ea.Next(0, 90), (ulong)ea.Next(0, 41), ea.Next(5) == 0 ? ea.Next(1, 40) : 0);
            if (ea.Next(4) == 0 && w.Live.Count > 0)
            {
                List<int> keys = new List<int>(w.Live.Keys);
                T t = w.Live[keys[ea.Next(keys.Count)]];
                w.Retime(t, now + ea.Next(0, 120));
            }
            if (hold && far.Next(2) == 0) FarHoldCore.HoldSim((ulong)far.Next(1, 41), FarHoldCore.OwnerFS);
            w.Tick(now);
        }
        return w;
    }

    static void Main()
    {
        // (6) FarHoldSim's answers
        FarHoldCore.Reset();
        Check(C.Accept(false, true, false, false, 5, FarHoldCore.OwnerFS) == C.AOff, "not ready refused");
        Check(C.Accept(true, false, false, false, 5, FarHoldCore.OwnerFS) == C.AOff, "switch off refused");
        Check(C.Accept(true, true, true, false, 5, FarHoldCore.OwnerFS) == C.AOff, "shadow refused");
        Check(C.Accept(true, true, false, true, 5, FarHoldCore.OwnerFS) == C.APlayer, "player Sim refused");
        Check(FarHoldCore.Sims == 0, "nothing held after refusals");
        Check(C.Accept(true, true, false, false, 5, FarHoldCore.OwnerFS) == C.AOk && FarHoldCore.IsSimHeld(5), "NPC held");
        Check(C.Accept(true, true, false, false, 5, FarHoldCore.OwnerFS) == C.AOk, "same owner again");
        Check(C.Accept(true, true, false, false, 6, FarHoldCore.OwnerFO) == C.AConflict && FarHoldCore.OwnerConflict == 1, "FO may not hold a Sim");

        // (3) re-timed later: the cleared clone at the old tick does not wake; the new tick wakes before the fire
        FarHoldCore.Reset();
        World r = new World(); r.Hold = true;
        T a = r.Add(10, 7, 0);
        FarHoldCore.HoldSim(7, FarHoldCore.OwnerFS);
        for (long now = 1; now <= 40; now++)
        {
            if (now == 5) r.Retime(a, 30);
            r.Tick(now);
            if (now == 20) Check(FarHoldCore.IsSimHeld(7), "re-timed later: still held after the old tick");
        }
        Check(r.Fires.Count == 1 && r.Fires[0] == "1@31" && r.FiredHeld == 0 && r.Wakes == 1, "re-timed later fires at 31 after one wake: " + string.Join(",", r.Fires.ToArray()));
        // re-timed earlier
        FarHoldCore.Reset();
        r = new World(); r.Hold = true;
        a = r.Add(100, 7, 0);
        FarHoldCore.HoldSim(7, FarHoldCore.OwnerFS);
        for (long now = 1; now <= 40; now++) { if (now == 3) r.Retime(a, 15); r.Tick(now); }
        Check(r.Fires.Count == 1 && r.Fires[0] == "1@16" && r.FiredHeld == 0 && !FarHoldCore.IsSimHeld(7), "re-timed earlier fires at 16, released first");

        // (2) a held timer behind a due timer of another owner; the head-only mutant misses it
        for (int m = 0; m < 2; m++)
        {
            FarHoldCore.Reset();
            World b = new World(); b.Hold = true; b.HeadOnly = m == 1;
            b.Add(4, 1, 0); b.Add(5, 2, 0); b.Add(50, 3, 0);
            FarHoldCore.HoldSim(2, FarHoldCore.OwnerFS);
            for (long now = 6; now <= 10; now++) b.Tick(now);  // both due on the first tick, the held one below the head
            if (m == 0) Check(b.FiredHeld == 0 && b.Fires.Count == 2, "behind the head: woken before the fire");
            else Check(b.FiredHeld == 1, "mutation case: the head-only walk must fire a held timer (the check must see it)");
        }

        // (5) the walk visits exactly the due nodes
        {
            FarHoldCore.Reset();
            Heap h = new Heap();
            Random g = new Random(3);
            for (int i = 0; i < 500; i++) { T t = new T(); t.Owner = 1; h.Add(g.Next(0, 1000), t); }
            for (long now = 0; now <= 1000; now += 37)
            {
                int due = 0;
                for (int i = 0; i < h.Count; i++) if (h.K[i] < now) due++;
                int v0 = C.Visited;
                C.Due(h, now, new List<ulong>());
                Check(C.Visited - v0 == due, "visited " + (C.Visited - v0) + " of " + due + " due nodes at " + now);
            }
        }

        // (1) + (2) + (4): random towns, same fires as with no hold, never a fire while held; the mutant is caught
        int mutantHeld = 0;
        for (int seed = 1; seed <= 40; seed++)
        {
            World v = Run(seed, false, false, 600), h = Run(seed, true, false, 600), mu = Run(seed, true, true, 600);
            Check(string.Join(",", v.Fires.ToArray()) == string.Join(",", h.Fires.ToArray()), "seed " + seed + ": fires differ from the run with no hold (frozen or moved)");
            Check(h.FiredHeld == 0, "seed " + seed + ": " + h.FiredHeld + " fires while held");
            Check(h.Wakes > 0, "seed " + seed + ": no wake at all (the town held nobody)");
            mutantHeld += mu.FiredHeld;
        }
        Check(mutantHeld > 0, "mutation case: the head-only walk fired no held timer in 40 towns (the checks would not catch it)");

        // (7) the save check's verdict: EA's own add on a running clock is not a hold defect, a taken-out timer always is
        Check(C.SaveWhy(true, true, 5, 5, 5, 5, 0, 0, 1) == null, "save: on arm, counts kept, clock stopped must pass");
        Check(C.SaveWhy(false, false, 4, 4, 4, 4, 0, 0, 0) == null, "save: off arm, hold refused, counts kept must pass");
        string run = C.SaveWhy(true, true, 5, 5, 6, 6, 0, 1, 1) ?? "";  // 2026-12-04 farstack4b-1204: 5 -> 6 in both, clock running
        Check(run.Contains("clock moved") && !run.Contains("taken out"), "save: an EA add on a running clock must fail as a moved clock, got: " + run);
        Check((C.SaveWhy(true, true, 5, 5, 6, 6, 0, 0, 1) ?? "").Contains("across the save"), "save: a count change with the clock stopped must fail");
        Check((C.SaveWhy(true, true, 5, 5, 4, 5, 0, 0, 1) ?? "").Contains("taken out"), "save: a timer in the table and not in the queue must fail as taken out");
        Check((C.SaveWhy(true, true, 4, 5, 4, 5, 0, 99, 1) ?? "").Contains("taken out"), "save: taken out wins over a moved clock");
        Check((C.SaveWhy(true, false, 5, 5, 5, 5, 0, 0, 1) ?? "").Contains("refused"), "save: on arm with the hold refused must fail");
        Check((C.SaveWhy(false, true, 5, 5, 5, 5, 0, 0, 0) ?? "").Contains("farhold off"), "save: off arm with the hold accepted must fail");
        Check((C.SaveWhy(true, true, 5, 5, 5, 5, 1, 0, 1) ?? "").Contains("parked"), "save: a parked Sim must fail");
        Check((C.SaveWhy(true, true, 5, 5, 5, 5, 0, 0, 0) ?? "").Contains("no save"), "save: on arm with no save in between must fail (hollow)");

        Console.WriteLine(fails == 0 ? "farholdsim selftest: PASS (mutant fired " + mutantHeld + " held timers, caught)" : "farholdsim selftest: " + fails + " FAIL");
        Environment.Exit(fails == 0 ? 0 : 1);
    }
}
