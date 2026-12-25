using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.Controller;
using AutonomyT = Sims3.Gameplay.Autonomy.Autonomy;

namespace Ts3Fixes
{
    // streettalk, talkjoin (both beyond EA, tunings kStreetTalk, kTalkJoin, ON by default); docs/12415.
    //
    // streettalk [verified, decompiled Autonomy.ScoreInteractionsForLocalAutonomy]: for a Sim on the world lot (street, open beach) EA
    // takes the closest lot and scores only the Sims on that lot; the friend beside him on the pavement is never a candidate. Now
    // up to kSttMost friends within EA's Sim.MaxDistanceForSocials are scored too, with EA's own "socialize with" and EA's tests.
    // Nothing is ordered: EA's draw chooses. Hook: ScoreInteractionsForSituations, the step of the same method that has no lot test.
    //
    // talkjoin [verified, decompiled SocialComponent.DesireToSocializeWith]: the wish to talk to a Sim who is already in a talk is
    // halved, for friends too. Now a friend's wish is not halved, so a third Sim may step in through EA's own join. EA has no
    // number for the size of a talk (EA's placement decides whether there is room); from kSttGroup members on the half stays.
    //
    // Neither brings a Sim into a romantic or private talk or into one where somebody has an order that is not his own idea.
    //
    // Counters: [120011] streettalk would (switch off), [120012] friends scored, [120013] left alone (private talk or an order),
    // [120014] errors; [120021] talkjoin would, [120022] not halved, [120023] left alone, [120024] errors.
    public static partial class Fixes
    {
        const int kSttWould = 120011, kSttScored = 120012, kSttLeft = 120013, kSttErrors = 120014;
        const int kSttJoinWould = 120021, kSttJoined = 120022, kSttJoinLeft = 120023, kSttJoinErrors = 120024;
        const int kSttMost = 3;   // ours: friends scored per decision
        const int kSttGroup = 4;  // ours: a talk with this many members is not made more attractive
        static int sSttSwaps;
        delegate void SttScore(InteractionObjectPair iop);

        static void ApplyStreetTalk()
        {
            if (Patch(typeof(AutonomyT), "ScoreInteractionsForSituations", Type.EmptyTypes, typeof(SttStreetHook), "StreetHook", "StreetOrig")) sSttSwaps++;
            if (Patch(typeof(SocialComponent), "DesireToSocializeWith", new Type[] { typeof(Sim), typeof(Relationship) }, typeof(SttJoinHook), "JoinHook", "JoinOrig")) sSttSwaps++;
        }

        static void SttFail(string name, int at, Exception e)
        {
            if (PatchCounters()[at]++ < 5) DiagLine(name + ": error " + e.GetType().Name + ": " + e.Message);
        }

        // Friends and closer; not old friends who drifted apart, exes or enemies.
        internal static bool SttClose(Relationship r)
        {
            if (r == null || r.LTR == null) return false;
            switch (r.LTR.CurrentLTR)
            {
                case LongTermRelationshipTypes.Friend:
                case LongTermRelationshipTypes.GoodFriend:
                case LongTermRelationshipTypes.BestFriend:
                case LongTermRelationshipTypes.BestFriendsForever:
                case LongTermRelationshipTypes.RomanticInterest:
                case LongTermRelationshipTypes.Partner:
                case LongTermRelationshipTypes.Fiancee:
                case LongTermRelationshipTypes.Spouse:
                    return true;
            }
            return false;
        }

        internal static bool SttTender(ShortTermContextTypes t)
        {
            return t == ShortTermContextTypes.Flirty || t == ShortTermContextTypes.Seductive || t == ShortTermContextTypes.Hot;
        }

        static bool SttWorks(Sim s) { return s.Service != null || s.SimDescription.HasActiveRole; }

        // Something in the queue above free will: the player's order, a job, a trip. The passive half of a social counts by its level,
        // so the partner in a talk the player ordered is found too.
        static bool SttOrdered(Sim s)
        {
            bool played = IsPlayerSim(s);
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                if (i != null && (i.GetPriority().Level > InteractionPriorityLevel.Autonomous || (played && !i.Autonomous && !(i is SocialInteractionB)))) return true;
            return false;
        }

        static bool SttRomantic(InteractionInstance i)
        {
            SocialInteractionA a = i as SocialInteractionA;
            SocialInteractionB b = a == null ? i as SocialInteractionB : null;
            ActionData d = a != null ? a.ActionData : b != null ? b.ActionData : null;
            return d != null && d.IsRomantic;
        }

        // A talk no third Sim steps into: a date, a private situation, flirting, or a member with an order.
        internal static bool SttPrivate(Conversation t)
        {
            foreach (Sim s in t.Members)
            {
                if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null || SttOrdered(s) || SttRomantic(s.CurrentInteraction)) return true;
                GroupingSituation g = s.GetSituationOfType<GroupingSituation>();
                if ((g != null && g.RomanticGrouping) || s.GetSituationOfType<PrivacySituation>() != null) return true;
                foreach (Sim o in t.Members)
                {
                    if (o == s) break;  // each pair once
                    Relationship r = Relationship.Get(s, o, false);
                    if (r != null && SttTender(r.CurrentSTC)) return true;
                }
            }
            return false;
        }

        // ---- streettalk ----
        // On foot or on a seat; not in a car, in the water or on a boat.
        static bool SttOnFoot(Sim s)
        {
            return s.Posture != null && (s.Posture.Satisfies(CommodityKind.Standing, null) || s.Posture.Satisfies(CommodityKind.Sitting, null))
                && !s.SimRoutingComponent.IsInCarSequence();
        }

        static bool SttMayBeAsked(Sim s)
        {
            InteractionInstance head = s.InteractionQueue.GetHeadInteraction();
            return !SttOrdered(s) && !(head != null && head.Target is RabbitHole) && (s.Conversation == null || !SttPrivate(s.Conversation));
        }

        // The nearest friends on the world lot, nearest first. One pass over the live Sims; a position is read only for those on the world lot, a relationship only for those in reach.
        internal static int SttFind(Sim me, Sim[] near)
        {
            int n = 0;
            float reach = Sim.MaxDistanceForSocials;
            float d0 = reach * reach, d1 = d0, d2 = d0;
            Vector3 at = me.Position;
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || s == me || s.HasBeenDestroyed || s.LotCurrent == null || !s.LotCurrent.IsWorldLot || !s.IsHuman) continue;
                float d = (s.Position - at).LengthSqr();
                if (d >= d2 || s.InteractionQueue == null || s.SimDescription.ToddlerOrBelow || !SttClose(Relationship.Get(me, s, false)) || SttWorks(s) || !SttOnFoot(s)) continue;
                if (!SttMayBeAsked(s)) { PatchCounters()[kSttLeft]++; continue; }
                if (d < d0) { near[2] = near[1]; near[1] = near[0]; near[0] = s; d2 = d1; d1 = d0; d0 = d; }
                else if (d < d1) { near[2] = near[1]; near[1] = s; d2 = d1; d1 = d; }
                else { near[2] = s; d2 = d; }
                if (n < kSttMost) n++;
            }
            return n;
        }

        static void SttStreet(AutonomyT a)
        {
            Sim me = a.Actor;
            if (me == null || me.LotCurrent == null || !me.LotCurrent.IsWorldLot || me.Conversation != null || !me.IsHuman || me.SimDescription.ToddlerOrBelow || OnWorker()) return;
            if (SttWorks(me) || !SttOnFoot(me) || SttOrdered(me)) return;
            Sim[] near = new Sim[kSttMost];
            int n = SttFind(me, near);
            if (n == 0) return;
            if (!ShortcutOn("streettalk")) { PatchCounters()[kSttWould] += n; return; }
            for (int i = 0; i < n; i++)
            {
                a.CalculateScoreAndAddToCandidates(new InteractionObjectPair(Sim.SocializeWith.Singleton, near[i]));
                PatchCounters()[kSttScored]++;
            }
        }

        public class SttStreetHook
        {
            public void StreetHook()
            {
                StreetOrig();
                try { SttStreet((AutonomyT)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception e) { SttFail("streettalk", kSttErrors, e); }
            }
            public void StreetOrig() { } // receives Autonomy.ScoreInteractionsForSituations' original header
        }

        // ---- talkjoin ----
        // The wish to talk to 'other' after EA's method; r names both Sims.
        static float SttWish(Sim other, Relationship r, float ea)
        {
            Conversation t = other == null ? null : other.Conversation;
            if (t == null || !(ea > 0f) || t.NumMembers < 2 || t.NumMembers >= kSttGroup || !SttClose(r)) return ea;
            SimDescription o = other.SimDescription;
            Sim me = (o == r.SimDescriptionA ? r.SimDescriptionB : r.SimDescriptionA).CreatedSim;
            if (me == null || me == other || me.Conversation != null || !me.IsHuman || !other.IsHuman || SttWorks(me) || SttWorks(other)) return ea;
            if (me.TraitManager.HasElement(TraitNames.SocialButterfly)) return ea;  // EA does not halve theirs
            if (SttOrdered(me) || SttPrivate(t)) { PatchCounters()[kSttJoinLeft]++; return ea; }
            if (!ShortcutOn("talkjoin")) { PatchCounters()[kSttJoinWould]++; return ea; }
            PatchCounters()[kSttJoined]++;
            return ea * 2f;  // undoes EA's half
        }

        public class SttJoinHook
        {
            public float JoinHook(Sim other, Relationship r)
            {
                float ea = JoinOrig(other, r);
                try { return SttWish(other, r, ea); }
                catch (ResetException) { throw; }
                catch (Exception e) { SttFail("talkjoin", kSttJoinErrors, e); return ea; }
            }
            public float JoinOrig(Sim other, Relationship r) { return 0f; } // receives SocialComponent.DesireToSocializeWith's original header
        }

        // ---- harness checks, read-only ----
        static object SttReport(string name, string what, string counters)
        {
            string head = name + " " + (what == "result" ? "result" : "check") + " (switch " + (ShortcutOn(name) ? "on" : "off") + "): ";
            if (what == "result") { DiagLine(head + counters); return head + counters; }
            if (what != "run") return name + " <run|result>";
            bool ok = sSttSwaps == 2 && SttTender(ShortTermContextTypes.Hot) && !SttTender(ShortTermContextTypes.Friendly) && !SttClose(null);
            return head + "rules and hooks " + ok + "; verdict: " + (ok ? "OK" : "UNEXPECTED") + "; " + counters;
        }

        public static object StreetTalkCheck(string what)
        {
            int[] c = PatchCounters();
            return SttReport("streettalk", what, "would 120011=" + c[kSttWould] + ", fixed 120012=" + c[kSttScored] + ", left alone 120013=" + c[kSttLeft] + ", errors 120014=" + c[kSttErrors]);
        }

        public static object TalkJoinCheck(string what)
        {
            int[] c = PatchCounters();
            return SttReport("talkjoin", what, "would 120021=" + c[kSttJoinWould] + ", fixed 120022=" + c[kSttJoined] + ", left alone 120023=" + c[kSttJoinLeft] + ", errors 120024=" + c[kSttJoinErrors]);
        }
    }
}
