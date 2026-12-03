using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;

namespace Ts3Fixes
{
    // roundupgone (local 2026-12-02, default ON since the 2026-12-03 import; #814 §1).
    // [verified, decompiled] PoliceSituation.RoundUpTeens.Init, outside curfew hours (not between Sim.TeenBreakCurfewHour
    // and TeenEndCurfewHour), takes the prankster branch: parent.AddTeen(parent.RequestingSim), whose Sim.AssignRole adds
    // the situation to the Sim's Autonomy. RequestingSim is resolved once in the PoliceSituation constructor and never
    // checked again. When that Sim object was disposed before the police car arrived (Sim.Dispose sets mAutonomy to null),
    // AssignRole throws a NullReferenceException inside Init (Sunset Valley and Twinbrook natural runs 2026-12-01, 20-frame
    // stack Sim.AssignRole < PoliceSituation.AddTeen < RoundUpTeens.Init < RouteToLot.RouteDone). With no teen added, EA's
    // own Init ends the same way the fix does: Teens.Count == 0 sends the officer away (SetState Leave).
    // Fix: in that branch, a requester that is null, destroyed or disposed (no Autonomy) gets EA's no-teen outcome, Leave,
    // without the AddTeen. Every other case runs EA's Init (and roundupreturn) unchanged. No Sim is changed: the requester
    // is already gone, and the officer is a service Sim.
    // Counters [2020] officers sent away (requester gone), [2021] requester gone with the switch off (EA throws).
    public static partial class Fixes
    {
        // true: the prankster branch with its requester gone, where EA's AddTeen would throw
        internal static bool RugGone(bool prankBranch, bool requesterGone) { return prankBranch && requesterGone; }

        // B13RuHook.InitHook (Batch593Logic.cs), before EA's Init: true = handled (Leave set), the hook returns
        static bool RugLeave(PoliceSituation parent, bool on)
        {
            try
            {
                Sim rs = parent.RequestingSim;
                bool gone = rs == null || rs.HasBeenDestroyed || rs.Autonomy == null;
                if (!RugGone(!SimClock.IsTimeBetweenTimes(Sim.TeenBreakCurfewHour, Sim.TeenEndCurfewHour), gone)) return false;
                if (!on) { PatchCounters()[2021]++; return false; }
                parent.SetState(new PoliceSituation.Leave(parent));
                PatchCounters()[2020]++;
                return true;
            }
            catch (Exception) { return false; }  // EA's Init runs as before
        }

        // repro roundupgone-check: the decision with controls (read-only), the hook's live path, and the counters
        public static object RoundUpGoneCheck(string what)
        {
            bool f = false, c = false;
            try { f = RugGone(true, true); c = !RugGone(true, false) && !RugGone(false, true); } catch (Exception) { }
            return B12Check(what, "roundupgone", 2020, new string[] { "officers sent away (requester gone)", "requester gone (switch off)" },
                CkLive("roundupgone"), "prankster gone: leave", f, "prankster here, or a curfew round-up: EA's Init", c);
        }
    }
}
