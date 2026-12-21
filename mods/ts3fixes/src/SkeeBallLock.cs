using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // skeeballlock / skeeballlockhh (tunings kSkeeBallLock / kSkeeBallLockHousehold, off by default; docs/2310). EA bug fix
    // in the skee-ball machine.
    //
    // [verified, decompiled] SkeeBall+PlaySkeeBall.Run claims the machine first (Target.SimPlayingSkeeBall = Actor) and the
    // Definition's Test then refuses every Sim while that field is set. EA releases the claim on two of its three early
    // returns (not enough funds, the walk to the jig failed) and at the normal end, but not when SimLine.WaitForTurn fails,
    // and not when the Sim is reset or an exception ends Run before StandardEntry (during the walk to the jig the Sim is
    // not on the machine's use list, so Sim.DoReset does not reset the machine; only SkeeBall.DoReset clears the field).
    // An exception later in the game loop also leaves the static PlayerToTableMap entry, and the next PreLoop of that Sim
    // throws on Dictionary.Add. The field is saved with the machine, so the machine stays unusable for every Sim.
    // Fix: when Run ends by any path and the machine still names this Sim, EA's own normal-path release runs: the map entry
    // (if it points at this machine), the current player interaction (if it is this one), the claim and the two watch
    // interactions. The claim is saved object data and the Sim may be a household Sim: household, selected and unknown-
    // scope Sims need skeeballlockhh.
    //
    // Counters: [12600] claims released (non-household), [12601] released (household, skeeballlockhh), [12602] household
    // left to EA (skeeballlockhh off), [12603] errors, [16301] would-fix (both switches off: Run ended with the machine still
    // claimed by this Sim, EA keeps the claim; read-only). Check: SkeeBallLockChecks.cs.
    public static partial class Fixes
    {
        const int kSblFreed = 12600, kSblFreedHh = 12601, kSblHhLeft = 12602, kSblErrors = 12603, kSblWould = 16301;
        const BindingFlags kSblAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sSblCurrent = typeof(SkeeBall).GetField("mCurrentPlayerInteraction", kSblAll);
        static readonly Type sSblWatchSim = typeof(SkeeBall).GetNestedType("WatchCurrentPlayer", kSblAll);
        static readonly Type sSblWatchTable = typeof(SkeeBall).GetNestedType("WatchSkeeBall", kSblAll);

        static void ApplySkeeBallLock()
        {
            if (sSblCurrent == null)
            {
                AppliedLog().Add("skeeballlock: SkeeBall.mCurrentPlayerInteraction not found, not patched");
                return;
            }
            Patch(typeof(SkeeBall.PlaySkeeBall), "Run", typeof(SblHook), "RunHook", "RunOrig");
        }

        // ---- decision (also used by the check): 0 = leave, 1 = release the claim, 2 = household left to EA ----
        internal static int SblDecide(bool on, bool onHh, bool household, bool stillClaimed)
        {
            if (!stillClaimed) return 0;
            if (household) return onHh ? 1 : (on ? 2 : 0);
            return on ? 1 : 0;
        }

        static void SblAfter(SkeeBall.PlaySkeeBall ii)
        {
            int[] c = PatchCounters();
            try
            {
                Sim a = ii.Actor;
                SkeeBall t = ii.Target;
                if (a == null || t == null || t.HasBeenDestroyed) return;
                bool hh = IsPlayerSim(a);
                bool on = ShortcutOn("skeeballlock"), onHh = ShortcutOn("skeeballlockhh");
                if (!on && !onHh)
                {
                    if (SblDecide(true, true, hh, t.SimPlayingSkeeBall == a) == 1) c[kSblWould]++;  // would-fix, EA keeps the claim
                    return;
                }
                int d = SblDecide(on, onHh, hh, t.SimPlayingSkeeBall == a);
                if (d == 2) { c[kSblHhLeft]++; return; }
                if (d != 1) return;
                // EA's normal-path release in PlaySkeeBall.Run, guarded to this Sim and this machine
                SkeeBall mapped;
                Dictionary<Sim, SkeeBall> map = SkeeBall.PlayerToTableMap;
                if (map != null && map.TryGetValue(a, out mapped) && mapped == t) map.Remove(a);
                if (object.ReferenceEquals(sSblCurrent.GetValue(t), ii)) sSblCurrent.SetValue(t, null);
                t.SimPlayingSkeeBall = null;
                if (!a.HasBeenDestroyed && sSblWatchSim != null) a.RemoveInteractionByType(sSblWatchSim);
                if (sSblWatchTable != null) t.RemoveInteractionByType(sSblWatchTable);
                c[hh ? kSblFreedHh : kSblFreed]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kSblErrors]++; }
        }

        public class SblHook
        {
            public bool RunHook()
            {
                SkeeBall.PlaySkeeBall ii = (SkeeBall.PlaySkeeBall)(object)this;
                try { return RunOrig(); }
                finally { SblAfter(ii); }  // both off: only the would-fix count, EA's behaviour unchanged
            }
            public bool RunOrig() { return false; } // receives SkeeBall+PlaySkeeBall.Run's original body
        }
    }
}
