using System;
using Ts3Fixes;
using C = Ts3Fixes.OtherSimsRoleHoursCore;
static class T
{
    static int bad;
    static void Eq(string n, object got, object want) { if (!Equals(got, want)) { bad++; Console.WriteLine("FAIL " + n + ": " + (got ?? "null") + ", want " + (want ?? "null")); } }
    // f flips one argument of the row that leaves
    static string R(int f, double here, double since)
    {
        return C.Role(f != 0, f == 1, f == 2, f == 3, f != 4, f == 5, f != 6, f != 9, f != 7, f == 8, here, since, f == 10, f == 11);
    }
    static bool K(int f) { return C.Keep(f != 0, f != 1, f != 2, f == 3, f == 4, f == 5, f == 6); }
    static int Main()
    {
        string[] why = { "no safe start", "special merchant", "animal", "leaves with the trip", "role not active", "role starting", "not good", "giver not in world", null, null, "items", "busy" };
        for (int f = 0; f < why.Length; f++) Eq("role " + f, R(f, 90, -1), why[f]);
        Eq("role leaves", R(-1, 90, -1), null);
        Eq("transit 89", R(-1, 89, -1), "role transit");
        Eq("no post, no transit", R(9, 0, -1), null);
        Eq("no post, giver flags unused", C.Role(true, false, false, false, true, false, true, false, false, true, 0, -1, false, false), null);
        Eq("own post, no transit", R(8, 0, -1), null);
        Eq("post out", C.PostWaits(true, false), true); Eq("post back", C.PostWaits(false, false), false); Eq("post out, save", C.PostWaits(true, true), false);
        Eq("rest 0", R(-1, 90, 0), "role rest"); Eq("rest 239", R(-1, 90, 239), "role rest"); Eq("rest 240", R(-1, 90, 240), null);
        Eq("tourist", C.Tourist(false, false, false), null); Eq("tourist home", C.Tourist(true, false, false), "has a home here");
        Eq("tourist items", C.Tourist(false, true, false), "items"); Eq("tourist busy", C.Tourist(false, false, true), "busy");
        Eq("keep", K(-1), true); for (int f = 0; f < 7; f++) Eq("keep " + f, K(f), false);
        Eq("due post", C.RestartDue(true, true, true, true, 0), true); Eq("due no note", C.RestartDue(true, true, true, false, -1), true);
        Eq("due 239", C.RestartDue(true, true, true, false, 239), false); Eq("due 240", C.RestartDue(true, true, true, false, 240), true);
        Eq("due hours", C.RestartDue(false, true, true, true, -1), false); Eq("due good", C.RestartDue(true, false, true, true, -1), false); Eq("due giver", C.RestartDue(true, true, false, true, -1), false);
        Eq("save ask", C.SaveStart(false, false), C.kSaveAsk); Eq("save pending", C.SaveStart(true, true), C.kSavePending); Eq("save rearm", C.SaveStart(true, false), C.kSaveRearm);
        Eq("end wait", C.AfterEnd(true, true, false, true, false), C.kWait); Eq("end fade", C.AfterEnd(false, true, false, true, false), C.kFade);
        Eq("end good", C.AfterEnd(false, false, false, true, false), C.kBack); Eq("end household", C.AfterEnd(false, true, true, true, false), C.kBack);
        Eq("end seen", C.AfterEnd(false, true, false, false, false), C.kBack); Eq("end slot", C.AfterEnd(false, true, false, true, true), C.kBack);
        Eq("name tourist", C.Name(true, true, true), "tourist"); Eq("name travel", C.Name(false, true, true), "roletravel");
        Eq("name bartender", C.Name(false, false, true), "bartender"); Eq("name hours", C.Name(false, false, false), "rolehours");
        Eq("open", C.Open(false, "Bartender", "genie,tourist"), true); Eq("held hours", C.Open(false, "Bartender", "genie, staff.rolehours"), false);
        Eq("held kind", C.Open(false, "Bartender", "staff.bartender"), false); Eq("other kind", C.Open(false, "Bouncer", "staff.bartender"), true);
        Eq("tourist held", C.Open(true, "Tourist", "tourist"), false); Eq("tourist open", C.Open(true, "Tourist", "staff.rolehours"), true);
        Eq("all staff", C.Open(false, "Bartender", "staff"), false);
        return bad;
    }
}
