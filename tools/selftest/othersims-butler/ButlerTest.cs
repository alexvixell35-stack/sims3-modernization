using System;
using Ts3Fixes;
static class T
{
    static int bad;
    static void Eq(string row, object got, object want) { if (!Equals(got, want)) { bad++; Console.WriteLine("FAIL " + row + ": " + (got ?? "null")); } }
    static int Main()
    {
        Eq("may leave", ButlerCore.LeaveHold(false, false, false, false, true, true), null);
        Eq("household", ButlerCore.LeaveHold(true, false, false, false, true, true), "household");
        Eq("family home", ButlerCore.LeaveHold(false, true, false, false, true, true), "family on the lot");
        Eq("seen", ButlerCore.LeaveHold(false, false, true, false, true, true), "seen");
        Eq("slot", ButlerCore.LeaveHold(false, false, false, true, true, true), "slot");
        Eq("on his way", ButlerCore.LeaveHold(false, false, false, false, false, true), "not arrived yet");
        Eq("no row", ButlerCore.LeaveHold(false, false, false, false, true, false), "row not written");

        Eq("request added", ButlerCore.AddRequest(false, false), true);
        Eq("Overwatch: still open", ButlerCore.AddRequest(true, false), false);
        Eq("still assigned", ButlerCore.AddRequest(false, true), false);

        Eq("other lot", ButlerCore.AssignAllowed(false, true, false), true);
        Eq("clouded, not ours", ButlerCore.AssignAllowed(false, false, false), true);
        Eq("lot out", ButlerCore.AssignAllowed(true, false, false), false);
        Eq("lot back", ButlerCore.AssignAllowed(true, true, false), true);
        Eq("leaving", ButlerCore.AssignAllowed(true, true, true), false);

        Eq("no row at all", ButlerCore.Return(false, false, true, false, false, false), ButlerCore.kNone);
        Eq("moved out", ButlerCore.Return(true, false, false, false, false, true), ButlerCore.kDrop);
        Eq("still out", ButlerCore.Return(true, true, false, false, false, true), ButlerCore.kWait);
        Eq("EA's pass", ButlerCore.Return(true, true, true, false, false, true), ButlerCore.kPass);
        Eq("request lost", ButlerCore.Return(true, true, true, false, false, false), ButlerCore.kRepair);
        Eq("driving in", ButlerCore.Return(true, true, true, true, false, false), ButlerCore.kWait);
        Eq("arrived", ButlerCore.Return(true, true, true, true, true, false), ButlerCore.kPair);

        // paid on day 10, leaves on day 14, back on day 30: 4 days owed, then 3 more worked = 7
        int owed = ButlerCore.OwedDays(14, 10), date = ButlerCore.PaidDate(30, owed);
        Eq("owed", owed, 4);
        Eq("days at the next pay", 33 - date, 7);
        Eq("clock behind the date", ButlerCore.OwedDays(5, 10), 0);
        Eq("bad row", ButlerCore.PaidDate(30, -5), 30);
        Eq("after a return", ButlerCore.NewPaidDate(30, 30, 4), 26);
        Eq("he never left", ButlerCore.NewPaidDate(10, 14, 4), 10);
        Eq("EA's date older", ButlerCore.NewPaidDate(10, 30, 4), 10);

        ulong[] v;
        Eq("stored", Fixes.TestWrite(), true);
        Eq("read back", Fixes.TestRead(out v), RowState.Ok);
        Eq("values", v[0] + "," + v[1] + "," + v[2] + "," + v[3], "2,3,4,5");
        Fixes.Ready = false; Eq("not ready", Fixes.TestWrite(), false); Fixes.Ready = true;
        Fixes.Known = false; Eq("keys unknown", Fixes.TestWrite(), false); Fixes.Known = true;
        Fixes.Full = true; Eq("not stored", Fixes.TestWrite(), false); Fixes.Full = false;
        Fixes.Get = RowState.Damaged; Eq("no read back", Fixes.TestWrite(), false); Fixes.Get = RowState.Ok;
        Fixes.Short = true; Eq("short row", Fixes.TestRead(out v), RowState.Damaged); Eq("short row write", Fixes.TestWrite(), false); Fixes.Short = false;
        if (bad == 0) Console.WriteLine("ok");
        return bad == 0 ? 0 : 1;
    }
}
