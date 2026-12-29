using System;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness checks of WillBack.cs (docs/12613). Real: EA's counter, the hourly pass, EA's lock and its wait. SIMULATED: the unpaid count is
    // added by the check (not by a rescue), and the taker of the lock is a townsperson who is reset. Nothing is saved.
    public static partial class Fixes
    {
        static Sim sWbA, sWbB;
        static int sCslGot, sWbRan0;
        static string sCslBusy;

        static Sim WbResident(Sim not)
        {
            foreach (Sim s in LotManager.Actors)
                if (s != null && s != not && !s.HasBeenDestroyed && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && s.Household != null && !s.Household.IsSpecialHousehold
                    && s.LotHome != null && s.InWorld && s.Service == null && s.SimDescription.AssignedRole == null && s.Autonomy.SituationComponent.Situations.Count == 0 && s.Posture == s.Standing && !s.Autonomy.AutonomyDisabled) return s;
            return null;
        }

        public static object WillBackCheck(string what)
        {
            bool on = ShortcutOn("willback");
            string line = "willback " + what + " (switch " + (on ? "on" : "off") + "): ";
            try
            {
                if (what == "result") line += WbCounts(kWbWould);
                else if (what == "order")
                {
                    sWbA = WbResident(null); sWbB = WbResident(sWbA);
                    if (sWbA == null || sWbB == null) line += "not enough residents outdoors or standing";
                    else
                    {
                        sWbRan0 = sWbRan;
                        sWbA.Autonomy.IncrementAutonomyDisabled();
                        sWbCount.SetValue(sWbB.Autonomy, int.MaxValue / 2);
                        sWbA.InteractionQueue.CancelAllInteractions(); sWbB.InteractionQueue.CancelAllInteractions();
                        line += "two residents have their own decisions off";
                    }
                }
                else if (sWbA == null || sWbB == null || sWbA.HasBeenDestroyed || sWbB.HasBeenDestroyed) line += "no residents; verdict: SETUP";
                else
                {
                    bool a = !sWbA.Autonomy.AutonomyDisabled, b = !sWbB.Autonomy.AutonomyDisabled;
                    int seen;
                    sWbSeen.TryGetValue(sWbA.SimDescription.SimDescriptionId, out seen);
                    InteractionInstance act = sWbA.InteractionQueue.GetHeadInteraction();
                    DiagLine("willback state: passes " + (sWbRan - sWbRan0) + ", seen " + seen + ", alarm " + (sWbAlarm != AlarmHandle.kInvalidHandle) + ", held by " + (WbHeld(sWbA) ?? "nothing") + ", action " + (act == null ? "none" : act.GetType().FullName) + ", posture " + (sWbA.Posture == null ? "none" : sWbA.Posture.GetType().Name));
                    sWbCount.SetValue(sWbA.Autonomy, 0); sWbCount.SetValue(sWbB.Autonomy, 0);
                    sWbA = sWbB = null;
                    line += "hours later the forgotten resident decides alone " + a + ", the one switched off by the player " + b + "; verdict: " + (b ? "WRONG" : a ? "FIXED" : "BROKEN");
                }
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }

        static string WbCounts(int k)
        {
            int[] c = PatchCounters();
            return "would " + k + "=" + (c[k] > 0 ? 1 : 0) + ", done " + (k + 1) + "=" + (c[k + 1] > 0 ? 1 : 0) + ", errors " + (k + 2) + "=" + c[k + 2];
        }

        static void CslWaiter()
        {
            sCslGot = GameStates.WaitForInteractionStateChangeSemaphore(PlumbBob.SelectedActor, (ExitReason)0u) ? 1 : -1;
            if (sCslGot == 1) GameStates.ReleaseInteractionStateChangeSemaphore();
        }

        public static object CasLockFreeCheck(string what)
        {
            bool on = ShortcutOn("caslockfree");
            string line = "caslockfree " + what + " (switch " + (on ? "on" : "off") + "): ";
            try
            {
                if (what == "result") line += WbCounts(kCslWould);
                else if (what == "order")
                {
                    sCslGot = 0; sCslBusy = null;
                    Sim t = null;
                    foreach (Sim s in LotManager.Actors) if (s != null && !s.HasBeenDestroyed && s.IsHuman && !s.IsSelectable && s.CurrentInteraction != null && s.Household != null && !s.Household.IsSpecialHousehold) { t = s; break; }
                    if (t == null || PlumbBob.SelectedActor == null || (bool)sCslFlag.GetValue(null)) line += "nobody is busy, or the lock is closed already";
                    else if (!GameStates.WaitForInteractionStateChangeSemaphore(t, ExitReason.None)) line += "the lock was not given";
                    else
                    {
                        sCslBusy = CslLeft() ? "open" : "closed";
                        t.SetObjectToReset();
                        Simulator.AddObject(new OneShotFunction(CslWaiter));
                        line += "the taker is reset, the next Sim waits";
                    }
                }
                else
                {
                    int got = sCslGot;
                    GameStates.ReleaseInteractionStateChangeSemaphore();   // lets the waiting one of the off arm end
                    CslTook(null);
                    line += sCslBusy == null ? "no taker; verdict: SETUP" : "while the taker is busy the lock counts as " + sCslBusy + ", after a reset the next Sim gets it " + (got == 1) + "; verdict: " + (sCslBusy != "closed" ? "WRONG" : got == 1 ? "FIXED" : "BROKEN");
                }
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }
    }
}
