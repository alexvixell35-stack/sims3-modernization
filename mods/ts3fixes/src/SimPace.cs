using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/2088. EA counts its pauses in sim time, so at the fast speeds every loop comes round up to ten times as often a real second.
    // simupdatewait (tuning kSimUpdateWait): SimUpdate.Simulate asks on every pass whether its Sim is due. It asks every 5th pass now, and a
    // Sim with nothing to do that waits for its autonomy looks at its queue every 3rd pass (at normal speed EA's 10 ticks are longer).
    // simupdatepace (tuning kSimUpdatePace): a Sim near the camera has its needs, moodlets and surroundings updated about once a second at
    // normal speed, but every 0.15 s at ultra speed. At the fast speeds it gets 20 passes (half a second), at most 6 sim minutes. The
    // time that passed is handed over as before. Horses on the move and riders keep the short wait: they gain a fixed amount at each update.
    // looppace (tuning kLoopPace): Interaction.DoLoop looks at its Sim once a sim minute, ten times a real second at ultra speed. At the
    // fast speeds an NPC waits 16 passes (0.4 s) between two looks, at most 5 sim minutes. UpdateLoop is the last step of a pass, so the
    // callback gets the whole time as its mDeltaTime. Any exit reason ends the wait.
    // The Sim the player controls (updates) and the household (loops) keep EA's pace, and so does normal speed except for the first switch.
    public static partial class Fixes
    {
        const int kSuwPasses = 4, kSuwIdlePasses = 3, kSuwPacePasses = 20, kSuwPaceMost = 225, kSuwFast = 16;
        const int kLoopPasses = 16, kLoopMinute = 38, kLoopMost = 150;
        const uint kSuwIdleEa = 10u;
        static readonly int kSwSimUpdWait = SwSlot("simupdatewait"), kSwSimUpdPace = SwSlot("simupdatepace"), kSwLoopPace = SwSlot("looppace");
        static readonly FieldInfo sSuwSimF = typeof(SimUpdate).GetField("mSim", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo sSuwHighF = typeof(SimUpdate).GetField("sNextHighLODCount", BindingFlags.Static | BindingFlags.NonPublic);  // Sims near the camera that came round in this tick
        // Sim.DoInteraction: how long a Sim with nothing to do sleeps while its autonomy waits for its turn
        static readonly FieldInfo sSuwIdleF = typeof(Sim).GetField("kSimLoopSleepTicksWhenInAutonomyQueue", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        static uint sSuwIdle = kSuwIdleEa;
        static long sSuwLast;
        static int sSuwPer8 = 8;  // ticks a pass, times 8 (normal speed: about one tick a pass; ultra: ten)
        static int sSuwWaits, sSuwPaced, sLoopPaced;

        static void ApplySimPace()
        {
            if (sSuwSimF == null) { AppliedLog().Add("simupdatewait: SimUpdate.mSim is missing, EA's pace stays"); return; }
            Patch(typeof(InteractionQueue), "UpdateTimer", new Type[] { typeof(float) }, typeof(SuwTimerHook), "TimerHook", "TimerOrig");
        }

        public class SuwTimerHook
        {
            public void TimerHook(float timePassed)
            {
                TimerOrig(timePassed);
                bool on = SwOn(kSwSimUpdWait);
                if (on) SuwWait(this);
                uint idle = on ? Math.Max(kSuwIdleEa, (uint)(sSuwPer8 * kSuwIdlePasses >> 3)) : kSuwIdleEa;
                if (idle != sSuwIdle && sSuwIdleF != null) { sSuwIdle = idle; sSuwIdleF.SetValue(null, idle); }
            }
            public void TimerOrig(float timePassed) { }  // receives InteractionQueue.UpdateTimer
        }

        static void SuwWait(object queue)
        {
            Sim active = Sim.ActiveActor;
            if (active == null || (object)active.InteractionQueue == queue || !Simulator.CheckYieldingContext(false)) return;
            IScriptProxy task = Simulator.GetProxy(Simulator.CurrentTask);  // GetTask gives the proxy, never the SimUpdate
            if (task == null || !(task.Target is SimUpdate)) return;
            long now = Simulator.TicksElapsed(), d = now - sSuwLast;
            if (d != 0) { sSuwLast = now; if (d > 0 && d < 100) sSuwPer8 += (int)d - (sSuwPer8 >> 3); }
            uint ticks = (uint)Math.Max(1, sSuwPer8 * kSuwPasses >> 3);
            if (sSuwPer8 > kSuwFast && SwOn(kSwSimUpdPace))
            {
                Sim s = sSuwSimF.GetValue(task.Target) as Sim;
                // a Sim out of sight sleeps a sim minute and more in EA's own loop
                if (s != null && s.Autonomy != null && s.Autonomy.IsSufficientlyOnScreenForHighLODSimulation && !SuwTurnedAway() && !SuwFlatGain(s))
                {
                    ticks = (uint)Math.Max((int)ticks, Math.Min(kSuwPaceMost, sSuwPer8 * kSuwPacePasses >> 3));
                    sSuwPaced++;
                }
            }
            if ((++sSuwWaits & 0x3FFF) == 1)
                DiagLine("simupdatewait: waits " + sSuwWaits + ", paced " + sSuwPaced + ", loop waits " + sLoopPaced + ", now " + ticks + " ticks, idle look every " + sSuwIdle + " ticks");
            Simulator.Sleep(ticks);
        }

        // At most two Sims near the camera are updated in a tick. The others come here without an update and would wait the whole pace for nothing.
        static bool SuwTurnedAway() { return sSuwHighF != null && (uint)sSuwHighF.GetValue(null) > 2u; }

        // Motive.Update gives these a fixed amount at each update, whatever time passed: exercise for a horse on the move, fun and company for horse and rider.
        static bool SuwFlatGain(Sim s)
        {
            return s.IsHorse ? s.IsRouting || s.BeingRiddenPosture != null || s.CurrentInteraction is Sim.GallopAround : s.RidingPosture != null;
        }

        // NleLoopHook (NpcLoopExit.cs), after InteractionInstance.UpdateLoop
        static void LoopPace(Sim s)
        {
            if (sSuwPer8 <= kSuwFast || !SwOn(kSwLoopPace)) return;
            int rest = Math.Min(kLoopMost, (sSuwPer8 * kLoopPasses >> 3) - kLoopMinute);
            if (rest <= 0 || s == null || HouseholdExempt(s) || IsPlayerSim(s) || Simulator.CurrentTask != s.ObjectId || !Simulator.CheckYieldingContext(false)) return;
            sLoopPaced++;
            uint step = (uint)(sSuwPer8 >> 1);  // four passes
            for (long end = SimClock.CurrentTicks + rest; !s.HasExitReason() && SimClock.CurrentTicks < end; ) Simulator.Sleep(step);
        }
    }
}
