namespace Ts3Fixes
{
    // Harness check of NpcVariety.cs (docs/12425). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // run: the hooks. result <switch>: its counter line, also written to ts3native.log.
        public static object NpcVarietyCheck(string what)
        {
            int[] c = PatchCounters();
            int slot = what == "onebestperkind" ? kNvyKind : what == "facepaintloop" ? kNvyPaint : 0;
            if (slot != 0)
            {
                string line = what + " result (switch " + (ShortcutOn(what) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2]
                    + (slot == kNvyKind ? ", offers to a full list " + kNvyFull + "=" + c[kNvyFull] : "");
                DiagLine(line);
                return line;
            }
            if (what != "run") return "NpcVarietyCheck <run|onebestperkind|facepaintloop>";
            int hooks = 0, n;
            System.Type[] all = { typeof(NvyAddHook), typeof(NvyPaintHook) };
            foreach (System.Type t in all) if (sSwapsByHook.TryGetValue(t, out n) && n > 0) hooks++;
            return "npcvariety check: hooks " + hooks + " of " + all.Length + "; verdict: " + (hooks == all.Length ? "OK" : "UNEXPECTED");
        }
    }
}
