using System;
using System.Collections.Generic;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // saveplanwait (docs/2992, default on): a save first lets the route plans finish that Sims are asleep for. Since routes are planned off
    // the sim thread, a Sim's task sleeps inside Route.Plan, where the game never slept. The game writes a sleeping task frame by frame, and
    // it gives up on the whole task at the first value it cannot write: the frames under a plan (a search for a parking spot, our own
    // helpers) hold such values, because the game never had to write them. The Sim then starts over after the load.
    // A Sim's task runs only on a tick of the game's clock, and EA's save pauses first. So the clock runs a few ticks behind the "Saving"
    // window; new plans run on the sim thread meanwhile (sSpwSaving), so no Sim falls asleep in the next one.
    public static partial class Fixes
    {
        static readonly Dictionary<ulong, bool> sSpwWaiting = new Dictionary<ulong, bool>();  // tasks asleep in AsyncWait (true) or StepAside (false)
        const int kSpwCapMs = 3000, kSpwQuietTicks = 2;
        static bool sSpwSaving;  // no plan may wait now (AsyncEligible, ForeignEligible, MayYield)
        static int sSpwSaves, sSpwPlans, sSpwCapped;

        // Tasks that still wait. A task that was reset or destroyed in its wait never took itself out.
        static int SpwOpen()
        {
            int n = 0;
            List<ulong> gone = null;
            foreach (KeyValuePair<ulong, bool> w in sSpwWaiting)
            {
                if ((!w.Value || sUfPlanDepth.Depth(w.Key) > 0) && Simulator.GetProxy(new ObjectGuid(w.Key)) != null) { n++; continue; }
                if (gone == null) gone = new List<ulong>();
                gone.Add(w.Key);
            }
            if (gone != null) foreach (ulong t in gone) sSpwWaiting.Remove(t);
            return n;
        }

        // Before the game writes its save (CbSaveFlush), in the save's own task, which runs on every pass, paused or not
        static void SavePlanWait()
        {
            if (!ShortcutOn("saveplanwait") || !Sims3.Gameplay.GameStates.IsLiveState || Sims3.Gameplay.GameStates.IsTravelling || !MayYield()) return;
            int open = SpwOpen();
            if (open == 0) return;
            bool paused = Sims3.Gameplay.Gameflow.CurrentGameSpeed == Gameflow.GameSpeed.Pause;
            int t0 = System.Environment.TickCount, quiet = 0;
            long first = Simulator.TicksElapsed(), last = first;
            sSpwSaving = true;
            try
            {
                // the clock only, not Gameflow: EA's lock, the player's speed and the speed buttons stay as they are
                if (paused) { GameUtils.SetGameTimeScale(1f); GameUtils.SetGameTimeSpeedLevel(1); }
                while (quiet < kSpwQuietTicks && unchecked(System.Environment.TickCount - t0) < kSpwCapMs)
                {
                    Simulator.Sleep(0);
                    long now = Simulator.TicksElapsed();
                    if (SpwOpen() > 0) quiet = 0; else if (now != last) quiet++;
                    last = now;
                }
            }
            finally
            {
                if (paused) { GameUtils.SetGameTimeScale(0f); GameUtils.SetGameTimeSpeedLevel(0); }
                sSpwSaving = false;
            }
            sSpwSaves++; sSpwPlans += open;
            if (quiet < kSpwQuietTicks) sSpwCapped++;
            DiagLine("saveplanwait: " + open + " plans open at the save, " + SpwOpen() + " left after " + (last - first) + " ticks, "
                + unchecked(System.Environment.TickCount - t0) + " ms; saves " + sSpwSaves + ", plans " + sSpwPlans + ", time limit reached " + sSpwCapped);
        }

        // SavePlanWaitCheck run: at a moment when Sims wait for a plan, pauses and locks the clock as the game's save does, asks EA's own
        // test save (TestTaskSave, counted by the savefail hooks) for each of them, runs the wait, and asks again. A Sim that went on to
        // something else the game cannot write (another mod's frame) is named and not counted: no wait can mend that.
        static string sSpwCheck = "not run";
        public static string SavePlanWaitCheck(string what)
        {
            if (what == "result") return sSpwCheck;
            sSpwCheck = "running";
            Simulator.AddObject(new LoopTask(delegate { sSpwCheck = SpwCheck(); }));
            return "started";
        }
        static int SpwUnsavable(List<ulong> tasks, ref string names)
        {
            int bad = 0;
            sSfQuiet = true;  // not a save: no savefail lines
            try
            {
                foreach (ulong t in tasks)
                {
                    int was = sSfOursAll + sSfGameAll + sSfUnkAll;
                    LoadSaveManager.TestTaskSave(new ObjectGuid(t));
                    if (sSfOursAll + sSfGameAll + sSfUnkAll == was) continue;
                    if (names != null && !sSpwWaiting.ContainsKey(t))
                    {
                        Sims3.Gameplay.Actors.Sim sim = Simulator.GetProxy(new ObjectGuid(t)).Target as Sims3.Gameplay.Actors.Sim;
                        names += " " + (sim != null && sim.CurrentInteraction != null ? sim.CurrentInteraction.GetType().Name : "?");
                    }
                    else bad++;
                }
            }
            finally { sSfQuiet = false; }
            return bad;
        }
        static string SpwCheck()
        {
            string sw = "saveplanwait (switch " + (ShortcutOn("saveplanwait") ? "on" : "off") + "): ";
            for (int i = 0; i < 2000; i++)
            {
                Simulator.Sleep(0);
                if (SpwOpen() < 2) continue;
                var clock = Sims3.UI.Responder.Instance.ClockSpeedModel;
                if (clock.GameSpeedLocked) return sw + "the speed is locked; verdict: NOT TESTED";
                Gameflow.GameSpeed speed = clock.CurrentGameSpeed;
                clock.LockGameSpeed(Gameflow.GameSpeed.Pause);
                try
                {
                    Simulator.Sleep(0);  // as OptionsModel.SaveGame does after its pause
                    SpwOpen();
                    List<ulong> tasks = new List<ulong>();
                    foreach (ulong t in sSpwWaiting.Keys)  // Sims only: the game never writes a traffic car's drive
                        if (Simulator.GetProxy(new ObjectGuid(t)).Target is Sims3.Gameplay.Actors.Sim) tasks.Add(t);
                    string other = null;
                    int before = SpwUnsavable(tasks, ref other);
                    if (before == 0) continue;
                    long tick = Simulator.TicksElapsed();
                    for (int k = 0; k < 100; k++) Simulator.Sleep(0);  // the save's other work: a paused clock must not have moved by itself
                    bool stood = Simulator.TicksElapsed() == tick && SpwOpen() > 0;
                    SavePlanWait();
                    SpwOpen();
                    other = "";
                    int after = SpwUnsavable(tasks, ref other);
                    tick = Simulator.TicksElapsed();
                    for (int k = 0; k < 20; k++) Simulator.Sleep(0);
                    bool still = Simulator.TicksElapsed() == tick;
                    return sw + tasks.Count + " Sims asleep in a plan at the save, " + before + " of them cannot be written; clock stood before " + stood
                        + " and after " + still + "; when the game writes: " + after + (other.Length > 0 ? " (not a plan:" + other + ")" : "")
                        + "; verdict: " + (!stood ? "NOT TESTED" : after > 0 || !still ? "BROKEN" : "FIXED");
                }
                finally { clock.UnlockGameSpeed(); clock.CurrentGameSpeed = speed; }
            }
            return sw + "no moment with two waiting plans that cannot be written; verdict: NOT TESTED";
        }
    }
}
