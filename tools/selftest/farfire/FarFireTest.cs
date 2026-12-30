// FO-11 self-check (mods/ts3fixes/src/FarObjFire.cs, docs/358 §18): a lit fireplace's repeating catch-fire check is skipped
// only with EA's AddFire gate false and no household near; such a row does not end a park, its model starts no fire, and at
// promote it is left to EA (no callback, no re-time, no fallback); a gate-true or household-near row is never modelled
// (fireNearHousehold); D5 split and D2 trace. A mutation that ignores the gate must be caught.
using System;
using Ts3Fixes;

static class FarFireTest
{
    static int fails;
    static bool quiet;  // the mutation run counts its failures without printing them
    static void Check(bool ok, string what) { if (!ok) { fails++; if (!quiet) Console.WriteLine("FAIL " + what); } }
    const ulong kLot = 91;
    static readonly long P = FarObjClasses.Min(5);  // EA's MinsPerCatchOnFireCheck

    static FarObjFire.FireRow Row(long due, bool gate, bool hh) { FarObjFire.FireRow f = new FarObjFire.FireRow(); f.Obj = 5; f.Due = due; f.Period = P; f.Gate = gate; f.HhNear = hh; return f; }

    // A lot with a fireplace check due in 5 min and one other timer 2 h out, parked at 1000, promoted by the other timer.
    static ulong Scenario(FarObjFire.FireRow f, FarObjApply.FakeHost host, out bool parked)
    {
        FarObjModel.Reset(); FarHoldCore.Reset();
        FarObjApply.Host = delegate(ulong l) { return l == kLot ? host : null; };
        const long now = 1000;
        long other = now + FarObjClasses.Min(120);
        long[] due = { f.Due, other }, per = { P, 0 };
        ulong[] obj = { f.Obj, 0 }, h = { host.Add(f.Obj, f.Due), host.Add(0, other) };
        int[] cls = { FarObjFire.Skip(f) ? FarObjClasses.CFire : 0, 0 };
        FarObjModel.Judge(kLot, 1, 0, 0, 300f, 0, false, true, 0f, 0f, 0f, 10f);
        parked = FarObjModel.Park(kLot, now, FarObjClasses.Min(30), due, per, 2, true, true, false, cls, obj, h, new object[] { f, null }, new int[2]);
        if (parked) Check(FarObjModel.Due(kLot, other + 1, 2) && FarObjModel.State(kLot) == FarObjModel.FarLight, "the other timer ends the park on its tick");
        return FarObjModel.TraceHash;
    }

    static int Cases()
    {
        int before = fails;
        // the model: zero starts, checks on ticks (Due, to], D5 split
        FarObjFire.Reset();
        FarObjFire.FireRow a = Row(1000, false, false), b = Row(1000, false, false);
        long to = 1000 + FarObjClasses.TicksPerDay;
        Check(FarObjFire.Eval(a, to) == 0 && a.Checks == FarObjModel.Fires(1000, P, 1000, to) && a.Checks > 280 && a.Due == 1000 + a.Checks * P && a.Due + 1 > to, "a day of checks (5 min), zero starts, next due after to");
        FarObjFire.Eval(b, 1000 + FarObjClasses.TicksPerHour); FarObjFire.Eval(b, to);
        Check(b.Checks == a.Checks && b.Due == a.Due, "D5: two evaluations equal one");
        Check(FarObjFire.NearHousehold == 0, "no household count for a modelled row");

        // household guard: a gate-true or household-near row is never skipped, never modelled
        FarObjFire.FireRow g = Row(1000, true, false), n = Row(1000, false, true);
        Check(!FarObjFire.Skip(g) && !FarObjFire.Skip(n) && FarObjFire.Skip(a), "gate-true and household-near rows are not skipped");
        Check(FarObjFire.Eval(g, to) == -1 && g.Checks == 0 && FarObjFire.NearHousehold == 1, "a gate-true row asked to be modelled: nothing modelled, fireNearHousehold counts it");
        Check(!FarObjFire.Skip(null) && !FarObjFire.Skip(Row(FarObjClasses.NoDue, false, false)), "no row, or no due: not skipped");

        // park + promote: the skipped check does not end the park; at promote it is left to EA, no callback, no fallback
        FarObjApply.FakeHost host = new FarObjApply.FakeHost();
        bool parked;
        ulong hash = Scenario(Row(1000 + P, false, false), host, out parked);
        Check(parked && FarObjApply.Rows == 1, "a lot whose only near timer is a gate-false fireplace check parks");
        Check(host.Calls == 0 && FarObjApply.Replayed == 0 && FarObjApply.Fallback == 0 && FarObjApply.Diff == 0 && FarObjFire.Left == 1 && FarObjFire.Checks > 0,
            "promote: the check is left to EA (calls " + host.Calls + ", left " + FarObjFire.Left + ", checks " + FarObjFire.Checks + ")");
        Check(host.Count(5) == 1, "the check's timer is still EA's");
        Check(Scenario(Row(1000 + P, false, false), new FarObjApply.FakeHost(), out parked) == hash && hash != 0, "D2: same park and promote, same trace hash");

        // block: a gate-true check ends the park as before (not skipped: it is due inside the minimum)
        Scenario(Row(1000 + P, true, false), new FarObjApply.FakeHost(), out parked);
        Check(!parked && FarObjModel.Get(kLot).Block == FarObjModel.BSoon, "a gate-true fireplace check blocks the park");
        Scenario(Row(1000 + P, false, true), new FarObjApply.FakeHost(), out parked);
        Check(!parked, "a household-near fireplace check blocks the park");
        return fails - before;
    }

    static int Main()
    {
        Cases();
        int real = fails;
        // mutation: a model that ignores the gate must fail the cases above
        FarObjClasses.Mutate = FarObjClasses.CFire; quiet = true;
        int caught = Cases();
        quiet = false;
        FarObjClasses.Mutate = FarObjClasses.None;
        fails = real;
        Check(caught > 0, "mutation (gate ignored) caught");
        Console.WriteLine("farfire: " + (fails == 0 ? "ok" : fails + " failed") + ", mutation caught by " + caught + " checks");
        return fails == 0 ? 0 : 1;
    }
}
