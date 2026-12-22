namespace Ts3Fixes
{
    // renoopdialog harness check (docs/4802). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // RenoOpDialogCheck run: the pure rules (which renovation a dialog shows, whether a push is queued) and the EA field handles.
        //   result  counters 42420 would, 42421 fixed, 42422 errors; also written to ts3native.log
        public static object RenoOpDialogCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = "renoopdialog result (switch " + (ShortcutOn("renoopdialog") ? "on" : "off") + "): would " + kRodWould + "=" + c[kRodWould]
                    + ", fixed " + kRodFixed + "=" + c[kRodFixed] + ", errors " + kRodErrors + "=" + c[kRodErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "renoopdialog <run|result>";
            object a = new object(), b = new object();
            bool rows = RodShown(a, b, true) == a && RodShown(a, b, false) == b && RodShown(null, b, true) == b
                && !RodQueue(true, false, false) && RodQueue(true, false, true) && !RodQueue(true, true, true) && RodQueue(false, false, false) && RodQueue(false, false, true);
            bool handles = sRodDialog != null && sRodSingleton != null && sRodInstRen != null && sRodDefRen != null;
            bool on = ShortcutOn("renoopdialog");
            return "renoopdialog check (switch " + (on ? "on" : "off") + "): rows=" + rows + ", handles=" + handles + "; verdict: " + (!rows || !handles ? "UNEXPECTED" : on ? "FIXED" : "BROKEN")
                + "; would=" + c[kRodWould] + ", fixed=" + c[kRodFixed] + ", errors=" + c[kRodErrors];
        }
    }
}
