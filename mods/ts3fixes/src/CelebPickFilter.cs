using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CelebritySystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.UI;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // celebpickfilter (tuning kCelebPickFilter, ON by default, performance, EP3 only; docs/4408).
    //
    // [verified, decompiled PieMenu.HideNonSocializableCelebritySimsAndPickerIfNecessary] for every enabled picker item of
    // a pie menu whose first row is a Sim (EP3 installed), EA walks the picker's rows and, after each row it removes (a
    // celebrity the actor may not socialize with, CelebrityManager.CanSocialize), starts again from row 0. With k removals
    // over n rows that is up to n*k CanSocialize calls; Sim pickers can list the whole town. CanSocialize only reads state.
    // Fix: one pass over the rows with List.RemoveAll and the same test: the same rows are left, in the same order, and the
    // method answers the same (true when no row is left). The EP3 check, the empty checks and the choice of Sim (target or
    // actor) are EA's. The hook goes in only when the switch is on at load.
    //
    // Counters: [40080] rescans avoided (rows removed in one pass; each would have restarted EA's scan), NPC actor,
    // [40081] the same for a household or selected actor (the pie actor), [40082] errors, [40083] would (switch off: rows
    // EA removed, each one restarting its scan).
    public static partial class Fixes
    {
        const int kCpfFixed = 40080, kCpfFixedHh = 40081, kCpfErrors = 40082, kCpfWould = 40083;

        // Sims3.Gameplay.UI.PieMenu is internal, so typeof(PieMenu) binds the public window Sims3.UI.Hud.PieMenu, which has no such
        // method (12-22 load: the hook never went in).
        static readonly Type sCpfPieMenu = typeof(Sim).Assembly.GetType("Sims3.Gameplay.UI.PieMenu");  // null (a core mod without it): Patch refuses and logs it

        static void ApplyCelebPickFilter()
        {
            if (!ShortcutOn("celebpickfilter")) return;
            Patch(sCpfPieMenu, "HideNonSocializableCelebritySimsAndPickerIfNecessary", new Type[] { typeof(bool), typeof(InteractionInstanceParameters), typeof(MenuItem) },
                typeof(CpfHook), "HideHook", "HideOrig");
        }

        // EA's choice of the Sim whose celebrity rules apply.
        static Sim CpfSim(bool useTarget, InteractionInstanceParameters parameters)
        {
            if (useTarget) { Sim s = parameters.Target as Sim; return s ?? parameters.Actor as Sim; }
            return parameters.Actor as Sim;
        }

        // One pass, same test as EA. Returns the number of rows removed.
        internal static int CpfFilter(List<ObjectPicker.RowInfo> rows, Sim sim)
        {
            return rows.RemoveAll(delegate (ObjectPicker.RowInfo r)
            {
                Sim s = r != null ? r.Item as Sim : null;
                return s != null && !CelebrityManager.CanSocialize(sim, s);
            });
        }

        public static class CpfHook
        {
            public static bool HideHook(bool useTarget, InteractionInstanceParameters parameters, MenuItem item)
            {
                if (!ShortcutOn("celebpickfilter"))
                {
                    List<ObjectPicker.RowInfo> before = item != null && item.mListObjs != null && item.mListObjs.Count > 0 && item.mListObjs[0] != null ? item.mListObjs[0].RowInfo : null;
                    int n = before != null ? before.Count : 0;
                    bool r = HideOrig(useTarget, parameters, item);
                    if (before != null && before.Count < n) PatchCounters()[kCpfWould] += n - before.Count;
                    return r;
                }
                if (!GameUtils.IsInstalled(ProductVersion.EP3)) return false;
                List<ObjectPicker.TabInfo> tabs = item.mListObjs;
                if (tabs == null || tabs.Count == 0) return false;
                List<ObjectPicker.RowInfo> rows = tabs[0].RowInfo;
                if (rows.Count == 0 || !(rows[0].Item is Sim)) return false;
                Sim sim = CpfSim(useTarget, parameters);
                int removed = CpfFilter(rows, sim);
                if (removed > 0) PatchCounters()[IsPlayerSim(parameters.Actor as Sim) ? kCpfFixedHh : kCpfFixed] += removed;
                return rows.Count == 0;
            }
            public static bool HideOrig(bool useTarget, InteractionInstanceParameters parameters, MenuItem item) { return false; } // the original
        }

        // CelebPickFilterCheck run|result (docs/4408). Read-only.
        public static object CelebPickFilterCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("celebpickfilter");
            string line = "celebpickfilter result (switch " + (on ? "on" : "off") + "): would 40083=" + c[kCpfWould] + ", fixed 40080=" + c[kCpfFixed]
                + ", fixed hh 40081=" + c[kCpfFixedHh] + ", errors 40082=" + c[kCpfErrors];
            if (what == "result") { DiagLine(line); return line; }
            if (what != "run") return "celebpickfilter <run|result>";
            List<ObjectPicker.RowInfo> rows = new List<ObjectPicker.RowInfo>();
            rows.Add(new ObjectPicker.RowInfo("a", null)); rows.Add(null); rows.Add(new ObjectPicker.RowInfo("b", null));
            bool keepsNonSims = CpfFilter(rows, null) == 0 && rows.Count == 3;
            return "celebpickfilter check: non-Sim rows kept=" + keepsNonSims + ", EP3 " + GameUtils.IsInstalled(ProductVersion.EP3) + "; " + line;
        }
    }
}
