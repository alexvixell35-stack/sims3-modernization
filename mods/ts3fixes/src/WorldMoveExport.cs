using System;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;

namespace Ts3Fixes
{
    // worldmoveexport (tuning kWorldMoveExport, ON by default, crash guard; docs/2755). Narrow: EA's move is not
    // restructured, cancelled or reordered. This is the maintainer's world-move path: needs the maintainer's review.
    //
    // [verified, decompiled GameStates] "Move to a new town" runs GameStates.MoveToWorld: inside one
    // try { } catch (Exception) { } it puts up the loading screen, packs the furniture (GameplayMovingModel.PackFurniture)
    // and, as the last two statements, exports the household (Bin.ExportHousehold) and stores the export-bin id
    // (MovingWorldData.binExportId). After the catch it always asks for the MoveOtherWorld state. One exception anywhere
    // before the export (packing one piece of furniture, the loading-screen calls) skips it: the new town opens with no
    // household to place, and the family is gone unless the player saved when asked.
    // Guard: after EA's MoveToWorld returns (the state change is only requested, not yet made) and binExportId is still 0,
    // EA's own two export statements run once more for the same household with the same arguments. If that export also
    // fails, nothing else is done (EA's behavior); the failure is counted and logged. A move whose export worked is not
    // touched. Only the active household is involved; nothing is teleported or faked.
    //
    // Counters: [47040] would (switch off: a move left with no exported household), [47041] fixed (export made after
    // EA's skipped one), [47042] errors, [47043] second export failed too (left to EA), [47044] world moves seen.
    // Check: WorldMoveExportCheck (below).
    public static partial class Fixes
    {
        const int kWmxWould = 47040, kWmxFixed = 47041, kWmxErrors = 47042, kWmxFailed = 47043, kWmxMoves = 47044;
        static readonly FieldInfo sWmxData = typeof(GameStates).GetField("sMovingWorldData", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        static readonly Type sWmxModel = typeof(Bin).Assembly.GetType("Sims3.Gameplay.BinModel");
        static readonly PropertyInfo sWmxSingleton = sWmxModel == null ? null : sWmxModel.GetProperty("Singleton", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        static readonly MethodInfo sWmxAdd = sWmxModel == null ? null : sWmxModel.GetMethod("AddToExportBin", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new Type[] { typeof(string) }, null);
        static string sWmxLast = "";

        static void ApplyWorldMoveExport()
        {
            if (!ShortcutOn("worldmoveexport")) return;
            if (sWmxData == null) AppliedLog().Add("worldmoveexport: not found: GameStates.sMovingWorldData");
            if (sWmxAdd == null || sWmxSingleton == null) AppliedLog().Add("worldmoveexport: not found: BinModel.Singleton / AddToExportBin(string)");
            Patch(typeof(GameStates), "MoveToWorld", Type.EmptyTypes, typeof(WmxHook), "MoveHook", "MoveOrig");
        }

        // Pure (also used by the check): what the step after EA's MoveToWorld does. 0 = nothing (no move data, no household,
        // or the export is there), 1 = count only (switch off), 2 = run EA's export again.
        internal static int WmxPlan(bool moveData, bool household, ulong exportId, bool on)
        {
            if (!moveData || !household || exportId != 0) return 0;
            return on ? 2 : 1;
        }

        // EA's BinModel.Singleton.AddToExportBin(string) (the type is internal).
        static ulong WmxAddToExportBin(string packageName)
        {
            if (sWmxSingleton == null || sWmxAdd == null) throw new InvalidOperationException("BinModel.AddToExportBin not found");
            object model = sWmxSingleton.GetValue(null, null);
            return model == null ? 0UL : (ulong)sWmxAdd.Invoke(model, new object[] { packageName });
        }

        static void WmxAfterMove()
        {
            int[] c = PatchCounters();
            c[kWmxMoves]++;
            object md = sWmxData == null ? null : sWmxData.GetValue(null);
            if (md == null) return;
            FieldInfo fHouse = md.GetType().GetField("mTravelHouse", kInstAll), fId = md.GetType().GetField("binExportId", kInstAll), fPacked = md.GetType().GetField("mFurniturePacked", kInstAll);
            if (fHouse == null || fId == null || fPacked == null) { c[kWmxErrors]++; return; }
            Household house = fHouse.GetValue(md) as Household;
            int plan = WmxPlan(true, house != null, (ulong)fId.GetValue(md), ShortcutOn("worldmoveexport"));
            if (plan == 0) return;
            if (plan == 1)
            {
                c[kWmxWould]++;
                DiagLine("worldmoveexport: the move goes on with no exported household (switch off)");
                return;
            }
            try
            {
                string name = Bin.Singleton.ExportHousehold(house, false, (bool)fPacked.GetValue(md));
                ulong id = name == null ? 0UL : WmxAddToExportBin(name);
                if (id != 0)
                {
                    fId.SetValue(md, id);
                    c[kWmxFixed]++;
                    sWmxLast = "exported after EA's skipped export";
                }
                else { c[kWmxFailed]++; sWmxLast = "second export returned nothing"; }
            }
            catch (Exception e) { c[kWmxFailed]++; sWmxLast = "second export threw " + e.GetType().Name + ": " + e.Message; }
            DiagLine("worldmoveexport: EA's move had no exported household: " + sWmxLast);
        }

        public class WmxHook
        {
            public static void MoveHook()
            {
                try { MoveOrig(); }
                finally
                {
                    try { WmxAfterMove(); } catch (Exception) { PatchCounters()[kWmxErrors]++; }
                }
            }
            public static void MoveOrig() { } // receives GameStates.MoveToWorld
        }

        // WorldMoveExportCheck (harness, docs/2755). A world move cannot be forced by the harness, so there is no force op.
        //   run     rule rows + the move data handle; one line with a verdict
        //   result  one line "worldmoveexport result (switch on|off): would 47040=, fixed 47041=, errors 47042=, ..." (also to
        //           ts3native.log)
        public static object WorldMoveExportCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("worldmoveexport");
            string counters = "would " + kWmxWould + "=" + c[kWmxWould] + ", fixed " + kWmxFixed + "=" + c[kWmxFixed] + ", errors " + kWmxErrors + "=" + c[kWmxErrors]
                + ", second export failed " + kWmxFailed + "=" + c[kWmxFailed] + ", moves " + kWmxMoves + "=" + c[kWmxMoves];
            if (what == "result")
            {
                string line = "worldmoveexport result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "worldmoveexport <run|result>";
            bool rows = WmxPlan(true, true, 0, true) == 2 && WmxPlan(true, true, 0, false) == 1 && WmxPlan(true, true, 7, true) == 0
                && WmxPlan(false, true, 0, true) == 0 && WmxPlan(true, false, 0, true) == 0;
            return "worldmoveexport check (switch " + (on ? "on" : "off") + "): rows=" + rows + ", move data handle=" + (sWmxData != null) + ", export bin handle=" + (sWmxAdd != null && sWmxSingleton != null) + ", last='" + sWmxLast
                + "'; verdict: " + (rows && sWmxData != null && sWmxAdd != null && sWmxSingleton != null ? "OK" : "UNEXPECTED") + "; " + counters;
        }
    }
}
