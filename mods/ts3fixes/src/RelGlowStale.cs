using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.UI.CAS;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // relglowstale (tuning kRelGlowStale, default off; UI only, nothing saved; docs/2134). EA bug [verified, ilspycmd UI.dll]:
    // the Relationships panel keeps a list of Sims whose relationship (LTR) changed, mSimLTRChangedList. OnTick (run after a
    // RelationshipsChanged) adds a Sim when its LTR text changed. When nothing else changed it shows the glow (window 37) on
    // those rows and clears the list. When something else changed in the same pass (a new or lost relationship, a new
    // "last talked to" Sim, a row that is no longer there) it rebuilds the grid instead (Repopulate), which shows the glow for
    // every Sim in the list, but nothing clears the list on that path. So every later rebuild (a filter click, a visitor
    // arriving, a career or occult change, the panel opened after a hidden Sim switch, the next rebuild pass) flashes the
    // "relationship changed" glow again for Sims whose relationship changed long ago, and on another Sim's panel after a
    // switch while the panel was closed (only a switch with the panel open clears it). The ids pile up, with duplicates,
    // until a pass takes the other path.
    // Fix: after the game's own Repopulate has run (and drawn the glows), the list is cleared, as the game's other path does.
    // The game's method always runs first and unchanged; on any error the list is left as the game has it.
    // Counters: [10600] rebuilds after which a spent list was cleared, [10601] ids dropped, [10602] errors.
    // [16160] (repro-1221 block) rebuilds that left a spent list with the switch off at run time (would-fix; the hook is in only
    // when relglowstale is on at load).
    public static partial class Fixes
    {
        static bool sRelGlowReady;

        static void ApplyRelGlowStale()
        {
            if (!Instantiator.kRelGlowStale) return;
            Type panel = typeof(SimDisplay).Assembly.GetType("Sims3.UI.Hud.RelationshipsPanel");
            RgsHook.sList = panel != null ? panel.GetField("mSimLTRChangedList", BindingFlags.Instance | BindingFlags.NonPublic) : null;
            if (RgsHook.sList == null || RgsHook.sList.FieldType != typeof(List<ulong>))
            {
                AppliedLog().Add("relglowstale: RelationshipsPanel.mSimLTRChangedList not found");
                return;
            }
            sRelGlowReady = Patch(panel, "Repopulate", new Type[] { typeof(Dictionary<IMiniSimDescription, IRelationship>) },
                typeof(RgsHook), "RepopulateHook", "RepopulateOrig");
            if (!sRelGlowReady) AppliedLog().Add("relglowstale: RelationshipsPanel.Repopulate not patched");
        }

        public static string RelGlowStaleCheck(string what)
        {
            int[] c = PatchCounters();
            return "relglowstale " + what + ": hook=" + EpSwapCount(typeof(RgsHook)) + "/1 switch=" + (ShortcutOn("relglowstale") ? 1 : 0)
                + " cleared=" + c[10600] + " ids=" + c[10601] + " errors=" + c[10602] + " would=" + c[16160];
        }

        // Runs with the panel as `this` (the swap puts it in place of RelationshipsPanel.Repopulate); the panel is only used
        // through the FieldInfo, which belongs to RelationshipsPanel and is read only on that class.
        public class RgsHook
        {
            internal static FieldInfo sList;

            public void RepopulateHook(Dictionary<IMiniSimDescription, IRelationship> relationships)
            {
                RepopulateOrig(relationships);
                if (!sRelGlowReady) return;
                try
                {
                    bool on = ShortcutOn("relglowstale");
                    List<ulong> changed = sList.GetValue(this) as List<ulong>;
                    int n = RelGlowStaleCore.AfterRepopulate(on, changed);
                    if (n > 0) { int[] c = PatchCounters(); c[10600]++; c[10601] += n; }
                    else if (!on && changed != null && changed.Count > 0) PatchCounters()[16160]++;  // would-fix: the spent list EA keeps (read only)
                }
                catch (Exception) { PatchCounters()[10602]++; }
            }
            public void RepopulateOrig(Dictionary<IMiniSimDescription, IRelationship> relationships) { } // receives RelationshipsPanel.Repopulate's original body
        }
    }
}
