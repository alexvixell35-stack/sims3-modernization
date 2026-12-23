using System;
using System.Collections;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // questsimsafe (ON by default, beyond EA, docs/12396): an NPC a played Sim's running quest needs does not die of old age before the quest ends.
    // EA: the quest's Sims carry a protection flag that only story progression reads; the daily aging check does not.
    // Here: that check says "not old enough" for an elder a running quest needs, and a death already set for the next hours is dropped the way EA
    // drops one that Sim.Kill refuses. EA asks again every day, so he can die once the quest is over. His age and life span are not touched.
    // Decided by the running quests, not by EA's flag, which can stay behind when the Sim was not in the world as the quest ended.
    // 119481 would, 119482 deaths dropped, 119483 errors, 119484 daily checks answered no, 119485 the same for Sims of other worlds. 119486-119510 spare.
    public static partial class Fixes
    {
        const int kQss = 119481;

        static void ApplyQuestSimSafe()
        {
            Patch(typeof(AgingManager), "SimIsOldEnoughToTransition", new Type[] { typeof(AgingState) }, typeof(QssHook), "OldHook", "OldOrig");
            Patch(typeof(AgingManager), "SimIsOldEnoughToTransition", new Type[] { typeof(MiniSimDescription) }, typeof(QssMiniHook), "MiniHook", "MiniOrig");
            Patch(typeof(AgingState), "AgeTransitionWithoutCakeCallback", typeof(QssDeathHook), "DeathHook", "DeathOrig");
        }

        static bool QssIsDeath(object o)
        {
            Opportunity.OpportunitySharedData.EventInfo e = o as Opportunity.OpportunitySharedData.EventInfo;
            return e != null && (e.mEventId == EventTypeId.kSimDied || e.mEventId == EventTypeId.kMiniSimDied);
        }

        // A quest that waits for a death never holds one back.
        static bool QssAsksForDeath(OpportunityNames guid)
        {
            Opportunity o = OpportunityManager.GetStaticOpportunity(guid);
            if (o == null) return false;
            if (QssIsDeath(o.CompletionEvent)) return true;
            if (o.EventList != null) foreach (object e in o.EventList) if (QssIsDeath(e)) return true;
            return false;
        }

        static bool QssIs(GameObject o, ulong id)
        {
            Sim s = o as Sim;
            return s != null && s.SimDescription != null && s.SimDescription.SimDescriptionId == id;
        }

        // A quest in EA's list of current ones that has no running object here: on hold for another world (EA's panel still shows it), or not read in yet after a trip.
        static bool QssOnHold(SimDescription owner, OpportunityHistory.OpportunityExportInfo q)
        {
            if (owner.CreatedSim == null || owner.CreatedSim.OpportunityManager == null || owner.NeedsOpportunityImport) return true;
            Opportunity o = OpportunityManager.GetStaticOpportunity(q.Guid);
            if (o == null) return false;
            WorldName here = GameUtils.GetCurrentWorld(), there = o.TargetWorldRequired == WorldName.SunsetValley ? owner.HomeWorld : o.TargetWorldRequired;
            return (there != WorldName.Undefined && there != here) || q.WorldStartedIn != here;
        }

        static bool QssNeeds(SimDescription owner, ulong id)
        {
            OpportunityManager m = owner.CreatedSim == null ? null : owner.CreatedSim.OpportunityManager;
            if (m != null)
                foreach (Opportunity o in m.List)
                    if ((QssIs(o.SourceObject, id) || QssIs(o.TargetObject, id)) && !QssAsksForDeath(o.Guid)) return true;
            if (owner.OpportunityHistory == null) return false;
            foreach (OpportunityHistory.OpportunityExportInfo q in owner.OpportunityHistory.GetCurrentOpportunities())
            {
                if (q == null || (q.SourceSimDescriptionId != id && q.TargetSimDescriptionId != id)) continue;
                if (((m != null && m.HasOpportunity(q.Guid)) || QssOnHold(owner, q)) && !QssAsksForDeath(q.Guid)) return true;
            }
            return false;
        }

        // Does a running quest of the played household need this Sim? Never for a played Sim.
        static bool QssNeeded(ulong id)
        {
            Household h = Household.ActiveHousehold ?? GameStates.TravelHousehold;
            if (h == null || id == 0) return false;
            foreach (SimDescription d in h.AllSimDescriptions) if (d != null && d.SimDescriptionId == id) return false;
            foreach (SimDescription d in h.AllSimDescriptions) if (d != null && QssNeeds(d, id)) return true;
            return false;
        }

        static SimDescription QssOwner(AgingState s) { return (SimDescription)sAuDesc.GetValue(s); } // sAuDesc: AgeUpAbort.cs

        static bool QssHold(SimDescription d)
        {
            return d != null && d.Elder && !d.IsGhost && d.DeathStyle == SimDescription.DeathType.None && QssNeeded(d.SimDescriptionId);
        }

        // true = held. The first counter takes the off arm.
        static bool QssCount(int slot)
        {
            bool on = ShortcutOn("questsimsafe");
            PatchCounters()[on ? slot : kQss]++;
            return on;
        }

        static void QssError(Exception e)
        {
            if (PatchCounters()[kQss + 2]++ < 5) DiagLine("questsimsafe: error " + e.GetType().Name + ": " + e.Message);
        }

        // Instance methods, as EA's is: with a static hook on an instance method no call from another assembly finds EA's method any more
        // (the swap brings the hook's signature along), and the caller ends without a result.
        public class QssHook
        {
            public bool OldHook(AgingState state)
            {
                bool old = OldOrig(state);
                if (!old) return false;
                try { if (state != null && QssHold(QssOwner(state))) return !QssCount(kQss + 3); }
                catch (ResetException) { throw; }
                catch (Exception e) { QssError(e); }
                return old;
            }
            public bool OldOrig(AgingState state) { return false; } // receives EA's body
        }

        public class QssMiniHook
        {
            public bool MiniHook(MiniSimDescription msd)
            {
                bool old = MiniOrig(msd);
                if (!old) return false;
                try
                {
                    if (msd != null && msd.Age == CASAgeGenderFlags.Elder && msd.mDeathStyle == SimDescription.DeathType.None && QssNeeded(msd.SimDescriptionId)) return !QssCount(kQss + 4);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { QssError(e); }
                return old;
            }
            public bool MiniOrig(MiniSimDescription msd) { return false; } // receives EA's (or simler90's) body
        }

        // The death alarm EA set 12 to 24 hours ago: the quest may have begun since then.
        public class QssDeathHook
        {
            public void DeathHook()
            {
                bool held = false;
                try
                {
                    AgingManager am = AgingManager.Singleton;
                    SimDescription d = QssOwner((AgingState)(object)this);
                    if (am != null && am.Enabled && d != null && d.CreatedSim != null && QssHold(d) && QssCount(kQss + 1))
                    {
                        held = true;
                        am.CancelAgingAlarmsForSim(d.CreatedSim);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { QssError(e); }
                if (!held) DeathOrig();
            }
            public void DeathOrig() { } // receives EA's body
        }

        // run: are the hooks in. result: the counters.
        public static object QuestSimSafeCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string s = "questsimsafe result (switch " + (ShortcutOn("questsimsafe") ? "on" : "off") + "): would " + kQss + "=" + c[kQss] + ", fixed " + (kQss + 1) + "=" + c[kQss + 1] + ", errors " + (kQss + 2) + "=" + c[kQss + 2]
                    + ", daily checks answered no " + c[kQss + 3] + ", for Sims of other worlds " + c[kQss + 4];
                DiagLine(s);
                return s;
            }
            int n = EpSwapCount(typeof(QssHook)) + EpSwapCount(typeof(QssMiniHook)) + EpSwapCount(typeof(QssDeathHook));
            return "questsimsafe check: hooks " + n + " of 3; verdict: " + (n == 3 ? "OK" : "UNEXPECTED");
        }
    }
}
