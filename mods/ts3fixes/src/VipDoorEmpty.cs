using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // vipdoorempty (tuning kVipDoorEmpty, ON by default, crash guard; docs/2806).
    //
    // [verified, decompiled] ResortFrontDesk.AskToCheckIn.Run, VIP branch: books the stay (ResortManager.CheckInSim for the
    // group), then ResortManager.UpdateVIPCheckIn makes the Sim the room's owner and drops the room's door ids whose door
    // object is gone, but (unlike RemoveDoorFromVIPRoom and RefreshVIPRooms) keeps the room when no door is left. Run then
    // takes the money, plays the talk, and reads FindVIPRoomData(group).DoorIds[0] to push the walk to the room door: with no
    // door left that throws ArgumentOutOfRange, so the check-in notice never shows (the stay is booked and paid). A door id goes
    // stale when a VIP door gets an ordinary lock (CommonDoor.LockDoor is offered on resort doors and only sets the lock type)
    // and is then deleted: OnHandToolDeleted / Dispose remove only doors still locked VIPRoom.
    // Fix: UpdateVIPCheckIn is wrapped to note (per script task) a room it left without doors; the next FindVIPRoomData(ulong)
    // for that room on the same task returns null, EA's own "no room data" answer at that site, so the walk push is skipped
    // and Run goes on to the notice. Nothing in the booking or the room data is changed.
    // Twin: SocialCallback.InviteToVIP (invite a guest to one's VIP room) reads the same DoorIds[0] as its last step, after the
    // guest is checked in and added; with the room's doors all gone the wrapper lets that one throw go (the step after it is
    // the door walk push, which needs a door). All Sims (crash guard).
    //
    // Counters: [30160] would (switch off at runtime: EA's throw kept), [30161] fixed (check-in walk push skipped), [30162]
    // errors, [30163] invite would, [30164] invite fixed, 30165-30169 spare. Check: VipDoorEmptyChecks.cs.
    public static partial class Fixes
    {
        const int kVdeWould = 30160, kVdeFixed = 30161, kVdeErrors = 30162, kVdeInvWould = 30163, kVdeInvFixed = 30164;

        // script task -> the VIP group UpdateVIPCheckIn left without doors on that task, and when (sim ticks)
        static readonly Dictionary<ulong, ulong> sVdeGroup = new Dictionary<ulong, ulong>();
        static readonly Dictionary<ulong, long> sVdeAt = new Dictionary<ulong, long>();

        static void ApplyVipDoorEmpty()
        {
            if (!ShortcutOn("vipdoorempty")) return;
            Patch(typeof(ResortManager), "UpdateVIPCheckIn", new Type[] { typeof(Sim), typeof(ulong), typeof(List<Sim>) }, typeof(VdeHook), "UpdHook", "UpdOrig");
            Patch(typeof(ResortManager), "FindVIPRoomData", new Type[] { typeof(ulong) }, typeof(VdeHook), "FindHook", "FindOrig");
            Patch(typeof(SocialCallback), "InviteToVIP", new Type[] { typeof(Sim), typeof(Sim), typeof(string), typeof(ActiveTopic), typeof(InteractionInstance) }, typeof(VdeInviteHook), "InvHook", "InvOrig");
        }

        // Pure (also used by the check): does FindVIPRoomData answer null? Only for the room noted on this task, still doorless,
        // noted within the window, with the switch on.
        internal static bool VdeNull(bool noted, bool sameGroup, int doors, long ageTicks, long windowTicks, bool on)
        {
            return noted && sameGroup && doors == 0 && ageTicks >= 0 && ageTicks <= windowTicks && on;
        }

        // Run's talk between UpdateVIPCheckIn and the read takes sim-minutes; an hour bounds a note left by a reset Run.
        static long VdeWindow() { return SimClock.ConvertToTicks(60f, TimeUnit.Minutes); }

        static ResortManager.VIPRoomData VdeRoom(ResortManager rm, ulong group)
        {
            if (rm == null || rm.VIPRooms == null) return null;
            foreach (ResortManager.VIPRoomData d in rm.VIPRooms) if (d != null && d.GroupId == group) return d;
            return null;
        }

        public class VdeHook
        {
            public void UpdHook(Sim sim, ulong vipGroupId, List<Sim> guestSims)
            {
                UpdOrig(sim, vipGroupId, guestSims);
                try
                {
                    ulong task = Simulator.CurrentTask.Value;
                    ResortManager.VIPRoomData d = VdeRoom((ResortManager)(object)this, vipGroupId);
                    if (d != null && d.DoorIds != null && d.DoorIds.Count == 0) { sVdeGroup[task] = vipGroupId; sVdeAt[task] = SimClock.CurrentTicks; }
                    else if (sVdeGroup.Count > 0) { sVdeGroup.Remove(task); sVdeAt.Remove(task); }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kVdeErrors]++; }
            }
            public void UpdOrig(Sim sim, ulong vipGroupId, List<Sim> guestSims) { } // receives ResortManager.UpdateVIPCheckIn's original body

            public ResortManager.VIPRoomData FindHook(ulong groupId)
            {
                ResortManager.VIPRoomData r = FindOrig(groupId);
                if (r == null || sVdeGroup.Count == 0) return r;
                int[] c = PatchCounters();
                try
                {
                    ulong task = Simulator.CurrentTask.Value;
                    ulong g;
                    if (!sVdeGroup.TryGetValue(task, out g)) return r;
                    long at = sVdeAt[task];
                    sVdeGroup.Remove(task); sVdeAt.Remove(task);
                    int doors = r.DoorIds == null ? -1 : r.DoorIds.Count;
                    long age = SimClock.CurrentTicks - at;
                    if (!VdeNull(true, g == groupId, doors, age, VdeWindow(), true)) return r;
                    if (!ShortcutOn("vipdoorempty")) { c[kVdeWould]++; return r; }
                    c[kVdeFixed]++;
                    return null;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kVdeErrors]++; }
                return r;
            }
            public ResortManager.VIPRoomData FindOrig(ulong groupId) { return null; } // receives ResortManager.FindVIPRoomData(ulong)'s original body
        }

        // EA's own room lookup in InviteToVIP (owner first, else a room the actor is a guest of): is it doorless?
        static bool VdeInviteEmpty(Sim actor, Sim target)
        {
            if (actor == null || target == null || !target.IsHuman || actor.SimDescription == null) return false;
            if (actor.LotCurrent == null || actor.LotCurrent.ResortManager == null) return false;
            ResortManager rm = actor.LotCurrent.ResortManager;
            ulong id = actor.SimDescription.SimDescriptionId;
            ResortManager.VIPRoomData d = rm.FindVIPRoomDataBySimId(id);
            if (d == null && rm.VIPRooms != null)
                foreach (ResortManager.VIPRoomData v in rm.VIPRooms) if (v != null && v.IsGuest(id)) { d = v; break; }
            return d != null && d.DoorIds != null && d.DoorIds.Count == 0;
        }

        public class VdeInviteHook
        {
            public static void InvHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                bool empty = false;
                try { empty = VdeInviteEmpty(actor, target); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kVdeErrors]++; }
                if (!empty) { InvOrig(actor, target, interaction, topic, i); return; }
                if (!ShortcutOn("vipdoorempty")) { PatchCounters()[kVdeInvWould]++; InvOrig(actor, target, interaction, topic, i); return; }
                try { InvOrig(actor, target, interaction, topic, i); }
                catch (ArgumentOutOfRangeException) { PatchCounters()[kVdeInvFixed]++; } // EA's DoorIds[0] on the doorless room, its last step
            }
            public static void InvOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { } // receives SocialCallback.InviteToVIP's original body
        }
    }
}
