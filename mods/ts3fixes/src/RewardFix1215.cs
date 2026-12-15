using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.TuningValues;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/2056, three EA reward / relationship bugs, all default on, each with a ...hh twin on (EA bugs: household Sims too).
    // Rules in RewardFix1215Core.cs; EA's code stays EA's, the hooks wrap it. Verified against the decompile.
    //  officeheroboth   LongTermRelationship.UpdateLiking gives the Office Hero multiplier only when Sim A has the trait and A's
    //                   Coworkers hold B (A/B order is arbitrary, so about half the hero's coworkers). A hook scales the change
    //                   first when B is the hero and A is B's coworker. It only multiplies, so it commutes with ltrgainloss's
    //                   divide-first hook (SocialRel.cs): neither undoes or repeats the other whatever the chain order.
    //  rewardrefund     TraitManager.RemoveElement refunds a reward trait through SimDescription.IncrementLifetimeHappiness: doubled
    //                   under Happily Ever After and added to the lifetime total as well. After EA's call the lifetime total is put
    //                   back and the spendable points are the old ones plus Score once (EA's selectable gate stays EA's).
    //  longdistancelearn Relationship.DecayAll skips a Long Distance Friend's turn whole, so LearnInfoAboutEachOther never runs
    //                   for the pairs it owns (lower id). A post-hook on the daily SocialComponent.RelationshipDecay (the alarm
    //                   that calls DecayAll, and the one easpreaddecay replaces) runs EA's learn for those pairs, no decay.
    // Numbers are statics read by RewardFix1215Check.
    public static partial class Fixes
    {
        static readonly FieldInfo sR15Parent = typeof(LongTermRelationship).GetField("mParent", kInstAll);
        static readonly FieldInfo sR15Desc = typeof(TraitManager).GetField("mSimDescription", kInstAll);
        static readonly FieldInfo sR15Life = typeof(SimDescription).GetField("mLifetimeHappiness", kInstAll);
        static readonly FieldInfo sR15Spend = typeof(SimDescription).GetField("mSpendableHappiness", kInstAll);
        static int sR15LogFrom = -1, sR15LogTo = -1;
        static int sR15Hero, sR15Refund, sR15Learn, sR15Errors;

        static bool R15On(string sw, string hh, SimDescription who) { return ShortcutOn(sw) && (ShortcutOn(hh) || !IsPlayerDesc(who)); }

        static void ApplyRewardFix1215()
        {
            sR15LogFrom = AppliedLog().Count;
            Patch(typeof(LongTermRelationship), "UpdateLiking", new Type[] { typeof(float) }, typeof(R15HeroHook), "LikingHook", "LikingOrig");
            Patch(typeof(TraitManager), "RemoveElement", new Type[] { typeof(ulong) }, typeof(R15RefundHook), "RemoveHook", "RemoveOrig");
            Patch(typeof(SocialComponent), "RelationshipDecay", Type.EmptyTypes, typeof(R15DecayHook), "RunHook", "RunOrig");
            sR15LogTo = AppliedLog().Count;
        }

        public class R15HeroHook
        {
            public void LikingHook(float change)
            {
                float c = change;
                try { c = R15HeroInput((LongTermRelationship)(object)this, change); } catch (Exception) { sR15Errors++; c = change; }
                LikingOrig(c);
            }
            public void LikingOrig(float change) { } // receives LongTermRelationship.UpdateLiking(float)'s original body
        }

        static float R15HeroInput(LongTermRelationship ltr, float change)
        {
            if (change == 0f || sR15Parent == null || !ShortcutOn("officeheroboth")) return change;
            Relationship rel = sR15Parent.GetValue(ltr) as Relationship;
            if (rel == null) return change;
            SimDescription a = rel.SimDescriptionA, b = rel.SimDescriptionB;
            if (a == null || b == null || b.TraitManager == null || a.TraitManager == null) return change;
            Occupation occB = b.Occupation;
            if (occB == null || occB.Coworkers == null || !b.TraitManager.HasElement(TraitNames.OfficeHero)) return change;
            Occupation occA = a.Occupation;
            bool aFires = occA != null && a.TraitManager.HasElement(TraitNames.OfficeHero) && occA.Coworkers != null && occA.Coworkers.Contains(b);
            float f = RewardFix1215Core.HeroFactor(change, aFires, occB.Coworkers.Contains(a), TraitTuning.OfficeHeroRelationshipMultiplier, TraitTuning.OfficeHeroRelationshipMultiplierLoss);
            if (f == 1f || !(R15On("officeheroboth", "officeherobothhh", a) && R15On("officeheroboth", "officeherobothhh", b))) return change;
            sR15Hero++;
            return change * f;
        }

        public class R15RefundHook
        {
            public void RemoveHook(ulong guid)
            {
                SimDescription d = null;
                float life = 0f, spend = 0f;
                int score = 0;
                bool track = false;
                try
                {
                    TraitManager self = (TraitManager)(object)this;
                    d = sR15Desc == null || sR15Life == null || sR15Spend == null ? null : sR15Desc.GetValue(self) as SimDescription;
                    if (d != null && R15On("rewardrefund", "rewardrefundhh", d))
                    {
                        foreach (Trait t in self.RewardTraits)
                            if (t != null && (ulong)t.Guid == guid && t.IsReward) { score = t.Score; track = true; break; }
                        if (track) { life = (float)sR15Life.GetValue(d); spend = (float)sR15Spend.GetValue(d); }
                    }
                }
                catch (Exception) { sR15Errors++; track = false; }
                RemoveOrig(guid);
                if (!track) return;
                try
                {
                    float life2 = (float)sR15Life.GetValue(d), spend2 = (float)sR15Spend.GetValue(d);
                    if (!RewardFix1215Core.Refunded(life, life2, spend, spend2)) return;
                    sR15Life.SetValue(d, (object)life);
                    sR15Spend.SetValue(d, (object)RewardFix1215Core.Spendable(spend, score));
                    sR15Refund++;
                }
                catch (Exception) { sR15Errors++; }
            }
            public void RemoveOrig(ulong guid) { } // receives TraitManager.RemoveElement(ulong)'s original body
        }

        public static class R15DecayHook
        {
            public static void RunHook()
            {
                RunOrig();
                try { R15LearnLongDistance(); } catch (Exception) { sR15Errors++; }
            }
            public static void RunOrig() { } // receives SocialComponent.RelationshipDecay's original body
        }

        // EA's learn step for the pairs a Long Distance Friend owns (lower id), nothing else of DecayAll
        static void R15LearnLongDistance()
        {
            if (!ShortcutOn("longdistancelearn")) return;
            List<SimDescription> keys = new List<SimDescription>(Relationship.sAllRelationships.Keys);
            foreach (SimDescription key in keys)
            {
                Dictionary<SimDescription, Relationship> pairs;
                if (key == null || key.TraitManager == null || !key.TraitManager.HasElement(TraitNames.LongDistanceFriend)
                    || !Relationship.sAllRelationships.TryGetValue(key, out pairs)) continue;
                foreach (SimDescription other in new List<SimDescription>(pairs.Keys))
                {
                    Relationship r;
                    if (other == null || !RewardFix1215Core.OwnsPair(key.SimDescriptionId, other.SimDescriptionId) || !pairs.TryGetValue(other, out r) || r == null) continue;
                    if (!RewardFix1215Core.LearnPair(r.SimDescriptionA.Household == r.SimDescriptionB.Household, r.SimDescriptionA.Genealogy.IsBloodRelated(r.SimDescriptionB.Genealogy))) continue;
                    if (!ShortcutOn("longdistancelearnhh") && (IsPlayerDesc(key) || IsPlayerDesc(other))) continue;
                    Relationship.LearnInfoAboutEachOther(r);
                    sR15Learn++;
                }
            }
        }

        static string R15Missed()
        {
            if (sR15LogFrom < 0 || sR15LogTo < sR15LogFrom) return "not-applied";
            List<object> log = AppliedLog();
            List<string> m = new List<string>();
            for (int i = sR15LogFrom; i < sR15LogTo && i < log.Count; i++)
            {
                string s = log[i] as string;
                if (s != null && !s.EndsWith(": ok")) m.Add(s);
            }
            return m.Count == 0 ? "none" : string.Join("; ", m.ToArray());
        }

        // 'status': swaps in place (3 on a full install), refused ones, how often each fix changed EA's result this session
        public static string RewardFix1215Check(string op)
        {
            if (op != "status") return "rewardfix1215 <status>";
            return "rewardfix1215: status hooks=" + (EpSwapCount(typeof(R15HeroHook)) + EpSwapCount(typeof(R15RefundHook)) + EpSwapCount(typeof(R15DecayHook))) + "/3 missed=" + R15Missed()
                + " herobonus=" + sR15Hero + " refunds=" + sR15Refund + " learned=" + sR15Learn + " errors=" + sR15Errors
                + " not-found=" + (sR15Parent == null || sR15Desc == null || sR15Life == null || sR15Spend == null ? "field" : "none")
                + " switches=" + (ShortcutOn("officeheroboth") ? "1" : "0") + (ShortcutOn("rewardrefund") ? "1" : "0") + (ShortcutOn("longdistancelearn") ? "1" : "0");
        }
    }
}
