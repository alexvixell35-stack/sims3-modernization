using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects;
using Sims3.SimIFace;
using Sims3.UI;
using Sims3.UI.GameEntry;

namespace Ts3Fixes
{
    // libmergeurns (tuning kLibMergeUrns, ON by default, EA bug fix + guard; docs/2756). Edit Town: merging a library
    // household into a household that lives on a lot (BinCommon.MergeHouseholdFromExportBin, 3 arguments).
    //
    // 1. [verified, decompiled BinCommon] The normal place path (PlaceFromExportBin) runs CreateActors, CreateInventories,
    //    UpdateImportedUrnstones, PostImport. UpdateImportedUrnstones re-links a ghost member's own urn (carried in the
    //    inventory) to the new description and gives every other carried urn's dead Sim an id that is unique in this town
    //    (SimDescription.MakeUniqueId + Household.AddOldIdToDescription). The merge path never calls it: after a merge a
    //    playable ghost's urn still points at the stale library copy of that Sim, and a carried urn's dead Sim can share its
    //    id with a Sim or MiniSim already in the town (wrong Sim found by id).
    //    Fix: right after EA's CreateSimInventories inside the merge, the same two rules run for the merged Sims'
    //    inventories only. EA's method itself is not called: it also walks the target lot's urns and every Sim of the
    //    household, which in a merge are the town's own residents. An id changes only when EA's own test
    //    (IsSimDescriptionIdUnique) says it is taken.
    // 2. [verified] The merge shows the "Processing" dialog and closes it only on its last line, with no try / finally:
    //    a throw in between leaves the dialog up. Guard: on a throw the dialog is closed and the old-id map cleared (the two
    //    unconditional lines of EA's tail), then the exception goes on to the caller unchanged.
    // Not done here (docs/2756): the genealogy of a carried urn's dead Sim is not re-linked by the merge path either.
    // Scope: Edit Town only. The hooks go in only when the switch is on at load.
    //
    // Counters: [28864] would (switch off: an urn EA's merge left stale, or a merge that threw), [28865] fixed, [28866] errors.
    public static partial class Fixes
    {
        const int kLmuWould = 28864, kLmuFixed = 28865, kLmuErrors = 28866;
        static int sLmuDepth;  // > 0 inside EA's merge

        static void ApplyLibMergeUrns()
        {
            if (!ShortcutOn("libmergeurns")) return;
            Type bin = typeof(ExportBinContents).Assembly.GetType("Sims3.Gameplay.BinCommon");  // internal class
            if (bin == null) { AppliedLog().Add("libmergeurns: not found: Sims3.Gameplay.BinCommon"); return; }
            Patch(bin, "MergeHouseholdFromExportBin", new Type[] { typeof(ExportBinContents), typeof(Lot), typeof(bool) }, typeof(LmuHook), "MergeHook", "MergeOrig");
            Patch(bin, "CreateSimInventories", new Type[] { typeof(List<SimDescription>), typeof(HouseholdContents), typeof(List<ulong>) }, typeof(LmuHook), "InvHook", "InvOrig");
        }

        // Pure (also used by the check), EA's rule in UpdateImportedUrnstones for one carried urn: 0 = nothing to do,
        // 1 = the carrier's own urn (the carrier is dead and the urn names its old or new id) pointing at another
        // description: re-link, 2 = another dead Sim whose id is taken in this town: new id.
        internal static int LmuUrnPlan(bool carrierDead, ulong deadId, ulong carrierId, ulong carrierOldId, bool sameDescription, bool idUnique)
        {
            if (carrierDead && (deadId == carrierOldId || deadId == carrierId)) return sameDescription ? 0 : 1;
            return idUnique ? 0 : 2;
        }

        // A dead Sim's id made unique, EA's MakeUniqueID. True when the id was taken (counted as would when off).
        static bool LmuDeadId(SimDescription dead)
        {
            if (dead == null || dead.IsSimDescriptionIdUnique(dead.SimDescriptionId)) return false;
            int[] c = PatchCounters();
            if (!ShortcutOn("libmergeurns")) { c[kLmuWould]++; return true; }
            ulong old = dead.SimDescriptionId;
            dead.MakeUniqueId();
            Household.AddOldIdToDescription(old, dead);
            c[kLmuFixed]++;
            return true;
        }

        static void LmuUrns(List<SimDescription> merged)
        {
            if (merged == null) return;
            int[] c = PatchCounters();
            bool on = ShortcutOn("libmergeurns");
            foreach (SimDescription sd in merged)
            {
                Sim a = sd == null ? null : sd.CreatedSim;
                if (a == null || a.Inventory == null) continue;
                foreach (Urnstone u in a.Inventory.FindAll<Urnstone>(false))
                {
                    SimDescription dead = u == null ? null : u.DeadSimsDescription;
                    if (dead == null) continue;
                    int plan = LmuUrnPlan(sd.DeathStyle != SimDescription.DeathType.None, dead.SimDescriptionId, sd.SimDescriptionId, sd.OldSimDescriptionId, dead == sd, true);
                    if (plan == 1)
                    {
                        if (on) { u.DeadSimsDescription = sd; c[kLmuFixed]++; } else c[kLmuWould]++;
                    }
                    else if (dead != sd) LmuDeadId(dead);
                }
            }
        }

        // The merge threw: closes EA's progress dialog and clears its id map; the caller then lets the exception go on.
        // A method of its own: a try inside the hook's catch would make its `throw;` raise ExecutionEngineException (docs/5600).
        static void LmuCleanUp()
        {
            int[] c = PatchCounters();
            if (!ShortcutOn("libmergeurns")) { c[kLmuWould]++; return; }
            try { ProgressDialog.Close(); Household.CleanupOldIdToNewSimDescriptionMap(); c[kLmuFixed]++; }
            catch (Exception) { c[kLmuErrors]++; }
        }

        public class LmuHook
        {
            public static PlaceResult MergeHook(ExportBinContents exportBinItem, Lot lot, bool showConfirmDialog)
            {
                sLmuDepth++;
                try { return MergeOrig(exportBinItem, lot, showConfirmDialog); }
                catch (ResetException) { throw; }
                catch (Exception)
                {
                    LmuCleanUp();
                    throw;
                }
                finally { sLmuDepth--; }
            }
            public static PlaceResult MergeOrig(ExportBinContents exportBinItem, Lot lot, bool showConfirmDialog) { return PlaceResult.ContentFailure; } // receives BinCommon.MergeHouseholdFromExportBin(ExportBinContents, Lot, bool)

            public static void InvHook(List<SimDescription> sims, HouseholdContents contents, List<ulong> indexMap)
            {
                InvOrig(sims, contents, indexMap);
                if (sLmuDepth <= 0) return;
                try { LmuUrns(sims); } catch (Exception) { PatchCounters()[kLmuErrors]++; }
            }
            public static void InvOrig(List<SimDescription> sims, HouseholdContents contents, List<ulong> indexMap) { } // receives BinCommon.CreateSimInventories
        }

        // LibMergeUrnsCheck (harness, docs/2756).
        //   force   forced repro: a throw-away SimDescription (in no household, no urn object made) with the id of an NPC in
        //           the world, the state of a carried urn's dead Sim whose id is taken; the fix's id step runs on it. One
        //           line "libmergeurns force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". The old-id map is put back.
        //   result  one line "libmergeurns result (switch on|off): would 28864=, fixed 28865=, errors 28866=" (also to
        //           ts3native.log for the queue's logRequire)
        public static object LibMergeUrnsCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("libmergeurns");
            string sw = "(switch " + (on ? "on" : "off") + ")";
            if (what == "result")
            {
                string line = "libmergeurns result " + sw + ": would " + kLmuWould + "=" + c[kLmuWould] + ", fixed " + kLmuFixed + "=" + c[kLmuFixed]
                    + ", errors " + kLmuErrors + "=" + c[kLmuErrors];
                DiagLine(line);
                return line;
            }
            if (what != "force") return "libmergeurns <force|result>";
            bool rows = LmuUrnPlan(true, 7, 9, 7, false, true) == 1 && LmuUrnPlan(true, 9, 9, 7, false, true) == 1 && LmuUrnPlan(true, 9, 9, 7, true, true) == 0
                && LmuUrnPlan(false, 9, 9, 7, false, false) == 2 && LmuUrnPlan(true, 5, 9, 7, false, false) == 2 && LmuUrnPlan(true, 5, 9, 7, false, true) == 0
                && LmuUrnPlan(false, 5, 9, 7, false, true) == 0;
            SimDescription npc = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || s.IsSelectable || s.SimDescription == null) continue;
                if (SimDescription.Find(s.SimDescription.SimDescriptionId) == s.SimDescription) { npc = s.SimDescription; break; }
            }
            if (npc == null) return "libmergeurns force " + sw + ": no NPC Sim in the world; verdict: NOBUG";
            bool hadMap = Household.sOldIdToNewSimDescriptionMap != null;
            ulong id = npc.SimDescriptionId;
            SimDescription dead = new SimDescription();
            dead.SimDescriptionId = id;
            int w0 = c[kLmuWould], f0 = c[kLmuFixed], e0 = c[kLmuErrors];
            bool taken = LmuDeadId(dead);
            bool same = dead.SimDescriptionId == id, uniqueNow = dead.IsSimDescriptionIdUnique(dead.SimDescriptionId);
            if (!hadMap) Household.CleanupOldIdToNewSimDescriptionMap(); else if (Household.sOldIdToNewSimDescriptionMap != null) Household.sOldIdToNewSimDescriptionMap.Remove(id);
            bool npcKept = npc.SimDescriptionId == id;
            int would = c[kLmuWould] - w0, fixd = c[kLmuFixed] - f0, err = c[kLmuErrors] - e0;
            string verdict = !rows || !taken || !npcKept || err > 0 ? "NOBUG" : would > 0 && fixd == 0 && same && !uniqueNow ? "BROKEN"
                : fixd > 0 && would == 0 && !same && uniqueNow ? "FIXED" : "NOBUG";
            return "libmergeurns force " + sw + ": rows=" + rows + ", dead Sim of a carried urn with an id taken in this town: id kept=" + same + ", unique now=" + uniqueNow
                + ", town Sim's id untouched=" + npcKept + ", would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
        }
    }
}
