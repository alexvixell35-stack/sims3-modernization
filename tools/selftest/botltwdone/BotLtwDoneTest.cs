using System;
using Ts3Fixes;

// Offline self-check of BotLtwDoneCore (docs/2146).
static class BotLtwDoneTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        // Decide(on, hhOn, player, firstLtw, refused)
        // EA's body works: not a first lifetime wish, or the moodlet is not refused.
        Check(BotLtwDoneCore.Decide(true, true, true, false, true) == BotLtwDoneCore.kNone, "regular wish: EA");
        Check(BotLtwDoneCore.Decide(true, true, true, true, false) == BotLtwDoneCore.kNone, "human first LTW: EA (very fulfilled kept)");
        Check(BotLtwDoneCore.Decide(false, false, true, false, false) == BotLtwDoneCore.kNone, "off, nothing: EA");
        // The bug: first lifetime wish, moodlet refused.
        Check(BotLtwDoneCore.Decide(false, false, true, true, true) == BotLtwDoneCore.kWould, "off: would");
        Check(BotLtwDoneCore.Decide(false, false, false, true, true) == BotLtwDoneCore.kWould, "off, NPC: would");
        Check(BotLtwDoneCore.Decide(true, false, true, true, true) == BotLtwDoneCore.kExempt, "household bot, hh off: exempt");
        Check(BotLtwDoneCore.Decide(true, true, true, true, true) == BotLtwDoneCore.kGo, "household bot, hh on: go");
        Check(BotLtwDoneCore.Decide(false, true, true, true, true) == BotLtwDoneCore.kGo, "household bot, only hh on: go");
        Check(BotLtwDoneCore.Decide(true, false, false, true, true) == BotLtwDoneCore.kGo, "NPC bot, on: go");
        Check(BotLtwDoneCore.Decide(false, true, false, true, true) == BotLtwDoneCore.kWould, "NPC bot, only hh on: would");

        Console.WriteLine(sFails == 0 ? "botltwdone selftest: ok" : "botltwdone selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
