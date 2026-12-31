using System;
using Ts3Fixes;
static class T
{
    static int bad;
    static void Eq(string row, object got, object want) { if (!Equals(got, want)) { bad++; Console.WriteLine("FAIL " + row + ": " + (got ?? "leave")); } }
    static int Main()
    {
        Eq("performer done", HeldSimsCore.Performer("HangAroundBeforeLeaving`1"), null);
        Eq("performer show", HeldSimsCore.Performer("ShowSituation"), "show running");
        Eq("performer other", HeldSimsCore.Performer("WaitToRoute`2"), "state WaitToRoute`2");
        Eq("performer none", HeldSimsCore.Performer(null), "state none");
        Eq("resort no fix", HeldSimsCore.Resort(false, false, "Working"), "hired person would be lost");
        Eq("resort own", HeldSimsCore.Resort(true, true, "Working"), "own resort");
        Eq("resort on shift", HeldSimsCore.Resort(true, false, "Working"), null);
        Eq("resort coming", HeldSimsCore.Resort(true, false, "RouteToLot`2"), null);
        Eq("resort leaving", HeldSimsCore.Resort(true, false, "LeaveLot`1"), "leaving by itself");
        Eq("resort unknown", HeldSimsCore.Resort(true, false, "X"), "state X");
        Eq("resort none", HeldSimsCore.Resort(true, false, null), "state none");
        Eq("reaper idle", HeldSimsCore.Reaper("Socializing", false), null);
        Eq("reaper vending", HeldSimsCore.Reaper("UseVendingMachine", false), null);
        Eq("reaper death", HeldSimsCore.Reaper("Socializing", true), "death on the lot");
        Eq("reaper works", HeldSimsCore.Reaper("Reaping", false), "state Reaping");
        Eq("reaper none", HeldSimsCore.Reaper(null, false), "state none");
        Eq("social wait", HeldSimsCore.Social(false, false, "WaitToRoute"), null);
        Eq("social route", HeldSimsCore.Social(false, false, "RouteToLot"), null);
        Eq("social abuse", HeldSimsCore.Social(true, false, "RouteToLot"), "child abuse");
        Eq("social active", HeldSimsCore.Social(false, true, "RouteToLot"), "active household's lot");
        Eq("social leave", HeldSimsCore.Social(false, false, "Leave"), "state Leave");
        Eq("social adopt", HeldSimsCore.Social(false, false, "AdoptPet"), "state AdoptPet");
        Eq("police alone", HeldSimsCore.Police(false, "x", false, "SurveyHouse"), null);
        Eq("police teen waits", HeldSimsCore.Police(true, "x", false, "RoundUpTeens"), "x");
        Eq("police teen stuck", HeldSimsCore.Police(true, null, false, "RoundUpTeens"), null);
        Eq("police burglar", HeldSimsCore.Police(true, null, true, "RoundUpTeens"), "burglar");
        Eq("police none", HeldSimsCore.Police(true, null, false, null), "state none");
        Eq("police leave", HeldSimsCore.Police(true, null, false, "Leave"), "leaving by itself");
        Eq("teen call none", HeldSimsCore.PoliceTeen(0, false, "SurveyHouse"), false);
        Eq("teen call caught", HeldSimsCore.PoliceTeen(1, false, "SurveyHouse"), true);
        Eq("teen call curfew", HeldSimsCore.PoliceTeen(0, true, "SurveyHouse"), true);
        foreach (string s in new string[] { "RoundUpTeens", "BringTeensHome", "LectureTeen" }) Eq("teen call " + s, HeldSimsCore.PoliceTeen(0, false, s), true);
        Eq("plan stuck", HeldSimsCore.PtPlan(false, false, false, 120, 120), null);
        Eq("plan early", HeldSimsCore.PtPlan(false, false, false, 119, 120), "EA's drive runs");
        Eq("plan household", HeldSimsCore.PtPlan(true, false, false, 500, 120), "household teen");
        Eq("plan seen", HeldSimsCore.PtPlan(false, true, false, 500, 120), "seen teen");
        Eq("plan car", HeldSimsCore.PtPlan(false, false, true, 500, 120), "teen in the car");
        Eq("held", HeldSimsCore.HeldBack(HeldSimsCore.kReaper, "police, Reaper"), true);
        Eq("held whole name", HeldSimsCore.HeldBack(HeldSimsCore.kReaper, "xreaper,reaperx"), false);
        Eq("held empty", HeldSimsCore.HeldBack(HeldSimsCore.kReaper, null), false);
        Eq("back", HeldSimsCore.CameBack(0), true);
        Eq("back day", HeldSimsCore.CameBack(1440), false);
        Eq("back clock", HeldSimsCore.CameBack(-1), false);
        Console.WriteLine(bad == 0 ? "ok" : bad + " failed");
        return bad == 0 ? 0 : 1;
    }
}
