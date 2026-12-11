// Usage: node tools/selftest/laneholderpush/run.ts  (compiles this with LaneHolderPushCore.cs)
// Offline self-check of the docs/705 laneholderpush rules: which lane holders get EA's push forced out of their interaction
// (due, walking, privacy, player's order, pet, posture, partner, at its object, outranked, scope, compare mode, cooldown),
// the push priority (waiter's when higher, else one step above an autonomous holder, never above an NPC behaviour or a
// player's priority), and hand mutants of each rule, each of which must fail a check. Exit 1 on failure.
using System;
using Ts3Fixes;

static class LaneHolderPushTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL: " + what); } }

    delegate int DecideFn(bool due, bool walking, bool privacy, bool order, bool standing, bool partner, int target, float dist,
        bool outranked, bool human, bool household, bool on, bool hhOn, float since);
    delegate bool PriorityFn(int wl, float wv, int hl, float hv, out int l, out float v);

    const int Floor = LaneHolderPushCore.kTgtFloor, Sim = LaneHolderPushCore.kTgtSim, Inv = LaneHolderPushCore.kTgtInv, Obj = LaneHolderPushCore.kTgtObject, None = LaneHolderPushCore.kTgtNone;

    // an NPC chat partner of a third Sim on the lane end, due, switch on: the base case; each check flips one input
    static int D(DecideFn d, bool due = true, bool walking = false, bool privacy = false, bool order = false, bool standing = true, bool partner = false,
        int target = Sim, float dist = -1f, bool outranked = false, bool human = true, bool household = false, bool on = true, bool hhOn = false, float since = -1f)
    { return d(due, walking, privacy, order, standing, partner, target, dist, outranked, human, household, on, hhOn, since); }

    static int DecideChecks(DecideFn d, bool loud)
    {
        int f = 0;
        Action<bool, string> ck = (ok, w) => { if (!ok) { f++; if (loud) Console.WriteLine("FAIL: " + w); } };
        const int Go = LaneHolderPushCore.kGo;
        ck(D(d) == Go, "a due NPC holder chatting with a third Sim is pushed");
        ck(D(d, target: Inv) == Go, "a phone call (inventory target) is pushed");
        ck(D(d, target: None) == Go, "no interaction: pushed");
        ck(D(d, target: Floor, dist: 0.5f) == Go, "mopping a puddle (Terrain target: open floor) is pushed");
        ck(D(d, target: Obj, dist: 3f) == Go, "watching TV from 3 m (not at its object) is pushed");
        ck(D(d, household: true, hhOn: true) == Go, "household holder with laneholderpushhh");
        ck(D(d, since: LaneHolderPushCore.kCooldownMin) == Go, "the cooldown ends");
        // controls
        ck(D(d, due: false) == LaneHolderPushCore.kNotDue, "not due: nothing");
        ck(D(d, due: false, on: false) == LaneHolderPushCore.kNotDue, "not due is read first");
        ck(D(d, walking: true) == LaneHolderPushCore.kWalking, "a walking Sim passes");
        ck(D(d, privacy: true) == LaneHolderPushCore.kPrivacy, "the Sim of a privacy situation: never");
        ck(D(d, privacy: true, household: true, hhOn: true) == LaneHolderPushCore.kPrivacy, "privacy is read before scope");
        ck(D(d, order: true) == LaneHolderPushCore.kOrder, "a player's order: never");
        ck(D(d, order: true, household: true, hhOn: true) == LaneHolderPushCore.kOrder, "a player's order is never pushed even with hh");
        ck(D(d, human: false) == LaneHolderPushCore.kPet, "a pet: never");
        ck(D(d, standing: false) == LaneHolderPushCore.kPosture, "not standing (seated, carried): never");
        ck(D(d, partner: true) == LaneHolderPushCore.kPartner, "its interaction is with the waiter: never");
        ck(D(d, target: Obj, dist: 0.8f) == LaneHolderPushCore.kAtSlot, "mopping at the puddle (0.8 m): kept");
        ck(D(d, target: Obj, dist: LaneHolderPushCore.kSlotM) == LaneHolderPushCore.kAtSlot, "exactly at the slot radius: kept");
        ck(D(d, target: Obj, dist: float.NaN) == LaneHolderPushCore.kAtSlot, "an unknown distance to the object: kept");
        ck(D(d, outranked: true) == LaneHolderPushCore.kOutranked, "an NPC behaviour priority: never");
        ck(D(d, household: true) == LaneHolderPushCore.kExempt, "household without hh: exempt");
        ck(D(d, household: true, on: false) == LaneHolderPushCore.kWould, "household, base off: compare mode");
        ck(D(d, household: true, on: false, hhOn: true) == LaneHolderPushCore.kWould, "hh alone does nothing (needs the base)");
        ck(D(d, on: false) == LaneHolderPushCore.kWould, "switch off: would push");
        ck(D(d, since: 0f) == LaneHolderPushCore.kCooling, "just pushed: cooling");
        ck(D(d, since: 4.9f) == LaneHolderPushCore.kCooling, "pushed under the cooldown ago: cooling");
        return f;
    }

    static int PriorityChecks(PriorityFn p, bool loud)
    {
        int f = 0;
        Action<bool, string> ck = (ok, w) => { if (!ok) { f++; if (loud) Console.WriteLine("FAIL: " + w); } };
        int l; float v;
        ck(p(1, 0f, 1, 0f, out l, out v) && l == 1 && v == 1f, "autonomous vs autonomous: one value step above the holder");
        ck(p(1, 0f, 1, 5f, out l, out v) && l == 1 && v == 6f, "the step is above the holder's own value");
        ck(p(1, 0f, 0, 0f, out l, out v) && l == 1 && v == 0f, "a Zero holder: the waiter's higher priority");
        ck(p(3, 0f, 1, 0f, out l, out v) && l == 3 && v == 0f, "a player's order waiter: its own priority (EA's rule)");
        ck(p(3, 0f, 2, 0f, out l, out v) && l == 3, "a player's order waiter outranks an NPC behaviour (EA's rule)");
        ck(!p(1, 0f, 2, 0f, out l, out v), "an autonomous waiter never outranks an NPC behaviour");
        ck(!p(1, 0f, 3, 0f, out l, out v), "an autonomous waiter never outranks a player's order");
        ck(!p(3, 0f, 3, 0f, out l, out v), "a player's order never outranks an equal player's order");
        ck(!p(1, 0f, 1, float.NaN, out l, out v), "a NaN value: none");
        ck(!p(1, 0f, 1, 1e9f, out l, out v), "a value +1 cannot raise: none");
        ck(LaneHolderPushCore.Compare(2, 0f, 1, 9f) == 1 && LaneHolderPushCore.Compare(1, 2f, 1, 1f) == 1 && LaneHolderPushCore.Compare(1, 1f, 1, 1f) == 0
            && LaneHolderPushCore.Compare(1, 0f, 2, 0f) == -1, "InteractionPriority.CompareTo order");
        ck(!LaneHolderPushCore.StandWaitDue(1) && LaneHolderPushCore.StandWaitDue(2), "standwait: due after two refused game pushes");
        return f;
    }

    static void Main()
    {
        Check(DecideChecks(LaneHolderPushCore.Decide, true) == 0, "decide rules");
        Check(PriorityChecks(LaneHolderPushCore.Priority, true) == 0, "priority rules");

        // hand mutants: each one guard dropped, loosened or reordered
        DecideFn real = LaneHolderPushCore.Decide;
        DecideFn[] md = {
            (du, wa, pr, or, st, pa, t, di, ou, hu, hh, on, hho, si) => real(true, wa, pr, or, st, pa, t, di, ou, hu, hh, on, hho, si),          // due dropped
            (du, wa, pr, or, st, pa, t, di, ou, hu, hh, on, hho, si) => real(du, false, pr, or, st, pa, t, di, ou, hu, hh, on, hho, si),         // walking dropped
            (du, wa, pr, or, st, pa, t, di, ou, hu, hh, on, hho, si) => real(du, wa, false, or, st, pa, t, di, ou, hu, hh, on, hho, si),         // privacy dropped
            (du, wa, pr, or, st, pa, t, di, ou, hu, hh, on, hho, si) => real(du, wa, pr, false, st, pa, t, di, ou, hu, hh, on, hho, si),         // player's order dropped
            (du, wa, pr, or, st, pa, t, di, ou, hu, hh, on, hho, si) => real(du, wa, pr, or, true, pa, t, di, ou, hu, hh, on, hho, si),          // posture dropped
            (du, wa, pr, or, st, pa, t, di, ou, hu, hh, on, hho, si) => real(du, wa, pr, or, st, false, t, di, ou, hu, hh, on, hho, si),         // partner dropped
            (du, wa, pr, or, st, pa, t, di, ou, hu, hh, on, hho, si) => real(du, wa, pr, or, st, pa, Sim, di, ou, hu, hh, on, hho, si),         // at-object dropped
            (du, wa, pr, or, st, pa, t, di, ou, hu, hh, on, hho, si) => real(du, wa, pr, or, st, pa, t, di + 1f, ou, hu, hh, on, hho, si),      // slot radius loosened
            (du, wa, pr, or, st, pa, t, di, ou, hu, hh, on, hho, si) => real(du, wa, pr, or, st, pa, t, di, false, hu, hh, on, hho, si),        // outranked dropped
            (du, wa, pr, or, st, pa, t, di, ou, hu, hh, on, hho, si) => real(du, wa, pr, or, st, pa, t, di, ou, true, hh, on, hho, si),         // pet dropped
            (du, wa, pr, or, st, pa, t, di, ou, hu, hh, on, hho, si) => real(du, wa, pr, or, st, pa, t, di, ou, hu, false, on, hho, si),        // household scope dropped
            (du, wa, pr, or, st, pa, t, di, ou, hu, hh, on, hho, si) => real(du, wa, pr, or, st, pa, t, di, ou, hu, hh, on || hho, hho, si),    // hh alone acts
            (du, wa, pr, or, st, pa, t, di, ou, hu, hh, on, hho, si) => real(du, wa, pr, or, st, pa, t, di, ou, hu, hh, true, hho, si),         // switch ignored
            (du, wa, pr, or, st, pa, t, di, ou, hu, hh, on, hho, si) => real(du, wa, pr, or, st, pa, t, di, ou, hu, hh, on, hho, -1f),          // cooldown dropped
            (du, wa, pr, or, st, pa, t, di, ou, hu, hh, on, hho, si) => { int r = real(du, wa, pr, or, st, pa, t, di, ou, hu, hh, on, hho, si); return hh && hho && r == LaneHolderPushCore.kOrder ? LaneHolderPushCore.kGo : r; }, // hh pushes orders
        };
        PriorityFn rp = LaneHolderPushCore.Priority;
        PriorityFn[] mp = {
            (int wl, float wv, int hl, float hv, out int l, out float v) => { l = hl; v = hv + 1f; return true; },                                 // always outrank
            (int wl, float wv, int hl, float hv, out int l, out float v) => { l = wl; v = wv; return true; },                                     // waiter's always (EA's equal push)
            (int wl, float wv, int hl, float hv, out int l, out float v) => rp(wl, wv, hl > 1 ? 1 : hl, hv, out l, out v),                       // NPC behaviour treated as autonomous
            (int wl, float wv, int hl, float hv, out int l, out float v) => { bool b = rp(wl, wv, hl, hv, out l, out v); if (b && l == hl) v = hv; return b; }, // no value step
            (int wl, float wv, int hl, float hv, out int l, out float v) => rp(wl + 1, wv, hl, hv, out l, out v),                                // waiter raised a level
        };
        int caught = 0, total = md.Length + mp.Length;
        for (int i = 0; i < md.Length; i++) if (DecideChecks(md[i], false) > 0) caught++; else Console.WriteLine("FAIL: decide mutant " + i + " not caught");
        for (int i = 0; i < mp.Length; i++) if (PriorityChecks(mp[i], false) > 0) caught++; else Console.WriteLine("FAIL: priority mutant " + i + " not caught");
        Check(caught == total, "all " + total + " hand mutants caught");
        Console.WriteLine("laneholderpush: " + caught + " of " + total + " hand mutants caught");
        if (sFails > 0) { Console.WriteLine("laneholderpush selftest: " + sFails + " FAILED"); Environment.Exit(1); }
        Console.WriteLine("laneholderpush selftest: ok");
    }
}
