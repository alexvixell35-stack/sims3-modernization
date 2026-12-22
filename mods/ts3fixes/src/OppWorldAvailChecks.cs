using Sims3.SimIFace;

namespace Ts3Fixes
{
    // oppworldavail harness check (docs/3504). Read-only.
    public static partial class Fixes
    {
        // OppWorldAvailCheck run: AddOpportunityNow's world rule. Undefined: any world; SunsetValley: the Sim's home world only
        //   (whatever it is); another world: that world only.
        //   result  one line "oppworldavail result (switch on|off): would 34632=, refused 34633=, errors 34634="
        public static object OppWorldAvailCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("oppworldavail");
            string counts = "would 34632=" + c[kOwaWould] + ", refused 34633=" + c[kOwaRefused] + ", errors 34634=" + c[kOwaErrors];
            if (what == "result")
            {
                string line = "oppworldavail result (switch " + (on ? "on" : "off") + "): " + counts;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "oppworldavail <run|result>";
            WorldName sv = WorldName.SunsetValley, ri = WorldName.RiverView, fw = WorldName.FutureWorld;
            bool rows = !OwaRefused(WorldName.Undefined, sv, fw) && !OwaRefused(sv, ri, ri) && OwaRefused(sv, sv, fw)
                && !OwaRefused(fw, sv, fw) && OwaRefused(fw, sv, sv);
            return "oppworldavail check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; " + counts;
        }
    }
}
