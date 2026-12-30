// Offline self-check of the autqueuehh turn rules (mods/ts3fixes/src/AutQueueCore.cs, docs/983).
// A model of EA's AutonomyManager (two lists, alternating turn, one pick a pass) is driven with the same random arrivals
// three times: EA's order, compare mode, and the fix.
using System;
using System.Collections.Generic;
using Ts3Fixes;

static class AutQueueTest
{
    static int sFail, sChecks;
    static void Check(bool ok, string what) { sChecks++; if (!ok) { sFail++; Console.WriteLine("FAIL: " + what); } }

    sealed class Ent { public int Id, Kind, Born; }
    static int KindOf(Ent e) { return e.Kind; }

    sealed class Model
    {
        public LinkedList<Ent> High = new LinkedList<Ent>(), Low = new LinkedList<Ent>();
        bool mLowNext;
        // EA's GetNextAutonomyQueue
        public LinkedList<Ent> Next()
        {
            LinkedList<Ent> a = mLowNext ? Low : High, b = mLowNext ? High : Low;
            mLowNext = !mLowNext;
            return a.Count != 0 ? a : b.Count != 0 ? b : null;
        }
    }

    sealed class Result
    {
        public List<int> Order = new List<int>();
        public long HhWait, NpcWait; public int HhN, NpcN, HhMax, NpcMax, MaxRunSeen, Moved, Left;
    }

    // mode 0 EA, 1 compare (hook in, act off), 2 fix
    static Result Run(int seed, int mode, int maxRun, int passes, int npcPer100, int hhPer100)
    {
        Random rng = new Random(seed);
        Model m = new Model();
        Result r = new Result();
        AutQueueKind<Ent> kind = KindOf;
        int id = 0, run = 0, streak = 0;
        for (int t = 0; t < passes; t++)
        {
            // arrivals (the same stream in every mode: the generator is not read anywhere else)
            for (int k = 0; k < 3; k++)
            {
                int roll = rng.Next(100), lod = rng.Next(4);
                if (roll < npcPer100) (lod == 0 ? m.High : m.Low).AddLast(new Ent { Id = id++, Kind = AutQueueCore.kKindNpc, Born = t });
                else if (roll < npcPer100 + hhPer100) m.High.AddLast(new Ent { Id = id++, Kind = AutQueueCore.kKindHousehold, Born = t });
            }
            LinkedList<Ent> q = m.Next();
            if (q == null) continue;
            int before = m.High.Count + m.Low.Count;
            bool npcWaits = false;
            foreach (Ent e in m.High) if (e.Kind == AutQueueCore.kKindNpc) { npcWaits = true; break; }
            if (!npcWaits) foreach (Ent e in m.Low) if (e.Kind == AutQueueCore.kKindNpc) { npcWaits = true; break; }
            if (mode != 0)
            {
                int what; bool moved;
                Ent head = q.First.Value;
                LinkedList<Ent> got = AutQueueCore.Pick(q, q == m.High ? m.Low : m.High, kind, mode == 2, maxRun, ref run, out what, out moved);
                if (mode == 1) Check(got == q && q.First.Value == head, "compare mode moved an entry");
                if (moved) r.Moved++;
                q = got;
            }
            Check(m.High.Count + m.Low.Count == before, "an entry was added or dropped");
            Ent p = q.First.Value;
            q.RemoveFirst();
            r.Order.Add(p.Id);
            int wait = t - p.Born;
            if (p.Kind == AutQueueCore.kKindHousehold)
            {
                r.HhN++; r.HhWait += wait; if (wait > r.HhMax) r.HhMax = wait;
                streak = npcWaits ? streak + 1 : 0;
                if (streak > r.MaxRunSeen) r.MaxRunSeen = streak;
            }
            else { r.NpcN++; r.NpcWait += wait; if (wait > r.NpcMax) r.NpcMax = wait; streak = 0; }
        }
        r.Left = m.High.Count + m.Low.Count;
        // entries still queued count with the wait they have so far, so the totals of two orders compare
        foreach (LinkedList<Ent> l in new[] { m.High, m.Low })
            foreach (Ent e in l) { if (e.Kind == AutQueueCore.kKindHousehold) r.HhWait += passes - e.Born; else r.NpcWait += passes - e.Born; }
        return r;
    }

    static bool SameOrder(List<int> a, List<int> b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++) if (a[i] != b[i]) return false;
        return true;
    }

    static int Main()
    {
        // rules
        Check(AutQueueCore.Decide(false, true, 0, 2) == AutQueueCore.kEa, "no household entry: EA's order");
        Check(AutQueueCore.Decide(true, false, 9, 2) == AutQueueCore.kEa, "no NPC entry: EA's order");
        Check(AutQueueCore.Decide(true, true, 0, 2) == AutQueueCore.kHousehold, "both wait: household first");
        Check(AutQueueCore.Decide(true, true, 1, 2) == AutQueueCore.kHousehold, "run 1 of 2");
        Check(AutQueueCore.Decide(true, true, 2, 2) == AutQueueCore.kNpc, "run used up: NPC turn");
        Check(AutQueueCore.NextRun(1, true, true) == 2 && AutQueueCore.NextRun(1, true, false) == 0 && AutQueueCore.NextRun(2, false, true) == 0, "run count");
        Check(AutQueueCore.MaxRun(0) == 1 && AutQueueCore.MaxRun(-5) == 1 && AutQueueCore.MaxRun(2) == 2 && AutQueueCore.MaxRun(99) == AutQueueCore.kMaxRunCap, "max run clamp");
        Check(AutQueueCore.SatAdd(int.MaxValue - 1, 5) == int.MaxValue && AutQueueCore.SatAdd(3, 4) == 7, "saturating add");

        // list handling
        AutQueueKind<Ent> kind = KindOf;
        LinkedList<Ent> high = new LinkedList<Ent>(), low = new LinkedList<Ent>();
        Ent n1 = new Ent { Id = 1 }, n2 = new Ent { Id = 2 }, h3 = new Ent { Id = 3, Kind = 1 }, n4 = new Ent { Id = 4 }, h5 = new Ent { Id = 5, Kind = 1 };
        high.AddLast(n1); high.AddLast(n2); low.AddLast(n4); low.AddLast(h5); low.AddLast(h3);
        int run = 0, what; bool moved;
        // household only in the other list: that list is returned with the entry in front, the rest in EA's order
        LinkedList<Ent> got = AutQueueCore.Pick(high, low, kind, true, 2, ref run, out what, out moved);
        Check(got == low && low.First.Value == h5 && low.First.Next.Value == n4 && low.Last.Value == h3 && moved && what == AutQueueCore.kHousehold && run == 1, "household from the other list");
        low.RemoveFirst();
        got = AutQueueCore.Pick(low, high, kind, true, 2, ref run, out what, out moved);
        Check(got == low && low.First.Value == h3 && run == 2 && moved, "second household in a row");
        low.RemoveFirst();
        low.AddLast(new Ent { Id = 6, Kind = 1 });
        got = AutQueueCore.Pick(high, low, kind, true, 2, ref run, out what, out moved);
        Check(got == high && high.First.Value == n1 && !moved && what == AutQueueCore.kNpc && run == 0, "NPC turn is EA's head");
        // NPC turn when EA's head is a household entry: the first NPC of EA's list goes
        LinkedList<Ent> a = new LinkedList<Ent>(), b = new LinkedList<Ent>();
        Ent ha = new Ent { Id = 7, Kind = 1 }, na = new Ent { Id = 8 };
        a.AddLast(ha); a.AddLast(na);
        run = 2;
        got = AutQueueCore.Pick(a, b, kind, true, 2, ref run, out what, out moved);
        Check(got == a && a.First.Value == na && a.Last.Value == ha && what == AutQueueCore.kNpc && moved && run == 0, "NPC turn passes a household head");
        got = AutQueueCore.Pick(a, a, kind, true, 2, ref run, out what, out moved);
        Check(got == a && a.Count == 2, "same list given twice");
        Check(AutQueueCore.Pick<Ent>(null, a, kind, true, 2, ref run, out what, out moved) == null && !moved, "EA's null (both empty) stays null");
        Check(AutQueueCore.Pick(b, a, kind, true, 2, ref run, out what, out moved) == b && !moved, "empty list stays");

        // freshfirst (docs/12617): fresh before repeat, one repeat after the run, household entries untouched, compare mode moves nothing
        Ent r1 = new Ent { Id = 21, Kind = AutQueueCore.kRepeat }, hx = new Ent { Id = 22, Kind = 1 }, r2 = new Ent { Id = 23, Kind = AutQueueCore.kRepeat }, f1 = new Ent { Id = 24, Kind = AutQueueCore.kFresh }, f2 = new Ent { Id = 25, Kind = AutQueueCore.kFresh };
        LinkedList<Ent> fl = new LinkedList<Ent>(new[] { r1, hx, r2, f1, f2 });
        int fr = 0;
        AutQueueCore.FreshFirst(fl, kind, false, 1, ref fr, out moved);
        Check(moved && fl.First.Value == r1, "freshfirst compare mode");
        fr = 0;
        AutQueueCore.FreshFirst(fl, kind, true, 1, ref fr, out moved);
        Check(moved && fl.First.Value == f1 && fl.First.Next.Value == r1 && fl.Count == 5 && fr == 1, "fresh entry first");
        fl.RemoveFirst();
        AutQueueCore.FreshFirst(fl, kind, true, 1, ref fr, out moved);
        Check(!moved && fl.First.Value == r1 && fr == 0, "repeat turn after the run");
        fl = new LinkedList<Ent>(new[] { r1, r2 });
        AutQueueCore.FreshFirst(fl, kind, true, 1, ref fr, out moved);
        Check(!moved && fl.First.Value == r1, "one class keeps the order");
        Check(AutQueueCore.FoundNothing(1f, 3f, true) && !AutQueueCore.FoundNothing(3f, 1f, true) && !AutQueueCore.FoundNothing(1f, 3f, false) && !AutQueueCore.FoundNothing(-1f, 3f, true), "found nothing");

        // model runs: light, balanced and saturated load, several run caps
        // arrivals per pass = 3 x (NPC + household) / 100: 0.54, 0.78, 0.93 (stable), then 1.92 and 1.95 (overloaded)
        int[][] loads = { new[] { 15, 3 }, new[] { 22, 4 }, new[] { 28, 3 }, new[] { 34, 30 }, new[] { 5, 60 } };
        long hhEa = 0, hhFix = 0, npcEa = 0, npcFix = 0, hhN = 0, npcN = 0;
        for (int seed = 1; seed <= 40; seed++)
            foreach (int[] load in loads)
                for (int maxRun = 1; maxRun <= 4; maxRun++)
                {
                    const int passes = 4000;
                    Result ea = Run(seed, 0, maxRun, passes, load[0], load[1]), cmp = Run(seed, 1, maxRun, passes, load[0], load[1]), fix = Run(seed, 2, maxRun, passes, load[0], load[1]);
                    string tag = " (seed " + seed + ", load " + load[0] + "/" + load[1] + ", run " + maxRun + ")";
                    Check(SameOrder(ea.Order, cmp.Order), "compare mode changed the order" + tag);
                    Check(fix.Order.Count == ea.Order.Count && fix.Left == ea.Left, "pick count differs: the fix is order only" + tag);
                    // every entry is picked at most once, and the picked set is a set of real ids
                    HashSet<int> seen = new HashSet<int>();
                    bool dup = false;
                    foreach (int i in fix.Order) if (!seen.Add(i)) dup = true;
                    Check(!dup, "an entry was picked twice" + tag);
                    Check(fix.MaxRunSeen <= maxRun, "household run " + fix.MaxRunSeen + " over the cap while an NPC waited" + tag);
                    // household arrivals under the household share (maxRun of maxRun + 1 passes): never fewer household picks
                    // and never more household wait than under EA's order. Above it the queue is household-bound and the NPC
                    // turn is what the cap is for.
                    if (load[1] * 3 * (maxRun + 1) < 100 * maxRun)
                    {
                        Check(fix.HhN >= ea.HhN, "fewer household picks" + tag);
                        Check(fix.HhWait <= ea.HhWait, "household wait rose" + tag);
                        // order only: every pass the household gains is a pass an NPC waits (same arrivals, same pick count)
                        Check(fix.HhWait + fix.NpcWait == ea.HhWait + ea.NpcWait, "total wait changed: not a pure reorder" + tag);
                        hhEa += ea.HhWait; hhFix += fix.HhWait; npcEa += ea.NpcWait; npcFix += fix.NpcWait; hhN += fix.HhN; npcN += fix.NpcN;
                    }
                }
        Check(hhFix * 4 < hhEa, "household wait not cut to under a quarter over the unsaturated runs (" + hhFix + " vs " + hhEa + ")");

        Console.WriteLine(sFail == 0 ? "autqueue selftest: " + sChecks + " checks OK (model, unsaturated loads: household wait mean " + (hhEa / (double)hhN).ToString("0.0") + " -> " + (hhFix / (double)hhN).ToString("0.0") + " passes, NPC " + (npcEa / (double)npcN).ToString("0.0") + " -> " + (npcFix / (double)npcN).ToString("0.0") + ")" : "autqueue selftest: " + sFail + " of " + sChecks + " FAILED");
        return sFail == 0 ? 0 : 1;
    }
}
