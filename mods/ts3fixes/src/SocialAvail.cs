using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.Controller;

namespace Ts3Fixes
{
    // Social availability fixes (docs/2032). Four EA defects in which socials a pair is offered, each behind a base switch
    // (default on, never a household, selected or unknown-scope Sim) and an `...hh` switch (default on: each is an EA bug
    // and the fix keeps EA's own path) that widens it to those Sims. simler90's core has the same code [verified,
    // decompiled]. Rules: SocialAvailCore.cs, tools/selftest/socialavail. Nothing saved.
    //
    // Counters (PatchCounters, block 22600-22639): per fix would (the case seen with the base switch off at runtime: EA's
    // answer kept; the detection is read-only and runs the same way on and off), fixed (the fix acted) and errors.
    //   22600-22602 saaallgroups (would: an All-only group's lookup lacks Default candidates; errors include the table
    //   build), 22603-22605 akttfix, 22606-22608 juicedromance, 22609-22611 frankentopicbot; 22612-22639 spare.
    //
    // 1. saaallgroups: ActionAvailabilityData.ProcessRowInternal turns a "Gr All" row into all 17 relationship groups, so
    //    the key of every group exists; GetInternal falls back to Default only when the key is missing. EP10's four All
    //    rows (one social each in Ok, Friendly, Very Friendly, Flirty) leave e.g. Disliked or Distant Friend with that one
    //    social instead of Default's list. The groups that only All rows made are found once per session by reading EA's
    //    availability data again with EA's own grouping rules; for such a group the lookup returns EA's list for it and
    //    then Default's entries that are not in it (EA's GetInternal runs for both).
    // 2. akttfix: ActionData.Test tests "the target has the trait" and "the actor knows it" only when the actor lacks the
    //    trait, so an actor who has it may use the social on anyone (Applaud Vegetarianism on a meat eater). After EA's
    //    pass the target still has to have the trait.
    // 3. juicedromance: Juiced Kiss and Juiced Make Out are Friendly socials (EA's romance gate tests Amorous ones only)
    //    whose tests check relatedness and the buffs, so a teen and an adult can kiss. EA's CanHaveRomanceWith is added.
    // 4. frankentopicbot: Show Off Features, Talk About Oil Brands and Boast About Computing Power require a bot chip and
    //    keep the Frankenstein test, which no plumbot passes. For a plumbot actor of these three a failed Frankenstein
    //    test is a pass, then EA's own tail runs.
    // ActionData.Test is swapped once, by CallCensus's CcActionData (CallCensus.cs); fixes 2 and 4 ride on that hook.
    public static partial class Fixes
    {
        static int sSavErrors;  // of v0.3.6, used only by the kept released bodies
        static readonly FieldInfo sSavStcField = typeof(ActionAvailabilityData).GetField("sStcInteractions", kStaticAll);
        static readonly FieldInfo sSavTopicField = typeof(ActionAvailabilityData).GetField("sActiveTopicInteractions", kStaticAll);
        static Dictionary<object, ulong> sSavAllOnly;  // EA's group table (one STC or topic) -> its All-only groups, bit (int)group
        static bool sSavBuilt;
        static string sSavBuild = "not yet", sSavTable;
        static int sSavRows, sSavAllOnlyStc, sSavAllOnlyTopic;
        const int kSavAll = 22600, kSavAktt = 22603, kSavJuiced = 22606, kSavFranken = 22609;  // +0 would, +1 fixed, +2 errors
        static void SavInc(int slot) { PatchCounters()[slot]++; }

        static void ApplySocialAvail()
        {
            if (sSavStcField == null || sSavTopicField == null) AppliedLog().Add("saaallgroups: not found: ActionAvailabilityData.sStcInteractions / sActiveTopicInteractions");
            Type[] test = new Type[] { typeof(Sim), typeof(Sim), typeof(ActiveTopic), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() };
            Patch(typeof(ActionAvailabilityData), "GetInternal", new Type[] { typeof(Sim), typeof(Sim), typeof(LongTermRelationshipTypes), typeof(bool), typeof(ActiveTopic), typeof(bool),
                typeof(Dictionary<LongTermRelationshipTypes, Dictionary<bool, List<string>>>) }, typeof(SavGetHook), "GetHook", "GetOrig");
            Patch(typeof(SocialTest), "TestJuicedKiss", test, typeof(SavJuicedHook), "KissHook", "KissOrig");
            Patch(typeof(SocialTest), "TestJuicedMakeOut", test, typeof(SavJuicedHook), "MakeOutHook", "MakeOutOrig");
        }

        // ---- 1. saaallgroups ---------------------------------------------------------------------------------------
        // Instantiator, every world load (sim thread): EA parsed the table at startup, before any hook; build once.
        internal static void SocialAvailWorldLoad() { SavBuild(); }

        static void SavBuild()
        {
            if (sSavBuilt) return;
            sSavBuilt = true;
            try
            {
                Dictionary<ShortTermContextTypes, Dictionary<LongTermRelationshipTypes, Dictionary<bool, List<string>>>> stcs = sSavStcField == null ? null
                    : sSavStcField.GetValue(null) as Dictionary<ShortTermContextTypes, Dictionary<LongTermRelationshipTypes, Dictionary<bool, List<string>>>>;
                Dictionary<string, Dictionary<LongTermRelationshipTypes, Dictionary<bool, List<string>>>> topics = sSavTopicField == null ? null
                    : sSavTopicField.GetValue(null) as Dictionary<string, Dictionary<LongTermRelationshipTypes, Dictionary<bool, List<string>>>>;
                if (stcs == null) { sSavBuild = "no-table"; return; }
                XmlDbData x = XmlDbData.ReadData("SocializingActionAvailability");
                if (x == null || x.Tables == null) { sSavBuild = "no-data"; return; }
                Dictionary<object, List<int>[]> marks = new Dictionary<object, List<int>[]>();
                XmlDbTable t = null;
                if (x.Tables.TryGetValue("SAA", out t) && t != null) SavParse(t, false, stcs, topics, marks);
                t = null;
                if (x.Tables.TryGetValue("TAA", out t) && t != null) SavParse(t, true, stcs, topics, marks);
                int all = (int)LongTermRelationshipTypes.All, def = (int)LongTermRelationshipTypes.Default;
                Dictionary<object, ulong> map = new Dictionary<object, ulong>();
                foreach (KeyValuePair<object, List<int>[]> kv in marks)
                {
                    Dictionary<LongTermRelationshipTypes, Dictionary<bool, List<string>>> cats = (Dictionary<LongTermRelationshipTypes, Dictionary<bool, List<string>>>)kv.Key;
                    ulong only = 0UL;
                    int n = 0;
                    foreach (int g in kv.Value[0])
                        if (g >= 0 && g < 64 && SocialAvailCore.AllOnly(g, kv.Value[0], kv.Value[1], all, def) && cats.ContainsKey((LongTermRelationshipTypes)g)) { only |= 1UL << g; n++; }
                    if (n == 0) continue;
                    map[kv.Key] = only;
                    bool isStc = false;
                    foreach (Dictionary<LongTermRelationshipTypes, Dictionary<bool, List<string>>> d in stcs.Values) if (d == cats) isStc = true;
                    if (isStc) sSavAllOnlyStc += n; else sSavAllOnlyTopic += n;
                }
                sSavAllOnly = map;
                sSavBuild = "ok";
            }
            catch (ResetException) { throw; }
            catch (Exception e) { SavInc(kSavAll + 2); sSavBuild = "threw-" + e.GetType().Name; }
        }

        // EA's ProcessStcRow / ProcessActiveTopicRow and ProcessRowInternal, recording which groups each added action reached
        // and which groups a Gr cell named.
        static void SavParse(XmlDbTable t, bool topic, Dictionary<ShortTermContextTypes, Dictionary<LongTermRelationshipTypes, Dictionary<bool, List<string>>>> stcs,
            Dictionary<string, Dictionary<LongTermRelationshipTypes, Dictionary<bool, List<string>>>> topics, Dictionary<object, List<int>[]> marks)
        {
            SocialAvailCore.Grouping g = new SocialAvailCore.Grouping((int)LongTermRelationshipTypes.All);
            Dictionary<LongTermRelationshipTypes, Dictionary<bool, List<string>>> cur = null;
            foreach (XmlDbRow row in t.Rows)
            {
                sSavRows++;
                string cat = row.GetString("Cat");
                if (topic)
                {
                    if (!string.IsNullOrEmpty(cat)) { cur = null; if (topics != null) topics.TryGetValue(cat, out cur); }
                }
                else
                {
                    ShortTermContextTypes s = Relationship.GetStcEnumValue(cat);
                    if (s != ShortTermContextTypes.Undefined) { cur = null; stcs.TryGetValue(s, out cur); }
                }
                LongTermRelationshipTypes l = Relationship.GetLtrEnumValue(row.GetString("Gr"));
                g.Row(l != LongTermRelationshipTypes.Undefined, (int)l);
                bool added = SavAdds(row.GetString("FPA"));
                if (SavAdds(row.GetString("SPA"))) added = true;
                if (cur == null || !added) continue;
                List<int>[] m = null;
                if (!marks.TryGetValue(cur, out m) || m == null) { m = new List<int>[] { new List<int>(), new List<int>() }; marks[cur] = m; }
                g.Added(m[0], m[1]);
            }
        }

        // EA's tests in ProcessRowInternal and AddAction: the action is added when all three of its tables have it
        static bool SavAdds(string action)
        {
            return !string.IsNullOrEmpty(action) && ActionData.Get(action) != null && SocialRuleLHS.Get(action) != null && SocialRuleRHS.Get(action) != null;
        }

        static void SavMerge(Sim actor, Sim target, LongTermRelationshipTypes group, bool isActive, ActiveTopic topic, bool isAutonomous,
            Dictionary<LongTermRelationshipTypes, Dictionary<bool, List<string>>> cats, List<SocialInteractionCandidate> ea)
        {
            Dictionary<object, ulong> map = sSavAllOnly;
            ulong only = 0UL;
            int gi = (int)group;
            if (ea == null || cats == null || map == null || gi < 0 || gi >= 64 || !map.TryGetValue(cats, out only) || (only & (1UL << gi)) == 0 || !cats.ContainsKey(group)) return;
            bool on = ShortcutOn("saaallgroups");
            if (on && !SocialAvailCore.Applies(true, ShortcutOn("saaallgroupshh"), IsPlayerSim(actor) || IsPlayerSim(target))) return;
            // EA's lookup for Default (read-only, the same call on and off): the candidates the group's list lacks
            List<SocialInteractionCandidate> def = SavGetHook.GetOrig(actor, target, LongTermRelationshipTypes.Default, isActive, topic, isAutonomous, cats);
            if (def == null || def.Count == 0) return;
            List<string> seen = new List<string>();
            foreach (SocialInteractionCandidate c in ea) if (c != null) SocialAvailCore.NewName(seen, c.Name);
            List<SocialInteractionCandidate> add = new List<SocialInteractionCandidate>();
            foreach (SocialInteractionCandidate c in def) if (c != null && SocialAvailCore.NewName(seen, c.Name)) add.Add(c);
            if (add.Count == 0) return;
            if (!on) { SavInc(kSavAll); return; }  // would: EA's list for the group without Default's candidates
            ea.AddRange(add);
            SavInc(kSavAll + 1);
        }

        public class SavGetHook
        {
            public static List<SocialInteractionCandidate> GetHook(Sim actor, Sim target, LongTermRelationshipTypes group, bool isActive, ActiveTopic topic, bool isAutonomous,
                Dictionary<LongTermRelationshipTypes, Dictionary<bool, List<string>>> interactionCategories)
            {
                List<SocialInteractionCandidate> ea = GetOrig(actor, target, group, isActive, topic, isAutonomous, interactionCategories);
                try { SavMerge(actor, target, group, isActive, topic, isAutonomous, interactionCategories, ea); }
                catch (ResetException) { throw; }
                catch (Exception) { SavInc(kSavAll + 2); }
                return ea;
            }

            // GetHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public static List<SocialInteractionCandidate> GetHook_v036(Sim actor, Sim target, LongTermRelationshipTypes group, bool isActive, ActiveTopic topic, bool isAutonomous,
                Dictionary<LongTermRelationshipTypes, Dictionary<bool, List<string>>> interactionCategories)
            {
                List<SocialInteractionCandidate> ea = GetOrig(actor, target, group, isActive, topic, isAutonomous, interactionCategories);
                try { SavMerge(actor, target, group, isActive, topic, isAutonomous, interactionCategories, ea); } catch (Exception) { sSavErrors++; }
                return ea;
            }
            public static List<SocialInteractionCandidate> GetOrig(Sim actor, Sim target, LongTermRelationshipTypes group, bool isActive, ActiveTopic topic, bool isAutonomous,
                Dictionary<LongTermRelationshipTypes, Dictionary<bool, List<string>>> interactionCategories) { return null; } // receives ActionAvailabilityData.GetInternal's original body
        }

        // ---- 2. akttfix and 4. frankentopicbot: after EA's ActionData.Test (CallCensus.cs CcActionData.TestHook) -------
        static InteractionTestResult SavTestAfter(ActionData ad, Sim actor, Sim other, ActionData.ChecksToSkip skip, InteractionTestResult r)
        {
            if (ad == null || actor == null || other == null) return r;
            if (ad.ActorKnowsTargetHasTraitList != null && IUtil.IsPass(r))
            {
                try { return SavAktt(ad, actor, other, skip, r); }
                catch (ResetException) { throw; }
                catch (Exception) { SavInc(kSavAktt + 2); return r; }
            }
            if (r == InteractionTestResult.Social_AD_ProceduralTestFailed)
            {
                try { return SavFranken(ad, actor, other, r); }
                catch (ResetException) { throw; }
                catch (Exception) { SavInc(kSavFranken + 2); return r; }
            }
            return r;
        }

        static InteractionTestResult SavAktt(ActionData ad, Sim actor, Sim other, ActionData.ChecksToSkip skip, InteractionTestResult r)
        {
            if ((skip & ActionData.ChecksToSkip.ActorKnowTargetTrait) != 0 || actor.TraitManager == null || other.TraitManager == null) return r;
            foreach (TraitNames trait in ad.ActorKnowsTargetHasTraitList)
            {
                if (trait == TraitNames.Unknown || !SocialAvailCore.AkttFails(actor.TraitManager.HasElement(trait), other.TraitManager.HasElement(trait))) continue;
                if (!ShortcutOn("akttfix")) { SavInc(kSavAktt); return r; }  // would: EA's pass for a target without the trait
                if (!SocialAvailCore.Applies(true, ShortcutOn("akttfixhh"), IsPlayerSim(actor) || IsPlayerSim(other))) return r;
                SavInc(kSavAktt + 1);
                return InteractionTestResult.Social_AD_TargetMissingTrait;  // EA's answer for a target without the trait
            }
            return r;
        }

        static InteractionTestResult SavFranken(ActionData ad, Sim actor, Sim other, InteractionTestResult r)
        {
            MethodInfo pt = ad.ProceduralTest;
            if (pt == null || pt.Name != "TestFrankensteinTopic" || pt.DeclaringType != typeof(SocialTest)) return r;
            SimDescription a = actor.SimDescription, o = other.SimDescription;
            if (a == null || o == null || !SocialAvailCore.FrankenPass(a.IsFrankenstein, a.IsEP11Bot, SocialAvailCore.FrankenListed(ad.Key))) return r;
            if (!ShortcutOn("frankentopicbot")) { SavInc(kSavFranken); return r; }  // would: EA's failed Frankenstein test for a plumbot
            if (!SocialAvailCore.Applies(true, ShortcutOn("frankentopicbothh"), IsPlayerSim(actor) || IsPlayerSim(other))) return r;
            SavInc(kSavFranken + 1);
            // EA's tail after a passed procedural test (needsCustomTest was true, or the test would not have run)
            if (o.HasActiveRole && o.AssignedRole.TestForUserDirectedOnly() && ad.UserDirectedOnly) return InteractionTestResult.Social_AD_TargetHasActiveRole;
            return InteractionTestResult.Pass;
        }

        // ---- 3. juicedromance ----------------------------------------------------------------------------------------
        static bool SavJuiced(Sim actor, Sim target, bool ea)
        {
            if (!ea || actor == null || target == null || actor.SimDescription == null || target.SimDescription == null) return ea;
            bool want = SocialAvailCore.JuicedPass(ea, actor.CanHaveRomanceWith(target));
            if (want == ea) return ea;
            if (!ShortcutOn("juicedromance")) { SavInc(kSavJuiced); return ea; }  // would: EA's pass for a pair who cannot have romance
            if (!SocialAvailCore.Applies(true, ShortcutOn("juicedromancehh"), IsPlayerSim(actor) || IsPlayerSim(target))) return ea;
            SavInc(kSavJuiced + 1);
            return want;
        }

        public class SavJuicedHook
        {
            public static bool KissHook(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                bool ea = KissOrig(actor, target, topic, isAutonomous, ref greyedOutTooltipCallback);
                try { return SavJuiced(actor, target, ea); }
                catch (ResetException) { throw; }
                catch (Exception) { SavInc(kSavJuiced + 2); return ea; }
            }

            // KissHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public static bool KissHook_v036(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                bool ea = KissOrig(actor, target, topic, isAutonomous, ref greyedOutTooltipCallback);
                try { return SavJuiced(actor, target, ea); } catch (Exception) { sSavErrors++; return ea; }
            }
            public static bool KissOrig(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives SocialTest.TestJuicedKiss's original body

            public static bool MakeOutHook(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                bool ea = MakeOutOrig(actor, target, topic, isAutonomous, ref greyedOutTooltipCallback);
                try { return SavJuiced(actor, target, ea); }
                catch (ResetException) { throw; }
                catch (Exception) { SavInc(kSavJuiced + 2); return ea; }
            }

            // MakeOutHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public static bool MakeOutHook_v036(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                bool ea = MakeOutOrig(actor, target, topic, isAutonomous, ref greyedOutTooltipCallback);
                try { return SavJuiced(actor, target, ea); } catch (Exception) { sSavErrors++; return ea; }
            }
            public static bool MakeOutOrig(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives SocialTest.TestJuicedMakeOut's original body
        }

        // ---- check -------------------------------------------------------------------------------------------------
        static string SavSw(string name) { return (ShortcutOn(name) ? "1" : "0") + (ShortcutOn(name + "hh") ? "1" : "0"); }

        static int SavCount(Dictionary<LongTermRelationshipTypes, Dictionary<bool, List<string>>> cats, LongTermRelationshipTypes g)
        {
            Dictionary<bool, List<string>> d = null;
            List<string> l = null;
            return cats.TryGetValue(g, out d) && d != null && d.TryGetValue(true, out l) && l != null ? l.Count : 0;
        }

        // Per STC with All-only groups, read from EA's live table: group=its socials/Default's socials (active side), e.g.
        // ok:DistantFriend=3/45. Shows whether the All rows really cut those groups down in this game.
        static string SavTableLine()
        {
            Dictionary<ShortTermContextTypes, Dictionary<LongTermRelationshipTypes, Dictionary<bool, List<string>>>> stcs = sSavStcField == null ? null
                : sSavStcField.GetValue(null) as Dictionary<ShortTermContextTypes, Dictionary<LongTermRelationshipTypes, Dictionary<bool, List<string>>>>;
            Dictionary<object, ulong> map = sSavAllOnly;
            if (stcs == null || map == null) return "none";
            string s = "";
            foreach (KeyValuePair<ShortTermContextTypes, Dictionary<LongTermRelationshipTypes, Dictionary<bool, List<string>>>> kv in stcs)
            {
                ulong only = 0UL;
                if (kv.Value == null || !map.TryGetValue(kv.Value, out only)) continue;
                string part = "";
                for (int i = 0; i < 64; i++)
                {
                    if ((only & (1UL << i)) == 0) continue;
                    LongTermRelationshipTypes g = (LongTermRelationshipTypes)i;
                    part += (part.Length == 0 ? "" : ",") + g + "=" + SavCount(kv.Value, g) + "/" + SavCount(kv.Value, LongTermRelationshipTypes.Default);
                }
                s += (s.Length == 0 ? "" : ";") + kv.Key.ToString().ToLower() + ":" + part;
            }
            return s.Length == 0 ? "none" : s;
        }

        static readonly string[] sSavNames = { "saaallgroups", "akttfix", "juicedromance", "frankentopicbot" };
        static readonly int[] sSavBase = { kSavAll, kSavAktt, kSavJuiced, kSavFranken };

        // one fix's result line: "<sw> result (switch on|off): would <slot>=<n>, fixed <slot>=<n>, errors <slot>=<n>"
        static string SavResult(int i)
        {
            int[] c = PatchCounters();
            int b = sSavBase[i];
            return sSavNames[i] + " result (switch " + (ShortcutOn(sSavNames[i]) ? "on" : "off") + "): would " + b + "=" + c[b] + ", fixed " + (b + 1) + "=" + c[b + 1]
                + ", errors " + (b + 2) + "=" + c[b + 2];
        }

        // 'status': hooks in place (3 here, plus CallCensus's ActionData.Test hook), the table check (first call: the
        // groups only All rows made, with EA's counts), and per fix how often it acted this session (fixed counters);
        // errors summed over the fixes.
        // 'result' (or 'result <sw>'): one line per fix (or that fix's line), also written to ts3native.log.
        public static string SocialAvailCheck(string op)
        {
            if (op != null && op.StartsWith("result"))
            {
                string one = op.Length > 7 ? op.Substring(7).Trim() : "";
                System.Text.StringBuilder sb = new System.Text.StringBuilder();
                for (int i = 0; i < sSavNames.Length; i++)
                {
                    if (one.Length > 0 && one != sSavNames[i]) continue;
                    string line = SavResult(i);
                    DiagLine(line);
                    if (sb.Length > 0) sb.Append(" | ");
                    sb.Append(line);
                }
                return sb.Length == 0 ? "socialavail: result <" + string.Join("|", sSavNames) + ">" : sb.ToString();
            }
            if (op != "status") return "socialavail <status|result [sw]>";
            SavBuild();
            int[] k = PatchCounters();
            int errors = 0;
            for (int i = 0; i < sSavBase.Length; i++) errors += k[sSavBase[i] + 2];
            if (sSavTable == null && sSavAllOnly != null) sSavTable = SavTableLine();
            int hooks = EpSwapCount(typeof(SavGetHook)) + EpSwapCount(typeof(SavJuicedHook)) + EpSwapCount(typeof(CcActionData));
            return "socialavail: status hooks=" + hooks + "/4 build=" + sSavBuild + " rows=" + sSavRows + " allonly=" + sSavAllOnlyStc + " topic-allonly=" + sSavAllOnlyTopic
                + " table=" + (sSavTable ?? "none") + " saaallgroups=" + k[kSavAll + 1] + " akttfix=" + k[kSavAktt + 1] + " juicedromance=" + k[kSavJuiced + 1]
                + " frankentopicbot=" + k[kSavFranken + 1] + " errors=" + errors
                + " switches=" + SavSw("saaallgroups") + SavSw("akttfix") + SavSw("juicedromance") + SavSw("frankentopicbot");
        }
    }
}
