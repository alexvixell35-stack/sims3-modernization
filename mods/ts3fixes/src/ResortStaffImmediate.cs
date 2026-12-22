using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // resortstaffimmediate (tuning kResortStaffImmediate, ON by default, restores EA intent; docs/2803).
    //
    // [verified, decompiled ResortWorker / Service / ServiceSituation / Situation / ResortTower] Resort staff (ResortWorker:
    // desk clerks, bartenders, food-stand workers) are always hired with `situation.Immediate = true`, and the maintenance
    // crew HourlyCheck requests on the active resort ask for bImmediate. Both callers set the flag only after CreateSituation
    // returns, but the situation's constructor already ran SetState(new RouteToLot<,>(this)) -> Initialize -> Init ->
    // DoRouteToLot, which read Immediate while it was still false and queued ResortTower.ExitTower (the waiting definition).
    // ExitTower.Run then idles DoTimedLoop(10 sim-min) and ExitRabbitHoleAndRouteAway waits again for the tower's
    // kNpcExitFreq stagger. EA built the no-wait exit (ExitTower.SkipWaitSingleton -> ExitRabbitHoleAndRouteAwaySkipWait,
    // used by the NPC wedding) but the late flag never reaches it.
    // Fix: when the waiting ExitTower starts for the worker of a ServiceSituation whose Immediate is set (same lot), run
    // EA's SkipWait body instead (AddToUseList + ExitRabbitHoleAndRouteAwaySkipWait): the Sim still animates out of the
    // tower door and walks; no pop-in, no teleport. EA's literal Immediate branch (place on the lot) is not used.
    //
    // Counters: [30130] would (an Immediate worker's waiting exit, runtime switch off: EA's wait kept), [30131] fixed (exit
    // without the wait), [30132] errors. Check: ResortStaffImmediateChecks.cs.
    public static partial class Fixes
    {
        const int kRsiWould = 30130, kRsiFixed = 30131, kRsiErrors = 30132;
        static FieldInfo sRsiSkipField;  // ExitTower.Definition.mSkipWait
        static Type sRsiExitType;  // ResortTower.ExitTower (private nested)

        static void ApplyResortStaffImmediate()
        {
            if (!ShortcutOn("resortstaffimmediate")) return;
            sRsiExitType = typeof(ResortTower).GetNestedType("ExitTower", BindingFlags.NonPublic | BindingFlags.Public);
            Type def = sRsiExitType == null ? null : sRsiExitType.GetNestedType("Definition", BindingFlags.NonPublic | BindingFlags.Public);
            sRsiSkipField = def == null ? null : def.GetField("mSkipWait", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (sRsiSkipField == null) { AppliedLog().Add("resortstaffimmediate: not found: ResortTower.ExitTower.Definition.mSkipWait"); return; }
            Patch(typeof(ResortTower).GetNestedType("ExitTower", BindingFlags.NonPublic | BindingFlags.Public), "Run", Type.EmptyTypes, typeof(RsiHook), "RunHook", "RunOrig");
        }

        // Pure (also used by the check): does the exit skip EA's wait? Only a waiting exit of an Immediate worker, switch on.
        internal static bool RsiSkip(bool waitingDef, bool immediateWorker, bool on)
        {
            return waitingDef && immediateWorker && on;
        }

        // The actor is the worker of a ServiceSituation on the tower's lot whose Immediate flag is set.
        internal static bool RsiImmediateWorker(Sim actor, ResortTower tower)
        {
            if (actor == null || tower == null) return false;
            ServiceSituation s = actor.GetSituationOfType<ServiceSituation>();
            return s != null && s.Immediate && s.Worker == actor && s.Lot != null && s.Lot == tower.LotCurrent;
        }

        internal static bool RsiWaitingDef(InteractionDefinition d)
        {
            return d != null && sRsiSkipField != null && sRsiSkipField.DeclaringType.IsInstanceOfType(d) && !(bool)sRsiSkipField.GetValue(d);
        }

        public class RsiHook
        {
            public bool RunHook()
            {
                int[] c = PatchCounters();
                bool skip = false;
                Interaction<Sim, ResortTower> ia = null;
                try
                {
                    ia = (Interaction<Sim, ResortTower>)(object)this;
                    if (RsiWaitingDef(ia.InteractionDefinition) && RsiImmediateWorker(ia.Actor, ia.Target))
                    {
                        skip = RsiSkip(true, true, ShortcutOn("resortstaffimmediate"));
                        c[skip ? kRsiFixed : kRsiWould]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kRsiErrors]++; skip = false; }
                if (!skip) return RunOrig();
                // EA's ExitTower.Run with mSkipWait set
                ia.Target.AddToUseList(ia.Actor);
                ia.Target.ExitRabbitHoleAndRouteAwaySkipWait(ia.Actor);
                return true;
            }
            public bool RunOrig() { return false; } // receives ResortTower+ExitTower.Run's original body
        }
    }
}
