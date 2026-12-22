using System.Collections.Generic;
using Sims3.Gameplay.Careers;

namespace Ts3Fixes
{
    // careertransfergate harness check (docs/3501). Read-only.
    public static partial class Fixes
    {
        // CareerTransferGateCheck run: DoTransfer's tests as rows. In the branch, never quit: accepted; not in the branch:
        //   refused (branch); quit at a lower level: refused (quit), even in the branch; quit at the same level: accepted. A level
        //   shows only when some branch has it; -1 is in no branch.
        //   result  one line "careertransfergate result (switch on|off): would 34608=, skipped 34609=, branch 34610=, errors 34611="
        public static object CareerTransferGateCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("careertransfergate");
            string counts = "would 34608=" + c[kCtgWould] + ", skipped 34609=" + c[kCtgSkipped] + ", branch 34610=" + c[kCtgBranch] + ", errors 34611=" + c[kCtgErrors];
            if (what == "result")
            {
                string line = "careertransfergate result (switch " + (on ? "on" : "off") + "): " + counts;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "careertransfergate <run|result>";
            Dictionary<string, Dictionary<int, CareerLevel>> lv = new Dictionary<string, Dictionary<int, CareerLevel>>();
            lv["Base"] = new Dictionary<int, CareerLevel>(); lv["Base"][5] = null;
            lv["SpecialAgent"] = new Dictionary<int, CareerLevel>(); lv["SpecialAgent"][6] = null;
            bool rows = CtgRefusal(true, -1, 5) == 0 && CtgRefusal(false, -1, 6) == 1 && CtgRefusal(true, 3, 5) == 2 && CtgRefusal(true, 5, 5) == 0
                && CtgShown(lv, 6) && CtgShown(lv, 5) && !CtgShown(lv, kCtgNoLevel) && !CtgShown(null, 5);
            return "careertransfergate check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; " + counts;
        }
    }
}
