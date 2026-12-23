namespace Ts3Fixes
{
    // docs/12329 harness check. Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // SmallFinds2Check run: every hook is in, and the climbing rule never gives less than EA's order.
        //   result  one line per switch "<switch> result (switch on|off): would N=, fixed N=, errors N=" (also to ts3native.log)
        public static object SmallFinds2Check(string what)
        {
            if (what == "result")
                return SfiiLine("climbskill", kSfiiClimb) + "\n" + SfiiLine("cheatfriends", kSfiiFriends) + "\n" + SfiiLine("cheathappybot", kSfiiBot) + "\n" + SfiiLine("exactprice2", kSfiiPrice) + "\n" + SfiiLine("picnictable", kSfiiPicnic);
            if (what != "run") return "smallfinds2 <run|result>";
            string gone = SfiiMissing(typeof(SfiiClimbHook)) + SfiiMissing(typeof(SfiiFriendsHook)) + SfiiMissing(typeof(SfiiHappyHook)) + SfiiMissing(typeof(SfiiGiftHook)) + SfiiMissing(typeof(SfiiPicnicHook));
            // the shipped tables; athletic 0, 5, 10 on the easy, middle and hard wall; 0 = EA's own value stays
            float[] climbing = { 1f, 2f, 2.5f, 3f, 5f }, training = { 1f, 2f, 3f, 4f, 5f }, want = { 2.5f, 3f, 5f, 2f, 2.5f, 0f, 0f, 0f, 0f };
            bool rule = true;
            for (int i = 0; i < 9; i++) if (SfiiClimbFactor(climbing, training, i % 3, i / 3 * 5) != want[i]) rule = false;
            return "smallfinds2 check: hooks missing:" + (gone.Length == 0 ? " none" : gone) + "; climbing rule " + (rule ? "right" : "wrong") + "; verdict: " + (gone.Length == 0 && rule ? "OK" : "UNEXPECTED");
        }

        static string SfiiMissing(System.Type hook) { return EpSwapCount(hook) > 0 ? "" : " " + hook.Name; }

        static string SfiiLine(string sw, int slot)
        {
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }
    }
}
