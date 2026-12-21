using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.InteractionsShared;
using Sims3.Gameplay.Objects.Counters;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // cleanpetwait (kCleanPetWait, default off; docs/958 §7). [verified, decompiled] Counter.Clean.Run, with a pet on the
    // counter, runs ShooOff on the pet, then `while (pet.InteractionQueue.HasInteractionOfType(JumpOffObject.Singleton))
    // Simulator.Sleep(5u);` with no cancel test and no cap. A JumpOffObject that stays queued without running (behind a
    // pet interaction that does not yield, or a jump-off that never starts) keeps the cleaning Sim standing there for good:
    // a player cancel does not end it (the loop never reads an exit reason). In EA's normal flow the jump-off runs in seconds.
    // Fix: the same steps (ShooOff, LoopIdle, the wait) run here before EA's body, and the wait ends on a cancel of the
    // cleaning Sim (ExitReason.CancelExternal, as Hospital.CreateBabyWith reads it) or after kCleanPetWaitMinutes sim
    // minutes (a hard ceiling, far above a normal jump-off; household Sims included, since it only trips in a stuck state).
    // A wait that ends with the jump-off done goes on to EA's body, which then finds no pet and runs unchanged; a wait cut
    // by the cancel or the cap ends the clean (false), as EA's own `Target.InUse` test after the route would. A pet still
    // on the counter after its jump-off left the queue ends the clean the same way instead of a second shoo and wait.
    // No pet on the counter: EA's body only. Rule: LoopExitCore.PetWait (self-check tools/selftest/loophunt).
    // Saved stacks: the hook yields, so it keeps a stub (RunOrig) and a swap-stack-audit row.
    // Counters: [5785] pet waits run by the fix, [5786] waits ended by the cap, [5787] waits ended by a cancel, [5788] pet
    // still on the counter after its jump-off (clean ended), [5789] errors. Check: CleanPetWaitCheck force|run|result.
    public static partial class Fixes
    {
        static bool sCpwReady;

        static void ApplyCleanPetWait()
        {
            Patch(typeof(Counter.Clean), "Run", Type.EmptyTypes, typeof(CpwHook), "RunHook", "RunOrig");
            sCpwReady = EpLive(typeof(CpwHook), 1).Length == 0;
        }

        public delegate bool CpwPred();

        static long CpwCapTicks(float minutes) { return SimClock.ConvertToTicks(Math.Max(0.1f, minutes), TimeUnit.Minutes); }

        // the wait, with the two exits; jumpQueued = EA's loop condition
        static int CpwWait(Sim actor, CpwPred jumpQueued, long capTicks)
        {
            long start = SimClock.CurrentTicks;
            int v;
            bool would = false;
            while ((v = LoopExitCore.PetWait(jumpQueued(), actor != null && actor.HasExitReason(ExitReason.CancelExternal), Math.Max(0L, SimClock.CurrentTicks - start), capTicks)) == LoopExitCore.kWait
                || (v == LoopExitCore.kCap && CapWouldOff("cleanpetwait", 25960, ref would)))
                Simulator.Sleep(5u);
            return v;
        }

        // EA's pet section; returns kDone when EA's body should run next, else the clean ends
        static int CpwBefore(Counter.Clean ci)
        {
            Counter t = ci != null ? ci.Target : null;
            Sim actor = ci != null ? ci.Actor : null;
            if (t == null || actor == null || !t.InUse || t.PetSurfaceComponent == null || !t.PetSurfaceComponent.BeingUsed) return LoopExitCore.kDone;
            Sim pet = null;
            foreach (Sim s in t.ActorsUsingMe) if (s != null && s.IsPet) { pet = s; break; }
            if (pet == null) return LoopExitCore.kDone;
            int[] c = PatchCounters();
            c[5785]++;
            ShooOff.Singleton.CreateInstance(pet, actor, ci.GetPriority(), ci.Autonomous, ci.CancellableByPlayer).RunInteraction();
            actor.LoopIdle();
            Sim p = pet;
            int v = CpwWait(actor, delegate { return p.InteractionQueue != null && p.InteractionQueue.HasInteractionOfType(JumpOffObject.Singleton); }, CpwCapTicks(Instantiator.kCleanPetWaitMinutes));
            if (v == LoopExitCore.kCap) c[5786]++;
            else if (v == LoopExitCore.kCancel) c[5787]++;
            else if (t.PetSurfaceComponent != null && t.PetSurfaceComponent.BeingUsed) { c[5788]++; return LoopExitCore.kCap; }
            return v;
        }

        public class CpwHook
        {
            public bool RunHook()
            {
                if (!ShortcutOn("cleanpetwait")) return RunOrig();
                int v = LoopExitCore.kDone;
                try { v = CpwBefore((object)this as Counter.Clean); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[5789]++; }
                if (v != LoopExitCore.kDone) return false;
                return RunOrig();
            }
            public bool RunOrig() { return false; } // receives Counter+Clean.Run's original body
        }

        // ---- forced repro (test only; never runs unless the harness calls it)
        // force: a task runs the wait on a jump-off that never leaves the queue (the stuck state), for the first Sim of the
        //   active household as the cleaner: switch on through CpwWait with a 5 sim-minute cap (or the tunable if lower),
        //   switch off through EA's loop shape `while (queued) Simulator.Sleep(5u);`.
        // run: BROKEN when the task is still waiting (EA: forever), FIXED when it ended by the cap.
        static volatile bool sCpwTaskDone, sCpwTaskStop;
        static int sCpwTaskVerdict = -1;

        public static object CleanPetWaitCheck(string what)
        {
            string missing = sCpwReady ? "" : "Counter.Clean.Run hook";
            string counters = B582Counters("cleanpetwait", 5785, new[] { "pet waits run by the fix", "waits ended by the cap", "waits ended by a cancel", "pet still on after jump-off", "errors" }, missing);
            bool on = ShortcutOn("cleanpetwait");
            if (what == "result")
            {
                int[] c = PatchCounters();
                string res = "cleanpetwait result (switch " + (on ? "on" : "off") + "): would 25960=" + c[25960] + ", fixed 5786=" + c[5786] + ", errors 5789=" + c[5789];
                DiagLine(res);
                return res + " | " + counters;
            }
            if (what == "force")
            {
                Sim actor = Sims3.Gameplay.CAS.Household.ActiveHousehold != null && Sims3.Gameplay.CAS.Household.ActiveHousehold.Sims.Count > 0 ? Sims3.Gameplay.CAS.Household.ActiveHousehold.Sims[0] : null;
                sCpwTaskDone = false; sCpwTaskStop = false; sCpwTaskVerdict = -1;
                long cap = Math.Min(CpwCapTicks(5f), CpwCapTicks(Instantiator.kCleanPetWaitMinutes));
                Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
                {
                    sCpwTaskVerdict = CpwWait(actor, delegate { return !sCpwTaskStop; }, cap);  // off: waits on past the cap (EA), would 25960
                    sCpwTaskDone = true;
                }));
                return "cleanpetwait force: stuck jump-off wait started (switch " + (on ? "on" : "off") + ", cleaner " + (actor != null ? "set" : "none") + ")";
            }
            if (what != "run") return "cleanpetwait <force|run|result>";
            bool ended = sCpwTaskDone && sCpwTaskVerdict == LoopExitCore.kCap;
            string ctl = "wait ended=" + sCpwTaskDone + ", verdict=" + sCpwTaskVerdict;
            string line = B582Line("cleanpetwait", on, "a stuck pet jump-off wait ends by the cap", ended && sCpwReady, ctl, true, missing, counters);
            sCpwTaskStop = true;  // release a wait still running
            return line;
        }
    }
}
