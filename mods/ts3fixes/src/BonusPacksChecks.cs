namespace Ts3Fixes
{
    // docs/12353 harness check. Changes nothing.
    public static partial class Fixes
    {
        // BonusPackCheck run: every hook is in, and the pure rules.
        //   result  one line per switch "<switch> result (switch on|off): would N=, fixed N=, errors N=" (also to ts3native.log)
        public static object BonusPackCheck(string what)
        {
            if (what == "result")
                return BnpqLine("wellfishing", kBnpqWell) + "\n" + BnpqLine("climbfitnessnut", kBnpqWall) + "\n" + BnpqLine("hagglerpedestal", kBnpqPrice) + "\n" + BnpqLine("laptopwhiz", kBnpqWhiz) + "\n" + BnpqLine("laptopwebstate", kBnpqWeb);
            if (what != "run") return "bonuspack <run|result>";
            string gone = "";
            foreach (System.Type t in new System.Type[] { typeof(BnpqWellHook), typeof(BnpqTiredHook), typeof(BnpqThingHook), typeof(BnpqClothesHook), typeof(BnpqBotHook), typeof(BnpqNameHook), typeof(BnpqClothesNameHook), typeof(BnpqBotNameHook), typeof(BnpqTestHook), typeof(BnpqLaptopHook) })
                if (EpSwapCount(t) <= 0) gone += " " + t.Name;
            bool rules = BnpqShorter(0f, 40f, 0.5f) == 20f && BnpqShorter(20f, 60f, 0.5f) == 40f && BnpqLowered(1000, 15f) == 850 && BnpqLowered(7, 15f) == 5 && BnpqFloor(1500, 1.5f, 1.25f) == 1250 && BnpqFloor(1500, 1.5f, 2f) == 1500
                && BnpqFactor(true, true, 1.5f, 0.25f) == 1.75f && BnpqFactor(false, true, 1.5f, 0.25f) == 1.25f;
            return "bonuspack check: hooks missing:" + (gone.Length == 0 ? " none" : gone) + "; rules " + (rules ? "right" : "wrong") + "; verdict: " + (gone.Length == 0 && rules ? "OK" : "UNEXPECTED");
        }

        static string BnpqLine(string sw, int slot)
        {
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }
    }
}
