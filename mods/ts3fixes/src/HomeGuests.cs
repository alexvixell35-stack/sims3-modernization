using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Pools;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using AutonomyT = Sims3.Gameplay.Autonomy.Autonomy;

namespace Ts3Fixes
{
    // Guests behave like guests (docs/12391). All ON by default, no tuning value changes. [verified, decompiled].
    //   poolpartyswim [119311-119313] a guest of a pool party may get into the party's pool (free will and no scolding)
    //   visitequal    [119314-119316] free will allows a friend what EA does not scold him for (order value equal to his limit)
    //   visitlength   [119317-119319] EA's unread VisitLength / VisitLengthChange: bad talks end a visit earlier, good ones lengthen it
    // Counters: would (switch off) / fixed / errors.
    // Scoring: Autonomy.ComputeCheckScore gets a list without the checks that do not count; the sum is EA's. The background scorer
    // (AutShadow) runs the same swapped body (it accepts our own swaps), so its answer is the same. Reads only, no static state there.
    public static partial class Fixes
    {
        const int kHguPool = 119311, kHguEqual = 119314, kHguLength = 119317;
        // EA's "friend" limit (VisitorPriveleges). The only other order values that meet a limit are 1 (hacking, still barred by
        // SelfRegarding 1.5) and 3 (booby traps, potty chair, for best friends): those stay as they are.
        internal const float kHguFriend = 2f;
        const BindingFlags kHguAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sHguInvited = typeof(VisitSituation).GetField("WhenInvitedIn", kHguAll), sHguCreated = typeof(VisitSituation).GetField("WhenCreated", kHguAll),
            sHguBest = typeof(VisitSituation).GetField("mMostFriendlyHost", kHguAll), sHguMin = typeof(VisitSituation).GetField("kMinVisitingTime", kHguAll | BindingFlags.Static), sHguActor = typeof(SituationComponent).GetField("mActor", kHguAll);
        static readonly MethodInfo sHguAlone = typeof(VisitSituation).GetMethod("GuestIsAllowedToStayAlone", kHguAll, null, Type.EmptyTypes, null);
        delegate bool HguBoolFn();

        sealed class HguVisit
        {
            public float Change;
            public InteractionInstance Home;  // our order home while it waits or runs
        }
        // Main thread only (events, alarms, the meta-autonomy gate). Not saved: after a load a visit counts from its own start without
        // the talks before the save. Cleared at every world load.
        static readonly Dictionary<VisitSituation, HguVisit> sHguVisits = new Dictionary<VisitSituation, HguVisit>();
        static bool sHguWatching;
        const float kHguWatchMinutes = 1f;  // ours: how often a waiting order home is looked at
        static void HguWorldLoaded(object sender, EventArgs e) { sHguVisits.Clear(); sHguWatching = false; }

        static void ApplyHomeGuests()
        {
            Patch(typeof(AutonomyT), "ComputeCheckScore", typeof(HguScoreHook), "ScoreHook", "ScoreOrig");
            if (sHguActor == null) AppliedLog().Add("poolpartyswim: SituationComponent.mActor was not found, scolding not patched");
            else Patch(typeof(SituationComponent), "ProcessChecks", typeof(HguScoldHook), "ScoldHook", "ScoldOrig");
            if (sHguInvited == null || sHguCreated == null || sHguBest == null || sHguMin == null || sHguAlone == null) { AppliedLog().Add("visitlength: a VisitSituation member was not found, not patched"); return; }
            Patch(typeof(VisitSituation), "RelationshipChanged", typeof(HguTalkHook), "TalkHook", "TalkOrig");
            Patch(typeof(VisitSituation), "CheckIfItsTimeToLeave", typeof(HguLeaveHook), "LeaveHook", "LeaveOrig");
            Patch(typeof(VisitSituation), "get_HasBeenInsideForLessThanMinVisitingTime", typeof(HguStayHook), "StayHook", "StayOrig");
            World.OnWorldLoadFinishedEventHandler -= HguWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += HguWorldLoaded;
        }

        static bool HguHas(List<CheckWhat> l, CheckType t)
        {
            foreach (CheckWhat c in l) if (c.mType == t) return true;
            return false;
        }

        // The order leads into the pool of the pool party this Sim is a guest of. Not skinny dipping (EA also marks it SelfRegarding).
        public static bool HguPoolOrder(List<CheckWhat> checks, Sim actor, IGameObject target)
        {
            if (!(target is Pool || target is PoolLadder) || !HguHas(checks, CheckType.InappropriateForVisitor) || HguHas(checks, CheckType.SelfRegarding)) return false;
            HostedSituation h = HostedSituation.GetHostedSituationIAmGuestAtCurrently(actor);
            return (h is PoolParty || h is NpcPoolParty) && target.LotCurrent == h.Lot;
        }

        // The guest's limit in his visit, or -1000 when he is no guest under EA's checks.
        static float HguLimit(Sim actor)
        {
            foreach (Situation s in actor.Autonomy.SituationComponent.Situations)
            {
                VisitSituation v = s as VisitSituation;
                if (v == null || v.Guest != actor) continue;
                System.Collections.Hashtable h = v.Checks[actor] as System.Collections.Hashtable;
                System.Collections.ArrayList l = h == null ? null : h[CheckType.InappropriateForVisitor] as System.Collections.ArrayList;
                if (l != null && l.Count > 0) return ((Check)l[0]).mThreshold;
            }
            return -1000f;
        }

        // Pure: this check does not count for free will.
        internal static bool HguEqual(CheckType t, float value, float limit)
        {
            return (t == CheckType.InappropriateForVisitor || t == CheckType.SelfRegarding) && value == kHguFriend && limit == kHguFriend;
        }

        public static List<CheckWhat> HguChecks(List<CheckWhat> checks, Sim actor, IGameObject target)
        {
            int[] c = PatchCounters();
            int at = kHguPool;
            try
            {
                if (checks == null || actor == null) return checks;
                bool visit = false, two = false;
                foreach (CheckWhat w in checks)
                    if (w.mType == CheckType.InappropriateForVisitor || w.mType == CheckType.SelfRegarding) { visit = true; two |= w.mThreshold == kHguFriend; }
                if (!visit) return checks;
                bool pool = HguPoolOrder(checks, actor, target);
                if (!pool) at = kHguEqual;
                if (!pool && !(two && HguLimit(actor) == kHguFriend)) return checks;
                if (!ShortcutOn(pool ? "poolpartyswim" : "visitequal")) { c[at]++; return checks; }
                List<CheckWhat> left = new List<CheckWhat>(checks.Count);
                foreach (CheckWhat w in checks)
                    if (pool ? w.mType != CheckType.InappropriateForVisitor : !HguEqual(w.mType, w.mThreshold, kHguFriend)) left.Add(w);
                c[at + 1]++;
                return left;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[at + 2]++; return checks; }
        }

        // ---- visitlength ----
        // A talk counts when the mood it leaves between guest and host (EA's short-term context) is another one: ours, EA states no unit.
        // EA sends this event only then, and its listener hears it once a change (the guest is the actor).
        static void HguCount(VisitSituation v, Event e)
        {
            Sim g = v.Guest, host = e.TargetObject as Sim;
            if (e.Id != EventTypeId.kRelationshipChanged || g == null || e.Actor != g || host == null || host == g) return;
            Relationship r = Relationship.Get(g, host, false);
            STCData d = r == null ? null : STCData.Get(r.CurrentSTC);
            if (d == null || d.VisitLengthChange == 0f) return;
            HguVisit x;
            if (!sHguVisits.TryGetValue(v, out x))
            {
                HguDropEnded();
                sHguVisits[v] = x = new HguVisit();
            }
            x.Change += d.VisitLengthChange;
        }

        static void HguDropEnded()
        {
            List<VisitSituation> gone = new List<VisitSituation>();
            foreach (VisitSituation v in sHguVisits.Keys)
                if (v.Guest == null || v.Guest.HasBeenDestroyed || VisitSituation.FindVisitSituationInvolvingGuest(v.Guest) != v) gone.Add(v);
            foreach (VisitSituation v in gone) sHguVisits.Remove(v);
        }

        public static float HguChange(VisitSituation v)
        {
            HguVisit x;
            return v != null && sHguVisits.TryGetValue(v, out x) ? x.Change : 0f;
        }

        // Hours since the guest was asked in (or came, when EA wrote no stamp).
        static float HguHours(VisitSituation v)
        {
            DateAndTime t = (DateAndTime)sHguInvited.GetValue(v);
            if (t.Ticks == 0) t = (DateAndTime)sHguCreated.GetValue(v);
            return SimClock.ElapsedTime(TimeUnit.Hours, t);
        }

        // Pure: bad talks used up the visit. A visit without a balance below zero ends as before.
        internal static bool HguUsedUp(float hours, float length, float change) { return change < 0f && hours >= length + change; }

        static bool HguIsHome(InteractionInstance i) { return i is GoHome || i is Sim.GoToVirtualHome; }

        // Null when the guest may leave by himself now, else why not.
        public static string HguHeld(VisitSituation v)
        {
            Sim g = v.Guest;
            if (g == null || g.HasBeenDestroyed || g.SimDescription == null || g.LotCurrent != v.Lot || !g.IsGreetedOnLot(v.Lot)) return "not in";
            if (!g.IsHuman || g.IsSelectable || g.SimDescription.ToddlerOrBelow || g.Service != null || g.SimDescription.HasActiveRole) return "no ordinary guest";
            if (v.Reason != VisitSituation.GuestLeaveReason.None) return "already leaving";
            foreach (InteractionInstance i in g.InteractionQueue.InteractionList) if (HguIsHome(i)) return "already leaving";
            if (((HguBoolFn)Bind(typeof(HguBoolFn), v, sHguAlone))()) return "work, daycare";
            if (Household.RoommateManager != null && Household.RoommateManager.IsNPCRoommate(g.SimDescription)) return "roommate";
            if (g.Household != null) foreach (Sim s in g.Household.Sims) if (s != g && s.LotCurrent == v.Lot && s.SimDescription.ToddlerOrBelow) return "has a small child with him";
            return HguStays(v);
        }

        // What keeps a guest here, also when our order home already waits: he was asked to stay, somebody has to do with him, he sleeps.
        static string HguStays(VisitSituation v)
        {
            Sim g = v.Guest;
            if (v.AllowedToStayOver || g.SocialComponent.IsInvitedOver(v.Lot)) return "asked to stay";
            foreach (Situation s in g.Autonomy.SituationComponent.Situations) if (s is HostedSituation) return "party";
            if (g.IsInGroupingSituation()) return "group or date";
            if (g.IsSleeping || g.BuffManager.HasElement(BuffNames.BabyIsComing)) return "asleep or birth";
            if (g.Conversation != null) return "talking";
            if (g.Posture is IRelaxingPosture) return "lying down";  // WooHoo and cuddles in a bed go order by order
            foreach (InteractionInstance i in g.InteractionQueue.InteractionList)
            {
                if (HguIsHome(i)) continue;
                if (i.GetPriority().Level > InteractionPriorityLevel.Autonomous) return "busy";
                if (i.Target is Sim && i.Target != g || i.LinkedInteractionInstance != null) return "with somebody";
            }
            // the player's Sim is on his way to him
            if (Household.ActiveHousehold != null)
                foreach (Sim s in Household.ActiveHousehold.Sims)
                    if (s != g && s.LotCurrent == v.Lot && s.InteractionQueue != null)
                        foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i.Target == g) return "somebody comes to him";
            return null;
        }

        // EA's own way home for a guest who has nothing left to do (Autonomy sends him with the same call; GoHome shows EA's farewell when
        // it starts, at any priority), after his current action. EA asks every half hour from its 3 h minimum on, so a held guest is asked
        // again; at 3:00 EA's own step ends the visit.
        static void HguLeave(VisitSituation v)
        {
            HguVisit x;
            if (v.Guest == null || !sHguVisits.TryGetValue(v, out x) || x.Change >= 0f) return;
            Sim host = sHguBest.GetValue(v) as Sim;
            LTRData d = LTRData.Get(host == null ? Sims3.UI.Controller.LongTermRelationshipTypes.Stranger : Relationship.GetLongTermRelationship(host, v.Guest));
            if (d == null || !HguUsedUp(HguHours(v), d.VisitLength, x.Change) || HguHeld(v) != null) return;
            if (!ShortcutOn("visitlength")) { PatchCounters()[kHguLength]++; return; }
            Sim.MakeSimGoHome(v.Guest, false, new InteractionPriority(InteractionPriorityLevel.Autonomous));
            x.Home = null;
            foreach (InteractionInstance i in v.Guest.InteractionQueue.InteractionList) if (HguIsHome(i)) x.Home = i;
            if (x.Home == null) return;  // EA's own test refused the order: asked again in half an hour
            PatchCounters()[kHguLength + 1]++;
            HguWatchLater();
        }

        static void HguWatchLater()
        {
            if (sHguWatching || AlarmManager.Global == null) return;
            sHguWatching = true;
            AlarmManager.Global.AddAlarm(kHguWatchMinutes, TimeUnit.Minutes, HguWatchAlarm, "Ts3Fixes.HomeGuests", AlarmType.NeverPersisted, null);
        }

        static void HguWatchAlarm()
        {
            sHguWatching = false;
            try { if (HguWatch()) HguWatchLater(); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kHguLength + 2]++; }
        }

        // Takes our order home back when the guest was asked to stay, somebody talks to him or the balance is no longer below zero.
        // True while an order is still to be looked at (it ends when he is off the lot or the order is gone).
        public static bool HguWatch()
        {
            bool more = false;
            foreach (KeyValuePair<VisitSituation, HguVisit> p in sHguVisits)
            {
                InteractionInstance o = p.Value.Home;
                if (o == null) continue;
                VisitSituation v = p.Key;
                Sim g = v.Guest;
                if (g == null || g.HasBeenDestroyed || g.InteractionQueue == null || g.LotCurrent != v.Lot || !g.InteractionQueue.HasInteraction(o)) { p.Value.Home = null; continue; }
                if (v.Reason != VisitSituation.GuestLeaveReason.None || p.Value.Change < 0f && HguStays(v) == null) { more = true; continue; }
                p.Value.Home = null;
                g.InteractionQueue.RemoveInteractionByRef(o);
                v.mbSimAnnouncedLeaving = false;  // so that EA's farewell comes when he really goes
            }
            return more;
        }

        public class HguScoreHook
        {
            public float ScoreHook(List<CheckWhat> interactionChecks, ScoreDebugInfo tradeoffScore, Tradeoff tradeoff, Sim actor, IGameObject target)
            {
                return ScoreOrig(HguChecks(interactionChecks, actor, target), tradeoffScore, tradeoff, actor, target);
            }
            public float ScoreOrig(List<CheckWhat> interactionChecks, ScoreDebugInfo tradeoffScore, Tradeoff tradeoff, Sim actor, IGameObject target) { return 0f; } // receives Autonomy.ComputeCheckScore's body
        }

        public class HguScoldHook
        {
            public void ScoldHook(InteractionObjectPair interaction, Check.CallbackWhen callback)
            {
                try
                {
                    // the pool order carries no other check that anybody listens to
                    if (interaction != null && interaction.Checks != null && HguPoolOrder(interaction.Checks, sHguActor.GetValue(this) as Sim, interaction.Target) && ShortcutOn("poolpartyswim")) return;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHguPool + 2]++; }
                ScoldOrig(interaction, callback);
            }
            public void ScoldOrig(InteractionObjectPair interaction, Check.CallbackWhen callback) { } // receives SituationComponent.ProcessChecks' body
        }

        public class HguTalkHook
        {
            public ListenerAction TalkHook(Event e)
            {
                try { HguCount((VisitSituation)(object)this, e); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHguLength + 2]++; }
                return TalkOrig(e);
            }
            public ListenerAction TalkOrig(Event e) { return ListenerAction.Keep; } // receives VisitSituation.RelationshipChanged's body
        }

        public class HguLeaveHook
        {
            public void LeaveHook()
            {
                LeaveOrig();
                try { HguLeave((VisitSituation)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHguLength + 2]++; }
            }
            public void LeaveOrig() { } // receives VisitSituation.CheckIfItsTimeToLeave's body
        }

        public class HguStayHook
        {
            // A good balance lengthens EA's minimum stay (3 h shipped) by the same hours. EA's distress and 3:00 steps do not ask this.
            public bool StayHook()
            {
                bool min = StayOrig();
                if (min) return true;
                try
                {
                    VisitSituation v = (VisitSituation)(object)this;
                    float change = HguChange(v);
                    if (change <= 0f || ((DateAndTime)sHguInvited.GetValue(v)).Ticks == 0 || HguHours(v) >= (float)sHguMin.GetValue(null) + change) return false;
                    if (!ShortcutOn("visitlength")) { PatchCounters()[kHguLength]++; return false; }
                    PatchCounters()[kHguLength + 1]++;
                    return true;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHguLength + 2]++; return false; }
            }
            public bool StayOrig() { return false; } // receives VisitSituation.get_HasBeenInsideForLessThanMinVisitingTime's body
        }
    }
}
