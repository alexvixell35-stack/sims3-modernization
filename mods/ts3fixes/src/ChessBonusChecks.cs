namespace Ts3Fixes
{
    // computerwhizchess harness check (docs/2910). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // ChessBonusCheck run: decision rows (sign of EA's add / undo, what is left after Run) and the counters.
        //   result  one line "computerwhizchess result (leak on|off, tuned on|off): undone 30660=, would 30661=, sibling undone 30662=,
        //           sibling would 30663=, tuned 30664=, tuned would 30665=, errors 30666=" (also to ts3native.log for the queue's logRequire)
        public static object ChessBonusCheck(string what)
        {
            int[] c = PatchCounters();
            bool leak = ShortcutOn("chessbonusleak"), tuned = ShortcutOn("chessbonustuned");
            string counters = "undone 30660=" + c[kChbChessUndo] + ", would 30661=" + c[kChbChessWould] + ", sibling undone 30662=" + c[kChbSibUndo]
                + ", sibling would 30663=" + c[kChbSibWould] + ", tuned 30664=" + c[kChbTuned] + ", tuned would 30665=" + c[kChbTunedWould]
                + ", errors 30666=" + c[kChbErrors];
            string head = "computerwhizchess result (leak " + (leak ? "on" : "off") + ", tuned " + (tuned ? "on" : "off") + "): ";
            if (what == "result")
            {
                string line = head + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "computerwhizchess <run|result>";
            bool rows = ChbSign(0.5f, 0.5f) == 1 && ChbSign(-0.5f, 0.5f) == -1 && ChbSign(0.25f, 0.5f) == 0 && ChbSign(1.5f, 1.5f) == 1
                && ChbLeft(1, 0.5f) == 0.5f && ChbLeft(0, 0.5f) == 0f && ChbLeft(2, 0.1f) > 0.19f && ChbLeft(-1, 0.5f) == 0f;
            return "computerwhizchess check (leak " + (leak ? "on" : "off") + ", tuned " + (tuned ? "on" : "off") + "): rows=" + rows
                + ", watches open=" + sChbWatches.Count + "; " + counters;
        }
    }
}
