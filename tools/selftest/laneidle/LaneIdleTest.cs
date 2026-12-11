// Usage: node tools/selftest/laneidle/run.ts  (compiles this with LaneIdleCore.cs)
// Offline self-check of the docs/686 §7f laneidlenudge rules: who steps at its idle, where to (rings, lane-end clearance,
// room, Sims, cribs), how far it may walk, and hand mutants of each rule, each of which must fail a check. Exit 1 on failure.
using System;
using Ts3Fixes;

static class LaneIdleTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL: " + what); } }

    delegate int DecideFn(float age, bool onEnd, bool routing, bool privacy, bool hh, bool hhOn, bool synced, bool syncFailer, bool standing, float since, bool order);
    delegate bool SpotFn(bool sameRoom, float nearestEnd, bool simNear, bool crib, bool routable);
    delegate bool WalkFn(float length, bool near);

    const int S = LaneIdleCore.kStep;

    // returns the number of failed checks (quiet = no output)
    static int DecideChecks(DecideFn d, bool loud)
    {
        int f = 0;
        Action<bool, string> ck = (ok, w) => { if (!ok) { f++; if (loud) Console.WriteLine("FAIL: " + w); } };
        // bug cases: the story parent, a social's waiting partner whose partner is the blocked Sim, a waiting joiner
        ck(d(0.2f, true, false, false, false, false, false, false, true, -1f, false) == S, "an NPC idling on the lane end a failed plan named steps");
        ck(d(1f, true, false, false, false, false, true, true, true, -1f, false) == S, "a social partner synced to the blocked Sim steps (its partner comes to it)");
        ck(d(2.9f, true, false, false, true, true, false, false, true, 6f, false) == S, "a household Sim with laneidlenudgehh, last step long ago, steps");
        ck(d(0.2f, true, false, false, false, false, false, false, true, -1f, true) == LaneIdleCore.kStepNear, "a player's order: only the short step");
        // controls
        ck(d(3.5f, true, false, false, false, false, false, false, true, -1f, false) == LaneIdleCore.kStale, "an old mark is dropped");
        ck(d(-1f, true, false, false, false, false, false, false, true, -1f, false) == LaneIdleCore.kStale, "a mark from the future (clock reset) is dropped");
        ck(d(0.2f, false, false, false, false, false, false, false, true, -1f, false) == LaneIdleCore.kOffEnd, "a Sim already off the lane end stays");
        ck(d(0.2f, true, true, false, false, false, false, false, true, -1f, false) == LaneIdleCore.kRouting, "a walking Sim is left to its walk");
        ck(d(0.2f, true, false, true, false, true, false, false, true, -1f, false) == LaneIdleCore.kPrivacy, "the Sim of a privacy situation is never moved");
        ck(d(0.2f, true, false, true, false, true, false, false, true, -1f, true) == LaneIdleCore.kPrivacy, "privacy before the player's order");
        ck(d(0.2f, true, false, false, true, false, false, false, true, -1f, false) == LaneIdleCore.kExempt, "household without laneidlenudgehh: exempt");
        ck(d(0.2f, true, false, false, true, false, false, false, true, -1f, true) == LaneIdleCore.kExempt, "household player's order without hh: exempt");
        ck(d(0.2f, true, false, false, false, false, true, false, true, -1f, false) == LaneIdleCore.kSynced, "synced to another Sim (a jig placement): stays");
        ck(d(0.2f, true, false, false, false, false, false, false, false, -1f, false) == LaneIdleCore.kPosture, "not standing: stays");
        ck(d(0.2f, true, false, false, false, false, false, false, true, 4.9f, false) == LaneIdleCore.kCooldown, "stepped a moment ago: stays");
        ck(d(0.2f, true, false, false, false, false, false, false, true, 0f, false) == LaneIdleCore.kCooldown, "stepped this minute: stays");
        return f;
    }

    static int SpotChecks(SpotFn s, bool loud)
    {
        int f = 0;
        Action<bool, string> ck = (ok, w) => { if (!ok) { f++; if (loud) Console.WriteLine("FAIL: " + w); } };
        ck(s(true, 0.8f, false, false, true), "a free spot of the room, clear of the lane ends");
        ck(!s(false, 0.8f, false, false, true), "another room (through the door) is never taken");
        ck(!s(true, 0.7f, false, false, true), "a spot too near a lane end is not taken");
        ck(!s(true, 0.8f, true, false, true), "never onto a Sim");
        ck(!s(true, 0.8f, false, true, true), "never into a crib");
        ck(!s(true, 0.8f, false, false, false), "an unroutable spot is not taken");
        return f;
    }

    static int WalkChecks(WalkFn w, bool loud)
    {
        int f = 0;
        Action<bool, string> ck = (ok, x) => { if (!ok) { f++; if (loud) Console.WriteLine("FAIL: " + x); } };
        ck(w(0.95f, false), "a 0.95 m walk is short");
        ck(w(1.0f, false), "1 m is the limit");
        ck(!w(1.05f, false), "a detour past 1 m is not taken");
        ck(w(0.45f, true), "a player's order: 0.45 m");
        ck(!w(0.5f, true), "a player's order: 0.5 m is not under 0.5 m");
        ck(!w(-1f, false), "no length: not taken");
        return f;
    }

    static void Rings()
    {
        for (int k = 0; k < 2; k++)
        {
            bool near = k == 1;
            float max = 0f;
            for (int i = 0; i < LaneIdleCore.Count(near); i++)
            {
                float x, z;
                Check(LaneIdleCore.Candidate(i, near, 10f, 10f, 10.3f, 10f, out x, out z), "candidate " + i + " exists");
                float d = (float)Math.Sqrt((x - 10f) * (x - 10f) + (z - 10f) * (z - 10f));
                max = Math.Max(max, d);
                Check(d > 0.3f, "every candidate moves the Sim");
            }
            Check(near ? max < 0.5f : max <= 1.0f, (near ? "a player's order: every candidate under 0.5 m" : "every candidate within 1 m"));
            float fx, fz;
            LaneIdleCore.Candidate(0, near, 10f, 10f, 10.3f, 10f, out fx, out fz);
            Check(fx < 10f && Math.Abs(fz - 10f) < 0.001f, "the first candidate leads away from the lane end");
            Check(!LaneIdleCore.Candidate(LaneIdleCore.Count(near), near, 0f, 0f, 1f, 0f, out fx, out fz), "no candidate past the count");
        }
        float ax, az;
        Check(LaneIdleCore.Candidate(0, false, 5f, 5f, 5f, 5f, out ax, out az) && Math.Abs(ax - 5.6f) < 0.001f, "standing on the end itself: any direction");
        // a Sim 0.2 m off the end, first ring away from it: clears the end by kSpotClear
        float cx, cz;
        LaneIdleCore.Candidate(0, false, 10.2f, 10f, 10f, 10f, out cx, out cz);
        Check(cx - 10f >= LaneIdleCore.kSpotClear, "the first full-ring candidate from 0.2 m off the end clears it");
    }

    delegate bool HoldFn(bool nudgeOn, bool marked, float sinceFirstMin, float sinceStepMin);
    static int HoldChecks(HoldFn f, bool say)
    {
        int bad = 0;
        float lim = LaneIdleCore.kNoIdleMin;
        if (!f(true, true, 0.5f, -1f)) { bad++; if (say) Console.WriteLine("FAIL: a fresh mark holds the clip"); }
        if (!f(true, false, -1f, 0.5f)) { bad++; if (say) Console.WriteLine("FAIL: a step begun a moment ago holds the clip"); }
        if (f(false, true, 0.5f, 0.5f)) { bad++; if (say) Console.WriteLine("FAIL: nudge off: no hold"); }
        if (f(true, false, 0.5f, -1f)) { bad++; if (say) Console.WriteLine("FAIL: no mark, no step: no hold"); }
        if (f(true, true, lim, -1f)) { bad++; if (say) Console.WriteLine("FAIL: a mark past the no-idle time does not hold"); }
        if (f(true, false, -1f, lim)) { bad++; if (say) Console.WriteLine("FAIL: an old step does not hold"); }
        if (f(true, true, -0.5f, -0.5f)) { bad++; if (say) Console.WriteLine("FAIL: clock gone back / never stepped: no hold"); }
        if (f(true, true, float.NaN, float.NaN)) { bad++; if (say) Console.WriteLine("FAIL: unknown time: no hold"); }
        return bad;
    }

    delegate int AtFn(int step, bool hasInteraction, bool targetIsSim, bool targetInInventory);
    delegate bool PushFn(int step, bool targetInInventory);
    static int PushChecks(PushFn f, bool say)
    {
        int bad = 0;
        Action<bool, string> ck = (ok, w) => { if (!ok) { bad++; if (say) Console.WriteLine("FAIL: " + w); } };
        ck(f(LaneIdleCore.kStep, true), "an NPC on the phone (inventory target) on a lane end gets EA's push");
        ck(!f(LaneIdleCore.kStep, false), "a Sim at a real object is not pushed out of it");
        ck(!f(LaneIdleCore.kStepNear, true), "a player's order on the phone: no push (a shift under 0.5 m only)");
        ck(!f(LaneIdleCore.kExempt, true), "household without laneidlenudgehh: no push");
        ck(!f(LaneIdleCore.kCooldown, true), "pushed a moment ago: no second push");
        ck(!f(LaneIdleCore.kPrivacy, true), "privacy: no push");
        return bad;
    }
    static int AtObjectChecks(AtFn f, bool say)
    {
        int bad = 0;
        if (f(LaneIdleCore.kStep, true, false, false) != LaneIdleCore.kAtObject) { bad++; if (say) Console.WriteLine("FAIL: a Sim using an object is not stepped"); }
        if (f(LaneIdleCore.kStepNear, true, false, false) != LaneIdleCore.kAtObject) { bad++; if (say) Console.WriteLine("FAIL: a player's order at an object is not shifted"); }
        if (f(LaneIdleCore.kStep, false, false, false) != LaneIdleCore.kStep) { bad++; if (say) Console.WriteLine("FAIL: no interaction: steps"); }
        if (f(LaneIdleCore.kStep, true, true, false) != LaneIdleCore.kStep) { bad++; if (say) Console.WriteLine("FAIL: a Sim target: steps"); }
        if (f(LaneIdleCore.kStepNear, true, true, false) != LaneIdleCore.kStepNear) { bad++; if (say) Console.WriteLine("FAIL: a Sim target, player's order: near step"); }
        if (f(LaneIdleCore.kPrivacy, true, false, true) != LaneIdleCore.kPrivacy) { bad++; if (say) Console.WriteLine("FAIL: other answers pass unchanged"); }
        if (f(LaneIdleCore.kStale, true, false, false) != LaneIdleCore.kStale) { bad++; if (say) Console.WriteLine("FAIL: a stale mark stays stale"); }
        // docs/704 §3: a phone call (target in an inventory) is not at an object
        if (f(LaneIdleCore.kStep, true, false, true) != LaneIdleCore.kStep) { bad++; if (say) Console.WriteLine("FAIL: a phone call (inventory target): steps"); }
        if (f(LaneIdleCore.kStepNear, true, false, true) != LaneIdleCore.kStepNear) { bad++; if (say) Console.WriteLine("FAIL: a phone call on a player's order: near step"); }
        if (f(LaneIdleCore.kExempt, true, false, true) != LaneIdleCore.kExempt) { bad++; if (say) Console.WriteLine("FAIL: a household phone caller without hh stays exempt"); }
        return bad;
    }

    static void Main()
    {
        Check(DecideChecks(LaneIdleCore.Decide, true) == 0, "Decide");
        Check(SpotChecks(LaneIdleCore.SpotOk, true) == 0, "SpotOk");
        Check(WalkChecks(LaneIdleCore.WalkOk, true) == 0, "WalkOk");
        Rings();
        Check(LaneIdleCore.kNames.Length == 11, "a name per Decide answer");
        Check(AtObjectChecks(LaneIdleCore.AtObject, true) == 0, "AtObject");
        Check(PushChecks(LaneIdleCore.PushDue, true) == 0, "PushDue");
        Check(HoldChecks(LaneIdleCore.HoldClip, true) == 0, "HoldClip");

        // hand mutants: each one guard dropped, loosened or reordered; every mutant must fail at least one check
        DecideFn[] md = {
            (a, e, r, p, h, o, sy, sf, st, si, or) => LaneIdleCore.Decide(0f, e, r, p, h, o, sy, sf, st, si, or),          // no freshness
            (a, e, r, p, h, o, sy, sf, st, si, or) => LaneIdleCore.Decide(a, true, r, p, h, o, sy, sf, st, si, or),         // no on-end recheck
            (a, e, r, p, h, o, sy, sf, st, si, or) => LaneIdleCore.Decide(a, e, false, p, h, o, sy, sf, st, si, or),        // walking Sims moved
            (a, e, r, p, h, o, sy, sf, st, si, or) => LaneIdleCore.Decide(a, e, r, false, h, o, sy, sf, st, si, or),        // privacy ignored
            (a, e, r, p, h, o, sy, sf, st, si, or) => LaneIdleCore.Decide(a, e, r, p, false, o, sy, sf, st, si, or),       // household gate dropped
            (a, e, r, p, h, o, sy, sf, st, si, or) => LaneIdleCore.Decide(a, e, r, p, h, o, false, sf, st, si, or),        // sync ignored
            (a, e, r, p, h, o, sy, sf, st, si, or) => LaneIdleCore.Decide(a, e, r, p, h, o, sy, false, st, si, or),        // sync partner never the failer
            (a, e, r, p, h, o, sy, sf, st, si, or) => LaneIdleCore.Decide(a, e, r, p, h, o, sy, sf, true, si, or),         // posture ignored
            (a, e, r, p, h, o, sy, sf, st, si, or) => LaneIdleCore.Decide(a, e, r, p, h, o, sy, sf, st, -1f, or),          // no cooldown
            (a, e, r, p, h, o, sy, sf, st, si, or) => LaneIdleCore.Decide(a, e, r, p, h, o, sy, sf, st, si, false),        // player's order gets the full step
        };
        SpotFn[] ms = {
            (rm, ne, sn, cr, ro) => LaneIdleCore.SpotOk(true, ne, sn, cr, ro),
            (rm, ne, sn, cr, ro) => LaneIdleCore.SpotOk(rm, ne + 0.1f, sn, cr, ro),
            (rm, ne, sn, cr, ro) => LaneIdleCore.SpotOk(rm, ne, false, cr, ro),
            (rm, ne, sn, cr, ro) => LaneIdleCore.SpotOk(rm, ne, sn, false, ro),
            (rm, ne, sn, cr, ro) => LaneIdleCore.SpotOk(rm, ne, sn, cr, true),
        };
        WalkFn[] mw = {
            (l, n) => LaneIdleCore.WalkOk(l, false),           // a player's order walks the full metre
            (l, n) => LaneIdleCore.WalkOk(l * 0.9f, n),        // limit 10% loose
            (l, n) => LaneIdleCore.WalkOk(Math.Abs(l), n),     // no-length plans taken
        };
        AtFn[] ma = {
            (st, h, t, v) => st,                                             // review r6 F5 undone: object interactions stepped
            (st, h, t, v) => LaneIdleCore.AtObject(st, h, false, v),            // socials kept too
            (st, h, t, v) => LaneIdleCore.AtObject(st, true, t, v),             // a Sim with no interaction kept
            (st, h, t, v) => h && !t && !v ? LaneIdleCore.kAtObject : st,     // other answers overwritten
            (st, h, t, v) => LaneIdleCore.AtObject(st, h, t, false),            // docs/704 §3 undone: a phone call kept at an object
        };
        HoldFn[] mh = {
            (on, mk, fi, sp) => false,                                        // review r6 F4 undone
            (on, mk, fi, sp) => LaneIdleCore.HoldClip(true, mk, fi, sp),      // held with the nudge off (nobody will step)
            (on, mk, fi, sp) => LaneIdleCore.HoldClip(on, true, fi, sp),      // held without a mark
            (on, mk, fi, sp) => LaneIdleCore.HoldClip(on, mk, 0f, sp),        // a mark holds for ever (slot-bound holder)
            (on, mk, fi, sp) => LaneIdleCore.HoldClip(on, mk, fi, -1f),       // a step under way not seen
            (on, mk, fi, sp) => LaneIdleCore.HoldClip(on, mk, fi, Math.Min(sp, 0.1f)),  // a step holds for ever
            (on, mk, fi, sp) => LaneIdleCore.HoldClip(on, mk, Math.Abs(fi), Math.Abs(sp)),  // clock gone back / never = fresh
        };
        PushFn[] mp = {
            (st, v) => v,                                          // the step rule ignored (household, player's order, cooldown pushed)
            (st, v) => st == LaneIdleCore.kStep,                   // any holder pushed (a mirror, a sink: EA's push forced out of them)
            (st, v) => (st == LaneIdleCore.kStep || st == LaneIdleCore.kStepNear) && v,  // a player's order pushed past 0.5 m
            (st, v) => false,                                      // never pushed (the phone holder stays for ever)
        };
        int caught = 0, total = md.Length + ms.Length + mw.Length + ma.Length + mh.Length + mp.Length;
        for (int i = 0; i < mp.Length; i++) if (PushChecks(mp[i], false) > 0) caught++; else Console.WriteLine("FAIL: push mutant " + i + " not caught");
        for (int i = 0; i < mh.Length; i++) if (HoldChecks(mh[i], false) > 0) caught++; else Console.WriteLine("FAIL: hold mutant " + i + " not caught");
        for (int i = 0; i < ma.Length; i++) if (AtObjectChecks(ma[i], false) > 0) caught++; else Console.WriteLine("FAIL: at-object mutant " + i + " not caught");
        for (int i = 0; i < md.Length; i++) if (DecideChecks(md[i], false) > 0) caught++; else Console.WriteLine("FAIL: decide mutant " + i + " not caught");
        for (int i = 0; i < ms.Length; i++) if (SpotChecks(ms[i], false) > 0) caught++; else Console.WriteLine("FAIL: spot mutant " + i + " not caught");
        for (int i = 0; i < mw.Length; i++) if (WalkChecks(mw[i], false) > 0) caught++; else Console.WriteLine("FAIL: walk mutant " + i + " not caught");
        Check(caught == total, "all " + total + " hand mutants caught");
        Console.WriteLine("laneidle: " + caught + " of " + total + " hand mutants caught");
        Console.WriteLine(sFails == 0 ? "laneidle selftest: PASS" : "laneidle selftest: FAIL (" + sFails + ")");
        if (sFails > 0) Environment.Exit(1);
    }
}
