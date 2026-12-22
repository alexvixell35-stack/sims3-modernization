namespace Ts3Fixes
{
    // Harness check for GhostLife.cs (docs/5801), called by reflect_call from the repro.
    public static partial class Fixes
    {
        // GhostLifeCheck result: "ghostlife result (switch spawn=<b> captest=<b> ageup=<b> event=<b>): cap lifted 48420=, would 48421=,
        //   ended 48422=, err 48423=; ageup guarded 48424=, would 48425=, err 48426=; event held 48427=, would 48428=, err 48429="
        //   (also to ts3native.log for the queue's logRequire).
        public static string GhostLifeCheck(string what)
        {
            int[] c = PatchCounters();
            if (what != "result") return "ghostlife <result>";
            string line = "ghostlife result (switch spawn=" + ShortcutOn("ghostspawnresurrect") + " captest=" + ShortcutOn("ghostspawncaptest")
                + " ageup=" + ShortcutOn("ghostageupgrave") + " event=" + ShortcutOn("resurrectevent") + "): cap lifted 48420=" + c[kGlCap]
                + ", would 48421=" + c[kGlCapWould] + ", ended 48422=" + c[kGlGuard] + ", err 48423=" + c[kGlCapErr] + "; ageup guarded 48424="
                + c[kGlAge] + ", would 48425=" + c[kGlAgeWould] + ", err 48426=" + c[kGlAgeErr] + "; event held 48427=" + c[kGlEvent]
                + ", would 48428=" + c[kGlEventWould] + ", err 48429=" + c[kGlEventErr] + (sGlWhy.Length > 0 ? "; note " + sGlWhy : "");
            DiagLine(line);
            return line;
        }
    }
}
