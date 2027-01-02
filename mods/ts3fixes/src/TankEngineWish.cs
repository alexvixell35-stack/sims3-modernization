using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.DreamsAndPromises;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.CustomContent;

namespace Ts3Fixes
{
    // docs/12751, three switches, all ON by default. No tuning change, nothing new in a save.
    // enginegone: a firefighter keeps the number of the family's own fire engine for good. When that engine was sold or packed, leaving the job fails halfway:
    //   the old job is gone, the new one is never given. Here the number of a missing engine is forgotten first.
    //   ownenginedone (FireResponse.cs, another pull request) forgets it when a car is asked for; both may run, the second finds nothing to do.
    // tankonce: an aquarium sets its timers, sound and bubbles when it is made, and once more when it is unpacked. Here the first set is taken away before the second comes.
    //   Only the three timers stay doubled for good, they are saved. The first sound and bubbles have no owner any more and end at the next garbage collection
    //   (finalizers of Sound and VisualEffect); taking them away at once is tidying, and for the digital aquarium, which has no timers, it is all there is. A tank with two sets of timers in a save is put right when the town loads.
    //   The music box of the same kind belongs to the switch of KeptMore.cs in another pull request and is left alone.
    // barebackwish: the wish to ride bareback, when it names no horse, asks only for a grown horse in the family. Here it also asks what the wish with a named horse asks:
    //   a unicorn, or a rider who may ride bareback. The memory of a bareback ride asks the same question of the game and gets the game's answer.
    public static partial class Fixes
    {
        const int kTewEngine = 124880;  // leavings with a missing engine (off) / engine forgotten first (on) / errors
        const int kTewTank = 124890;  // things unpacked with a double set (off) / with one set (on) / errors / tanks of a save put right (on)
        const int kTewWish = 124900;  // wishes shown too early (off) / held back (on) / errors

        static readonly FieldInfo[] sTewTimerFields = new FieldInfo[] { typeof(FishTank).GetField("mFilthyFishShouldDieAlarm", kInstAll),
            typeof(FishTank).GetField("mHungryFishShouldDieAlarm", kInstAll), typeof(FishTank).GetField("mTankShouldBecomeMoreDirtyAlarm", kInstAll) };
        static readonly MethodInfo[] sTewTimerCalls = new MethodInfo[] { typeof(FishTank).GetMethod("OnFilthyFishShouldDie", kInstAll),
            typeof(FishTank).GetMethod("OnHungryFishShouldDie", kInstAll), typeof(FishTank).GetMethod("OnIncreaseDirtiness", kInstAll) };
        static readonly FieldInfo sTewSound = typeof(FishTank).GetField("mSoundLoop", kInstAll), sTewBubbles = typeof(FishTank).GetField("mVisualEffects", kInstAll);
        static readonly FieldInfo sTewDigital = typeof(DigitalFishTank).GetField("mVisualEffects", kInstAll);
        static readonly FieldInfo sTewOwners = typeof(AlarmManager).GetField("mGameObjectIndex", kInstAll), sTewTimers = typeof(AlarmManager).GetField("mTimers", kInstAll);

        static void ApplyTankEngineWish()
        {
            Type[] stream = new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamReader) };
            Patch(typeof(ActiveFireFighter), "LeaveJobNow", new Type[] { typeof(Career.LeaveJobReason) }, typeof(TewJobHook), "LeaveHook", "LeaveOrig");
            bool tank = sTewSound != null && sTewBubbles != null && sTewOwners != null && sTewTimers != null;
            for (int i = 0; i < 3; i++) tank &= sTewTimerFields[i] != null && sTewTimerCalls[i] != null;
            if (!tank) AppliedLog().Add("tankonce: not found: fields of FishTank or AlarmManager");
            else
            {
                Patch(typeof(FishTank), "ImportContent", stream, typeof(TewTankHook), "InHook", "InOrig");
                Patch(typeof(FishTank), "PostLoadFixup", Type.EmptyTypes, typeof(TewTankHook), "LoadHook", "LoadOrig");
            }
            if (sTewDigital == null) AppliedLog().Add("tankonce: not found: DigitalFishTank.mVisualEffects");
            else Patch(typeof(DigitalFishTank), "ImportContent", stream, typeof(TewDigitalHook), "InHook", "InOrig");
            Patch(typeof(DreamsAndPromisesDelegateFunctions), "HaveABarebackRideableHorseCheckFunction", new Type[] { typeof(ActiveDreamNode) }, typeof(TewWishHook), "WishHook", "WishOrig");
        }

        static void TewError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        // ---- enginegone ----

        static void TewForget(ActiveFireFighter job)
        {
            try
            {
                if (job.mEmergencyVehicleGuid == ObjectGuid.InvalidObjectGuid || job.OwnerSim == null || job.GetEmergencyVehicle() is FireEngine) return;
                if (!ShortcutOn("enginegone")) { PatchCounters()[kTewEngine]++; return; }
                job.mEmergencyVehicleGuid = ObjectGuid.InvalidObjectGuid;
                PatchCounters()[kTewEngine + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { TewError("enginegone", kTewEngine + 2, e); }
        }

        public class TewJobHook
        {
            public void LeaveHook(Career.LeaveJobReason reason) { TewForget((ActiveFireFighter)(object)this); LeaveOrig(reason); }
            public void LeaveOrig(Career.LeaveJobReason reason) { } // receives ActiveFireFighter.LeaveJobNow
        }

        // ---- tankonce ----

        // The timer lists that can hold a timer of this thing: its lot's and the town's.
        static List<AlarmManager> TewClocks(FishTank tank)
        {
            List<AlarmManager> r = new List<AlarmManager>();
            if (tank.LotCurrent != null && tank.LotCurrent.AlarmManager != null) r.Add(tank.LotCurrent.AlarmManager);
            if (AlarmManager.Global != null && !r.Contains(AlarmManager.Global)) r.Add(AlarmManager.Global);
            return r;
        }

        // Which of the three timers of the tank this is, -1 for any other. By the method it calls, not by its name: another fix may have replaced the method's body.
        static int TewKind(AlarmManager clocks, AlarmHandle h)
        {
            IDictionary timers = (IDictionary)sTewTimers.GetValue(clocks);
            if (!timers.Contains(h)) return -1;
            foreach (object t in (IEnumerable)timers[h])
            {
                Delegate call = t.GetType().GetField("CallBack", kInstAll).GetValue(t) as Delegate;
                if (call == null) continue;
                for (int i = 0; i < 3; i++) if (call.Method.MethodHandle.Value == sTewTimerCalls[i].MethodHandle.Value) return i;
            }
            return -1;
        }

        // The tank's timers of one kind, in the order they were set.
        static List<AlarmHandle> TewSet(AlarmManager clocks, FishTank tank, int kind)
        {
            List<AlarmHandle> all, r = new List<AlarmHandle>();
            if (!((Dictionary<IAlarmOwner, List<AlarmHandle>>)sTewOwners.GetValue(clocks)).TryGetValue(tank, out all)) return r;
            foreach (AlarmHandle h in all) if (TewKind(clocks, h) == kind) r.Add(h);
            return r;
        }

        static int TewCount(FishTank tank)
        {
            int n = 0;
            foreach (AlarmManager m in TewClocks(tank)) for (int k = 0; k < 3; k++) n += TewSet(m, tank, k).Count;
            return n;
        }

        // Before the unpacking sets everything again: the set from the making goes.
        static void TewTankFirst(FishTank tank)
        {
            try
            {
                if (TewCount(tank) == 0 && sTewSound.GetValue(tank) == null && sTewBubbles.GetValue(tank) == null) return;
                if (!ShortcutOn("tankonce")) { PatchCounters()[kTewTank]++; return; }
                foreach (AlarmManager m in TewClocks(tank))
                    for (int k = 0; k < 3; k++)
                        foreach (AlarmHandle h in TewSet(m, tank, k)) m.RemoveAlarm(h);
                foreach (FieldInfo f in sTewTimerFields) f.SetValue(tank, AlarmHandle.kInvalidHandle);
                ObjectSound sound = sTewSound.GetValue(tank) as ObjectSound;
                sTewSound.SetValue(tank, null);
                if (sound != null) sound.Dispose();
                TewDrop(sTewBubbles, tank);
                PatchCounters()[kTewTank + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { TewError("tankonce", kTewTank + 2, e); }
        }

        static void TewDrop(FieldInfo f, object thing)
        {
            VisualEffect v = f.GetValue(thing) as VisualEffect;
            f.SetValue(thing, null);
            if (v == null) return;
            v.Stop(VisualEffect.TransitionType.HardTransition);
            v.Dispose();
        }

        static void TewDigitalFirst(DigitalFishTank thing)
        {
            try
            {
                if (sTewDigital.GetValue(thing) == null) return;
                if (!ShortcutOn("tankonce")) { PatchCounters()[kTewTank]++; return; }
                TewDrop(sTewDigital, thing);
                PatchCounters()[kTewTank + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { TewError("tankonce", kTewTank + 2, e); }
        }

        // A tank of a save: of each kind the timer the tank knows stays, or the first one when it knows none of them.
        static void TewTankHeal(FishTank tank)
        {
            try
            {
                if (!ShortcutOn("tankonce")) return;
                bool healed = false;
                for (int k = 0; k < 3; k++)
                {
                    AlarmHandle own = (AlarmHandle)sTewTimerFields[k].GetValue(tank);
                    bool known = false, kept = false;
                    foreach (AlarmManager m in TewClocks(tank)) known |= TewSet(m, tank, k).Contains(own);
                    foreach (AlarmManager m in TewClocks(tank))
                        foreach (AlarmHandle h in TewSet(m, tank, k))
                        {
                            if (!kept && (!known || h == own)) { kept = true; if (!known) sTewTimerFields[k].SetValue(tank, h); continue; }
                            m.RemoveAlarm(h);
                            healed = true;
                        }
                }
                if (healed) PatchCounters()[kTewTank + 3]++;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { TewError("tankonce", kTewTank + 2, e); }
        }

        public class TewTankHook
        {
            public bool InHook(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamReader reader) { TewTankFirst((FishTank)(object)this); return InOrig(keys, ids, reader); }
            public bool InOrig(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamReader reader) { return false; } // receives FishTank.ImportContent
            public void LoadHook() { TewTankHeal((FishTank)(object)this); LoadOrig(); }
            public void LoadOrig() { } // receives FishTank.PostLoadFixup
        }
        public class TewDigitalHook
        {
            public bool InHook(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamReader reader) { TewDigitalFirst((DigitalFishTank)(object)this); return InOrig(keys, ids, reader); }
            public bool InOrig(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamReader reader) { return false; } // receives DigitalFishTank.ImportContent
        }

        // ---- barebackwish ----

        // Only a wish: the memory of the ride (LifeEventManager's private LifeEventActiveNode, a kind of ActiveDreamNode) is asked about a ride that has happened.
        static ActiveNodeBase.CheckResult TewWish(ActiveDreamNode wish, ActiveNodeBase.CheckResult said)
        {
            try
            {
                if (said != ActiveNodeBase.CheckResult.kBecomeActive || wish.GetType() != typeof(ActiveDreamNode) || wish.IsPromised || wish.Subject.mType != DreamNodePrimitive.InputSubjectType.None) return said;
                Sim owner = wish.Owner;
                if (RidingSkill.CanRideBareback(owner.SimDescription)) return said;
                foreach (Sim horse in owner.Household.GetSimsOfType(CASAGSAvailabilityFlags.HorseAdult | CASAGSAvailabilityFlags.HorseElder)) if (horse.IsUnicorn) return said;
                if (!ShortcutOn("barebackwish")) { PatchCounters()[kTewWish]++; return said; }
                PatchCounters()[kTewWish + 1]++;
                return ActiveNodeBase.CheckResult.kBecomeActiveButNonVisible;  // as the game does for a named horse
            }
            catch (ResetException) { throw; }
            catch (Exception e) { TewError("barebackwish", kTewWish + 2, e); return said; }
        }

        public class TewWishHook
        {
            public static ActiveNodeBase.CheckResult WishHook(ActiveDreamNode node) { return TewWish(node, WishOrig(node)); }
            public static ActiveNodeBase.CheckResult WishOrig(ActiveDreamNode node) { return ActiveNodeBase.CheckResult.kThrowAway; } // receives HaveABarebackRideableHorseCheckFunction
        }
    }
}
