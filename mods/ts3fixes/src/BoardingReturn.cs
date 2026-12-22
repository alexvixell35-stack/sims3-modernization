using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Coming home from boarding school (docs/8702). Four switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   boardinggifts       [74060-74062] the instruments and the camera a student earned are not destroyed with the stand-in inventory
    //   inventoryrefused    [74063-74065] a stored item the Sim cannot carry any more (a child's bicycle) goes to the family inventory
    //   boardingschoolleave [74066-74068] a teen who stays on at boarding school leaves the town school again
    //   scavengeragain      [74069-74071] a child who left town and came back gets scavenger hunts again
    public static partial class Fixes
    {
        const int kBsgGift = 74060, kBsgKeep = 74063, kBsgLeave = 74066, kBsgHunt = 74069;
        const BindingFlags kBsgAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). BsgDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool BsgTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void BsgDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool BsgHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        delegate void BsgVoidFn();
        delegate ScavengerManager BsgFindFn(Sim s);
        static readonly FieldInfo sBsgStored = typeof(BoardingSchool.BoardingSchoolInfo).GetField("mInventoryItems", kBsgAll), sBsgHuntAlarm = typeof(ScavengerManager).GetField("mScavengerHuntAlarm", kBsgAll);
        static readonly MethodInfo sBsgFind = typeof(ScavengerManager).GetMethod("GetScavengerManagerForSim", kBsgAll), sBsgReset = typeof(ScavengerManager).GetMethod("ResetScavengerAlarm", kBsgAll);

        static void ApplyBoardingReturn()
        {
            if (ShortcutOn("boardinggifts") && BsgHave("boardinggifts", sBsgStored, "BoardingSchoolInfo.mInventoryItems"))
            {
                Patch(typeof(BoardingSchool.BoardingSchoolInfo), "GetGraduationObjects", Type.EmptyTypes, typeof(BsgGiftHook), "GiftHook", "GiftOrig");
                Patch(typeof(BoardingSchool.BoardingSchoolInfo), "ReturnInventoryItems", Type.EmptyTypes, typeof(BsgReturnHook), "ReturnHook", "ReturnOrig");
            }
            if (ShortcutOn("inventoryrefused"))
                Patch(typeof(Inventory), "RestoreInventoryFromList", new Type[] { typeof(List<InventoryItem>) }, typeof(BsgRestoreHook), "RestoreHook", "RestoreOrig");
            if (ShortcutOn("boardingschoolleave"))
            {
                Patch(typeof(BoardingSchool), "RemoveCommon", new Type[] { typeof(SimDescription), typeof(BoardingSchool.RemovalReasons), typeof(BoardingSchool.BoardingSchoolData) }, typeof(BsgHomeHook), "HomeHook", "HomeOrig");
                Patch(typeof(BoardingSchool.BoardingSchoolInfo), "SetUpSchoolAlarm", Type.EmptyTypes, typeof(BsgStayHook), "StayHook", "StayOrig");
            }
            if (ShortcutOn("scavengeragain") && BsgHave("scavengeragain", sBsgHuntAlarm, "ScavengerManager.mScavengerHuntAlarm")
                && BsgHave("scavengeragain", sBsgFind, "ScavengerManager.GetScavengerManagerForSim") && BsgHave("scavengeragain", sBsgReset, "ScavengerManager.ResetScavengerAlarm"))
                Patch(typeof(ScavengerManager), "AddSimToManager", new Type[] { typeof(Sim) }, typeof(BsgHuntHook), "AddHook", "AddOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Does the hunt alarm have to be set again? known: the child is on the list. left: hours until his next hunt, 0 when no alarm runs.
        internal static bool BsgRearm(bool child, bool known, float left) { return child && known && left <= 0f; }

        // The Sim's own pockets first, then the family inventory, which takes everything. False: nobody took it.
        static bool BsgKeepItem(Inventory first, Household h, IGameObject o)
        {
            if (first != null && first.TryToAdd(o)) return true;
            return h != null && h.SharedFamilyInventory != null && h.SharedFamilyInventory.Inventory != null && h.SharedFamilyInventory.Inventory.TryToAdd(o);
        }

        // ---- boardinggifts -----------------------------------------------------------------------------------------------

        static List<IGameObject> sBsgGifts;  // made by RemoveCommon a few lines before the inventory is swapped, no wait in between
        static object sBsgGiftsOf;

        public class BsgGiftHook
        {
            public List<IGameObject> GiftHook()
            {
                List<IGameObject> l = GiftOrig();
                sBsgGifts = l; sBsgGiftsOf = this;
                return l;
            }
            public List<IGameObject> GiftOrig() { return null; }
        }

        public class BsgReturnHook
        {
            public void ReturnHook()
            {
                List<IGameObject> gifts = null;
                Sim s = null;
                try
                {
                    BoardingSchool.BoardingSchoolInfo b = (BoardingSchool.BoardingSchoolInfo)(object)this;
                    if (sBsgGiftsOf == (object)this && sBsgGifts != null && sBsgGifts.Count > 0)
                    {
                        SimDescription d = SimDescription.Find(b.StudentID);
                        s = d != null ? d.CreatedSim : null;
                        if (s != null && s.Inventory != null && sBsgStored.GetValue(b) != null && BsgTry("boardinggifts", kBsgGift)) gifts = sBsgGifts;
                    }
                    sBsgGifts = null; sBsgGiftsOf = null;
                    if (gifts != null) foreach (IGameObject g in gifts) if (g != null && s.Inventory.Contains(g)) s.Inventory.TryToRemove(g);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBsgGift + 2]++; }
                ReturnOrig();
                try
                {
                    if (gifts == null) return;
                    bool all = true;
                    foreach (IGameObject g in gifts) if (g != null && !g.HasBeenDestroyed) all &= BsgKeepItem(s.Inventory, s.Household, g); else all = false;
                    BsgDone(all, kBsgGift);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBsgGift + 2]++; }
            }
            public void ReturnOrig() { }
        }

        // ---- inventoryrefused --------------------------------------------------------------------------------------------

        public class BsgRestoreHook
        {
            // EA's loop, with one step before the item is destroyed
            public void RestoreHook(List<InventoryItem> items)
            {
                if (items == null) return;
                Inventory inv = (Inventory)(object)this;
                Sim s = inv.Owner as Sim;
                foreach (InventoryItem item in items)
                {
                    IGameObject o = item != null ? item.Object : null;
                    if (o == null || inv.TryToAdd(o)) continue;
                    try
                    {
                        if (s != null && s.Household != null && !s.Household.IsSpecialHousehold && BsgTry("inventoryrefused", kBsgKeep))
                        {
                            bool kept = BsgKeepItem(null, s.Household, o);
                            BsgDone(kept, kBsgKeep);
                            if (kept) continue;
                        }
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kBsgKeep + 2]++; }
                    o.Destroy();
                }
            }
            public void RestoreOrig(List<InventoryItem> items) { }
        }

        // ---- boardingschoolleave -----------------------------------------------------------------------------------------

        static SimDescription sBsgHome;  // the student who is on the way home just now

        public class BsgHomeHook
        {
            public static void HomeHook(SimDescription student, BoardingSchool.RemovalReasons why, BoardingSchool.BoardingSchoolData bsd)
            {
                sBsgHome = student;
                try { HomeOrig(student, why, bsd); }
                finally { sBsgHome = null; }
            }
            public static void HomeOrig(SimDescription student, BoardingSchool.RemovalReasons why, BoardingSchool.BoardingSchoolData bsd) { }
        }

        public class BsgStayHook
        {
            // "Stay another term": the town school was given a few lines before the question. SchedulePickUp leaves it the same way.
            public void StayHook()
            {
                try
                {
                    SimDescription d = sBsgHome;
                    if (d != null && d.SimDescriptionId == ((BoardingSchool.BoardingSchoolInfo)(object)this).StudentID && d.CareerManager != null && d.CareerManager.School != null && BsgTry("boardingschoolleave", kBsgLeave))
                    {
                        d.CareerManager.School.LeaveJob(false, Career.LeaveJobReason.kJobBecameInvalid);
                        BsgDone(d.CareerManager.School == null, kBsgLeave);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBsgLeave + 2]++; }
                StayOrig();
            }
            public void StayOrig() { }
        }

        // ---- scavengeragain ----------------------------------------------------------------------------------------------

        static float BsgLeft(ScavengerManager m) { return AlarmManager.Global.GetTimeLeft((AlarmHandle)sBsgHuntAlarm.GetValue(m), TimeUnit.Hours); }

        static void BsgHunt(Sim s)
        {
            try
            {
                if (s == null || s.HasBeenDestroyed || !s.IsSelectable || s.SimDescription == null) return;
                ScavengerManager m = ((BsgFindFn)Bind(typeof(BsgFindFn), null, sBsgFind))(s);
                if (!BsgRearm(s.SimDescription.Child, m != null, m != null ? BsgLeft(m) : 0f) || !BsgTry("scavengeragain", kBsgHunt)) return;
                ((BsgVoidFn)Bind(typeof(BsgVoidFn), m, sBsgReset))();
                BsgDone(BsgLeft(m) > 0f, kBsgHunt);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kBsgHunt + 2]++; }
        }

        public class BsgHuntHook
        {
            public static void AddHook(Sim sim)
            {
                AddOrig(sim);
                if (GameStates.IsLiveState) BsgHunt(sim);
                else if (sim != null) AlarmManager.Global.AddAlarm(10f, TimeUnit.Minutes, delegate { BsgHunt(sim); }, "ts3fixes scavengeragain", AlarmType.NeverPersisted, sim);  // a load: the alarms may not be back yet
            }
            public static void AddOrig(Sim sim) { }
        }
    }
}
