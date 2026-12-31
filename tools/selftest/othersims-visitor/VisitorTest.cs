using System;
using Ts3Fixes;

static class VisitorTest
{
    static int bad;
    static void Is(string what, object got, object want) { if (!Equals(got, want)) { bad++; Console.WriteLine("FAIL " + what + ": got " + (got ?? "null") + ", want " + (want ?? "null")); } }
    static string Ask(bool hh, bool seen, bool slot, bool filter, bool removes, double since) { return OtherSimsVisitorCore.ExitHold(hh, seen, slot, filter, removes, false, since); }

    static int Main()
    {
        for (int i = 0; i < 16; i++)
        {
            bool loaded = (i & 1) != 0, far = (i & 2) != 0, unseen = (i & 4) != 0, cloudable = (i & 8) != 0;
            Is("lot " + i, OtherSimsVisitorCore.LotAllowed(loaded, far, unseen, cloudable), i == 1 || i == 3 || i == 5 || i == 7 || i == 9 || i == 11 || i == 13);
        }
        Is("free", Ask(false, false, false, true, true, -1), null);
        Is("household first", Ask(true, true, true, false, false, 0), "household");
        Is("seen", Ask(false, true, false, true, true, -1), "seen");
        Is("slot", Ask(false, false, true, true, true, -1), "slot");
        Is("no filter", Ask(false, false, false, false, true, -1), "lot filter not applied");
        Is("body stays", Ask(false, false, false, true, false, -1), "EA's exit keeps the body");
        Is("asked", OtherSimsVisitorCore.ExitHold(false, false, false, true, true, true, 0), "exit started, still here");
        Is("draw", OtherSimsVisitorCore.DrawAgain(true, 0), true);
        Is("draw 7", OtherSimsVisitorCore.DrawAgain(true, 7), true);
        Is("draw 8", OtherSimsVisitorCore.DrawAgain(true, 8), false);
        Is("no lot", OtherSimsVisitorCore.DrawAgain(false, 0), false);
        Is("just now", Ask(false, false, false, true, true, 0), "one exit an hour");
        Is("59.9", Ask(false, false, false, true, true, 59.9), "one exit an hour");
        Is("60", Ask(false, false, false, true, true, 60), null);
        return bad == 0 ? 0 : 1;
    }
}
