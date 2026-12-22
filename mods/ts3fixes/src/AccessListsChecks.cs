using Sims3.Gameplay.Abstracts;

namespace Ts3Fixes
{
    // doorlocknoopen / vipropedup harness checks (docs/6003). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object DoorLockNoOpenCheck(string what) { return DlnCheck("doorlocknoopen", what, kDlnWould, kDlnFixed, kDlnErrors); }
        public static object VipRopeDupCheck(string what) { return DlnCheck("vipropedup", what, kVrdWould, kVrdFixed, kVrdErrors); }

        static object DlnCheck(string sw, string what, int would, int fixd, int err)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            if (what == "result")
            {
                string line = sw + " result (switch " + (on ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + fixd + "=" + c[fixd]
                    + ", errors " + err + "=" + c[err];
                DiagLine(line);
                return line;
            }
            if (what != "run") return sw + " <run|result>";
            bool rows = DlnKeep(CommonDoor.tLock.SelectedActor, kDlAnybody, true, false) == kDlKeep && DlnKeep(CommonDoor.tLock.SelectedHousehold, kDlAnybody, true, false) == kDlKeep
                && DlnKeep(CommonDoor.tLock.SelectedHousehold, kDlAnybody, false, false) == kDlNobody && DlnKeep(CommonDoor.tLock.OwnerList, kDlAnybody, true, false) == kDlPrune
                && DlnKeep(CommonDoor.tLock.SelectedActor, kDlAnybody, true, true) == kDlAnybody && DlnKeep(CommonDoor.tLock.SelectedHousehold, kDlRepoint, true, false) == kDlRepoint
                && VrdRepeat(new System.Collections.Generic.List<ulong>(new ulong[] { 7 }), 7) && !VrdRepeat(new System.Collections.Generic.List<ulong>(new ulong[] { 7 }), 8) && !VrdRepeat(null, 7);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
