using System;
using System.Collections.Generic;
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
    //    (Bin.DeleteLot does not take the tree apart, Bin.DeleteHousehold does) leaves such entries behind, and so does a horse
    //    sold at the equestrian center when the center does not keep her (EquestrianCenter disposes her).
    //    Genealogy.IsFatherSideUncle / IsMotherSideUncle read that parent's sex with no test. Here such a parent is passed
    //    over (sex unknown, so neither side); all other parents are answered as EA does.
    // 2. Guard: the two steps of the loop (baby of a pregnant foreign Sim, mini record) run under their own catch. The Sim
    //    that throws is skipped, counted and logged (step and type of the error, no name); EA's loop goes on.
    //    A new record that failed half-way was never listed, so the tree entry gets its Sim back and forgets that record.
    //    A pregnancy is ended only when a newborn of hers is really there (in a household or in the mini Sim list), so that
    //    the same baby is not born again on the next trip. In every other case she stays pregnant, and a half-made newborn
    //    that is in neither place is taken out of the family tree again.
    // 3. An error in the export of the family itself is logged and passed on: EA has no clean way back at that point.
    // A reset request is never held back.
    public static partial class Fixes
    {
        const int kDpgWould = 116643, kDpgFixed = 116644, kDpgErrors = 116645, kDpgMini = 116646, kDpgBaby = 116647,
            kDpgNoMother = 116648, kDpgTree = 116649, kDpgExport = 116650, kDpgSims = 116651;

        static void ApplyDepartGuard()
        {
            Patch(typeof(MiniSimDescription), "UpdateMiniSim", new Type[] { typeof(SimDescription) }, typeof(DpgMiniHook), "MiniHook", "MiniOrig");
            Patch(typeof(MiniSimDescription), "FixUpForeignPregnantSims", new Type[] { typeof(SimDescription) }, typeof(DpgMiniHook), "BabyHook", "BabyOrig");
            Patch(typeof(Genealogy), "IsFatherSideUncle", new Type[] { typeof(Genealogy), typeof(Genealogy) }, typeof(DpgTreeHook), "FatherHook", "FatherOrig");
            Patch(typeof(Genealogy), "IsMotherSideUncle", new Type[] { typeof(Genealogy), typeof(Genealogy) }, typeof(DpgTreeHook), "MotherHook", "MotherOrig");
            Patch(typeof(Bin), "ExportHouseholdForTravel", new Type[] { typeof(Household) }, typeof(DpgBinHook), "ExportHook", "ExportOrig");
        }

        // Harness check (docs/12309), read-only. result: one line, also to ts3native.log for the queue's logRequire.
        public static object DepartGuardCheck(string what)
        {
            if (what != "result") return "departguard <result>";
            int[] c = PatchCounters();
            string line = "departguard result (switch " + (ShortcutOn("departguard") ? "on" : "off") + "): would " + kDpgWould + "=" + c[kDpgWould] + ", fixed " + kDpgFixed + "=" + c[kDpgFixed]
                + ", errors " + kDpgErrors + "=" + c[kDpgErrors] + ", skipped " + (c[kDpgMini] + c[kDpgBaby]) + ", export errors " + c[kDpgExport] + ", seen " + c[kDpgSims];
            DiagLine(line);
            return line;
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

        static List<Genealogy> DpgChildren(SimDescription desc)
        {
            return desc.Genealogy == null || desc.Genealogy.Children == null ? new List<Genealogy>() : new List<Genealogy>(desc.Genealogy.Children);
        }

        // After a birth that threw. True = at least one newborn is really there. A newborn that is in no household and not in
        // the mini Sim list is nobody's: it is unlinked and disposed, else the next try leaves a second child in the tree.
        static bool DpgNewbornThere(SimDescription desc, List<Genealogy> before)
        {
            bool there = false;
            foreach (Genealogy child in DpgChildren(desc))
            {
                bool old = false;
                foreach (Genealogy g in before) if (ReferenceEquals(g, child)) { old = true; break; }
                if (old || child == null) continue;
                SimDescription baby = child.SimDescription;
                IMiniSimDescription mini = child.IMiniSimDescription;
                if ((baby != null && baby.Household != null) || (mini != null && MiniSimDescription.IsIdUsed(mini.SimDescriptionId))) { there = true; continue; }
                foreach (Genealogy parent in new List<Genealogy>(child.Parents)) if (parent != null) parent.RemoveDirectRelation(child);
                if (baby != null) baby.Dispose();
            }
            return there;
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
                if (desc == null && ShortcutOn("departguard")) return;  // the next step of the loop counts and skips it
                if (desc == null || desc.Pregnancy == null) { BabyOrig(desc); return; }
                Sim mom = desc.Pregnancy.Mom;
                bool noMother = mom == null || mom.SimDescription == null;
                List<Genealogy> before = DpgChildren(desc);
                try { BabyOrig(desc); }
                catch (Exception e)
                {
                    if (noMother) PatchCounters()[kDpgNoMother]++;
                    if (!DpgThrew(noMother ? "the baby (mother has no Sim object, pregnancy kept)" : "the baby", kDpgBaby, e)) throw;
                    bool there = false;
                    try { there = DpgNewbornThere(desc, before); }
                    catch (Exception) { PatchCounters()[kDpgErrors]++; }
                    if (!there || desc.Pregnancy == null) return;  // nobody born: she stays pregnant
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
