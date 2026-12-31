using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // makeoverbirthday (docs/12657), ON by default (EA bug). No tuning change, nothing new in a save.
    // A townsperson has a birthday away from the player's view: he walks home, is taken away and comes back a stage older as a new body. When he is the client
    // of a makeover in the player's list, the job is lost with the old body. EA asks for that at a birth and at a change of the occult, not here.
    // The alarm of the birthday repeats every 15 minutes, so it is only left out while the job is in the list. Jobs run out by themselves.
    // Only the birthday that comes by itself: a cake, a wish reward, a cheat and the death of an elder go other ways, and the played family is not touched.
    public static partial class Fixes
    {
        const int kMkb = 121370;  // birthdays of a client that EA would start (off) / left for later (on) / errors
        static readonly FieldInfo sMkbWho = typeof(AgingState).GetField("SimDescription", kInstAll);

        static void ApplyMakeoverBirthday()
        {
            if (sMkbWho == null) { AppliedLog().Add("makeoverbirthday: not found: AgingState.SimDescription"); return; }
            Patch(typeof(AgingState), "AgeTransitionWithoutCakeCallback", Type.EmptyTypes, typeof(MkbHook), "BirthdayHook", "BirthdayOrig");
        }

        // Every makeover in the list counts, not only the one that is being worked on.
        static bool MkbClient(Sim s)
        {
            if (Household.ActiveHousehold == null) return false;
            foreach (SimDescription d in Household.ActiveHousehold.SimDescriptions)
            {
                Stylist st = d.Occupation as Stylist;
                IEnumerable<Job> jobs = st == null ? null : st.Jobs;
                if (jobs == null) continue;
                foreach (Job j in jobs)
                {
                    Stylist.Makeover m = j as Stylist.Makeover;
                    if (m != null && m.MakeoverTarget == s) return true;
                }
            }
            return false;
        }

        // Would EA start the birthday now, and is he such a client?
        static bool MkbHold(SimDescription d)
        {
            Sim s = d == null ? null : d.CreatedSim;
            return s != null && !s.HasBeenDestroyed && s.IsNPC && !s.IsInActiveHousehold && !d.Elder && AgingManager.Singleton != null && AgingManager.Singleton.Enabled
                && !s.SimInRabbitHolePosture && s.LotCurrent != LotManager.ActiveLot && MkbClient(s);
        }

        public class MkbHook
        {
            public void BirthdayHook()
            {
                bool later = false;
                try
                {
                    if (MkbHold(sMkbWho.GetValue(this) as SimDescription))
                    {
                        later = ShortcutOn("makeoverbirthday");
                        PatchCounters()[later ? kMkb + 1 : kMkb]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMkb + 2]++; }
                if (!later) BirthdayOrig();
            }
            public void BirthdayOrig() { } // receives AgingState.AgeTransitionWithoutCakeCallback
        }
    }
}
