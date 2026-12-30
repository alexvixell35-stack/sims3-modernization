using System;
using Ts3Fixes;

// Offline self-check of FarSceneYardCore (F12 home-lot scenes of the far-Sim liveness design 2026-12-18).
static class FarSceneYardTest
{
    static int sFail;
    static void Eq(string what, object want, object got)
    {
        if (!Equals(want, got)) { sFail++; Console.WriteLine("FAIL " + what + ": want " + want + " got " + got); }
    }

    const long S = 1000000;   // one real second in us

    static int Main()
    {
        // a home that is loaded and quiet
        Eq("ready", true, FarSceneYardCore.LotReady(false, false, true, false, false));
        Eq("out", false, FarSceneYardCore.LotReady(true, false, true, false, false));
        Eq("page-out running or queued", false, FarSceneYardCore.LotReady(false, true, true, false, false));
        Eq("clouding machine not live", false, FarSceneYardCore.LotReady(false, false, false, false, false));
        Eq("sliced page-in pipeline", false, FarSceneYardCore.LotReady(false, false, true, true, false));
        Eq("page-in check", false, FarSceneYardCore.LotReady(false, false, true, false, true));

        // an NPC home
        Eq("home", true, FarSceneYardCore.HomeOk(true, true, false, true, false));
        Eq("community lot", false, FarSceneYardCore.HomeOk(false, true, false, true, false));
        Eq("no household (vacant)", false, FarSceneYardCore.HomeOk(true, false, false, true, false));
        Eq("active household's home", false, FarSceneYardCore.HomeOk(true, true, true, true, false));
        Eq("not ready", false, FarSceneYardCore.HomeOk(true, true, false, false, false));
        Eq("household Sim on it", false, FarSceneYardCore.HomeOk(true, true, false, true, true));

        // yard hours
        Eq("7:59", false, FarSceneYardCore.HourOk(7.99f));
        Eq("8:00", true, FarSceneYardCore.HourOk(8f));
        Eq("19:59", true, FarSceneYardCore.HourOk(19.99f));
        Eq("20:00", false, FarSceneYardCore.HourOk(20f));
        Eq("3:00", false, FarSceneYardCore.HourOk(3f));

        // trigger
        Eq("trigger", true, FarSceneYardCore.Trigger(true, true, false, true, true, 1));
        Eq("2 on screen", false, FarSceneYardCore.Trigger(true, true, false, true, true, 2));
        Eq("not settled", false, FarSceneYardCore.Trigger(false, true, false, true, true, 0));
        Eq("not close", false, FarSceneYardCore.Trigger(true, false, false, true, true, 0));
        Eq("held", false, FarSceneYardCore.Trigger(true, true, true, true, true, 0));
        Eq("no home", false, FarSceneYardCore.Trigger(true, true, false, false, true, 0));
        Eq("night", false, FarSceneYardCore.Trigger(true, true, false, true, false, 0));

        // cap: farscene's limits and 2 yard scenes
        Eq("cast", true, FarSceneYardCore.MayCast(true, 0));
        Eq("1 yard", true, FarSceneYardCore.MayCast(true, 1));
        Eq("2 yard", false, FarSceneYardCore.MayCast(true, 2));
        Eq("farscene says no", false, FarSceneYardCore.MayCast(false, 0));

        // residents only
        Eq("resident", true, FarSceneYardCore.Resident(true, false, false, true, false, false));
        Eq("stranger", false, FarSceneYardCore.Resident(false, false, false, true, false, false));
        Eq("has a Sim", false, FarSceneYardCore.Resident(true, true, false, true, false, false));
        Eq("household scope", false, FarSceneYardCore.Resident(true, false, true, true, false, false));
        Eq("age", false, FarSceneYardCore.Resident(true, false, false, false, false, false));
        Eq("role or service", false, FarSceneYardCore.Resident(true, false, false, true, true, false));
        Eq("taken by the floor, crowd or a busy record", false, FarSceneYardCore.Resident(true, false, false, true, false, true));

        // spot: outdoor and F2's rule
        Eq("spot", true, FarSceneYardCore.SpotOk(true, true, false, 300, int.MaxValue));
        Eq("indoor", false, FarSceneYardCore.SpotOk(true, false, false, 300, int.MaxValue));
        Eq("off the lot", false, FarSceneYardCore.SpotOk(false, true, false, 300, int.MaxValue));
        Eq("active home", false, FarSceneYardCore.SpotOk(true, true, true, 300, int.MaxValue));
        Eq("household Sim 2.99 m", false, FarSceneYardCore.SpotOk(true, true, false, 300, 299));
        Eq("object 7 m", false, FarSceneYardCore.SpotOk(true, true, false, 700, int.MaxValue));

        // hand-off to the clouding take
        Eq("quiet home: F2 keeps it", false, FarSceneYardCore.HandOff(true, true, false));
        Eq("home clouds", true, FarSceneYardCore.HandOff(true, false, false));
        Eq("unload take holds it", true, FarSceneYardCore.HandOff(true, true, true));
        Eq("shown Sim: never handed", false, FarSceneYardCore.HandOff(false, false, true));

        // a handed Sim
        Eq("gone", FarSceneYardCore.HGone, FarSceneYardCore.HandStep(true, false, true, 0, true));
        Eq("gone wins over back", FarSceneYardCore.HGone, FarSceneYardCore.HandStep(true, true, false, 0, false));
        Eq("back", FarSceneYardCore.HBack, FarSceneYardCore.HandStep(false, true, false, 0, true));
        Eq("ready but a take holds it", FarSceneYardCore.HWait, FarSceneYardCore.HandStep(false, true, true, 0, false));
        Eq("wait 29 s", FarSceneYardCore.HWait, FarSceneYardCore.HandStep(false, false, false, 29 * S, false));
        Eq("30 s off screen", FarSceneYardCore.HShow, FarSceneYardCore.HandStep(false, false, false, 30 * S, false));
        Eq("30 s on screen", FarSceneYardCore.HWait, FarSceneYardCore.HandStep(false, false, false, 30 * S, true));
        Eq("119 s on screen", FarSceneYardCore.HWait, FarSceneYardCore.HandStep(false, false, true, 119 * S, true));
        Eq("120 s on screen", FarSceneYardCore.HShow, FarSceneYardCore.HandStep(false, false, true, 120 * S, true));

        // F12 bullet 2: visitors back to their own lot
        Eq("visitor", true, FarSceneYardCore.VisitorBack(true, true, true, false));
        Eq("other lot", false, FarSceneYardCore.VisitorBack(true, false, true, false));
        Eq("placeholder record", false, FarSceneYardCore.VisitorBack(false, true, true, false));
        Eq("busy in the model", false, FarSceneYardCore.VisitorBack(true, true, false, false));
        Eq("taken", false, FarSceneYardCore.VisitorBack(true, true, true, true));

        // line: fixed names the tour reads
        FarSceneYardCore c = new FarSceneYardCore();
        c.K[FarSceneYardCore.Shown] = 2; c.K[FarSceneYardCore.ReTaken] = 1;
        string l = c.Line("sum", 1, 0);
        Eq("line start", true, l.StartsWith("farsceneyard: sum live=1 handed=0 triggers=0 "));
        Eq("line names", true, l.Contains(" shown=2 ") && l.Contains(" retaken=1 ") && l.Contains(" player=0 ") && l.Contains(" handseen=0 ") && l.EndsWith(" errors=0"));
        Eq("names", FarSceneYardCore.kK, FarSceneYardCore.kName.Length);
        c.Clear();
        Eq("clear", true, c.Line("x", 0, 0).Contains(" shown=0 "));

        Console.WriteLine(sFail == 0 ? "farsceneyard selftest: PASS" : "farsceneyard selftest: FAIL " + sFail);
        return sFail == 0 ? 0 : 1;
    }
}
