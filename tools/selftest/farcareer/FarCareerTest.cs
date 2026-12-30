// Offline self-check of the far-Sim career step rules (mods/ts3fixes/src/FarCareerCore.cs, docs/406 §8.8).
// Built and run by run.ts (also once per mutant: every mutant must make this exit non-zero).
using System;
using System.Collections.Generic;
using Ts3Fixes;
using FC = Ts3Fixes.FarCareerCore;

static class FarCareerTest
{
    static int sFail, sPass;
    static void Ok(bool c, string what) { if (c) sPass++; else { sFail++; Console.WriteLine("FAIL " + what); } }

    // Mon-Fri 9:00-17:00, 20 / hour: DaysOfTheWeek Monday..Friday = bits 1-5
    static FC.Job Office(int up, int down)
    {
        FC.Job j = new FC.Job(); j.Start = 9f; j.Length = 8f; j.Pay = 20f; j.PtoPay = 20f; j.Days = 0x3E; j.MaxUp = up; j.MaxDown = down; return j;
    }
    static FC.Rec Rec(double fromH, float perf) { FC.Rec r = new FC.Rec(); r.Id = 0x1234ABCDUL; r.FromH = fromH; r.Perf = perf; return r; }
    static FC.Tune Fixed(float step) { FC.Tune t = new FC.Tune(); t.PerfLo = step; t.PerfHi = step; return t; }

    // EA code that throws: the record goes, the alarms come back, later ids are served, nothing is paid twice
    static void Throws()
    {
        string[] at = { "none", "settle", "pay", "levels", "rearm" };
        foreach (string bad in at)
        {
            string b = bad, log = ""; int errs = 0, pays = 0;
            FC.StepErr err = delegate(string w, Exception e) { errs++; log += "!" + w + " "; };
            Dictionary<ulong, FC.Rec> recs = new Dictionary<ulong, FC.Rec>();
            for (ulong i = 1; i <= 3; i++) { recs[i] = Rec(0, 0f); recs[i].Id = i; }
            List<ulong> armed = new List<ulong>();
            for (int pass = 0; pass < 2; pass++)
                FC.Each(new List<ulong>(recs.Keys), delegate(ulong id)
                {
                    FC.Rec r = recs[id]; bool t = id == 1;
                    FC.Reattach(
                        delegate
                        {
                            if (t && b == "settle") throw new Exception("settle");
                            FC.Accrue(r, Office(9, 0), Fixed(5f), 7 * 24, true);
                            FC.PayDue(r, delegate(long p) { pays++; if (t && b == "pay") throw new Exception("pay"); });
                        },
                        delegate { recs.Remove(id); },
                        delegate { if (t && b == "levels") throw new Exception("levels"); },
                        delegate { armed.Add(id); if (t && b == "rearm") throw new Exception("rearm"); }, err);
                }, err);
            Ok(recs.Count == 0 && armed.Count == 3, "throw in " + b + ": records dropped, alarms armed once each");
            Ok(errs == (b == "none" ? 0 : 1), "throw in " + b + ": counted once (" + log + ")");
            Ok(pays == (b == "settle" ? 2 : 3), "throw in " + b + ": no second pay");
        }

        // the settle of a Sim that stays far: a throw before EA's call keeps the amount, a throw inside it is not retried
        FC.Rec k = Rec(0, 0f); long got = 0; int calls = 0;
        FC.Accrue(k, Office(9, 0), Fixed(5f), 2 * 24, false);   // Monday; the pay is never reached
        FC.Accrue(k, Office(9, 0), Fixed(5f), 3 * 24, false);   // Tuesday
        try { FC.PayDue(k, delegate(long p) { calls++; got += p; throw new Exception("EA"); }); } catch (Exception) { }
        FC.PayDue(k, delegate(long p) { calls++; got += p; });
        Ok(calls == 1 && got == 320 && k.DuePay == 0, "kept pay is paid with the next settle, once (calls " + calls + ", " + got + ")");

        List<ulong> served = new List<ulong>(); string who = "";
        try { FC.Each(new ulong[] { 1, 2, 3 }, delegate(ulong id) { if (id == 2) throw new Exception("x"); served.Add(id); }, delegate(string w, Exception e) { who += w; }); }
        catch (Exception) { who += " (the throw left Each)"; }   // a FAIL below, not a crash
        Ok(served.Count == 2 && served[1] == 3 && who == "id=0x0000000000000002", "tick loop: a throwing id does not stop the later ids (" + who + ")");
    }

    // a strip that throws after `cut` of 4 alarms (3 = the end alarm, the one SetupNeeded reads); cut 4 = no throw
    static void StripThrows()
    {
        for (int cut = 0; cut <= 4; cut++)
            for (int clearBad = 0; clearBad < 2; clearBad++)
            {
                int n = cut, errs = 0, setups = 0; bool stored = false, early = false, bad = clearBad == 1;
                bool[] ea = { true, true, true, true };
                FC.StepErr err = delegate(string w, Exception e) { errs++; };
                bool ok = FC.Detach(
                    delegate { stored = true; },
                    delegate { early = !stored; for (int i = 0; i < 4; i++) { if (i == n) throw new Exception("strip"); ea[i] = false; } },
                    delegate { for (int i = 0; i < 4; i++) ea[i] = false; if (bad) throw new Exception("clear"); },
                    delegate
                    {
                        FC.Reattach(delegate { }, delegate { stored = false; }, delegate { },
                            delegate { if (FC.SetupNeeded(ea[3])) { setups++; for (int i = 0; i < 4; i++) ea[i] = true; } }, err);
                    }, err);
                string w0 = "strip throws at " + cut + (bad ? " and the clear throws" : "") + ": ";
                Ok(!early, w0 + "record exists before the first alarm goes");
                Ok(ok == (cut == 4) && stored == ok, w0 + "detached only when the strip finished");
                bool whole = true; foreach (bool a in ea) whole &= a != ok;
                Ok(whole && setups == (ok ? 0 : 1), w0 + "all alarms back, set up once");
                Ok(errs == (ok ? 0 : bad ? 2 : 1), w0 + "errors counted");
            }
    }

    // the FcTick hand-back loop (FarCareer.cs): one HandRule per frame; wait = next frame; gone = due dropped; else due paid once
    static long Apply(FC.Rec r, bool[] hasSim, bool[] ready, int max, out int outcome, out int frames)
    {
        outcome = FC.HWait; frames = 0;
        for (int f = 0; f < hasSim.Length; f++)
        {
            frames = f + 1;
            int h = FC.HandRule(hasSim[f], ready[f], r.Wait, max);
            outcome = h;
            if (h == FC.HWait) { r.Wait++; continue; }
            if (h == FC.HGone) { FC.TakeDue(r); return 0; }
            r.Late = h == FC.HLate;
            return FC.TakeDue(r);
        }
        return 0;
    }

    static int Main()
    {
        // detach rule: player first (even with the switch off), then off, no career, has a Sim, at work
        Ok(FC.DetachRule(true, false, false, true, true) == FC.RPlayer, "detach: player before every other refusal");
        Ok(FC.DetachRule(true, true, true, false, false) == FC.RPlayer, "detach: player refused when eligible otherwise");
        Ok(FC.DetachRule(false, false, true, false, false) == FC.ROff, "detach: switch off");
        Ok(FC.DetachRule(false, true, false, false, false) == FC.RNoCareer, "detach: no career");
        Ok(FC.DetachRule(false, true, true, true, false) == FC.RHasSim, "detach: has a Sim (not far)");
        Ok(FC.DetachRule(false, true, true, false, true) == FC.RAtWork, "detach: at work");
        Ok(FC.DetachRule(false, true, true, false, false) == FC.ROk, "detach: eligible");
        Ok(FC.kRName.Length == FC.kR && FC.kAName.Length == FC.kA, "name tables complete");

        // reattach rule: gone, player, live, released, off, stay
        Ok(FC.ReattachRule(false, true, false, false, true, true) == FC.AGone, "reattach: description gone");
        Ok(FC.ReattachRule(true, false, false, false, true, true) == FC.AGone, "reattach: job changed");
        Ok(FC.ReattachRule(true, true, true, true, true, true) == FC.APlayer, "reattach: player before live");
        Ok(FC.ReattachRule(true, true, false, true, true, true) == FC.ALive, "reattach: go-live");
        Ok(FC.ReattachRule(true, true, false, true, false, false) == FC.ALive, "reattach: live before released/off");
        Ok(FC.ReattachRule(true, true, false, false, false, true) == FC.AReleased, "reattach: left FS-16 without a Sim");
        Ok(FC.ReattachRule(true, true, false, false, true, false) == FC.AOff, "reattach: kill switch");
        Ok(FC.ReattachRule(true, true, false, false, true, true) == FC.AStay, "reattach: stays far");

        // weekday mapping: day 0 = Sunday (EA SimClock.IntToDay), Monday = bit 1
        Ok(!FC.WorksOn(0x3E, 0) && FC.WorksOn(0x3E, 1) && FC.WorksOn(0x3E, 5) && !FC.WorksOn(0x3E, 6) && !FC.WorksOn(0x3E, 7) && FC.WorksOn(0x3E, 8), "weekday mask");

        // pay over N days: one week from Sunday 0:00 = 5 shifts x 8 h x 20
        FC.Rec r = Rec(7 * 24, 0f);
        FC.Settle s = FC.Run(r, Office(9, 0), Fixed(0f), 14 * 24, false);
        Ok(s.Shifts == 5 && s.Pay == 800 && r.Shifts == 5 && r.Paid == 800, "one week: 5 shifts, 800 (got " + s.Shifts + ", " + s.Pay + ")");
        Ok(r.FromH == 14 * 24, "settled up to now");
        s = FC.Run(Rec(7 * 24, 0f), Office(9, 0), Fixed(0f), 7 * 24 + 4 * 7 * 24, false);
        Ok(s.Shifts == 20 && s.Pay == 3200, "four weeks: 20 shifts, 3200");
        Ok(FC.Run(r, Office(9, 0), Fixed(0f), 14 * 24, false).Shifts == 0, "settling the same window twice pays nothing");

        // hourly settles equal one settle (pay, shifts, performance, pending): the model does not depend on the tick rate
        FC.Tune t = new FC.Tune();
        FC.Rec a = Rec(30 * 24 + 5.5, 40f), b = Rec(30 * 24 + 5.5, 40f);
        FC.Run(a, Office(9, 0), t, 30 * 24 + 5.5 + 400 * 24, false);
        for (double h = 30 * 24 + 6.5; h <= 30 * 24 + 5.5 + 400 * 24; h += 1.0) FC.Run(b, Office(9, 0), t, h, false);
        Ok(a.Paid == b.Paid && a.Shifts == b.Shifts && a.Pending == b.Pending && Math.Abs(a.Perf - b.Perf) < 0.01f,
            "hourly settles == one settle (paid " + a.Paid + "/" + b.Paid + ", pending " + a.Pending + "/" + b.Pending + ")");
        Ok(a.Pending >= 1 && a.Pending <= 9, "400 days of plausible drift promotes at least once, within headroom (" + a.Pending + ")");

        // a running shift: waits (not paid) unless closed; closing pays pro rata and leaves FromH = now
        r = Rec(8 * 24, 10f);   // Monday 0:00
        s = FC.Run(r, Office(9, 0), Fixed(5f), 8 * 24 + 13, false);
        Ok(s.Shifts == 0 && s.Pay == 0 && r.FromH == 8 * 24 + 9, "open shift waits, FromH = its start");
        FC.Rec r2 = Rec(8 * 24, 10f);
        s = FC.Run(r2, Office(9, 0), Fixed(5f), 8 * 24 + 13, true);
        Ok(s.Partial && s.Pay == 80 && s.Shifts == 0 && r2.Perf == 10f && r2.FromH == 8 * 24 + 13, "closed shift: pro rata 4 h = 80, no performance step");
        s = FC.Run(r, Office(9, 0), Fixed(5f), 8 * 24 + 17, false);
        Ok(s.Shifts == 1 && s.Pay == 160 && r.Perf == 15f, "the waiting shift is paid in full once it ends");

        // a shift that began before the detach is EA's: not paid by the model
        r = Rec(8 * 24 + 10, 0f);
        s = FC.Run(r, Office(9, 0), Fixed(0f), 9 * 24, false);
        Ok(s.Shifts == 0 && s.Pay == 0, "shift started before the detach is not paid");

        // overnight shift (22:00 + 8 h) of the day before the window start
        FC.Job night = Office(9, 0); night.Start = 22f; night.Days = 0x7F;
        r = Rec(8 * 24 + 22, 0f);
        s = FC.Run(r, night, Fixed(0f), 9 * 24 + 5, false);
        Ok(s.Shifts == 0 && r.FromH == 8 * 24 + 22, "overnight shift open across midnight waits");
        s = FC.Run(r, night, Fixed(0f), 9 * 24 + 7, false);
        Ok(s.Shifts == 1 && s.Pay == 160, "overnight shift paid once it ends the next morning");

        // promotion threshold: >= 100 promotes, performance back to 0; no headroom caps at 100
        r = Rec(8 * 24, 98f);
        FC.Run(r, Office(1, 0), Fixed(2f), 8 * 24 + 17, false);
        Ok(r.Pending == 1 && r.Perf == 0f, "perf reaching exactly 100 promotes, perf 0");
        r = Rec(8 * 24, 97f);
        FC.Run(r, Office(1, 0), Fixed(2f), 8 * 24 + 17, false);
        Ok(r.Pending == 0 && r.Perf == 99f, "perf 99 does not promote");
        r = Rec(8 * 24, 99f);
        s = FC.Run(r, Office(0, 0), Fixed(5f), 8 * 24 + 17, false);
        Ok(r.Pending == 0 && r.Perf == 100f && s.Promotes == 0, "top level: perf capped at 100");
        r = Rec(8 * 24, 0f);
        FC.Run(r, Office(2, 0), Fixed(60f), 8 * 24 + 13 * 24, false);
        Ok(r.Pending == 2 && r.Perf == 100f, "headroom 2: at most 2 promotions, then capped");

        // demotion threshold: <= -100 demotes, never below level 1 (a far Sim never loses its job)
        r = Rec(8 * 24, -98f);
        FC.Run(r, Office(0, 1), Fixed(-2f), 8 * 24 + 17, false);
        Ok(r.Pending == -1 && r.Perf == 0f, "perf reaching exactly -100 demotes, perf 0");
        r = Rec(8 * 24, -97f);
        FC.Run(r, Office(0, 1), Fixed(-2f), 8 * 24 + 17, false);
        Ok(r.Pending == 0 && r.Perf == -99f, "perf -99 does not demote");
        r = Rec(8 * 24, -99f);
        s = FC.Run(r, Office(0, 0), Fixed(-5f), 8 * 24 + 17, false);
        Ok(r.Pending == 0 && r.Perf == -100f && s.Demotes == 0, "level 1: no demotion (no firing), perf floor -100");
        r = Rec(8 * 24, 0f);
        FC.Run(r, Office(0, 3), Fixed(-60f), 8 * 24 + 30 * 24, false);
        Ok(r.Pending == -3 && r.Perf == -100f, "down headroom 3: at most 3 demotions");

        // empty job, reversed window, bound
        Ok(FC.Run(Rec(0, 0f), new FC.Job(), t, 100, false).Shifts == 0, "no schedule: nothing");
        r = Rec(200, 0f);
        Ok(FC.Run(r, Office(0, 0), t, 100, false).Shifts == 0 && r.FromH == 200, "toH before FromH: nothing, FromH kept");
        FC.Tune small = Fixed(0f); small.MaxDays = 7;
        r = Rec(7 * 24, 0f);
        s = FC.Run(r, Office(0, 0), small, 7 * 24 + 60 * 24, false);
        Ok(s.Cut && s.Shifts <= 6 && r.FromH < 7 * 24 + 60 * 24, "bound: a long stretch is cut and continues next settle");
        Ok(FC.Run(null, Office(0, 0), t, 10, false).Shifts == 0, "null record");

        // draws: deterministic, in range, per Sim and day
        Ok(FC.U(1, 5) == FC.U(1, 5) && FC.U(1, 5) != FC.U(2, 5) && FC.U(1, 5) != FC.U(1, 6), "draws deterministic and distinct");
        double lo = 1, hi = 0, sum = 0;
        for (long d = 0; d < 2000; d++) { double u = FC.U(77, d); lo = Math.Min(lo, u); hi = Math.Max(hi, u); sum += u; }
        Ok(lo >= 0 && hi < 1 && Math.Abs(sum / 2000 - 0.5) < 0.05, "draws uniform in [0,1)");

        // reattach state equality: the record handed back equals the settle sums, and performance stays in EA's range
        r = Rec(10 * 24, 50f);
        long paid = 0; int shifts = 0;
        for (int k = 1; k <= 10; k++) { s = FC.Run(r, Office(5, 4), t, 10 * 24 + k * 24, false); paid += s.Pay; shifts += s.Shifts; }
        s = FC.Run(r, Office(5, 4), t, 20 * 24 + 12, true); paid += s.Pay; shifts += s.Shifts;
        Ok(r.Paid == paid && r.Shifts == shifts && r.Perf >= -100f && r.Perf <= 100f && r.Pending >= -4 && r.Pending <= 5, "record = sum of settles, perf in range");
        Ok(FC.Line(r).Contains("pending=" + r.Pending) && FC.Line(r).StartsWith("id=0x"), "log line");

        // ---- creation hand-back (docs/406 §9.7) ----
        // handed wins over every later state except gone / player; the 6-argument form is never handed
        Ok(FC.ReattachRule(true, true, false, true, true, true, true) == FC.AHanded, "reattach: handed before live");
        Ok(FC.ReattachRule(true, true, false, false, true, true, true) == FC.AHanded, "reattach: handed before stay (no settle twice)");
        Ok(FC.ReattachRule(true, true, true, true, true, true, true) == FC.APlayer, "reattach: player before handed");
        Ok(FC.ReattachRule(false, true, false, true, true, true, true) == FC.AGone, "reattach: gone before handed");
        Ok(FC.ReattachRule(true, true, false, false, true, true, false) == FC.AStay, "reattach: not handed stays");
        // creation rule: no record = nothing; handed already = nothing (one hand-back); a player record = must-be-0
        Ok(FC.CreationRule(false, false, false) == FC.HNone && FC.CreationRule(false, false, true) == FC.HNone, "creation: no record, nothing");
        Ok(FC.CreationRule(true, true, false) == FC.HNone, "creation: second creation before the pass, nothing");
        Ok(FC.CreationRule(true, false, true) == FC.HMust0, "creation: player record = must-be-0");
        Ok(FC.CreationRule(true, false, false) == FC.HBack, "creation: far record handed back");
        Ok(!FC.SetupNeeded(true) && FC.SetupNeeded(false), "setup: only when EA's end handle is not armed");
        Ok(FC.Runners(true, true, false) == 2 && FC.Runners(true, true, true) == 1 && FC.Runners(false, true, false) == 1
            && FC.Runners(true, false, false) == 1 && FC.Runners(false, false, false) == 0, "runners: EA + unhanded record");

        // docs/406 §9.8 pre-mortem 8 (decision 12-10): amounts at the creation, nothing paid there; applied exactly once in a later frame
        r = Rec(8 * 24, 10f);   // Monday 0:00, creation at 13:00 mid shift
        s = FC.HandCompute(r, Office(9, 0), Fixed(5f), 8 * 24 + 13);
        Ok(r.Handed && s.Partial && s.Pay == 80 && r.DuePay == 80 && r.FromH == 8 * 24 + 13 && r.Perf == 10f,
            "creation: settled to the hour pro rata, pay kept as due (" + r.DuePay + "), model stopped");
        Ok(FC.CreationRule(true, r.Handed, false) == FC.HNone && r.DuePay == 80, "creation twice: due unchanged");
        int got; int frames;
        long paid1 = Apply(r, new bool[] { true }, new bool[] { true }, 30, out got, out frames);
        Ok(got == FC.HApply && frames == 1 && paid1 == 80 && r.DuePay == 0, "apply: next frame, paid once (" + paid1 + ")");
        Ok(FC.TakeDue(r) == 0, "apply: a second take pays nothing");
        r = Rec(8 * 24, 10f); FC.HandCompute(r, Office(9, 0), Fixed(5f), 8 * 24 + 13);
        long paid2 = Apply(r, new bool[] { true, true, true, true }, new bool[] { false, false, false, true }, 30, out got, out frames);
        Ok(got == FC.HApply && frames == 4 && r.Wait == 3 && paid2 == 80 && !r.Late, "apply: waits for a set-up Sim, then once");
        r = Rec(8 * 24, 10f); FC.HandCompute(r, Office(9, 0), Fixed(5f), 8 * 24 + 13);
        bool[] yes = new bool[40], no = new bool[40]; for (int k = 0; k < 40; k++) yes[k] = true;
        long paid3 = Apply(r, yes, no, 30, out got, out frames);
        Ok(got == FC.HLate && frames == 31 && paid3 == 80 && r.Late, "apply: never set up, applied anyway after 30 frames (frames " + frames + ")");
        r = Rec(8 * 24, 10f); FC.HandCompute(r, Office(9, 0), Fixed(5f), 8 * 24 + 13);
        long paid4 = Apply(r, new bool[] { false }, new bool[] { false }, 30, out got, out frames);
        Ok(got == FC.HGone && paid4 == 0 && r.DuePay == 0, "Sim gone before the next frame: no pay");
        r = Rec(8 * 24, 10f); FC.HandCompute(r, Office(9, 0), Fixed(5f), 8 * 24 + 13);
        long paid5 = Apply(r, new bool[] { true, true, false }, new bool[] { false, false, false }, 30, out got, out frames);
        Ok(got == FC.HGone && paid5 == 0 && frames == 3, "Sim gone while waiting: no pay");
        Ok(FC.HandRule(true, false, 29, 30) == FC.HWait && FC.HandRule(true, false, 30, 30) == FC.HLate
            && FC.HandRule(true, true, 99, 30) == FC.HApply && FC.HandRule(false, true, 0, 30) == FC.HGone, "hand rule edges");
        Ok(new FC.Tune().HandWaitMax > 0 && new FC.Tune().HandWaitMax <= 120, "wait bound set (frames)");

        // caller classes C1-C12 (docs/406 §9.7): description source -> record / player, then what the creation and the apply do
        //   (a) C1 household: player, no record. (b) C2-C5 existing NPCs, (c) C10-C12 NRaas: a far worker with a record.
        //   (d) C6-C9 students, service, fresh, dead/load: no record. C12 SafeStore: a second creation before the pass.
        string[] cls = { "C1", "C2", "C3", "C4", "C5", "C6", "C7", "C8", "C9", "C10", "C11", "C12" };
        char[] kind = { 'a', 'b', 'b', 'b', 'b', 'd', 'd', 'd', 'd', 'c', 'c', 'c' };
        for (int k = 0; k < cls.Length; k++)
        {
            bool rec = kind[k] == 'b' || kind[k] == 'c', player = kind[k] == 'a';
            int h = FC.CreationRule(rec, false, player);
            if (!rec)
            {
                Ok(h == FC.HNone && FC.Runners(true, false, false) == 1, cls[k] + " (" + kind[k] + "): no record, EA's set alone");
                continue;
            }
            FC.Rec cr = Rec(8 * 24, 20f); cr.Id = (ulong)(0x100 + k);
            FC.HandCompute(cr, Office(3, 3), Fixed(5f), 8 * 24 + 13);
            bool twice = cls[k] == "C12" && FC.CreationRule(true, cr.Handed, false) != FC.HNone;   // SafeStore: second OnLoadFixup
            Ok(h == FC.HBack && !twice && FC.Runners(true, true, cr.Handed) == 1 && !FC.SetupNeeded(true)
                && FC.ReattachRule(true, true, false, true, true, true, cr.Handed) == FC.AHanded,
                cls[k] + " (" + kind[k] + "): handed back once, one runner, EA's set kept");
            long p = Apply(cr, new bool[] { true }, new bool[] { true }, 30, out got, out frames);
            Ok(p == 80 && FC.TakeDue(cr) == 0, cls[k] + ": paid once at the apply");
        }

        // Seasons holiday (docs/409 rows 15 / 16): a paid day off at EA's amount (GetPayForPto = pay x day length = a shift's pay),
        // no shift, no performance step, read live at each settle (the calendar can change between two settles)
        {
            long holiDay = 3;   // Wednesday
            FC.Tune ht = Fixed(5f); ht.Holiday = delegate(long d) { return d == holiDay; };
            FC.Rec hr = Rec(0, 0f);
            FC.Settle hs = FC.Run(hr, Office(9, 0), ht, 7 * 24, false);   // Sun..Sat: Mon Tue Wed(holiday) Thu Fri
            Ok(hs.Holidays == 1 && hs.Shifts == 4 && hs.Pay == 5 * 8 * 20 && hr.Perf == 20f, "holiday: paid day off, 4 shifts, perf only for 4");
            Ok(hr.Shifts == 4 && hr.Paid == 800, "holiday: record counts 4 shifts, pays 5 days");
            hr = Rec(0, 0f); hs = FC.Run(hr, Office(9, 0), Fixed(5f), 7 * 24, false);   // no probe: the old behaviour
            Ok(hs.Holidays == 0 && hs.Shifts == 5 && hs.Pay == 800, "holiday: no probe = every work day is a shift");
            hr = Rec(0, 0f); FC.Settle first = FC.Run(hr, Office(9, 0), ht, 3 * 24 + 5, false);   // before the holiday shift
            holiDay = 4;   // the player moved the holiday: the next settle reads it live
            FC.Settle second = FC.Run(hr, Office(9, 0), ht, 7 * 24, false);
            Ok(first.Holidays == 0 && second.Holidays == 1 && second.Shifts == 2 && hr.Shifts + 0 == 4 && hr.Paid == 800, "holiday: calendar read live per settle");
            // holiday on a day off (Sunday): nothing
            holiDay = 0; hr = Rec(0, 0f); hs = FC.Run(hr, Office(9, 0), ht, 7 * 24, false);
            Ok(hs.Holidays == 0 && hs.Shifts == 5, "holiday: on a non-work day nothing changes");
            // a shift still running at a go-live (close) on the holiday: the day is paid in full, no partial, not paid again
            holiDay = 1; hr = Rec(0, 0f); hs = FC.Run(hr, Office(9, 0), ht, 24 + 13, true);
            FC.Settle again = FC.Run(hr, Office(9, 0), ht, 24 + 20, true);
            Ok(hs.Holidays == 1 && hs.Pay == 160 && !hs.Partial && again.Pay == 0 && again.Holidays == 0 && hr.Perf == 0f, "holiday: running shift at close paid in full once, no perf");
            // an open (not closed) settle inside the holiday shift: paid at the start, not waiting
            holiDay = 1; hr = Rec(0, 0f); hs = FC.Run(hr, Office(9, 0), ht, 24 + 13, false);
            Ok(hs.Holidays == 1 && hs.Pay == 160 && hr.FromH == 24 + 13, "holiday: open settle pays at the shift start");
            // SalaryMultiplier 2: shifts pay x2, the holiday (EA GetPayForPto) stays at the base rate
            { FC.Job m = Office(9, 0); m.Pay = 40f; holiDay = 3; hr = Rec(0, 0f); hs = FC.Run(hr, m, ht, 7 * 24, false);
              Ok(hs.Holidays == 1 && hs.Shifts == 4 && hs.Pay == 4 * 8 * 40 + 8 * 20, "holiday: pay ignores SalaryMultiplier (got " + hs.Pay + ")"); }
            // far Sims are never household / selected / unknown: a player record is refused before any settle
            Ok(FC.DetachRule(true, true, true, false, false) == FC.RPlayer, "holiday: household / selected / unknown scope never far");
        }

        Throws();
        StripThrows();

        Console.WriteLine("farcareer selftest: " + sPass + " passed, " + sFail + " failed");
        return sFail == 0 ? 0 : 1;
    }
}
