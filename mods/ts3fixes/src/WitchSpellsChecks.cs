using Sims3.Gameplay.Autonomy;

namespace Ts3Fixes
{
    // Harness checks of WitchSpells.cs (docs/6300). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object ToadBackfireCheck(string what) { return WspCheck("toadbackfire", what, kWspToad); }
        public static object FreezeZombieSocialCheck(string what) { return WspCheck("freezezombiesocial", what, kWspFreeze); }
        public static object ConvertFishKeepCheck(string what) { return WspCheck("convertfishkeep", what, kWspFish); }
        public static object RestoreLotCheck(string what) { return WspCheck("restorelot", what, kWspLot); }
        public static object MotiveCharmOccultCheck(string what) { return WspCheck("motivecharmoccult", what, kWspMotive); }
        public static object SunlightMagicCheck(string what) { return WspCheck("sunlightmagic", what, kWspSun); }
        public static object UnbreakableSpellCheck(string what) { return WspCheck("unbreakablespell", what, kWspBreak); }
        public static object PlagueGoHomeHhCheck(string what) { return WspCheck("plaguegohomehh", what, kWspPlague); }
        public static object AppleQualityCheck(string what) { return WspCheck("applequality", what, kWspApple); }
        public static object TrashPileLeakCheck(string what) { return WspCheck("trashpileleak", what, kWspPile); }
        public static object HauntRepickCheck(string what) { return WspCheck("hauntrepick", what, kWspHaunt); }

        // would / fixed / errors are three slots in a row
        static object WspCheck(string sw, string what, int would)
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
            int[] w = { 2, 0, 3 };
            bool rows = WspPick(w, 0, 2, 0) == 0 && WspPick(w, 0, 2, 1) == 0 && WspPick(w, 0, 2, 2) == 2 && WspPick(w, 0, 2, 4) == 2 && WspPick(w, 1, 2, 0) == 2
                && WspQuality(4, 0) == 5 && WspQuality(0, 0) == 1 && WspQuality(10, 3) == 11
                && WspBoostDown(0f, 10f, -100f, 100f) == -10f && WspBoostDown(-95f, 10f, -100f, 100f) == -100f
                && WspKind(CommodityKind.VampireThirst, false, false, false) == CommodityKind.Hunger
                && WspKind(CommodityKind.Hunger, true, false, false) == CommodityKind.VampireThirst
                && WspKind(CommodityKind.Energy, false, true, false) == CommodityKind.AlienBrainPower
                && WspKind(CommodityKind.Hygiene, false, false, true) == CommodityKind.MermaidDermalHydration
                && WspKind(CommodityKind.Fun, true, true, true) == CommodityKind.Fun;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
