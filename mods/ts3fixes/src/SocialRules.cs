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
    // SocialRulesCore.cs, tools/selftest/socialrules.
    //
    // Counters (PatchCounters, block 21880-21919): socialruleties [21880] would (a pick read a list the fix reorders in
    // EA's order: switch off for the call's scope) / [21881] fixed NPC / [21882] fixed household (a pick read such a list
    // in the defined order) / [21883] errors; socialdesiretarget [21884] would (a read for another target than the one the
    // value was computed for, switch off for the scope; the detection is the same read-only compare as on) / [21885]
    // recomputed NPC / [21886] recomputed household / [21887] errors; [21888] lists seen / [21889] lists reordered /
    // [21890] picks in the defined order / [21891] picks in EA's order / [21892] list flips / [21893] desire calls in scope.
    // Check: SocialRulesCheck (run / status / result).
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
        static int sSrErrors;  // of v0.3.6, used only by the kept released bodies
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
        const int kSrTiesWould = 21880, kSrTiesNpc = 21881, kSrTiesHh = 21882, kSrTiesErr = 21883;
        const int kSrDesWould = 21884, kSrDesNpc = 21885, kSrDesHh = 21886, kSrDesErr = 21887;
        const int kSrLists = 21888, kSrReordered = 21889, kSrPicksFix = 21890, kSrPicksEa = 21891, kSrFlips = 21892, kSrDesireCalls = 21893;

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
            int[] c = PatchCounters();
            c[kSrLists]++;
            if (p == null) return o;
            c[kSrReordered]++;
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
            PatchCounters()[kSrFlips]++;
            return true;
        }

        static void SrPrepare(Sim actor, Sim target, string interaction)
        {
            if (interaction == null) return;
            ActionData ad = ActionData.Get(interaction);
            if (ad == null) return;  // EA answers null without reading a list
            bool player = IsPlayerSim(actor) || IsPlayerSim(target);
            bool fix = SocialRulesCore.Applies(ShortcutOn("socialruleties"), ShortcutOn("socialruletieshh"), player);
            int[] c = PatchCounters();
            c[fix ? kSrPicksFix : kSrPicksEa]++;
            bool own = SrUse(SocialRuleLHS.Get(interaction), fix);
            bool general = SrUse(SocialRuleLHS.GeneralRules(ad.IntendedCommodityString), fix);
            if (own || general) c[!fix ? kSrTiesWould : player ? kSrTiesHh : kSrTiesNpc]++;  // a list the fix reorders was read: in EA's order (would) or the defined one
        }

        public class SrPickHook
        {
            public static SocialRuleLHS PickHook(Sim actor, Sim targetSim, Sim accordingTo, string interaction, ActiveTopic topic)
            {
                try { SrPrepare(actor, targetSim, interaction); } catch (Exception) { PatchCounters()[kSrTiesErr]++; }
                return PickOrig(actor, targetSim, accordingTo, interaction, topic);
            }

            // PickHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public static SocialRuleLHS PickHook_v036(Sim actor, Sim targetSim, Sim accordingTo, string interaction, ActiveTopic topic)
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
            ulong a = me.ObjectId.Value, t = target.ObjectId.Value, last;
            bool known = sSrDesireFor.TryGetValue(a, out last);  // read-only, the same on and off
            bool player = IsPlayerSim(me);
            int[] c = PatchCounters();
            if (!SocialRulesCore.Applies(ShortcutOn("socialdesiretarget"), ShortcutOn("socialdesiretargethh"), player))
            {
                if (known && last != t) c[kSrDesWould]++;  // the value computed for another Sim is read for this one: EA's value kept
                return;
            }
            c[kSrDesireCalls]++;
            if (!SocialRulesCore.DesireStale(known, last, t)) return;
            sc.CalculateDesiredSocialCommodity(target);  // EA's method; its hook below notes the target
            SrDesireSeen(me, target);
            c[player ? kSrDesHh : kSrDesNpc]++;
        }

        static void SrDesireSeen(Sim me, Sim target)
        {
            if (me == null || target == null) return;
            if (sSrDesireFor.Count > 4096) sSrDesireFor.Clear();  // object ids of gone Sims: a cleared entry costs one computation
            sSrDesireFor[me.ObjectId.Value] = target.ObjectId.Value;
        }

        public class SrDesireHook
        {
            public CommodityTypes GetHook(Sim target)
            {
                try { SrDesire((SocialComponent)(object)this, target); } catch (Exception) { PatchCounters()[kSrDesErr]++; }
                return GetOrig(target);
            }

            // GetHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public CommodityTypes GetHook_v036(Sim target)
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
                try { SrDesireSeen(sSrScSim.GetValue((SocialComponent)(object)this) as Sim, target); } catch (Exception) { PatchCounters()[kSrDesErr]++; }
            }

            // CalcHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void CalcHook_v036(Sim target)
            {
                CalcOrig(target);
                try { SrDesireSeen(sSrScSim.GetValue((SocialComponent)(object)this) as Sim, target); } catch (Exception) { sSrErrors++; }
            }
            public void CalcOrig(Sim target) { } // receives SocialComponent.CalculateDesiredSocialCommodity's original header
        }

        // ---- check -------------------------------------------------------------------------------------------------
        static int SrErrors() { int[] c = PatchCounters(); return c[kSrTiesErr] + c[kSrDesErr]; }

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
                catch (Exception) { PatchCounters()[kSrTiesErr]++; }
                return "socialrules: run lists=" + n[0] + " tied=" + n[1] + " reorderable=" + n[2] + " first-rule-changes=" + n[3] + " in-ea-order=" + n[4]
                    + " errors=" + SrErrors() + " verdict: " + (n[2] == 0 ? "NOT-APPLICABLE" : n[4] > 0 ? "BROKEN" : "FIXED");
            }
            int[] k = PatchCounters();
            if (op == "result" || op == "result-desire")
            {
                // one line per switch, also to ts3native.log for the queue's logRequire
                string line = op == "result"
                    ? "socialruleties result (switch " + (ShortcutOn("socialruleties") ? "on" : "off") + "): would 21880=" + k[kSrTiesWould]
                        + ", fixed 21881=" + k[kSrTiesNpc] + ", fixed hh 21882=" + k[kSrTiesHh] + ", errors 21883=" + k[kSrTiesErr]
                        + ", lists 21888=" + k[kSrLists] + ", reordered 21889=" + k[kSrReordered] + ", flips 21892=" + k[kSrFlips]
                    : "socialdesiretarget result (switch " + (ShortcutOn("socialdesiretarget") ? "on" : "off") + "): would 21884=" + k[kSrDesWould]
                        + ", fixed 21885=" + k[kSrDesNpc] + ", fixed hh 21886=" + k[kSrDesHh] + ", errors 21887=" + k[kSrDesErr]
                        + ", calls 21893=" + k[kSrDesireCalls];
                DiagLine(line);
                return line;
            }
            if (op != "status") return "socialrules <run|status|result|result-desire>";
            return "socialrules: status lists=" + k[kSrLists] + " reordered=" + k[kSrReordered] + " picks-fixed=" + k[kSrPicksFix] + " picks-ea=" + k[kSrPicksEa]
                + " flips=" + k[kSrFlips] + " desire-calls=" + k[kSrDesireCalls] + " desire-recomputed=" + (k[kSrDesNpc] + k[kSrDesHh]) + " desire-actors=" + sSrDesireFor.Count
                + " errors=" + SrErrors()
                + " hooks=" + (EpSwapCount(typeof(SrPickHook)) + EpSwapCount(typeof(SrDesireHook)) + EpSwapCount(typeof(SrDesireCalcHook))) + "/3"
                + " switches=" + SrSw("socialruleties") + SrSw("socialdesiretarget");
        }
    }
}
