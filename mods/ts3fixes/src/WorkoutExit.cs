using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // workoutexit / workoutexithh (tuning kWorkoutExit / kWorkoutExitHh, default off). Built from code, not yet run in game.
    // [measured, 1,318 run logs] npcstallend's cancel of a WorkOut that ran 3+ sim-hours was still the head 10 sim-minutes
    // later for 348 of 2,038 Strength workouts (17%) and 11 of 1,500 Cardio workouts (0.7%); the step log shows them
    // leaving later ("slow exit"), so the cancel is taken and the exit is slow.
    // [verified, decompiled] AthleticGameObject.WorkOut.Run ends with Target.RequestWorkOutExit(mCurrentStateMachine), a
    // yielding state request with the 60 sim-minute timeout, and StateMachineClient.RequestState restarts that timeout at
    // every animation event, so the wait has no bound while animations play. Only WorkoutBench overrides
    // SwitchWorkoutAnimation: WorkOutLoop calls it once per kWorkoutAnimationSwitchTime (10) sim-minutes of loop lifetime,
    // and each call queues one more non-yielding state request (Legs / PecFlys / BenchPress / idle) with
    // kRequestAllowRequestForCurrentState, so repeats are queued too. Nothing checks that the earlier request was reached.
    // [inferred, not measured] The requests are made per sim time and played in real time: at normal speed one per 10 s, at
    // higher game speeds faster than the driver plays them, so they pile up (18 in 3 sim-hours) and the exit request waits
    // behind all of them.
    // Fix: a bench switch is not requested while the last one for the same state machine is less than EA's interval old in
    // real time (10 s, the interval at normal speed, less a tenth). EA's counter still moves, so nothing is caught up later;
    // at normal speed nothing changes; the exit stays EA's. workoutexit: Sims the player does not control; workoutexithh:
    // household and selected Sims.
    // Counters 9340-9344: [9340] switches requested, [9341] backlog switches skipped, [9342] would skip (off),
    // [9343] exempt (household without workoutexithh), [9344] errors. 9345-9359 spare.
    public static partial class Fixes
    {
        const int kWx = 9340;
        static readonly WorkoutExitCore sWx = new WorkoutExitCore();
        static readonly FieldInfo sWxInterval = typeof(WorkoutBench).GetField("kWorkoutAnimationSwitchTime", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);

        // installed only when a switch is on at load (called from ApplyTuned)
        static void ApplyWorkoutExit()
        {
            if (!Instantiator.kWorkoutExit && !Instantiator.kWorkoutExitHh) return;
            Patch(typeof(WorkoutBench), "SwitchWorkoutAnimation", new Type[] { typeof(StateMachineClient) }, typeof(WxHook), "SwitchHook", "SwitchOrig");
        }

        // the Sim whose workout owns the state machine (a bench also holds the trainer)
        static Sim WxActor(WorkoutBench bench, StateMachineClient smc)
        {
            System.Collections.Generic.List<Sim> users = bench.ActorsUsingMe;
            for (int i = 0; users != null && i < users.Count; i++)
            {
                Sim s = users[i];
                AthleticGameObject.WorkOut w = s != null ? s.CurrentInteraction as AthleticGameObject.WorkOut : null;
                if (w != null && object.ReferenceEquals(w.mCurrentStateMachine, smc)) return s;
            }
            return null;
        }

        // true = make EA's request
        static bool WxAllow(WorkoutBench bench, StateMachineClient smc)
        {
            int[] c = PatchCounters();
            Sim s = bench != null && smc != null ? WxActor(bench, smc) : null;
            if (s == null) return true;
            bool player = HouseholdExempt(s) || IsPlayerSim(s);  // household rule: unknown scope counts as household
            int scope = HhSharedCore.Scope(true, true, player, ShortcutOn("workoutexit"), ShortcutOn("workoutexithh"));
            object t = sWxInterval != null ? sWxInterval.GetValue(null) : null;
            int v = sWx.Switch(s.ObjectId.Value, smc, System.Environment.TickCount, WorkoutExitCore.MinMs(t is float ? (float)t : 10f), scope);
            switch (v)
            {
                case WorkoutExitCore.kSkip: c[kWx + 1]++; return false;
                case WorkoutExitCore.kWould: c[kWx + 2]++; break;
                case WorkoutExitCore.kExempt: c[kWx + 3]++; break;
            }
            c[kWx]++;
            return true;
        }

        public class WxHook
        {
            public void SwitchHook(StateMachineClient currentStateMachine)
            {
                bool run = true;
                try { run = WxAllow((object)this as WorkoutBench, currentStateMachine); }
                catch (Exception) { PatchCounters()[kWx + 4]++; }
                if (run) SwitchOrig(currentStateMachine);
            }
            public void SwitchOrig(StateMachineClient currentStateMachine) { } // receives WorkoutBench.SwitchWorkoutAnimation's original header
        }
    }
}
