// Offline self-check of FS-7 (mods/ts3fixes/src/FarSimParkCore.cs with FarSimOwnCore.cs and FarSimModel.cs; docs/340 §6.3,
// docs/355 §3-4): the T4 gate (hold refused = nothing written), the park with a fake hold (order, marks, one owner), the
// all-or-nothing undo at every step (GF5), an undo that throws (never half built: counted), unpark + our wake (T18), the
// fallback flag (T19), a foreign wake, the wake timeout, the restore check lines 1-6 and 8, the machine's T4 / T15 / T18
// through the core, and a 10,000-cycle leak churn.
using System;
using System.Collections.Generic;
using Ts3Fixes;
using FM = Ts3Fixes.FarSimModel;
using PC = Ts3Fixes.FarSimParkCore;

static class FarSimParkTest
{
    static int fails;
    static void Check(bool ok, string what) { if (!ok) { fails++; Console.WriteLine("FAIL " + what); } }

    sealed class Ops : PC.IOps
    {
        public bool HoldOk = true, Inline; public int FalseAt = -1, ThrowAdd;
        public readonly List<string> Calls = new List<string>();
        public FM.Machine M; public long Now;
        public bool Hold(ulong id) { Calls.Add("hold"); return HoldOk; }
        public void Unhold(ulong id) { Calls.Add("unhold"); }
        public bool Unqueue(ulong id) { Calls.Add("unqueue"); return FalseAt != PC.SUnqueue; }
        public bool DropUpdate(ulong id) { Calls.Add("drop"); return FalseAt != PC.SDropUpdate; }
        public bool AddUpdate(ulong id) { Calls.Add("add"); if (ThrowAdd > 0) { ThrowAdd--; throw new Exception("add"); } return true; }
        public bool Hide(ulong id, bool on) { Calls.Add(on ? "hide" : "unhide"); return !on || FalseAt != PC.SHide; }
        public bool T4(ulong id)
        {
            Calls.Add("t4");
            if (FalseAt == PC.ST4) return false;
            if (M == null) return true;
            M.Boundary(id, Now, FM.XNone, 60000, false, false, true, 1);
            FM.Rec r = M.Find(id);
            return r != null && r.State >= FM.FarHome && r.State <= FM.VisitProposed;
        }
        public bool Wake(ulong id) { Calls.Add(Inline ? "nowake" : "wake"); return true; }
        public string Log() { string s = string.Join(",", Calls.ToArray()); Calls.Clear(); return s; }
    }

    sealed class In : FM.IInputs
    {
        public int Excl(ulong id) { return 0; }
        public int WakeMin(ulong id) { return 360; }
        public bool Shift(ulong id, int day, out int s, out int e, out ulong place, out bool school) { s = e = 0; place = 0; school = false; return false; }
        public int VenueCount(int day) { return 0; }
        public ulong Venue(int day, int i) { return 0; }
        public int TravelMin(ulong a, ulong b) { return 20; }
        public int VisitPermille(ulong id, int day) { return 0; }
        public bool VisitOk(ulong id, int day, int minute) { return false; }
    }

    static PC.Facts Good()
    {
        PC.Facts f = new PC.Facts();
        f.OneInstance = f.Owned = f.SpotFromEa = f.MotivesInRange = f.QueueEmpty = f.OutfitOk = f.AgeOk = f.Standing = f.NoCarry = true;
        return f;
    }

    static int Main()
    {
        FarSimOwnCore own = new FarSimOwnCore();
        PC p = new PC(own);
        Ops o = new Ops();
        const int all = FarSimOwnCore.MHeld | FarSimOwnCore.MNoUpdate | FarSimOwnCore.MHide | FarSimOwnCore.MAsleep;

        // ---- T4 gate and scope ----
        Check(p.Park(1, true, o) == PC.kRefused && o.Log() == "" && own.Count == 0, "household / selected / unknown scope: refused before any call");
        o.HoldOk = false;
        Check(p.Park(2, false, o) == PC.kHoldRefused && o.Log() == "hold" && own.Count == 0 && p.WouldPark == 1 && p.Count == 0 && own.HalfBuilt == 0,
            "T4 gate: hold refused, nothing written, no row");
        o.HoldOk = true;

        // ---- park with a fake hold ----
        Check(p.Park(3, false, o) == PC.kOk && o.Log() == "hold,unqueue,drop,hide,t4" && own.Marks(3) == all && p.Parked(3) && p.Parks == 1, "park: order and marks");
        Check(p.Park(3, false, o) == PC.kRefused && own.TwoOwners == 1 && o.Log() == "", "second park of a parked Sim: two owners, refused");

        // ---- GF5: abort at every step, by a throw (far_fail) and by a false return ----
        string[] undo = { "hold,unhold", "hold,unqueue,unhold", "hold,unqueue,drop,add,unhold", "hold,unqueue,drop,hide,unhide,add,unhold" };
        for (int st = PC.SUnqueue; st <= PC.ST4; st++)
        {
            p.FailStep = st;
            int r = p.Park(10, false, o);
            string log = o.Log();
            Check(r == PC.kAborted && !own.Owned(10) && !p.Parked(10) && log == undo[st - 1], "far_fail step " + st + ": undone in reverse (" + log + ")");
            o.FalseAt = st;
            r = p.Park(10, false, o);
            log = o.Log();
            Check(r == PC.kAborted && !own.Owned(10), "step " + st + " returns false: aborted (" + log + ")");
            o.FalseAt = -1;
        }
        Check(p.Aborted == 8 && own.HalfBuilt == 0 && p.FailStep == -1, "8 aborts, never half built, far_fail fires once");

        // an undo that throws: the other undos still run, the mark left is counted, the row is kept
        o.ThrowAdd = 1; p.FailStep = PC.ST4;
        Check(p.Park(11, false, o) == PC.kAborted && o.Log() == "hold,unqueue,drop,hide,unhide,add,unhold" && own.Owned(11) && own.Marks(11) == FarSimOwnCore.MNoUpdate
            && own.HalfBuilt == 1, "undo throws: unhold still runs, half built counted, row kept");
        p.Drop(11, o); o.Log();
        Check(!own.Owned(11) && own.Marks(11) == 0, "a later drop finishes the undo");

        // ---- unpark, our wake (T18), the fallback flag (T19) ----
        bool fb;
        Check(p.Unpark(3, o, 100, false) && o.Log() == "unhide,add,unhold,wake" && p.Woken(3) && own.Marks(3) == FarSimOwnCore.MAsleep, "unpark: hold released before the wake");
        Check(!p.Unpark(3, o, 101, false), "a second unpark of a woken Sim does nothing");
        Check(p.Resumed(3, o, out fb) == PC.WOurs && !fb && !own.Owned(3) && p.Count == 0 && p.Resumes == 1, "resume: T18, row released");
        Check(p.Resumed(3, o, out fb) == PC.WGone, "resume after the drop: gone (unpark all)");
        p.Park(4, false, o); p.Unpark(4, o, 100, true); o.Log();
        Check(p.Resumed(4, o, out fb) == PC.WOurs && fb && p.Fallbacks == 1, "fallback restore: T19 at the resume");

        // ---- foreign wake, then the inline restore ----
        p.Park(5, false, o); o.Log();
        Check(p.Resumed(5, o, out fb) == PC.WForeign && p.Foreign == 1 && p.Parked(5), "foreign wake: record kept");
        o.Inline = true;
        Check(p.Unpark(5, o, 200, false) && o.Log() == "unhide,add,unhold,nowake" && p.Resumed(5, o, out fb) == PC.WOurs && !own.Owned(5), "inline restore, no wake");
        o.Inline = false;

        // ---- wake timeout ----
        p.Park(6, false, o); p.Unpark(6, o, 300, false); o.Log();
        Check(p.TimedOut(330, 30) == null, "no timeout at 30 ticks");
        List<ulong> late = p.TimedOut(331, 30);
        Check(late != null && late.Count == 1 && late[0] == 6 && p.Timeouts == 1, "timeout after 30 ticks");
        p.Drop(6, o);
        Check(p.Count == 0 && own.Count == 0, "timeout drop: nothing left");

        // ---- restore checks, lines 1-6 and 8 ----
        int l8 = p.LineFail[8];
        Check(p.Check(Good()) == 0 && p.LineFail[8] == l8, "all lines pass: no fallback");
        PC.Facts f;
        f = Good(); f.Owned = false; Check(p.Check(f) == 1 << PC.LOne, "line 1: not owned");
        f = Good(); f.OneInstance = false; Check(p.Check(f) == 1 << PC.LOne, "line 1: second instance");
        f = Good(); f.OnScreen = true; Check(p.Check(f) == 1 << PC.LSpot, "line 2: on screen");
        f.ViewReason = true; Check(p.Check(f) == 0, "line 2: on screen with the observed reason is allowed");
        f = Good(); f.MotivesInRange = false; Check(p.Check(f) == 1 << PC.LMotives, "line 3: motive out of range");
        f = Good(); f.QueueEmpty = false; Check(p.Check(f) == 1 << PC.LMotives, "line 3: queue not empty, no EA push");
        f.EaPush = true; Check(p.Check(f) == 0, "line 3: EA's push is allowed");
        f = Good(); f.DriftWrites = 1; Check(p.Check(f) == 1 << PC.LDrift, "line 5: drift write");
        f = Good(); f.AtWork = true; Check(p.Check(f) == 1 << PC.LOutfit, "line 6: at work");
        f = Good(); f.Standing = false; f.OutfitOk = false; Check(p.Check(f) == 1 << PC.LOutfit, "line 6: posture, outfit");
        Check(p.LineFail[8] == l8 + 8 && p.LineFail[PC.LOne] == 2 && p.LineFail[PC.LOutfit] == 2, "line 8 counts each failed restore");

        // ---- the machine through the core: T1, T4 at the park point, T15 near, T18 at the resume ----
        FM.Cfg c = new FM.Cfg(); c.WorldSeed = 7;
        FM.Machine m = new FM.Machine(c, new In());
        m.Trace = new List<FM.TraceLine>();
        long t = 0;
        for (int i = 0; i < 40 && (m.Find(50) == null || m.Find(50).State != FM.GoFarPending); i++) { t += c.Ticks(5); m.Boundary(50, t, FM.XNone, 60000, false, false, false, 1); }
        Check(m.Find(50) != null && m.Find(50).State == FM.GoFarPending, "T1 armed with safe false (the pass never takes T4 in live mode)");
        o.M = m; o.Now = t;
        Check(p.Park(50, false, o) == PC.kOk && m.Find(50).State >= FM.FarHome && m.Find(50).State <= FM.FarVenue, "T4 at the park point");
        m.Forced(50, t + 10, FM.WObserved);
        Check(m.Find(50).State == FM.PendingLive && p.Parked(50), "T15: PendingLive, still parked until the restore");
        p.Unpark(50, o, t + 11, false);
        if (p.Resumed(50, o, out fb) == PC.WOurs) m.GoLiveDone(50, t + 12, !fb);
        FM.Rec r50 = m.Find(50);
        Check((r50 == null || r50.State == FM.Live) && m.N[FM.CIllegal] == 0 && m.N[FM.CGoFar] == 1 && m.N[FM.CGoLive] == 1 && !own.Owned(50), "T18 at the resume, no illegal transition");
        o.M = null;

        // ---- "this park is over" (Seq / Ended): what a harness check asks after a wait; the still-far Sim may be parked again ----
        FarSimOwnCore own2 = new FarSimOwnCore();
        PC q = new PC(own2);
        Ops o2 = new Ops();
        bool fb2;
        Check(q.Seq(60) == 0 && !q.Ended(60, 0), "seq: a Sim that was never parked has not left a park");
        q.Park(60, false, o2);
        int s1 = q.Seq(60);
        Check(s1 == 1 && s1 == q.Parks && !q.Ended(60, s1), "seq: parked, the park is not over");
        q.Unpark(60, o2, 5, false);
        Check(!q.Ended(60, s1), "seq: woken but not resumed, the record is still this park");
        Check(q.Resumed(60, o2, out fb2) == PC.WOurs && q.Ended(60, s1) && q.Seq(60) == 0, "seq: resumed, the park is over");
        q.Park(61, false, o2); q.Park(60, false, o2);
        Check(q.Parked(60) && q.Seq(60) == 3 && q.Ended(60, s1) && !q.Ended(60, 3), "seq: parked again is a new park, the old one stays over (mutation: 'not parked now' fails here)");
        q.Drop(60, o2);
        Check(q.Ended(60, 3) && !q.Ended(61, q.Seq(61)), "seq: a dropped record (flush, demote, abandon) is over; another Sim's park is not");

        // ---- a line whose arm adds an interaction through EA (push, contact): a refused arm is not a wake defect ----
        string w0 = PC.AddWhy(false, 0), w1 = PC.AddWhy(true, 0);
        Check(w0 != null && w0.StartsWith("EA refused"), "add: nothing queued and counter 0 (farstack4-1204d, GoHome on a Sim at home) is a refused arm");
        Check(w1 != null && !w1.StartsWith("EA refused"), "add: queued but the counter did not move is a wake defect");
        Check(PC.AddWhy(true, 1) == null && PC.AddWhy(false, 3) != null, "add: queued and counted passes; a counter moved by other Sims does not pass a refused arm");

        // ---- leak churn ----
        for (int i = 0; i < 10000; i++)
        {
            ulong id = (ulong)(1000 + i % 97);
            if (p.Park(id, false, o) != PC.kOk) { Check(false, "churn park " + i); break; }
            if (i % 3 == 0) { p.Resumed(id, o, out fb); o.Inline = true; }
            p.Unpark(id, o, i, i % 5 == 0);
            p.Resumed(id, o, out fb);
            o.Inline = false;
            o.Calls.Clear();
        }
        Check(p.Count == 0 && own.Count == 0 && own.HalfBuilt == 1 && p.High <= 2, "churn: no record, no row, no new half-built Sim");
        p.Park(7, false, o); p.Reset();
        Check(p.Count == 0 && p.FailStep == -1, "reset");

        { PC z = new PC(new FarSimOwnCore()); Ops oz = new Ops(); z.Park(70, false, oz); oz.Log();
          Check(z.Unpark(70, oz, 0, false) && z.Woken(70) && !z.Unpark(70, oz, 1, false), "a wake at time 0 counts as woken (boundary WakeAt >= 0)"); }
        Console.WriteLine(fails == 0 ? "farsimpark selftest: PASS" : "farsimpark selftest: " + fails + " FAIL");
        return fails == 0 ? 0 : 1;
    }
}
