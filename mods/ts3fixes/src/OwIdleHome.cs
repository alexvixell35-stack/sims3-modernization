using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // owidlehome (tuning kOwIdleHome, default ON since the import, proven s1302/s1303; docs/903).
    //
    // Symptom [measured, s1300-s1302 Bridgeport, owresettime on with the caller and Sim state on the line]: 20-25
    // `owreset: Perform` resets in 4 nights, ~5-10 a night at Overwatch's alarm hour (05:00 Bridgeport, 03:00 elsewhere),
    // 50-85 ms each with sleeps, fade out and in. Every one came from StuckCheck.ResetTask (caller stack), and every Sim was
    // an NPC on its own home lot with no interaction, an empty queue, a standing posture and a safely routable spot (Sim
    // state). The same Sims came back two nights later on the same coordinates: the reset changed nothing.
    //
    // Cause [verified, NRaas source StuckCheck.PrivatePerformAction + decompiled EA Autonomy]: StuckCheck resets a Sim
    // "Stationary" when its position and its interaction (null counts: null == null) did not change for a sim-day. EA runs no
    // local autonomy for low-LOD Sims off the active lot (docs/659 §1), so an NPC at home stands idle for days by design.
    // Overwatch reads that as stuck. Its reset destroys and re-instantiates the Sim (new object id, fade) on the same spot.
    // Not caused by our switches: the default and fixes-on runs had the same rate (docs/903 §1).
    //
    // Fix: StuckCheck.ResetTask.OnPerform (hooked already by OwResetHook / HcOnPerformHook, OverwatchNotice.cs) asks
    // OwIdleHomeSkip first. A "Stationary" task for an NPC that is idle at home (OwIdleHomeCore) returns without the reset;
    // the "Stationary" notice is debug-only in Overwatch anyway, so nothing visible is lost. Unroutable, hidden rooms,
    // Sims in beds or objects, Sims away from home and household / selected / unknown-scope Sims keep Overwatch's reset.
    // Switch off: only counted. Counters: [5400] resets skipped, [5401] would skip (switch off), [5402] exempt left to
    // Overwatch, [5403] Stationary resets left to Overwatch (not idle at home), [5404] errors; 5405 spare.
    public static partial class Fixes
    {
        static int sOihLogged;

        // true = Overwatch's reset is skipped. Called with the ResetTask as `task` before its original OnPerform runs.
        static bool OwIdleHomeSkip(object task)
        {
            if (sOwnSim == null || sOwnSuffix == null) return false;
            try
            {
                Sim sim = sOwnSim.GetValue(task) as Sim;
                string suffix = sOwnSuffix.GetValue(task) as string;
                if (sim == null || suffix != "Stationary") return false;
                int[] c = PatchCounters();
                Lot lot = sim.LotCurrent;
                bool atHome = lot != null && !lot.IsWorldLot && sim.LotHome == lot;
                bool idle = sim.CurrentInteraction == null && sim.InteractionQueue != null && sim.InteractionQueue.Count == 0;
                string posture = sim.Posture != null ? sim.Posture.GetType().Name : "";
                bool standing = sim.Parent == null && (posture == "StandingPosture" || posture == "PetStandingPosture" || posture == "PetSittingOnGroundPosture");
                bool safe = atHome && !lot.IsRoomHidden(sim.RoomId) && sim.IsPointInLotSafelyRoutable(lot, sim.PositionOnFloor);
                int r = OwIdleHomeCore.Decide(true, atHome, idle, standing, safe, sim.InWorld, false);  // docs/1024: every Sim
                if (r == OwIdleHomeCore.kReset) { c[5403]++; return false; }
                if (r == OwIdleHomeCore.kExempt) { c[5402]++; return false; }
                bool on = ShortcutOn("owidlehome");
                c[on ? 5400 : 5401]++;
                if (sOihLogged++ < 40)
                    DiagLine("owidlehome: " + sim.FullName + ", idle at home on " + lot.Name + " room " + sim.RoomId + ": " + (on ? "Overwatch Stationary reset skipped" : "switch off, Overwatch resets it"));
                return on;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[5404]++; return false; }
        }

        // Repro owidlehome-check: counters and switch state.
        public static object OwIdleHomeCheck(string what)
        {
            int[] c = PatchCounters();
            return "owidlehome " + (ShortcutOn("owidlehome") ? "on" : "off") + ": skipped " + c[5400] + " would skip " + c[5401] + " exempt " + c[5402]
                + " left " + c[5403] + " errors " + c[5404];
        }
    }
}
