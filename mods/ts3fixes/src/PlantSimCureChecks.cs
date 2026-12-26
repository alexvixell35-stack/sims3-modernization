using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness checks of PlantSimCure.cs (docs/7101). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object PlantCurePaysCheck(string what) { return PccCheck("plantcurepays", what, kPcpWould); }
        public static object PlantCureHairCheck(string what) { return PccCheck("plantcurehair", what, kPchWould); }
        public static object PlantCureBornCheck(string what) { return PccCheck("plantcureborn", what, kPcbWould); }
        public static object CurePlantCheck(string what) { return PccCheck("cureplant", what, kCupWould); }
        public static object PlantSpecialOutfitsCheck(string what) { return PccCheck("plantspecialoutfits", what, kPloWould); }
        public static object LeftHandKeepCheck(string what) { return PccCheck("lefthandkeep", what, kLhkWould); }

        // would / fixed / errors are three slots in a row
        static object PccCheck(string sw, string what, int would)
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
            bool rows = PcNoColor(0u, 0u, 0u, 0u) && !PcNoColor(0u, 0u, 0u, 4278190080u) && !PcNoColor(1u, 0u, 0u, 0u) && PcClothes(Sims3.SimIFace.CAS.BodyTypes.FullBody) && !PcClothes(Sims3.SimIFace.CAS.BodyTypes.Hair)
                && LhkLost(CASAgeGenderFlags.LeftHanded, 0) && !LhkLost(0, 0) && !LhkLost(CASAgeGenderFlags.LeftHanded, CASAgeGenderFlags.RightHanded);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
