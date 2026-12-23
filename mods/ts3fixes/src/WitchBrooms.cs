using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Six broom fixes (docs/6200), each behind its own switch, all ON by default (EA bug fixes) [verified, decompiled]:
    //
    // broomstandlink (kBroomStandLink): cars, bikes and boats are found through what stands in the slot, a broom only through
    //   BroomStand.mReservedBroom. Placing or moving a lot, and a shipped world, rebuild script objects without that field
    //   (ExportContent / ImportContent do not carry it). ParkingSpace, BikeRack and MooringPost repair theirs in PostWorldLoadFixup;
    //   BroomStand has none. A destroyed broom also stays in the field and blocks the stand. Fix: the link is taken from the slot
    //   at world load, before EA looks for a parked vehicle, and before a broom parks. Counters [51000] would, [51001] fixed, [51002] errors.
    // arenabroomowner (kArenaBroomOwner): MagicBroomArena.GetMagicBroomToUse skips a broom another Sim reserved when it is in the
    //   inventory, not when it is on the lot. While a visitor rides it, its owner cannot use it (InUse), so she leaves another
    //   way and drops the reservation. Fix: EA's own test for brooms on the lot. Counters [51003] / [51004] / [51005].
    // arenatipowner (kArenaTipOwner): RideBroomArena.Cleanup calls StopTipping for a ride that never started too, and StopTipping
    //   destroys the arena's tip jar whoever performs. Fix: a ride that is not the one running leaves the show alone. Counters [51006] / [51007] / [51008].
    // arenaswitchwatch (kArenaSwitchWatch): Run names the performer of a stunt ride, SetRideType does not, so after a switch from
    //   Joy Ride (or from tips) to Stunt Ride nobody can watch. Fix: the rider becomes the performer. Counters [51009] / [51010] / [51011].
    // broomlotcount (kBroomLotCount): MagicBroom.OnRouteFinished counts the destination as a visited lot for a flight that failed
    //   or was cancelled, and a null lot breaks BroomRidingSkill.ExportContent. Fix: count only when EA's own GetLotToParkAt says
    //   the broom arrived on a lot; null entries of old saves go. Counters [51012] / [51013] / [51014].
    // witchcureclean (kWitchCureClean): OccultWitch.OnRemoval takes the hidden broom out of the inventory but never destroys it, and
    //   leaves AnimalFamiliar (no timeout, removed only for a witch). Fix: both go with the occult; one pass at world load for saves
    //   that already have it. Counters [51015] / [51016] / [51017]. 51018-51019 spare.
    //
    // They apply to all Sims (EA bug fixes, docs/1024). No tuning value changes and no player order is touched.
    public static partial class Fixes
    {
        const int kBslWould = 51000, kBslFixed = 51001, kBslErrors = 51002;
        const int kAboWould = 51003, kAboFixed = 51004, kAboErrors = 51005;
        const int kAtoWould = 51006, kAtoFixed = 51007, kAtoErrors = 51008;
        const int kAswWould = 51009, kAswFixed = 51010, kAswErrors = 51011;
        const int kBlcWould = 51012, kBlcFixed = 51013, kBlcErrors = 51014;
        const int kWccqWould = 51015, kWccqFixed = 51016, kWccqErrors = 51017;

        static readonly Type sWbRide = typeof(MagicBroomArena).GetNestedType("RideBroomArena", BindingFlags.NonPublic | BindingFlags.Public);
        static readonly FieldInfo sWbRideCast = sWbRide != null ? sWbRide.GetField("mBroadcaster", kInstAll) : null;
        static readonly FieldInfo sWbRideType = sWbRide != null ? sWbRide.GetField("mRideType", kInstAll) : null;
        static readonly FieldInfo sWbRideTips = sWbRide != null ? sWbRide.GetField("mTipping", kInstAll) : null;
        static readonly FieldInfo sWbPerformer = typeof(MagicBroomArena).GetField("mCurrentPerformer", kInstAll);
        static readonly FieldInfo sWbRider = typeof(MagicBroomArena).GetField("mCurrentRider", kInstAll);
        static readonly FieldInfo sWbAskSim = typeof(MagicBroomArena).GetField("mUseBroomSim", kInstAll);
        static readonly FieldInfo sWbLots = typeof(BroomRidingSkill).GetField("mLotsVisited", kInstAll);
        static readonly Dictionary<object, object> sWbRunning = new Dictionary<object, object>();  // arena -> the ride that runs on it now
        static readonly Dictionary<SimDescription, bool> sWbArrived = new Dictionary<SimDescription, bool>();  // drivers inside OnRouteFinished
        static bool sWbLoadHooked;

        static void ApplyWitchBrooms()
        {
            bool link = ShortcutOn("broomstandlink"), cure = ShortcutOn("witchcureclean");
            if (link)
            {
                Patch(typeof(Sim), "GetMostExpensiveUsableParkedVehicle", new Type[] { typeof(Lot), typeof(bool), typeof(bool), typeof(bool), typeof(bool) }, typeof(BslFindHook), "FindHook", "FindOrig");
                Patch(typeof(MagicBroom), "Park", new Type[] { typeof(Lot), typeof(Sim) }, typeof(BslParkHook), "ParkHook", "ParkOrig");
            }
            if (cure) Patch(typeof(OccultWitch), "OnRemoval", new Type[] { typeof(SimDescription) }, typeof(WccqHook), "RemHook", "RemOrig");
            if ((link || cure) && !sWbLoadHooked)
            {
                sWbLoadHooked = true;
                World.OnWorldLoadFinishedEventHandler += WbLoadPass;
            }
            if (ShortcutOn("arenabroomowner"))
            {
                if (sWbAskSim == null) AppliedLog().Add("arenabroomowner: not found: MagicBroomArena.mUseBroomSim");
                else Patch(typeof(MagicBroomArena), "CanUseBroom", new Type[] { typeof(MagicBroom) }, typeof(AboHook), "UseHook", "UseOrig");
            }
            if (ShortcutOn("arenatipowner"))
            {
                if (sWbRide == null || sWbRideCast == null || sWbPerformer == null) AppliedLog().Add("arenatipowner: not found: RideBroomArena or its fields");
                else if (Patch(sWbRide, "AfterRouteRun", Type.EmptyTypes, typeof(AtoRunHook), "AfterHook", "AfterOrig"))
                    Patch(sWbRide, "StopTipping", Type.EmptyTypes, typeof(AtoStopHook), "StopHook", "StopOrig");
            }
            if (ShortcutOn("arenaswitchwatch"))
            {
                if (sWbRide == null || sWbRideType == null || sWbRideTips == null || sWbPerformer == null || sWbRider == null) AppliedLog().Add("arenaswitchwatch: not found: RideBroomArena or its fields");
                else Patch(sWbRide, "SetRideType", typeof(AswHook), "TypeHook", "TypeOrig");
            }
            if (ShortcutOn("broomlotcount"))
            {
                if (sWbLots == null) AppliedLog().Add("broomlotcount: not found: BroomRidingSkill.mLotsVisited");
                else if (Patch(typeof(MagicBroom), "OnRouteFinished", new Type[] { typeof(Route), typeof(bool), typeof(bool) }, typeof(BlcRouteHook), "DoneHook", "DoneOrig"))
                {
                    Patch(typeof(BroomRidingSkill), "AddLotVisited", new Type[] { typeof(Lot) }, typeof(BlcSkillHook), "AddHook", "AddOrig");
                    Patch(typeof(BroomRidingSkill), "ExportContent", new Type[] { typeof(IPropertyStreamWriter) }, typeof(BlcSkillHook), "ExportHook", "ExportOrig");
                }
            }
        }

        // ---- pure rules (also used by the checks) ----

        // 0 = the link is right, 1 = clear it (a destroyed broom), 2 = take the broom in the slot. A live broom that is linked but
        // not in the slot is out on a ride and keeps its place.
        internal static int BslAct(bool linked, bool linkDead, bool inSlot, bool same)
        {
            if (linked && !linkDead) return 0;
            if (inSlot && !same) return 2;
            return linkDead ? 1 : 0;
        }

        // May this ride end the show? Its own show, or no other ride is running.
        internal static bool AtoOwns(bool startedTips, bool otherRunning) { return startedTips || !otherRunning; }

        // The performer is missing during a plain stunt ride (EA's Run sets it).
        internal static bool AswMissing(int rideType, bool tipping, bool hasPerformer, bool riding) { return rideType == 2 && !tipping && !hasPerformer && riding; }

        // Does this finished flight count as a visit?
        internal static bool BlcCounts(bool insideRoute, bool arrived, bool hasLot, bool worldLot) { return hasLot && !worldLot && (!insideRoute || arrived); }

        // ---- broomstandlink ----

        static void BslHeal(BroomStand st)
        {
            if (st == null || st.HasBeenDestroyed) return;
            MagicBroom link = st.ReservedBroom, slot = st.GetContainedObject(Slot.ContainmentSlot_0) as MagicBroom;
            int act = BslAct(link != null, link != null && link.HasBeenDestroyed, slot != null, slot == link);
            if (act == 0) return;
            int[] c = PatchCounters();
            if (!ShortcutOn("broomstandlink")) { c[kBslWould]++; return; }
            st.ReservedBroom = act == 2 ? slot : null;
            if (act == 2)
            {
                slot.mBroomStand = st;
                if (slot.mLotHome == null) slot.mLotHome = st.LotCurrent;  // where EA's DoReset parks it
            }
            c[kBslFixed]++;
        }

        static void BslHealLot(Lot lot)
        {
            if (lot == null) return;
            try { foreach (BroomStand st in Sims3.Gameplay.Queries.GetObjects<BroomStand>(lot)) BslHeal(st); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kBslErrors]++; }
        }

        static void WbLoadPass(object sender, EventArgs e)
        {
            int[] c = PatchCounters();
            try { foreach (BroomStand st in Sims3.Gameplay.Queries.GetObjects<BroomStand>()) BslHeal(st); }
            catch (ResetException) { throw; }
            catch (Exception) { c[kBslErrors]++; }
            try
            {
                foreach (Sim s in LotManager.Actors)
                    if (s != null && s.SimDescription != null && !s.SimDescription.IsWitch) WccqClean(s, WccqBrooms(s));
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kWccqErrors]++; }
        }

        public class BslFindHook
        {
            public IOwnableVehicle FindHook(Lot lot, bool bAllowBikes, bool bAddPending, bool bIgnoreCanDrive, bool bAllowUFO)
            {
                if (bAllowBikes) BslHealLot(lot);  // EA reads broom stands only then
                return FindOrig(lot, bAllowBikes, bAddPending, bIgnoreCanDrive, bAllowUFO);
            }
            public IOwnableVehicle FindOrig(Lot lot, bool bAllowBikes, bool bAddPending, bool bIgnoreCanDrive, bool bAllowUFO) { return null; }
        }

        public class BslParkHook
        {
            public void ParkHook(Lot targetlot, Sim driver)
            {
                BslHealLot(targetlot);
                ParkOrig(targetlot, driver);
            }
            public void ParkOrig(Lot targetlot, Sim driver) { }
        }

        // ---- arenabroomowner ----

        public class AboHook
        {
            public bool UseHook(MagicBroom broom)
            {
                if (!UseOrig(broom)) return false;
                int[] c = PatchCounters();
                try
                {
                    Sim owner = broom.mReservingSim;
                    if (owner == null || owner.HasBeenDestroyed || !broom.Reserved || owner == sWbAskSim.GetValue(this) as Sim) return true;
                    if (!ShortcutOn("arenabroomowner")) { c[kAboWould]++; return true; }
                    c[kAboFixed]++;
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kAboErrors]++; return true; }
            }
            public bool UseOrig(MagicBroom broom) { return false; }
        }

        // ---- arenatipowner ----

        public class AtoRunHook
        {
            public bool AfterHook()
            {
                object arena = ((InteractionInstance)(object)this).Target;
                if (arena != null) sWbRunning[arena] = this;
                try { return AfterOrig(); }
                finally
                {
                    object now;
                    if (arena != null && sWbRunning.TryGetValue(arena, out now) && ReferenceEquals(now, this)) sWbRunning.Remove(arena);
                }
            }
            public bool AfterOrig() { return false; }
        }

        public class AtoStopHook
        {
            public void StopHook()
            {
                int[] c = PatchCounters();
                try
                {
                    object arena = ((InteractionInstance)(object)this).Target, now;
                    bool other = arena != null && sWbRunning.TryGetValue(arena, out now) && !ReferenceEquals(now, this) && sWbPerformer.GetValue(arena) != null;
                    if (!AtoOwns(sWbRideCast.GetValue(this) != null, other))
                    {
                        if (ShortcutOn("arenatipowner")) { c[kAtoFixed]++; return; }
                        c[kAtoWould]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kAtoErrors]++; }
                StopOrig();
            }
            public void StopOrig() { }
        }

        // ---- arenaswitchwatch ----

        public class AswHook
        {
            // the first parameter is EA's protected enum BroomRideType (none, JoyRide, StuntRide)
            public void TypeHook(int type, bool tipping)
            {
                TypeOrig(type, tipping);
                int[] c = PatchCounters();
                try
                {
                    InteractionInstance ride = (InteractionInstance)(object)this;
                    object arena = ride.Target;
                    if (arena == null || !AswMissing(Convert.ToInt32(sWbRideType.GetValue(this)), (bool)sWbRideTips.GetValue(this), sWbPerformer.GetValue(arena) != null,
                        ride.InstanceActor != null && sWbRider.GetValue(arena) == (object)ride.InstanceActor)) return;
                    if (!ShortcutOn("arenaswitchwatch")) { c[kAswWould]++; return; }
                    sWbPerformer.SetValue(arena, ride.InstanceActor);  // before any watcher's next loop: nothing yields in between
                    c[kAswFixed]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kAswErrors]++; }
            }
            public void TypeOrig(int type, bool tipping) { }
        }

        // ---- broomlotcount ----

        public class BlcRouteHook
        {
            public void DoneHook(Route r, bool routeSuccess, bool atDestination)
            {
                SimDescription d = null;
                try
                {
                    MagicBroom b = (MagicBroom)(object)this;
                    Sim s = b.Driver;
                    if (s != null)
                    {
                        // atDestination is no use here: it is false whenever the Sim walks the last part of the way
                        bool arrived = b.GetLotToParkAt(s, r, routeSuccess) != null;
                        d = s.SimDescription;
                        if (d != null) sWbArrived[d] = arrived;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBlcErrors]++; }
                try { DoneOrig(r, routeSuccess, atDestination); }
                finally { if (d != null) sWbArrived.Remove(d); }
            }
            public void DoneOrig(Route r, bool routeSuccess, bool atDestination) { }
        }

        static int BlcDropNulls(object skill)
        {
            List<Lot> l = sWbLots.GetValue(skill) as List<Lot>;
            int n = 0;
            if (l != null) for (int i = l.Count - 1; i >= 0; i--) if (l[i] == null) { l.RemoveAt(i); n++; }
            return n;
        }

        public class BlcSkillHook
        {
            public void AddHook(Lot lot)
            {
                int[] c = PatchCounters();
                try
                {
                    SimDescription d = ((Skill)(object)this).SkillOwner;
                    bool arrived = false, inside = d != null && sWbArrived.TryGetValue(d, out arrived);
                    if (!BlcCounts(inside, arrived, lot != null, lot != null && lot.IsWorldLot))
                    {
                        if (ShortcutOn("broomlotcount")) { c[kBlcFixed]++; return; }
                        c[kBlcWould]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kBlcErrors]++; }
                AddOrig(lot);
            }
            public void AddOrig(Lot lot) { }

            public bool ExportHook(IPropertyStreamWriter writer)
            {
                int[] c = PatchCounters();
                try { if (ShortcutOn("broomlotcount") && BlcDropNulls(this) > 0) c[kBlcFixed]++; }
                catch (ResetException) { throw; }
                catch (Exception) { c[kBlcErrors]++; }
                return ExportOrig(writer);
            }
            public bool ExportOrig(IPropertyStreamWriter writer) { return false; }
        }

        // ---- witchcureclean ----

        static bool WccqHidden(MagicBroom b) { return b is HiddenAdultBroom || b is HiddenChildBroom; }

        static List<MagicBroom> WccqBrooms(Sim s)
        {
            List<MagicBroom> l = new List<MagicBroom>();
            if (s == null || s.Inventory == null) return l;
            foreach (MagicBroom b in s.Inventory.FindAll<MagicBroom>(false)) if (b != null && WccqHidden(b)) l.Add(b);
            return l;
        }

        // Counts once per Sim. A broom in use (she is flying on it) is left; the next load's pass takes it.
        static void WccqClean(Sim s, List<MagicBroom> brooms)
        {
            if (s == null) return;
            bool on = ShortcutOn("witchcureclean"), any = false;
            foreach (MagicBroom b in brooms)
            {
                if (b.HasBeenDestroyed || b.InUse || b.Driver != null) continue;
                any = true;
                if (!on) continue;
                if (s.Inventory != null && s.Inventory.Contains(b)) s.Inventory.RemoveByForce(b);
                b.Destroy();
            }
            if (s.BuffManager != null && s.BuffManager.HasElement(BuffNames.AnimalFamiliar))
            {
                any = true;
                if (on) s.BuffManager.RemoveElement(BuffNames.AnimalFamiliar);
            }
            if (any) PatchCounters()[on ? kWccqFixed : kWccqWould]++;
        }

        public class WccqHook
        {
            public void RemHook(SimDescription simDes)
            {
                int[] c = PatchCounters();
                Sim s = simDes != null ? simDes.CreatedSim : null;
                List<MagicBroom> brooms = null;
                try { brooms = WccqBrooms(s); }  // before EA takes the broom out of the inventory and loses it
                catch (ResetException) { throw; }
                catch (Exception) { c[kWccqErrors]++; }
                RemOrig(simDes);
                try { if (brooms != null) WccqClean(s, brooms); }
                catch (ResetException) { throw; }
                catch (Exception) { c[kWccqErrors]++; }
            }
            public void RemOrig(SimDescription simDes) { }
        }
    }
}
