using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // swingcryalarm / cryroomdrop (tunings kSwingCryAlarm / kCryRoomDrop, ON by default; docs/4101). EA bug fixes in the
    // baby and toddler crying alarm.
    //
    // [verified, decompiled] IdleManager keeps a bit set of crying causes: Lot causes (Smelly, Hungry, Energy, Social) and
    // Room causes (the four *Warning bits). StartCrying arms ONE repeating alarm on the Sim (Sim.CryingAlarm): "Crying Baby
    // in Lot" (Sim.CryingBabyInLot, the whole lot hears it) when the first Lot cause comes, else "Crying Baby in Room"
    // (Sim.CryingBabyInRoom, a short TimedCry) when the first Room cause comes. StopCrying clears the bit and touches the
    // alarm only when no cause is left.
    //   cryroomdrop: when the last Lot cause clears while a Room cause is still set (the baby is fed out of Starving but is
    //     still Hungry-warning, Smelly-warning ...), the Lot alarm stays, so the whole lot keeps the crying disturbance every
    //     15 sim-minutes instead of the room-level cry StartCrying would have armed for the same causes. Fix: after EA's
    //     StopCrying, the alarm is rebuilt from the causes left, the way StartCrying arms it from none.
    //   swingcryalarm: the store baby swing (BabySwing+InSwingPosture.StartGenericCrying, nauseous baby) sets Hungry and
    //     StolenCandy and replaces Sim.CryingAlarm with its own "Crying Baby in Baby Swing" alarm, whose pulse clears Hungry,
    //     calls CryingBabyInLot and sets Hungry again. StopChildCrying (posture exit, nausea gone) stops StolenCandy and
    //     Hungry only; with any other cause still set (normal for a crying baby) causes never reach none, the swing alarm
    //     survives the exit and puts Hungry back every 15 sim-minutes, so the baby cries lot-wide until it is reset or ages
    //     up. Fix: after EA's StopChildCrying, when causes are left and an alarm is still armed, the alarm is rebuilt from
    //     the causes left (EA's own Lot or Room alarm), so the swing's Hungry pulse ends.
    // Both use one helper (CryRebuild). No teleport, fake or save change (alarms are DeleteOnReset), so they apply to every
    // Sim (docs/1024).
    //
    // Counters: [38210] lot alarm dropped to room (cryroomdrop), [38211] swing alarm replaced (swingcryalarm), [38212] would
    // (cryroomdrop off), [38213] would (swingcryalarm off), [38214] errors.
    // Check: BabyCryChecks.cs.
    public static partial class Fixes
    {
        const int kBcyRoom = 38210, kBcySwing = 38211, kBcyWouldRoom = 38212, kBcyWouldSwing = 38213, kBcyErrors = 38214;
        const IdleManager.CryingReasons kBcyLot = IdleManager.CryingReasons.CryingForLot, kBcyRoomBits = IdleManager.CryingReasons.CryingForRoom;
        static readonly FieldInfo sBcySim = typeof(IdleManager).GetField("mSim", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        static void ApplyBabyCry()
        {
            if (ShortcutOn("cryroomdrop"))
            {
                if (sBcySim == null) AppliedLog().Add("cryroomdrop: IdleManager.mSim not found, not patched");
                else Patch(typeof(IdleManager), "StopCrying", new Type[] { typeof(IdleManager.CryingReasons) }, typeof(BcyStopHook), "StopHook", "StopOrig");
            }
            if (ShortcutOn("swingcryalarm"))
                Patch(typeof(BabySwing.InSwingPosture), "StopChildCrying", Type.EmptyTypes, typeof(BcySwingHook), "StopHook", "StopOrig");
        }

        // Pure (also used by the check): the alarm StartCrying arms for these causes from none. 0 none, 1 Lot, 2 Room.
        internal static int BcyAlarmFor(IdleManager.CryingReasons causes)
        {
            if ((causes & kBcyLot) != 0) return 1;
            if ((causes & kBcyRoomBits) != 0) return 2;
            return 0;
        }

        // Pure: did StopCrying just drop the last Lot cause with a Room cause left?
        internal static bool BcyDroppedToRoom(IdleManager.CryingReasons before, IdleManager.CryingReasons after)
        {
            return (before & kBcyLot) != 0 && BcyAlarmFor(after) == 2;
        }

        // EA's StartCrying arming, from the causes left: the old alarm goes, EA's Lot or Room alarm comes (no extra pulse now).
        static void CryRebuild(Sim s, IdleManager.CryingReasons causes)
        {
            if (s.CryingAlarm != AlarmHandle.kInvalidHandle) { s.RemoveAlarm(s.CryingAlarm); s.CryingAlarm = AlarmHandle.kInvalidHandle; }
            int k = BcyAlarmFor(causes);
            if (k == 1)
                s.CryingAlarm = s.AddAlarmRepeating(Sim.CryingBabyPulseTime, TimeUnit.Minutes, s.CryingBabyInLot, Sim.CryingBabyPulseTime, TimeUnit.Minutes, "Crying Baby in Lot", AlarmType.DeleteOnReset);
            else if (k == 2)
            {
                // a Room-only cry never set the "Cry" idle parameter in StartCrying; the Lot cry that set it is over
                if (s.Standing != null && s.Standing.CurrentStateMachine != null) s.Standing.CurrentStateMachine.SetParameter("Cry", YesOrNo.no);
                if (s.Posture != null && s.Posture.CurrentStateMachine != null) s.Posture.CurrentStateMachine.SetParameter("Cry", YesOrNo.no);
                s.CryingAlarm = s.AddAlarmRepeating(Sim.CryingBabyPulseTime, TimeUnit.Minutes, s.CryingBabyInRoom, Sim.CryingBabyPulseTime, TimeUnit.Minutes, "Crying Baby in Room", AlarmType.DeleteOnReset);
            }
        }

        public class BcyStopHook
        {
            public void StopHook(IdleManager.CryingReasons reason)
            {
                IdleManager im = (IdleManager)(object)this;
                IdleManager.CryingReasons before = im.cryingCauses;
                StopOrig(reason);
                int[] c = PatchCounters();
                try
                {
                    IdleManager.CryingReasons after = im.cryingCauses;
                    if (!BcyDroppedToRoom(before, after)) return;
                    Sim s = sBcySim.GetValue(im) as Sim;
                    if (s == null || s.HasBeenDestroyed || s.CryingAlarm == AlarmHandle.kInvalidHandle) return;
                    if (!ShortcutOn("cryroomdrop")) { c[kBcyWouldRoom]++; return; }
                    CryRebuild(s, after);
                    c[kBcyRoom]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kBcyErrors]++; }
            }
            public void StopOrig(IdleManager.CryingReasons reason) { } // receives IdleManager.StopCrying's original body
        }

        public class BcySwingHook
        {
            public void StopHook()
            {
                BabySwing.InSwingPosture p = (BabySwing.InSwingPosture)(object)this;
                StopOrig();
                int[] c = PatchCounters();
                try
                {
                    Sim s = p.Child;
                    if (s == null || s.HasBeenDestroyed || s.IdleManager == null) return;
                    IdleManager.CryingReasons left = s.IdleManager.cryingCauses;
                    if (left == IdleManager.CryingReasons.None || s.CryingAlarm == AlarmHandle.kInvalidHandle) return;
                    if (!ShortcutOn("swingcryalarm")) { c[kBcyWouldSwing]++; return; }
                    CryRebuild(s, left);
                    c[kBcySwing]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kBcyErrors]++; }
            }
            public void StopOrig() { } // receives BabySwing+InSwingPosture.StopChildCrying's original body
        }
    }
}
