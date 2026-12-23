using System;
using System.Collections;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    // departguard (tuning kDepartGuard, ON by default, crash guard; docs/12309).
    //
    // [verified, decompiled] GameStates.SwitchWorlds calls MiniSimDescription.AddMiniSims and only then
    // Bin.ExportHouseholdForTravel. AddMiniSims goes through every Sim of the town with no catch per Sim, SwitchWorlds has one
    // empty catch around everything, and the game travels all the same. One error for one townie: no family in the new world.
    // On the way home the same catch also skips SetLoadFileName(home world). The edit-another-town switch has the same loop.
    //
    // 1. Cause: a parent entry in a family tree with neither a Sim nor a mini Sim. SimDescription.Dispose only clears the
    //    entry's Sim, the entry stays linked to the children; a family deleted from the library together with its lot
    //    (Bin.DeleteLot does not take the tree apart, Bin.DeleteHousehold does) leaves such entries behind.
    //    Genealogy.IsFatherSideUncle / IsMotherSideUncle read that parent's sex with no test. Here such a parent is passed
    //    over (sex unknown, so neither side); all other parents are answered as EA does.
    // 2. Guard: the two steps of the loop (baby of a pregnant foreign Sim, mini record) run under their own catch. The Sim
    //    that throws is skipped, counted and logged (step and type of the error, no name); EA's loop goes on.
    //    A new record that failed half-way was never listed, so the tree entry gets its Sim back and forgets that record.
    //    A mother with no Sim object keeps her pregnancy; a birth that failed after a baby was recorded is ended, so
    //    that the same baby is not born again on the next trip.
    // 3. An error in the export of the family itself is logged and passed on: EA has no clean way back at that point.
    // A reset request is never held back.
    public static partial class Fixes
    {
        const int kDpgWould = 116643, kDpgFixed = 116644, kDpgErrors = 116645, kDpgMini = 116646, kDpgBaby = 116647,
            kDpgNoMother = 116648, kDpgTree = 116649, kDpgExport = 116650, kDpgSims = 116651;
        static readonly FieldInfo sDpgMinis = typeof(MiniSimDescription).GetField("sMiniSims", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);

        static void ApplyDepartGuard()
        {
            if (sDpgMinis == null) AppliedLog().Add("departguard: not found: MiniSimDescription.sMiniSims");
            Patch(typeof(MiniSimDescription), "UpdateMiniSim", new Type[] { typeof(SimDescription) }, typeof(DpgMiniHook), "MiniHook", "MiniOrig");
            Patch(typeof(MiniSimDescription), "FixUpForeignPregnantSims", new Type[] { typeof(SimDescription) }, typeof(DpgMiniHook), "BabyHook", "BabyOrig");
            Patch(typeof(Genealogy), "IsFatherSideUncle", new Type[] { typeof(Genealogy), typeof(Genealogy) }, typeof(DpgTreeHook), "FatherHook", "FatherOrig");
            Patch(typeof(Genealogy), "IsMotherSideUncle", new Type[] { typeof(Genealogy), typeof(Genealogy) }, typeof(DpgTreeHook), "MotherHook", "MotherOrig");
            Patch(typeof(Bin), "ExportHouseholdForTravel", new Type[] { typeof(Household) }, typeof(DpgBinHook), "ExportHook", "ExportOrig");
        }

        // A step of the loop threw. True = skip this Sim, false = let it go (EA's behavior).
        static bool DpgThrew(string step, int slot, Exception e)
        {
            if (e is ResetException) return false;
            int[] c = PatchCounters();
            bool on = ShortcutOn("departguard");
            c[slot]++;
            c[on ? kDpgFixed : kDpgWould]++;
            DiagLine("departguard: " + e.GetType().Name + " in " + step + (on ? ": this Sim skipped, the others go on" : ": switch off, EA's loop ends here"));
            return on;
        }

        static int DpgMiniCount()
        {
            ICollection minis = sDpgMinis == null ? null : sDpgMinis.GetValue(null) as ICollection;
            return minis == null ? 0 : minis.Count;
        }

        static int DpgFamilyCount(SimDescription desc)
        {
            return desc == null || desc.Household == null ? 0 : desc.Household.AllSimDescriptions.Count;
        }

        // A parent entry with neither Sim nor mini Sim.
        static bool DpgHasEmptyParent(Genealogy nephew)
        {
            if (nephew == null || nephew.Parents == null) return false;
            foreach (Genealogy p in nephew.Parents) if (p == null || p.IMiniSimDescription == null) return true;
            return false;
        }

        // EA's question for the parents that are somebody; an empty parent is passed over.
        static bool DpgSideUncle(Genealogy uncle, Genealogy nephew, bool motherSide)
        {
            foreach (Genealogy p in nephew.Parents)
            {
                if (p == null || p.IMiniSimDescription == null || p.IMiniSimDescription.IsFemale != motherSide) continue;
                foreach (IGenealogy i in p.ISiblings)
                {
                    Genealogy s = i as Genealogy;
                    if (s != null && (s == uncle || s.Spouse == uncle)) return true;
                }
            }
            return false;
        }

        // True = answered here.
        static bool DpgTree(Genealogy nephew)
        {
            if (!DpgHasEmptyParent(nephew)) return false;
            PatchCounters()[kDpgTree]++;
            return ShortcutOn("departguard");
        }

        public class DpgMiniHook
        {
            public static bool MiniHook(SimDescription desc)
            {
                PatchCounters()[kDpgSims]++;
                bool listed = desc != null && MiniSimDescription.IsIdUsed(desc.SimDescriptionId);
                try { return MiniOrig(desc); }
                catch (Exception e)
                {
                    if (!DpgThrew("the mini record", kDpgMini, e)) throw;
                    try
                    {
                        if (desc != null && !listed && desc.Genealogy != null && !MiniSimDescription.IsIdUsed(desc.SimDescriptionId))
                        {
                            desc.Genealogy.ClearMiniSimDescription();
                            desc.Genealogy.SetSimDescription(desc);
                        }
                    }
                    catch (Exception) { PatchCounters()[kDpgErrors]++; }
                    return true;  // "picture is there": EA then asks for none, which would look up the missing record
                }
            }
            public static bool MiniOrig(SimDescription desc) { return false; } // receives MiniSimDescription.UpdateMiniSim

            public static void BabyHook(SimDescription desc)
            {
                if (desc == null || desc.Pregnancy == null) { if (desc != null) BabyOrig(desc); return; }
                Sim mom = desc.Pregnancy.Mom;
                bool noMother = mom == null || mom.SimDescription == null;
                int minis = DpgMiniCount(), family = DpgFamilyCount(desc);
                try { BabyOrig(desc); }
                catch (Exception e)
                {
                    if (noMother) PatchCounters()[kDpgNoMother]++;
                    if (!DpgThrew(noMother ? "the baby (mother has no Sim object, pregnancy kept)" : "the baby", kDpgBaby, e)) throw;
                    if (noMother || (DpgMiniCount() <= minis && DpgFamilyCount(desc) <= family)) return;  // nothing born: she stays pregnant
                    try { desc.ClearPregnancyData(); }
                    catch (Exception)
                    {
                        PatchCounters()[kDpgErrors]++;
                        try { desc.NullOutPregnancy(); } catch (Exception) { PatchCounters()[kDpgErrors]++; }
                    }
                }
            }
            public static void BabyOrig(SimDescription desc) { } // receives MiniSimDescription.FixUpForeignPregnantSims
        }

        public class DpgTreeHook
        {
            public static bool FatherHook(Genealogy uncle, Genealogy nephew)
            {
                return DpgTree(nephew) ? DpgSideUncle(uncle, nephew, false) : FatherOrig(uncle, nephew);
            }
            public static bool FatherOrig(Genealogy uncle, Genealogy nephew) { return false; } // receives Genealogy.IsFatherSideUncle

            public static bool MotherHook(Genealogy uncle, Genealogy nephew)
            {
                return DpgTree(nephew) ? DpgSideUncle(uncle, nephew, true) : MotherOrig(uncle, nephew);
            }
            public static bool MotherOrig(Genealogy uncle, Genealogy nephew) { return false; } // receives Genealogy.IsMotherSideUncle
        }

        public class DpgBinHook
        {
            public static void ExportHook(Household household)
            {
                try { ExportOrig(household); }
                catch (Exception e)
                {
                    if (!(e is ResetException))
                    {
                        PatchCounters()[kDpgExport]++;
                        DiagLine("departguard: " + e.GetType().Name + " in the export of the family: EA travels without it");
                    }
                    throw;
                }
            }
            public static void ExportOrig(Household household) { } // receives Bin.ExportHouseholdForTravel
        }
    }
}
