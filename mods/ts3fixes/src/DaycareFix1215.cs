using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/2065, one EA daycare bug. problemchildclear + problemchildclearhh (default on, EA bug: household too). Rule in DaycareFix1215Core.cs.
    //  problemchildclear  DaycareChildManagerProblemChild.ProblemChildSimDescId is one static for the whole town. Cleanup (from
    //                     Daycare.RemoveDaycareChild) calls the static ClearProblemChild: after child 1 was solved (AddProblemChildScore
    //                     clears the id) child 2 became the problem child (Daycare.GetNewDaycareChildren, HasProblemChild() is false), then removing
    //                     child 1 zeroes child 2's id: HasProblemChild() is false again, a third child is made a problem child while child 2 keeps the
    //                     hidden trait and the motive. Hook on Cleanup: read the static before EA's body, put it back afterwards when it belonged
    //                     to another child. OnDaycareOwnerBecameUnselectable's clear is an owner change and stays.
    // Counters (PatchCounters, block 24200-24239): [24200] would (another child's id zeroed by EA's Cleanup while the runtime switch
    // is off, or household daycare with problemchildclearhh off: EA's zero kept), [24201] id kept (NPC daycare), [24202] id kept
    // (household daycare), [24203] errors, [24204] problem-child manager cleanups seen. The detection (three reads around EA's body)
    // is read-only and runs the same way on and off.
    public static partial class Fixes
    {
        const int kDcrWould = 24200, kDcrNpc = 24201, kDcrHh = 24202, kDcrErrors = 24203, kDcrCleanups = 24204;
        static FieldInfo sDcrId, sDcrDaycare;
        static int sDcrLogFrom = -1, sDcrLogTo = -1;

        static void ApplyDaycareFix1215()
        {
            sDcrLogFrom = AppliedLog().Count;
            sDcrId = typeof(DaycareChildManagerProblemChild).GetField("ProblemChildSimDescId", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            sDcrDaycare = typeof(DaycareChildManager).GetField("mDaycare", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (sDcrId == null) AppliedLog().Add("problemchildclear: ProblemChildSimDescId not found, not patched");
            else Patch(typeof(DaycareChildManagerProblemChild), "Cleanup", Type.EmptyTypes, typeof(Dcr15CleanupHook), "CleanHook", "CleanOrig");
            sDcrLogTo = AppliedLog().Count;
        }

        // True when the manager's daycare belongs to a household Sim (the hh twin decides then).
        static bool Dcr15PlayerDaycare(DaycareChildManagerProblemChild m)
        {
            Daycare d = sDcrDaycare == null ? null : sDcrDaycare.GetValue(m) as Daycare;
            return d != null && IsPlayerDesc(d.OwnerDescription);
        }

        public class Dcr15CleanupHook
        {
            public void CleanHook()
            {
                int[] c = PatchCounters();
                ulong before = 0UL;
                ulong mine = 0UL;
                bool seen = false;
                DaycareChildManagerProblemChild m = (DaycareChildManagerProblemChild)(object)this;
                try
                {
                    c[kDcrCleanups]++;
                    before = (ulong)sDcrId.GetValue(null);
                    mine = m.ChildSimDescId;
                    seen = true;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kDcrErrors]++; }
                CleanOrig();
                if (!seen) return;
                try
                {
                    ulong after = (ulong)sDcrId.GetValue(null);
                    ulong want = DaycareFix1215Core.IdAfterCleanup(true, before, after, mine);
                    if (want == after) return;
                    bool hh = Dcr15PlayerDaycare(m);
                    if (!ShortcutOn("problemchildclear") || (hh && !ShortcutOn("problemchildclearhh"))) { c[kDcrWould]++; return; } // EA's zero kept
                    sDcrId.SetValue(null, want);
                    c[hh ? kDcrHh : kDcrNpc]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kDcrErrors]++; }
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

        // 'status': swap in place (1 on a full install), refused ones, the counters.
        // 'result': one line "problemchildclear result (switch on|off): would 24200=, fixed 24201=, fixed hh 24202=, errors 24203=, cleanups 24204="
        //           (also to ts3native.log for the queue's logRequire).
        public static string DaycareFix1215Check(string op)
        {
            int[] c = PatchCounters();
            string counts = "would 24200=" + c[kDcrWould] + ", fixed 24201=" + c[kDcrNpc] + ", fixed hh 24202=" + c[kDcrHh]
                + ", errors 24203=" + c[kDcrErrors] + ", cleanups 24204=" + c[kDcrCleanups];
            if (op == "result")
            {
                string line = "problemchildclear result (switch " + (ShortcutOn("problemchildclear") ? "on" : "off") + "): " + counts;
                DiagLine(line);
                return line;
            }
            if (op != "status") return "daycarefix1215 <status|result>";
            return "daycarefix1215: status hooks=" + EpSwapCount(typeof(Dcr15CleanupHook)) + "/1 missed=" + Dcr15Missed()
                + " " + counts + " switches=" + (ShortcutOn("problemchildclear") ? "1" : "0");
        }
    }
}
