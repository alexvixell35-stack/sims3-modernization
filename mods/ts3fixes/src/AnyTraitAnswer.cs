using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.UI.Controller;

namespace Ts3Fixes
{
    // Social rules that name three or more traits of the asked Sim (docs/12435). EA's test wants ALL of them, which practically no Sim has. Two switches, both ON.
    // Read as "any of these": for each such rule, copies with one trait each stand beside it in EA's loaded list. EA's own rule and files are untouched,
    // the copies are taken out again when the switch goes off. No hook, nothing of ours in the save. "Any of" is our reading of EA's data.
    //
    //   anytraitanswer  [120061-120063] the seven rules of kAtaRules. Counters: rules found while off / rules split / errors
    //   reputationflirt [120064-120066] the rules of the Player / Don Juan reputation (strength RomanceWithTraitSpecificSims). Counters as above
    public static partial class Fixes
    {
        const int kAtaAnswer = 120061, kAtaFlirt = 120064;

        // Action, answer, "1" = EA's weight is 8 per trait named (none given by hand), so a copy with one trait weighs less; then the traits.
        static readonly string[][] kAtaRules =
        {
            new string[] { "Accuse of Cheating", "Steamed", "0", "MeanSpirited", "Rebellious", "Evil", "HotHeaded" },
            new string[] { "Accuse of Cheating", "Insulting", "0", "OverEmotional", "HopelessRomantic", "Coward", "Neurotic", "Shy" },
            new string[] { "Tell About Betrayers Other Relationship", "Steamed", "0", "HotHeaded", "Evil", "Rebellious", "MeanSpirited" },
            new string[] { "Tell About Betrayers Other Relationship", "Boring", "0", "HotHeaded", "Evil", "MeanSpirited", "Rebellious" },
            new string[] { "Tell About Betrayers Other Relationship", "Neutral", "0", "OverEmotional", "Coward", "Shy", "Neurotic", "HopelessRomantic" },
            new string[] { "Name Drink After", "Friendly", "1", "Excitable", "PartyAnimal", "Daredevil", "EasilyImpressed" },
            new string[] { "Name Drink After", "Boring", "1", "Hydrophobic", "MeanSpirited", "Evil" },
        };

        static readonly TraitNames[] kAtaFlirtTraits = { TraitNames.HopelessRomantic, TraitNames.Flirty, TraitNames.EasilyImpressed };
        static readonly FieldInfo sAtaAll = typeof(SocialRuleLHS).GetField("sDictionary", BindingFlags.Static | BindingFlags.NonPublic);

        // One fix: the copies made for this session's rules (the rules are loaded once, before any world) and whether they are in EA's lists.
        sealed class AtaPart
        {
            internal string Name; internal int Slot; internal int Rules; internal bool In;
            internal List<SocialRuleLHS> Copies;
        }
        static readonly AtaPart[] sAtaParts = { new AtaPart(), new AtaPart() };

        // Called at each world load and when a switch changes (SwitchesChanged), and by the check.
        static void AtaSync()
        {
            sAtaParts[0].Name = "anytraitanswer"; sAtaParts[0].Slot = kAtaAnswer;
            sAtaParts[1].Name = "reputationflirt"; sAtaParts[1].Slot = kAtaFlirt;
            Dictionary<string, List<SocialRuleLHS>> all = sAtaAll == null ? null : sAtaAll.GetValue(null) as Dictionary<string, List<SocialRuleLHS>>;
            if (all == null || all.Count == 0 || !all.ContainsKey(SocialRuleLHS.GeneralRule)) return;  // EA's rules are not loaded yet
            foreach (AtaPart p in sAtaParts)
            {
                bool on = ShortcutOn(p.Name);
                if (p.Copies != null && p.In == on) continue;
                int[] c = PatchCounters();
                try
                {
                    if (p.Copies == null)
                    {
                        List<SocialRuleLHS> copies = new List<SocialRuleLHS>();
                        p.Rules = p.Slot == kAtaAnswer ? AtaAnswerCopies(all, copies) : AtaFlirtCopies(all, copies);
                        p.Copies = copies;
                    }
                    if (on) foreach (SocialRuleLHS r in p.Copies) AtaInsert(r);
                    else foreach (SocialRuleLHS r in p.Copies) AtaRemove(r);
                    p.In = on;
                    c[p.Slot + (on ? 1 : 0)] += p.Rules;
                    DiagLine(p.Name + ": " + (on ? "on" : "off") + ", " + p.Rules + " rules, " + p.Copies.Count + " copies");
                }
                catch (Exception e)
                {
                    c[p.Slot + 2]++;
                    if (p.Copies == null) p.Copies = new List<SocialRuleLHS>();  // not tried again
                    else foreach (SocialRuleLHS r in p.Copies) AtaRemove(r);
                    p.In = on;
                    DiagLine(p.Name + ": error " + e.GetType().Name + ": " + e.Message);
                }
            }
        }

        static bool AtaHas(List<Pair<TraitNames, bool>> traits, TraitNames t)
        {
            if (traits != null) foreach (Pair<TraitNames, bool> p in traits) if (p.First == t && p.Second) return true;
            return false;
        }

        // Only a rule that still names exactly these traits: changed data (another mod's) is left as it is.
        static int AtaAnswerCopies(Dictionary<string, List<SocialRuleLHS>> all, List<SocialRuleLHS> copies)
        {
            int rules = 0;
            foreach (string[] row in kAtaRules)
            {
                List<SocialRuleLHS> list;
                if (!all.TryGetValue(row[0], out list)) continue;
                foreach (SocialRuleLHS r in list.ToArray())
                {
                    int n = row.Length - 3;
                    if (r.STEffectCommodity.ToString() != row[1] || r.TargetTraits == null || r.TargetTraits.Count != n) continue;
                    bool same = true;
                    for (int i = 0; i < n && same; i++) same = AtaHas(r.TargetTraits, (TraitNames)Enum.Parse(typeof(TraitNames), row[3 + i]));
                    if (!same) continue;
                    rules++;
                    float weight = r.SpecificityOverride - (row[2] == "1" ? 8f * (n - 1) : 0f);
                    for (int i = 0; i < n; i++) copies.Add(AtaCopy(r, row[3 + i], weight));
                }
            }
            return rules;
        }

        static int AtaFlirtCopies(Dictionary<string, List<SocialRuleLHS>> all, List<SocialRuleLHS> copies)
        {
            int rules = 0;
            List<SocialRuleLHS> found = new List<SocialRuleLHS>();
            foreach (List<SocialRuleLHS> list in all.Values)
                foreach (SocialRuleLHS r in list)
                    if (r.ActorIncreasedEffectiveness == SocialManager.SocialEffectiveness.RomanceWithTraitSpecificSims
                        && AtaHas(r.TargetTraits, kAtaFlirtTraits[0]) && AtaHas(r.TargetTraits, kAtaFlirtTraits[1]) && AtaHas(r.TargetTraits, kAtaFlirtTraits[2])) found.Add(r);
            foreach (SocialRuleLHS r in found)
            {
                rules++;
                // What the same rule asks of the target for the Casanova reputation (strength Romance) stays asked; one of the three traits comes on top.
                string keep = ""; bool named = false, twin = false;
                foreach (SocialRuleLHS q in all[r.Key])
                    if (!twin && q.ActorIncreasedEffectiveness == SocialManager.SocialEffectiveness.Romance && AtaTwin(q, r))
                    {
                        twin = true;
                        keep = AtaTraits(q.TargetTraits);
                        foreach (TraitNames t in kAtaFlirtTraits) named |= AtaHas(q.TargetTraits, t);
                    }
                if (!twin)
                    foreach (Pair<TraitNames, bool> t in r.TargetTraits)
                        if (Array.IndexOf(kAtaFlirtTraits, t.First) < 0) keep += (keep == "" ? "" : ",") + (t.Second ? "" : "~") + t.First;
                if (named) copies.Add(AtaCopy(r, keep, r.SpecificityOverride));
                else foreach (TraitNames t in kAtaFlirtTraits) copies.Add(AtaCopy(r, keep + (keep == "" ? "" : ",") + t, r.SpecificityOverride));
            }
            return rules;
        }

        static bool AtaTwin(SocialRuleLHS q, SocialRuleLHS r)
        {
            return q.GeneralCommodity == r.GeneralCommodity && q.STEffectCommodity == r.STEffectCommodity && q.SpeechAct == r.SpeechAct && q.ThirdParty == r.ThirdParty
                && q.STCommodityPositive == r.STCommodityPositive && q.STCommodity.First == r.STCommodity.First && q.STCommodity.Second == r.STCommodity.Second
                && q.STContext.First == r.STContext.First && q.STContext.Second == r.STContext.Second && q.TargetMood == r.TargetMood
                && q.LTRelationship.First == r.LTRelationship.First && q.LTRMin == r.LTRMin && q.LTRMax == r.LTRMax && AtaTraits(q.ActorTraits) == AtaTraits(r.ActorTraits)
                && q.Skill == r.Skill && q.SkillLevel == r.SkillLevel && q.ActorReducedEffectiveness == r.ActorReducedEffectiveness
                && q.TargetIncreasedEffectiveness == r.TargetIncreasedEffectiveness && q.TargetReducedEffectiveness == r.TargetReducedEffectiveness
                && q.ProceduralPrecondition == r.ProceduralPrecondition && q.Partner == r.Partner && q.WrongGenderPreference == r.WrongGenderPreference
                && q.Repetition == r.Repetition && q.TargetBetrayed == r.TargetBetrayed
                && q.ActorAgeRestrictions == r.ActorAgeRestrictions && q.TargetAgeRestrictions == r.TargetAgeRestrictions;
        }

        static string AtaTraits(List<Pair<TraitNames, bool>> traits)
        {
            string s = "";
            if (traits != null) foreach (Pair<TraitNames, bool> t in traits) s += (s == "" ? "" : ",") + (t.Second ? "" : "~") + t.First;
            return s;
        }

        static string AtaName(SocialManager.SocialEffectiveness e) { return e == SocialManager.SocialEffectiveness.None ? "" : e.ToString(); }

        // EA's own constructor, which also appends the rule to EA's lists; it is taken out at once and put in its place by AtaInsert.
        static SocialRuleLHS AtaCopy(SocialRuleLHS r, string traits, float weight)
        {
            SocialRuleLHS n = new SocialRuleLHS(r.Key, r.GeneralCommodity, r.SpeechAct, r.ThirdParty, r.STCommodityPositive, r.STCommodity, r.STContext, r.TargetMood, r.LTRelationship, r.LTRMin, r.LTRMax,
                AtaTraits(r.ActorTraits), traits, r.Skill == SkillNames.None ? "" : r.Skill.ToString(), r.SkillLevel, r.SkillThresholdAbove,
                AtaName(r.ActorIncreasedEffectiveness), AtaName(r.ActorReducedEffectiveness), AtaName(r.TargetIncreasedEffectiveness), AtaName(r.TargetReducedEffectiveness),
                r.ProceduralPrecondition == null ? "" : r.ProceduralPrecondition.Name, r.Partner, r.WrongGenderPreference, r.Repetition, r.ActorAgeRestrictions, r.TargetAgeRestrictions, r.TargetBetrayed,
                weight, r.STEffectCommodity, r.LTROverride);
            AtaRemove(n);
            if (n.TargetTraits == null || n.TargetTraits.Count != traits.Split(',').Length) throw new InvalidOperationException("traits not read: " + traits);
            return n;
        }

        // EA's lists are sorted by weight, the heaviest first, and the first rule that fits wins.
        static void AtaInsert(SocialRuleLHS r)
        {
            AtaPlace(SocialRuleLHS.Get(r.Key), r);
            if (r.Key == SocialRuleLHS.GeneralRule) AtaPlace(SocialRuleLHS.GeneralRules(r.GeneralCommodity), r);
        }

        static void AtaPlace(List<SocialRuleLHS> list, SocialRuleLHS r)
        {
            if (list.Contains(r)) return;
            int i = 0;
            while (i < list.Count && list[i].SpecificityOverride >= r.SpecificityOverride) i++;
            list.Insert(i, r);
        }

        static void AtaRemove(SocialRuleLHS r)
        {
            SocialRuleLHS.Get(r.Key).Remove(r);
            if (r.Key == SocialRuleLHS.GeneralRule) SocialRuleLHS.GeneralRules(r.GeneralCommodity).Remove(r);
        }
    }
}
