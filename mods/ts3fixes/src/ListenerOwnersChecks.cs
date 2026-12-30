using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;

namespace Ts3Fixes
{
    // Harness check of occtasklistenhh (ListenerOwners.cs, docs/990 §5d): EA's own methods, no save.
    public static partial class Fixes
    {
        public static object OccTaskListenCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("occtasklistenhh");
            string line = "occtasklistenhh " + what + " (switch " + (on ? "on" : "off") + "): ";
            try
            {
                if (what == "result") line += "would 26124=" + c[26124] + ", done 5853=" + c[5853] + ", errors 5854=" + c[5854];
                else line += LocForce(on);
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }

        // the task listeners in EA's tracker that belong to this job; remove = take them out
        static int LocCount(Occupation job, bool remove)
        {
            Dictionary<ulong, Dictionary<ulong, List<EventListener>>> all = (Dictionary<ulong, Dictionary<ulong, List<EventListener>>>)typeof(EventTracker).GetField("mListeners", kInstAll).GetValue(EventTracker.Instance);
            List<EventListener> mine = new List<EventListener>();
            Dictionary<ulong, List<EventListener>> tasks;
            if (!all.TryGetValue((ulong)EventTypeId.kSimCompletedOccupationTask, out tasks)) return 0;
            foreach (List<EventListener> list in tasks.Values)
                foreach (EventListener l in list)
                {
                    DelegateListener d = l as DelegateListener;
                    if (d != null && d.Delegate != null && object.ReferenceEquals(d.Delegate.Target, job)) mine.Add(l);
                }
            if (remove) foreach (EventListener l in mine) EventTracker.RemoveListener(l);
            return mine.Count;
        }

        static string LocForce(bool on)
        {
            Sim a = PlumbBob.SelectedActor, b = null;
            if (a != null) foreach (Sim s in a.Household.Sims) if (s != a && s.IsHuman && s.Occupation == null) { b = s; break; }
            if (b == null) return "two Sims needed, one without a job; verdict: UNKNOWN";
            if (a.Occupation == null)
            {
                Career police = null;
                foreach (Career k in CareerManager.CareerList) if (k is LawEnforcement) { police = k; break; }
                if (police == null || police.Locations.Count == 0) return "no police station; verdict: UNKNOWN";
                AcquireOccupationParameters ask = new AcquireOccupationParameters(police.Guid, police.Locations[0], false, false);
                ask.ForceAutomaticChange = true;  // no question window in a check
                a.AcquireOccupation(ask);
            }
            Occupation job = a.Occupation;
            if (job == null) return "no job; verdict: UNKNOWN";
            LocCount(job, true);
            sLoTaskL.SetValue(job, null);
            job.OnOwnerBecameSelectable();
            int start = LocCount(job, false);
            Occupation.SimCompletedTask(b, TaskId.MopPuddle, null);
            job.OnOwnerBecameSelectable();  // what a change of the played household calls
            int end = LocCount(job, false);
            return "listeners for finished tasks of one job " + start + ", after a Sim without a job has mopped and the household was played again " + end + "; verdict: "
                + (start == 1 && end == 1 && on ? "FIXED" : start == 1 && end == 2 && !on ? "BROKEN" : "WRONG");
        }
    }
}
