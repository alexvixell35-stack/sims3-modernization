using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Socializing;
using Sims3.UI.Controller;
using Sims3.Gameplay.Utilities;

namespace Ts3Fixes
{
    // Three slips in EA's social data (docs/12445). Each has its own switch, all ON. EA's files are untouched, nothing of ours is in the save.
    //
    //   reboundkiss   [120081-120083] "Rebound Kiss": the rule "Creepy" outweighs the three rules that accept, and asks for the same mood. It now comes after them.
    //   nohumortalk   [120084-120086] No Sense of Humor wishes for the mood Boring, which no social has. Such a wish is drawn again without it. Called from SrDesireSeen (SocialRules.cs).
    //   friendschat   [120087-120089] Friend and Romantic Interest lack 17 plain socials in the mood Ok which both Acquaintance and Good Friend have. They get them.
    // Counters each: found while off / done / errors. reboundkiss and friendschat change EA's loaded lists at world load and take the change back when their switch goes off.
    public static partial class Fixes
    {
        const int kSlipKiss = 120081, kSlipWish = 120084, kSlipChat = 120087;
        const string kSlipKissKey = "Rebound Kiss";

        static readonly FieldInfo sSlipWeight = typeof(SocialRuleLHSBase).GetField("mSpecificityOverride", kInstAll);
        static readonly FieldInfo sSlipMood = typeof(SocialRuleLHSBase).GetField("mSTContext", kInstAll);
        static readonly FieldInfo sSlipWished = typeof(SocialComponent).GetField("mDesiredSocialCommodityType", kInstAll);
        static readonly FieldInfo sSlipOrdered = typeof(SocialComponent).GetField("mPlayerIntendedSocialCommodityTypes", kInstAll);
        static readonly FieldInfo sSlipOffers = typeof(ActionAvailabilityData).GetField("sStcInteractions", kStaticAll);

        static SocialRuleLHS sSlipRule;                 // EA's "Creepy" rule, once found
        static float sSlipEaWeight, sSlipOurWeight;
        static Pair<ShortTermContextTypes, bool> sSlipEaMood;
        static bool sSlipKissIn, sSlipKissTried;

        sealed class SlipGap { internal List<string> List; internal List<string> Add = new List<string>(); }
        static List<SlipGap> sSlipGaps;                 // the two offer lists and what they lack
        static bool sSlipChatIn;

        // Called at each world load and when a switch changes (SwitchesChanged), and by the check.
        static void SlipSync()
        {
            IDictionary rules = sSrDict == null ? null : sSrDict.GetValue(null) as IDictionary;
            if (rules == null || !rules.Contains(SocialRuleLHS.GeneralRule)) return;  // EA's social data is not loaded yet
            int[] c = PatchCounters();
            try { SlipKissSync(c); } catch (Exception e) { c[kSlipKiss + 2]++; DiagLine("reboundkiss: error " + e.GetType().Name + ": " + e.Message); }
            try { SlipChatSync(c); } catch (Exception e) { c[kSlipChat + 2]++; DiagLine("friendschat: error " + e.GetType().Name + ": " + e.Message); }
        }

        // ---- reboundkiss -------------------------------------------------------------------------------------------
        // Only the slip as EA wrote it: a refusal without any condition but "the mood is not Creepy", heavier than rules that accept under the same condition.
        static void SlipKissFind(List<SocialRuleLHS> list)
        {
            SocialRuleLHS no = null; float lowest = float.MaxValue;
            foreach (SocialRuleLHS r in list)
            {
                if (r.STContext.First != ShortTermContextTypes.Creepy || r.STContext.Second) continue;
                if (r.STEffectCommodity == CommodityTypes.Creepy && SlipNoTrait(r.TargetTraits) && SlipNoTrait(r.ActorTraits) && r.TargetMood == -101 && r.LTRMin == -100 && r.LTRMax == 100) no = r;
                else if (r.STEffectCommodity == CommodityTypes.Friendly && r.SpecificityOverride < lowest) lowest = r.SpecificityOverride;
            }
            if (no == null || lowest == float.MaxValue || lowest >= no.SpecificityOverride) return;
            sSlipEaWeight = no.SpecificityOverride; sSlipEaMood = no.STContext;
            sSlipOurWeight = lowest - 1f;  // still heavier than every general rule that a kiss can meet (EA's end at 38.9)
            sSlipRule = no;
        }

        // EA's reader leaves an empty list, not null, where a rule names no trait.
        static bool SlipNoTrait(ICollection traits) { return traits == null || traits.Count == 0; }

        static void SlipKissSync(int[] c)
        {
            List<SocialRuleLHS> list = SocialRuleLHS.Get(kSlipKissKey);
            if (!sSlipKissTried) { sSlipKissTried = true; SlipKissFind(list); if (sSlipRule == null) DiagLine("reboundkiss: rule not found, nothing changed"); }
            if (sSlipRule == null) return;
            bool on = ShortcutOn("reboundkiss");
            if (on == sSlipKissIn) { if (!on && c[kSlipKiss] == 0) c[kSlipKiss]++; return; }
            // Without its mood condition the rule is the answer for all whom no accepting rule fits, also in a Creepy mood.
            sSlipWeight.SetValue(sSlipRule, on ? sSlipOurWeight : sSlipEaWeight);
            sSlipMood.SetValue(sSlipRule, on ? new Pair<ShortTermContextTypes, bool>(ShortTermContextTypes.Undefined, true) : sSlipEaMood);
            list.Remove(sSlipRule);
            int i = 0;  // sorted by weight, the heaviest first; the first rule that fits wins
            while (i < list.Count && list[i].SpecificityOverride >= sSlipRule.SpecificityOverride) i++;
            list.Insert(i, sSlipRule);
            sSlipKissIn = on;
            c[kSlipKiss + (on ? 1 : 0)]++;
            DiagLine("reboundkiss: " + (on ? "on" : "off") + ", refusal at " + sSlipRule.SpecificityOverride);
        }

        // ---- nohumortalk -------------------------------------------------------------------------------------------
        // EA draws one of the wishes (order of the player, traits, relationship). When it drew Boring: one of the others, as if the trait had no wish.
        static void SlipWish(Sim me, Sim target)
        {
            int[] c = PatchCounters();
            try
            {
                SocialComponent sc = me.SocialComponent;
                if (sc == null || (CommodityTypes)sSlipWished.GetValue(sc) != CommodityTypes.Boring) return;
                if (!ShortcutOn("nohumortalk")) { c[kSlipWish]++; return; }
                List<CommodityTypes> wishes = new List<CommodityTypes>();
                CommodityTypes order;
                Dictionary<Sim, CommodityTypes> orders = sSlipOrdered.GetValue(sc) as Dictionary<Sim, CommodityTypes>;
                if (orders != null && orders.TryGetValue(target, out order)) wishes.Add(order);
                wishes.AddRange(me.TraitManager.GetAutonomousDesiredCommodities());
                Relationship rel = Relationship.Get(me, target, false);
                LTRData ltr = rel == null ? null : LTRData.Get(rel.LTR.CurrentLTR);
                if (ltr != null)
                {
                    if (ltr.IntendedCommodity1 != CommodityTypes.Undefined) wishes.Add(ltr.IntendedCommodity1);
                    if (ltr.IntendedCommodity2 != CommodityTypes.Undefined) wishes.Add(ltr.IntendedCommodity2);
                }
                while (wishes.Remove(CommodityTypes.Boring)) { }
                sSlipWished.SetValue(sc, wishes.Count == 0 ? CommodityTypes.Friendly : RandomUtil.GetRandomObjectFromList(wishes));  // EA's own answer for "no wish"
                c[kSlipWish + 1]++;
            }
            catch (Exception) { c[kSlipWish + 2]++; }
        }

        // ---- friendschat -------------------------------------------------------------------------------------------
        static List<string> SlipOffers(Dictionary<LongTermRelationshipTypes, Dictionary<bool, List<string>>> mood, LongTermRelationshipTypes group)
        {
            Dictionary<bool, List<string>> g; List<string> l;
            return mood.TryGetValue(group, out g) && g.TryGetValue(true, out l) ? l : null;
        }

        static void SlipChatSync(int[] c)
        {
            if (sSlipGaps == null)
            {
                Dictionary<ShortTermContextTypes, Dictionary<LongTermRelationshipTypes, Dictionary<bool, List<string>>>> all =
                    sSlipOffers.GetValue(null) as Dictionary<ShortTermContextTypes, Dictionary<LongTermRelationshipTypes, Dictionary<bool, List<string>>>>;
                Dictionary<LongTermRelationshipTypes, Dictionary<bool, List<string>>> ok;
                if (all == null || !all.TryGetValue(ShortTermContextTypes.Ok, out ok)) return;
                List<SlipGap> gaps = new List<SlipGap>();
                List<string> below = SlipOffers(ok, LongTermRelationshipTypes.Acquaintance), above = SlipOffers(ok, LongTermRelationshipTypes.GoodFriend);
                foreach (LongTermRelationshipTypes t in new LongTermRelationshipTypes[] { LongTermRelationshipTypes.Friend, LongTermRelationshipTypes.RomanticInterest })
                {
                    SlipGap g = new SlipGap(); g.List = SlipOffers(ok, t);
                    // Data in which these two may chat (another mod's) is left as it is.
                    if (below == null || above == null || g.List == null || g.List.Contains("Chat") || !below.Contains("Chat") || !above.Contains("Chat")) continue;
                    foreach (string s in above) if (below.Contains(s) && !g.List.Contains(s) && !g.Add.Contains(s)) g.Add.Add(s);
                    gaps.Add(g);
                }
                sSlipGaps = gaps;
                if (gaps.Count == 0) DiagLine("friendschat: no gap found, nothing changed");
            }
            if (sSlipGaps.Count == 0) return;
            bool on = ShortcutOn("friendschat");
            if (on == sSlipChatIn) { if (!on && c[kSlipChat] == 0) c[kSlipChat] += sSlipGaps.Count; return; }
            foreach (SlipGap g in sSlipGaps)
                foreach (string s in g.Add)
                    if (!on) g.List.Remove(s);
                    else if (!g.List.Contains(s)) g.List.Add(s);
            sSlipChatIn = on;
            c[kSlipChat + (on ? 1 : 0)] += sSlipGaps.Count;
            DiagLine("friendschat: " + (on ? "on" : "off") + ", " + sSlipGaps.Count + " lists, " + sSlipGaps[0].Add.Count + " socials");
        }
    }
}
