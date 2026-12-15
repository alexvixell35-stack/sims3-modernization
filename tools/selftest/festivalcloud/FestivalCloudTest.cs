// Offline self-check of the festival-lot clouding rules (mods/ts3fixes/src/CloudedFestivalCore.cs, docs/370 §164).
using System;
using Ts3Fixes;

static class FestivalCloudTest
{
    static int sFail, sRun;
    static void Eq<T>(string what, T want, T got)
    {
        sRun++;
        if (Equals(want, got)) return;
        sFail++;
        Console.WriteLine("FAIL " + what + ": want " + want + " got " + got);
    }

    static int Main()
    {
        const int C = CloudedFestivalCore.kLsConstruction, N = CloudedFestivalCore.kLsNone;
        // TargetSeason: EA's pick (UpdateSeason gates on Enabled, IsKickNeeded does not)
        Eq("target no ep8", N, CloudedFestivalCore.TargetSeason(false, true, true, 5f, 0, 3));
        Eq("target disabled gated", N, CloudedFestivalCore.TargetSeason(true, false, true, 5f, 0, 3));
        Eq("target disabled ungated", 3, CloudedFestivalCore.TargetSeason(true, false, false, 5f, 0, 3));
        Eq("target day0 construction", C, CloudedFestivalCore.TargetSeason(true, true, true, 0.5f, 3, 2));
        Eq("target day0 no construction items", 2, CloudedFestivalCore.TargetSeason(true, true, true, 0.5f, 0, 2));
        Eq("target day1 boundary", 2, CloudedFestivalCore.TargetSeason(true, true, true, 1f, 3, 2));
        Eq("target winter", 4, CloudedFestivalCore.TargetSeason(true, true, true, 9f, 0, 4));
        Eq("target spring", 1, CloudedFestivalCore.TargetSeason(true, true, true, 9f, 0, 1));
        Eq("target bad season", N, CloudedFestivalCore.TargetSeason(true, true, true, 9f, 0, 5));
        Eq("target common", N, CloudedFestivalCore.TargetSeason(true, true, true, 9f, 0, 0));
        Eq("target negative season", N, CloudedFestivalCore.TargetSeason(true, true, true, 9f, 0, -1));

        // KickPending: IsKickNeeded's test
        int[] items = { 0, 5, 0, 7, 0, 0 };
        Eq("kick same season", false, CloudedFestivalCore.KickPending(1, 1, items));
        Eq("kick none target", false, CloudedFestivalCore.KickPending(1, N, items));
        Eq("kick new set has items", true, CloudedFestivalCore.KickPending(2, 3, items));
        Eq("kick old set has items", true, CloudedFestivalCore.KickPending(1, 2, items));
        Eq("kick both empty", false, CloudedFestivalCore.KickPending(2, 4, items));
        Eq("kick null items", false, CloudedFestivalCore.KickPending(1, 2, null));
        Eq("kick out of range", false, CloudedFestivalCore.KickPending(N, 9, items));
        Eq("kick into construction set", true, CloudedFestivalCore.KickPending(2, C, new int[] { 0, 0, 0, 0, 0, 3 }));
        Eq("kick from none marker", true, CloudedFestivalCore.KickPending(N, 1, items));

        // InWindow: open hours with the lead, midnight wrap
        Eq("win before lead", false, CloudedFestivalCore.InWindow(5.9f, 8f, 23f, 2f));
        Eq("win lead start", true, CloudedFestivalCore.InWindow(6f, 8f, 23f, 2f));
        Eq("win open", true, CloudedFestivalCore.InWindow(12f, 8f, 23f, 2f));
        Eq("win close hour", false, CloudedFestivalCore.InWindow(23f, 8f, 23f, 2f));
        Eq("win just before close", true, CloudedFestivalCore.InWindow(22.99f, 8f, 23f, 2f));
        Eq("win night", false, CloudedFestivalCore.InWindow(2f, 8f, 23f, 2f));
        Eq("win wrap evening", true, CloudedFestivalCore.InWindow(23f, 20f, 2f, 1f));
        Eq("win wrap after midnight", true, CloudedFestivalCore.InWindow(1f, 20f, 2f, 1f));
        Eq("win wrap closed", false, CloudedFestivalCore.InWindow(10f, 20f, 2f, 1f));
        Eq("win wrap close hour", false, CloudedFestivalCore.InWindow(2f, 20f, 2f, 1f));
        Eq("win lead wraps midnight", true, CloudedFestivalCore.InWindow(23.5f, 0.5f, 6f, 1f));
        Eq("win lead wraps, closed", false, CloudedFestivalCore.InWindow(22f, 0.5f, 6f, 1f));
        Eq("win always open", true, CloudedFestivalCore.InWindow(3f, 8f, 8f, 0f));
        Eq("win lead covers day", true, CloudedFestivalCore.InWindow(4f, 8f, 6f, 2f));
        Eq("win negative lead", false, CloudedFestivalCore.InWindow(7.5f, 8f, 23f, -3f));
        Eq("win negative lead = no lead", true, CloudedFestivalCore.InWindow(9f, 8f, 23f, -3f));
        Eq("win lead past the day", true, CloudedFestivalCore.InWindow(4f, 8f, 6f, 3f));
        Eq("win long wrap span covers day", true, CloudedFestivalCore.InWindow(1.5f, 2f, 1f, 2f));
        Eq("win zero lead at open", true, CloudedFestivalCore.InWindow(8f, 8f, 23f, 0f));

        // Lead (docs/398): widens with the game speed, clamped 1..4
        Eq("lead normal", 1f, CloudedFestivalCore.Lead(1f, 1));
        Eq("lead paused/zero", 1f, CloudedFestivalCore.Lead(1f, 0));
        Eq("lead negative speed", 1f, CloudedFestivalCore.Lead(1f, -2));
        Eq("lead double", 2f, CloudedFestivalCore.Lead(1f, 2));
        Eq("lead triple", 3f, CloudedFestivalCore.Lead(1f, 3));
        Eq("lead ultra", 4f, CloudedFestivalCore.Lead(1f, 4));
        Eq("lead above ultra clamped", 4f, CloudedFestivalCore.Lead(1f, 9));
        Eq("lead scales the base", 1.5f, CloudedFestivalCore.Lead(0.5f, 3));
        Eq("lead widens the window", true, CloudedFestivalCore.InWindow(5f, 8f, 23f, CloudedFestivalCore.Lead(1f, 3)));
        Eq("lead normal does not", false, CloudedFestivalCore.InWindow(5f, 8f, 23f, CloudedFestivalCore.Lead(1f, 1)));

        // KickRoute (I-742-6): unknown scope never kicks; a yielding context kicks now, otherwise a one-shot task
        Eq("route unknown yielding", CloudedFestivalCore.kKickSkip, CloudedFestivalCore.KickRoute(false, true));
        Eq("route unknown not yielding", CloudedFestivalCore.kKickSkip, CloudedFestivalCore.KickRoute(false, false));
        Eq("route known yielding", CloudedFestivalCore.kKickNow, CloudedFestivalCore.KickRoute(true, true));
        Eq("route known not yielding", CloudedFestivalCore.kKickDefer, CloudedFestivalCore.KickRoute(true, false));

        // Hold
        Eq("hold not festival", null, CloudedFestivalCore.Hold(true, 0, false, false, false, true, true, true, 0));
        Eq("hold off marker", "festival", CloudedFestivalCore.Hold(false, 1, false, false, false, false, false, false, 0));
        Eq("hold off sub", "festival", CloudedFestivalCore.Hold(false, 0, true, false, false, false, false, false, 0));
        Eq("hold read fail", "festival check threw (unknown)", CloudedFestivalCore.Hold(true, 1, true, true, false, false, false, false, 0));
        Eq("hold twin markers", "festival markers=2", CloudedFestivalCore.Hold(true, 2, true, false, false, false, false, false, 0));
        Eq("hold job", "festival active job (household)", CloudedFestivalCore.Hold(true, 1, true, false, true, true, true, true, 3));
        Eq("hold window", "festival window", CloudedFestivalCore.Hold(true, 1, true, false, false, true, false, false, 0));
        Eq("hold kick", "festival kick pending", CloudedFestivalCore.Hold(true, 1, true, false, false, false, true, false, 0));
        Eq("hold notice", "festival notice pending", CloudedFestivalCore.Hold(true, 1, true, false, false, false, false, true, 0));
        Eq("hold sub no marker", "festival sub type without a marker", CloudedFestivalCore.Hold(true, 0, true, false, false, false, false, false, 0));
        Eq("hold season unknown", "festival season unknown", CloudedFestivalCore.Hold(true, 1, true, false, false, false, false, false, N));
        Eq("hold may cloud", null, CloudedFestivalCore.Hold(true, 1, true, false, false, false, false, false, 3));
        Eq("hold marker without sub may cloud", null, CloudedFestivalCore.Hold(true, 1, false, false, false, false, false, false, C));

        // Due
        Eq("born due sub", true, CloudedFestivalCore.BornDue(true, false));
        Eq("born due marker", true, CloudedFestivalCore.BornDue(false, true));
        Eq("born not festival", false, CloudedFestivalCore.BornDue(false, false));
        Eq("due off", true, CloudedFestivalCore.Due(false, true, false, false, false));
        Eq("due uncached", true, CloudedFestivalCore.Due(true, false, false, false, false));
        Eq("due quiet", false, CloudedFestivalCore.Due(true, true, false, false, false));
        Eq("due window", true, CloudedFestivalCore.Due(true, true, false, true, false));
        Eq("due job", true, CloudedFestivalCore.Due(true, true, true, false, false));
        Eq("due kick", true, CloudedFestivalCore.Due(true, true, false, false, true));

        // Replay
        Eq("replay off", CloudedFestivalCore.kReplayUpdate, CloudedFestivalCore.Replay(false, true, true, true));
        Eq("replay unlogged", CloudedFestivalCore.kReplayUpdate, CloudedFestivalCore.Replay(true, false, true, true));
        Eq("replay same season", CloudedFestivalCore.kReplayAlarms, CloudedFestivalCore.Replay(true, true, false, true));
        Eq("replay moved no 3:00", CloudedFestivalCore.kReplayAlarms, CloudedFestivalCore.Replay(true, true, true, false));
        Eq("replay moved + 3:00", CloudedFestivalCore.kReplayKick, CloudedFestivalCore.Replay(true, true, true, true));
        Eq("replay names", "alarms kick update", CloudedFestivalCore.ReplayName(0) + " " + CloudedFestivalCore.ReplayName(1) + " " + CloudedFestivalCore.ReplayName(2));

        Console.WriteLine((sFail == 0 ? "OK" : "FAIL") + " festivalcloud: " + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
