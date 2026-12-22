namespace Ts3Fixes
{
    // Harness checks of FairyBuffs.cs (docs/6401). Read-only: "<switch> result (switch on|off): would N=, fixed N=, errors N=", also
    // written to ts3native.log for the queue's logRequire.
    public static partial class Fixes
    {
        public static object InnerBeautyOnceApplyCheck(string what) { return FbuResult("innerbeautyonceapply", what, kIboWould); }
        public static object InnerBeautyRepairCheck(string what) { return FbuResult("innerbeautyrepair", what, kIbrWould); }
        public static object FelicityLoadAlarmCheck(string what) { return FbuResult("felicityloadalarm", what, kFlaWould); }
        public static object BuffLoadAlarmCheck(string what) { return FbuResult("buffloadalarm", what, kBlaWould); }
        public static object MoonBuffSunriseCheck(string what) { return FbuResult("moonbuffsunrise", what, kMbsWould); }
        public static object GiftReceiverCheck(string what) { return FbuResult("giftreceiver", what, kGrcWould); }

        // run: the pure rows; result: three slots in a row (would / fixed / errors)
        static object FbuResult(string sw, string what, int would)
        {
            if (what == "run")
            {
                bool rows = IbrProven(2f, 2f) && IbrProven(2.25f, 2f) && !IbrProven(0.25f, 2f) && !IbrProven(0f, 0f) && MbsEarly(5f, 6.5f) && !MbsEarly(6.5f, 6.5f) && !MbsEarly(6.5f, 6f);
                return sw + " check (switch " + (ShortcutOn(sw) ? "on" : "off") + "): rows=" + rows;
            }
            if (what != "result") return sw + " <run|result>";
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + (would + 1) + "=" + c[would + 1]
                + ", errors " + (would + 2) + "=" + c[would + 2];
            DiagLine(line);
            return line;
        }
    }
}
