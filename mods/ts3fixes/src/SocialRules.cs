using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace.CAS;
using Sims3.UI.Controller;

namespace Ts3Fixes
{
    // Social reply fixes (docs/2023). Two EA defects, each behind a base switch (default on, never a household, selected
    // or unknown-scope Sim) and an `...hh` switch (default on: each is an EA bug and the fix keeps EA's own path) that
    // widens it to those Sims. simler90's core has the same code in both places [verified, decompiled]. Rules:
    // SocialRulesCore.cs, tools/selftest/socialrules. No counters; the numbers are statics read by SocialRulesCheck.
    //
    // 1. socialruleties / socialruletieshh [verified, decompiled, the game's own mscorlib; rule data measured offline]
    //    Conversation.FindMostSuitableRule walks two lists of SocialRuleLHS (the interaction's rules and the general
    //    rules of its commodity) in descending SpecificityOverride and takes the first suitable rule. Both lists are
    //    sorted once in SocialRuleLHS.ParseXML with List.Sort(SortSocialRules). The comparer answers 0 for equal values
    //    and Array.qsort is not stable (a group of two or three equal rules comes out reversed), so the order inside a
    //    tie is an accident of the sort: 189 of the 1010 lists have ties, and in 7 interactions the reply the data lists
    //    first can never be picked (docs/2023 §3). Fix: the picker reads the list in a defined order: SpecificityOverride
    //    as EA has it (XML overrides are kept), equal values by EA's own Specificity() formula without the override
    //    (the rule with more conditions first), then by data index. The order of a list is worked out once, at its
    //    first pick. Each list has its EA order and its fixed order; a hook before EA's FindMostSuitableRule puts the
    //    two lists of the call in the order the call's scope asks for (actor or target in the household: the hh
    //    switch). With both switches on no list changes after its first pick. Nothing is saved.
    //    Not handled: a mod that adds a rule to a list after its first pick; the list as found then counts as EA's order.
    // 2. socialdesiretarget / socialdesiretargethh [verified, decompiled]
    //    SocialComponent.mDesiredSocialCommodityType is one saved field per Sim. CalculateDesiredSocialCommodity(target)
    //    fills it from the target (the player's intention for that Sim, the short-term context, betrayal, the long-term
    //    relationship, the actor's trait commodities), and GetDesiredSocialCommodity(target) computes it only while it
    //    is Undefined. Nothing sets it back. SocialScore therefore scores the socials of every Sim with the commodity
    //    computed for the last conversation partner (Amorous for the spouse is used for a stranger). Fix: the target of
    //    the last computation is kept per actor (runtime table of object ids); a Get for another target, or the first
    //    Get of the session, runs EA's CalculateDesiredSocialCommodity for that target first. Scope: the scoring Sim.
    public static partial class Fixes
    {
        sealed class SrOrder
        {
            public SocialRuleLHS[] Ea;   // the list as found
            public SocialRuleLHS[] Fix;  // null: the defined order is EA's order
            public bool Fixed;           // the list holds Fix now
        }

        static readonly Dictionary<List<SocialRuleLHS>, SrOrder> sSrOrders = new Dictionary<List<SocialRuleLHS>, SrOrder>();
        static readonly Dictionary<ulong, ulong> sSrDesireFor = new Dictionary<ulong, ulong>();  // actor object id -> target object id of the last computation
        static readonly FieldInfo sSrScSim = typeof(SocialComponent).GetField("mSim", kInstAll);
        static readonly FieldInfo sSrDict = typeof(SocialRuleLHS).GetField("sDictionary", kStaticAll);
        static readonly FieldInfo sSrGeneral = typeof(SocialRuleLHS).GetField("sGeneralRules", kStaticAll);
        static int sSrLists, sSrReordered, sSrPicksFix, sSrPicksEa, sSrFlips, sSrDesireCalls, sSrDesireRecalc, sSrErrors;

        static void ApplySocialRules()
        {
            if (sSrScSim == null) AppliedLog().Add("socialdesiretarget: not found: SocialComponent.mSim");
            Patch(typeof(Conversation), "FindMostSuitableRule", new Type[] { typeof(Sim), typeof(Sim), typeof(Sim), typeof(string), typeof(ActiveTopic) }, typeof(SrPickHook), "PickHook", "PickOrig");
            if (sSrScSim != null)
            {
                Patch(typeof(SocialComponent), "GetDesiredSocialCommodity", new Type[] { typeof(Sim) }, typeof(SrDesireHook), "GetHook", "GetOrig");
                Patch(typeof(SocialComponent), "CalculateDesiredSocialCommodity", new Type[] { typeof(Sim) }, typeof(SrDesireCalcHook), "CalcHook", "CalcOrig");
            }
        }

        // ---- 1. socialruleties -------------------------------------------------------------------------------------
        static float SrWeight(SocialRuleLHS r)
        {
            return SocialRulesCore.Weight(r.Key == SocialRuleLHS.GeneralRule, r.SpeechAct != SpeechAct.None, r.STCommodityPositive != 0,
                r.STCommodity.First != CommodityTypes.Undefined, r.STContext.First != ShortTermContextTypes.Undefined, r.TargetMood != -101,
                r.LTRelationship.First != LongTermRelationshipTypes.Undefined, r.LTRMin, r.LTRMax,
                r.ActorTraits == null ? 0 : r.ActorTraits.Count, r.TargetTraits == null ? 0 : r.TargetTraits.Count,
                r.Skill != SkillNames.None, r.SkillLevel,
                r.ActorIncreasedEffectiveness != SocialManager.SocialEffectiveness.None, r.ActorReducedEffectiveness != SocialManager.SocialEffectiveness.None,
                r.TargetIncreasedEffectiveness != SocialManager.SocialEffectiveness.None, r.TargetReducedEffectiveness != SocialManager.SocialEffectiveness.None,
                r.ProceduralPrecondition != null, r.Partner != MaybeBool.EitherTrueOrFalse, r.Repetition != MaybeBool.EitherTrueOrFalse,
                r.ActorAgeRestrictions != CASAGSAvailabilityFlags.None, r.TargetAgeRestrictions != CASAGSAvailabilityFlags.None,
                r.TargetBetrayed != MaybeBool.EitherTrueOrFalse, r.WrongGenderPreference != MaybeBool.EitherTrueOrFalse, r.ThirdParty);
        }

        static SrOrder SrBuild(List<SocialRuleLHS> list)
        {
            int n = list.Count;
            SrOrder o = new SrOrder();
            o.Ea = list.ToArray();
            float[] priority = new float[n], weight = new float[n];
            int[] index = new int[n];
            for (int i = 0; i < n; i++)
            {
                SocialRuleLHS r = o.Ea[i];
                if (r == null) return o;  // not EA's data: left alone
                priority[i] = r.SpecificityOverride;
                weight[i] = SrWeight(r);
                index[i] = r.Index;
            }
            int[] p = SocialRulesCore.Order(priority, weight, index);
            sSrLists++;
            if (p == null) return o;
            sSrReordered++;
            o.Fix = new SocialRuleLHS[n];
            for (int i = 0; i < n; i++) o.Fix[i] = o.Ea[p[i]];
            return o;
        }

        // Puts one rule list in the fixed order (fix) or back in EA's. True when the list has a fixed order.
        static bool SrUse(List<SocialRuleLHS> list, bool fix)
        {
            if (list == null || list.Count < 2) return false;
            SrOrder o;
            if (!sSrOrders.TryGetValue(list, out o) || o.Ea.Length != list.Count)
            {
                o = SrBuild(list);
                sSrOrders[list] = o;
            }
            if (o.Fix == null) return false;
            if (o.Fixed == fix) return true;
            SocialRuleLHS[] src = fix ? o.Fix : o.Ea;
            for (int i = 0; i < src.Length; i++) list[i] = src[i];
            o.Fixed = fix;
            sSrFlips++;
            return true;
        }

        static void SrPrepare(Sim actor, Sim target, string interaction)
        {
            if (interaction == null) return;
            ActionData ad = ActionData.Get(interaction);
            if (ad == null) return;  // EA answers null without reading a list
            bool fix = SocialRulesCore.Applies(ShortcutOn("socialruleties"), ShortcutOn("socialruletieshh"), IsPlayerSim(actor) || IsPlayerSim(target));
            if (fix) sSrPicksFix++; else sSrPicksEa++;
            SrUse(SocialRuleLHS.Get(interaction), fix);
            SrUse(SocialRuleLHS.GeneralRules(ad.IntendedCommodityString), fix);
        }

        public class SrPickHook
        {
            public static SocialRuleLHS PickHook(Sim actor, Sim targetSim, Sim accordingTo, string interaction, ActiveTopic topic)
            {
                try { SrPrepare(actor, targetSim, interaction); } catch (Exception) { sSrErrors++; }
                return PickOrig(actor, targetSim, accordingTo, interaction, topic);
            }
            public static SocialRuleLHS PickOrig(Sim actor, Sim targetSim, Sim accordingTo, string interaction, ActiveTopic topic) { return null; } // receives Conversation.FindMostSuitableRule's original header
        }

        // ---- 2. socialdesiretarget ---------------------------------------------------------------------------------
        static void SrDesire(SocialComponent sc, Sim target)
        {
            if (sc == null || target == null) return;
            Sim me = sSrScSim.GetValue(sc) as Sim;
            if (me == null) return;
            if (!SocialRulesCore.Applies(ShortcutOn("socialdesiretarget"), ShortcutOn("socialdesiretargethh"), IsPlayerSim(me))) return;
            sSrDesireCalls++;
            ulong a = me.ObjectId.Value, t = target.ObjectId.Value, last;
            bool known = sSrDesireFor.TryGetValue(a, out last);
            if (!SocialRulesCore.DesireStale(known, last, t)) return;
            sc.CalculateDesiredSocialCommodity(target);  // EA's method; its hook below notes the target
            SrDesireSeen(me, target);
            sSrDesireRecalc++;
        }

        static void SrDesireSeen(Sim me, Sim target)
        {
            if (me == null || target == null) return;
            SlipWish(me, target);  // SocialSlips.cs (docs/12445): nohumortalk
            if (sSrDesireFor.Count > 4096) sSrDesireFor.Clear();  // object ids of gone Sims: a cleared entry costs one computation
            sSrDesireFor[me.ObjectId.Value] = target.ObjectId.Value;
        }

        public class SrDesireHook
        {
            public CommodityTypes GetHook(Sim target)
            {
                try { SrDesire((SocialComponent)(object)this, target); } catch (Exception) { sSrErrors++; }
                return GetOrig(target);
            }
            public CommodityTypes GetOrig(Sim target) { return CommodityTypes.Undefined; } // receives SocialComponent.GetDesiredSocialCommodity's original header
        }

        public class SrDesireCalcHook
        {
            public void CalcHook(Sim target)
            {
                CalcOrig(target);
                try { SrDesireSeen(sSrScSim.GetValue((SocialComponent)(object)this) as Sim, target); } catch (Exception) { sSrErrors++; }
            }
            public void CalcOrig(Sim target) { } // receives SocialComponent.CalculateDesiredSocialCommodity's original header
        }

        // ---- check -------------------------------------------------------------------------------------------------
        static string SrSw(string name) { return (ShortcutOn(name) ? "1" : "0") + (ShortcutOn(name + "hh") ? "1" : "0"); }

        static void SrScanList(List<SocialRuleLHS> list, bool fix, int[] n)
        {
            if (list == null) return;
            n[0]++;
            bool tie = false;
            for (int i = 1; i < list.Count && !tie; i++)
                for (int j = 0; j < i && !tie; j++)
                    if (list[i] != null && list[j] != null && list[i].SpecificityOverride == list[j].SpecificityOverride) tie = true;
            if (tie) n[1]++;
            if (!SrUse(list, fix)) return;
            n[2]++;
            SrOrder o = sSrOrders[list];
            if (o.Fix[0] != o.Ea[0]) n[3]++;
            for (int i = 0; i < o.Fix.Length; i++)
                if (list[i] != o.Fix[i]) { n[4]++; break; }
        }

        // 'run' puts every rule list in the order a pick between two non-household Sims uses now (socialruleties) and
        // reads the lists back: lists, lists with a tie, lists the fix reorders, lists whose first rule changes, lists
        // that are in EA's order now. verdict: BROKEN while a reorderable list holds EA's order, FIXED when none does.
        // 'status': lists seen by picks, picks in each order, list flips (hh scope changes), desired-commodity calls
        // and recomputations.
        public static string SocialRulesCheck(string op)
        {
            if (op == "run")
            {
                if (sSrDict == null || sSrGeneral == null) return "socialrules: run not-found=SocialRuleLHS.sDictionary,sGeneralRules";
                bool fix = ShortcutOn("socialruleties");
                int[] n = new int[5];
                try
                {
                    foreach (DictionaryEntry e in (IDictionary)sSrDict.GetValue(null))
                        if ((e.Key as string) != SocialRuleLHS.GeneralRule) SrScanList(e.Value as List<SocialRuleLHS>, fix, n);
                    foreach (DictionaryEntry e in (IDictionary)sSrGeneral.GetValue(null))
                        SrScanList(e.Value as List<SocialRuleLHS>, fix, n);
                }
                catch (Exception) { sSrErrors++; }
                return "socialrules: run lists=" + n[0] + " tied=" + n[1] + " reorderable=" + n[2] + " first-rule-changes=" + n[3] + " in-ea-order=" + n[4]
                    + " errors=" + sSrErrors + " verdict: " + (n[2] == 0 ? "NOT-APPLICABLE" : n[4] > 0 ? "BROKEN" : "FIXED");
            }
            if (op != "status") return "socialrules <run|status>";
            return "socialrules: status lists=" + sSrLists + " reordered=" + sSrReordered + " picks-fixed=" + sSrPicksFix + " picks-ea=" + sSrPicksEa
                + " flips=" + sSrFlips + " desire-calls=" + sSrDesireCalls + " desire-recomputed=" + sSrDesireRecalc + " desire-actors=" + sSrDesireFor.Count
                + " errors=" + sSrErrors
                + " hooks=" + (EpSwapCount(typeof(SrPickHook)) + EpSwapCount(typeof(SrDesireHook)) + EpSwapCount(typeof(SrDesireCalcHook))) + "/3"
                + " switches=" + SrSw("socialruleties") + SrSw("socialdesiretarget");
        }
    }
}
