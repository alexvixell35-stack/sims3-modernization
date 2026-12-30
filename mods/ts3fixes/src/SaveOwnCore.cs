// Pure part of SaveOwn.cs: no game types, so the selftest compiles it alone.
using System;
using System.Collections;
using System.Collections.Generic;

namespace Ts3Fixes
{
    public static class SaveOwnCore
    {
        public sealed class Taken
        {
            public IList List; public int At; public object Ours, Stand;   // Stand: what the file gets instead, or null
            public Predicate<object> Busy;
        }

        public static readonly object LeaveOut = new object();   // stand's answer: the file gets nothing
        public delegate void Kept(object ours, string why);      // why: the exception's type, or null

        // Takes our entries out of one queue's list for the time of the write. ours: our types. busy: running or in transition,
        // left alone (the Sim's saved task stack holds it anyway, and the loaded task needs it in the queue). stand: the EA
        // interaction that takes its place in the file, or LeaveOut. null, our own type or a throw: none can be made, so
        // ours stays where it is (the load without the mod removes it, the load with the mod keeps the trip) and kept is told.
        public static void Out(IList list, Predicate<object> ours, Predicate<object> busy, Converter<object, object> stand, Kept kept, List<Taken> taken, ref int left)
        {
            for (int i = 0; i < list.Count; i++)
            {
                object o = list[i];
                if (o == null || !ours(o)) continue;
                // mutant: ["running entry taken", "if (busy(o)) { left++; continue; }", ""]
                if (busy(o)) { left++; continue; }
                Taken t = new Taken();
                t.List = list; t.At = i; t.Ours = o; t.Busy = busy;
                object s = null; string why = null;
                try { s = stand(o); } catch (Exception e) { why = e.GetType().Name; }
                // mutant: ["a failed stand-in drops the trip", "{ kept(o, why); continue; }", "s = LeaveOut;"]
                if (s == null || (s != LeaveOut && ours(s))) { kept(o, why); continue; }
                t.Stand = s == LeaveOut ? null : s;
                if (t.Stand != null) list[i] = t.Stand;
                else { list.RemoveAt(i); i--; }
                taken.Add(t);
            }
        }

        // newest first, so each index means what it meant when it was recorded. A stand-in that moved, left or started since
        // is EA's now and stays as it is; returns how many of ours were not put back for that reason.
        public static int Back(List<Taken> taken)
        {
            int lost = 0;
            // mutant: ["restored oldest first", "for (int k = taken.Count - 1; k >= 0; k--)", "for (int k = 0; k < taken.Count; k++)"]
            for (int k = taken.Count - 1; k >= 0; k--)
            {
                Taken t = taken[k];
                if (t.Stand == null)
                {
                    if (!t.List.Contains(t.Ours)) t.List.Insert(Math.Min(t.At, t.List.Count), t.Ours);
                    continue;
                }
                // mutant: ["moved stand-in overwritten", "t.At >= t.List.Count || t.List[t.At] != t.Stand", "false"]
                // mutant: ["running stand-in overwritten", "|| t.Busy(t.Stand)", ""]
                if (t.At >= t.List.Count || t.List[t.At] != t.Stand || t.Busy(t.Stand)) { lost++; continue; }
                // mutant: ["stand-in left in the queue", "t.List[t.At] = t.Ours;", ""]
                t.List[t.At] = t.Ours;
            }
            taken.Clear();
            return lost;
        }
    }
}
