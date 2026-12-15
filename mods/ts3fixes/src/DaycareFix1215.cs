using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.CAS;

namespace Ts3Fixes
{
    // docs/2065, one EA daycare bug. problemchildclear + problemchildclearhh (default on, EA bug: household too). Rule in DaycareFix1215Core.cs.
    //  problemchildclear  DaycareChildManagerProblemChild.ProblemChildSimDescId is one static for the whole town. Cleanup (from
    //                     Daycare.RemoveDaycareChild) calls the static ClearProblemChild: after child 1 was solved (AddProblemChildScore
    //                     clears the id) child 2 became the problem child (Daycare.GetNewDaycareChildren, HasProblemChild() is false), then removing
    //                     child 1 zeroes child 2's id: HasProblemChild() is false again, a third child is made a problem child while child 2 keeps the
    //                     hidden trait and the motive. Hook on Cleanup: read the static before EA's body, put it back afterwards when it belonged
    //                     to another child. OnDaycareOwnerBecameUnselectable's clear is an owner change and stays.
    // Numbers are statics read by DaycareFix1215Check.
    public static partial class Fixes
    {
        static FieldInfo sDcrId, sDcrDaycare;
        static int sDcrLogFrom = -1, sDcrLogTo = -1, sDcrKept, sDcrCleanups, sDcrErrors;

        static void ApplyDaycareFix1215()
        {
            sDcrLogFrom = AppliedLog().Count;
            sDcrId = typeof(DaycareChildManagerProblemChild).GetField("ProblemChildSimDescId", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            sDcrDaycare = typeof(DaycareChildManager).GetField("mDaycare", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (sDcrId == null) AppliedLog().Add("problemchildclear: ProblemChildSimDescId not found, not patched");
            else Patch(typeof(DaycareChildManagerProblemChild), "Cleanup", Type.EmptyTypes, typeof(Dcr15CleanupHook), "CleanHook", "CleanOrig");
            sDcrLogTo = AppliedLog().Count;
        }

        static bool Dcr15On(DaycareChildManagerProblemChild m)
        {
            if (!ShortcutOn("problemchildclear")) return false;
            if (ShortcutOn("problemchildclearhh")) return true;
            Daycare d = sDcrDaycare == null ? null : sDcrDaycare.GetValue(m) as Daycare;
            return d == null || !IsPlayerDesc(d.OwnerDescription);
        }

        public class Dcr15CleanupHook
        {
            public void CleanHook()
            {
                ulong before = 0UL;
                ulong mine = 0UL;
                bool on = false;
                DaycareChildManagerProblemChild m = (DaycareChildManagerProblemChild)(object)this;
                try
                {
                    sDcrCleanups++;
                    on = Dcr15On(m);
                    if (on) { before = (ulong)sDcrId.GetValue(null); mine = m.ChildSimDescId; }
                }
                catch (Exception) { sDcrErrors++; on = false; }
                CleanOrig();
                try
                {
                    if (!on) return;
                    ulong after = (ulong)sDcrId.GetValue(null);
                    ulong want = DaycareFix1215Core.IdAfterCleanup(true, before, after, mine);
                    if (want != after) { sDcrId.SetValue(null, want); sDcrKept++; }
                }
                catch (Exception) { sDcrErrors++; }
            }
            public void CleanOrig() { } // receives DaycareChildManagerProblemChild.Cleanup's original body
        }

        static string Dcr15Missed()
        {
            if (sDcrLogFrom < 0 || sDcrLogTo < sDcrLogFrom) return "not-applied";
            List<object> log = AppliedLog();
            List<string> m = new List<string>();
            for (int i = sDcrLogFrom; i < sDcrLogTo && i < log.Count; i++)
            {
                string s = log[i] as string;
                if (s != null && !s.EndsWith(": ok")) m.Add(s);
            }
            return m.Count == 0 ? "none" : string.Join("; ", m.ToArray());
        }

        // 'status': swap in place (1 on a full install), refused ones, how often the fix kept another child's id
        public static string DaycareFix1215Check(string op)
        {
            if (op != "status") return "daycarefix1215 <status>";
            return "daycarefix1215: status hooks=" + EpSwapCount(typeof(Dcr15CleanupHook)) + "/1 missed=" + Dcr15Missed()
                + " cleanups=" + sDcrCleanups + " idkept=" + sDcrKept + " errors=" + sDcrErrors
                + " switches=" + (ShortcutOn("problemchildclear") ? "1" : "0");
        }
    }
}
