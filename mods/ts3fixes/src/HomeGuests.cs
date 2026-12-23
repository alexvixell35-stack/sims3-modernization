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
            public readonly Dictionary<ulong, ShortTermContextTypes> Last = new Dictionary<ulong, ShortTermContextTypes>();
        }
        // Main thread only (events, alarms, the meta-autonomy gate). Not saved: after a load a visit counts from its own start without
        // the talks before the save. Cleared at every world load.
        static readonly Dictionary<VisitSituation, HguVisit> sHguVisits = new Dictionary<VisitSituation, HguVisit>();
        static void HguWorldLoaded(object sender, EventArgs e) { sHguVisits.Clear(); }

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
        // A talk counts when its mood (EA's short-term context) between guest and host becomes another one: ours, EA states no unit.
        static void HguCount(VisitSituation v, Event e)
        {
            Sim g = v.Guest, a = e.Actor as Sim, b = e.TargetObject as Sim, host = a == g ? b : a;
            if (e.Id != EventTypeId.kRelationshipChanged || g == null || host == null || host == g) return;
            Relationship r = Relationship.Get(g, host, false);
            if (r == null) return;
            ShortTermContextTypes now = r.CurrentSTC, was;
            HguVisit x;
            if (!sHguVisits.TryGetValue(v, out x)) sHguVisits[v] = x = new HguVisit();
            ulong id = host.SimDescription.SimDescriptionId;
            if (x.Last.TryGetValue(id, out was) && was == now) return;
            x.Last[id] = now;
            STCData d = STCData.Get(now);
            if (d != null) x.Change += d.VisitLengthChange;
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

        // Null when the guest may leave by himself now, else why not.
        public static string HguHeld(VisitSituation v)
        {
            Sim g = v.Guest;
            if (g == null || g.HasBeenDestroyed || g.SimDescription == null || g.LotCurrent != v.Lot || !g.IsGreetedOnLot(v.Lot)) return "not in";
            if (!g.IsHuman || g.IsSelectable || g.Service != null || g.SimDescription.HasActiveRole) return "no ordinary guest";
            if (v.Reason != VisitSituation.GuestLeaveReason.None) return "already leaving";
            if (v.AllowedToStayOver || g.SocialComponent.IsInvitedOver(v.Lot)) return "asked to stay";
            if (((HguBoolFn)Bind(typeof(HguBoolFn), v, sHguAlone))()) return "work, daycare";
            if (Household.RoommateManager != null && Household.RoommateManager.IsNPCRoommate(g.SimDescription)) return "roommate";
            foreach (Situation s in g.Autonomy.SituationComponent.Situations) if (s is HostedSituation) return "party";
            if (g.IsInGroupingSituation()) return "group or date";
            if (g.IsSleeping || g.BuffManager.HasElement(BuffNames.BabyIsComing)) return "asleep or birth";
            if (g.Conversation != null) return "talking";
            foreach (InteractionInstance i in g.InteractionQueue.InteractionList) if (i.GetPriority().Level > InteractionPriorityLevel.Autonomous) return "busy";
            return null;
        }

        // EA's own way home for a guest who has nothing left to do (Autonomy sends him with the same call), after his current action.
        // EA asks every half hour from its 3 h minimum on, so a held guest is asked again; at 3:00 EA's own step ends the visit.
        static void HguLeave(VisitSituation v)
        {
            float change = HguChange(v);
            if (change >= 0f || v.Guest == null) return;
            Sim host = sHguBest.GetValue(v) as Sim;
            LTRData d = LTRData.Get(host == null ? Sims3.UI.Controller.LongTermRelationshipTypes.Stranger : Relationship.GetLongTermRelationship(host, v.Guest));
            if (d == null || !HguUsedUp(HguHours(v), d.VisitLength, change) || HguHeld(v) != null) return;
            if (!ShortcutOn("visitlength")) { PatchCounters()[kHguLength]++; return; }
            if (Sim.MakeSimGoHome(v.Guest, false, new InteractionPriority(InteractionPriorityLevel.Autonomous))) PatchCounters()[kHguLength + 1]++;
            else PatchCounters()[kHguLength + 2]++;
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
