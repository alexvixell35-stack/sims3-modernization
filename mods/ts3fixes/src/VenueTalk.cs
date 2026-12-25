using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Socializing;
using Sims3.UI.Controller;
using AutonomyT = Sims3.Gameplay.Autonomy.Autonomy;

namespace Ts3Fixes
{
    // venuetalk (EA data that EA's score never reads), mingle (beyond EA, two numbers of ours): tunings kVenueTalk, kMingle, both ON
    // by default, kVenueTalkHh OFF; docs/12465.
    //
    // venuetalk [verified, decompiled Sim.SocializeWith.Definition.CalculateScore and shipped data]: the row of "Socialize With" gives
    // points for being in a cocktail lounge, at a picnic, party, bachelor party, teen party or funeral. An object's row is scored by
    // Tradeoff.GetScore, but "Socialize With" brings its own score (IOverridesCalculateScore), which counts Social only. Now the other
    // points are added after EA's method, with EA's own scorer and EA's own discount for the way. Hook: that method. It has no
    // [ScoringFunction] mark, so the hook needs none.
    //
    // mingle [verified, decompiled SocialComponent.SocializeWithMultiplier]: own household 1, acquaintance .2, stranger .05. Now at
    // least kMingleAcquaintance and kMingleStranger between grown Sims on one community lot. Called from SreDislikes (SocialRel.cs),
    // in the one hook on this method. A Sim who is in a talk is never scored for a new one (EA's test), and we check it again.
    //
    // A weight of 0 is one of EA's refusals (Loner, Shy, Dislikes Children) and stays in both. Friends and closer are friendstalk's
    // (docs/12404), the half for a Sim in a talk is talkjoin's (docs/12415).
    // Cost per scored Sim: a number test first; venuetalk then one look-up per row, the scorer only for a wish the Sim really has.
    // No allocation, no search.
    //
    // Counters: [120141] venuetalk would (switch off), [120142] points added, [120143] left alone (a played Sim), [120144] errors;
    // [120151] mingle would, [120152] weights raised, [120153] left alone (a played Sim), [120154] errors.
    public static partial class Fixes
    {
        const int kVntWould = 120141, kVntAdded = 120142, kVntPlayed = 120143, kVntErrors = 120144;
        const int kVntMingleWould = 120151, kVntMingled = 120152, kVntMinglePlayed = 120153, kVntMingleErrors = 120154;
        static int sVntSwaps;
        static Sim sVntOther;       // the Sim whose weight was asked last, and that weight; only within one CalculateScore
        static float sVntWeight;

        static void ApplyVenueTalk()
        {
            if (Patch(typeof(Sim.SocializeWith.Definition), "CalculateScore", new Type[] { typeof(InteractionObjectPair), typeof(AutonomyT) }, typeof(VntScoreHook), "ScoreHook", "ScoreOrig")) sVntSwaps++;
        }

        static void VntFail(string name, int at, Exception e)
        {
            if (PatchCounters()[at]++ < 5) DiagLine(name + ": error " + e.GetType().Name + ": " + e.Message);
        }

        static bool VntWorks(Sim s) { return s.Service != null || s.SimDescription.HasActiveRole; }

        static bool VntOrdered(Sim s)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i != null && !i.Autonomous) return true;
            return false;
        }

        // ---- venuetalk ----
        // EA's points of the row for wishes this Sim has now, without Social, which EA's method has counted.
        static float VntPoints(Sim me, Sim other, Tradeoff row)
        {
            InteractionScorer scorer = me.Autonomy.InteractionScorer;
            List<CommodityChange> outputs = row.mOutputs;
            float sum = 0f;
            for (int i = 0; i < outputs.Count; i++)
            {
                CommodityChange c = outputs[i];
                if (c.Commodity == CommodityKind.Social || scorer.GetDesire(c.Commodity) == null || CommodityTest.IsTrait(c.Commodity)) continue;
                sum += scorer.ScoreCommodityChange(c);
            }
            if (!(sum > 0f) || row.TimeEstimate == 0f || !row.AddRouteToTime) return sum;
            return sum * row.TimeEstimate / (row.TimeEstimate + scorer.TimeToRoute(me, other));  // as EA's Tradeoff.TimeMultiplier
        }

        static float VntScore(InteractionObjectPair iop, AutonomyT a, float ea)
        {
            Sim me = a.Actor, other = iop.Target as Sim;
            if (me == null || other == null || other != sVntOther || !(sVntWeight > 0f) || OnWorker()) return ea;
            Tradeoff row = iop.Tradeoff;
            if (row == null || row.mOutputs == null) return ea;
            float more = VntPoints(me, other, row);
            if (!(more > 0f)) return ea;
            // EA's own factors on the whole wish: a Social Butterfly's, else the half for a Sim who is in a talk, and the blocked target's.
            if (me.TraitManager.HasElement(TraitNames.SocialButterfly)) more *= SocialComponent.kSocialButterflyGroupAndLowLTRConversationMultiplyer;
            else if (other.Conversation != null) more *= 0.5f;
            more *= other.GetBlockingScore();
            int[] c = PatchCounters();
            if (IsPlayerSim(me) && !ShortcutOn("venuetalkhh")) { c[kVntPlayed]++; return ea; }
            if (!ShortcutOn("venuetalk")) { c[kVntWould]++; return ea; }
            c[kVntAdded]++;
            return ea + more;
        }

        public class VntScoreHook
        {
            public float ScoreHook(InteractionObjectPair iop, AutonomyT autonomy)
            {
                sVntOther = null;
                float ea = ScoreOrig(iop, autonomy);
                if (!(ea > 0f)) { sVntOther = null; return ea; }
                try { return VntScore(iop, autonomy, ea); }
                catch (Exception e) { VntFail("venuetalk", kVntErrors, e); return ea; }
                finally { sVntOther = null; }
            }
            public float ScoreOrig(InteractionObjectPair iop, AutonomyT autonomy) { return 0f; } // receives Sim.SocializeWith.Definition.CalculateScore's original header
        }

        // ---- mingle ----
        // 0 is a refusal of EA and stays; a weight already above the floor stays too.
        internal static float VntFloor(float ea, LongTermRelationshipTypes t, float acquaintance, float stranger)
        {
            float floor = t == LongTermRelationshipTypes.Stranger ? stranger : t == LongTermRelationshipTypes.Acquaintance ? acquaintance : 0f;
            return ea > 0f && ea < floor ? floor : ea;
        }

        static bool VntRefuses(Sim s) { return s.TraitManager.HasElement(TraitNames.Shy) || s.TraitManager.HasElement(TraitNames.Loner); }

        static bool VntGrown(Sim s) { return s.IsHuman && s.SimDescription != null && s.SimDescription.TeenOrAbove && !VntWorks(s); }

        // The weight of 'other' after EA's method; noted for venuetalk.
        static float VntWeight(SocialComponent sc, Sim other, Relationship r, float ea)
        {
            float w = ea;
            try { w = VntMingle(sc, other, r, ea); } catch (Exception e) { VntFail("mingle", kVntMingleErrors, e); }
            sVntOther = other;
            sVntWeight = w;  // SreDislikes notes its own zero after this
            return w;
        }

        static float VntMingle(SocialComponent sc, Sim other, Relationship r, float ea)
        {
            if (!(ea > 0f) || ea >= 1f || other == null || (r != null && r.LTR == null)) return ea;
            float want = VntFloor(ea, r == null ? LongTermRelationshipTypes.Stranger : r.LTR.CurrentLTR, Instantiator.kMingleAcquaintance, Instantiator.kMingleStranger);
            if (want == ea) return ea;
            Lot lot = other.LotCurrent;
            if (lot == null || lot.IsWorldLot || !lot.IsCommunityLot) return ea;
            Sim me = sSreScSim.GetValue(sc) as Sim;
            if (me == null || me.LotCurrent != lot || me.Conversation != null || me.Household == other.Household || !VntGrown(me) || !VntGrown(other) || VntRefuses(me) || VntRefuses(other)) return ea;
            if (me.BuffManager != null && me.BuffManager.HasElement(BuffNames.InnerBeauty)) return ea;  // sets its own weight
            int[] c = PatchCounters();
            if (IsPlayerSim(me) || (IsPlayerSim(other) && VntOrdered(other))) { c[kVntMinglePlayed]++; return ea; }
            if (!ShortcutOn("mingle")) { c[kVntMingleWould]++; return ea; }
            c[kVntMingled]++;
            return want;
        }

        // ---- harness checks, read-only ----
        static object VntReport(string name, string what, bool ok, string counters)
        {
            string head = name + " " + (what == "result" ? "result" : "check") + " (switch " + (ShortcutOn(name) ? "on" : "off") + "): ";
            if (what == "result") { DiagLine(head + counters); return head + counters; }
            if (what != "run") return name + " <run|result>";
            return head + "rules and hook " + ok + "; verdict: " + (ok ? "OK" : "UNEXPECTED") + "; " + counters;
        }

        public static object VenueTalkCheck(string what)
        {
            int[] c = PatchCounters();
            return VntReport("venuetalk", what, sVntSwaps == 1 && EpSwapCount(typeof(SreMultHook)) == 1, "would 120141=" + c[kVntWould] + ", fixed 120142=" + c[kVntAdded] + ", played 120143=" + c[kVntPlayed] + ", errors 120144=" + c[kVntErrors]);
        }

        public static object MingleCheck(string what)
        {
            int[] c = PatchCounters();
            bool ok = EpSwapCount(typeof(SreMultHook)) == 1 && VntFloor(0.05f, LongTermRelationshipTypes.Stranger, 0.5f, 0.25f) == 0.25f && VntFloor(0.2f, LongTermRelationshipTypes.Acquaintance, 0.5f, 0.25f) == 0.5f
                && VntFloor(0f, LongTermRelationshipTypes.Stranger, 0.5f, 0.25f) == 0f && VntFloor(1.2f, LongTermRelationshipTypes.Stranger, 0.5f, 0.25f) == 1.2f && VntFloor(0.1f, LongTermRelationshipTypes.Enemy, 0.5f, 0.25f) == 0.1f;
            return VntReport("mingle", what, ok, "would 120151=" + c[kVntMingleWould] + ", fixed 120152=" + c[kVntMingled] + ", played 120153=" + c[kVntMinglePlayed] + ", errors 120154=" + c[kVntMingleErrors]);
        }
    }
}
