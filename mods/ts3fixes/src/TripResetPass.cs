using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // trippassreset (kTripPassReset, default ON, our own bug, docs/12520). When the game resets a Sim whose task sleeps, it wakes the task
    // with a ResetException and clears the task's "may wait" flag (0xD7F03D-0xD7F059 [verified, disassembly]): the order is meant to
    // unwind. Four of our helpers run a route search, which waits for the route worker, inside catch (Exception): petlonghome
    // (GoHome / GoToLot / visits of NPC pets), rhoutside, visitwalkfinish and the event crowd route. They ate the reset, EA's order went on
    // in a task that may not wait, and EA's next wait threw NotSupportedException "Attempting to yield in a non-yielding context!"
    // (a player's log: GameObject.FadeOut in GetInBoatRouteAction, only small pets on their way home). Now the reset goes on to the game.
    // A fifth place waits for an animation, not a route: the end of a doorbell prank with nobody home, prankditchempty (Batch582Logic.cs).
    // Counters: [120428] resets swallowed (switch off), [120429] resets passed on.
    public static partial class Fixes
    {
        static bool TrpPass()
        {
            bool on = ShortcutOn("trippassreset");
            PatchCounters()[on ? 120429 : 120428]++;
            return on;
        }

        // ---- check (forced repro petwatertaxi-force) ----
        // SIMULATED: a task of our own calls petlonghome's step for a real NPC pet and sleeps where its route search would wait; a second
        // task ends that sleep with the game's own abort of a task; then EA's own FadeOut(true) runs, the wait at the taxi. Nobody walks.
        static ObjectGuid sTrpTask;
        static bool sTrpWaiting, sTrpGo;
        static string sTrpLine = "petwatertaxi: setup: no start ran";

        // True: the check's task, waited; nothing else of petlonghome runs for it.
        static bool TrpTestWait()
        {
            if (Simulator.CurrentTask != sTrpTask) return false;
            sTrpWaiting = true;
            for (int i = 0; i < 600 && !sTrpGo; i++) Simulator.Sleep(0);
            return true;
        }

        static Sim TrpPet()
        {
            Sim any = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                SimDescription d = s == null || s.HasBeenDestroyed ? null : s.SimDescription;
                if (d == null || !d.IsPet || d.IsUnicorn || d.Household == null || d.Household.IsPetHousehold || d.LotHome == null || IsPlayerSim(s)) continue;
                if (d.Child && !d.IsHorse) return s;  // a kitten or a puppy, as in the log
                if (any == null) any = s;
            }
            return any;
        }

        public static object TripResetCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string r = "trippassreset result (switch " + (ShortcutOn("trippassreset") ? "on" : "off") + "): would 120428=" + c[120428] + ", fixed 120429=" + c[120429];
                DiagLine(r);
                return r;
            }
            if (what == "read") return sTrpLine;
            if (what != "reset" && what != "control") return "petwatertaxi: reset, control, read or result";
            if (!ShortcutOn("petlonghome")) return sTrpLine = "petwatertaxi: setup: petlonghome is off";
            if (GameUtils.IsPaused()) return sTrpLine = "petwatertaxi: setup: the game is paused, EA's fade does not wait then";
            Sim pet = TrpPet();
            if (pet == null) return sTrpLine = "petwatertaxi: setup: no NPC pet with a home in this town";
            bool reset = what == "reset";
            string head = "petwatertaxi " + what + " (switch " + (ShortcutOn("trippassreset") ? "on" : "off") + "), simulated, " + (pet.SimDescription.Child ? "young" : "grown")
                + " " + pet.SimDescription.Species + ": ";
            sTrpWaiting = sTrpGo = false;
            sTrpLine = "petwatertaxi: setup: the task did not finish";
            int swallowed = c[120428];
            ObjectGuid task = Simulator.AddObject(new LoopTask(delegate
            {
                string step = "the trip step", threw = "nothing";
                try
                {
                    PlhBefore(pet, pet.LotHome, null, "gohome");
                    step = "EA's fade";
                    pet.FadeOut(true, 0.5f, null);
                }
                catch (Exception e) { threw = e.GetType().Name; }
                sTrpTask = ObjectGuid.InvalidObjectGuid;
                try { pet.FadeIn(false, 0f); } catch (Exception) { }
                bool eaten = PatchCounters()[120428] > swallowed;
                string v = !sTrpWaiting ? "setup: the trip step was left before its wait"
                    : !reset ? (threw == "nothing" ? "verdict: CONTROL OK" : "verdict: UNEXPECTED")
                    : threw == "NotSupportedException" && step == "EA's fade" && eaten ? "verdict: BROKEN"
                    : threw == "ResetException" && step == "the trip step" ? "verdict: FIXED"
                    : threw == "nothing" ? "setup: the abort did not reach the task" : "verdict: UNEXPECTED";
                sTrpLine = head + threw + " thrown, last step " + step + "; " + v;
                DiagLine(sTrpLine);
            }));
            sTrpTask = task;
            Simulator.AddObject(new LoopTask(delegate
            {
                for (int i = 0; i < 300 && !sTrpWaiting; i++) Simulator.Sleep(0);
                Simulator.Sleep(0);
                if (reset && sTrpWaiting) Simulator.DestroyObject(task);  // a sleeping task is ended with a ResetException
                else sTrpGo = true;
            }));
            return head + "started";
        }
    }
}
