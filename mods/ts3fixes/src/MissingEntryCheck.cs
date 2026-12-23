using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // ---- harness check: MissingEntryCheck("fvstandpick" | "missingkeyremove" | "emptylistguard" | "emptypickend", "run" | "result")
    // run: the pure rule with controls (MissingEntryCore, also checked offline by tools/selftest/missingentry), plus a
    // live probe on the game's own Mono where the fix depends on an exception shape or a live table. docs/929.
    public static partial class Fixes
    {
        // "<sw> result (switch on|off): would <slot>=<n>, fixed <slot>=<n>, errors <slot>=<n>[, ...]" for the log (queue
        // logRequire) and the forced repros (missingkeyremove-force, emptylistguard-force, emptypickend-force); "fixed" of a
        // switch with one counter per site is their sum, named by its slot range.
        static string MeResultLine(string sw)
        {
            int[] c = PatchCounters();
            string head = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            switch (sw)
            {
                case "fvstandpick":
                    return head + "would 7601=" + c[7601] + ", fixed 7600=" + c[7600] + ", errors 7602=" + c[7602];
                case "missingkeyremove":
                    return head + "would 7608=" + c[7608] + ", fixed 7605..7607=" + (c[7605] + c[7606] + c[7607]) + ", errors 7609=" + c[7609]
                        + ", relationship 7605=" + c[7605] + ", daycare 7606=" + c[7606] + ", service 7607=" + c[7607];
                case "emptylistguard":
                    return head + "would 7617=" + c[7617] + ", fixed 7612..7616=" + (c[7612] + c[7613] + c[7614] + c[7615] + c[7616]) + ", errors 7618=" + c[7618]
                        + ", shoo 7612=" + c[7612] + ", bowling 7613=" + c[7613] + ", telescope 7614=" + c[7614] + ", professor 7615=" + c[7615] + ", grouping 7616=" + c[7616];
                default:
                    return head + "would 7621=" + c[7621] + ", fixed 7620=" + c[7620] + ", errors 7622=" + c[7622] + ", ghost hunter 7628=" + c[7628]
                        + "; hh " + (ShortcutOn("emptypickendhh") ? "on" : "off") + ", adoption 7626=" + c[7626];
            }
        }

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
            if (what == "result")
            {
                string line = MeResultLine(sw) + " | " + counters;
                DiagLine(line);
                return line;
            }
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
