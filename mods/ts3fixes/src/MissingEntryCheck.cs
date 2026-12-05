using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // ---- harness check: MissingEntryCheck("fvstandpick" | "missingkeyremove" | "emptylistguard" | "emptypickend", "run" | "result")
    // run: the pure rule with controls (MissingEntryCore, also checked offline by tools/selftest/missingentry), plus a
    // live probe on the game's own Mono where the fix depends on an exception shape or a live table. docs/929.
    public static partial class Fixes
    {
        public static object MissingEntryCheck(string sw, string what)
        {
            int first; string[] names; string missing;
            switch (sw)
            {
                case "fvstandpick": first = 7600; names = new[] { "calls padded", "left unpadded (off)", "errors" }; missing = sFvMissing; break;
                case "missingkeyremove": first = 7605; names = new[] { "relationship pairs", "daycare resumed", "service entries dropped", "seen off", "errors" }; missing = sMkMissing; break;
                case "emptylistguard": first = 7612; names = new[] { "shoo empty", "bowling emptied", "telescope padded", "professor list", "grouping list", "seen off", "errors" }; missing = sElMissing; break;
                case "emptypickend": first = 7620; names = new[] { "taken", "left (off or gate)", "errors", "nectar", "sandbox", "buffet dine", "adoption", "mailbox", "ghost hunter", "moving", "future lot" }; missing = sPeMissing; break;
                default: return "MissingEntryCheck <fvstandpick|missingkeyremove|emptylistguard|emptypickend> <run|result>";
            }
            string counters = B582Counters(sw, first, names, missing);
            if (what == "result") return counters;
            if (what != "run") return "MissingEntryCheck " + sw + " <run|result>";
            bool on = ShortcutOn(sw);
            bool ctl = !MissingEntryCore.Guard(false, true) && !MissingEntryCore.Guard(true, false);
            if (sw == "fvstandpick")
            {
                bool padOk = true, eaSkips = true;
                for (int n = 1; n <= 12; n++)
                {
                    int[] p = MissingEntryCore.FvHits(n, true), e = MissingEntryCore.FvHits(n, false);
                    for (int i = 0; i < n; i++) if (p[i] != 1) padOk = false;
                    if (p[n] != 0) padOk = false;
                    if (e[0] != 0) { eaSkips = false; }
                }
                return B582Line(sw, on, "padded: each of 1..12 items bought on exactly one draw", on && padOk, "EA never buys item 0", eaSkips && ctl && !MissingEntryCore.FvPad(true, 0), missing, counters);
            }
            if (sw == "emptylistguard")
            {
                int[] live = null;
                try { live = sElChances == null ? null : sElChances.GetValue(null) as int[]; } catch (Exception) { }
                bool liveLeft = live != null && MissingEntryCore.PadChances(live, 4) == null;  // the shipped table needs no pad
                int[] low = MissingEntryCore.PadChances(new int[] { 20, 20, 20, 20 }, 4);
                bool padOk = low != null;
                for (int r = 0; r < 100 && padOk; r++) { int i = MissingEntryCore.EaReaction(low, 4, r); if (i < 0 || i > 3) padOk = false; }
                bool eaBad = MissingEntryCore.EaReaction(new int[] { 20, 20, 20, 20 }, 4, 99) == 20;
                return B582Line(sw, on, "telescope pad keeps the index in 0..3 (live table needs no pad: " + liveLeft + ")", on && padOk, "EA's fallback gives a chance value as index", eaBad && ctl, missing, counters);
            }
            if (sw == "emptypickend")
            {
                bool shape = false;
                try { List<int> none = new List<int>(); int x = none[0]; if (x == 1) shape = false; }
                catch (Exception e) { shape = MissingEntryCore.Matches(MissingEntryCore.kListIndexZero, e.GetType().Name, e.Message); }
                bool emptyShape = false;
                try { Sims3.Gameplay.Core.RandomUtil.GetRandomObjectFromList(new List<int>()); }
                catch (Exception e) { emptyShape = MissingEntryCore.Matches(EmptyPick2Core.kEmpty, e.GetType().Name, e.Message); }
                bool gate = EmptyPick2Core.Acts(true, false, false) && !EmptyPick2Core.Acts(true, false, true) && !EmptyPick2Core.Acts(false, true, false);
                return B582Line(sw, on, "live exception shapes match (list[0]=" + shape + ", empty pick=" + emptyShape + ")", on && shape && emptyShape, "gate: NPCs on, household only with emptypickendhh", gate, missing, counters);
            }
            return B582Line(sw, on, "guard acts on a missing entry", on && MissingEntryCore.Guard(true, true), "off / entry present -> EA", ctl, missing, counters);
        }
    }
}
