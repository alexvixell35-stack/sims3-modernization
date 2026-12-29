using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Tutorial;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Two locks that EA can leave closed (docs/12613), both ON by default (EA bug fixes). No tuning change.
    // willback. [verified, decompiled] Autonomy.IncrementAutonomyDisabled switches a Sim's own decisions off until the same number of
    // DecrementAutonomyDisabled calls. The count is saved with the Sim. Not every path pays it back: a magician who dies in the
    // Box of Danger is switched off twice, a rescue switches on once; docs/973 has a second case (NPC shows) and repairs it only for shows
    // booked in the same session. The Sim then does nothing without an order.
    // Fix: once an hour, a resident whose decisions are off, who stands with an empty queue, is in no situation and has none of the states that
    // switch them off on purpose, is noted. The third time in a row the count goes to 0. A count above kWbMost was set on purpose (NRaas
    // MasterController writes a very large one when the player switches a Sim's autonomy off) and stays.
    // caslockfree. [verified, decompiled] Dressers, mirrors, tattoos, makeovers and plastic surgery share one lock for Create a Sim
    // (GameStates.sInteractionStateChangeActive). Tattoo and makeover code keeps "I hold it" in a local variable until CAS is closed; when the
    // action is reset or fails before that, Cleanup does not open the lock. Every later action of this kind waits for good, in the next save too.
    // Fix: the taker and the action are noted. When somebody waits and that action is no longer the taker's for kCslMinutes in live mode, the
    // lock is opened. It is also opened when the world is left.
    // Counters: [120956-120958] willback would / done / errors, [120960-120962] caslockfree the same. Checks: WillBackChecks.cs.
    public static partial class Fixes
    {
        const int kWbWould = 120956, kCslWould = 120960, kWbMost = 5, kWbPasses = 3;
        const float kCslMinutes = 5f;

        static readonly FieldInfo sWbCount = typeof(Sims3.Gameplay.Autonomy.Autonomy).GetField("mAutonomyDisabledCount", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo sCslFlag = typeof(GameStates).GetField("sInteractionStateChangeActive", BindingFlags.Static | BindingFlags.NonPublic);
        static readonly Dictionary<ulong, int> sWbSeen = new Dictionary<ulong, int>();
        static AlarmHandle sWbAlarm = AlarmHandle.kInvalidHandle;
        static bool sWbHandlers;
        static int sWbRan;
        static Sim sCslSim;
        static InteractionInstance sCslAct;
        static long sCslSince = -1L;
        static bool sCslTold;

        static void ApplyWillBack()
        {
            if (sWbHandlers) return;
            sWbHandlers = true;
            if (sWbCount == null) AppliedLog().Add("willback: a field was not found, not installed");
            else World.OnWorldLoadFinishedEventHandler += WbWorldLoad;
            if (sCslFlag == null) { AppliedLog().Add("caslockfree: a field was not found, not installed"); return; }
            Patch(typeof(GameStates), "WaitForInteractionStateChangeSemaphore", new Type[] { typeof(Sim), typeof(ExitReason) }, typeof(CasLockHook), "WaitHook", "WaitOrig");
            Patch(typeof(GameStates), "WaitForInteractionStateChangeSemaphore", new Type[0], typeof(CasLockHook), "AnyHook", "AnyOrig");
            World.OnWorldQuitEventHandler += CslWorldQuit;
            AppliedLog().Add("caslockfree: GameStates.WaitForInteractionStateChangeSemaphore hooked (docs/12613)");
        }

        static void WbWorldLoad(object sender, EventArgs e)
        {
            try
            {
                sWbSeen.Clear();
                if (AlarmManager.Global == null) return;
                if (sWbAlarm != AlarmHandle.kInvalidHandle) AlarmManager.Global.RemoveAlarm(sWbAlarm);
                sWbAlarm = AlarmManager.Global.AddAlarmRepeating(1f, TimeUnit.Hours, WbHour, 1f, TimeUnit.Hours, "Ts3Fixes.WillBack", AlarmType.NeverPersisted, null);
            }
            catch (Exception) { PatchCounters()[kWbWould + 2]++; }
        }

        static void WbHour()
        {
            try { WbPass(); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWbWould + 2]++; }
        }

        // null: nothing that switches decisions off on purpose holds this Sim; else what does
        static string WbHeld(Sim s)
        {
            SimDescription d = s.SimDescription;
            if (d == null || d.Household == null || d.Household.IsSpecialHousehold || s.LotHome == null || !s.InWorld) return "no resident in town";
            if (s.InteractionQueue == null || s.InteractionQueue.Count > 0) return "busy";
            if (s.Posture == null || s.Posture != s.Standing) return "not standing";
            if (s.Autonomy.SituationComponent == null || s.Autonomy.SituationComponent.Situations.Count > 0) return "in a situation";
            if (d.AssignedRole != null) return "has a role";
            if (d.IsNeverSelectable || d.PassportInfo != null || d.IsTravelingForPassport) return "not selectable";
            if (d.DeathStyle != SimDescription.DeathType.None && !d.IsPlayableGhost) return "dying";
            if (s.OccupationAsPerformanceCareer != null && s.OccupationAsPerformanceCareer.GetTodaysGig() != null) return "has a show";
            return s.BuffManager == null || s.BuffManager.HasAnyElement(BuffNames.Dazed, BuffNames.Ensorcelled, BuffNames.FrozenSolid) ? "moodlet" : null;
        }

        static void WbPass()
        {
            bool on = ShortcutOn("willback");
            sWbRan++;
            if (IntroTutorial.IsRunning) return;
            Dictionary<ulong, int> held = AppDomain.CurrentDomain.GetData("ts3agent.autonomy_off") as Dictionary<ulong, int>;   // the test tool's own
            for (int i = 0; i < LotManager.Actors.Count; i++)
            {
                Sim s = LotManager.Actors[i];
                if (s == null || s.HasBeenDestroyed || s.SimDescription == null || s.Autonomy == null) continue;
                ulong id = s.SimDescription.SimDescriptionId;
                int n = (int)sWbCount.GetValue(s.Autonomy), seen;
                if (n <= 0 || n > kWbMost || (held != null && held.ContainsKey(id)) || WbHeld(s) != null) { sWbSeen.Remove(id); continue; }
                sWbSeen.TryGetValue(id, out seen);
                sWbSeen[id] = ++seen;
                if (seen < kWbPasses) continue;
                sWbSeen.Remove(id);
                PatchCounters()[kWbWould]++;
                if (!on) continue;
                for (; n > 0; n--) s.Autonomy.DecrementAutonomyDisabled();
                PatchCounters()[kWbWould + 1]++;
            }
        }

        static void CslTook(Sim s)
        {
            sCslAct = s == null ? null : s.CurrentInteraction;
            sCslSim = sCslAct == null ? null : s;
            sCslSince = -1L;
            sCslTold = false;
        }

        // the action that took the lock is over, and Create a Sim is not open. An unknown taker counts as busy.
        static bool CslLeft()
        {
            if (sCslAct == null || GameStates.NextInWorldStateId != InWorldState.SubState.LiveMode) return false;
            return sCslSim.HasBeenDestroyed || sCslSim.InteractionQueue == null || sCslSim.CurrentInteraction != sCslAct;
        }

        // asked every tick while somebody waits: is the lock still closed
        static bool CslClosed()
        {
            try
            {
                if (!(bool)sCslFlag.GetValue(null)) return false;
                if (!CslLeft()) { sCslSince = -1L; return true; }
                long now = SimClock.CurrentTicks;
                if (sCslSince < 0L || now < sCslSince) { sCslSince = now; return true; }
                if (now - sCslSince < SimClock.ConvertToTicks(kCslMinutes, TimeUnit.Minutes)) return true;
                return !CslOpen();
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kCslWould + 2]++; return false; }
        }

        static bool CslOpen()
        {
            if (!sCslTold) { sCslTold = true; PatchCounters()[kCslWould]++; }
            if (!ShortcutOn("caslockfree")) return false;
            GameStates.ReleaseInteractionStateChangeSemaphore();
            CslTook(null);
            PatchCounters()[kCslWould + 1]++;
            return true;
        }

        static void CslWorldQuit(object sender, EventArgs e)
        {
            try
            {
                if ((bool)sCslFlag.GetValue(null)) CslOpen();
                CslTook(null);
                sWbSeen.Clear();
            }
            catch (Exception) { PatchCounters()[kCslWould + 2]++; }
        }

        public class CasLockHook
        {
            // on an error CslClosed answers false and EA's own wait goes on
            public static bool WaitHook(Sim sim, ExitReason exitReasons)
            {
                while (CslClosed() && !sim.HasExitReason(exitReasons)) Simulator.Sleep(1u);
                bool took = WaitOrig(sim, exitReasons);
                if (took) CslTook(sim);
                return took;
            }
            public static bool WaitOrig(Sim sim, ExitReason exitReasons) { return false; }

            public static bool AnyHook()
            {
                while (CslClosed()) Simulator.Sleep(1u);
                bool took = AnyOrig();
                if (took) CslTook(null);
                return took;
            }
            public static bool AnyOrig() { return false; }
        }
    }
}
