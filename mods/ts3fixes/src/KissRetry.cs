using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // kissretry / kissretryhh (tunings kKissRetry / kKissRetryHousehold, off by default; docs/2346). EA bug fix in the kissing
    // booth (Seasons).
    //
    // [verified, decompiled] KissingBooth+AttendToKissingBooth.Run walks the attendant to the booth with a retry loop meant
    // for 3 tries:
    //   int num = 3; do { num--; flag2 = Actor.RouteToSlot(Target, Slot.RoutingSlot_1); if (!flag2) Simulator.Sleep(90u); }
    //   while (flag2 && num > 0);
    // The condition is inverted: it loops while the route succeeds and stops after the first failure (after the 90-tick
    // wait), so the 2 retries never happen. On that failure EA restores everything Run set (selectable attendant field,
    // the booth footprint) and returns false.
    // Fix: when Run returns false in that shape (the Sim has no exit reason but EA's RouteFailed, not in the booth posture, and no Sim attends the
    // booth), EA's Run is run again, up to 3 tries in all as EA's counter says; each failed try already waited 90 ticks inside
    // EA's loop. Every other path is EA's. Retries walk (no teleport). The attendant may be a household Sim: household,
    // selected and unknown-scope Sims need kissretryhh.
    //
    // Counters: [12705] retries (non-household), [12706] retries (household), [12707] Runs that succeeded on a retry,
    // [12708] household left to EA (kissretryhh off), [12709] errors, [16321] would-fix: EA's failed-route false seen with both
    // switches off (counted only, EA's result kept; repro-1221).
    // Check: KissRetryChecks.cs.
    public static partial class Fixes
    {
        const int kKrNpc = 12705, kKrHh = 12706, kKrWon = 12707, kKrHhLeft = 12708, kKrErrors = 12709, kKrWould = 16321, kKrTries = 3;  // EA's num = 3

        static void ApplyKissRetry()
        {
            if (typeof(KissingBooth).GetNestedType("AttendToKissingBooth", BindingFlags.Public | BindingFlags.NonPublic) == null) { AppliedLog().Add("kissretry: KissingBooth+AttendToKissingBooth not found, not patched"); return; }
            Patch(typeof(KissingBooth).GetNestedType("AttendToKissingBooth", BindingFlags.Public | BindingFlags.NonPublic), "Run", typeof(KrHook), "RunHook", "RunOrig");
        }

        // ---- decision (also used by the check): 0 = EA's result, 1 = run EA's Run again, 2 = household left to EA ----
        internal static int KrDecide(bool on, bool onHh, bool household, bool routeFailShape, int triesDone)
        {
            if (!routeFailShape || triesDone >= kKrTries) return 0;
            if (household) return onHh ? 1 : (on ? 2 : 0);
            return on ? 1 : 0;
        }

        static bool KrOn() { return ShortcutOn("kissretry") || ShortcutOn("kissretryhh"); }

        // The false return of EA's failed route: not cancelled, not in the booth posture, no Sim attending the booth.
        static bool KrRouteFailShape(Sim a, KissingBooth t)
        {
            if (a == null || t == null || a.HasBeenDestroyed || t.HasBeenDestroyed) return false;
            // EA's DoRoute marks every failed walk with RouteFailed; any other reason (cancelled, needs, reset) ends it as EA does
            if (a.HasExitReason(~ExitReason.RouteFailed)) return false;
            if (a.Posture != null && a.Posture.Satisfies(CommodityKind.AttendingKissingBooth, t)) return false;
            return t.GetSimCurrentlyAttendingBooth() == null;
        }

        public class KrHook
        {
            public bool RunHook()
            {
                InteractionInstance ii = (InteractionInstance)(object)this;
                bool r = RunOrig();
                int[] c = PatchCounters();
                if (!KrOn())
                {
                    if (r) return r;
                    try { if (KrRouteFailShape(ii.InstanceActor as Sim, ii.Target as KissingBooth)) c[kKrWould]++; }  // would-fix: read-only
                    catch (ResetException) { throw; }
                    catch (Exception) { c[kKrErrors]++; }
                    return r;
                }
                for (int tries = 1; !r; tries++)
                {
                    int d;
                    bool hh;
                    try
                    {
                        Sim a = ii.InstanceActor as Sim;
                        hh = IsPlayerSim(a);
                        d = KrDecide(ShortcutOn("kissretry"), ShortcutOn("kissretryhh"), hh, KrRouteFailShape(a, ii.Target as KissingBooth), tries);
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { c[kKrErrors]++; return r; }
                    if (d == 2) c[kKrHhLeft]++;
                    if (d != 1) return r;
                    c[hh ? kKrHh : kKrNpc]++;
                    ((Sim)ii.InstanceActor).RemoveExitReason(ExitReason.RouteFailed);  // of the walk just failed: the next one would stop at once
                    r = RunOrig();  // EA's Run again: its preamble re-checks the booth, then one more route try
                    if (r) c[kKrWon]++;
                }
                return r;
            }
            public bool RunOrig() { return false; } // receives KissingBooth+AttendToKissingBooth.Run's original body
        }
    }
}
