using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // tripimportguard (tuning kTripImportGuard, ON by default, crash guard; docs/2748). Narrow: EA's import is not
    // restructured, replaced or reordered. This is the maintainer's travel-import path: needs the maintainer's review.
    //
    // [verified, decompiled GameStates] On the way home GameStates.ImportTravellingHousehold starts with
    // mDeadSims = copy of mTravelerIds and its EndVacation loop takes an id off only as the first statement of that Sim's
    // turn. The whole method is one try { } catch (Exception) { }. PostTravelingFixUp then treats every id still listed as
    // "died abroad": Household.Remove and, with no grave, SimDescription.Dispose, on the HOME descriptions. So one
    // exception in traveller k's turn (MergeTravelInformation's field copies, LoadBuffsFromTravel, MergePregnancyInformation,
    // Bin.ImportSim's outfit / inventory import) leaves travellers k+1..n listed, and they are removed and disposed though
    // they came back alive: the long-known "family members vanish after a trip".
    //
    // Guard, two layers, both only inside ImportTravellingHousehold while the trip state is EndVacation:
    // 1. Per Sim: the four per-Sim steps EA calls in that loop run under their own catch. A throw in one of them ends that
    //    step for that Sim only; EA's loop goes on with the next statement, so the other travellers are processed and
    //    EA's own tail (return-home set-up, family inventory, funds merge, temp household clean-up) still runs.
    // 2. Dead list: after EA's method returns, every id that was in the imported travel household (its ids are noted when
    //    Bin.ImportHouseholdForTravel returns) is taken off mDeadSims. EA's rule is "in the returning household = came back";
    //    this applies the same rule when an exception elsewhere in the loop cut it short. After a full EA run none is left.
    // Left alone on purpose: an import that returned no household (EA throws before the loop: nothing proves who came back),
    // the temp household and ReturningFromWorld when EA's tail did not run, travellers not in the returning household
    // (given away or dead abroad: EA's removal). Outside the import the four methods run exactly as before.
    // Only the active household travels; nothing is teleported or faked; the save keeps Sims EA would have deleted by mistake.
    //
    // Counters: [28728] would (switch off: a per-Sim step threw, or a returned traveller left on the dead list), [28729]
    // fixed (a throw contained, or a returned traveller taken off the dead list), [28730] errors, [28731] per-Sim step
    // throws seen (on or off), [28732] returned travellers found on the dead list (on or off), [28733] imports that
    // returned no household on a trip home (left to EA). Check: TripImportGuardCheck (below).
    public static partial class Fixes
    {
        const int kTigWould = 28728, kTigFixed = 28729, kTigErrors = 28730, kTigThrows = 28731, kTigListed = 28732, kTigNoImport = 28733;
        static readonly FieldInfo sTigData = typeof(GameStates).GetField("sTravelData", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        static int sTigDepth;               // > 0 inside GameStates.ImportTravellingHousehold
        static List<ulong> sTigImported;    // ids of the imported travel household of this import
        static string sTigLast = "";        // last contained / seen throw, for the check

        static void ApplyTripImportGuard()
        {
            if (!ShortcutOn("tripimportguard")) return;
            if (sTigData == null) AppliedLog().Add("tripimportguard: not found: GameStates.sTravelData");
            Patch(typeof(GameStates), "ImportTravellingHousehold", Type.EmptyTypes, typeof(TigHook), "ImportHook", "ImportOrig");
            Patch(typeof(Bin), "ImportHouseholdForTravel", Type.EmptyTypes, typeof(TigHook), "BinHook", "BinOrig");
            Patch(typeof(Bin), "ImportSim", new Type[] { typeof(SimDescription), typeof(Vector3), typeof(ulong) }, typeof(TigHook), "SimHook", "SimOrig");
            Patch(typeof(SimDescription), "MergeTravelInformation", new Type[] { typeof(SimDescription) }, typeof(TigMergeHook), "MergeHook", "MergeOrig");
            Patch(typeof(SimDescription), "MergePregnancyInformation", new Type[] { typeof(SimDescription) }, typeof(TigMergeHook), "PregHook", "PregOrig");
            Patch(typeof(BuffManager), "LoadBuffsFromTravel", new Type[] { typeof(SimDescription) }, typeof(TigBuffHook), "BuffHook", "BuffOrig");
        }

        // Pure (also used by the check): is a throw of a per-Sim step kept inside that step? Only inside the trip-home import
        // and with the switch on; a reset request is never held back.
        internal static bool TigContains(bool inImport, bool endVacation, bool on, bool reset)
        {
            return inImport && endVacation && on && !reset;
        }

        // Pure: the ids on the dead list that are in the returning household (they came back). With apply they are taken off.
        internal static int TigReturned(List<ulong> dead, List<ulong> imported, bool apply)
        {
            if (dead == null || imported == null) return 0;
            int n = 0;
            foreach (ulong id in imported)
            {
                if (!dead.Contains(id)) continue;
                n++;
                if (apply) while (dead.Remove(id)) { }
            }
            return n;
        }

        static object TigField(string name)
        {
            object td = sTigData == null ? null : sTigData.GetValue(null);
            if (td == null) return null;
            FieldInfo f = td.GetType().GetField(name, kInstAll);
            return f == null ? null : f.GetValue(td);
        }

        static bool TigEndVacation()
        {
            object st = TigField("mState");
            return st != null && st.ToString() == "EndVacation";
        }

        // A per-Sim step threw. True = keep it inside the step (EA's loop goes on); false = let it go (EA's behavior).
        static bool TigThrew(string step, Exception e)
        {
            try
            {
                if (sTigDepth <= 0 || !TigEndVacation()) return false;
                int[] c = PatchCounters();
                c[kTigThrows]++;
                bool on = ShortcutOn("tripimportguard");
                sTigLast = step + ": " + e.GetType().Name + ": " + e.Message;
                DiagLine("tripimportguard: " + (on ? "contained" : "seen (switch off, EA's import ends here)") + " in " + sTigLast);
                if (!TigContains(true, true, on, e is ResetException)) { if (!on) c[kTigWould]++; return false; }
                c[kTigFixed]++;
                return true;
            }
            catch (Exception) { PatchCounters()[kTigErrors]++; return false; }
        }

        // After EA's import: returned travellers must not stay on the dead list.
        static void TigAfterImport()
        {
            List<ulong> imported = sTigImported;
            sTigImported = null;
            if (!TigEndVacation()) return;
            int[] c = PatchCounters();
            if (imported == null) { c[kTigNoImport]++; return; }
            List<ulong> dead = TigField("mDeadSims") as List<ulong>;
            bool on = ShortcutOn("tripimportguard");
            int n = TigReturned(dead, imported, on);
            if (n == 0) return;
            c[kTigListed] += n;
            c[on ? kTigFixed : kTigWould] += n;
            DiagLine("tripimportguard: " + n + " returned traveller(s) were still on the dead list after the import" + (on ? ", taken off" : " (switch off, EA removes them)"));
        }

        public class TigHook
        {
            public static void ImportHook()
            {
                sTigDepth++;
                sTigImported = null;
                try { ImportOrig(); }
                finally
                {
                    sTigDepth--;
                    try { TigAfterImport(); } catch (Exception) { PatchCounters()[kTigErrors]++; }
                }
            }
            public static void ImportOrig() { } // receives GameStates.ImportTravellingHousehold

            public static HouseholdContents BinHook()
            {
                HouseholdContents r = BinOrig();
                try
                {
                    if (sTigDepth > 0 && r != null && r.Household != null)
                    {
                        List<ulong> ids = new List<ulong>();
                        foreach (SimDescription d in r.Household.AllSimDescriptions) if (d != null) ids.Add(d.SimDescriptionId);
                        sTigImported = ids;
                    }
                }
                catch (Exception) { PatchCounters()[kTigErrors]++; }
                return r;
            }
            public static HouseholdContents BinOrig() { return null; } // receives Bin.ImportHouseholdForTravel

            public static void SimHook(SimDescription desc, Vector3 simPos, ulong inventoryIndex)
            {
                if (sTigDepth <= 0) { SimOrig(desc, simPos, inventoryIndex); return; }
                try { SimOrig(desc, simPos, inventoryIndex); }
                catch (Exception e) { if (!TigThrew("Bin.ImportSim", e)) throw; }
            }
            public static void SimOrig(SimDescription desc, Vector3 simPos, ulong inventoryIndex) { } // receives Bin.ImportSim
        }

        public class TigMergeHook
        {
            public void MergeHook(SimDescription importedDescription)
            {
                if (sTigDepth <= 0) { MergeOrig(importedDescription); return; }
                try { MergeOrig(importedDescription); }
                catch (Exception e) { if (!TigThrew("SimDescription.MergeTravelInformation", e)) throw; }
            }
            public void MergeOrig(SimDescription importedDescription) { } // receives SimDescription.MergeTravelInformation(SimDescription)

            public void PregHook(SimDescription importedDescription)
            {
                if (sTigDepth <= 0) { PregOrig(importedDescription); return; }
                try { PregOrig(importedDescription); }
                catch (Exception e) { if (!TigThrew("SimDescription.MergePregnancyInformation", e)) throw; }
            }
            public void PregOrig(SimDescription importedDescription) { } // receives SimDescription.MergePregnancyInformation
        }

        public class TigBuffHook
        {
            public void BuffHook(SimDescription simDesc)
            {
                if (sTigDepth <= 0) { BuffOrig(simDesc); return; }
                try { BuffOrig(simDesc); }
                catch (Exception e) { if (!TigThrew("BuffManager.LoadBuffsFromTravel", e)) throw; }
            }
            public void BuffOrig(SimDescription simDesc) { } // receives BuffManager.LoadBuffsFromTravel
        }

        // TripImportGuardCheck (harness, docs/2748). A trip cannot be forced by the harness, so there is no force op.
        //   run     rule rows (containment only inside the trip-home import with the switch on; the dead list loses exactly
        //           the ids of the returning household) + the travel data handle; one line with a verdict
        //   result  one line "tripimportguard result (switch on|off): would 28728=, fixed 28729=, errors 28730=, ..." (also
        //           to ts3native.log)
        public static object TripImportGuardCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("tripimportguard");
            string counters = "would " + kTigWould + "=" + c[kTigWould] + ", fixed " + kTigFixed + "=" + c[kTigFixed] + ", errors " + kTigErrors + "=" + c[kTigErrors]
                + ", throws seen " + kTigThrows + "=" + c[kTigThrows] + ", returned on dead list " + kTigListed + "=" + c[kTigListed] + ", no import " + kTigNoImport + "=" + c[kTigNoImport];
            if (what == "result")
            {
                string line = "tripimportguard result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "tripimportguard <run|result>";
            List<ulong> dead = new List<ulong>(new ulong[] { 1, 2, 3, 4 }), imported = new List<ulong>(new ulong[] { 2, 3, 9 });
            bool rows = TigContains(true, true, true, false) && !TigContains(false, true, true, false) && !TigContains(true, false, true, false)
                && !TigContains(true, true, false, false) && !TigContains(true, true, true, true)
                && TigReturned(dead, imported, false) == 2 && dead.Count == 4
                && TigReturned(dead, imported, true) == 2 && dead.Count == 2 && dead.Contains(1) && dead.Contains(4)
                && TigReturned(dead, imported, true) == 0 && TigReturned(null, imported, true) == 0 && TigReturned(dead, null, true) == 0;
            return "tripimportguard check (switch " + (on ? "on" : "off") + "): rows=" + rows + ", travel data handle=" + (sTigData != null) + ", in import=" + (sTigDepth > 0)
                + ", last throw='" + sTigLast + "'; verdict: " + (rows && sTigData != null ? "OK" : "UNEXPECTED") + "; " + counters;
        }
    }
}
