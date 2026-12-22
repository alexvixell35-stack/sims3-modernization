using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Opportunities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // powercellcount (tuning kPowerCellCount, ON by default, restores EA intent; docs/2130).
    //
    // [verified, decompiled PowerCell, HelpTimeTravelerOpportunity1, HelpTimeTravelerOpportunityCommon, TimePortal]
    // "Helping the Time Traveler" counts collected power cells in the plain static CollectPowerCell.sPowerCellsCollected
    // (+1 per pick-up; the opportunity completes when it reaches kNumPowerCellsToFixTimePortal, and its progress text
    // shows it). The opportunity and the collected cells (in the Sim's inventory) are saved; the count is not. The only
    // reset is TimePortal.ClearStatics on return to the main menu.
    //   - Restart mid-collection: the count is 0 while the collected cells sit in the inventory. The progress text shows
    //     0 of 5 and the full number has to be picked up again.
    //   - Opportunity cancelled or failed (EA destroys every cell), then taken again in the same session: the count
    //     keeps the old pick-ups, so the new run starts part done and completes early.
    // Fix: when a world has loaded, the count is raised to the number of power cells that are in an inventory (never
    // lowered). HelpTimeTravelerOpportunity1.OnAdded zeroes the count before EA's body (a new run has no cells yet).
    // (TimePortal.ClearStatics is called, by reflection, on return to the main menu; nothing to fix there.)
    //
    // Counters: [28840] would (switch off), [28841] count raised at world load, [28842] count zeroed at OnAdded,
    // [28843] errors.
    public static partial class Fixes
    {
        const int kPccWould = 28840, kPccRaised = 28841, kPccZeroed = 28842, kPccErrors = 28843;
        static readonly FieldInfo sPccCells = typeof(PowerCell).GetField("sPowerCells", kStaticAll);
        static bool sPccHooked;
        static int[] sPccC0;
        static int sPccStage, sPccBefore;
        static readonly List<PowerCell> sPccMade = new List<PowerCell>();

        static void ApplyPowerCellCount()
        {
            if (!ShortcutOn("powercellcount")) return;
            if (sPccCells == null)
            {
                AppliedLog().Add("powercellcount: not found: PowerCell.sPowerCells (EA's code stays)");
                return;
            }
            Patch(typeof(HelpTimeTravelerOpportunity1), "OnAdded", Type.EmptyTypes, typeof(PccAddedHook), "AddedHook", "AddedOrig");
            if (sPccHooked) return;
            sPccHooked = true;
            World.OnWorldLoadFinishedEventHandler += PccWorldLoaded;
        }

        // Pure (also used by the check): the count after a load.
        internal static int PccAfterLoad(int count, int inInventory) { return inInventory > count ? inInventory : count; }

        static int PccInInventory()
        {
            IList cells = sPccCells.GetValue(null) as IList;
            int n = 0;
            if (cells != null)
                foreach (object o in cells)
                {
                    PowerCell p = o as PowerCell;
                    if (p != null && !p.HasBeenDestroyed && p.InInventory) n++;
                }
            return n;
        }

        // The load step. Returns what it did (for the check's line).
        static string PccSync()
        {
            int have = PccInInventory(), count = PowerCell.CollectPowerCell.PowerCellsCollected;
            if (PccAfterLoad(count, have) == count) return "count " + count + " kept";
            if (!ShortcutOn("powercellcount")) { PatchCounters()[kPccWould]++; return "count " + count + " left"; }
            PowerCell.CollectPowerCell.PowerCellsCollected = have;
            PatchCounters()[kPccRaised]++;
            return "count raised to " + have;
        }

        static void PccWorldLoaded(object sender, EventArgs e)
        {
            try { PccSync(); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPccErrors]++; }
        }

        // HelpTimeTravelerOpportunity1.OnAdded (runs once, when the opportunity is taken; not at load).
        public class PccAddedHook
        {
            public void AddedHook()
            {
                try
                {
                    if (PowerCell.CollectPowerCell.PowerCellsCollected != 0)
                    {
                        if (ShortcutOn("powercellcount")) { PowerCell.CollectPowerCell.PowerCellsCollected = 0; PatchCounters()[kPccZeroed]++; }
                        else PatchCounters()[kPccWould]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPccErrors]++; }
                AddedOrig();
            }
            public void AddedOrig() { } // receives EA's OnAdded
        }

        static void PccForceEnd()
        {
            foreach (PowerCell p in sPccMade) if (p != null && !p.HasBeenDestroyed) p.Destroy();
            sPccMade.Clear();
            if (sPccStage != 0) PowerCell.CollectPowerCell.PowerCellsCollected = sPccBefore;
            sPccStage = 0;
        }

        // PowerCellCountCheck run|result|setup|trigger|read|end.
        //   setup / trigger / read: the forced repro (powercellcount-force). setup puts two power cells into the active
        //     Sim's inventory (EA's object and inventory calls) and sets the count to 0: the state after a restart with
        //     two cells collected; trigger runs the load step; read: BROKEN = the count is below the cells held, FIXED =
        //     equal. The cells are destroyed and the count put back afterwards.
        public static object PowerCellCountCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("powercellcount");
            string sw = "switch " + (on ? "on" : "off");
            string counters = "would 28840=" + c[kPccWould] + ", fixed 28841=" + c[kPccRaised] + ", zeroed 28842=" + c[kPccZeroed] + ", errors 28843=" + c[kPccErrors];
            try
            {
                if (what == "result")
                {
                    string line = "powercellcount result (" + sw + "): " + counters;
                    DiagLine(line);
                    return line;
                }
                if (what == "run")
                {
                    bool rows = PccAfterLoad(0, 3) == 3 && PccAfterLoad(4, 3) == 4 && PccAfterLoad(0, 0) == 0 && PccAfterLoad(2, 2) == 2;
                    return "powercellcount check (" + sw + "): rows=" + rows + "; hooks=" + EpSwapCount(typeof(PccAddedHook)) + "/1; handlers=" + sPccHooked
                        + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN") + "; " + counters;
                }
                if (sPccCells == null) return "powercellcount force " + what + " refused: PowerCell.sPowerCells not found";
                if (what == "end") { PccForceEnd(); return "powercellcount force end: cells destroyed, count put back"; }
                if (what == "setup")
                {
                    PccForceEnd();
                    Sim actor = Sim.ActiveActor;
                    if (actor == null || actor.Inventory == null) return "powercellcount force setup refused: no active Sim with an inventory";
                    if (PccInInventory() != 0) return "powercellcount force setup refused: the save already holds collected power cells";
                    sPccBefore = PowerCell.CollectPowerCell.PowerCellsCollected;
                    sPccStage = 1;
                    for (int i = 0; i < 2; i++)
                    {
                        PowerCell p = Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld("powerCell", ProductVersion.EP11) as PowerCell;
                        if (p == null) { PccForceEnd(); return "powercellcount force setup refused: no power cell object (Into the Future not installed)"; }
                        sPccMade.Add(p);
                        if (!actor.Inventory.TryToAdd(p)) { PccForceEnd(); return "powercellcount force setup failed: the inventory refused a power cell"; }
                    }
                    PowerCell.CollectPowerCell.PowerCellsCollected = 0;
                    sPccC0 = (int[])c.Clone();
                    return "powercellcount force setup, " + sw + ": " + PccInInventory() + " power cells in the active Sim's inventory, count 0 (as after a restart)";
                }
                if (what == "trigger")
                {
                    if (sPccStage != 1) return "powercellcount force trigger refused: run setup first";
                    string did = PccSync();
                    sPccStage = 2;
                    return "powercellcount force trigger, " + sw + ": load step: " + did;
                }
                if (what == "read")
                {
                    if (sPccStage != 2) return "powercellcount force read refused: run setup and trigger first";
                    int have = PccInInventory(), count = PowerCell.CollectPowerCell.PowerCellsCollected;
                    int would = c[kPccWould] - sPccC0[kPccWould], raised = c[kPccRaised] - sPccC0[kPccRaised], err = c[kPccErrors] - sPccC0[kPccErrors];
                    string verdict = have > 0 && count < have ? "BROKEN" : on && have > 0 && count == have && raised > 0 ? "FIXED" : "NOBUG";
                    PccForceEnd();
                    return "powercellcount force (" + sw + "): count " + count + " with " + have + " cells held; deltas would 28840=" + would + ", fixed 28841=" + raised
                        + ", errors 28843=" + err + "; verdict: " + verdict;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { c[kPccErrors]++; return "powercellcount " + what + " error " + e.GetType().Name + ": " + e.Message; }
            return "powercellcount <run|result|setup|trigger|read|end>";
        }
    }
}
