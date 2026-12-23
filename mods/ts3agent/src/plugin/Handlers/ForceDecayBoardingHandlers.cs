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

        static SimDescription sDbfqOwner, sDbfqPartner;
        static Relationship sDbfqRel;
        static BoardingSchool.BoardingSchoolInfo sDbfqOldInfo;
        static BoardingSchool.BoardingSchoolTypes sDbfqOldType;
        static bool sDbfqEnrolled;
        static float sDbfqLiking;
        static int[] sDbfqBase;
        const int kDbfqWould = 31640, kDbfqFixed = 31641, kDbfqErr = 31642, kDbfqEaRuns = 31643, kDbfqOurPasses = 189;

        static int[] DbfqCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kDbfqEaRuns) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool DbfqSuper(SimDescription d)
        {
            Charisma k = d.SkillManager == null ? null : d.SkillManager.GetSkill<Charisma>(SkillNames.Charisma);
            return k != null && k.IsSuperFriendly();
        }

        static bool DbfqPlain(SimDescription d)
        {
            return d != null && d.IsHuman && d.TraitManager != null && !d.TraitManager.HasElement(TraitNames.LongDistanceFriend)
                && !d.IsEnrolledInBoardingSchool() && !DbfqSuper(d);
        }

        static object ForceDecayBoarding(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sDbfqEnrolled; DbfqUndo(); Dictionary<string, object> u = Util.Obj(); u["restored"] = had; return u; }
            if (op == "setup")
            {
                DbfqUndo();
                FieldInfo genie = typeof(Relationship).GetField("mIsGenieWishRelationship", BindingFlags.Instance | BindingFlags.NonPublic);
                if (genie == null) throw new McpException("decayboarding_force: Relationship.mIsGenieWishRelationship not found");
                sDbfqRel = null;
                for (int pass = 0; pass < 2 && sDbfqRel == null; pass++)  // pass 0: partner in the active household
                {
                    foreach (KeyValuePair<SimDescription, Dictionary<SimDescription, Relationship>> kv in Relationship.sAllRelationships)
                    {
                        SimDescription o = kv.Key;
                        if (!DbfqPlain(o) || o.Household == null || o.Household == Household.ActiveHousehold || kv.Value == null) continue;
                        foreach (KeyValuePair<SimDescription, Relationship> p in kv.Value)
                        {
                            SimDescription q = p.Key;
                            Relationship r = p.Value;
                            if (r == null || q == null || o.SimDescriptionId >= q.SimDescriptionId || !DbfqPlain(q) || (bool)genie.GetValue(r)) continue;
                            if (pass == 0 && q.Household != Household.ActiveHousehold) continue;
                            if (r.LTR.Liking <= 1f || SimClock.ElapsedTime(TimeUnit.Hours, r.LTR.WhenStateStarted) < SocialComponent.MinHoursToHoldRelationshipState + 1f) continue;
                            sDbfqOwner = o; sDbfqPartner = q; sDbfqRel = r; break;
                        }
                        if (sDbfqRel != null) break;
                    }
                }
                if (sDbfqRel == null) throw new McpException("decayboarding_force: no pair EA's decay steps (NPC owner of lower id, liking above 0, state older than the hold time)");
                sDbfqOldInfo = sDbfqOwner.BoardingSchool;
                sDbfqOldType = sDbfqOldInfo != null ? sDbfqOldInfo.CurrentSchoolType : BoardingSchool.BoardingSchoolTypes.None;
                if (sDbfqOwner.BoardingSchool == null) sDbfqOwner.BoardingSchool = new BoardingSchool.BoardingSchoolInfo(sDbfqOwner, BoardingSchool.BoardingSchoolTypes.Prep);
                sDbfqOwner.BoardingSchool.CurrentSchoolType = BoardingSchool.BoardingSchoolTypes.Prep;
                sDbfqEnrolled = true;
                if (!sDbfqOwner.IsEnrolledInBoardingSchool()) { DbfqUndo(); throw new McpException("decayboarding_force: the owner does not read as enrolled"); }
                sDbfqLiking = sDbfqRel.LTR.Liking;
                sDbfqBase = (int[])DbfqCounters().Clone();
                Dictionary<string, object> s = Util.Obj();
                s["owner"] = sDbfqOwner.FullName; s["owner_id_lower"] = true; s["partner"] = sDbfqPartner.FullName;
                s["partner_active_household"] = sDbfqPartner.Household == Household.ActiveHousehold; s["liking"] = sDbfqLiking; s["ltr"] = sDbfqRel.LTR.CurrentLTR.ToString();
                return s;
            }
            if (op != "read") throw new McpException("decayboarding_force: op setup|read|undo");
            if (sDbfqRel == null || sDbfqBase == null) throw new McpException("decayboarding_force: run op setup first");
            int[] c = DbfqCounters();
            int would = c[kDbfqWould] - sDbfqBase[kDbfqWould], fix = c[kDbfqFixed] - sDbfqBase[kDbfqFixed], err = c[kDbfqErr] - sDbfqBase[kDbfqErr];
            bool ours = ModOn("easpreaddecay") == true;
            int ran = ours ? c[kDbfqOurPasses] - sDbfqBase[kDbfqOurPasses] : c[kDbfqEaRuns] - sDbfqBase[kDbfqEaRuns];
            float now = sDbfqRel.LTR.Liking;
            bool moved = now != sDbfqLiking;
            string verdict = ran <= 0 ? "NOTRUN" : err > 0 ? "NOBUG" : moved && would > 0 && fix == 0 ? "BROKEN" : !moved && fix > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "decayboarding force (switch " + (ModOn("decayboarding") == true ? "on" : "off") + ", easpreaddecay " + (ours ? "on" : "off") + "): owner "
                + sDbfqOwner.FullName + " at boarding school, partner " + sDbfqPartner.FullName + ": liking " + sDbfqLiking.ToString("0.0000") + " -> " + now.ToString("0.0000")
                + ", decay passes " + ran + "; owner-side pairs decayed " + would + ", skipped " + fix + ", errors " + err + "; verdict: " + verdict;
            res["would_31640"] = would; res["fixed_31641"] = fix; res["errors_31642"] = err; res["liking_moved"] = moved;
            return res;
        }

        static void DbfqUndo()
        {
            if (!sDbfqEnrolled) return;
            try
            {
                if (sDbfqOldInfo == null) sDbfqOwner.BoardingSchool = null;
                else { sDbfqOwner.BoardingSchool = sDbfqOldInfo; sDbfqOldInfo.CurrentSchoolType = sDbfqOldType; }
            }
            catch (Exception) { }
            sDbfqEnrolled = false;
            sDbfqOldInfo = null;
        }
    }
}
