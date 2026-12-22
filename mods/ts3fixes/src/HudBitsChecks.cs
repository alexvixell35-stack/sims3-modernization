namespace Ts3Fixes
{
    // Harness checks of HudBits.cs (docs/10503). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object TraitglowindexCheck(string what) { return HbtCheck("traitglowindex", what, kHbtGlow); }
        public static object OppslotpickCheck(string what) { return HbtCheck("oppslotpick", what, kHbtSlot); }
        public static object OppcancelaskCheck(string what) { return HbtCheck("oppcancelask", what, kHbtAsk); }
        public static object RewardshopopenCheck(string what) { return HbtCheck("rewardshopopen", what, kHbtShop); }
        public static object SelfinfojobCheck(string what) { return HbtCheck("selfinfojob", what, kHbtJob); }
        public static object PickerkeepselCheck(string what) { return HbtCheck("pickerkeepsel", what, kHbtPick); }
        public static object OccultinfoshareCheck(string what) { return HbtCheck("occultinfoshare", what, kHbtOccult); }

        // would / fixed / errors are three slots in a row
        static object HbtCheck(string sw, string what, int would)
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
            bool rows = HbtOtherSlot(false, 1) && !HbtOtherSlot(true, 2) && !HbtOtherSlot(false, 0) && HbtJob(true, true, false, false, true) == 0 && HbtJob(false, true, true, false, false) == 0 && HbtJob(false, true, false, false, true) == 2
                && HbtJob(false, true, false, false, false) == 3 && HbtJob(false, false, false, false, false) == 0 && HbtJob(false, false, false, true, true) == 1 && HbtOwnDialog(Sims3.Gameplay.ActorSystems.TraitNames.ChangeOfTaste) && !HbtOwnDialog(Sims3.Gameplay.ActorSystems.TraitNames.SteelBladder);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
