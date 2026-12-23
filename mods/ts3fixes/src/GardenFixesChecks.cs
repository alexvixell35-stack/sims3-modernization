namespace Ts3Fixes
{
    // Harness checks of GardenFixes.cs (docs/8001). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object RoommatetendCheck(string what) { return GrdCheck("roommatetend", what, kGrdMate); }
        public static object DormantchainCheck(string what) { return GrdCheck("dormantchain", what, kGrdDorm); }
        public static object NeighborwaterCheck(string what) { return GrdCheck("neighborwater", what, kGrdNear); }
        public static object HarvestqualityCheck(string what) { return GrdCheck("harvestquality", what, kGrdQual); }
        public static object WaterkeepmostCheck(string what) { return GrdCheck("waterkeepmost", what, kGrdKeep); }
        public static object WaterfloorCheck(string what) { return GrdCheck("waterfloor", what, kGrdFloor); }
        public static object SeedpickevenCheck(string what) { return GrdCheck("seedpickeven", what, kGrdEven); }
        public static object SeedhelperallCheck(string what) { return GrdCheck("seedhelperall", what, kGrdHelp); }
        public static object PlantseedkeepCheck(string what) { return GrdCheck("plantseedkeep", what, kGrdSeed); }
        public static object CompostqualityCheck(string what) { return GrdCheck("compostquality", what, kGrdComp); }
        public static object RoommatemealCheck(string what) { return GrdCheck("roommatemeal", what, kGrdMeal); }

        // would / fixed / errors are three slots in a row
        static object GrdCheck(string sw, string what, int would)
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
            bool rows = GrdKept(150f, 100f) == 150f && GrdKept(80f, 100f) == 100f && GrdKept(150f, 120f) == 120f && GrdFromObjects(5, 5, false) && !GrdFromObjects(4, 5, false) && !GrdFromObjects(5, 5, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
