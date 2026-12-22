using System;
using System.Reflection;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.EventSystem;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // sneakoutload (tuning kSneakOutLoad, ON by default: it restores EA's intended behavior; docs/2180).
    //
    // [verified, decompiled Punishment / EventTracker / GameStates]
    // Punishment (Generations) keeps three saved event listeners. Punishment.OnStartup, the load-time call, registers
    // only mSimsChangedLotsListener again. The other two are dead after any save and load:
    //  - mSneakingOnHomeLotListener (a grounded Sim who snuck out; ReturnHomeFromSneakOut): coming home no longer ends the
    //    sneak-out, so the Snuck Out moodlet is not removed and the "snuck out" misbehavior is never counted.
    //  - mSneakingFromHomeLotListener (a Sim saved while sneaking off the lot; SneakOutSuccess): leaving the lot no longer
    //    counts, and SneakOut() only registers "if (mSneakingFromHomeLotListener == null)", so the field blocks every
    //    later sneak-out of that Sim as well.
    // Same method, static sibling: sSimMissedWorkListener is made only "if (sSimMissedWorkListener == null)" and is set
    // back to null only on the way to the main menu (GameStates.ClearStaticsOnReturnToMainMenu). A world change without
    // the main menu (travel) keeps the static and starts a new tracker, so skipping work or school is no longer seen
    // for the rest of the session [inferred for the travel path; the code is the same guard].
    // Fix: a swap of Punishment.OnStartup. After EA's body each of the three listeners that exists, has not completed
    // and is not in this session's tracker is registered again with EA's own EventTracker.AddListener(EventListener), the
    // call EA makes two lines above for mSimsChangedLotsListener (LoadRelisten.cs, the permazombiemoon rule). The swap
    // goes in only when the switch is on at load. All Sims, household included: EA's own punishment logic.
    // Counters: [29380] listeners registered again, [29381] would (dead listener seen with the switch off, left dead),
    // [29382] errors. Check: SneakOutLoadChecks.cs.
    public static partial class Fixes
    {
        const int kSolFixed = 29380, kSolWould = 29381, kSolErrors = 29382;
        static readonly FieldInfo sSolMissedWork = typeof(Punishment).GetField("sSimMissedWorkListener", kStaticAll);

        static void ApplySneakOutLoad()
        {
            if (!ShortcutOn("sneakoutload")) return;
            if (sSoFrom == null || sSoOn == null || sSolMissedWork == null) { PatchCounters()[kSolErrors]++; return; }
            Patch(typeof(Punishment), "OnStartup", typeof(SolHook), "StartHook", "StartOrig");
        }

        // The three listeners EA's OnStartup does not register again (the two sneak-out fields, the static one).
        static EventListener[] SolSaved(Punishment p)
        {
            return new EventListener[] { sSoFrom.GetValue(p) as EventListener, sSoOn.GetValue(p) as EventListener,
                sSolMissedWork.GetValue(null) as EventListener };
        }

        // After EA's startup body. The detection is read-only and runs the same way on and off.
        static void SolAfterStartup(Punishment p)
        {
            int[] c = PatchCounters();
            try
            {
                bool on = ShortcutOn("sneakoutload");
                foreach (EventListener l in SolSaved(p))
                {
                    int r = LrReadd(l, on);
                    if (r == kLrReadded) c[kSolFixed]++;
                    else if (r == kLrWould) c[kSolWould]++;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kSolErrors]++; }
        }

        public class SolHook
        {
            public void StartHook()
            {
                StartOrig();
                SolAfterStartup((Punishment)(object)this);
            }
            public void StartOrig() { } // the original
        }
    }
}
