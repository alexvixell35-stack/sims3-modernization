using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.EventSystem;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // renolistenend (tuning kRenoListenEnd, ON by default, restores EA intent; docs/4811). A finished Architect renovation
    // stops listening for its clients' death, move-out and age-up events.
    //
    // [verified, decompiled InteriorDesigner.Renovation / Job / Occupation] Renovation.RegisterEventListeners adds
    // JobBecameInvalid listeners for kSimDied, kSimDescriptionDisposed, kSimMovedAwayFromTown and kMovedHousehold on both
    // clients, plus kSimAgeTransition on the secondary client for the nursery / toddler / child room jobs. Only
    // Renovation.Cleanup removes them; OnCompletion (base Job.OnCompletion -> ShutDown -> Occupation.RemoveJob) does not.
    // So a finished renovation stays referenced, and a later client event (the toddler ages up, the family moves) runs
    // LeaveJob(kJobBecameInvalid) -> Cleanup -> a second ShutDown on the dead job. That second ShutDown calls
    // Occupation.RemoveJob, which removes mJobs[job.Lot]: when the designer has since taken a new renovation at the same
    // household's lot, the new, live job is dropped from the career without its own cleanup.
    // Fix: after EA's OnCompletion, remove the renovation's listeners (EA's own EventTracker.RemoveListener) and clear the
    // list, as Cleanup would. Nothing else changes.
    //
    // Counters: [42510] would: switch off, a renovation completed with listeners left (and the pure probe, off),
    // [42511] fixed: completions whose listeners were removed (and the pure probe, on), [42512] errors, [42513] listeners
    // removed.
    // Check: RenoListenEndChecks.cs.
    public static partial class Fixes
    {
        const int kRnlWould = 42510, kRnlFixed = 42511, kRnlErrors = 42512, kRnlRemoved = 42513;
        static readonly FieldInfo sRnlListeners = typeof(InteriorDesigner.Renovation).GetField("mEventListeners", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        static void ApplyRenoListenEnd()
        {
            if (!ShortcutOn("renolistenend")) return;
            if (sRnlListeners == null) { AppliedLog().Add("tuned: kRenoListenEnd on: Renovation.mEventListeners MISSING"); return; }
            bool a = Patch(typeof(InteriorDesigner.Renovation), "OnCompletion", Type.EmptyTypes, typeof(RnlHook), "CompleteHook", "CompleteOrig");
            AppliedLog().Add("tuned: kRenoListenEnd on: Renovation.OnCompletion " + (a ? "patched" : "MISSING"));
        }

        // The fixed step (live hook and probe): EA's RemoveListener on every listener, list cleared. Returns how many went.
        internal static int RnlDrop(InteriorDesigner.Renovation r)
        {
            List<EventListener> l = sRnlListeners == null ? null : sRnlListeners.GetValue(r) as List<EventListener>;
            if (l == null) return 0;
            int n = 0;
            foreach (EventListener e in l)
            {
                if (e == null) continue;
                EventTracker.RemoveListener(e);
                n++;
            }
            l.Clear();
            return n;
        }

        static int RnlCount(InteriorDesigner.Renovation r)
        {
            List<EventListener> l = sRnlListeners == null ? null : sRnlListeners.GetValue(r) as List<EventListener>;
            return l == null ? 0 : l.Count;
        }

        public class RnlHook
        {
            public void CompleteHook()
            {
                InteriorDesigner.Renovation r = (InteriorDesigner.Renovation)(object)this;
                try { CompleteOrig(); }
                finally
                {
                    int[] c = PatchCounters();
                    try
                    {
                        if (!ShortcutOn("renolistenend")) { if (RnlCount(r) > 0) c[kRnlWould]++; }
                        else
                        {
                            int n = RnlDrop(r);
                            if (n > 0) { c[kRnlFixed]++; c[kRnlRemoved] += n; }
                        }
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { c[kRnlErrors]++; }
                }
            }
            public void CompleteOrig() { } // the original
        }

        // Pure probe (repro renolistenend-force): a constructed renovation holding two of EA's listeners (kSimDied,
        // kMovedHousehold, no-op callbacks). EA's OnCompletion has no removal, so EA's result is the count unchanged; the fixed
        // step removes them. The listeners are always removed at the end.
        static string RnlProbe(bool on)
        {
            InteriorDesigner.Renovation r = (InteriorDesigner.Renovation)FormatterServices.GetUninitializedObject(typeof(InteriorDesigner.Renovation));
            List<EventListener> l = new List<EventListener>();
            ProcessEventDelegate keep = delegate (Event e) { return ListenerAction.Keep; };
            l.Add(EventTracker.AddListener(EventTypeId.kSimDied, keep));
            l.Add(EventTracker.AddListener(EventTypeId.kMovedHousehold, keep));
            sRnlListeners.SetValue(r, l);
            int before = l.Count, ea = before, fixedLeft;
            try { RnlDrop(r); fixedLeft = RnlCount(r); }
            finally { foreach (EventListener e in new List<EventListener>(l)) EventTracker.RemoveListener(e); }
            bool bug = ea > 0 && fixedLeft == 0;
            int[] c = PatchCounters();
            if (bug) c[on ? kRnlFixed : kRnlWould]++;
            return "renolistenend probe (switch " + (on ? "on" : "off") + "): renovation with " + before + " client listeners completed; EA left " + ea
                + ", fixed left " + fixedLeft + "; verdict: " + (!bug ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
