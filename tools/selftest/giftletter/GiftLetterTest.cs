using System;
using System.Collections.Generic;
using Ts3Fixes;

static class GiftLetterTest
{
    static int sBad;

    static void Is(bool ok, string what)
    {
        if (ok) return;
        sBad++;
        Console.WriteLine("FAIL " + what);
    }

    // Whose turn it is after the Sim at `leave` of n has left on his turn, with EA's pick.
    static int Next(int n, int leave, bool fix)
    {
        List<int> ready = new List<int>();
        for (int i = 0; i < n; i++) ready.Add(i);
        int current = leave, to = GiftLetterCore.TurnBefore(ready.IndexOf(leave), ready.Count);
        if (fix && to != GiftLetterCore.Leave) current = to == GiftLetterCore.Nobody ? -1 : ready[to];
        ready.Remove(leave);
        return ready[GiftLetterCore.EaNext(ready.IndexOf(current), ready.Count)];
    }

    static int Main()
    {
        for (int n = 2; n <= 6; n++)
            for (int leave = 0; leave < n; leave++)
            {
                Is(Next(n, leave, true) == (leave + 1) % n, "fix: " + leave + " of " + n);
                Is(Next(n, leave, false) == (leave == 0 ? 1 : 0), "EA: " + leave + " of " + n);
            }
        Is(GiftLetterCore.TurnBefore(0, 1) == GiftLetterCore.Leave, "the only one");
        Is(GiftLetterCore.TurnBefore(-1, 4) == GiftLetterCore.Leave, "not in the list");
        Is(GiftLetterCore.TurnBefore(0, 4) == GiftLetterCore.Nobody, "the first one");
        Is(GiftLetterCore.DeadReply(true, true, false, false), "dead writer");
        Is(!GiftLetterCore.DeadReply(false, true, false, false), "no reply");
        Is(!GiftLetterCore.DeadReply(true, false, false, false), "living writer");
        Is(!GiftLetterCore.DeadReply(true, true, true, false), "playable ghost");
        Is(!GiftLetterCore.DeadReply(true, true, false, true), "ghost with a home");
        Console.WriteLine(sBad == 0 ? "giftletter: ok" : "giftletter: " + sBad + " failed");
        return sBad == 0 ? 0 : 1;
    }
}
