using Sims3.Gameplay.ActorSystems;

namespace Ts3Fixes
{
    // hydrophobicroll harness check (docs/2909). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // HydrophobicRollCheck run: decision rows (EA false + two or more occults + no occult -> accept; single occult, "All", an occult Sim
        //   or EA true -> not) and the trait table: which dictionary traits name two or more occults (Hydrophobic expected).
        //   result  one line "hydrophobicroll result (switch on|off): would 30651=, fixed 30650=, errors 30652="
        //           (also to ts3native.log for the queue's logRequire)
        public static object HydrophobicRollCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("hydrophobicroll");
            string counters = "would 30651=" + c[kHrqWould] + ", fixed 30650=" + c[kHrqFixed] + ", errors 30652=" + c[kHrqErrors];
            if (what == "result")
            {
                string line = "hydrophobicroll result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "hydrophobicroll <run|result>";
            const uint two = 8u | 0x40u, one = 8u;
            bool rows = HrqAccept(false, two, 0) && !HrqAccept(true, two, 0) && !HrqAccept(false, one, 0) && !HrqAccept(false, uint.MaxValue, 0)
                && !HrqAccept(false, two, 8u) && !HrqAccept(false, 0u, 0);
            string multi = "";
            foreach (Trait t in TraitManager.GetDictionaryTraits)
            {
                if (t == null) continue;
                uint f = (uint)t.OccultAvailabiltiyFlag;
                if (f != uint.MaxValue && (f & (f - 1)) != 0) multi += (multi.Length > 0 ? "," : "") + t.Guid;
            }
            return "hydrophobicroll check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; multi-occult traits: " + (multi.Length > 0 ? multi : "none")
                + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN") + "; " + counters;
        }
    }
}
