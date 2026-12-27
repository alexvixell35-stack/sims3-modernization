using System.Collections.Generic;

namespace Ts3Fixes
{
    // Game-independent part of switch "owprobeplans" (OverwatchProbe.cs, docs/163 §9): which (Sim, task) pairs are inside
    // EA's stuck check right now. Keyed by task too because the check's plans can sleep (async plans, our drain task):
    // another task's plan for the same Sim in that time is the Sim's own and still counts for Overwatch.
    // Enter/Exit pair through try/finally at the call site; nesting and two checks at once (alarm path + drain) stack.
    public sealed class OverwatchProbeCore
    {
        readonly List<ulong> mSim = new List<ulong>(), mTask = new List<ulong>();

        public int Depth { get { return mSim.Count; } }

        public void Enter(ulong sim, ulong task) { mSim.Add(sim); mTask.Add(task); }

        public void Exit(ulong sim, ulong task)
        {
            for (int i = mSim.Count - 1; i >= 0; i--)
                // RemoveRange, not RemoveAt: List<ulong>.RemoveAt's `initobj !T` zeroes 12 bytes into an 8-byte local in EA's
                // Mono (docs/67 §22.9), past the frame; at a chunk's end that wiped the arena descriptor (Crash S)
                if (mSim[i] == sim && mTask[i] == task) { mSim.RemoveRange(i, 1); mTask.RemoveRange(i, 1); return; }
        }

        public bool Active(ulong sim, ulong task)
        {
            for (int i = mSim.Count - 1; i >= 0; i--)
                if (mSim[i] == sim && mTask[i] == task) return true;
            return false;
        }

        // world load: a task killed by the world unload never ran its finally
        public void Clear() { mSim.Clear(); mTask.Clear(); }

        // owprobespawn (docs/2075): Sim.IsPointInLotSafelyRoutable(lot, pos) on a Sim that stands more than kSelfM from pos
        // checks a spot for someone else (an NPC being placed; EA runs it on PlumbBob.SelectedActor), not the Sim's own spot
        // (IsInSafeLocation, AttemptToFindSafeLocation start where it stands). Same limit as routefailprobe (RhEntry627.cs).
        public const float kSelfM = 1.5f;
        public static bool SpawnProbe(float distFromSim) { return distFromSim > kSelfM; }
        // 0 = not a spawn probe, 1 = mark it (hidden from Overwatch), 2 = a spawn probe left counted (owprobespawn or owprobeplans off)
        public static int SpawnVerdict(bool spawnOn, bool plansOn, float distFromSim)
        {
            if (!SpawnProbe(distFromSim)) return 0;
            return spawnOn && plansOn ? 1 : 2;
        }
    }
}
