using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.InteractionsShared;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.TuningValues;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12756 loyaldogcalm, ON. Three faults around the order of loyaldoglay (Batch591Logic.cs): a dog with the Loyal trait goes to lie down near its favourite Sim.
    //   1. The alarm of a lying posture can outlive it: PetHousePosture.GetTransition makes a posture only to ask it a question, and JumpOnObject forgets one when the jump
    //      fails. Each has armed the alarm, nobody ends it, and it rings on every 5 minutes, also in the saved game. With loyaldoglay every ring became an order with a
    //      player's priority, which broke off meals and play. Now a ring whose posture is over gives no order and is the last one; the two sources end their alarm at once.
    //   2. When there is no way to the favourite Sim, the same way was tried again after every lie-down. Now not for an hour, or until the Sim is in another room.
    // The hook sits in front of loyaldoglay's own. With that switch off nothing here acts.
    public static partial class Fixes
    {
        const int kLcal = 125080;  // would (off) / done (on) / errors / orders that found no way / alarms ended at their source
        const int kLcalNotes = 64;
        const float kLcalHours = 1f;
        const BindingFlags kLcalAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static readonly FieldInfo sLcalLast = typeof(PetSurfacePosture).GetField("LastSimToLayDownNear", kLcalAll), sLcalAlarm = typeof(PetSurfacePosture).GetField("mLoyalDogAlarmHandle", kLcalAll),
            sLcalJump = typeof(JumpOnObject).GetField("mSurfacePosture", kLcalAll), sLcalCount = typeof(AlarmManager).GetField("mAlarmCounter", kLcalAll), sLcalLot = typeof(AlarmManager).GetField("mLotId", kLcalAll),
            sLcalTimers = typeof(AlarmManager).GetField("mTimers", kLcalAll);
        static readonly Type sLcalTimer = typeof(AlarmManager).GetNestedType("Timer", kLcalAll);
        static readonly FieldInfo sLcalCall = sLcalTimer == null ? null : sLcalTimer.GetField("CallBack", kLcalAll);
        static readonly MethodInfo sLcalSelf = typeof(PetSurfacePosture).GetMethod("LoyalDogLayDownCallback", kLcalAll, null, Type.EmptyTypes, null);

        sealed class LcalNote
        {
            public InteractionInstance Order;  // the last order given for the favourite Sim
            public ulong Who, Lot;
            public int Room;
            public bool NoWay;
            public long At;
        }
        static readonly Dictionary<ulong, LcalNote> sLcalNotes = new Dictionary<ulong, LcalNote>();  // by dog; never saved

        static void ApplyCalmLoyal()
        {
            if (sLcalLast == null || sLcalAlarm == null || sLcalSelf == null) { AppliedLog().Add("loyaldogcalm: not found: PetSurfacePosture's alarm"); return; }
            Patch(typeof(PetSurfacePosture), "LoyalDogLayDownCallback", Type.EmptyTypes, typeof(LcalRingHook), "CallHook", "CallOrig");
            Patch(typeof(PetSurfacePosture.LayDownHere), "CreateAndRouteToJig", new Type[] { typeof(Vector3) }, typeof(LcalWayHook), "JigHook", "JigOrig");
            if (sLcalCount != null && sLcalLot != null && sLcalTimers != null && sLcalCall != null)
                Patch(typeof(PetHouse.PetHousePosture), "GetTransition", new Type[] { typeof(InteractionInstance) }, typeof(LcalHouseHook), "AskHook", "AskOrig");
            else AppliedLog().Add("loyaldogcalm: not found: AlarmManager's list, the alarm of a pet house ends at its next ring");
            if (sLcalJump != null) Patch(typeof(JumpOnObject), "Cleanup", Type.EmptyTypes, typeof(LcalJumpHook), "CleanupHook", "CleanupOrig");
            else AppliedLog().Add("loyaldogcalm: not found: JumpOnObject.mSurfacePosture, the alarm of a failed jump ends at its next ring");
            World.OnWorldLoadFinishedEventHandler -= LcalLoaded;
            World.OnWorldLoadFinishedEventHandler += LcalLoaded;
        }

        static void LcalLoaded(object sender, EventArgs e) { sLcalNotes.Clear(); }

        static void LcalError(Exception e)
        {
            if (PatchCounters()[kLcal + 2]++ < 5) DiagLine("loyaldogcalm: error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        static bool LcalActs() { return ShortcutOn("loyaldoglay"); }

        static bool LcalInChain(Sim dog, Posture p)
        {
            Posture q = dog.Posture;
            for (int i = 0; q != null && i < 20; i++)
            {
                if (q == p) return true;
                q = q.PreviousPosture;
            }
            return false;
        }

        // Is this posture one the dog is in, or the one it is just jumping into?
        static bool LcalInIt(Sim dog, Posture p)
        {
            if (LcalInChain(dog, p)) return true;
            if (sLcalJump == null || dog.InteractionQueue == null) return false;
            return LcalJumpsTo(dog.CurrentInteraction, p) || LcalJumpsTo(dog.InteractionQueue.TransitionInteraction, p);  // the second: a jump made only to get at another order
        }

        static bool LcalJumpsTo(InteractionInstance i, Posture p)
        {
            JumpOnObject jump = i as JumpOnObject;
            return jump != null && sLcalJump.GetValue(jump) == p;
        }

        static bool LcalTimely(long from)
        {
            long now = SimClock.CurrentTicks;
            return now >= from && now < from + SimClock.ConvertToTicks(kLcalHours, TimeUnit.Hours);
        }

        // Would this ring try a way again that has just failed?
        static bool LcalAgain(Sim dog, PetSurfacePosture p)
        {
            LcalNote n;
            if (sLcalNotes.Count == 0 || !sLcalNotes.TryGetValue(dog.ObjectId.Value, out n) || !n.NoWay) return false;
            Sim last = sLcalLast.GetValue(p) as Sim;
            if (last != null && last.RoomId == dog.RoomId) return false;
            Sim who = Relationship.GetBFFOrSimWithHighestLikingForPet(dog);
            if (who == null || who.LotCurrent == null || who.ObjectId.Value != n.Who || who.LotCurrent.LotId != n.Lot || who.RoomId != n.Room || !LcalTimely(n.At))
            {
                sLcalNotes.Remove(dog.ObjectId.Value);
                return false;
            }
            return dog.LotCurrent == who.LotCurrent && dog.RoomId != who.RoomId && !dog.InteractionQueue.HasInteractionOfType(PetSurfacePosture.LayDownHere.Singleton);
        }

        static InteractionInstance LcalOrder(Sim dog)
        {
            Type kind = PetSurfacePosture.LayDownHere.Singleton.GetType();
            foreach (InteractionInstance i in dog.InteractionQueue.InteractionList)
                if (i.InteractionDefinition != null && i.InteractionDefinition.GetType() == kind) return i;
            return null;
        }

        // True: this ring is dealt with, loyaldoglay and the game do not get it.
        static bool LcalBefore(PetSurfacePosture p)
        {
            try
            {
                Sim dog = p.Sim;
                if (dog == null || dog.HasBeenDestroyed) return false;
                bool on = ShortcutOn("loyaldogcalm");
                if (!LcalInIt(dog, p))
                {
                    if (!on) { PatchCounters()[kLcal]++; return false; }
                    PatchCounters()[kLcal + 1]++;
                    sLcalAlarm.SetValue(p, AlarmHandle.kInvalidHandle);  // it has just rung, and is not set again
                    return true;
                }
                if (!LcalAgain(dog, p)) return false;
                if (!on) { PatchCounters()[kLcal]++; return false; }
                sLcalAlarm.SetValue(p, dog.AddAlarm(TraitTuning.LoyalDogLayDownTimer, TimeUnit.Minutes, (AlarmTimerCallback)Fixes.Bind(typeof(AlarmTimerCallback), p, sLcalSelf), "loyal dog laydown alarm", AlarmType.AlwaysPersisted));
                PatchCounters()[kLcal + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { LcalError(e); return false; }
        }

        static bool LcalHasOrder(PetSurfacePosture p)
        {
            return p.Sim != null && p.Sim.InteractionQueue != null && LcalOrder(p.Sim) != null;
        }

        // After a ring that was let through: was an order given, and for whom?
        static void LcalAfter(PetSurfacePosture p)
        {
            try
            {
                Sim dog = p.Sim;
                if (dog == null || dog.HasBeenDestroyed || dog.InteractionQueue == null) return;
                InteractionInstance order = LcalOrder(dog);
                Sim who = sLcalLast.GetValue(p) as Sim;
                if (order == null || who == null || who.LotCurrent == null) return;
                if (sLcalNotes.Count >= kLcalNotes) sLcalNotes.Clear();
                LcalNote n = new LcalNote();
                n.Order = order; n.Who = who.ObjectId.Value; n.Lot = who.LotCurrent.LotId; n.Room = who.RoomId;
                sLcalNotes[dog.ObjectId.Value] = n;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { LcalError(e); }
        }

        public class LcalRingHook
        {
            public void CallHook()
            {
                if (!LcalActs()) { CallOrig(); return; }
                PetSurfacePosture p = (PetSurfacePosture)(object)this;
                if (LcalBefore(p)) return;
                bool had = LcalHasOrder(p);
                CallOrig();
                if (!had) LcalAfter(p);
            }
            public void CallOrig() { }  // receives loyaldoglay's hook, or the game's own body
        }

        // ---- the way ---------------------------------------------------------------------------------------------------------

        // No place by the favourite Sim, or no way to it. An order that was broken off for another reason says nothing about the way.
        static void LcalWayDone(InteractionInstance i, bool there)
        {
            try
            {
                Sim dog = i.InstanceActor;
                LcalNote n;
                if (sLcalNotes.Count == 0 || dog == null || !sLcalNotes.TryGetValue(dog.ObjectId.Value, out n) || n.Order != i) return;
                if (there) { sLcalNotes.Remove(dog.ObjectId.Value); return; }
                if (dog.HasBeenDestroyed || i.Cancelled || dog.HasExitReason() && !dog.HasExitReason(ExitReason.RouteFailed)) return;
                n.NoWay = true;
                n.At = SimClock.CurrentTicks;
                n.Order = null;
                PatchCounters()[kLcal + 3]++;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { LcalError(e); }
        }

        public class LcalWayHook
        {
            public PetSurfacePosture.PetSurfaceFloorJig JigHook(Vector3 layDownPosition)
            {
                PetSurfacePosture.PetSurfaceFloorJig jig = JigOrig(layDownPosition);  // walks; only the game's own types are kept over it
                LcalWayDone((InteractionInstance)(object)this, jig != null);
                return jig;
            }
            public PetSurfacePosture.PetSurfaceFloorJig JigOrig(Vector3 layDownPosition) { return null; }  // receives LayDownHere.CreateAndRouteToJig
        }

        // ---- the two sources -------------------------------------------------------------------------------------------------

        static bool LcalLoyal(Sim dog) { return dog != null && dog.TraitManager != null && dog.TraitManager.HasElement(TraitNames.LoyalPet); }

        static uint LcalAlarmsSoFar() { return AlarmManager.Global == null ? 0u : (uint)sLcalCount.GetValue(AlarmManager.Global); }

        // The posture an alarm belongs to, null when it is no alarm of a lying posture.
        static PetSurfacePosture LcalOwner(object timers)
        {
            IList list = timers as IList;
            if (list == null || list.Count == 0) return null;
            AlarmTimerCallback c = sLcalCall.GetValue(list[0]) as AlarmTimerCallback;
            return c == null ? null : c.Target as PetSurfacePosture;
        }

        // GetTransition does not wait, so the alarms set since it began are its own.
        static void LcalHouseDone(PetSurfacePosture p, uint before)
        {
            try
            {
                uint now = LcalAlarmsSoFar();
                if (now <= before || now - before > 8u) return;
                IDictionary timers = sLcalTimers.GetValue(AlarmManager.Global) as IDictionary;
                ulong lot = (ulong)sLcalLot.GetValue(AlarmManager.Global);
                for (uint id = before + 1u; id <= now; id++)
                {
                    AlarmHandle h = new AlarmHandle(lot, id);
                    PetSurfacePosture other = timers == null || !timers.Contains(h) ? null : LcalOwner(timers[h]);
                    if (other == null || other == p || other.Sim != p.Sim || LcalInIt(p.Sim, other)) continue;
                    LcalEnd(p.Sim, h);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { LcalError(e); }
        }

        static bool LcalEnd(Sim dog, AlarmHandle h)
        {
            if (!ShortcutOn("loyaldogcalm")) return false;  // counted when it rings
            dog.RemoveAlarm(h);
            PatchCounters()[kLcal + 4]++;
            return true;
        }

        public class LcalHouseHook
        {
            public InteractionInstance AskHook(InteractionInstance interaction)
            {
                PetSurfacePosture p = (PetSurfacePosture)(object)this;
                if (!LcalActs() || !LcalLoyal(p.Sim)) return AskOrig(interaction);
                uint before = LcalAlarmsSoFar();
                InteractionInstance next = AskOrig(interaction);
                LcalHouseDone(p, before);
                return next;
            }
            public InteractionInstance AskOrig(InteractionInstance interaction) { return null; }
        }

        static void LcalJumpDone(JumpOnObject jump)
        {
            try
            {
                Sim dog = jump.InstanceActor;
                PetSurfacePosture p = sLcalJump.GetValue(jump) as PetSurfacePosture;
                if (p == null || dog == null || dog.HasBeenDestroyed || !LcalActs()) return;
                AlarmHandle h = (AlarmHandle)sLcalAlarm.GetValue(p);
                if (h == AlarmHandle.kInvalidHandle || LcalInChain(dog, p)) return;  // in the chain: the jump went well
                if (LcalEnd(dog, h)) sLcalAlarm.SetValue(p, AlarmHandle.kInvalidHandle);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { LcalError(e); }
        }

        public class LcalJumpHook
        {
            public void CleanupHook()
            {
                CleanupOrig();
                LcalJumpDone((JumpOnObject)(object)this);
            }
            public void CleanupOrig() { }
        }
    }
}
