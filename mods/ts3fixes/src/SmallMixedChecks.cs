namespace Ts3Fixes
{
    // Harness checks of SmallMixed.cs (docs/11703). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object FridgegrillCheck(string what) { return Sm7Check("fridgegrill", what, kSm7Grill); }
        public static object WatchskatersnullCheck(string what) { return Sm7Check("watchskatersnull", what, kSm7Watch); }
        public static object SkateexitCheck(string what) { return Sm7Check("skateexit", what, kSm7Exit); }
        public static object HologhostCheck(string what) { return Sm7Check("hologhost", what, kSm7Holo); }
        public static object BeeperagainCheck(string what) { return Sm7Check("beeperagain", what, kSm7Beep); }
        public static object TowerslotCheck(string what) { return Sm7Check("towerslot", what, kSm7Tower); }
        public static object LaptopbackCheck(string what) { return Sm7Check("laptopback", what, kSm7Laptop); }
        public static object VgnomegoneCheck(string what) { return Sm7Check("vgnomegone", what, kSm7Gone); }
        public static object GnomescanCheck(string what) { return Sm7Check("gnomescan", what, kSm7Scan); }

        // would / fixed / errors are three slots in a row
        static object Sm7Check(string sw, string what, int would)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            if (what == "result")
            {
                string line = sw + " result (switch " + (on ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + (would + 1) + "=" + c[would + 1]
                    + ", errors " + (would + 2) + "=" + c[would + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return sw + " <run|result>";
            bool rows = Sm7NoPicture(true, false) && !Sm7NoPicture(true, true) && !Sm7NoPicture(false, false) && Sm7LeftBehind(true, false, false) && !Sm7LeftBehind(true, false, true) && !Sm7LeftBehind(true, true, false) && !Sm7LeftBehind(false, false, false)
                && Sm7Worth(true, true, true, 0, new float[] { 3f, 3f, 500f, 3f, 2f }) == 8f && Sm7Worth(false, true, false, 2, new float[] { 3f, 3f, 500f, 3f, 2f }) == -3f;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
