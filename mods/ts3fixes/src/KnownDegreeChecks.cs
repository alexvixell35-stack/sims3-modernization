using System.Collections.Generic;
using Sims3.Gameplay.Academics;

namespace Ts3Fixes
{
    // Harness checks of KnownDegree.cs (docs/12543). Read-only.
    public static partial class Fixes
    {
        // <Switch>Check run: the pure rows; hooks: the install log; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N=" (also to
        // ts3native.log for the queue's logRequire)
        public static object DegreeonceCheck(string what) { return KdCheck("degreeonce", kKdOnce, what); }
        public static object KnowntravelCheck(string what) { return KdCheck("knowntravel", kKdTravel, what); }

        static object KdCheck(string name, int slot, string what)
        {
            int[] c = PatchCounters();
            string arm = "(switch " + (ShortcutOn(name) ? "on" : "off") + ")";
            if (what == "result")
            {
                string line = name + " result " + arm + ": would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                DiagLine(line);
                return line;
            }
            if (what == "hooks")  // what the install log says of the five hooked methods
            {
                string all = "";
                foreach (object o in AppliedLog())
                {
                    string l0 = o as string;
                    if (l0 != null && (l0.Contains("LearnAboutDegree") || l0.Contains("GetKnownInfo") || l0.Contains("MiniRelationship") || l0.StartsWith("knowntravel") || l0.StartsWith("tuned: tuning-gated"))) all += (all.Length > 0 ? "; " : "") + l0;
                }
                return name + " hooks " + arm + ": " + (all.Length > 0 ? all : "nothing in the log");
            }
            if (what != "run") return name + " <run|result|hooks>";
            AcademicDegreeNames a = (AcademicDegreeNames)1, b = (AcademicDegreeNames)2;
            List<AcademicDegreeNames> l = new List<AcademicDegreeNames>(new AcademicDegreeNames[] { a, b, a, a, b });
            bool rows = KdDoubles(l, false) == 3 && l.Count == 5 && KdDoubles(l, true) == 3 && l.Count == 2 && l[0] == a && l[1] == b && KdDoubles(l, true) == 0;
            return name + " check " + arm + ": rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : ShortcutOn(name) ? "FIXED" : "BROKEN");
        }
    }
}
