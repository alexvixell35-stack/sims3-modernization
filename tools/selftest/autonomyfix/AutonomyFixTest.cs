using System;
using Ts3Fixes;

// Offline checks of AutonomyFixCore (mods/ts3fixes/src/AutonomyFix.cs, docs/2034). The mutant rows are EA's own
// behaviour: each one must give the broken answer the fix is there to change. Limits are the shipped tuning
// (Motives XML B56101E9CA0B1309, Autonomy XML 3407706AB3502622, Motive XML F8D47557A2E45D9E).
static class AutonomyFixTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static bool Near(float a, float b) { return a - b < 0.0001f && b - a < 0.0001f; }

    // shipped fun-exit limits: { user human, user pet, autonomous human, autonomous pet } for Bladder, Energy, Hunger, Social
    static readonly float[][] kLim = {
        new float[] { -91f, -91f, -61f, -61f },
        new float[] { -90f, -90f, -82f, -82f },
        new float[] { -81f, -37f, -62f, -37f },
        new float[] { -101f, -60f, -101f, -30f } };
    static readonly string[] kName = { "Bladder", "Energy", "Hunger", "Social" };

    // EA's CheckMotivesForTimeToLeave: the limit by autonomous flag, then species
    static float ExitLimit(int m, bool human, bool autonomous)
    {
        float[] l = kLim[m];
        return autonomous ? AutonomyFixCore.SpeciesLimit(human, l[2], l[3]) : AutonomyFixCore.SpeciesLimit(human, l[0], l[1]);
    }

    // EA's FunInteractionTest(funMaxed: false): kFunExit* (user-directed, human) for every species
    static float EaTestLimit(int m) { return kLim[m][0]; }

    // the fixed test: the exit's limits for an autonomous interaction
    static float FixTestLimit(int m, bool human) { return AutonomyFixCore.SpeciesLimit(human, kLim[m][2], kLim[m][3]); }

    static bool Leaves(float v, float lim) { return AutonomyFixCore.Crosses(v, lim, false); }

    // EA's HowMuchCommodityChangeIsDesired on a flat Energy curve at bedtime: the constant, whatever the change
    static float EaDesire(float change, float bedtimeConst) { return bedtimeConst; }

    static int Main()
    {
        // household gate
        Check(AutonomyFixCore.Applies(true, false, false) && AutonomyFixCore.Applies(true, true, false), "base switch: non-household Sims");
        Check(!AutonomyFixCore.Applies(true, false, true), "base switch alone: not a household Sim");
        Check(AutonomyFixCore.Applies(true, true, true), "both switches: household Sims too");
        Check(!AutonomyFixCore.Applies(false, true, true) && !AutonomyFixCore.Applies(false, true, false), "hh switch alone does nothing");

        // 1a. funexittest: the test's limits
        Check(!Leaves(-70f, EaTestLimit(2)) && Leaves(-70f, ExitLimit(2, true, true)), "mutant (EA): a human at Hunger -70 passes the test (-81) and leaves at once (-62)");
        Check(Leaves(-70f, FixTestLimit(2, true)), "fix: a human at Hunger -70 is blocked (-62)");
        Check(!Leaves(-50f, EaTestLimit(3)) && Leaves(-50f, ExitLimit(3, false, true)), "mutant (EA): a pet at Social -50 passes the test (-101) and leaves at once (-30)");
        Check(Leaves(-50f, FixTestLimit(3, false)), "fix: a pet at Social -50 is blocked (-30)");
        Check(!Leaves(-50f, EaTestLimit(2)) && Leaves(-50f, FixTestLimit(2, false)), "pet Hunger -50: EA's test -81 passes, the fix blocks at the pet exit limit -37");
        Check(!Leaves(-85f, EaTestLimit(1)) && Leaves(-85f, FixTestLimit(1, true)), "human Energy -85: EA -90 passes, the fix blocks at -82");
        Check(!Leaves(-65f, -72f) && Leaves(-65f, -62f), "horse thirst -65: EA's test (kPetFunExitHorseThirst -72) passes, the exit (-62) leaves; the fix uses -62");
        Check(!Leaves(-50f, FixTestLimit(2, true)) && !Leaves(-50f, ExitLimit(2, true, true)), "human Hunger -50: neither blocked nor leaving");
        Check(!Leaves(-100f, FixTestLimit(3, true)), "human Social -100: both limits -101, unchanged");
        // the invariant the fix gives: for an autonomous interaction the test blocks exactly where the exit leaves
        bool same = true, eaSame = true;
        for (int m = 0; m < 4; m++)
            for (int s = 0; s < 2; s++)
                for (int v = -101; v <= 100; v++)
                {
                    bool human = s == 0;
                    bool exit = Leaves(v, ExitLimit(m, human, true));
                    if (Leaves(v, FixTestLimit(m, human)) != exit) { same = false; Console.WriteLine("  differs: " + kName[m] + " " + (human ? "human" : "pet") + " " + v); }
                    if (Leaves(v, EaTestLimit(m)) != exit) eaSame = false;
                }
        Check(same, "fix: test blocks iff the autonomous exit leaves (4 motives x 2 species x -101..100)");
        Check(!eaSame, "mutant (EA): test and autonomous exit disagree somewhere");
        // temperature and the hot-side comparison
        Check(AutonomyFixCore.TempOut(-90f, -90f, 90f) && AutonomyFixCore.TempOut(90f, -90f, 90f) && !AutonomyFixCore.TempOut(0f, -90f, 90f), "temperature: at or past either limit");
        Check(AutonomyFixCore.Crosses(95f, 90f, true) && !AutonomyFixCore.Crosses(85f, 90f, true) && AutonomyFixCore.Crosses(-90f, -90f, false), "CheckIfTimeToLeave comparison, both directions");

        // 1b. funexittest: no fun exit for a motive the interaction satisfies
        Check(AutonomyFixCore.StayForSatiable(true, true), "at the limit, the interaction satisfies the motive: stay");
        Check(!AutonomyFixCore.StayForSatiable(true, false), "at the limit, not satisfied: EA's exit");
        Check(!AutonomyFixCore.StayForSatiable(false, true), "above the limit: EA's method");
        Check(Leaves(-70f, -62f), "mutant (EA): the normal branch leaves at the limit whatever the interaction gives");

        // counter: fun-quick-exits window
        Check(AutonomyFixCore.QuickExit(0f) && AutonomyFixCore.QuickExit(0.5f) && AutonomyFixCore.QuickExit(1f), "within one sim-minute");
        Check(!AutonomyFixCore.QuickExit(1.01f) && !AutonomyFixCore.QuickExit(-1f), "later, or a start time in the future: not counted");

        // 2. bedtimeenergydesire (shipped kDesireToGoToSleepWhenSleepy 200)
        const float bed = 200f;
        Check(AutonomyFixCore.BedtimeDesire(true, 50f, bed, bed) == bed, "an Energy gain (bed sleep) keeps EA's full value");
        Check(AutonomyFixCore.BedtimeDesire(true, 5f, bed, bed) == bed, "a small Energy gain keeps it too (not scaled, docs/2034 §2)");
        Check(AutonomyFixCore.BedtimeDesire(true, 0f, bed, bed) == 0f, "zero Energy change: 0");
        Check(AutonomyFixCore.BedtimeDesire(true, -10f, bed, bed) == 0f && EaDesire(-10f, bed) == bed, "an Energy loss: 0; mutant (EA): 200, as much as a bed");
        Check(AutonomyFixCore.BedtimeDesire(true, -10f, -0.3f, bed) == -0.3f, "off the bedtime branch: EA's formula untouched");
        Check(AutonomyFixCore.BedtimeDesire(false, -10f, bed, bed) == bed, "another commodity: untouched");

        // 3. resortpoolhygiene
        Check(AutonomyFixCore.PoolLoss(true, false, true, false, true, true, 0.1f, 1f), "unchlorinated resort pool, Hygiene frozen by the swim: the loss applies");
        Check(AutonomyFixCore.PoolLoss(true, false, true, false, true, true, 1f, 1f), "an update of exactly the auto-satisfy cap: applies (EA: > cap auto-satisfies)");
        Check(!AutonomyFixCore.PoolLoss(true, true, true, false, true, true, 0.1f, 1f), "chlorinated: no loss");
        Check(!AutonomyFixCore.PoolLoss(false, false, true, false, true, true, 0.1f, 1f), "not a resort: no loss");
        Check(!AutonomyFixCore.PoolLoss(true, false, false, false, true, true, 0.1f, 1f), "Hygiene decaying: EA's own line applies it, not twice");
        Check(!AutonomyFixCore.PoolLoss(true, false, true, true, true, true, 0.1f, 1f), "Pristine on: stays frozen");
        Check(!AutonomyFixCore.PoolLoss(true, false, true, false, false, true, 0.1f, 1f), "low-LOD Sim: EA auto-satisfies");
        Check(!AutonomyFixCore.PoolLoss(true, false, true, false, true, false, 0.1f, 1f), "motive decay off for the Sim: none");
        Check(!AutonomyFixCore.PoolLoss(true, false, true, false, true, true, 1.5f, 1f) && !AutonomyFixCore.PoolLoss(true, false, true, false, true, true, 0f, 1f), "long update (auto-satisfied) or none: no loss");
        Check(Near(AutonomyFixCore.PoolTarget(50f, -20f, 0.5f), 40f), "half an hour: -10");
        float h = 50f;
        for (int i = 0; i < 60; i++) h = AutonomyFixCore.PoolTarget(h, -20f, 1f / 60f);
        Check(h - 30f < 0.001f && 30f - h < 0.001f, "an hour of one-minute updates: -20");
        Check(50f != h, "mutant (EA): frozen Hygiene stays at 50 for the whole swim");

        // 4. decayfreezerestore
        Check(AutonomyFixCore.Refreeze(true, true), "buff on, decay back on: frozen again");
        Check(!AutonomyFixCore.Refreeze(true, false), "buff on, still frozen: nothing to do");
        Check(!AutonomyFixCore.Refreeze(false, true), "buff gone (its OnRemoval): decay stays on");

        Console.WriteLine((sFail == 0 ? "ok " : "FAILED ") + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
