using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;

namespace Ts3Fixes
{
    // funtimeoutlod (tuning kFunTimeoutLod, default off; local 2026-12-03).
    // Natural runs: npcstallend cancelled NPCs after 3 sim-hours in FoosballTable+PlayFoosballInteraction (1943), the Jam
    // interactions (1886), Stereo+DanceSolo (355), SwingSet+Swing / +HangOut (377), Computer+ChatRandom (146), all DoLoop
    // interactions that call UpdateLoop on every pass.
    // [verified, decompiled] InteractionInstance.UpdateLoop has EA's own end for them: an autonomous interaction whose
    // tuning has a fun or a stress exit gets ExitReason.Finished once it ran longer than
    // Autonomy.TimeoutForFunOrStressInteractions (3 hours, shipped tuning), but only when
    // !Actor.Autonomy.IsRunningLocalAutonomy. That field has one writer, the ShouldRunLocalAutonomy getter (callgraph),
    // which runs inside the Sim's own autonomy scoring, and scoring is queued from Sim.DoInteraction only
    // (AutonomyManager.Add), never while an interaction runs. Object interactions are scored only when the getter said
    // true, so the field is still true hours later, when the camera has left and the Sim is low LOD. The fun exit cannot
    // step in either: [verified, SimUpdate.Simulate] a low-LOD Sim gets no Autonomy.Update, so its Fun never fills. What
    // ends the loop then is DoLoop's low-LOD cap alone: 360 minutes by day in the shipped tuning (docs/649: 6-8 h stalls).
    // [inferred] EA meant the timeout for exactly this Sim (no live motives, nothing to interrupt it); the stale field
    // hides it. DoLoop's own cap, two lines above the UpdateLoop call, reads the live LOD.
    // Fix: EA's DoLoop reads the low-LOD cap getters only for a low-LOD actor in an autonomous interaction, on the
    // actor's own task, right before UpdateLoop (LsCapHook, LoopSkip632.cs: no new swap). There the field is set to
    // false, the value ShouldRunLocalAutonomy writes for a low-LOD Sim. EA's UpdateLoop then applies its own timeout and
    // its own Finished exit. The other readers of the field see a low-LOD Sim as low LOD too (no thought balloon at the
    // start of its next autonomous interaction, the low-LOD autonomy queue) until its next scoring writes it again.
    // Changed: a low-LOD NPC's autonomous loop with a fun or stress exit ends at 3 hours, not at the 6-hour day cap.
    // Not changed: high-LOD Sims, interactions with neither exit in their tuning, player-directed interactions (EA's own
    // autonomous test), loops that never reach DoLoop. Household and selectable Sims are left alone; with an active Sim
    // they are high LOD and never get here.
    // Counters [2620] flags refreshed, [2621] stale flag seen with the switch off (once per interaction).
    public static partial class Fixes
    {
        static readonly Dictionary<InteractionInstance, bool> sFtlSeen = new Dictionary<InteractionInstance, bool>();

        // true: a low-LOD NPC inside an autonomous DoLoop whose flag still says it runs local autonomy
        internal static bool FtlStale(bool flag, bool highLod, bool player) { return flag && !highLod && !player; }

        // LsCapHook.DayHook / NightHook, before the cap is answered
        static void FtlRefresh(bool on)
        {
            try
            {
                Sim s = LsTaskSim();
                if (s == null || s.Autonomy == null) return;
                if (!s.Autonomy.IsRunningLocalAutonomy) return;
                if (!FtlStale(true, s.Autonomy.GetCachedHighLODValue, HouseholdExempt(s) || IsPlayerSim(s))) return;
                if (!on)
                {
                    InteractionInstance ia = s.CurrentInteraction;
                    if (ia == null || sFtlSeen.ContainsKey(ia)) return;
                    if (sFtlSeen.Count >= 256) sFtlSeen.Clear();
                    sFtlSeen[ia] = true;
                    PatchCounters()[2621]++;
                    return;
                }
                s.Autonomy.IsRunningLocalAutonomy = false;
                PatchCounters()[2620]++;
            }
            catch (Exception) { }  // EA's cap is answered as before
        }

        // repro funtimeoutlod-check: the decision with controls (read-only), the hook's live path, and the counters
        public static object FunTimeoutLodCheck(string what)
        {
            bool f = false, c = false;
            try { f = FtlStale(true, false, false); c = !FtlStale(false, false, false) && !FtlStale(true, true, false) && !FtlStale(true, false, true); } catch (Exception) { }
            return B12Check(what, "funtimeoutlod", 2620, new string[] { "flags refreshed", "stale flag seen (switch off)" },
                CkLive("funtimeoutlod"), "low-LOD NPC, stale flag: refreshed, EA's 3-hour timeout applies", f, "flag already false, high LOD, or a household Sim: unchanged", c);
        }
    }
}
