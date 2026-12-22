using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // decayboarding_force (repro decayboarding-force, docs/3005): EA's midnight decay spares a Sim at boarding school only
    // when it is the higher-id side of a pair.
    //   {op: "setup"} picks a pair EA's step decays (owner = lower id, an NPC outside the active household; partner from the
    //                 active household first, for the full decay rate; liking above 0, state older than EA's hold time, no
    //                 Long Distance Friend, no super-friendly charisma, not a genie-wish pair) and puts the owner at boarding
    //                 school for the test (a BoardingSchoolInfo with a school type, no alarm; "undo" puts back what was there).
    //                 The liking and the counters are taken here. The decay itself is fired by Fixes.EaSpreadNow("decay").
    //   {op: "read"}  line "decayboarding force (switch off|on, easpreaddecay off|on): ...; verdict: BROKEN|FIXED|NOBUG|NOTRUN"
    //                 BROKEN = the pair's liking moved and would 31640 rose; FIXED = it did not move and fixed 31641 rose;
    //                 NOTRUN = no decay pass of that path finished since setup (EA's: 31643, ours: 189).
    //   {op: "undo"}  the owner's boarding-school state put back.
    public static partial class Handlers
    {
        static void RegisterForceDecayBoarding() { Dispatcher.Register("decayboarding_force", ForceDecayBoarding); }

        static SimDescription sDbfOwner, sDbfPartner;
        static Relationship sDbfRel;
        static BoardingSchool.BoardingSchoolInfo sDbfOldInfo;
        static BoardingSchool.BoardingSchoolTypes sDbfOldType;
        static bool sDbfEnrolled;
        static float sDbfLiking;
        static int[] sDbfBase;
        const int kDbfWould = 31640, kDbfFixed = 31641, kDbfErr = 31642, kDbfEaRuns = 31643, kDbfOurPasses = 189;

        static int[] DbfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kDbfEaRuns) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool DbfSuper(SimDescription d)
        {
            Charisma k = d.SkillManager == null ? null : d.SkillManager.GetSkill<Charisma>(SkillNames.Charisma);
            return k != null && k.IsSuperFriendly();
        }

        static bool DbfPlain(SimDescription d)
        {
            return d != null && d.IsHuman && d.TraitManager != null && !d.TraitManager.HasElement(TraitNames.LongDistanceFriend)
                && !d.IsEnrolledInBoardingSchool() && !DbfSuper(d);
        }

        static object ForceDecayBoarding(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sDbfEnrolled; DbfUndo(); Dictionary<string, object> u = Util.Obj(); u["restored"] = had; return u; }
            if (op == "setup")
            {
                DbfUndo();
                FieldInfo genie = typeof(Relationship).GetField("mIsGenieWishRelationship", BindingFlags.Instance | BindingFlags.NonPublic);
                if (genie == null) throw new McpException("decayboarding_force: Relationship.mIsGenieWishRelationship not found");
                sDbfRel = null;
                for (int pass = 0; pass < 2 && sDbfRel == null; pass++)  // pass 0: partner in the active household
                {
                    foreach (KeyValuePair<SimDescription, Dictionary<SimDescription, Relationship>> kv in Relationship.sAllRelationships)
                    {
                        SimDescription o = kv.Key;
                        if (!DbfPlain(o) || o.Household == null || o.Household == Household.ActiveHousehold || kv.Value == null) continue;
                        foreach (KeyValuePair<SimDescription, Relationship> p in kv.Value)
                        {
                            SimDescription q = p.Key;
                            Relationship r = p.Value;
                            if (r == null || q == null || o.SimDescriptionId >= q.SimDescriptionId || !DbfPlain(q) || (bool)genie.GetValue(r)) continue;
                            if (pass == 0 && q.Household != Household.ActiveHousehold) continue;
                            if (r.LTR.Liking <= 1f || SimClock.ElapsedTime(TimeUnit.Hours, r.LTR.WhenStateStarted) < SocialComponent.MinHoursToHoldRelationshipState + 1f) continue;
                            sDbfOwner = o; sDbfPartner = q; sDbfRel = r; break;
                        }
                        if (sDbfRel != null) break;
                    }
                }
                if (sDbfRel == null) throw new McpException("decayboarding_force: no pair EA's decay steps (NPC owner of lower id, liking above 0, state older than the hold time)");
                sDbfOldInfo = sDbfOwner.BoardingSchool;
                sDbfOldType = sDbfOldInfo != null ? sDbfOldInfo.CurrentSchoolType : BoardingSchool.BoardingSchoolTypes.None;
                if (sDbfOwner.BoardingSchool == null) sDbfOwner.BoardingSchool = new BoardingSchool.BoardingSchoolInfo(sDbfOwner, BoardingSchool.BoardingSchoolTypes.Prep);
                sDbfOwner.BoardingSchool.CurrentSchoolType = BoardingSchool.BoardingSchoolTypes.Prep;
                sDbfEnrolled = true;
                if (!sDbfOwner.IsEnrolledInBoardingSchool()) { DbfUndo(); throw new McpException("decayboarding_force: the owner does not read as enrolled"); }
                sDbfLiking = sDbfRel.LTR.Liking;
                sDbfBase = (int[])DbfCounters().Clone();
                Dictionary<string, object> s = Util.Obj();
                s["owner"] = sDbfOwner.FullName; s["owner_id_lower"] = true; s["partner"] = sDbfPartner.FullName;
                s["partner_active_household"] = sDbfPartner.Household == Household.ActiveHousehold; s["liking"] = sDbfLiking; s["ltr"] = sDbfRel.LTR.CurrentLTR.ToString();
                return s;
            }
            if (op != "read") throw new McpException("decayboarding_force: op setup|read|undo");
            if (sDbfRel == null || sDbfBase == null) throw new McpException("decayboarding_force: run op setup first");
            int[] c = DbfCounters();
            int would = c[kDbfWould] - sDbfBase[kDbfWould], fix = c[kDbfFixed] - sDbfBase[kDbfFixed], err = c[kDbfErr] - sDbfBase[kDbfErr];
            bool ours = ModOn("easpreaddecay") == true;
            int ran = ours ? c[kDbfOurPasses] - sDbfBase[kDbfOurPasses] : c[kDbfEaRuns] - sDbfBase[kDbfEaRuns];
            float now = sDbfRel.LTR.Liking;
            bool moved = now != sDbfLiking;
            string verdict = ran <= 0 ? "NOTRUN" : err > 0 ? "NOBUG" : moved && would > 0 && fix == 0 ? "BROKEN" : !moved && fix > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "decayboarding force (switch " + (ModOn("decayboarding") == true ? "on" : "off") + ", easpreaddecay " + (ours ? "on" : "off") + "): owner "
                + sDbfOwner.FullName + " at boarding school, partner " + sDbfPartner.FullName + ": liking " + sDbfLiking.ToString("0.0000") + " -> " + now.ToString("0.0000")
                + ", decay passes " + ran + "; owner-side pairs decayed " + would + ", skipped " + fix + ", errors " + err + "; verdict: " + verdict;
            res["would_31640"] = would; res["fixed_31641"] = fix; res["errors_31642"] = err; res["liking_moved"] = moved;
            return res;
        }

        static void DbfUndo()
        {
            if (!sDbfEnrolled) return;
            try
            {
                if (sDbfOldInfo == null) sDbfOwner.BoardingSchool = null;
                else { sDbfOwner.BoardingSchool = sDbfOldInfo; sDbfOldInfo.CurrentSchoolType = sDbfOldType; }
            }
            catch (Exception) { }
            sDbfEnrolled = false;
            sDbfOldInfo = null;
        }
    }
}
