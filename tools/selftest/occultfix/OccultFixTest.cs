using System;
using Ts3Fixes;

// Offline checks of OccultFixCore (mods/ts3fixes/src/OccultFix.cs, docs/2036). The mutant rows are EA's own rules:
// each one must give the broken result the fix is there to change.
static class OccultFixTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    // EA's OccultVampire.OnRemoval: the trait goes only for an instantiated young adult or older
    static bool EaDropsTrait(bool instantiated, bool youngAdultOrAbove) { return instantiated && youngAdultOrAbove; }

    // EA's OccultManager.RestoreOccultIfNecessary / RestoreOccultsOneShot: an empty list and the trait make a vampire again
    static bool EaRestores(bool listEmpty, bool hasTrait) { return listEmpty && hasTrait; }

    // EA's RandomUtil.RandomChance: GetFloat(0, 100) < chance, so the chance is percent
    static float EaPercentOfRolls(float chance) { return chance < 0f ? 0f : chance > 100f ? 100f : chance; }

    static int Main()
    {
        // household gate
        Check(OccultFixCore.Applies(true, false, false) && OccultFixCore.Applies(true, true, false), "base switch: non-household Sims");
        Check(!OccultFixCore.Applies(true, false, true), "base switch alone: not a household Sim");
        Check(OccultFixCore.Applies(true, true, true), "both switches: household Sims too");
        Check(!OccultFixCore.Applies(false, true, true) && !OccultFixCore.Applies(false, true, false), "hh switch alone does nothing");

        // 1. vampcuretrait
        Check(!EaDropsTrait(false, true) && EaRestores(true, true), "mutant (EA): a story-progression cure keeps the trait, the next live-mode start restores the vampire");
        Check(!EaDropsTrait(true, false), "mutant (EA): a cured teen keeps the trait");
        Check(OccultFixCore.DropVampTrait(true, false, true), "cured, trait left: the trait goes");
        Check(!OccultFixCore.DropVampTrait(true, false, false), "cured young adult (EA took it): nothing");
        Check(!OccultFixCore.DropVampTrait(true, true, true), "still a vampire: the trait stays");
        Check(!OccultFixCore.DropVampTrait(false, false, true), "no vampire removal: nothing");

        // 4. werewolfvoice
        Check(OccultFixCore.RestorePitch(0f, 0.62f), "Werewolf buff gone, pitch still EA's 0: EA's saved pitch goes back");
        Check(!OccultFixCore.RestorePitch(0.62f, 0.62f), "pitch already back (transformation to human): nothing");
        Check(!OccultFixCore.RestorePitch(0.4f, 0.62f), "Practice Fight wolf form (pitch never set to 0): nothing");
        Check(!OccultFixCore.RestorePitch(0f, 0f), "EA never saved a pitch: nothing written");
        Check(!OccultFixCore.RestorePitch(0f, float.NaN) && !OccultFixCore.RestorePitch(0f, float.PositiveInfinity), "a broken saved value: nothing written");
        Check(!OccultFixCore.SkipEaPitch(0f), "transformation to human after EA's wolf form: EA's write runs");
        Check(OccultFixCore.SkipEaPitch(0.4f), "transformation to human after Practice Fight's wolf form: EA's write skipped");
        Check(OccultFixCore.PutPitchBack(true, 0.4f, -0.2f), "after Practice Fight's wolf form: EA's stale write undone, 0.4 back");
        Check(!OccultFixCore.PutPitchBack(true, 0.4f, 0.4f), "EA wrote the same pitch: nothing to put back");
        Check(!OccultFixCore.PutPitchBack(false, 0.4f, -0.2f), "not armed (EA's wolf form set 0): EA's write stands");

        // 5. zombiegohomehh
        Check(!OccultFixCore.SpareGoHome(true, false, false), "NPC: EA's go-home push");
        Check(OccultFixCore.SpareGoHome(true, true, false), "selectable Sim: spared");
        Check(OccultFixCore.SpareGoHome(true, false, true), "active-household Sim: spared");
        Check(!OccultFixCore.SpareGoHome(false, true, true), "switch off: EA's push for everyone");

        // 6. brainfreezechance
        Check(EaPercentOfRolls(0.5f) == 0.5f && EaPercentOfRolls(0.1f) == 0.1f, "mutant (EA): shipped 0.5 / 0.1 zombify 0.5% / 0.1% of rolls");
        Check(OccultFixCore.Percent(0.5f) == 50f, "shipped 0.5: 50%");
        Check(Math.Abs(OccultFixCore.Percent(0.1f) - 10f) < 0.0001f, "shipped 0.1: 10%");
        Check(OccultFixCore.Percent(1f) == 100f, "shipped 1: 100%");
        Check(OccultFixCore.Percent(50f) == 50f && OccultFixCore.Percent(1.5f) == 1.5f, "above 1: read as shipped (percent)");
        Check(OccultFixCore.Percent(0f) == 0f && OccultFixCore.Percent(-1f) == -1f, "0 and below: as shipped");

        // 9. mermaidtimer
        Check(OccultFixCore.KeepAlarm(true, 600f, true), "own alarm pending: kept");
        Check(!OccultFixCore.KeepAlarm(false, 0f, false), "no alarm: EA's re-add");
        Check(!OccultFixCore.KeepAlarm(true, 0f, true), "alarm due or gone: EA's re-add");
        Check(!OccultFixCore.KeepAlarm(true, 600f, false), "the handle names another alarm (another world): EA's re-add");
        // the hook's shape: EA's SetupSimHandlers runs with the field cleared, then the kept alarm goes back
        Check(OccultFixCore.PutAlarmBack(true, true) && OccultFixCore.RemoveFresh(true, true, false), "kept alarm still pending: back in the field, EA's fresh 24h alarm removed");
        Check(!OccultFixCore.PutAlarmBack(true, false), "kept alarm gone during EA's method: EA's fresh alarm stays");
        Check(!OccultFixCore.PutAlarmBack(false, true), "not armed: EA's result");
        Check(!OccultFixCore.RemoveFresh(true, false, false), "EA added no alarm: nothing to remove");
        Check(!OccultFixCore.RemoveFresh(true, true, true), "EA handed back the kept handle: not removed");
        // one load with 600 minutes left: EA restarts at 1440, the fix keeps 600 and leaves one alarm
        float left = 600f; int alarms = 1;
        bool armed = OccultFixCore.KeepAlarm(true, left, true);
        alarms++;  // EA's method: stop finds the cleared field (nothing removed), adds a fresh 1440 alarm
        if (OccultFixCore.PutAlarmBack(armed, true) && OccultFixCore.RemoveFresh(true, true, false)) alarms--;
        Check(armed && alarms == 1 && left == 600f, "simulated load: one alarm, 600 minutes left (EA: one alarm at 1440)");

        Console.WriteLine("occultfix: " + (sRun - sFail) + "/" + sRun + " rows pass");
        return sFail == 0 ? 0 : 1;
    }
}
