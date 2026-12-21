using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Socializing;

namespace Ts3Agent
{
    // Forced repros of the social reply fixes (docs/2023, ts3fixes SocialRules.cs).
    // socialruleties_force (repro socialruleties-force): EA's Conversation.FindMostSuitableRule reads rule lists whose
    // ties EA's unstable sort left in an accidental order.
    //   {op: "setup"}   picks two NPC Sims (not selectable, not in the active household) and remembers the counters.
    //   {op: "trigger"} calls EA's public Conversation.FindMostSuitableRule(actor, target, actor, interaction, null) (the call
    //                   LoveLetter makes) for interactions whose rule list has a priority tie: first the ones docs/2023 section 3
    //                   names, then any tied list, and stops at the first call that read a list the fix reorders.
    //   {op: "read"}    line "socialruleties force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    //                   BROKEN = the pick read a reorderable list in EA's order (would 21880); FIXED = in the defined order
    //                   (fixed 21881/21882).
    // socialdesiretarget_force (repro socialdesiretarget-force): SocialComponent keeps one desired social commodity per
    // Sim, computed for one target, and reuses it for every other target.
    //   {op: "setup"}   picks an NPC actor and two other NPC Sims (targets B and C).
    //   {op: "trigger"} EA's CalculateDesiredSocialCommodity(B) on the actor, then EA's GetDesiredSocialCommodity(C) (the read
    //                   SocialScore makes); the counters are taken around the Get(C) call only. Then EA's
    //                   CalculateDesiredSocialCommodity(C) shows the value C really gets.
    //   {op: "read"}    line "socialdesiretarget force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    //                   BROKEN = Get(C) returned the value computed for B (would 21884); FIXED = it was computed for C
    //                   (fixed 21885/21886).
    public static partial class Handlers
    {
        static void RegisterForceSocialRules()
        {
            Dispatcher.Register("socialruleties_force", ForceSocialRuleTies);
            Dispatcher.Register("socialdesiretarget_force", ForceSocialDesireTarget);
        }

        const int kSrfTiesWould = 21880, kSrfTiesNpc = 21881, kSrfTiesHh = 21882, kSrfTiesErr = 21883;
        const int kSrfDesWould = 21884, kSrfDesNpc = 21885, kSrfDesHh = 21886, kSrfDesErr = 21887;
        static readonly string[] kSrfNamed = { "Brag About Cheating", "Confess Cheating", "Show Off Features", "HandOutFlyer", "Hunt Collectable", "Hunt Collectable By Type" };

        static Sim sSrfA, sSrfB, sSrfC;
        static int[] sSrfBase, sSrfAfter;
        static string sSrfWhat;
        static int sSrfTried;

        static int[] SrfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kSrfDesErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool SrfNpc(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && !s.IsSelectable && s.SimDescription != null && s.SimDescription.IsHuman
                && s.SocialComponent != null && (s.Household == null || s.Household != Household.ActiveHousehold);
        }

        // count NPC Sims into a, b, c (distinct); throws when fewer than need
        static void SrfPick(int need, string who)
        {
            List<Sim> l = new List<Sim>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (SrfNpc(s)) { l.Add(s); if (l.Count == 3) break; }
            if (l.Count < need) throw new McpException(who + ": fewer than " + need + " NPC Sims in the world (found " + l.Count + ")");
            sSrfA = l[0]; sSrfB = l[1]; sSrfC = l.Count > 2 ? l[2] : null;
        }

        static object ForceSocialRuleTies(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                SrfPick(2, "socialruleties_force");
                sSrfBase = (int[])SrfCounters().Clone();
                sSrfAfter = null; sSrfWhat = null; sSrfTried = 0;
                Dictionary<string, object> r = Util.Obj();
                r["actor"] = sSrfA.FullName; r["target"] = sSrfB.FullName;
                return r;
            }
            if (sSrfA == null || sSrfBase == null) throw new McpException("socialruleties_force: run op setup first");
            if (op == "trigger")
            {
                List<string> names = new List<string>(kSrfNamed);
                FieldInfo dictF = typeof(SocialRuleLHS).GetField("sDictionary", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                IDictionary dict = dictF == null ? null : dictF.GetValue(null) as IDictionary;
                if (dict != null)
                    foreach (DictionaryEntry e in dict)
                    {
                        string k = e.Key as string;
                        List<SocialRuleLHS> l = e.Value as List<SocialRuleLHS>;
                        if (k == null || l == null || l.Count < 2 || names.Contains(k) || k == SocialRuleLHS.GeneralRule) continue;
                        bool tie = false;
                        for (int i = 1; i < l.Count && !tie; i++)
                            if (l[i] != null && l[i - 1] != null && l[i].SpecificityOverride == l[i - 1].SpecificityOverride) tie = true;
                        if (tie) names.Add(k);
                    }
                sSrfBase = (int[])SrfCounters().Clone();
                foreach (string n in names)
                {
                    List<SocialRuleLHS> l = SocialRuleLHS.Get(n);
                    if (l == null || l.Count < 2 || ActionData.Get(n) == null) continue;  // EA's loop indexes an empty list
                    if (++sSrfTried > 80) break;
                    try { Conversation.FindMostSuitableRule(sSrfA, sSrfB, sSrfA, n, null); }
                    catch (Exception) { }  // EA's IsSuitable on odd data; the hook ran before it
                    int[] c = SrfCounters();
                    if (c[kSrfTiesWould] + c[kSrfTiesNpc] + c[kSrfTiesHh] > sSrfBase[kSrfTiesWould] + sSrfBase[kSrfTiesNpc] + sSrfBase[kSrfTiesHh]) { sSrfWhat = n; break; }
                }
                sSrfAfter = (int[])SrfCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["interaction"] = sSrfWhat; t["tried"] = sSrfTried;
                return t;
            }
            if (op != "read") throw new McpException("socialruleties_force: op setup|trigger|read");
            if (sSrfAfter == null) throw new McpException("socialruleties_force: run op trigger before read");
            int would = sSrfAfter[kSrfTiesWould] - sSrfBase[kSrfTiesWould], npc = sSrfAfter[kSrfTiesNpc] - sSrfBase[kSrfTiesNpc];
            int hh = sSrfAfter[kSrfTiesHh] - sSrfBase[kSrfTiesHh], err = sSrfAfter[kSrfTiesErr] - sSrfBase[kSrfTiesErr];
            bool? on = ModOn("socialruleties");
            string verdict = err > 0 ? "NOBUG" : would > 0 && npc + hh == 0 ? "BROKEN" : npc + hh > 0 && would == 0 ? "FIXED" : "NOBUG";
            string first = "-";
            if (sSrfWhat != null) { List<SocialRuleLHS> l = SocialRuleLHS.Get(sSrfWhat); if (l != null && l.Count > 0 && l[0] != null) first = l[0].Index.ToString(); }
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "socialruleties force (switch " + (on == true ? "on" : "off") + "): " + sSrfA.FullName + " to " + sSrfB.FullName + ", EA's FindMostSuitableRule on '"
                + (sSrfWhat ?? "none") + "' (" + sSrfTried + " tied lists tried), first rule now index " + first + "; read in EA's tie order " + would
                + ", in the defined order " + (npc + hh) + ", errors " + err + "; verdict: " + verdict;
            res["would_21880"] = would; res["fixed_npc_21881"] = npc; res["fixed_hh_21882"] = hh; res["errors_21883"] = err;
            return res;
        }

        static string sSrfVb, sSrfVc, sSrfTc;

        static object ForceSocialDesireTarget(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                SrfPick(3, "socialdesiretarget_force");
                sSrfBase = (int[])SrfCounters().Clone();
                sSrfAfter = null; sSrfVb = sSrfVc = sSrfTc = null;
                Dictionary<string, object> r = Util.Obj();
                r["actor"] = sSrfA.FullName; r["b"] = sSrfB.FullName; r["c"] = sSrfC.FullName;
                return r;
            }
            if (sSrfA == null || sSrfC == null || sSrfBase == null) throw new McpException("socialdesiretarget_force: run op setup first");
            if (op == "trigger")
            {
                SocialComponent sc = sSrfA.SocialComponent;
                sc.CalculateDesiredSocialCommodity(sSrfB);  // computed for B; the fix's hook notes B as the target
                sSrfVb = sc.GetDesiredSocialCommodity(sSrfB).ToString();
                sSrfBase = (int[])SrfCounters().Clone();
                sSrfVc = sc.GetDesiredSocialCommodity(sSrfC).ToString();  // the read SocialScore makes for another partner
                sSrfAfter = (int[])SrfCounters().Clone();
                sc.CalculateDesiredSocialCommodity(sSrfC);
                sSrfTc = sc.GetDesiredSocialCommodity(sSrfC).ToString();
                Dictionary<string, object> t = Util.Obj();
                t["for_b"] = sSrfVb; t["read_for_c"] = sSrfVc; t["computed_for_c"] = sSrfTc;
                return t;
            }
            if (op != "read") throw new McpException("socialdesiretarget_force: op setup|trigger|read");
            if (sSrfAfter == null) throw new McpException("socialdesiretarget_force: run op trigger before read");
            int would = sSrfAfter[kSrfDesWould] - sSrfBase[kSrfDesWould], npc = sSrfAfter[kSrfDesNpc] - sSrfBase[kSrfDesNpc];
            int hh = sSrfAfter[kSrfDesHh] - sSrfBase[kSrfDesHh], err = sSrfAfter[kSrfDesErr] - sSrfBase[kSrfDesErr];
            bool? on = ModOn("socialdesiretarget");
            string verdict = err > 0 ? "NOBUG" : would > 0 && npc + hh == 0 ? "BROKEN" : npc + hh > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "socialdesiretarget force (switch " + (on == true ? "on" : "off") + "): " + sSrfA.FullName + " computed for " + sSrfB.FullName + " = " + sSrfVb
                + ", read for " + sSrfC.FullName + " = " + sSrfVc + ", EA's value for " + sSrfC.FullName + " = " + sSrfTc + "; value of the other Sim kept " + would
                + ", computed again " + (npc + hh) + ", errors " + err + "; verdict: " + verdict;
            res["would_21884"] = would; res["fixed_npc_21885"] = npc; res["fixed_hh_21886"] = hh; res["errors_21887"] = err;
            return res;
        }
    }
}
