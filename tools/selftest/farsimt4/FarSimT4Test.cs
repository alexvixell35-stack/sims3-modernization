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
        public bool Broken, Lie, Destroyed;   // Lie: Rebuild reports success but no Sim appears; Destroyed: EA destroys the new Sim at once
        public int Rebuilds;
        public bool HasSim(ulong id) { return Sims.Contains(id); }
        public ulong Doomed;   // destroyed, EA's Dispose not run yet: HasSim still answers true
        public bool Going(ulong id) { return id == Doomed; }
        public bool Rebuild(ulong id) { Rebuilds++; if (!Broken && !Lie) Sims.Add(id); if (Destroyed) Doomed = id; return !Broken; }
        public readonly List<ulong> Claimed = new List<ulong>();
        public bool LostThrows, LostLate;   // LostLate: a claim after Forget, when the game side has no description any more
        public void Lost(ulong id) { if (Forgot.Contains(id)) LostLate = true; Claimed.Add(id); if (LostThrows) throw new Exception("claim"); }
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
        {
            C td = new C(); Ops od = new Ops(); od.Destroyed = true;
            td.Held(41, 0);
            Check(td.Wake(41, C.KStory, od) == 2 && string.Join(",", od.Claimed) == "41" && td.Restores == 0, "a new Sim that EA destroys at once is lost, not rebuilt: claimed");
        }

        // a failed rebuild in the save flush is claimed before Forget, so the save makes the Sim or refuses by name: 31 with a home, 32 without
        for (int mode = 0; mode < 3; mode++)   // 0: the rebuild fails, 1: it says ok but leaves no Sim, 2: the claim throws too
        {
            C tl = new C(); Ops ol = new Ops();
            tl.Held(31, 0); tl.Held(32, 0); tl.Held(33, 0);
            ol.Sims.Add(33);
            ol.Broken = mode != 1; ol.Lie = mode == 1; ol.LostThrows = mode == 2;
            Check(tl.Flush(ol, true) == 2 && tl.Count == 0, "lost " + mode + ": both left, the later ids served");
            Check(string.Join(",", ol.Claimed) == "31,32" && !ol.LostLate && ol.Forgot.Count == 3, "lost " + mode + ": each claimed once, before Forget; one with a Sim is not");
            Check(tl.Errors == (mode == 2 ? 2 : 0), "lost " + mode + ": a throw in the claim is counted");
            foreach (bool saveMakes in new bool[] { false, true })
            {
                HashSet<ulong> made = new HashSet<ulong>();
                UnloadDesimCore.SaveCount n = UnloadDesimCore.SaveMake(new ulong[0], ol.Claimed,
                    delegate (ulong id) { return UnloadDesimCore.SaveDecide(made.Contains(id), false, false, false, C.OddAtSave(true, id == 32)); },
                    delegate (ulong id, int attempt) { if (saveMakes) made.Add(id); return saveMakes; });
                Check(string.Join(",", n.Lost) == (saveMakes ? "" : "31,32") && n.Made == (saveMakes ? 2 : 0), "lost " + mode + ": the save makes both or refuses both by name");
            }
        }
        Check(C.OddAtSave(false, true) && !C.OddAtSave(false, false) && !C.OddAtSave(true, true), "odd at save: EA's own Sim-less NPC stays EA's, a lost rebuild does not");

        // a demote that threw: before the record the refs go; with it a Sim that stays gets its things back, one that goes stays held
        {
            C td = new C(); Ops od = new Ops();
            od.Sims.Add(41); od.Sims.Add(42); od.Sims.Add(43);
            Check(!td.DemoteThrew(41, false, od) && string.Join(",", od.Forgot) == "41", "demote threw before the record: refs dropped, nothing to give back");
            td.Held(42, 0);
            Check(td.DemoteThrew(42, false, od) && !td.Has(42) && string.Join(",", od.Forgot) == "41,42", "demote threw, Sim stays: record ends, things go back");
            td.Held(43, 0);
            Check(!td.DemoteThrew(43, true, od) && td.Has(43) && !od.Forgot.Contains(43), "demote threw after the destroy: still held, refs kept");
            od.Sims.Remove(43);
            Check(td.Wake(43, C.KNear, od) == 1 && td.Errors == 3 && td.Conflicts == 0, "demote threw after the destroy: a later wake makes the Sim");
        }

        // a wake or a flush in the tick of the demote: the destroyed Sim still counts as a Sim, the record must not end on it
        {
            C tg = new C(); Ops og = new Ops();
            og.Sims.Add(51); og.Doomed = 51;
            tg.Held(51, 0);
            Check(tg.Wake(51, C.KScope, og) == 0 && tg.Flush(og, false) == 0 && tg.Has(51) && tg.Foreign == 0 && og.Forgot.Count == 0 && og.Rebuilds == 0, "wake right after the destroy: still held, refs kept, no rebuild");
            og.Sims.Remove(51); og.Doomed = 0;   // EA's Dispose ran
            Check(tg.Wake(51, C.KNear, og) == 1 && og.HasSim(51) && tg.Conflicts == 0, "a wake after EA's Dispose makes the Sim");
        }

        // the frame loop with one id that always throws: the others run every frame, the thrower once a window
        {
            C tt = new C(); int threw = 0, ran = 0;
            for (long us = 0; us < 2 * C.kThrewUs; us += C.kThrewUs / 100)
                foreach (ulong id in new ulong[] { 61, 62, 63 })
                {
                    if (tt.Skips(id, us)) continue;
                    try { if (id == 61) throw new Exception("bad"); ran++; }
                    catch (Exception) { threw++; tt.Threw(id, us); }
                }
            Check(ran == 400 && threw == 2, "frame: the thrower waits out its window, the later ids never do (ran " + ran + ", threw " + threw + ")");
            C tw = new C();
            tw.Threw(61, 100); tw.Threw(62, C.kThrewUs);
            Check(tw.Skips(61, C.kThrewUs + 99) && !tw.Skips(61, C.kThrewUs + 100) && !tw.Skips(62, C.kThrewUs + 100), "frame: a later throw does not stretch the window");
            tw.Threw(61, 100);
            Check(!tw.Skips(61, 50), "frame: a clock that went back does not hold an id");
        }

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

        // age rule (docs/1040): teen and elder only with the switch; elders need Hook A; ghost teens and elders refused
        Check(C.AgeTake(2, true, false, false, true) == C.AOk, "age: young adult / adult as before (switch off, no hook, ghost)");
        Check(C.AgeTake(1, true, true, false, false) == C.AOk, "age: teen taken with the switch, no Hook A needed");
        Check(C.AgeTake(3, true, true, true, false) == C.AOk, "age: elder taken with the switch and Hook A");
        Check(C.AgeTake(3, true, true, false, false) == C.ANoHook, "age: elder refused without Hook A");
        Check(C.AgeTake(1, true, false, true, false) == C.ANo && C.AgeTake(3, true, false, true, false) == C.ANo, "age: switch off refuses teen and elder");
        Check(C.AgeTake(0, true, true, true, false) == C.ANo, "age: child refused");
        Check(C.AgeTake(2, false, true, true, false) == C.ANo, "age: not human refused");
        Check(C.AgeTake(1, true, true, true, true) == C.AGhost && C.AgeTake(3, true, true, true, true) == C.AGhost, "age: ghost teen / elder refused");

        Console.WriteLine(fails == 0 ? "farsimt4 selftest: all checks passed" : "farsimt4 selftest: " + fails + " check(s) FAILED");
        return fails == 0 ? 0 : 1;
    }
}
