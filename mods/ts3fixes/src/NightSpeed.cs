using System;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.InteractionsShared;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;
using AlarmClock = Sims3.Gameplay.Objects.Electronics.AlarmClock;
using GameSpeed = Sims3.SimIFace.Gameflow.GameSpeed;
using Gameflow = Sims3.Gameplay.Gameflow;

namespace Ts3Fixes
{
    // The night of the played family (docs/12305). No tuning value changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   autospeedswitch [116553-116555] ON:  the automatic night speed belongs to the family that is played now (switch of the family, load)
    //   alarmpartner    [116556-116558] OFF: the clock of a Sim who is up and at home doesn't wake the others in its room
    public static partial class Fixes
    {
        const int kNgtSpeed = 116553, kNgtClock = 116556;
        const BindingFlags kNgtAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static readonly FieldInfo sNgtFlag = typeof(LotManager).GetField("sAutoGameSpeedEnabled", kNgtAll);
        static readonly FieldInfo sNgtHousehold = typeof(PlumbBob).GetField("sCurrentNonNullHousehold", kNgtAll);
        static readonly FieldInfo sNgtResume = typeof(Gameflow).GetField("mGameSpeedNonPaused", kNgtAll);
        static readonly FieldInfo sNgtLocked = typeof(Gameflow).GetField("mGameSpeedSaved", kNgtAll);
        static readonly Type sNgtWakeUp = NgtWakeUp();
        static readonly FieldInfo sNgtSim = sNgtWakeUp == null ? null : sNgtWakeUp.GetField("mSim", kNgtAll);

        static bool sNgtRaised;       // the speed is 3 because EA raised it, and the player has not chosen a speed since; cleared at world load
        static string sNgtLoad;       // what the last load with a leftover flag did, for the check; null: none was left over
        static ObjectGuid sNgtRinger; // the Sim whose alarm rang last; an id, no reference; cleared at world load

        static Type NgtWakeUp()
        {
            Type set = typeof(AlarmClock).GetNestedType("SetAlarmClock", kNgtAll);
            return set == null ? null : set.GetNestedType("AlarmWakeUp", kNgtAll);
        }

        // From Apply, not ApplyTuned: EA sets the game speed before app startup is over, and Patch refuses a method that is
        // compiled by then (seen in game). The other hooks go in from ApplyTuned.
        static void ApplyNightSpeedSet()
        {
            Patch(typeof(Gameflow), "SetGameSpeed", new Type[] { typeof(GameSpeed), typeof(Gameflow.SetGameSpeedContext) }, typeof(NgtSpeedHook), "SpeedHook", "SpeedOrig");
        }

        static void ApplyNightSpeed()
        {
            if (sNgtFlag == null || sNgtHousehold == null || sNgtResume == null || sNgtLocked == null) AppliedLog().Add("autospeedswitch: not found: a field of LotManager, PlumbBob or Gameflow");
            else
            {
                Patch(typeof(PlumbBob), "CheckForChangeInActiveHousehold", new Type[] { typeof(Household), typeof(bool) }, typeof(NgtFamilyHook), "FamilyHook", "FamilyOrig");
            }
            Patch(typeof(LotManager), "PostWorldLoad", Type.EmptyTypes, typeof(NgtLoadHook), "LoadHook", "LoadOrig");
            if (sNgtSim == null) AppliedLog().Add("alarmpartner: not found: AlarmClock.AlarmWakeUp.mSim");
            else
            {
                Patch(sNgtWakeUp, "AlarmWakeUpCallback", Type.EmptyTypes, typeof(NgtRingHook), "RingHook", "RingOrig");
                Patch(typeof(ReactToDisturbance), "NoiseBroadcastCallback", new Type[] { typeof(Sim), typeof(GameObject), typeof(bool), typeof(Origin), typeof(bool) }, typeof(NgtNoiseHook), "NoiseHook", "NoiseOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Is the speed EA's raise? raise: this call is the raise. User: the player chose it, except for Pause, which only stops and goes on.
        internal static bool NgtRaised(bool was, bool user, bool raise, GameSpeed asked, GameSpeed after)
        {
            if (user && asked != GameSpeed.Pause) return false;
            if (after == GameSpeed.Pause) return was;
            return after == GameSpeed.Triple && (was || raise);
        }

        // Can this call be the raise? Other code asks for speed 3 only to put it back. Out of a pause at speed 3 it is the speed from before.
        internal static bool NgtRaises(bool gameplay, bool flag, GameSpeed asked, GameSpeed before, GameSpeed resume)
        {
            return gameplay && !flag && asked == GameSpeed.Triple && before != GameSpeed.Triple && !(before == GameSpeed.Pause && resume == GameSpeed.Triple);
        }

        // The flag of the family before is left over when somebody of the new one is awake.
        internal static bool NgtLeftOver(bool changed, bool flag, bool allAsleep) { return changed && flag && !allAsleep; }

        // Does this clock leave the sleeper alone? Its owner is up and at home; asleep elsewhere or away, the room wakes as EA has it.
        internal static bool NgtSpares(bool sleeper, bool ownerSleeps, bool ownerHome) { return sleeper && !ownerSleeps && ownerHome; }

        // ---- autospeedswitch ---------------------------------------------------------------------------------------------

        // EA's test in LotManager.SetAutoGameSpeed: everybody sleeps, or is at work or school. No home: EA never speeds up.
        static bool NgtAllAsleep(Household h)
        {
            if (h.LotHome == null) return false;
            foreach (Sim s in h.AllActors)
                if ((!(s.CurrentInteraction is IAutoGameSpeedRabbitHoleInteraction) || !(s.Posture is InRabbitHolePosture)) && !Household.RoommateManager.IsNPCRoommate(s) && !s.IsSleeping) return false;
            return true;
        }

        // EA's raise ends with the family it was for. In pause, or while a window holds the clock, only the speed that comes afterwards changes.
        static void NgtEndRaise()
        {
            if (!sNgtRaised) return;
            sNgtRaised = false;
            GameSpeed now = Gameflow.CurrentGameSpeed;
            if (Gameflow.GameSpeedLocked)
            {
                GameSpeed held = (GameSpeed)sNgtLocked.GetValue(null);
                if (held == GameSpeed.Triple) { sNgtLocked.SetValue(null, GameSpeed.Normal); return; }
                now = held;
            }
            if (now == GameSpeed.Pause) { if ((GameSpeed)sNgtResume.GetValue(null) == GameSpeed.Triple) sNgtResume.SetValue(null, GameSpeed.Normal); }
            else if (now == GameSpeed.Triple) Gameflow.SetGameSpeed(GameSpeed.Normal, Gameflow.SetGameSpeedContext.Gameplay);  // as EA when somebody wakes
        }

        // LotManager.SetAutoGameSpeed asks for speed 3 with the whole family asleep, before it sets the flag.
        static bool NgtIsRaise(GameSpeed asked, Gameflow.SetGameSpeedContext context)
        {
            if (asked != GameSpeed.Triple || context != Gameflow.SetGameSpeedContext.Gameplay || sNgtFlag == null || sNgtResume == null) return false;
            try
            {
                if (!NgtRaises(true, (bool)sNgtFlag.GetValue(null), asked, Gameflow.CurrentGameSpeed, (GameSpeed)sNgtResume.GetValue(null))) return false;
                Sim s = PlumbBob.SelectedActor;
                return s != null && s.Household != null && NgtAllAsleep(s.Household);
            }
            catch (Exception) { PatchCounters()[kNgtSpeed + 2]++; return false; }
        }

        public class NgtSpeedHook
        {
            public static void SpeedHook(GameSpeed requestedSpeed, Gameflow.SetGameSpeedContext setGameSpeedContext)
            {
                bool raise = NgtIsRaise(requestedSpeed, setGameSpeedContext);
                SpeedOrig(requestedSpeed, setGameSpeedContext);
                sNgtRaised = NgtRaised(sNgtRaised, setGameSpeedContext == Gameflow.SetGameSpeedContext.User, raise, requestedSpeed, Gameflow.CurrentGameSpeed);
            }
            public static void SpeedOrig(GameSpeed requestedSpeed, Gameflow.SetGameSpeedContext setGameSpeedContext) { }
        }

        public class NgtFamilyHook
        {
            public static void FamilyHook(Household newHousehold, bool bForce)
            {
                bool changed = newHousehold != null && (Household)sNgtHousehold.GetValue(null) != newHousehold;
                FamilyOrig(newHousehold, bForce);
                if (!changed) return;
                try
                {
                    if (!NgtLeftOver(true, (bool)sNgtFlag.GetValue(null), NgtAllAsleep(newHousehold))) return;
                    if (!ShortcutOn("autospeedswitch")) { PatchCounters()[kNgtSpeed]++; return; }
                    sNgtFlag.SetValue(null, false);
                    NgtEndRaise();
                    PatchCounters()[kNgtSpeed + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kNgtSpeed + 2]++; }
            }
            public static void FamilyOrig(Household newHousehold, bool bForce) { }
        }

        // The flag is not saved and not cleared, so the family of the save loaded before would leave it to this one: awake, EA would put the
        // saved speed to 1; asleep, its night would not speed up. Only the flag is cleared, the rest is EA's.
        public class NgtLoadHook
        {
            public static void LoadHook()
            {
                sNgtRaised = false;
                sNgtRinger = ObjectGuid.InvalidObjectGuid;
                sNgtLoad = null;
                bool stale = false, on = ShortcutOn("autospeedswitch");
                GameSpeed saved = Gameflow.sPersistedGameSpeed;
                try
                {
                    stale = sNgtFlag != null && (bool)sNgtFlag.GetValue(null);
                    if (stale && on) sNgtFlag.SetValue(null, false);
                    if (stale) PatchCounters()[on ? kNgtSpeed + 1 : kNgtSpeed]++;
                }
                catch (Exception) { PatchCounters()[kNgtSpeed + 2]++; }
                LoadOrig();
                if (saved == GameSpeed.Triple) sNgtRaised = false;  // speed 3 was saved: whose choice it was is not known
                if (!stale) return;
                sNgtLoad = NgtLoadLine(on, saved, Gameflow.sPersistedGameSpeed);
                DiagLine(sNgtLoad);
            }
            public static void LoadOrig() { }
        }

        // ---- alarmpartner ------------------------------------------------------------------------------------------------

        // The callback knows whose alarm it is, the disturbance only the clock. The id stays after the call: alarmmodernwake (docs/9900)
        // wakes the room of a modern clock after EA's callback, through the same disturbance.
        public class NgtRingHook
        {
            public void RingHook()
            {
                Sim s = sNgtSim.GetValue(this) as Sim;
                sNgtRinger = s == null ? ObjectGuid.InvalidObjectGuid : s.ObjectId;
                RingOrig();
            }
            public void RingOrig() { }
        }

        static bool NgtLeaveAsleep(Sim sleeper, GameObject noise)
        {
            AlarmClock clock = noise as AlarmClock;
            Sim owner = clock == null || sleeper == null ? null : GameObject.GetObject<Sim>(sNgtRinger);
            if (owner == null || owner == sleeper || owner.HasBeenDestroyed) return false;
            if (!NgtSpares(sleeper.IsSleeping, owner.IsSleeping, owner.LotCurrent != null && owner.LotCurrent == clock.LotCurrent)) return false;
            if (!ShortcutOn("alarmpartner")) { PatchCounters()[kNgtClock]++; return false; }
            PatchCounters()[kNgtClock + 1]++;
            return true;
        }

        public class NgtNoiseHook
        {
            public static void NoiseHook(Sim s, GameObject broadcastingObject, bool isFirstTime, Origin origin, bool isCryingBabyBuffInfinite)
            {
                if (origin == Origin.FromAlarmClock)
                {
                    try { if (NgtLeaveAsleep(s, broadcastingObject)) return; }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kNgtClock + 2]++; }
                }
                NoiseOrig(s, broadcastingObject, isFirstTime, origin, isCryingBabyBuffInfinite);
            }
            public static void NoiseOrig(Sim s, GameObject broadcastingObject, bool isFirstTime, Origin origin, bool isCryingBabyBuffInfinite) { }
        }
    }
}
