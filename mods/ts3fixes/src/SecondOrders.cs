using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Insect;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.RealEstate;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.Gameplay.InteractionsShared;
using Sims3.UI;

namespace Ts3Fixes
{
    // docs/12373. secondhomeorders [118731-118733 would / fixed / errors] and secondhomesleep [118734-118736], ON, read per call. Orders EA offers only on the home lot (LotHome) work in a second
    // home the family owns too. [verified, decompiled]
    // Way: EA's own test of the order is asked first. If it says no and the thing stands in the actor's own second home, EA's test is asked once more while the
    // family's home lot reads as that lot, so everything else EA asks (in use, full, already locked, his grey text) stays EA's. The test is synchronous and the
    // home lot is always put back. Nothing of ours goes into a save: owners, locks and alarms sit in EA's own fields.
    // Orders that would break later there are repaired too: the bed's owner, the alarm's ring, the list of a door lock, the reward of the laundry, and the sale.
    public static partial class Fixes
    {
        const int kSorSlot = 118731;
        const string kSorName = "secondhomeorders";
        const int kSorSleepSlot = 118734;  // secondhomesleep: would / fixed
        const string kSorSleep = "secondhomesleep";
        const BindingFlags kSorAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        class SorRow
        {
            public readonly string Name; public readonly Type Target, Hook;
            public SorRow(string name, Type target, Type hook) { Name = name; Target = target; Hook = hook; }
        }

        // The orders whose test compares the lot with LotHome. Laundry, painting and sculpture ask otherwise and have their own hooks below.
        static SorRow[] SorTable()
        {
            return new SorRow[] {
            new SorRow("bed owner", SorT(typeof(Bed), "Sims3.Gameplay.Objects.Beds.SetBedOwnership", "Definition"), typeof(SorBedSetHook)),
            new SorRow("bed owner back", SorT(typeof(Bed), "Sims3.Gameplay.Objects.Beds.ResetBedOwnership", "Definition"), typeof(SorBedResetHook)),
            new SorRow("alarm set", SorT(typeof(AlarmClock), null, "SetAlarmClock", "Definition"), typeof(SorClockSetHook)),
            new SorRow("alarm off", SorT(typeof(AlarmClock), null, "UnsetAlarmClock", "Definition"), typeof(SorClockOffHook)),
            new SorRow("door lock", SorT(typeof(CommonDoor), null, "LockDoor", "Definition"), typeof(SorLockHook)),
            new SorRow("pet in or out", SorT(typeof(CommonDoor), null, "PetGoToSideOfDoor", "Definition"), typeof(SorPetSideHook)),
            new SorRow("pet through door", SorT(typeof(CommonDoor), null, "PetLetThroughDoor", "Definition"), typeof(SorPetThroughHook)),
            new SorRow("nectar rack open", SorT(typeof(NectarRack), null, "Open", "Definition"), typeof(SorNectarOpenHook)),
            new SorRow("nectar serve", SorT(typeof(NectarRack), null, "ServeFromRack", "Definition"), typeof(SorNectarServeHook)),
            new SorRow("nectar take all", SorT(typeof(NectarRack), null, "TakeAllNectar", "Definition"), typeof(SorNectarTakeHook)),
            new SorRow("nectar stock", SorT(typeof(NectarRack), null, "StockWithNectar", "Definition"), typeof(SorNectarStockHook)),
            new SorRow("bookshelf open", SorT(typeof(Bookshelf), "Sims3.Gameplay.Objects.Bookshelf_OpenInventory", "Definition"), typeof(SorBooksOpenHook)),
            new SorRow("bookshelf family books", SorT(typeof(Bookshelf), "Sims3.Gameplay.Objects.Bookshelf_AddFamilyInventoryBooks", "Definition"), typeof(SorBooksAddHook)),
            new SorRow("case open", SorT(typeof(MetalMineralPotionDisplayCase), null, "OpenInventory", "Definition"), typeof(SorCaseOpenHook)),
            new SorRow("case metals", SorT(typeof(MetalMineralPotionDisplayCase), null, "PutAwayMetals", "Definition"), typeof(SorCaseMetalsHook)),
            new SorRow("case gems", SorT(typeof(MetalMineralPotionDisplayCase), null, "PutAwayGems", "Definition"), typeof(SorCaseGemsHook)),
            new SorRow("case potions", SorT(typeof(MetalMineralPotionDisplayCase), null, "PutAwayPotions", "Definition"), typeof(SorCasePotionsHook)),
            new SorRow("terrariums open", SorT(typeof(TerrariumDisplayCase), null, "TerrariumDisplayCase_OpenInventory", "Definition"), typeof(SorTerrOpenHook)),
            new SorRow("terrariums add", SorT(typeof(TerrariumDisplayCase), null, "TerrariumDisplayCase_AddAllInsects", "Definition"), typeof(SorTerrAddHook)),
            new SorRow("insect cabinet open", SorT(typeof(InsectTerrariumDisplayCabinet), null, "OpenStorage", "Definition"), typeof(SorCabinetHook)),
            new SorRow("glass cover", SorT(typeof(CollectionDisplaySingleItem), null, "ToggleGlassCover", "Definition"), typeof(SorGlassHook)),
            };
        }

        internal static string SorHooks = "";  // read by the check: which hooks are missing
        static FieldInfo sSorHome, sSorBedPart, sSorWaker;
        static MethodInfo sSorRing, sSorLeft, sSorSculpture;
        delegate GameObject SorSculptureFn();

        static Type SorT(Type near, string outer, params string[] nested)
        {
            Type t = outer == null ? near : near.Assembly.GetType(outer);
            foreach (string n in nested) if (t != null) t = t.GetNestedType(n, kSorAll);
            return t;
        }

        static void SorPatch(string row, Type target, string method, Type[] args, Type hook, string to, string stub)
        {
            if (target != null && Patch(target, method, args, hook, to, stub)) return;
            SorHooks += (SorHooks.Length > 0 ? ", " : "") + row;
            AppliedLog().Add(kSorName + ": " + row + " not installed");
        }

        static bool sSorScore;  // the hook on the bed score is in

        // From Apply, before EA's start-up binds every [ScoringFunction] to a delegate (Autonomy.FindAllScoringFunctions); from ApplyTuned the hook is refused as
        // "already compiled". The hook reads its switches per call.
        static void ApplySecondScore()
        {
            sSorScore = Patch(typeof(BedSleep), "BedSleepScoringFunction", null, typeof(SorBedScoreHook), "ScoreHook", "ScoreOrig");
        }

        static void ApplySecondOrders()
        {
            SorHooks = "";
            sSorHome = typeof(Household).GetField("mLotHome", kSorAll);
            if (sSorHome == null || sSorHome.FieldType != typeof(Lot)) { SorHooks = "home field"; AppliedLog().Add(kSorName + ": no home field, not installed"); return; }
            foreach (SorRow r in SorTable()) SorPatch(r.Name, r.Target, "Test", null, r.Hook, "TestHook", "TestOrig");

            SorPatch("laundry", typeof(LaundryManager), "IsAllowedToDoLaundryOnResidentialLot", null, typeof(SorLaundryHook), "AllowHook", "AllowOrig");
            SorPatch("washed", typeof(LaundryManager), "OnWashCycleFinished", null, typeof(SorWashedHook), "WashHook", "WashOrig");
            SorPatch("dried", typeof(LaundryManager), "OnDryerCycleFinished", null, typeof(SorDriedHook), "DryHook", "DryOrig");
            SorPatch("painting scrap", typeof(Easel), "CanScrap", null, typeof(SorCanvasHook), "ScrapHook", "ScrapOrig");
            sSorSculpture = typeof(SculptingStation).GetMethod("GetCurrentSculpture", kSorAll);
            SorPatch("sculpture scrap", SorT(typeof(SculptingStation), null, "ScrapSculpture", "Definition"), "Test", null, typeof(SorChipHook), "TestHook", "TestOrig");
            SorPatch("sculpture sell", sSorSculpture == null ? null : SorT(typeof(SculptingStation), null, "Sell", "Definition"), "Test", null, typeof(SorSellHook), "TestHook", "TestOrig");

            Type set = SorT(typeof(Bed), "Sims3.Gameplay.Objects.Beds.SetBedOwnership"), def = SorT(set ?? typeof(Bed), null, "Definition");
            sSorBedPart = def == null ? null : def.GetField("mPart", kSorAll);
            SorPatch("bed list", def, "GetValidCandidates", null, typeof(SorSleepersHook), "ListHook", "ListOrig");
            SorPatch("bed run", sSorBedPart == null ? null : set, "Run", null, typeof(SorBedRunHook), "RunHook", "RunOrig");
            if (!sSorScore) { SorHooks += (SorHooks.Length > 0 ? ", " : "") + "bed score"; AppliedLog().Add(kSorName + ": bed score not installed"); }  // ApplySecondScore
            SorPatch("bed gone", typeof(Bed), "Dispose", null, typeof(SorBedGoneHook), "GoneHook", "GoneOrig");

            Type wake = SorT(typeof(AlarmClock), null, "SetAlarmClock", "AlarmWakeUp");
            sSorWaker = wake == null ? null : wake.GetField("mSim", kSorAll);
            sSorRing = wake == null ? null : wake.GetMethod("AlarmWakeUpCallback", kSorAll);
            SorPatch("alarm ring", sSorWaker == null ? null : wake, "AlarmWakeUpCallback", null, typeof(SorRingHook), "RingHook", "RingOrig");

            sSorLeft = typeof(CommonDoor).GetMethod("HouseholdSimChanged", kSorAll);
            SorPatch("lock list", sSorLeft == null ? null : typeof(CommonDoor), "SetHouseholdCallback", null, typeof(SorDoorListHook), "SetHook", "SetOrig");
            SorPatch("lock list off", sSorLeft == null ? null : typeof(CommonDoor), "RemoveHouseholdCallback", null, typeof(SorDoorOffHook), "OffHook", "OffOrig");

            SorPatch("sale", typeof(RealEstateManager), "SellProperty", null, typeof(SorSaleHook), "SellHook", "SellOrig");
            SorPatch("resort", typeof(RealEstateManager), "ConvertToResort", null, typeof(SorResortHook), "ResortHook", "ResortOrig");
        }

        static void SorError(string where, Exception e)
        {
            if (PatchCounters()[kSorSlot + 2]++ < 5) DiagLine(kSorName + ": " + where + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        // Is the switch on? Counts would (off) or fixed (on).
        static bool SorOn() { return SorOn(kSorName, kSorSlot); }

        static bool SorOn(string name, int slot)
        {
            bool on = ShortcutOn(name);
            PatchCounters()[on ? slot + 1 : slot]++;
            return on;
        }

        // A lot nobody lives in that this family owns by EA's own property manager (the test of docs/12370). A lot sold again is off that list; the home,
        // community lots and resorts never count.
        internal static bool SorOwned(Household h, Lot lot)
        {
            return h != null && lot != null && lot.IsResidentialLot && lot.Household == null && h.LotHome != null && lot != h.LotHome
                && h.RealEstateManager != null && h.RealEstateManager.FindProperty(lot) != null;
        }

        // The family playing if this is its second home, else null.
        static Household SorFamily(Lot lot) { return SorOwned(Household.ActiveHousehold, lot) ? Household.ActiveHousehold : null; }

        // Only a Sim of the owning family the player can choose (EA's own rule in Lot.CanSimTreatAsHome).
        static bool SorMine(Sim s, IGameObject o) { return s != null && o != null && s.IsSelectable && SorOwned(s.Household, o.LotCurrent); }

        // ---- the tests that compare with LotHome

        static Household SorEnter(Sim s, IGameObject o) { return SorMine(s, o) ? s.Household : null; }
        static void SorHome(Household h, Lot lot) { sSorHome.SetValue(h, lot); }

        // EA says yes, or no with a grey text, once this counts as home. Switch off: counted, and the player sees what EA said first.
        static bool SorAnswer(bool yes, GreyedOutTooltipCallback said, ref GreyedOutTooltipCallback tip)
        {
            if (!yes && tip == said) return false;
            if (SorOn()) return yes;
            tip = said;
            return false;
        }

        public class SorBedSetHook  // SetBedOwnership.Definition.Test
        {
            public bool TestHook(Sim a, Bed target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                if (TestOrig(a, target, isAutonomous, ref tip)) return true;
                Household h = SorEnter(a, target);
                if (h == null) return false;
                Lot home = h.LotHome;
                bool yes = false;
                GreyedOutTooltipCallback said = tip;
                try { SorHome(h, target.LotCurrent); yes = TestOrig(a, target, isAutonomous, ref tip); } finally { SorHome(h, home); }
                return SorAnswer(yes, said, ref tip);
            }
            public bool TestOrig(Sim a, Bed target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class SorBedResetHook  // ResetBedOwnership.Definition.Test
        {
            public bool TestHook(Sim a, Bed target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                if (TestOrig(a, target, isAutonomous, ref tip)) return true;
                Household h = SorEnter(a, target);
                if (h == null) return false;
                Lot home = h.LotHome;
                bool yes = false;
                GreyedOutTooltipCallback said = tip;
                try { SorHome(h, target.LotCurrent); yes = TestOrig(a, target, isAutonomous, ref tip); } finally { SorHome(h, home); }
                return SorAnswer(yes, said, ref tip);
            }
            public bool TestOrig(Sim a, Bed target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class SorClockSetHook  // AlarmClock.SetAlarmClock.Definition.Test
        {
            public bool TestHook(Sim a, AlarmClock target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                if (TestOrig(a, target, isAutonomous, ref tip)) return true;
                Household h = SorEnter(a, target);
                if (h == null) return false;
                Lot home = h.LotHome;
                bool yes = false;
                GreyedOutTooltipCallback said = tip;
                try { SorHome(h, target.LotCurrent); yes = TestOrig(a, target, isAutonomous, ref tip); } finally { SorHome(h, home); }
                return SorAnswer(yes, said, ref tip);
            }
            public bool TestOrig(Sim a, AlarmClock target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class SorClockOffHook  // AlarmClock.UnsetAlarmClock.Definition.Test
        {
            public bool TestHook(Sim a, AlarmClock target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                if (TestOrig(a, target, isAutonomous, ref tip)) return true;
                Household h = SorEnter(a, target);
                if (h == null) return false;
                Lot home = h.LotHome;
                bool yes = false;
                GreyedOutTooltipCallback said = tip;
                try { SorHome(h, target.LotCurrent); yes = TestOrig(a, target, isAutonomous, ref tip); } finally { SorHome(h, home); }
                return SorAnswer(yes, said, ref tip);
            }
            public bool TestOrig(Sim a, AlarmClock target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class SorLockHook  // CommonDoor.LockDoor.Definition.Test
        {
            public bool TestHook(Sim a, CommonDoor target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                if (TestOrig(a, target, isAutonomous, ref tip)) return true;
                Household h = SorEnter(a, target);
                if (h == null) return false;
                Lot home = h.LotHome;
                bool yes = false;
                GreyedOutTooltipCallback said = tip;
                try { SorHome(h, target.LotCurrent); yes = TestOrig(a, target, isAutonomous, ref tip); } finally { SorHome(h, home); }
                return SorAnswer(yes, said, ref tip);
            }
            public bool TestOrig(Sim a, CommonDoor target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class SorPetSideHook  // CommonDoor.PetGoToSideOfDoor.Definition.Test
        {
            public bool TestHook(Sim a, CommonDoor target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                if (TestOrig(a, target, isAutonomous, ref tip)) return true;
                Household h = SorEnter(a, target);
                if (h == null) return false;
                Lot home = h.LotHome;
                bool yes = false;
                GreyedOutTooltipCallback said = tip;
                try { SorHome(h, target.LotCurrent); yes = TestOrig(a, target, isAutonomous, ref tip); } finally { SorHome(h, home); }
                return SorAnswer(yes, said, ref tip);
            }
            public bool TestOrig(Sim a, CommonDoor target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class SorPetThroughHook  // CommonDoor.PetLetThroughDoor.Definition.Test
        {
            public bool TestHook(Sim a, CommonDoor target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                if (TestOrig(a, target, isAutonomous, ref tip)) return true;
                Household h = SorEnter(a, target);
                if (h == null) return false;
                Lot home = h.LotHome;
                bool yes = false;
                GreyedOutTooltipCallback said = tip;
                try { SorHome(h, target.LotCurrent); yes = TestOrig(a, target, isAutonomous, ref tip); } finally { SorHome(h, home); }
                return SorAnswer(yes, said, ref tip);
            }
            public bool TestOrig(Sim a, CommonDoor target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class SorNectarOpenHook  // NectarRack.Open.Definition.Test
        {
            public bool TestHook(Sim a, NectarRack target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                if (TestOrig(a, target, isAutonomous, ref tip)) return true;
                Household h = SorEnter(a, target);
                if (h == null) return false;
                Lot home = h.LotHome;
                bool yes = false;
                GreyedOutTooltipCallback said = tip;
                try { SorHome(h, target.LotCurrent); yes = TestOrig(a, target, isAutonomous, ref tip); } finally { SorHome(h, home); }
                return SorAnswer(yes, said, ref tip);
            }
            public bool TestOrig(Sim a, NectarRack target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class SorNectarServeHook  // NectarRack.ServeFromRack.Definition.Test
        {
            public bool TestHook(Sim a, NectarRack target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                if (TestOrig(a, target, isAutonomous, ref tip)) return true;
                Household h = SorEnter(a, target);
                if (h == null) return false;
                Lot home = h.LotHome;
                bool yes = false;
                GreyedOutTooltipCallback said = tip;
                try { SorHome(h, target.LotCurrent); yes = TestOrig(a, target, isAutonomous, ref tip); } finally { SorHome(h, home); }
                return SorAnswer(yes, said, ref tip);
            }
            public bool TestOrig(Sim a, NectarRack target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class SorNectarTakeHook  // NectarRack.TakeAllNectar.Definition.Test
        {
            public bool TestHook(Sim a, NectarRack target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                if (TestOrig(a, target, isAutonomous, ref tip)) return true;
                Household h = SorEnter(a, target);
                if (h == null) return false;
                Lot home = h.LotHome;
                bool yes = false;
                GreyedOutTooltipCallback said = tip;
                try { SorHome(h, target.LotCurrent); yes = TestOrig(a, target, isAutonomous, ref tip); } finally { SorHome(h, home); }
                return SorAnswer(yes, said, ref tip);
            }
            public bool TestOrig(Sim a, NectarRack target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class SorNectarStockHook  // NectarRack.StockWithNectar.Definition.Test
        {
            public bool TestHook(Sim a, NectarRack target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                if (TestOrig(a, target, isAutonomous, ref tip)) return true;
                Household h = SorEnter(a, target);
                if (h == null) return false;
                Lot home = h.LotHome;
                bool yes = false;
                GreyedOutTooltipCallback said = tip;
                try { SorHome(h, target.LotCurrent); yes = TestOrig(a, target, isAutonomous, ref tip); } finally { SorHome(h, home); }
                return SorAnswer(yes, said, ref tip);
            }
            public bool TestOrig(Sim a, NectarRack target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class SorBooksOpenHook  // Bookshelf_OpenInventory.Definition.Test
        {
            public bool TestHook(Sim a, Bookshelf target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                if (TestOrig(a, target, isAutonomous, ref tip)) return true;
                Household h = SorEnter(a, target);
                if (h == null) return false;
                Lot home = h.LotHome;
                bool yes = false;
                GreyedOutTooltipCallback said = tip;
                try { SorHome(h, target.LotCurrent); yes = TestOrig(a, target, isAutonomous, ref tip); } finally { SorHome(h, home); }
                return SorAnswer(yes, said, ref tip);
            }
            public bool TestOrig(Sim a, Bookshelf target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class SorBooksAddHook  // Bookshelf_AddFamilyInventoryBooks.Definition.Test
        {
            public bool TestHook(Sim a, Bookshelf target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                if (TestOrig(a, target, isAutonomous, ref tip)) return true;
                Household h = SorEnter(a, target);
                if (h == null) return false;
                Lot home = h.LotHome;
                bool yes = false;
                GreyedOutTooltipCallback said = tip;
                try { SorHome(h, target.LotCurrent); yes = TestOrig(a, target, isAutonomous, ref tip); } finally { SorHome(h, home); }
                return SorAnswer(yes, said, ref tip);
            }
            public bool TestOrig(Sim a, Bookshelf target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class SorCaseOpenHook  // MetalMineralPotionDisplayCase.OpenInventory.Definition.Test
        {
            public bool TestHook(Sim a, MetalMineralPotionDisplayCase target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                if (TestOrig(a, target, isAutonomous, ref tip)) return true;
                Household h = SorEnter(a, target);
                if (h == null) return false;
                Lot home = h.LotHome;
                bool yes = false;
                GreyedOutTooltipCallback said = tip;
                try { SorHome(h, target.LotCurrent); yes = TestOrig(a, target, isAutonomous, ref tip); } finally { SorHome(h, home); }
                return SorAnswer(yes, said, ref tip);
            }
            public bool TestOrig(Sim a, MetalMineralPotionDisplayCase target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class SorCaseMetalsHook  // MetalMineralPotionDisplayCase.PutAwayMetals.Definition.Test
        {
            public bool TestHook(Sim a, MetalMineralPotionDisplayCase target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                if (TestOrig(a, target, isAutonomous, ref tip)) return true;
                Household h = SorEnter(a, target);
                if (h == null) return false;
                Lot home = h.LotHome;
                bool yes = false;
                GreyedOutTooltipCallback said = tip;
                try { SorHome(h, target.LotCurrent); yes = TestOrig(a, target, isAutonomous, ref tip); } finally { SorHome(h, home); }
                return SorAnswer(yes, said, ref tip);
            }
            public bool TestOrig(Sim a, MetalMineralPotionDisplayCase target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class SorCaseGemsHook  // MetalMineralPotionDisplayCase.PutAwayGems.Definition.Test
        {
            public bool TestHook(Sim a, MetalMineralPotionDisplayCase target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                if (TestOrig(a, target, isAutonomous, ref tip)) return true;
                Household h = SorEnter(a, target);
                if (h == null) return false;
                Lot home = h.LotHome;
                bool yes = false;
                GreyedOutTooltipCallback said = tip;
                try { SorHome(h, target.LotCurrent); yes = TestOrig(a, target, isAutonomous, ref tip); } finally { SorHome(h, home); }
                return SorAnswer(yes, said, ref tip);
            }
            public bool TestOrig(Sim a, MetalMineralPotionDisplayCase target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class SorCasePotionsHook  // MetalMineralPotionDisplayCase.PutAwayPotions.Definition.Test
        {
            public bool TestHook(Sim a, MetalMineralPotionDisplayCase target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                if (TestOrig(a, target, isAutonomous, ref tip)) return true;
                Household h = SorEnter(a, target);
                if (h == null) return false;
                Lot home = h.LotHome;
                bool yes = false;
                GreyedOutTooltipCallback said = tip;
                try { SorHome(h, target.LotCurrent); yes = TestOrig(a, target, isAutonomous, ref tip); } finally { SorHome(h, home); }
                return SorAnswer(yes, said, ref tip);
            }
            public bool TestOrig(Sim a, MetalMineralPotionDisplayCase target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class SorTerrOpenHook  // TerrariumDisplayCase.TerrariumDisplayCase_OpenInventory.Definition.Test
        {
            public bool TestHook(Sim a, TerrariumDisplayCase target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                if (TestOrig(a, target, isAutonomous, ref tip)) return true;
                Household h = SorEnter(a, target);
                if (h == null) return false;
                Lot home = h.LotHome;
                bool yes = false;
                GreyedOutTooltipCallback said = tip;
                try { SorHome(h, target.LotCurrent); yes = TestOrig(a, target, isAutonomous, ref tip); } finally { SorHome(h, home); }
                return SorAnswer(yes, said, ref tip);
            }
            public bool TestOrig(Sim a, TerrariumDisplayCase target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class SorTerrAddHook  // TerrariumDisplayCase.TerrariumDisplayCase_AddAllInsects.Definition.Test
        {
            public bool TestHook(Sim a, TerrariumDisplayCase target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                if (TestOrig(a, target, isAutonomous, ref tip)) return true;
                Household h = SorEnter(a, target);
                if (h == null) return false;
                Lot home = h.LotHome;
                bool yes = false;
                GreyedOutTooltipCallback said = tip;
                try { SorHome(h, target.LotCurrent); yes = TestOrig(a, target, isAutonomous, ref tip); } finally { SorHome(h, home); }
                return SorAnswer(yes, said, ref tip);
            }
            public bool TestOrig(Sim a, TerrariumDisplayCase target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class SorCabinetHook  // InsectTerrariumDisplayCabinet.OpenStorage.Definition.Test
        {
            public bool TestHook(Sim a, InsectTerrariumDisplayCabinet target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                if (TestOrig(a, target, isAutonomous, ref tip)) return true;
                Household h = SorEnter(a, target);
                if (h == null) return false;
                Lot home = h.LotHome;
                bool yes = false;
                GreyedOutTooltipCallback said = tip;
                try { SorHome(h, target.LotCurrent); yes = TestOrig(a, target, isAutonomous, ref tip); } finally { SorHome(h, home); }
                return SorAnswer(yes, said, ref tip);
            }
            public bool TestOrig(Sim a, InsectTerrariumDisplayCabinet target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class SorGlassHook  // CollectionDisplaySingleItem.ToggleGlassCover.Definition.Test
        {
            public bool TestHook(IActor a, CollectionDisplaySingleItem target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                if (TestOrig(a, target, isAutonomous, ref tip)) return true;
                Household h = SorEnter(a as Sim, target);
                if (h == null) return false;
                Lot home = h.LotHome;
                bool yes = false;
                GreyedOutTooltipCallback said = tip;
                try { SorHome(h, target.LotCurrent); yes = TestOrig(a, target, isAutonomous, ref tip); } finally { SorHome(h, home); }
                return SorAnswer(yes, said, ref tip);
            }
            public bool TestOrig(IActor a, CollectionDisplaySingleItem target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        // ---- laundry

        public class SorLaundryHook  // LaundryManager.IsAllowedToDoLaundryOnResidentialLot: washer, dryer, clothesline, hamper and clothes on the floor all ask it
        {
            public static bool AllowHook(IGameObject target, Sim actor) { return AllowOrig(target, actor) || SorMine(actor, target) && SorOn(); }
            public static bool AllowOrig(IGameObject target, Sim actor) { return false; }
        }

        // Fresh clothes are noted on the lot of the machine, but a Sim asks only his home lot for them. EA sends laundry of a laundromat home (WashingMachine,
        // Dryer); the same here, beside EA's own note, which the second home needs against washing twice.
        static LaundryManager SorLaundryHome(LaundryManager m)
        {
            Household h = Household.ActiveHousehold;
            if (m == null || h == null || h.LotHome == null || h.LotHome.LaundryManager == m || h.RealEstateManager == null) return null;
            foreach (Lot lot in LotManager.AllLots)
                if (lot.LaundryManager == m) return SorOwned(h, lot) && SorOn() ? h.LotHome.LaundryManager : null;
            return null;
        }

        public class SorWashedHook
        {
            public void WashHook(float timeoutMultiplier, float moodMultiplier, bool wasExpensiveWahserUsed)
            {
                WashOrig(timeoutMultiplier, moodMultiplier, wasExpensiveWahserUsed);
                LaundryManager home = SorLaundryHome((object)this as LaundryManager);
                if (home != null) home.OnWashCycleFinished(timeoutMultiplier, moodMultiplier, wasExpensiveWahserUsed);
            }
            public void WashOrig(float timeoutMultiplier, float moodMultiplier, bool wasExpensiveWahserUsed) { }
        }

        public class SorDriedHook
        {
            public void DryHook(float timeoutLength, bool wasExpensiveDryerUsed)
            {
                DryOrig(timeoutLength, wasExpensiveDryerUsed);
                LaundryManager home = SorLaundryHome((object)this as LaundryManager);
                if (home != null) home.OnDryerCycleFinished(timeoutLength, wasExpensiveDryerUsed);
            }
            public void DryOrig(float timeoutLength, bool wasExpensiveDryerUsed) { }
        }

        // ---- unfinished art: EA asks who lives on the lot, and here nobody does

        public class SorCanvasHook  // Easel.CanScrap
        {
            public bool ScrapHook(Sim s)
            {
                if (ScrapOrig(s)) return true;
                Easel e = (object)this as Easel;
                return SorMine(s, e) && e.CurrentCanvas != null && !e.InUse && e.CurrentCanvas.PaintingStage < 5 && SorOn();
            }
            public bool ScrapOrig(Sim s) { return false; }
        }

        public class SorChipHook  // SculptingStation.ScrapSculpture.Definition.Test
        {
            public bool TestHook(Sim a, SculptingStation target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                return TestOrig(a, target, isAutonomous, ref tip) || SorMine(a, target) && target.HasUnfinishedSculpture() && !target.InUse && SorOn();
            }
            public bool TestOrig(Sim a, SculptingStation target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class SorSellHook  // SculptingStation.Sell.Definition.Test
        {
            public bool TestHook(Sim a, SculptingStation target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                if (TestOrig(a, target, isAutonomous, ref tip)) return true;
                if (!SorMine(a, target) || !target.HasFinishedSculpture()) return false;
                GameObject work = ((SorSculptureFn)Bind(typeof(SorSculptureFn), target, sSorSculpture))();
                return work != null && !work.InteractionsDisabled && SorOn();
            }
            public bool TestOrig(Sim a, SculptingStation target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        // ---- beds: EA keeps one owned bed per lot in the beds themselves (RelinquishOwnershipOfBeds goes through one lot), and Sim.Bed for the last one.
        // Sim.Bed stays with the bed at home; the second home's bed knows its owner by its own field.

        public class SorSleepersHook  // SetBedOwnership.Definition.GetValidCandidates: the names in the order's list
        {
            public static List<Sim> ListHook(Lot lot)
            {
                List<Sim> list = ListOrig(lot);
                Household h = SorFamily(lot);
                if (h == null || list == null || list.Count > 0 || !SorOn()) return list;
                List<Sim> family = h.Sims;
                for (int i = 0; i < family.Count; i++) if (family[i].SimDescription.ChildOrAbove) list.Add(family[i]);
                return list;
            }
            public static List<Sim> ListOrig(Lot lot) { return null; }
        }

        public class SorBedRunHook  // SetBedOwnership.Run
        {
            public bool RunHook()
            {
                ImmediateInteraction<Sim, Bed> me = (object)this as ImmediateInteraction<Sim, Bed>;
                if (me == null || !SorMine(me.Actor, me.Target) || !SorOn()) return RunOrig();
                BedData part = sSorBedPart.GetValue(me.InteractionDefinition) as BedData;
                Sim s = me.SelectedObjects == null || me.SelectedObjects.Count == 0 ? null : me.SelectedObjects[0] as Sim;
                if (part == null || s == null) return false;
                Sim old = part.Owner;
                if (old != null && old != s)
                {
                    if (!TwoButtonDialog.Show(Localization.LocalizeString(Bed.GetLocalizationKey("AreYouSure"), s, old), LocalizationHelper.Yes, LocalizationHelper.No)) return false;
                    me.Target.RelinquishOwnership(old);
                }
                return SorClaim(me.Target, part, s);
            }
            public bool RunOrig() { return false; }
        }

        // Give the Sim this side of the bed, as EA's ClaimOwnership does at home: he leaves the other beds of the lot, and a partner of the same family takes a free side.
        internal static bool SorClaim(Bed bed, BedData part, Sim s)
        {
            if (bed == null || part == null || !SorMine(s, bed)) return false;
            Household h = s.Household;
            bool shared = bed is BedMultiPart;
            Sim mate = shared && s.Partner != null && s.Partner.Household == h ? s.Partner.CreatedSim : null;
            foreach (Bed b in bed.LotCurrent.GetObjects<Bed>())
            {
                b.RelinquishOwnership(s);
                if (mate != null) b.RelinquishOwnership(mate);
            }
            part.Owner = s;
            h.HouseholdSimsChanged += bed.HouseholdSimsChanged;  // EA's own: who leaves the family loses the bed
            BedData other = bed.PartComponent.GetOtherPart(part) as BedData;
            if (other == null) return true;
            if (!shared) other.Owner = s;  // a single bed has two sides for one sleeper
            else if (mate != null && other.Owner == null)
            {
                other.Owner = mate;
                h.HouseholdSimsChanged += bed.HouseholdSimsChanged;
            }
            return true;
        }

        static Bed SorBedOf(Sim s, Lot lot)
        {
            foreach (Bed b in lot.GetObjects<Bed>())
                if (b.PartComponent != null && b.PartComponent.PartDataList != null)
                    foreach (BedData d in b.PartComponent.PartDataList.Values) if (d != null && d.Owner == s) return b;
            return null;
        }

        // Every side is free, his own or his partner's.
        static bool SorFree(Bed bed, Sim s)
        {
            if (bed.PartComponent == null || bed.PartComponent.PartDataList == null) return false;
            foreach (BedData d in bed.PartComponent.PartDataList.Values)
                if (d != null && d.Owner != null && d.Owner != s && d.Owner.Partner != s.SimDescription) return false;
            return true;
        }

        // EA scores every bed but Sim.Bed with 0 while that one is at home, so nobody goes to bed in the second home by free will. For a bed on the lot the
        // Sim is on (nobody comes from elsewhere) EA is asked again:
        // - he owns a bed here: as if Sim.Bed were this one, so he takes his own.
        // - he owns none here (secondhomesleep, only the order Sleep): as if he owned no bed at all, EA's score for a free bed. A bed with a side that
        //   belongs to somebody else than him and his partner stays at 0. Who is tired enough is still EA's test (CanSleep).
        public class SorBedScoreHook  // BedSleep.BedSleepScoringFunction
        {
            // a hooked method shows its hook's attributes: without this EA does not find the score (Autonomy.FindAllScoringFunctions)
            [Sims3.Gameplay.Autonomy.ScoringFunction]
            public static float ScoreHook(Sim Actor, InteractionObjectPair interactionObjectPair)
            {
                float ea = ScoreOrig(Actor, interactionObjectPair);
                if (ea != 0f || Actor == null || interactionObjectPair == null) return ea;
                Bed bed = interactionObjectPair.Target as Bed;
                IGameObject home = Actor.Bed;
                if (bed == null || home == null || home == bed || bed.LotCurrent != Actor.LotCurrent || home.LotCurrent != Actor.LotHome || !SorMine(Actor, bed)) return ea;
                Bed here = ShortcutOn(kSorName) ? SorBedOf(Actor, bed.LotCurrent) : null;
                if (here == null && (interactionObjectPair.InteractionDefinition != BedSleep.Singleton || !SorFree(bed, Actor))) return ea;
                float now;
                try { Actor.Bed = here; now = ScoreOrig(Actor, interactionObjectPair); } finally { Actor.Bed = home; }
                return now != 0f && (here != null ? SorOn() : SorOn(kSorSleep, kSorSleepSlot)) ? now : ea;
            }
            public static float ScoreOrig(Sim Actor, InteractionObjectPair interactionObjectPair) { return 0f; }
        }

        public class SorBedGoneHook  // Bed.Dispose: EA takes Sim.Bed from every owner, though that may be the bed at home
        {
            public void GoneHook()
            {
                try
                {
                    Bed b = (object)this as Bed;
                    if (b != null && SorFamily(b.LotCurrent) != null && ShortcutOn(kSorName))
                    {
                        List<Sim> owners = new List<Sim>(b.BedOwners());
                        for (int i = 0; i < owners.Count; i++) if (owners[i].Bed != b) b.RelinquishOwnership(owners[i]);
                    }
                }
                catch (Exception e) { SorError("bed gone", e); }
                GoneOrig();
            }
            public void GoneOrig() { }
        }

        // ---- alarm clock: EA's callback throws every clock off the Sim that isn't at LotHome

        static List<AlarmClock> SorClocks(Sim s)
        {
            List<AlarmClock> there = new List<AlarmClock>();
            if (s == null || s.HasBeenDestroyed || s.Household == null || s.WakeupAlarmClocks == null || !s.IsSelectable) return there;
            if (s.SimDescription.DeathStyle != SimDescription.DeathType.None && !s.SimDescription.IsPlayableGhost) return there;
            foreach (IAlarmClock i in s.WakeupAlarmClocks)
            {
                AlarmClock c = i as AlarmClock;
                if (c != null && !c.HasBeenDestroyed && SorOwned(s.Household, c.LotCurrent)) there.Add(c);
            }
            return there;
        }

        // One ring as at home: heard in the room, wakes the Sim himself, disturbs others who sleep there.
        static void SorRing(AlarmClock c, Sim s)
        {
            c.IsRinging = true;
            try
            {
                Audio.StartObjectSound(c.ObjectId, c.SoundName, false);
                VisualEffect.FireOneShotEffect(c.RingEffect, c, Slot.FXJoint_0, VisualEffect.TransitionType.SoftTransition);
                if (!c.ShouldVibrate) return;
                StateMachineClient m = StateMachineClient.Acquire(c, "AlarmClock");
                m.SetActor("AlarmClock", c);
                m.EnterState("AlarmClock", "Enter");
                if (s.LotCurrent == c.LotCurrent && s.RoomId == c.RoomId) { if (s.IsSleeping) s.AddExitReason(ExitReason.Canceled); }
                else
                {
                    List<Sim> near = new List<Sim>(c.LotCurrent.GetSims());
                    for (int i = 0; i < near.Count; i++)
                    {
                        Sim o = near[i];
                        if (o.RoomId == c.RoomId && o.IsSleeping) ReactToDisturbance.NoiseBroadcastCallback(o, c, true, Origin.FromAlarmClock, false);
                    }
                }
                m.RequestState("AlarmClock", "Ring");
                m.RequestState("AlarmClock", "Exit");
            }
            finally { c.IsRinging = false; }
        }

        // The rings wait, so no loop here keeps an enumerator: a save could not write it.
        public class SorRingHook  // AlarmClock.SetAlarmClock.AlarmWakeUp.AlarmWakeUpCallback
        {
            public void RingHook()
            {
                Sim s = sSorWaker.GetValue(this) as Sim;
                List<AlarmClock> there = SorClocks(s);
                if (there.Count == 0 || !SorOn()) { RingOrig(); return; }
                AlarmHandle old = s.WakeupAlarm;
                for (int i = 0; i < there.Count; i++) s.WakeupAlarmClocks.Remove(there[i]);
                try { if (s.WakeupAlarmClocks.Count > 0) RingOrig(); }  // the clocks at home
                finally { for (int i = 0; i < there.Count; i++) if (!s.WakeupAlarmClocks.Contains(there[i])) s.WakeupAlarmClocks.Add(there[i]); }
                if (s.HasBeenDestroyed) return;
                if (s.WakeupAlarm == old || s.WakeupAlarm == AlarmHandle.kInvalidHandle)  // EA's part has not set tomorrow's
                {
                    float hours = s.HoursUntilWakeupTime;
                    if (hours == float.MaxValue) hours = SimClock.HoursUntil(Sim.DefaultWakeupTime);
                    s.WakeupAlarm = s.AddAlarm(hours, TimeUnit.Hours, (AlarmTimerCallback)Bind(typeof(AlarmTimerCallback), this, sSorRing), "Alarm Clock: Wake Up Time", AlarmType.AlwaysPersisted);
                }
                for (int i = 0; i < there.Count; i++)
                    try { if (!there[i].HasBeenDestroyed) SorRing(there[i], s); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { SorError("alarm ring", e); }
            }
            public void RingOrig() { }
        }

        // ---- door locks: a lock with a list of names drops who leaves the family; EA listens to the household living on the lot

        static void SorListen(CommonDoor d, bool listen)
        {
            Household h = d == null ? null : SorFamily(d.LotCurrent);
            if (h == null || listen && !SorOn()) return;
            Household.HouseholdSimsChangedCallback left = (Household.HouseholdSimsChangedCallback)Bind(typeof(Household.HouseholdSimsChangedCallback), d, sSorLeft);
            h.HouseholdSimsChanged -= left;
            if (listen) h.HouseholdSimsChanged += left;
        }

        public class SorDoorListHook  // CommonDoor.SetHouseholdCallback
        {
            public void SetHook() { SetOrig(); SorListen((object)this as CommonDoor, true); }
            public void SetOrig() { }
        }

        public class SorDoorOffHook  // CommonDoor.RemoveHouseholdCallback
        {
            public void OffHook() { OffOrig(); SorListen((object)this as CommonDoor, false); }
            public void OffOrig() { }
        }

        // ---- the sale: EA clears neither owners nor locks of a lot; whoever comes next would find locked doors. Only what this family set goes.

        // <Name>Check run | result, for the harness: the hooks that are missing; the counters (also to the log, for the queue).
        public static object SecondhomeordersCheck(string what) { return SorCheck(kSorName, kSorSlot, what); }
        public static object SecondhomesleepCheck(string what) { return SorCheck(kSorSleep, kSorSleepSlot, what); }

        static object SorCheck(string sw, int slot, string what)
        {
            string state = " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            if (what != "result") return sw + " check" + state + "hooks missing: " + (SorHooks == "" ? "none" : SorHooks) + "; verdict: " + (SorHooks == "" ? "OK" : "UNEXPECTED");
            int[] c = PatchCounters();
            string line = sw + " result" + state + "would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }

        internal static void SorClear(Household h, Lot lot)
        {
            foreach (Bed b in lot.GetObjects<Bed>())
                foreach (Sim s in b.BedOwners()) if (s != null && s.Household == h) b.RelinquishOwnership(s);
            foreach (Sim s in h.Sims)
                foreach (IAlarmClock i in new List<IAlarmClock>(s.WakeupAlarmClocks))
                {
                    AlarmClock c = i as AlarmClock;
                    if (c != null && c.LotCurrent == lot) c.RemoveSim(s);
                }
            foreach (CommonDoor d in lot.GetObjects<CommonDoor>()) if (SorOurLock(h, d)) d.SetLockType(CommonDoor.tLock.Anybody);
        }

        static bool SorOurLock(Household h, CommonDoor d)
        {
            if (d.LockType == CommonDoor.tLock.Anybody || d.LockType == CommonDoor.tLock.VIPRoom) return false;
            if (d.LockType != CommonDoor.tLock.OwnerList) return d.LockOwner != null && d.LockOwner.Household == h;  // no owner: built in (tomb doors)
            foreach (SimDescription s in h.AllSimDescriptions) if (d.OwnerList.Contains(s.SimDescriptionId)) return true;
            return d.OwnerList.Count == 0;  // everybody on it has left the family
        }

        static void SorSold(RealEstateManager m, Lot lot)
        {
            try { if (m != null && SorOwned(m.OwningHousehold, lot) && SorOn()) SorClear(m.OwningHousehold, lot); }
            catch (Exception e) { SorError("sale", e); }
        }

        // Moving into the second home goes another way (PropertyData.MoveHomeLot) and keeps everything.
        public class SorSaleHook  // RealEstateManager.SellProperty
        {
            public void SellHook(IPropertyData data, bool showForceSaleTns)
            {
                PropertyData p = data as PropertyData;
                if (p != null && p.World == GameUtils.GetCurrentWorld()) SorSold((object)this as RealEstateManager, LotManager.GetLot(p.LotId));
                SellOrig(data, showForceSaleTns);
            }
            public void SellOrig(IPropertyData data, bool showForceSaleTns) { }
        }

        public class SorResortHook  // RealEstateManager.ConvertToResort
        {
            public void ResortHook(Lot lot) { SorSold((object)this as RealEstateManager, lot); ResortOrig(lot); }
            public void ResortOrig(Lot lot) { }
        }
    }
}
