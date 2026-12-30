// Offline self-check of the far-rh L1 completion rules (mods/ts3fixes/src/FarCareerL1Core.cs, docs/406 §9.6).
// Built and run by run.ts (also once per mutant: every mutant must make this exit non-zero).
using System;
using L1 = Ts3Fixes.FarCareerL1Core;

static class FarRhL1Test
{
    static int sFail, sPass;
    static void Ok(bool c, string what) { if (c) sPass++; else { sFail++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        // strip: a player / selected / unknown-scope Sim is never stripped, whatever is armed
        Ok(L1.StripMask(true, true, true, true) == 0, "strip: player never");
        Ok(L1.StripMask(false, true, false, false) == L1.KGameDay, "strip: game days");
        Ok(L1.StripMask(false, false, true, false) == L1.KDemotion, "strip: demotion");
        Ok(L1.StripMask(false, false, false, true) == L1.KCarpool, "strip: carpool");
        Ok(L1.StripMask(false, true, true, true) == (L1.KGameDay | L1.KDemotion | L1.KCarpool), "strip: all three");
        Ok(L1.StripMask(false, false, false, false) == 0, "strip: nothing armed, nothing recorded");

        // game days: only what was stripped, only when none is armed (no double), only with a Sim (EA's SetLevel rule)
        Ok(L1.GameDayRearm(L1.KGameDay, true, false, true), "gameday: stripped, none armed, Sim");
        Ok(!L1.GameDayRearm(0, true, false, true), "gameday: not stripped");
        Ok(!L1.GameDayRearm(L1.KDemotion, true, false, true), "gameday: other kind stripped");
        Ok(!L1.GameDayRearm(L1.KGameDay, false, false, true), "gameday: no win-loss metric");
        Ok(!L1.GameDayRearm(L1.KGameDay, true, true, true), "gameday: armed again by a level change = no double");
        Ok(!L1.GameDayRearm(L1.KGameDay, true, false, false), "gameday: no Sim");

        // demotion: only while still imminent (a level change at reattach cleared it)
        Ok(L1.DemotionRearm(L1.KDemotion, true), "demotion: stripped and imminent");
        Ok(!L1.DemotionRearm(L1.KDemotion, false), "demotion: cleared by a level change");
        Ok(!L1.DemotionRearm(L1.KGameDay, true), "demotion: not stripped");

        // carpool: EA's Career.OnStartup condition
        Ok(L1.CarpoolRearm(L1.KCarpool, true, true, true), "carpool: stripped, level has one, enabled, none now");
        Ok(!L1.CarpoolRearm(0, true, true, true), "carpool: not stripped");
        Ok(!L1.CarpoolRearm(L1.KCarpool, false, true, true), "carpool: level has none");
        Ok(!L1.CarpoolRearm(L1.KCarpool, true, false, true), "carpool: disabled");
        Ok(!L1.CarpoolRearm(L1.KCarpool, true, true, false), "carpool: already one");

        // go-to-work one-shot: day 1 = Monday (bit 1), Mon-Fri 0x3E, start 9:00
        const int MonFri = 0x3E;
        Ok(L1.GoToWorkDue(24 + 8.0, 9f, MonFri, true, false), "gotowork: Mon 8:00, start 9:00");
        Ok(L1.GoToWorkDue(24 + 7.5, 9f, MonFri, true, false), "gotowork: Mon 7:30 inside the window");
        Ok(!L1.GoToWorkDue(24 + 7.0, 9f, MonFri, true, false), "gotowork: exactly 2 h before = the re-armed day alarm's job");
        Ok(!L1.GoToWorkDue(24 + 6.0, 9f, MonFri, true, false), "gotowork: before the window");
        Ok(!L1.GoToWorkDue(24 + 9.0, 9f, MonFri, true, false), "gotowork: at start (the far model ends the shift)");
        Ok(!L1.GoToWorkDue(24 + 10.0, 9f, MonFri, true, false), "gotowork: shift running");
        Ok(!L1.GoToWorkDue(0 + 8.0, 9f, MonFri, true, false), "gotowork: Sunday off");
        Ok(!L1.GoToWorkDue(6 * 24 + 8.0, 9f, MonFri, true, false), "gotowork: Saturday off");
        Ok(L1.GoToWorkDue(5 * 24 + 8.0, 9f, MonFri, true, false), "gotowork: Friday");
        Ok(!L1.GoToWorkDue(24 + 8.0, 9f, MonFri, false, false), "gotowork: no Sim");
        Ok(!L1.GoToWorkDue(24 + 8.0, 9f, MonFri, true, true), "gotowork: at work");
        Ok(!L1.GoToWorkDue(24 + 8.0, 9f, 0, true, false), "gotowork: no work days");
        // night shift starting 1:00: the window is the evening before, the start day decides
        Ok(L1.GoToWorkDue(0 + 23.5, 1f, MonFri, true, false), "gotowork: Sun 23:30 for a Mon 1:00 start");
        Ok(!L1.GoToWorkDue(5 * 24 + 23.5, 1f, MonFri, true, false), "gotowork: Fri 23:30 for a Sat 1:00 start (off)");
        Ok(!L1.GoToWorkDue(-1.0, 9f, MonFri, true, false), "gotowork: negative clock");
        // later weeks: the weekday wraps
        Ok(L1.GoToWorkDue(8 * 24 + 8.0, 9f, MonFri, true, false), "gotowork: Monday of week 2");
        Ok(!L1.GoToWorkDue(7 * 24 + 8.0, 9f, MonFri, true, false), "gotowork: Sunday of week 2");

        // harness check: re-armed set right, no double
        Ok(L1.RearmOk(L1.KGameDay, true, true, false, 5, 0, 1), "rearm ok: five game days");
        Ok(!L1.RearmOk(L1.KGameDay, true, true, false, 0, 0, 1), "rearm bad: game days missing");
        Ok(!L1.RearmOk(L1.KGameDay, true, true, false, 10, 0, 2), "rearm bad: double");
        Ok(!L1.RearmOk(0, true, false, false, 0, 0, 2), "rearm bad: any double");
        Ok(L1.RearmOk(L1.KGameDay, false, true, false, 0, 0, 1), "rearm ok: no Sim, none wanted");
        Ok(L1.RearmOk(L1.KDemotion, true, false, true, 0, 1, 1), "rearm ok: demotion");
        Ok(!L1.RearmOk(L1.KDemotion, true, false, true, 0, 0, 1), "rearm bad: demotion missing");
        Ok(L1.RearmOk(L1.KDemotion, true, false, false, 0, 0, 1), "rearm ok: demotion cleared by a level change");
        Ok(L1.RearmOk(0, true, true, false, 0, 0, 1), "rearm ok: nothing stripped");

        Ok(L1.MaskName(0) == "none" && L1.MaskName(L1.KGameDay | L1.KCarpool) == "gameday+carpool" && L1.MaskName(L1.KDemotion) == "demotion", "mask names");

        // demotion warning: the remaining time is saved at the detach and re-armed with what is left, never a fresh 48 h, at least 1 h
        Ok(L1.DemotionLeftH(30.0, 100.0, 100.0) == 30.0, "demotion left: no far time passed");
        Ok(L1.DemotionLeftH(30.0, 100.0, 110.0) == 20.0, "demotion left: far time counts");
        Ok(L1.DemotionLeftH(30.0, 100.0, 129.5) == 1.0, "demotion left: 0.5 h left lifts to the 1 h floor");
        Ok(L1.DemotionLeftH(30.0, 100.0, 500.0) == 1.0, "demotion left: long over lifts to the 1 h floor");
        Ok(L1.DemotionLeftH(0.0, 100.0, 100.0) == 1.0, "demotion left: nothing left lifts to the 1 h floor");
        Ok(L1.DemotionLeftH(48.0, 100.0, 100.0) == 48.0, "demotion left: never above what was left");

        // ProSports reattach after the hour-before alarm: day 5 (bit 5) is a game day, game 18:00-21:00
        const int GD = 1 << 5;
        Ok(L1.GameDayPushDue(L1.KGameDay, 5 * 24 + 17.5, 18f, 3f, GD, true), "gamepush: 17:30, hour-before passed, game ahead");
        Ok(L1.GameDayPushDue(L1.KGameDay, 5 * 24 + 17.0, 18f, 3f, GD, true), "gamepush: exactly 17:00 (alarm is not re-armed for today)");
        Ok(L1.GameDayPushDue(L1.KGameDay, 5 * 24 + 19.0, 18f, 3f, GD, true), "gamepush: game running");
        Ok(!L1.GameDayPushDue(L1.KGameDay, 5 * 24 + 16.9, 18f, 3f, GD, true), "gamepush: before 17:00 the re-armed alarm does it");
        Ok(!L1.GameDayPushDue(L1.KGameDay, 5 * 24 + 21.0, 18f, 3f, GD, true), "gamepush: game over");
        Ok(!L1.GameDayPushDue(L1.KGameDay, 5 * 24 + 23.0, 18f, 3f, GD, true), "gamepush: game long over");
        Ok(!L1.GameDayPushDue(L1.KGameDay, 4 * 24 + 17.5, 18f, 3f, GD, true), "gamepush: not a game day");
        Ok(L1.GameDayPushDue(L1.KGameDay, 12 * 24 + 17.5, 18f, 3f, GD, true), "gamepush: day 12 = day 5 of week 2");
        Ok(!L1.GameDayPushDue(0, 5 * 24 + 17.5, 18f, 3f, GD, true), "gamepush: game days were not stripped");
        Ok(!L1.GameDayPushDue(L1.KDemotion, 5 * 24 + 17.5, 18f, 3f, GD, true), "gamepush: other kind stripped");
        Ok(!L1.GameDayPushDue(L1.KGameDay, 5 * 24 + 17.5, 18f, 3f, GD, false), "gamepush: no Sim");
        Ok(!L1.GameDayPushDue(L1.KGameDay, 5 * 24 + 0.5, 0.5f, 3f, GD, true), "gamepush: window crossing midnight is never due");
        Ok(!L1.GameDayPushDue(L1.KGameDay, 5 * 24 + 22.0, 22f, 3f, GD, true), "gamepush: game past midnight is never due");

        // save while stripped: a small career model, alarms as counts; the write sees them, afterwards they are off again
        foreach (string how in new string[] { "ok", "fails", "throws" })
        {
            int gd = 0, dem = 0, seenGd = -1, seenDem = -1, put = 0; uint r = 99;
            try
            {
                r = L1.SaveWrite(delegate { put = L1.SaveMask(L1.KGameDay | L1.KDemotion, true, gd > 0, true, dem > 0); if ((put & L1.KGameDay) != 0) gd += 5; if ((put & L1.KDemotion) != 0) dem++; },
                    delegate { seenGd = gd; seenDem = dem; if (how == "throws") throw new InvalidOperationException(); return how == "ok" ? 0u : 11u; },
                    delegate { if ((put & L1.KGameDay) != 0) gd = 0; if ((put & L1.KDemotion) != 0) dem = 0; });
            }
            catch (InvalidOperationException) { r = 77; }
            Ok(seenGd == 5 && seenDem == 1, "save " + how + ": the write has the alarms");
            Ok(gd == 0 && dem == 0, "save " + how + ": stripped again");
            Ok(r == (how == "ok" ? 0u : how == "fails" ? 11u : 77u), "save " + how + ": result passed on");
        }
        Ok(L1.SaveMask(L1.KCarpool, true, false, true, false) == 0, "save: only what was stripped");
        Ok(L1.SaveMask(L1.KGameDay | L1.KDemotion, true, true, true, true) == 0, "save: armed already = no second one");
        Ok(L1.SaveMask(L1.KGameDay | L1.KDemotion, false, false, false, false) == 0, "save: no metric, not imminent");

        // load repair acts once, never on a player Sim, never a second alarm
        {
            int gd = 0, dem = 0, acts = 0;
            for (int i = 0; i < 2; i++)
            {
                int m = L1.RepairMask(false, true, true, gd > 0, gd, true, dem > 0, dem);
                if (m != 0) acts++;
                if ((m & L1.KGameDay) != 0) gd += 5;
                if ((m & L1.KDemotion) != 0) dem++;
            }
            Ok(acts == 1 && gd == 5 && dem == 1, "repair: acts once");
        }
        Ok(L1.RepairMask(true, true, true, false, 0, true, false, 0) == 0, "repair: player never");
        Ok(L1.RepairMask(false, true, true, false, 5, true, false, 1) == 0, "repair: timers there = not missing");
        Ok(L1.RepairMask(false, true, true, true, 0, true, true, 0) == 0, "repair: handles there = not missing");
        Ok(L1.RepairMask(false, false, true, false, 0, false, false, 0) == 0, "repair: no Sim, not imminent");
        Ok(L1.RepairMask(false, true, false, false, 0, false, false, 0) == 0, "repair: no win-loss metric");

        Console.WriteLine("farrhl1 selftest: " + sPass + " passed, " + sFail + " failed");
        return sFail == 0 ? 0 : 1;
    }
}
