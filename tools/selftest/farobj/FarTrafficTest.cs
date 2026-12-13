// FO-12 self-check (mods/ts3fixes/src/FarObjModel.cs Wake, mods/ts3fixes/src/FarTrafficCore.cs; docs/358 §16): the wake before
// EA's nightly clean-up promotes a parked lot (skipped rows applied first) and keeps its FarLight record; the X5 vehicle
// predicate and the block kinds, each table with mutations it must catch.
using System;
using System.Collections.Generic;
using Ts3Fixes;

static class FarTrafficTest
{
    static int fails;
    static void Check(bool ok, string what) { if (!ok) { fails++; Console.WriteLine("FAIL " + what); } }
    const ulong kLot = 91;

    // A FarLight lot parked at 1000 with a row without a model (due far) and a skipped food row (object 11, due at 1100).
    static void Parked(FarObjApply.FakeHost live, bool shadow)
    {
        FarObjModel.Reset(); FarHoldCore.Reset();
        FarObjApply.Host = delegate(ulong l) { return l == kLot ? live : null; };
        long t = FarObjClasses.Min(60);
        live.Period = t; live.Max = 4;
        ulong[] obj = { 0, 11 };
        long[] due = { 1000 + 3 * t, 1100 };
        ulong[] h = { live.Add(0, due[0]), live.Add(11, due[1]) };
        FarObjClasses.FoodRow f = new FarObjClasses.FoodRow(); f.Obj = 11; f.Due = due[1];
        FarObjModel.Judge(kLot, 1, 0, 0, 300f, 0, false, true, 0f, 0f, 0f, 10f);
        Check(FarObjModel.Park(kLot, 1000, FarObjClasses.Min(30), due, new long[2], 2, true, true, shadow,
            new int[] { 0, FarObjClasses.CFood }, obj, h, new object[] { null, f }, new int[] { 0, 60 }), "setup: the lot parks (shadow " + shadow + ")");
    }

    static bool[] Truth(Func<bool, bool, int, bool> f)
    {
        List<bool> r = new List<bool>();
        foreach (bool own in new bool[] { false, true }) foreach (bool gen in new bool[] { false, true }) for (int home = 0; home < 3; home++) r.Add(f(own, gen, home));
        return r.ToArray();
    }

    public static int Run()
    {
        // wake: promoted with the skipped row applied before EA's write, record kept as FarLight, FarHold row released
        FarObjApply.FakeHost live = new FarObjApply.FakeHost();
        Parked(live, false);
        long now = 1000 + FarObjClasses.Min(70);
        live.Now = now;
        Check(FarHoldCore.IsModel(kLot), "setup: FarHold row with the state flag");
        Check(FarObjModel.Wake(kLot, now), "a parked lot wakes");
        Check(FarObjModel.State(kLot) == FarObjModel.FarLight && FarObjModel.Records == 1 && !FarHoldCore.IsModel(kLot) && FarObjModel.ParkedLots == 0,
            "after the wake: FarLight, record kept, FarHold released, nothing parked");
        Check(FarObjApply.Lots == 1 && live.Fired.ContainsKey(11) && live.Fired[11] >= 1, "the overdue skipped row was applied at the wake");
        Check(FarObjModel.Wakes == 1 && FarObjModel.PromoteWrite == 1, "counted as a wake and a write promote");
        Check(!FarObjModel.Wake(kLot, now + 1) && FarObjModel.Wakes == 1, "a second wake of the now FarLight lot does nothing");
        Check(!FarObjModel.Wake(kLot + 1, now) && FarObjModel.Wakes == 1, "a lot without a record does not wake");
        Check(FarObjModel.WantsPark(kLot, now + 1, 0), "the woken lot may park again on a later pass");

        // shadow: the wake ends the would-park and never touches FarHold or the manager
        FarObjApply.FakeHost sh = new FarObjApply.FakeHost();
        Parked(sh, true);
        Check(!FarHoldCore.IsModel(kLot) && FarObjModel.Wake(kLot, now) && FarObjModel.ShadowTicks == now - 1000 && FarObjApply.Lots == 0 && !sh.Fired.ContainsKey(11),
            "shadow: no FarHold row, nothing applied, shadow ticks counted");
        FarObjApply.Host = null;
        FarObjModel.Reset(); FarHoldCore.Reset();

        // X5 vehicles: own (ownable), gen (NPC-generated), home 0 unknown / 1 household / 2 other
        bool[] want = { false, true, false, false, true, false,     // not ownable: only a household home counts
                        true, true, false, false, true, false };    // ownable: unknown home counts unless NPC-generated
        bool[] got = Truth(FarTrafficCore.HouseholdVehicle);
        Check(string.Join(",", Array.ConvertAll(got, b => b ? "1" : "0")) == string.Join(",", Array.ConvertAll(want, b => b ? "1" : "0")), "X5 vehicle truth table");
        Func<bool, bool, int, bool>[] mutants = {
            (o, g, h) => h == 1,                       // unknown scope taken as not household
            (o, g, h) => h != 2,                       // every unknown vehicle (taxis, NPC-generated) blocks
            (o, g, h) => h == 1 || (o && h == 0),      // NPC-generated cars with no home block
            (o, g, h) => o && !g && h == 0 };          // household home ignored
        for (int i = 0; i < mutants.Length; i++)
        {
            bool[] m = Truth(mutants[i]);
            bool differs = false;
            for (int k = 0; k < m.Length; k++) differs |= m[k] != want[k];
            Check(differs, "X5 mutation " + i + " is caught by the truth table");
        }

        // block kinds (FmBlockClass, callback declaring type + method)
        string[][] kinds = {
            new[] { "PuddleCallback", "EvaporatePuddle", "Puddle" }, new[] { "SnowAngel", "OnFadeAlarmCallback", "SnowAngel" },
            new[] { "SculptureComponent", "AdvanceMeltStage", "Sculpture" }, new[] { "MeltedHeap", "Melt", "Sculpture" },
            new[] { "Lot", "ChangeSeason", "SeasonKick" }, new[] { "Lot", "UpdateReactions", "Other" },
            new[] { "CarNpcWithNoDriver", "TriggerRouteAwayAndDestroy", "Vehicle" }, new[] { "BoatOwnable", "x", "Vehicle" },
            new[] { "AdultTaxiBicycle", "x", "Vehicle" }, new[] { "Plant", "EvaluatePlantGrowth", "Other" }, new[] { null, null, "Other" } };
        foreach (string[] k in kinds) Check(FarTrafficCore.KindNames[FarTrafficCore.KindOf(k[0], k[1])] == k[2], "kind of " + k[0] + "." + k[1] + " = " + k[2]);

        Console.WriteLine(fails == 0 ? "farobj FO-12 (wake, X5 vehicles, block kinds): all passed" : "farobj FO-12: " + fails + " failed");
        return fails;
    }
}
