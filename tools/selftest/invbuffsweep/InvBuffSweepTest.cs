using System;
using Ts3Fixes;

// Offline self-check of InvBuffSweepCore: the sweep must make exactly the call EA's own remove handler makes when the
// item is gone, and nothing while the item (or another source) is there, or outside its scope.
static class InvBuffSweepTest
{
    static int sFails, sChecks;
    static void Check(bool ok, string what) { sChecks++; if (!ok) { sFails++; Console.WriteLine("FAIL " + what); } }
    const int L = InvBuffSweepCore.kModeLatch, U = InvBuffSweepCore.kModeUnpause, R = InvBuffSweepCore.kModeRemove,
              SU = InvBuffSweepCore.kModeSrcUnpause, SR = InvBuffSweepCore.kModeSrcRemove, H = InvBuffSweepCore.kModeHeldRemove;
    const int N = InvBuffSweepCore.kNone, UP = InvBuffSweepCore.kUnpause, DR = InvBuffSweepCore.kDrop, K = InvBuffSweepCore.kKeep;

    // Model of a Tiberium-held buff over sim hours: added paused at hour 0, item leaves at hour 2 with or without EA's
    // remove event; the sweep runs hourly. Returns the hour the buff ends (timeout 2 h once unpaused), or -1 (never in 200 h).
    static int Tiberium(bool eventFires, bool sweep, bool itemStays)
    {
        bool live = true, paused = true; int left = 2;
        for (int h = 0; h < 200; h++)
        {
            bool present = h < 2 || itemStays;
            if (h == 2 && !itemStays && eventFires) paused = false;  // EA's handler: UnpauseBuff
            if (sweep)
            {
                int d = InvBuffSweepCore.Decide(L, live, true, paused, false, present, false);
                if (d == UP) paused = false;
                if (d == DR) live = false;
            }
            if (live && !paused && --left < 0) return h;
            if (!live) return h;
        }
        return -1;
    }

    // Seeing Aces model: added running at hour 0 (no timeout in this model), the coin leaves at hour 3 without EA's event.
    static int SeeingAces(bool coinStays, bool sweep)
    {
        bool live = true;
        for (int h = 0; h < 200; h++)
        {
            bool present = h < 3 || coinStays;
            if (sweep && InvBuffSweepCore.Decide(H, live, live, false, false, present, false) == DR) live = false;
            if (!live) return h;
        }
        return -1;
    }

    static int Main()
    {
        Check(Tiberium(true, false, false) >= 0, "EA: the event releases the buff");
        Check(Tiberium(false, false, false) == -1, "EA: a missed event keeps it for good");
        Check(Tiberium(false, true, false) > 0 && Tiberium(false, true, false) < 8, "sweep: a missed event is released within hours");
        Check(Tiberium(false, true, true) == -1, "sweep: never while the item is there");
        Check(Tiberium(true, true, false) == Tiberium(true, false, false), "sweep: no change when EA's event ran");

        Check(InvBuffSweepCore.Decide(L, true, true, true, false, false, false) == UP, "latch live paused, no item: UnpauseBuff");
        Check(InvBuffSweepCore.Decide(L, false, false, false, true, false, false) == DR, "latch pending, no item: RemoveElement drops the add");
        Check(InvBuffSweepCore.Decide(L, true, true, true, false, true, false) == K, "latch live paused, item there: keep");
        Check(InvBuffSweepCore.Decide(L, false, false, false, true, true, false) == K, "latch pending, item there: keep");
        Check(InvBuffSweepCore.Decide(L, true, true, false, false, false, false) == N, "latch live running: nothing");
        Check(InvBuffSweepCore.Decide(L, true, false, true, false, false, false) == N, "latch other origin: nothing");
        Check(InvBuffSweepCore.Decide(L, true, false, true, true, false, false) == N, "latch other origin live with a pending add: nothing");
        Check(InvBuffSweepCore.Decide(L, false, false, false, false, false, false) == N, "latch no buff: nothing");
        Check(InvBuffSweepCore.Decide(U, true, true, true, false, false, false) == UP, "unpause row live paused: UnpauseBuff");
        Check(InvBuffSweepCore.Decide(U, false, false, false, true, false, false) == N, "unpause row pending: left (EA leaves it)");
        Check(InvBuffSweepCore.Decide(R, true, true, true, false, false, false) == DR, "remove row live paused: RemoveElement");
        Check(InvBuffSweepCore.Decide(R, false, false, false, true, false, false) == DR, "remove row pending: RemoveElement");
        Check(InvBuffSweepCore.Decide(R, true, true, true, false, false, true) == K, "remove row: a near sunflower keeps it");
        Check(InvBuffSweepCore.Decide(R, true, true, true, false, true, false) == K, "remove row: item there keeps it");
        Check(InvBuffSweepCore.Decide(SU, true, true, true, false, false, false) == N, "per-source mode not decided whole");

        // Seeing Aces (store LuckyCoin): EA adds it RUNNING on the add event; its remove event takes it off when no coin is left.
        Check(InvBuffSweepCore.Decide(H, true, true, false, false, false, false) == DR, "held-running row live, no coin: RemoveElement");
        Check(InvBuffSweepCore.Decide(H, true, true, true, false, false, false) == DR, "held-running row live paused, no coin: RemoveElement");
        Check(InvBuffSweepCore.Decide(H, false, false, false, true, false, false) == DR, "held-running row pending, no coin: RemoveElement");
        Check(InvBuffSweepCore.Decide(H, true, true, false, false, true, false) == K, "held-running row, coin there: keep");
        Check(InvBuffSweepCore.Decide(H, false, false, false, true, true, false) == K, "held-running row pending, coin there: keep");
        Check(InvBuffSweepCore.Decide(H, true, false, false, false, false, false) == N, "held-running row other origin: nothing");
        Check(InvBuffSweepCore.Decide(H, false, false, false, false, false, false) == N, "held-running row no buff: nothing");
        Check(InvBuffSweepCore.HoldsLive(H, false) && !InvBuffSweepCore.HoldsLive(L, false) && !InvBuffSweepCore.HoldsLive(R, false)
            && InvBuffSweepCore.HoldsLive(R, true), "HoldsLive: running buffs only for the held-running row");
        Check(InvBuffSweepCore.DecideSource(H, true, true, false, false) == N, "held-running mode not decided per source");
        Check(SeeingAces(false, false) == -1 && SeeingAces(false, true) >= 3 && SeeingAces(false, true) < 6 && SeeingAces(true, true) == -1,
            "model: a missed coin remove keeps Seeing Aces for good; the sweep ends it within hours, never while a coin stays");

        Check(InvBuffSweepCore.DecideSource(SU, true, true, false, false) == UP, "source gone: UnpauseBuff(id)");
        Check(InvBuffSweepCore.DecideSource(SR, true, true, false, false) == DR, "CozyFire source gone: RemoveElement(id)");
        Check(InvBuffSweepCore.DecideSource(SU, true, true, true, false) == K, "source object there: keep");
        Check(InvBuffSweepCore.DecideSource(SU, true, true, false, true) == K, "an item under another id: keep");
        Check(InvBuffSweepCore.DecideSource(SU, false, true, false, false) == N, "not an inventory source (broadcaster): nothing");
        Check(InvBuffSweepCore.DecideSource(SU, true, false, false, false) == N, "other origin: nothing");
        Check(InvBuffSweepCore.DecideSource(L, true, true, false, false) == N, "whole-buff mode not decided per source");

        Check(InvBuffSweepCore.Scope(false, true, false) == InvBuffSweepCore.kScopeGo, "NPC with the base");
        Check(InvBuffSweepCore.Scope(true, true, false) == InvBuffSweepCore.kScopeNone, "household without hh");
        Check(InvBuffSweepCore.Scope(true, true, true) == InvBuffSweepCore.kScopeGo, "household with hh");
        Check(InvBuffSweepCore.Scope(true, false, true) == InvBuffSweepCore.kScopeNone, "hh alone does nothing");
        Check(InvBuffSweepCore.Scope(false, false, true) == InvBuffSweepCore.kScopeNone, "hh alone does nothing for an NPC");
        Console.WriteLine(sFails == 0 ? "invbuffsweep selftest ok (" + sChecks + " checks)" : "invbuffsweep selftest FAILED: " + sFails);
        return sFails == 0 ? 0 : 1;
    }
}
