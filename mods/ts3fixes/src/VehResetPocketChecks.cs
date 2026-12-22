namespace Ts3Fixes
{
    // vehresetpocket / vehresetpockethh / ageupvehkeep harness check (docs/2662). "run" and the result ops are read-only.
    public static partial class Fixes
    {
        // VehResetPocketCheck run          the rule tables
        //                     result       vehresetpocket counters; also written to ts3native.log
        //                     hhresult     vehresetpockethh counters; also written to ts3native.log
        //                     ageupresult  ageupvehkeep counters; also written to ts3native.log
        //                     sweep        one hourly pass now (acts as the hourly alarm does)
        public static object VehResetPocketCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result" || what == "hhresult" || what == "ageupresult")
            {
                string sw = what == "result" ? "vehresetpocket" : what == "hhresult" ? "vehresetpockethh" : "ageupvehkeep";
                int would = what == "result" ? kVrpWould : what == "hhresult" ? kVrpWouldHh : kAvkWould, fixedSlot = what == "result" ? kVrpPocket : what == "hhresult" ? kVrpPocketHh : kAvkHome;
                string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + fixedSlot + "=" + c[fixedSlot]
                    + ", errors " + kVrpErrors + "=" + c[kVrpErrors] + ", flag only " + kVrpFlag + "=" + c[kVrpFlag] + ", kept " + kVrpKept + "=" + c[kVrpKept]
                    + ", hourly " + kVrpSweep + "=" + c[kVrpSweep] + ", hourly would " + kVrpSweepWould + "=" + c[kVrpSweepWould] + ", ageup kept " + kAvkKept + "=" + c[kAvkKept];
                DiagLine(line);
                return line;
            }
            if (what == "sweep") { VrpSweep(); return "vehresetpocket sweep: healed " + c[kVrpSweep] + ", would " + c[kVrpSweepWould] + ", remembered " + sVrpSeen.Count; }
            if (what != "run") return "vehresetpocket <run|result|hhresult|ageupresult|sweep>";
            // VrpAction(ownable, gone, othersInIt, loose, flagged, driverHasInventory, driversOwn)
            bool rows = VrpAction(true, false, false, true, true, true, true) == 2 && VrpAction(true, false, false, true, false, true, true) == 2
                && VrpAction(true, false, false, false, true, true, true) == 1 && VrpAction(true, false, false, false, false, true, true) == 0
                && VrpAction(true, false, true, true, true, true, true) == 0 && VrpAction(false, false, false, true, true, true, true) == 0
                && VrpAction(true, true, false, true, true, true, true) == 0 && VrpAction(true, false, false, true, true, false, true) == 1
                && VrpAction(true, false, false, true, true, true, false) == 1
                // VrpSweepAction(flagged, gone, hasDriver, inUse, seenLastPass)
                && VrpSweepAction(true, false, false, false, false) == 1 && VrpSweepAction(true, false, false, false, true) == 2
                && VrpSweepAction(false, false, false, false, true) == 0 && VrpSweepAction(true, false, true, false, true) == 0
                && VrpSweepAction(true, false, false, true, true) == 0 && VrpSweepAction(true, true, false, false, true) == 0
                // AvkBring(clearing, selectable, ownable, gone, ownedByHome, usableBySim, inInventory, inUse, atHome)
                && AvkBring(true, true, true, false, true, false, false, false, false) && !AvkBring(false, true, true, false, true, false, false, false, false)
                && !AvkBring(true, false, true, false, true, false, false, false, false) && !AvkBring(true, true, true, false, true, true, false, false, false)
                && !AvkBring(true, true, true, false, true, false, true, false, false) && !AvkBring(true, true, true, false, true, false, false, true, false)
                && !AvkBring(true, true, true, false, true, false, false, false, true) && !AvkBring(true, true, true, false, false, false, false, false, false);
            bool on = ShortcutOn("vehresetpocket"), hh = ShortcutOn("vehresetpockethh"), age = ShortcutOn("ageupvehkeep");
            return "vehresetpocket check (vehresetpocket " + (on ? "on" : "off") + ", vehresetpockethh " + (hh ? "on" : "off") + ", ageupvehkeep " + (age ? "on" : "off") + "): rows=" + rows
                + ", hooked=" + sVrpHooked + "; verdict: " + (!rows ? "UNEXPECTED" : on && hh && age ? "FIXED" : "BROKEN") + "; pocketed " + c[kVrpPocket] + ", household pocketed " + c[kVrpPocketHh]
                + ", flag only " + c[kVrpFlag] + ", would " + c[kVrpWould] + ", household would " + c[kVrpWouldHh] + ", errors " + c[kVrpErrors];
        }
    }
}
