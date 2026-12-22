using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Visa;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;

namespace Ts3Fixes
{
    // Leaving a trip early and coming home (docs/10702). Five switches, all ON by default. No tuning value changes, nothing new in the
    // save. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   earlybuffkeep [94060-94062] a Sim sent home early keeps the moodlets EA lets travel: curse, bite, mourning, ...
    //   dropoutclean  [94063-94065] a Sim who leaves university early keeps the promised wishes and does not stand unseen on the lot
    //   earlyonlyhome [94066-94068] if only early leavers come home, they are placed at home and the family's needs are set
    //   tripclockstamp [94069-94071] dates move from one world's clock to the other: relationships, photos, the imaginary friend's doll
    //   earlycutoff   [94072-94074] a Sim whose early departure is cut off before it left the family stays in the world
    public static partial class Fixes
    {
        const int kTrhBuffs = 94060, kTrhDrop = 94063, kTrhOnly = 94066, kTrhStamp = 94069, kTrhCut = 94072;

        const BindingFlags kTrhAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). TrhDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool TrhTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void TrhDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool TrhHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly Type sTrhVan = typeof(TravelUtil).GetNestedType("SitInMovingVanToTriggerTravelHome", kTrhAll), sTrhBye = typeof(GameStates).GetNestedType("PerformEarlyDepartureToHomeWorld", kTrhAll);
        static readonly FieldInfo sTrhTravel = typeof(GameStates).GetField("sTravelData", kTrhAll), sTrhCars = typeof(ReturnHomeBehaviorInHomeWorld).GetField("mCarTravelers", kTrhAll), sTrhEarly = typeof(ReturnHomeBehaviorInHomeWorld).GetField("mEarlyDepartureSims", kTrhAll),
            sTrhAlarm = typeof(ReturnHomeBehaviorInHomeWorld).GetField("mRideInCarAlarm", kTrhAll), sTrhBegan = typeof(LongTermRelationship).GetField("mWhenStateStarted", kTrhAll), sTrhNeglect = typeof(ImaginaryDoll).GetField("mStartTimeOfNeglect", kTrhAll);
        static readonly FieldInfo sTrhIds = sTrhTravel != null ? sTrhTravel.FieldType.GetField("mEarlyDepartureIds", kTrhAll) : null;
        static readonly MethodInfo sTrhReturn = typeof(ReturnHomeBehaviorInHomeWorld).GetMethod("TriggerReturnHomeSequence", kTrhAll, null, Type.EmptyTypes, null);
        static readonly string[] kTrhRecords = { "mSubjectRecords", "mCollectionRecords", "mStyleRecords", "mSizeRecords" };

        static void ApplyTripHome()
        {
            bool buffs = ShortcutOn("earlybuffkeep") && TrhHave("earlybuffkeep", sTrhIds, "GameStates.TravelData.mEarlyDepartureIds"), stamp = ShortcutOn("tripclockstamp");
            if (buffs || stamp) Patch(typeof(GameStates), "StoreHouseholdBuffsForTravel", new Type[] { typeof(Household) }, typeof(TrhStoreHook), "StoreHook", "StoreOrig");  // for earlybuffkeep
            if (ShortcutOn("dropoutclean") && TrhHave("dropoutclean", sTrhVan, "TravelUtil.SitInMovingVanToTriggerTravelHome"))
            {
                Patch(sTrhVan, "HandleEarlySingleDeparture", new Type[] { typeof(Sim) }, typeof(TrhDropHook), "LeaveHook", "LeaveOrig");
                Patch(sTrhVan, "Cleanup", Type.EmptyTypes, typeof(TrhVanHook), "CleanupHook", "CleanupOrig");
            }
            if (ShortcutOn("earlyonlyhome") && TrhHave("earlyonlyhome", sTrhCars, "ReturnHomeBehaviorInHomeWorld.mCarTravelers") && TrhHave("earlyonlyhome", sTrhEarly, "ReturnHomeBehaviorInHomeWorld.mEarlyDepartureSims")
                && TrhHave("earlyonlyhome", sTrhAlarm, "ReturnHomeBehaviorInHomeWorld.mRideInCarAlarm") && TrhHave("earlyonlyhome", sTrhReturn, "ReturnHomeBehaviorInHomeWorld.TriggerReturnHomeSequence"))
            {
                Patch(typeof(ReturnHomeBehaviorInHomeWorld), "SetupReturnHomeBehavior", new Type[] { typeof(List<SimDescription>), typeof(List<SimDescription>) }, typeof(TrhSetupHook), "SetupHook", "SetupOrig");
                Patch(typeof(ReturnHomeBehaviorInHomeWorld), "SetupReturnHomeInteractions", Type.EmptyTypes, typeof(TrhRideHook), "RideHook", "RideOrig");
            }
            if (stamp)
            {
                if (TrhHave("tripclockstamp", sTrhBegan, "LongTermRelationship.mWhenStateStarted")) Patch(typeof(Relationship), "CopyRelationship", new Type[] { typeof(Relationship) }, typeof(TrhCopyHook), "CopyHook", "CopyOrig");
                Patch(typeof(Photography), "ImportContent", new Type[] { typeof(IPropertyStreamReader) }, typeof(TrhPhotoHook), "ImportHook", "ImportOrig");
                if (TrhHave("tripclockstamp", sTrhNeglect, "ImaginaryDoll.mStartTimeOfNeglect"))
                    Patch(typeof(ImaginaryDoll), "ImportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamReader) }, typeof(TrhDollHook), "ImportHook", "ImportOrig");
            }
            if (ShortcutOn("earlycutoff") && TrhHave("earlycutoff", sTrhBye, "GameStates.PerformEarlyDepartureToHomeWorld"))
                Patch(sTrhBye, "Cleanup", Type.EmptyTypes, typeof(TrhCutHook), "CleanupHook", "CleanupOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // A date of the old world's clock, in ticks of the new one: the same time ago. 0 is "never".
        internal static long TrhShift(long date, long left, long now) { return date == 0 ? 0 : date + (now - left); }

        // The same for a day number, where less than 0 is "never".
        internal static int TrhShiftDay(int day, int left, int now) { return day < 0 || day + now - left < 0 ? -1 : day + now - left; }

        // Is the alarm that places people missing?
        internal static bool TrhOnlyEarly(int byCar, int early) { return byCar == 0 && early > 0; }

        // ---- earlybuffkeep, and the clock at the departure ----------------------------------------------------------------

        static bool sTrhLeft;      // a clock was read at this departure
        static long sTrhLeftAt;    // its ticks
        static int sTrhLeftDay;

        static List<ulong> TrhEarlyIds()
        {
            object t = sTrhTravel.GetValue(null);
            return t != null && GameStates.TravellingHome ? sTrhIds.GetValue(t) as List<ulong> : null;
        }

        // EA stores everybody's travelling moodlets once more at the end of the trip; for a Sim that left early that is an empty list,
        // because the first store took them off the Sim.
        public class TrhStoreHook
        {
            public static void StoreHook(Household household)
            {
                Dictionary<SimDescription, List<BuffInstance>> kept = new Dictionary<SimDescription, List<BuffInstance>>();
                try
                {
                    sTrhLeftAt = SimClock.CurrentTicks;
                    sTrhLeftDay = SimClock.ElapsedCalendarDays();
                    sTrhLeft = true;
                    List<ulong> early = TrhEarlyIds();
                    if (early != null && household != null)
                        foreach (Sim s in household.AllActors)
                            if (early.Contains(s.SimDescription.SimDescriptionId) && s.SimDescription.TravelBuffs != null && s.SimDescription.TravelBuffs.Count > 0) kept[s.SimDescription] = s.SimDescription.TravelBuffs;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTrhBuffs + 2]++; }
                StoreOrig(household);
                try
                {
                    foreach (KeyValuePair<SimDescription, List<BuffInstance>> k in kept)
                    {
                        if (!TrhTry("earlybuffkeep", kTrhBuffs)) continue;
                        List<BuffInstance> now = k.Key.TravelBuffs;
                        if (now != null) foreach (BuffInstance b in now) if (!k.Value.Exists(delegate(BuffInstance o) { return o.Guid == b.Guid; })) k.Value.Add(b);
                        k.Key.TravelBuffs = k.Value;  // with the time that was left when the Sim went: the clock stands still for it
                        TrhDone(k.Key.TravelBuffs.Count > 0, kTrhBuffs);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTrhBuffs + 2]++; }
            }
            public static void StoreOrig(Household household) { }
        }

        // ---- dropoutclean -----------------------------------------------------------------------------------------------

        static void TrhGone(Sim s)
        {
            s.RemoveFromWorld();
            if (Household.ActiveHousehold != null) foreach (Sim o in Household.ActiveHousehold.AllActors) if (o.MapTagManager != null) o.MapTagManager.RemoveTag(s);
        }

        public class TrhDropHook
        {
            public bool LeaveHook(Sim sim)
            {
                bool wishes = false, fix = false;
                try
                {
                    wishes = sim != null && sim.DreamsAndPromisesManager != null;
                    if (wishes && ShortcutOn("dropoutclean")) { sim.SimDescription.DnPExportData = new DnPExportData(sim.SimDescription); fix = true; }  // as the World Adventures way home does
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTrhDrop + 2]++; }
                bool left = LeaveOrig(sim);
                try
                {
                    if (!left) { if (fix) sim.SimDescription.DnPExportData = null; return left; }  // nobody left early
                    if (!TrhTry("dropoutclean", kTrhDrop)) return left;
                    Sim driver = ((InteractionInstance)(object)this).InstanceActor;
                    if (sim != driver) TrhGone(sim);  // the driver goes in the order's Cleanup, after its last step
                    TrhDone(!wishes || sim.SimDescription.DnPExportData != null, kTrhDrop);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTrhDrop + 2]++; }
                return left;
            }
            public bool LeaveOrig(Sim sim) { return false; }
        }

        public class TrhVanHook
        {
            public void CleanupHook()
            {
                CleanupOrig();
                try
                {
                    Sim s = ((InteractionInstance)(object)this).InstanceActor;
                    if (s != null && ShortcutOn("dropoutclean") && !GameStates.TravellingHome && GameStates.IsEarlyDepartureSim(s.SimDescription.SimDescriptionId) && s.Household != Household.ActiveHousehold) TrhGone(s);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTrhDrop + 2]++; }
            }
            public void CleanupOrig() { }
        }

        // ---- earlyonlyhome ----------------------------------------------------------------------------------------------

        public class TrhSetupHook
        {
            public static void SetupHook(List<SimDescription> carTravelers, List<SimDescription> earlyDepartureSims)
            {
                SetupOrig(carTravelers, earlyDepartureSims);
                try
                {
                    if (!TrhOnlyEarly(carTravelers != null ? carTravelers.Count : 0, earlyDepartureSims != null ? earlyDepartureSims.Count : 0) || (AlarmHandle)sTrhAlarm.GetValue(null) != AlarmHandle.kInvalidHandle || !TrhTry("earlyonlyhome", kTrhOnly)) return;
                    sTrhCars.SetValue(null, new List<SimDescription>());
                    sTrhEarly.SetValue(null, earlyDepartureSims);
                    AlarmHandle h = AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, (AlarmTimerCallback)Delegate.CreateDelegate(typeof(AlarmTimerCallback), sTrhReturn), "Travelers return home", AlarmType.AlwaysPersisted, earlyDepartureSims[0]);  // EA's alarm and EA's method
                    sTrhAlarm.SetValue(null, h);
                    TrhDone(h != AlarmHandle.kInvalidHandle, kTrhOnly);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTrhOnly + 2]++; }
            }
            public static void SetupOrig(List<SimDescription> carTravelers, List<SimDescription> earlyDepartureSims) { }
        }

        public class TrhRideHook
        {
            public static void RideHook()
            {
                ICollection cars = sTrhCars.GetValue(null) as ICollection;
                if (cars != null && cars.Count == 0) return;  // nobody rides: EA's body needs a first Sim
                RideOrig();
            }
            public static void RideOrig() { }
        }

        // ---- tripclockstamp ---------------------------------------------------------------------------------------------

        // Inside a world switch only: the same import code also runs for households from the library.
        static bool TrhCrossed() { return sTrhLeft && GameStates.IsTravelling && SimClock.CurrentTicks != sTrhLeftAt; }

        public class TrhCopyHook
        {
            public void CopyHook(Relationship relationship)
            {
                CopyOrig(relationship);
                try
                {
                    if (relationship == null || !TrhCrossed() || !TrhTry("tripclockstamp", kTrhStamp)) return;
                    Relationship r = (Relationship)(object)this;
                    // EA copies the state but not its date; the other world's relationship object still has it
                    sTrhBegan.SetValue(r.LTR, new DateAndTime(TrhShift(relationship.LTR.WhenStateStarted.Ticks, sTrhLeftAt, SimClock.CurrentTicks)));
                    r.LastDayFlirty = TrhShiftDay(relationship.LastDayFlirty, sTrhLeftDay, SimClock.ElapsedCalendarDays());
                    TrhDone(true, kTrhStamp);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTrhStamp + 2]++; }
            }
            public void CopyOrig(Relationship relationship) { }
        }

        public class TrhPhotoHook
        {
            public bool ImportHook(IPropertyStreamReader reader)
            {
                bool ok = ImportOrig(reader);
                try { if (TrhCrossed()) TrhPhotos(this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTrhStamp + 2]++; }
                return ok;
            }
            public bool ImportOrig(IPropertyStreamReader reader) { return false; }
        }

        static void TrhPhotos(object skill)
        {
            bool any = false;
            foreach (string f in kTrhRecords)
            {
                FieldInfo d = typeof(Photography).GetField(f, kTrhAll);
                IDictionary all = d != null ? d.GetValue(skill) as IDictionary : null;
                if (all == null) continue;
                foreach (object rec in all.Values)
                {
                    FieldInfo t = rec != null ? rec.GetType().GetField("mLastCaptured", kTrhAll) : null;
                    if (t == null) continue;
                    if (!any && !TrhTry("tripclockstamp", kTrhStamp)) return;
                    any = true;
                    t.SetValue(rec, new DateAndTime(TrhShift(((DateAndTime)t.GetValue(rec)).Ticks, sTrhLeftAt, SimClock.CurrentTicks)));
                }
            }
            if (any) TrhDone(true, kTrhStamp);
        }

        public class TrhDollHook
        {
            public bool ImportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader)
            {
                bool ok = ImportOrig(resKeyTable, objIdTable, reader);
                try
                {
                    long at = ((DateAndTime)sTrhNeglect.GetValue(this)).Ticks;
                    if (at != 0 && TrhCrossed() && TrhTry("tripclockstamp", kTrhStamp))
                    {
                        sTrhNeglect.SetValue(this, new DateAndTime(TrhShift(at, sTrhLeftAt, SimClock.CurrentTicks)));
                        TrhDone(true, kTrhStamp);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTrhStamp + 2]++; }
                return ok;
            }
            public bool ImportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader) { return false; }
        }

        // ---- earlycutoff ------------------------------------------------------------------------------------------------

        public class TrhCutHook
        {
            public void CleanupHook()
            {
                CleanupOrig();
                try
                {
                    Sim s = ((InteractionInstance)(object)this).InstanceActor;
                    if (s == null || s.HasBeenDestroyed || GameStates.IsTravelling || GameStates.TravellingHome || s.Household == null || s.Household != Household.ActiveHousehold) return;  // it left, or everybody goes home
                    if (!TrhTry("earlycutoff", kTrhCut)) return;
                    List<Sim> early = GameStates.GetEarlyDepartureSims();
                    if (early != null) early.Remove(s);  // it would be added to the family a second time at the end of the trip
                    s.AddToWorld();
                    s.SetOpacity(1f, 0f);
                    TrhDone(s.InWorld, kTrhCut);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTrhCut + 2]++; }
            }
            public void CleanupOrig() { }
        }
    }
}
