using System;
using Ts3Fixes;

// A model of one Sim walking home under GoHomeHook (VirtualHomeHook is the same shape) with an earlier leaked request L of the
// same walk style. The decisions are WalkHandCore's; the rest is EA's behaviour as docs/560 §2, docs/608 §2-4 and docs/950 §2 read
// it: the table count is saved with the Sim, a reset runs the interaction's Cleanup and leaves the Sim-level counts alone, an
// interaction's helper request is released by its Cleanup. Whether the helper is saved is not known: both answers are modelled.
static class WalkHandTest
{
    static int sFail, sChecks;
    static void Ok(bool c, string what) { sChecks++; if (!c) { sFail++; if (sFail < 40) Console.WriteLine("FAIL " + what); } }

    enum After { Session, LoadMod, LoadNoMod }
    enum End { Normal, Cancel, Reset, ResetLostRunning, Destroy }

    class Sim
    {
        public int Table;            // saved count of the style: Sim-level requests plus the helper's
        public int Helper;           // the interaction's helper holds it (0/1)
        public int Open = -2;        // our record of the count before EA's Run (-2 = none)
        public bool HandedHere;      // our memory: handed in this session, or found at a load
        public bool Frame = true;    // the hook frame is on the stack (its finally will run)
        public int FrameBefore = -1; // ghBefore, a local of the hook frame
        public bool Requested;       // EA's Run made its Sim-level request
        public bool Destroyed;
    }

    static int Main()
    {
        Tables();
        int scenarios = 0, gaps = 0, mappedCount = 0, handedCount = 0;
        foreach (int L in new[] { 0, 1 })
        foreach (bool sw in new[] { true, false })            // gohomewalk at the Run's start
        foreach (bool style in new[] { true, false })         // a walk style other than AutoSelect
        foreach (bool reqFirst in new[] { true, false })      // EA's request made before the save
        foreach (bool map in new[] { true, false })           // savestackmap at the save
        foreach (int saves in new[] { 1, 2 })
        foreach (After after in new[] { After.Session, After.LoadMod, After.LoadNoMod })
        foreach (bool helperSaved in new[] { true, false })
        foreach (End end in new[] { End.Normal, End.Cancel, End.Reset, End.ResetLostRunning, End.Destroy })
        foreach (bool rebuildFirst in new[] { true, false })  // the world-load note runs before the Sim's task resumes [guess: order not read]
        foreach (bool hh in new[] { false, true })            // household, selected or unknown scope: never handed
        {
            if (!rebuildFirst && (after != After.LoadMod || end == End.ResetLostRunning)) continue;  // the one corner not covered: see docs/1016 §15
            scenarios++;
            string what = "L=" + L + " sw=" + sw + " style=" + style + " reqFirst=" + reqFirst + " map=" + map + " saves=" + saves + " " + after + " helperSaved=" + helperSaved + " " + end + " rebuildFirst=" + rebuildFirst + " hh=" + hh;
            Sim s = new Sim { Table = L };
            // GoHomeHook.RunHook before EA's Run: ghBefore and our record (GhWalkCount)
            if (style && sw) { s.FrameBefore = s.Table; s.Open = s.Table; }
            if (style && reqFirst) { s.Table++; s.Requested = true; }
            bool mapped = false;
            for (int k = 0; k < saves; k++)
            {
                int walkBefore = s.Table;
                // the save start: WalkHandSave (savestackmap on only)
                if (map && s.Open > -2 && WalkHandCore.Hand(s.Open, s.Table, true, style, s.Helper > 0, true, hh))
                {
                    s.Helper = 1; s.Table++;          // run.RequestWalkStyle(style)
                    s.Table--;                        // sim.UnrequestWalkStyle(style)
                    s.HandedHere = true;
                    handedCount++;
                }
                Ok(s.Table == walkBefore, "the hand-over changes the walk: " + what);
                Ok(s.Helper <= 1, "handed twice: " + what);
                // the writer: a frame is left out only when nothing is left for its finally
                mapped = map && WalkHandCore.MapFree(style, s.Helper > 0);
                if (hh) Ok(!s.HandedHere && s.Helper == 0 && (!style || !mapped), "household Sim handed or its walk frame left out: " + what);
            }
            if (mapped) mappedCount++;
            bool mod = after != After.LoadNoMod;
            if (after != After.Session)
            {
                // a load: nothing of ours in memory; the saved table, the helper if it is saved, the stack as written
                s.Open = -2; s.HandedHere = false;
                if (!helperSaved) s.Helper = 0;
                s.Frame = !mapped;
                if (mod && s.Helper > 0 && rebuildFirst) s.HandedHere = true;  // WalkHandWorldLoad finds the hold on the running Run
                if (!mod && s.Frame)
                {
                    // without the mod a frame of ours drops the task: the Sim is reset, the queue's reset runs Cleanup
                    // (docs/1016 §2 [inferred], docs/950 §2); EA's Run never runs again
                    s.Frame = false;
                    Cleanup(s);
                    Check(s, L, Expected(L, sw, style, reqFirst, map, after, helperSaved, mapped, hh), what);
                    continue;
                }
                if (!mod) s.Frame = false;  // a mapped stack: EA's body, no hook frame
            }
            // the rest of EA's Run
            if (style && !s.Requested) { s.Table++; s.Requested = true; }
            if (end == End.Destroy) { s.Destroyed = true; continue; }  // the table goes with the Sim: nothing to release
            // the hook's finally (only where our frame is there and the mod is loaded)
            if (s.Frame && mod && s.FrameBefore >= 0)
            {
                bool held = end != End.ResetLostRunning && s.Helper > 0;  // a reset may clear the running interaction first
                bool leave = WalkHandCore.LeaveToCleanup(s.HandedHere, held);
                s.HandedHere = false; s.Open = -2;
                if (!leave && s.Table > s.FrameBefore) s.Table--;  // GhWalkRelease
            }
            Cleanup(s);  // EA: done, cancelled or reset, the interaction's Cleanup runs
            int want = Expected(L, sw, style, reqFirst, map, after, helperSaved, mapped, hh);
            if (want != L) gaps++;
            Check(s, L, want, what);
        }
        Ok(mappedCount > 0 && handedCount > 0, "the model maps and hands somewhere");
        Console.WriteLine("walkhand: " + (sFail == 0 ? "PASS" : "FAIL") + ", " + scenarios + " scenarios, " + sChecks + " checks, mapped " + mappedCount
            + ", left requested (vanilla leak or the open helper question) " + gaps);
        return sFail == 0 ? 0 : 1;
    }

    // Each rule over all its inputs, against the promise written out again: hand only EA's request of this Run, once, only when
    // the finally would have released it; map only with nothing left for the finally; the finally leaves a handed request alone.
    static void Tables()
    {
        foreach (int before in new[] { -1, 0, 1 })
        foreach (int count in new[] { -1, 0, 1, 2 })
        for (int m = 0; m < 32; m++)
        {
            bool running = (m & 1) != 0, style = (m & 2) != 0, held = (m & 4) != 0, on = (m & 8) != 0, hh = (m & 16) != 0;
            bool want = !hh && on && style && running && !held && before >= 0 && count > before;
            Ok(WalkHandCore.Hand(before, count, running, style, held, on, hh) == want,
                "Hand(" + before + "," + count + ",running=" + running + ",style=" + style + ",held=" + held + ",on=" + on + ",hh=" + hh + ")");
        }
        Ok(WalkHandCore.MapFree(false, false), "a Run with no walk style maps");
        Ok(WalkHandCore.MapFree(false, true), "no walk style, held: maps");
        Ok(!WalkHandCore.MapFree(true, false), "a request still on the Sim is held");
        Ok(WalkHandCore.MapFree(true, true), "a handed request maps");
        Ok(!WalkHandCore.LeaveToCleanup(false, false), "nothing handed: the finally releases");
        Ok(WalkHandCore.LeaveToCleanup(true, false), "handed in this session: Cleanup releases");
        Ok(WalkHandCore.LeaveToCleanup(false, true), "found on the interaction: Cleanup releases");
        Ok(WalkHandCore.LeaveToCleanup(true, true), "both: Cleanup releases");
    }

    static void Cleanup(Sim s)
    {
        if (s.Helper > 0) { s.Table -= s.Helper; s.Helper = 0; }
    }

    static void Check(Sim s, int L, int want, string what)
    {
        Ok(s.Table >= L, "released twice: table " + s.Table + " < " + L + ": " + what);
        Ok(s.Table == want, "table " + s.Table + ", wanted " + want + ": " + what);
    }

    // The oracle, written from the promise and not from the code: the fix releases EA's request once whenever our code is there to
    // see it; without the mod the result is EA's own (its leak), unless the save already holds the request on the interaction.
    static int Expected(int L, bool sw, bool style, bool reqFirst, bool map, After after, bool helperSaved, bool mapped, bool hh)
    {
        if (!style) return L;                                   // EA's Run asked for nothing
        bool handed = !hh && map && sw && reqFirst;             // a save with savestackmap after EA's request (never a household Sim)
        if (after == After.LoadNoMod)
        {
            if (!mapped && !reqFirst) return L;                 // the Sim is reset before EA's Run made its request
            return handed && helperSaved ? L : L + 1;           // EA's Cleanup, or EA's own leak (vanilla)
        }
        if (!sw) return L + 1;                                  // gohomewalk off: EA's leak, as today
        if (after == After.LoadMod && mapped && !helperSaved) return L + 1;  // open: the helper not saved, nothing left to release it
        return L;
    }
}
