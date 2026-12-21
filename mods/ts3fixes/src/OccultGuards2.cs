using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.Gameplay.Objects.TombObjects;

namespace Ts3Fixes
{
    // mummyjarcount / plumbotlistenerdup (tunings kMummyJarCount, kPlumbotListenerDup, default off; docs/2098). Rules in
    // OccultGuards2Core.cs. [verified, decompiled]
    //  - mummyjarcount: Sarcophagus.GetMummyIngredients adds every canopic jar in the Sim's inventory and never stops at five.
    //    DoesSimHaveAllMummyIngredients tests >= 5, but SummonPlayableMummy.Run returns false unless the list holds exactly
    //    five, and its Cleanup releases the jars only then. A Sim with six or more jars is offered the summon, it always
    //    fails, and the first five jars stay marked in use. Fix: a step of the shared GetMummyIngredients hook
    //    (SarcJarsShared.cs, also used by canopicjars) cuts EA's list to its first five, the ones EA marked in use.
    //  - plumbotlistenerdup: OccultRobot.SetupInstantiatedSim calls base (-> SetupSimHandlers, which adds the kLeftConversation
    //    listener and the RobotMoodChanged handler when mLeaveConversationListener is null), then adds both again with no
    //    guard. The first listener is overwritten in the field and never removed (OnRemoval removes only the field's), and
    //    every later instantiation of the same description adds one more. Each runs OnConversationLeft on every conversation
    //    end in the world; the extra mood handler runs UpdateFacialVFXFromMood twice per mood change. Fix: after
    //    SetupInstantiatedSim, the robot's kLeftConversation listeners other than the one in its field, and its extra
    //    RobotMoodChanged handlers, are removed (ContainsListener-style, as OccultImaginaryFriend.SetupSimHandlers guards).
    //    Instantiate path only: the stale field after a load (SetupSimHandlers skips a field that is set) is not touched.
    // Hooks install only when the switch is True at load; the runtime switch decides per call.
    // Counters [10031-10040] (reservation fixes-10031): jar lists cut to five / would / errors / listeners removed / mood
    //   handlers removed / would / errors / 10038-10040 spare.
    public static partial class Fixes
    {
        static FieldInfo sOg2Listener, sOg2Owner, sOg2Tracker, sOg2Mood;

        static void ApplyOccultGuards2()
        {
            if (Instantiator.kMummyJarCount && !SjRegister(sOg2JarStep))  // SarcJarsShared.cs: one hook on the method, shared with canopicjars
                AppliedLog().Add("mummyjarcount: Sarcophagus.GetMummyIngredients shared hook not installed");
            if (Instantiator.kPlumbotListenerDup)
            {
                sOg2Listener = typeof(OccultRobot).GetField("mLeaveConversationListener", kInstAll);
                sOg2Owner = typeof(OccultRobot).GetField("mOwningSim", kInstAll);
                sOg2Tracker = typeof(EventTracker).GetField("mListeners", kInstAll);
                sOg2Mood = typeof(MoodManager).GetField("RobotMoodChanged", kInstAll);
                if (sOg2Listener == null || sOg2Owner == null || sOg2Tracker == null || sOg2Mood == null)
                    AppliedLog().Add("plumbotlistenerdup: OccultRobot / EventTracker / MoodManager fields not found, not patched");
                else Patch(typeof(OccultRobot), "SetupInstantiatedSim", typeof(Og2RobotHook), "SetupHook", "SetupOrig");
            }
        }

        // mummyjarcount's step of the shared Sarcophagus.GetMummyIngredients hook (SarcJarsShared.cs). EA's body ran unchanged:
        // eaCount jars, the first five marked in use when setInUse (EA marks when the list reaches five). More than five: the
        // list is cut to those five.
        static readonly SjStep sOg2JarStep = Og2Jars;
        static void Og2Jars(Sim sim, int eaCount, List<CollectableRelic> list)
        {
            try
            {
                bool on = ShortcutOn("mummyjarcount");
                int d = Og2Core.Jars(on, eaCount);
                if (d == Og2Core.Would) PatchCounters()[10032]++;
                else if (d == Og2Core.Act)
                {
                    SjTrim(list, Og2Core.Keep(eaCount));
                    PatchCounters()[10031]++;
                }
            }
            catch (Exception) { PatchCounters()[10033]++; }
        }

        public class Og2RobotHook
        {
            public void SetupHook(Sim owningSim)
            {
                SetupOrig(owningSim);
                try { Og2Dedupe((object)this as OccultRobot, ShortcutOn("plumbotlistenerdup")); }
                catch (Exception) { PatchCounters()[10037]++; }
            }
            public void SetupOrig(Sim owningSim) { }  // receives OccultRobot.SetupInstantiatedSim
        }

        static void Og2Dedupe(OccultRobot r, bool on)
        {
            if (r == null) return;
            EventListener cur = sOg2Listener.GetValue(r) as EventListener;
            bool curOk = cur != null && EventTracker.ContainsListener(cur);
            Dictionary<ulong, Dictionary<ulong, List<EventListener>>> all =
                sOg2Tracker.GetValue(EventTracker.Instance) as Dictionary<ulong, Dictionary<ulong, List<EventListener>>>;
            Dictionary<ulong, List<EventListener>> byKey;
            if (all != null && all.TryGetValue((ulong)EventTypeId.kLeftConversation, out byKey))
            {
                List<EventListener> extra = new List<EventListener>();
                foreach (List<EventListener> l in byKey.Values)
                    foreach (EventListener e in l)
                    {
                        DelegateListener d = e as DelegateListener;
                        bool mine = d != null && d.Delegate != null && d.Delegate.Target == (object)r && d.Delegate.Method.Name == "OnConversationLeft";
                        int x = Og2Core.Extra(on, mine, e == cur, curOk);
                        if (x == Og2Core.Act) extra.Add(e);
                        else if (x == Og2Core.Would) PatchCounters()[10036]++;
                    }
                foreach (EventListener e in extra) { EventTracker.RemoveListener(e); PatchCounters()[10034]++; }
            }
            Sim s = sOg2Owner.GetValue(r) as Sim;
            MoodManager mm = s != null ? s.MoodManager : null;
            Delegate md = mm != null ? sOg2Mood.GetValue(mm) as Delegate : null;
            if (md == null) return;
            Delegate[] list = md.GetInvocationList();
            bool kept = false, changed = false;
            for (int i = 0; i < list.Length; i++)
            {
                bool mine = list[i].Target == (object)r && list[i].Method.Name == "UpdateFacialVFXFromMood";
                int x = Og2Core.Extra(on, mine, mine && !kept, true);
                if (mine) kept = true;
                if (x == Og2Core.Act) { md = Delegate.Remove(md, list[i]); changed = true; PatchCounters()[10035]++; }
                else if (x == Og2Core.Would) PatchCounters()[10036]++;
            }
            if (changed) sOg2Mood.SetValue(mm, md);
        }
    }
}
