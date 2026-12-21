using System;
using Ts3Fixes;

// Offline checks of CareerFixCore (mods/ts3fixes/src/CareerFix.cs, docs/2035). The mutant rows are EA's own formulas:
// each one must give the broken number the fix is there to change.
static class CareerFixTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static bool Near(float a, float b) { return a - b < 0.01f && b - a < 0.01f; }

    // EA's daily metric callback (Business.MeetingsHeldCallback and its three siblings) on one array
    static void Shift(int[] a, int today)
    {
        for (int i = 0; i < a.Length - 1; i++) a[i] = a[i + 1];
        a[a.Length - 1] = today;
    }

    static int Sum(int[] a) { int s = 0; foreach (int v in a) s += v; return s; }

    // EA's UpdateReportsAndReviewsAlarm: add when there is none and the Sim can interview, else remove a live one
    static bool EaAlarm(bool live, bool canInterview) { return !live && canInterview; }

    // the hook: EA's call, then EA's call once more when ReAdd says so
    static bool FixAlarm(bool live, bool canInterview)
    {
        bool after = EaAlarm(live, canInterview);
        if (CareerFixCore.ReAdd(live, after, canInterview)) after = EaAlarm(after, canInterview);
        return after;
    }

    // EA's GetCurrentLevelGoalXp
    static float EaGoal(int goal, int overmax, float init, float add)
    {
        float num = goal;
        if (overmax >= 0) { num += init; for (int i = 1; i <= overmax; i++) num *= add; }
        return num;
    }

    // a scan over holders in order (index 0 = the static career); returns which got copies
    static bool[] Plan(int[] container, bool[] player, bool on, bool hh)
    {
        int[] count = new int[16];
        foreach (int c in container) count[c]++;
        bool[] copied = new bool[container.Length];
        for (int i = 1; i < container.Length; i++)
        {
            int n = count[container[i]];
            if (!CareerFixCore.NeedsCopy(n, false, CareerFixCore.Applies(on, hh, player[i]))) continue;
            count[container[i]] = n - 1;
            copied[i] = true;
        }
        return copied;
    }

    static int Main()
    {
        // household gate
        Check(CareerFixCore.Applies(true, false, false) && CareerFixCore.Applies(true, true, false), "base switch: non-household Sims");
        Check(!CareerFixCore.Applies(true, false, true), "base switch alone: not a household (or unknown-scope) Sim");
        Check(CareerFixCore.Applies(true, true, true), "both switches: household Sims too");
        Check(!CareerFixCore.Applies(false, true, true) && !CareerFixCore.Applies(false, true, false), "hh switch alone does nothing");

        // 1. careerclonefresh: one 7-day array shared by the player and 7 NPC businessmen (EA's Clone)
        int[] shared = new int[7];
        for (int day = 0; day < 7; day++) { Shift(shared, 2); for (int npc = 0; npc < 7; npc++) Shift(shared, 0); }
        Check(Sum(shared) == 0, "mutant (EA): 2 meetings a day for a week, the shared window reads 0");
        int[] own = new int[7];
        for (int day = 0; day < 7; day++) Shift(own, 2);
        Check(Sum(own) == 14, "fix: the player's own window reads 14");
        Check(!CareerFixCore.NeedsCopy(1, false, true), "a container nobody else holds: kept");
        Check(!CareerFixCore.NeedsCopy(3, true, true), "the static career keeps its object");
        Check(CareerFixCore.NeedsCopy(2, false, true) && !CareerFixCore.NeedsCopy(2, false, false), "shared: copied when in scope only");
        bool[] p = Plan(new int[] { 1, 1, 1, 1 }, new bool[] { false, true, false, false }, true, false);
        Check(!p[0] && !p[1] && p[2] && p[3], "static + player + 2 NPCs, base only: the NPCs get copies, the player's object stays");
        p = Plan(new int[] { 1, 1, 1, 1 }, new bool[] { false, true, false, false }, true, true);
        Check(!p[0] && p[1] && p[2] && p[3], "the same with hh: everyone but the static gets a copy");
        p = Plan(new int[] { 1, 2, 2 }, new bool[] { false, false, false }, true, true);
        Check(!p[0] && p[1] && !p[2], "two NPCs sharing (static apart): one copy, the last keeps the original");
        p = Plan(new int[] { 1, 2, 3 }, new bool[] { false, false, true }, true, true);
        Check(!p[0] && !p[1] && !p[2], "nothing shared: nothing copied");
        p = Plan(new int[] { 1, 1, 1 }, new bool[] { false, true, true }, false, true);
        Check(!p[1] && !p[2], "switch off: nothing copied");

        // 2. reportsalarmkeep: four promotions of a Sim that can interview, the alarm live at the start
        bool ea = true, fix = true;
        int eaLive = 0, fixLive = 0;
        for (int i = 0; i < 4; i++) { ea = EaAlarm(ea, true); fix = FixAlarm(fix, true); if (ea) eaLive++; if (fix) fixLive++; }
        Check(eaLive == 2 && !EaAlarm(true, true), "mutant (EA): every second promotion removes the alarm");
        Check(fixLive == 4 && FixAlarm(true, true), "fix: the alarm stays through every promotion");
        Check(!FixAlarm(true, false) && !CareerFixCore.ReAdd(true, false, false), "a level that cannot interview: removed, as EA");
        Check(FixAlarm(false, true) && !CareerFixCore.ReAdd(false, true, true), "no alarm yet: EA adds it, nothing more");
        Check(!FixAlarm(false, false), "no alarm, cannot interview: none");
        Check(!CareerFixCore.ReAdd(true, true, true), "EA kept a live alarm: nothing to add");

        // 3. skillstipendload
        Check(CareerFixCore.ArmStipend(true, false, false, false, 50f), "Bot Builder (50 a week) after a load: armed");
        Check(!CareerFixCore.ArmStipend(true, false, false, false, 0f), "no stipend (Writer): not armed");
        Check(!CareerFixCore.ArmStipend(true, true, false, false, 50f), "quit career: not armed");
        Check(!CareerFixCore.ArmStipend(true, false, true, false, 50f) && !CareerFixCore.ArmStipend(true, false, false, true, 50f), "vacation or future world: not armed");
        Check(!CareerFixCore.ArmStipend(false, false, false, false, 50f), "not a SkillBasedCareer: not armed");
        Check(!CareerFixCore.ArmStipend(true, false, false, false, float.NaN), "NaN stipend: not armed");
        // leave: a household Bot Builder quits and takes a new self-employed job with a stipend, one week passes
        int eaAlarms = 1, fixAlarms = 1;
        if (CareerFixCore.DropStipendAlarm(false, false, true, true)) eaAlarms--;
        if (CareerFixCore.DropStipendAlarm(true, true, true, true)) fixAlarms--;
        eaAlarms++; fixAlarms++;  // the new job's SetAttributesForNewJob arms its own
        Check(eaAlarms == 2, "mutant (EA): the old career keeps its alarm, the Sim is paid twice a week");
        Check(fixAlarms == 1, "fix: the old alarm goes at LeaveJob, paid once");
        Check(!CareerFixCore.DropStipendAlarm(true, false, true, true), "base switch alone: a household Sim's alarm stays (EA)");
        Check(CareerFixCore.DropStipendAlarm(true, false, false, true), "base switch: an NPC's alarm goes");
        Check(!CareerFixCore.DropStipendAlarm(true, true, true, false), "no live alarm: nothing to remove");
        Check(!CareerFixCore.DropStipendAlarm(false, true, false, true), "switch off: nothing removed");

        // 4. xplossbuffs (Jobtastic 2, Basil 1.05)
        float both = CareerFixCore.BuffFactor(true, 2f, true, 1.05f);
        Check(Near(both, 2.1f) && CareerFixCore.BuffFactor(false, 2f, false, 1.05f) == 1f, "factor: the product, 1 without buffs");
        Check(Near(-30f * 2f, -60f), "mutant (EA): a Jobtastic firefighter's -30 is -60");
        Check(Near(CareerFixCore.LossInput(-30f, 2f, false) * 2f, -30f), "fix: the loss stays -30");
        Check(Near(CareerFixCore.LossInput(-25f, both, false) * both, -25f), "both buffs: the fake-sick -25 stays -25");
        Check(CareerFixCore.LossInput(30f, 2f, false) == 30f, "a gain keeps the buffs");
        Check(CareerFixCore.LossInput(-30f, 2f, true) == -30f, "kApplyXpBonusToXpLoss: EA's scaling kept");
        Check(CareerFixCore.LossInput(0f, 2f, false) == 0f && CareerFixCore.LossInput(-30f, 1f, false) == -30f, "zero, or no buff: untouched");
        Check(CareerFixCore.LossInput(-30f, 0f, false) == -30f && CareerFixCore.LossInput(-30f, float.NaN, false) == -30f
            && CareerFixCore.LossInput(-30f, float.PositiveInfinity, false) == -30f, "a factor that cannot be undone: left to EA");

        // 5. overmaxgoal (shipped tuning 1.17 / 1.17, top level goal 10000)
        Check(Near(EaGoal(10000, -1, 1.17f, 1.17f), 10000f) && Near(CareerFixCore.OvermaxGoal(10000, -1, 1.17f, 1.17f), 10000f), "not in overmax: the level goal");
        Check(Near(EaGoal(10000, 0, 1.17f, 1.17f), 10001.17f), "mutant (EA): first overmax step 10001.17");
        Check(Near(CareerFixCore.OvermaxGoal(10000, 0, 1.17f, 1.17f), 11700f), "fix: first overmax step 11700");
        Check(Near(EaGoal(10000, 2, 1.17f, 1.17f), 13690.6f) && Near(CareerFixCore.OvermaxGoal(10000, 2, 1.17f, 1.17f), 16016.13f), "third step: 13690.6 (EA), 16016.13 (fix)");
        Check(Near(CareerFixCore.OvermaxGoal(10000, 3, 1.5f, 1.5f), 50625f), "C# defaults 1.5 / 1.5, fourth step: 50625");
        Check(CareerFixCore.OvermaxGoal(10000, 5, 1.17f, 1.17f) > EaGoal(10000, 5, 1.17f, 1.17f), "every overmax step is harder than EA's");
        // the hook's shape: EA's result rescaled (CareerFixCore.OvermaxFixUp) is the fix's goal
        bool same = true;
        for (int lv = 0; lv <= 6; lv++)
        {
            float want = CareerFixCore.OvermaxGoal(10000, lv, 1.17f, 1.17f), got = CareerFixCore.OvermaxFixUp(EaGoal(10000, lv, 1.17f, 1.17f), 10000, 1.17f);
            if (!(want - got < want * 1e-5f && got - want < want * 1e-5f)) same = false;
        }
        Check(same, "fix-up of EA's result: the fix's goal at overmax 0..6 (1.17 / 1.17)");
        Check(Near(CareerFixCore.OvermaxFixUp(EaGoal(10000, 3, 1.5f, 1.5f), 10000, 1.5f), 50625f), "fix-up, C# defaults, fourth step: 50625");
        Check(Near(CareerFixCore.OvermaxFixUp(EaGoal(10000, 0, 1.17f, 1.17f), 10000, 1.17f), 11700f), "fix-up, first step: 11700");
        Check(CareerFixCore.OvermaxFixUp(-1f, 10000, 1.17f) == -1f, "EA's -1 (no level data) stays -1");
        Check(CareerFixCore.OvermaxFixUp(5f, 0, 0f) == 5f, "zero goal and multiplier: EA's result");

        // 6. embezzleclamp (shipped tuning: share 0.1, min 50, max 5000)
        Check(CareerFixCore.EmbezzleAmount(0, 0.1f, 50, 5000) == 50 && 0 - 50 < 0, "mutant (EA): an empty fund gives 50 and goes to -50");
        Check(CareerFixCore.EmbezzleSkip(0, 50) && CareerFixCore.EmbezzleSkip(30, CareerFixCore.EmbezzleAmount(30, 0.1f, 50, 5000)), "fix: a fund under 50 skips the event");
        Check(!CareerFixCore.EmbezzleSkip(50, CareerFixCore.EmbezzleAmount(50, 0.1f, 50, 5000)), "a fund of 50: EA takes all 50");
        Check(CareerFixCore.EmbezzleAmount(1000, 0.1f, 50, 5000) == 100 && !CareerFixCore.EmbezzleSkip(1000, 100), "a fund of 1000: EA's 100");
        Check(CareerFixCore.EmbezzleAmount(100000, 0.1f, 50, 5000) == 5000, "a big fund: EA's cap 5000");
        Check(CareerFixCore.EmbezzleSkip(1000, CareerFixCore.EmbezzleAmount(1000, 1.5f, 50, 5000)), "a share above 1 (tuning mod): more than the fund, skipped");
        Check(CareerFixCore.EmbezzleSkip(-20, CareerFixCore.EmbezzleAmount(-20, 0.1f, 50, 5000)), "a fund already negative: skipped");

        Console.WriteLine((sFail == 0 ? "ok " : "FAILED ") + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
