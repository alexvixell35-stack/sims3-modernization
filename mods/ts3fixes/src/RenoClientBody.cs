using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // renoclientbody (docs/12629), ON by default (EA bug). No tuning change, nothing new in a save, no game method hooked.
    // A townie's birthday out of view (AgeUpNpcSituation) destroys his body and builds a new one. An architect's renovation keeps the body of its
    // client (Renovation.mPrimaryClient), set once: the test for "Complete Renovation" then compares with the old body and never passes, and the
    // listeners for the client's death and move are on the old body too.
    // Here: when a Sim gets a body, a renovation of his home whose client has lost his takes this one, and listens to it.
    public static partial class Fixes
    {
        const int kRcbWould = 121100;  // clients left without a body (off) / given their new one (on) / errors
        static EventListener sRcbBorn;
        static readonly BindingFlags sRcbAny = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static void ApplyRenoClientBody()
        {
            World.OnWorldLoadFinishedEventHandler += new EventHandler(RcbLoaded);
            AppliedLog().Add("renoclientbody: a renovation follows its client into a new body after a birthday (docs/12629)");
        }

        static void RcbLoaded(object sender, EventArgs e)
        {
            try
            {
                if (sRcbBorn != null) EventTracker.RemoveListener(sRcbBorn);
                sRcbBorn = EventTracker.AddListener(EventTypeId.kSimInstantiated, RcbBorn);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kRcbWould + 2]++; }
        }

        static bool RcbGone(Sim s) { return s != null && (s.HasBeenDestroyed || s.SimDescription == null); }

        static ListenerAction RcbBorn(Event e)
        {
            try
            {
                Sim born = e.TargetObject as Sim;
                Household mine = Household.ActiveHousehold;
                if (born == null || mine == null || born.Household == null || born.Household == mine || !born.IsHuman || !born.SimDescription.YoungAdultOrAbove) return ListenerAction.Keep;
                foreach (SimDescription d in mine.SimDescriptions)
                {
                    InteriorDesigner job = d.Occupation as InteriorDesigner;
                    Dictionary<Lot, Job> all = job == null ? null : typeof(Occupation).GetField("mJobs", sRcbAny).GetValue(job) as Dictionary<Lot, Job>;
                    Job j;
                    if (all != null && born.LotHome != null && all.TryGetValue(born.LotHome, out j))
                    {
                        InteriorDesigner.Renovation r = j as InteriorDesigner.Renovation;
                        if (r == null) continue;
                        string f = RcbGone(r.Client) ? "mPrimaryClient" : null;
                        FieldInfo second = typeof(InteriorDesigner.Renovation).GetField("mSecondaryClient", sRcbAny);
                        if (f == null && r.Client != born && RcbGone(second.GetValue(r) as Sim)) f = "mSecondaryClient";
                        if (f == null) continue;
                        bool on = ShortcutOn("renoclientbody");
                        if (on)
                        {
                            typeof(InteriorDesigner.Renovation).GetField(f, sRcbAny).SetValue(r, born);
                            typeof(InteriorDesigner.Renovation).GetMethod("RegisterEventListeners", sRcbAny, null, new Type[] { typeof(Sim), typeof(EventTypeId[]) }, null)
                                .Invoke(r, new object[] { born, new EventTypeId[] { EventTypeId.kSimDied, EventTypeId.kSimDescriptionDisposed, EventTypeId.kSimMovedAwayFromTown, EventTypeId.kMovedHousehold } });
                        }
                        PatchCounters()[on ? kRcbWould + 1 : kRcbWould]++;
                    }
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kRcbWould + 2]++; }
            return ListenerAction.Keep;
        }
    }
}
