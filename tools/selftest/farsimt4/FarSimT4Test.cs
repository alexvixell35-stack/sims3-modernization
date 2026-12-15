using System;
using System.Collections.Generic;
using Ts3Fixes;
using C = Ts3Fixes.FarSimT4Core;

// Offline self-check of FS-16 (mods/ts3fixes/src/FarSimT4Core.cs, docs/355 §8.7): demote eligibility (scope first, every
// refusal reason), the frame's wake reasons, wake first before EA's code, P4 (built by another path), the save flush and
// the quit reset. Mutation case: a rebuild that leaves the description with no Sim must count a conflict and a save left.
static class FarSimT4Test
{
    static int fails;
    static void Check(bool ok, string what) { if (!ok) { fails++; Console.WriteLine("FAIL " + what); } }

    // Fake game side: ids with a Sim object; Rebuild gives one unless the mutation is on.
    sealed class Ops : C.IOps
    {
        public readonly HashSet<ulong> Sims = new HashSet<ulong>();
        public readonly List<ulong> Forgot = new List<ulong>();
        public bool Broken, Lie;   // Lie: Rebuild reports success but no Sim appears
        public int Rebuilds;
        public bool HasSim(ulong id) { return Sims.Contains(id); }
        public bool Rebuild(ulong id) { Rebuilds++; if (!Broken && !Lie) Sims.Add(id); return !Broken; }
        public void Forget(ulong id) { Forgot.Add(id); }
    }

    static C.Facts Good()
    {
        C.Facts f = new C.Facts();
        f.On = f.Parked = f.AtHome = f.OnHomeLot = f.AgeOk = f.CareerOk = true;
        f.FarCm = 45000; f.GapCm = 5000; f.DistCm = 60000;
        f.ParkedTicks = 100; f.DwellTicks = 50;
        return f;
    }

    static int Main()
    {
        // wake first while EA deletes the description or the world ends: dropped, no rebuild, no conflict
        Check(C.WakeRebuilds(false, true), "wake rebuilds");
        Check(!C.WakeRebuilds(true, true), "no rebuild at a world end");
        Check(!C.WakeRebuilds(false, false), "no rebuild of a deleted description");
        {
            C dt = new C(); Ops dop = new Ops();
            Check(!dt.Drop(7, dop) && dt.Dropped == 0 && dop.Forgot.Count == 0, "drop of an unknown id does nothing");
            dt.Held(7, 1);
            Check(dt.Drop(7, dop) && !dt.Has(7) && dt.Dropped == 1 && dop.Forgot.Count == 1 && dop.Rebuilds == 0 && dt.Conflicts == 0, "drop forgets with no rebuild");
        }
        // eligibility: the good case, then each reason alone
        C.Facts f = Good();
        Check(C.Eligible(f, false) == C.ROk, "eligible");
        Check(C.Eligible(f, true) == C.RHave, "already held");
        f = Good(); f.On = false; Check(C.Eligible(f, false) == C.ROff, "switch off");
        f = Good(); f.Player = true; Check(C.Eligible(f, false) == C.RPlayer, "player");
        f = Good(); f.Player = true; f.Parked = false; f.AgeOk = false; f.Forced = true; Check(C.Eligible(f, false) == C.RPlayer, "player wins over every other reason, also forced");
        f = Good(); f.Parked = false; Check(C.Eligible(f, false) == C.RNotParked, "not parked");
        f = Good(); f.Excl = 8; Check(C.Eligible(f, false) == C.RExcl, "excluded (pregnant)");
        f = Good(); f.AgeOk = false; Check(C.Eligible(f, false) == C.RAge, "elder / teen");
        f = Good(); f.CareerOk = false; Check(C.Eligible(f, false) == C.RCareer, "beeper career");
        f = Good(); f.OnHomeLot = false; Check(C.Eligible(f, false) == C.RNotHome, "off the home lot (P3)");
        f = Good(); f.AtHome = false; Check(C.Eligible(f, false) == C.RNotHome, "not FarHome");
        f = Good(); f.OnScreen = true; Check(C.Eligible(f, false) == C.RSeen, "on screen");
        f = Good(); f.DistCm = 50000; Check(C.Eligible(f, false) == C.RSeen, "inside R_far + gap");
        f = Good(); f.ParkedTicks = 10; Check(C.Eligible(f, false) == C.RDwell, "dwell");
        f.Forced = true; Check(C.Eligible(f, false) == C.ROk, "forced skips the dwell only");

        // frame wake reasons, with hysteresis: no wake between R_far and R_far + gap
        Check(C.MustWake(true, false, true, false, 47000, 45000) == -1, "stay between R_far and the demote line");
        Check(C.MustWake(true, false, true, false, 45000, 45000) == C.KNear, "inside R_far");
        Check(C.MustWake(true, false, true, true, 90000, 45000) == C.KNear, "on screen");
        Check(C.MustWake(true, true, true, false, 90000, 45000) == C.KScope, "joined the active household");
        Check(C.MustWake(true, false, false, false, 90000, 45000) == C.KScope, "aged into elder");
        Check(C.MustWake(false, false, true, false, 90000, 45000) == C.KScope, "invalid description");

        // F4: approach wakes, one per real second
        Check(C.NearMay(5, -1), "near wake: the first one at once");
        Check(!C.NearMay(1500000, 1000000), "near wake: not twice within a second");
        Check(!C.NearMay(1000000, 1000000), "near wake: not twice in one frame");
        Check(C.NearMay(2000000, 1000000), "near wake: again after one second");
        Check(C.NearMay(500000, 1000000), "near wake: a clock that went back does not block");

        // wake first
        C t = new C();
        Ops o = new Ops();
        t.Held(1, 0); t.Held(2, 0); t.Held(3, 0); t.Held(3, 5);
        Check(t.Count == 3 && t.Demotes == 3, "held 3, a repeat is not a second demote");
        Check(t.Wake(9, C.KLevel, o) == 0 && o.Rebuilds == 0, "not ours: nothing rebuilt");
        Check(t.Wake(1, C.KLevel, o) == 1 && o.HasSim(1) && !t.Has(1) && t.Woke[C.KLevel] == 1 && t.Restores == 1, "level change: rebuilt first");
        Check(o.Forgot.Contains(1), "refs dropped after the rebuild");
        o.Sims.Add(2);
        Check(t.Wake(2, C.KAlarm, o) == 0 && t.Foreign == 1 && !t.Has(2) && o.Rebuilds == 1, "P4 at a wake: built by another path, no second build");
        Check(!t.Built(2, o) && t.Foreign == 1, "P4 twice counts once");

        // save flush: everything rebuilt, nothing left
        t.Held(4, 0);
        Check(t.Flush(o, true) == 0 && t.Count == 0 && t.LeftAtSave == 0 && t.Woke[C.KFlush] == 2, "save flush rebuilds all (3, 4)");

        // mutation: a rebuild that leaves no Sim
        t.Held(5, 0); t.Held(6, 0);
        o.Broken = true;
        Check(t.Wake(5, C.KStory, o) == 2 && t.Conflicts == 1 && t.Restores == 3, "mutation: no Sim after the wake counts a conflict, not a rebuild");
        Check(t.Flush(o, true) == 1 && t.LeftAtSave == 1 && t.Conflicts == 2, "mutation: a save flush that leaves a description with no Sim is counted");
        Check(t.Count == 0, "the table is empty after a flush either way");
        o.Broken = false; o.Lie = true; t.Held(7, 0);
        Check(t.Wake(7, C.KStory, o) == 2 && t.Conflicts == 3, "a rebuild that says ok but leaves no Sim is a conflict (ok && HasSim)");
        o.Lie = false;

        // docs/410 S2 (unloaddesimfarsave): a kept clouding take stays held through the flush, not rebuilt, not left, not forgotten
        C t3 = new C();
        Ops o3 = new Ops();
        t3.Held(20, 0); t3.Held(21, 0);
        Dictionary<ulong, bool> keep = new Dictionary<ulong, bool>();
        keep[21] = true;
        Check(t3.Flush(o3, true, keep) == 0 && t3.Kept == 1 && t3.LeftAtSave == 0, "save keep: one kept, none left");
        Check(!t3.Has(20) && t3.Has(21) && o3.Rebuilds == 1 && !o3.Forgot.Contains(21), "save keep: the other rebuilt, the kept one still held with its refs");
        Check(t3.Flush(o3, false, null) == 0 && !t3.Has(21) && t3.Kept == 1, "save keep: a flush with no keep set (switch off) rebuilds it");

        // "this hold is over" (HeldAt / Ended): what a harness check asks after a wait; the rebuilt Sim may be held again
        C t2 = new C();
        Ops o2 = new Ops();
        Check(t2.HeldAt(9) == -1 && !t2.Ended(9, -1), "held-at: a description that was never held has no hold that ended");
        t2.Held(9, 100);
        Check(t2.HeldAt(9) == 100 && !t2.Ended(9, 100), "held-at: held, the hold is not over");
        Check(t2.Wake(9, C.KLevel, o2) == 1 && t2.Ended(9, 100) && t2.HeldAt(9) == -1, "held-at: rebuilt, the hold is over");
        o2.Sims.Remove(9); t2.Held(9, 2350);
        Check(t2.Has(9) && t2.Ended(9, 100) && !t2.Ended(9, 2350), "held-at: held again is a new hold, the old one stays over (mutation: 'not held now' fails here)");

        // reserved vehicle (2026-12-05, bp-fs18-life: two held cars destroyed): back on the rebuilt Sim only when it is safe
        Check(C.CarBack(true, true, false), "the reservation returns to the rebuilt Sim");
        Check(!C.CarBack(false, true, false), "mutation guard: no reservation before, none after");
        Check(!C.CarBack(true, false, false), "mutation guard: a destroyed vehicle is never reserved again");
        Check(!C.CarBack(true, true, true), "mutation guard: a Sim that reserved another vehicle keeps it");

        // G3: an evicted household's placeholder record is dropped before a flush, never rebuilt (docs/handoff/far-gap-fix-1213.md)
        Check(C.HomeLost(true, true, false), "home lost: a placeholder record whose household has no home (evicted or moved out)");
        Check(!C.HomeLost(true, false, false), "home lost (K3): no household at all is unknown scope, never dropped");
        Check(!C.HomeLost(false, false, false), "home lost (K3): a take with no household is kept too");
        Check(!C.HomeLost(true, true, true), "home lost: not with a home");
        Check(!C.HomeLost(false, true, false), "home lost: a take with no home is a homeless townie, kept");
        {
            C tg = new C(); Ops og = new Ops();
            tg.Held(21, 0); tg.Held(22, 0); tg.Held(23, 0); tg.Held(24, 0);   // 21 evicted (placeholder kind), 22 at home, 23 a townie take, 24 no household (unknown scope)
            int dropped = tg.DropHomeLost(og, delegate (ulong id) { return C.HomeLost(id != 23, id != 24, id == 22); });
            Check(dropped == 1 && !tg.Has(21) && tg.Has(22) && tg.Has(23) && tg.Has(24) && og.Forgot.Contains(21) && !og.Forgot.Contains(24) && tg.Dropped == 1, "home lost: only the evicted record leaves, its placeholder forgotten");
            int left = tg.Flush(og, true);
            Check(left == 0 && og.Rebuilds == 3 && !og.Sims.Contains(21) && og.Sims.Contains(22) && og.Sims.Contains(24) && tg.LeftAtSave == 0 && tg.Conflicts == 0, "home lost: the save flush builds no body for the evicted household and counts no conflict");
        }

        // quit: nothing rebuilt, refs dropped
        o.Broken = false;
        t.Held(7, 0);
        int rb = o.Rebuilds;
        t.Reset(o);
        Check(t.Count == 0 && o.Rebuilds == rb && o.Forgot.Contains(7), "quit drops without a rebuild");

        // refusals count by reason
        t.Refuse(C.RPlayer); t.Refuse(C.ROk); t.Refuse(99);
        Check(t.Refused[C.RPlayer] == 1 && t.Refused[C.ROk] == 0, "refusal counters");

        Console.WriteLine(fails == 0 ? "farsimt4 selftest: all checks passed" : "farsimt4 selftest: " + fails + " check(s) FAILED");
        return fails == 0 ? 0 : 1;
    }
}
