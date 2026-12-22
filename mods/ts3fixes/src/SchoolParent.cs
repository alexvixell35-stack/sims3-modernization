using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // School and parenting fixes (docs/2046). Six EA defects, each behind a base switch (default on, never a household,
    // selected or unknown-scope Sim) and an `...hh` switch (default on: each is an EA bug and the fix keeps EA's own path)
    // that widens it to those Sims. simler90's core has the same code in every place [verified, decompiled]. Rules:
    // SchoolParentCore.cs, tools/selftest/schoolparent. Nothing saved. Counters (PatchCounters, block 23240-23279; would =
    // the bug case seen with the switch or hh twin off and EA's code run, every detection read-only and the same on and off):
    // [23240] boardingtraitswap would (offensive trait on, slots full, EA's list empty) [23241] fixed (swap made) [23242]
    // errors [23243] put back; [23244] forgivedecay would [23245] fixed [23246] errors; [23247] recitalreoffer would (EA
    // offers an offered recital again) [23248] fixed (re-offer skipped) [23249] errors; [23250] playdatepair would (child
    // check answer differs from EA's) [23251] fixed [23252] errors [23253] copy runs past the roll [23254] pet "children"
    // skipped [23255] pet child would (off); [23256] schoolwarnreset would [23257] failing flag re-armed [23258] honor-roll
    // flag re-armed [23259] errors; [23260] dreammanagerfirst would [23261] fixed [23262] errors; 23263-23279 spare.
    // SchoolParentCheck status / result <switch> reads them.
    //
    // 1. boardingtraitswap: BoardingSchoolInfo.AlarmCallbackSchoolUpdates filters the school traits with CanAddTrait while
    //    the offensive trait is still on the Sim: a child (3) or teen (4) with every slot full gets an empty list and is
    //    never changed. The hook runs EA's trait step with the removal first (EA's chance, cap and put-back), then EA's
    //    method with its trait chance at 0 for that call, so EA's skill steps run as they are.
    // 2. forgivedecay: Punishment.ForgiveSim takes kTroublePointsRemoved... (50) off, then ClearPunishment sets the decay
    //    stamp to tick 0; the next GetTroublePoints decays 12 a day since tick 0 and the points left are gone. After EA's
    //    method the stamp is set to now when points are left.
    // 3. recitalreoffer: AfterschoolActivity.CheckForSpecialEvent offers a child the recital again after every school day
    //    once the skill is maxed or the age-up is near: the child branches never test HasHadRecitalOffered (the teen path
    //    does), and a rejected recital is only written to the rejected history, which AddOpportunityNow does not read.
    //    For a child with an offered recital, EA's method is run as a copy with that test added.
    // 4. playdatepair: PlayDateManager.OnDailyPlayDateCheckAlarm's second branch (the parents like each other) checks our
    //    child against the other PARENT; the other child is never checked. The alarm runs as a copy of EA's method with
    //    the check on the other child (EA's own rule: no relationship, or liking at the threshold). The first branch
    //    (the children like each other) tests only `.Child`, which a puppy, kitten or foal also is: the copy keeps it to
    //    human children, so a pet and its pet parent are never paired as the "child" and the visiting "parent".
    //    Both branches leave out every special household (EA's Household.IsSpecialHousehold: service, tourists, earlier
    //    travellers, pets, aliens, mermaids, descendants, servobots), EA only the service one: those have no home a child
    //    comes over from. The copy runs on EA's body and on the gameplay core mod's (docs/11900), which asks the same; on any
    //    other body it stands down.
    // 5. schoolwarnreset: School.RegularWorkDayEndAlarmHandler sets mReceivedFailingWarning / mReceivedHonorRollTNS and
    //    nothing clears them: the failing notice (and the parents' Worry About Grades topic) and the honor-roll notice come
    //    once per school. After EA's handler a flag is cleared once EA's own test for it no longer holds.
    // 6. dreammanagerfirst: SleepDreamManager.GetSleepDreamManagerForSim makes the manager but returns the old local (null)
    //    on the first call. The hook returns the manager EA just made.
    public static partial class Fixes
    {
        static readonly FieldInfo sScpBsChance = typeof(BoardingSchool.BoardingSchoolInfo).GetField("kDailyChanceTraitChange", kStaticAll);
        static readonly FieldInfo sScpBsGained = typeof(BoardingSchool.BoardingSchoolInfo).GetField("mTraitsGained", kInstAll);
        static readonly MethodInfo sScpBsLost = typeof(BoardingSchool.BoardingSchoolInfo).GetMethod("AddTraitLost", kInstAll, null, new Type[] { typeof(TraitNames) }, null);
        static readonly FieldInfo sScpTrouble = typeof(Punishment).GetField("mTroublePoints", kInstAll);
        static readonly FieldInfo sScpDecayAt = typeof(Punishment).GetField("mLastTimeDecayedTroublePoints", kInstAll);
        static readonly FieldInfo sScpRecitalFlag = typeof(AfterschoolActivity).GetField("HasHadRecitalOffered", kInstAll);
        static readonly FieldInfo sScpAuditionFlag = typeof(AfterschoolActivity).GetField("HasHadAuditionOffered", kInstAll);
        static readonly MethodInfo sScpPdRemove = typeof(PlayDateManager).GetMethod("RemoveDailyPlayDateCheckAlarm", kStaticAll, null, Type.EmptyTypes, null);
        static readonly MethodInfo sScpPdNext = typeof(PlayDateManager).GetMethod("SetPlayDateAlarmForNextNonWeekday", kStaticAll, null, Type.EmptyTypes, null);
        static readonly FieldInfo sScpPdLot = typeof(PlayDateManager).GetField("mPlayDateLot", kStaticAll);
        static readonly FieldInfo sScpPdVisitors = typeof(PlayDateManager).GetField("mPlayDateVisitors", kStaticAll);
        static readonly FieldInfo sScpFailWarned = typeof(School).GetField("mReceivedFailingWarning", kInstAll);
        static readonly FieldInfo sScpHonorShown = typeof(School).GetField("mReceivedHonorRollTNS", kInstAll);
        const int kScpBsWould = 23240, kScpBsFixed = 23241, kScpBsErr = 23242, kScpBsBack = 23243, kScpFgWould = 23244, kScpFgFixed = 23245,
            kScpFgErr = 23246, kScpRcWould = 23247, kScpRcFixed = 23248, kScpRcErr = 23249, kScpPdWould = 23250, kScpPdFixed = 23251,
            kScpPdErr = 23252, kScpPdRuns = 23253, kScpPdPet = 23254, kScpPdPetWould = 23255, kScpWrWould = 23256, kScpWrFail = 23257,
            kScpWrHonor = 23258, kScpWrErr = 23259, kScpDrWould = 23260, kScpDrFixed = 23261, kScpDrErr = 23262;

        static void ApplySchoolParent()
        {
            string bs = (sScpBsChance == null ? " kDailyChanceTraitChange" : "") + (sScpBsGained == null ? " mTraitsGained" : "") + (sScpBsLost == null ? " AddTraitLost" : "");
            if (bs.Length != 0) AppliedLog().Add("boardingtraitswap: not found: BoardingSchoolInfo" + bs + " (EA's method runs)");
            if (sScpTrouble == null || sScpDecayAt == null) AppliedLog().Add("forgivedecay: not found: Punishment.mTroublePoints / mLastTimeDecayedTroublePoints");
            if (sScpRecitalFlag == null || sScpAuditionFlag == null) AppliedLog().Add("recitalreoffer: not found: AfterschoolActivity.HasHadRecitalOffered / HasHadAuditionOffered (EA's method runs)");
            if (sScpPdRemove == null || sScpPdNext == null || sScpPdLot == null || sScpPdVisitors == null) AppliedLog().Add("playdatepair: not found: PlayDateManager alarm helpers / statics (EA's method runs)");
            if (sScpFailWarned == null || sScpHonorShown == null) AppliedLog().Add("schoolwarnreset: not found: School.mReceivedFailingWarning / mReceivedHonorRollTNS");
            Patch(typeof(BoardingSchool.BoardingSchoolInfo), "AlarmCallbackSchoolUpdates", Type.EmptyTypes, typeof(ScpBoardingHook), "UpdatesHook", "UpdatesOrig");
            Patch(typeof(Punishment), "ForgiveSim", new Type[] { typeof(Sim), typeof(float) }, typeof(ScpForgiveHook), "ForgiveHook", "ForgiveOrig");
            Patch(typeof(AfterschoolActivity), "CheckForSpecialEvent", new Type[] { typeof(Sim) }, typeof(ScpRecitalHook), "RecitalHook", "RecitalOrig");
            sScpPdBody = BodyOwner(typeof(PlayDateManager), "OnDailyPlayDateCheckAlarm", Type.EmptyTypes);
            Patch(typeof(PlayDateManager), "OnDailyPlayDateCheckAlarm", Type.EmptyTypes, typeof(ScpPlayDateHook), "AlarmHook", "AlarmOrig");
            Patch(typeof(School), "RegularWorkDayEndAlarmHandler", Type.EmptyTypes, typeof(ScpWarnHook), "EndHook", "EndOrig");
            Patch(typeof(SleepDreamManager), "GetSleepDreamManagerForSim", new Type[] { typeof(Sim) }, typeof(ScpDreamHook), "DreamHook", "DreamOrig");
        }

        // ---- 1. boardingtraitswap ----------------------------------------------------------------------------------
        // Read-only. Switch or hh twin off: counts would when EA's trait step cannot swap (an offensive trait on, under the
        // cap, slots full and no school trait addable while it is on), then EA's method runs.
        static bool ScpBoardingOwns(BoardingSchool.BoardingSchoolInfo info)
        {
            if (info == null || sScpBsChance == null || sScpBsGained == null || sScpBsLost == null) return false;
            if (BoardingSchool.BoardingSchoolData.sBoardingSchoolDataList == null) return false;
            SimDescription sd = SimDescription.Find(info.StudentID);
            BoardingSchool.BoardingSchoolData data = null;
            if (sd == null || sd.TraitManager == null || !BoardingSchool.BoardingSchoolData.sBoardingSchoolDataList.TryGetValue(info.CurrentSchoolType, out data) || data == null) return false;  // EA returns at once
            if (SchoolParentCore.Applies(ShortcutOn("boardingtraitswap"), ShortcutOn("boardingtraitswaphh"), IsPlayerDesc(sd))) return true;
            if (ScpBoardingStuck(info, sd, data)) PatchCounters()[kScpBsWould]++;
            return false;
        }

        public static bool ScpBoardingStuck(BoardingSchool.BoardingSchoolInfo info, SimDescription sd, BoardingSchool.BoardingSchoolData data)
        {
            bool offensive = false;
            foreach (TraitNames t in data.OffensiveTraits)
            {
                if (sd.HasTrait((ulong)t)) { offensive = true; break; }
            }
            if (!offensive || sd.TraitManager.CountVisibleTraits() < sd.TraitManager.NumTraitsForAge()) return false;
            List<TraitNames> gained = sScpBsGained.GetValue(info) as List<TraitNames>;
            if (!SchoolParentCore.BoardingUnderCap(gained == null, gained == null ? 0 : gained.Count, sd.Child ? data.MaxTraitsReplacedChild : data.MaxTraitsReplacedTeen)) return false;
            foreach (TraitNames t in data.SchoolTraits)
            {
                if (sd.TraitManager.CanAddTrait((ulong)t)) return false;
            }
            return true;
        }

        // EA's trait step (BoardingSchool.cs:177-199) with the offensive trait taken off before the school traits are filtered.
        static void ScpBoardingStep(BoardingSchool.BoardingSchoolInfo info, int chance)
        {
            SimDescription sd = SimDescription.Find(info.StudentID);
            BoardingSchool.BoardingSchoolData data = null;
            if (sd == null || !BoardingSchool.BoardingSchoolData.sBoardingSchoolDataList.TryGetValue(info.CurrentSchoolType, out data) || data == null) return;
            List<TraitNames> offensive = new List<TraitNames>();
            foreach (TraitNames t in data.OffensiveTraits)
            {
                if (sd.HasTrait((ulong)t)) offensive.Add(t);
            }
            int cap = sd.Child ? data.MaxTraitsReplacedChild : data.MaxTraitsReplacedTeen;
            List<TraitNames> gained = sScpBsGained.GetValue(info) as List<TraitNames>;
            if (!SchoolParentCore.BoardingUnderCap(gained == null, gained == null ? 0 : gained.Count, cap) || !RandomUtil.RandomChance(chance)) return;
            if (offensive.Count == 0) return;
            TraitNames removed = RandomUtil.GetRandomObjectFromList(offensive);
            sd.TraitManager.RemoveElement(removed);
            bool putBack = true;
            TraitNames pick = removed;
            try
            {
                List<TraitNames> candidates = new List<TraitNames>(data.SchoolTraits);
                foreach (TraitNames t in data.SchoolTraits)
                {
                    if (!sd.TraitManager.CanAddTrait((ulong)t)) candidates.Remove(t);
                }
                bool added = false;
                if (candidates.Count > 0)
                {
                    pick = RandomUtil.GetRandomObjectFromList(candidates);
                    added = sd.TraitManager.AddElement(pick);
                }
                putBack = SchoolParentCore.BoardingPutBack(candidates.Count, added);
            }
            finally
            {
                if (putBack) { sd.TraitManager.AddElement(removed); PatchCounters()[kScpBsBack]++; }  // EA's else branch (also after an exception)
            }
            if (putBack) return;
            info.AddTraitGained(pick);
            sScpBsLost.Invoke(info, new object[] { removed });
            PatchCounters()[kScpBsFixed]++;
        }

        public class ScpBoardingHook
        {
            public void UpdatesHook()
            {
                BoardingSchool.BoardingSchoolInfo info = (BoardingSchool.BoardingSchoolInfo)(object)this;
                bool own = false;
                int chance = 0;
                try { own = ScpBoardingOwns(info); if (own) chance = (int)sScpBsChance.GetValue(null); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kScpBsErr]++; own = false; }
                if (!own) { UpdatesOrig(); return; }
                try { ScpBoardingStep(info, chance); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kScpBsErr]++; }
                try { sScpBsChance.SetValue(null, 0); UpdatesOrig(); }  // EA's trait step ran above; its skill steps run here
                finally { sScpBsChance.SetValue(null, chance); }
            }
            public void UpdatesOrig() { } // receives BoardingSchool.BoardingSchoolInfo.AlarmCallbackSchoolUpdates's original header
        }

        // ---- 2. forgivedecay ---------------------------------------------------------------------------------------
        static void ScpForgiveAfter(Sim actor)
        {
            if (actor == null || sScpTrouble == null || sScpDecayAt == null) return;
            Punishment p = actor.Punishment;  // not GetPunishmentManagerFromSim: never make one
            if (p == null) return;
            float left = (float)sScpTrouble.GetValue(p);
            DateAndTime at = (DateAndTime)sScpDecayAt.GetValue(p);
            if (!SchoolParentCore.ForgiveStamp(left, at.Ticks)) return;
            if (!SchoolParentCore.Applies(ShortcutOn("forgivedecay"), ShortcutOn("forgivedecayhh"), IsPlayerSim(actor))) { PatchCounters()[kScpFgWould]++; return; }  // read-only up to here
            sScpDecayAt.SetValue(p, SimClock.CurrentTime());  // the stamp ApplyTroublePoints had just set, before ClearPunishment's 0
            PatchCounters()[kScpFgFixed]++;
        }

        public class ScpForgiveHook
        {
            public static void ForgiveHook(Sim actor, float pointsToRemove)
            {
                ForgiveOrig(actor, pointsToRemove);
                try { ScpForgiveAfter(actor); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kScpFgErr]++; }
            }
            public static void ForgiveOrig(Sim actor, float pointsToRemove) { } // receives Punishment.ForgiveSim's original header
        }

        // ---- 3. recitalreoffer -------------------------------------------------------------------------------------
        static bool ScpOffered(AfterschoolActivity a) { return (bool)sScpRecitalFlag.GetValue(a); }

        // A teen's own flag already guards both branches; a child with no recital offered yet gets EA's answer from EA.
        // Switch or hh twin off: counts would when EA's loop is about to offer an already offered recital (read-only).
        static bool ScpRecitalOwns(Sim actor)
        {
            if (actor == null || sScpRecitalFlag == null || sScpAuditionFlag == null) return false;
            SimDescription sd = actor.SimDescription;
            if (sd == null || !sd.Child || actor.School == null || actor.School.AfterschoolActivities == null) return false;
            bool any = false;
            foreach (AfterschoolActivity a in actor.School.AfterschoolActivities)
            {
                if (a != null && ScpOffered(a)) { any = true; break; }
            }
            if (!any) return false;
            if (SchoolParentCore.Applies(ShortcutOn("recitalreoffer"), ShortcutOn("recitalreofferhh"), IsPlayerSim(actor))) return true;
            if (ScpRecitalWould(actor)) PatchCounters()[kScpRcWould]++;
            return false;
        }

        // EA's child path of CheckForSpecialEvent up to its first recital offer, read-only: true when that offer is for an
        // activity whose recital was already offered.
        static bool ScpRecitalWould(Sim actor)
        {
            OpportunityManager om = actor.OpportunityManager;
            if (om == null || om.GetActiveOpportunity(OpportunityCategory.Special) != null) return false;
            SimDescription sd = actor.SimDescription;
            AgingManager ag = AgingManager.Singleton;
            foreach (AfterschoolActivity a in actor.School.AfterschoolActivities)
            {
                if (a == null || a.ActivitySkillNameList == null || a.ActivitySkillNameList.Count == 0) continue;
                Skill element = actor.SkillManager.GetElement(a.ActivitySkillNameList[0]);
                if (element == null || a.CurrentActivityType == AfterschoolActivityType.StudyClub) continue;
                float num = ag.AgingYearsToSimDays(ag.GetCurrentAgingStageLength(sd));
                float left = num - ag.AgingYearsToSimDays(sd.AgingYearsSinceLastAgeTransition);
                if (SchoolParentCore.RecitalAtMaxSkill(false, true, false, element.SkillLevel, element.MaxSkillLevel)
                    || SchoolParentCore.RecitalBeforeAgeUp(false, false, ag.Enabled, left, AfterschoolActivity.kDaysBeforeAgingTrigger)) return ScpOffered(a);
            }
            return false;
        }

        // EA's AfterschoolActivity.CheckForSpecialEvent (AfterschoolActivity.cs:975-1054), line for line, with the
        // activity's HasHadRecitalOffered tested in both recital branches (SchoolParentCore.RecitalAtMaxSkill / RecitalBeforeAgeUp).
        static void ScpRecitalRun(Sim actor)
        {
            List<AfterschoolActivity> afterschoolActivities = actor.School.AfterschoolActivities;
            if (afterschoolActivities == null) return;
            OpportunityManager opportunityManager = actor.OpportunityManager;
            if (opportunityManager.GetActiveOpportunity(OpportunityCategory.Special) != null) return;
            SimDescription simDescription = actor.SimDescription;
            bool child = simDescription.Child;
            bool flag = false;
            if (!child)
            {
                foreach (AfterschoolActivity item in afterschoolActivities)
                {
                    if (ScpOffered(item)) { flag = true; break; }
                }
            }
            foreach (AfterschoolActivity item2 in afterschoolActivities)
            {
                SkillNames guid = item2.ActivitySkillNameList[0];
                Skill element = actor.SkillManager.GetElement(guid);
                if (element == null) continue;
                AfterschoolActivityType currentActivityType = item2.CurrentActivityType;
                if (currentActivityType == AfterschoolActivityType.StudyClub) continue;
                OpportunityNames recitalOpp = AfterschoolActivity.GetRecitalOppNameForActivityType(currentActivityType);
                bool offered = ScpOffered(item2);
                if (SchoolParentCore.RecitalAtMaxSkill(flag, child, offered, element.SkillLevel, element.MaxSkillLevel))
                {
                    bool flag2 = opportunityManager.AddOpportunityNow(recitalOpp, true, false);
                    if (flag2 || (!flag2 && simDescription.OpportunityHistory.HasRejectedOpportunity(recitalOpp))) sScpRecitalFlag.SetValue(item2, true);
                    break;
                }
                AgingManager singleton = AgingManager.Singleton;
                float num = singleton.AgingYearsToSimDays(singleton.GetCurrentAgingStageLength(simDescription));
                float num2 = singleton.AgingYearsToSimDays(simDescription.AgingYearsSinceLastAgeTransition);
                float num3 = num - num2;
                float num4 = num2 * 100f / num;
                bool enabled = singleton.Enabled;
                if (SchoolParentCore.RecitalBeforeAgeUp(flag, offered, enabled, num3, AfterschoolActivity.kDaysBeforeAgingTrigger))
                {
                    bool flag3 = opportunityManager.AddOpportunityNow(recitalOpp, true, false);
                    if (flag3 || (!flag3 && simDescription.OpportunityHistory.HasRejectedOpportunity(recitalOpp))) sScpRecitalFlag.SetValue(item2, true);
                    break;
                }
                if (offered && (SchoolParentCore.RecitalAtMaxSkill(flag, child, false, element.SkillLevel, element.MaxSkillLevel)
                    || SchoolParentCore.RecitalBeforeAgeUp(flag, false, enabled, num3, AfterschoolActivity.kDaysBeforeAgingTrigger))) PatchCounters()[kScpRcFixed]++;  // EA would offer it again here
                if ((bool)sScpAuditionFlag.GetValue(item2)) continue;
                if ((!child) ? (!flag && enabled && num4 >= AfterschoolActivity.kPercentageOfAgeForTeenAudition) : (!ScpOffered(item2) && element.SkillLevel >= AfterschoolActivity.kChildSkillLevelRequiredForAudition))
                {
                    OpportunityNames auditionOpp = AfterschoolActivity.GetAuditionOppNameForActivityType(currentActivityType);
                    bool flag5 = opportunityManager.AddOpportunityNow(auditionOpp, true, false);
                    if (flag5 || (!flag5 && simDescription.OpportunityHistory.HasRejectedOpportunity(auditionOpp))) sScpAuditionFlag.SetValue(item2, true);
                }
            }
        }

        public class ScpRecitalHook
        {
            public static void RecitalHook(Sim actor)
            {
                bool copy = false;
                try { copy = ScpRecitalOwns(actor); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kScpRcErr]++; copy = false; }
                if (!copy) { RecitalOrig(actor); return; }
                try { ScpRecitalRun(actor); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kScpRcErr]++; throw; }  // EA's own code: its exceptions stay
            }
            public static void RecitalOrig(Sim actor) { } // receives AfterschoolActivity.CheckForSpecialEvent's original header
        }

        // ---- 4. playdatepair ---------------------------------------------------------------------------------------
        static BodyOf sScpPdBody = BodyOf.Other;

        // A family a play date can come from: any but our own and the special households.
        static bool ScpGuestFamily(Household h, Household own) { return h != null && h != own && !h.IsSpecialHousehold; }

        static bool ScpPlayDateOwns()
        {
            if (sScpPdBody == BodyOf.Other || sScpPdRemove == null || sScpPdNext == null || sScpPdLot == null || sScpPdVisitors == null) return false;
            if (SchoolParentCore.Applies(ShortcutOn("playdatepair"), ShortcutOn("playdatepairhh"), true)) return true;  // every pair starts from an active-household child
            ScpPlayDateScan();
            return false;
        }

        const string kScpGhostSwitch = "ghostplaydate";  // the switch of another fix, so not a literal in the call (CheckLiveMap would list it twice)

        // EA's IsDead, except that with ghostplaydate (docs/7402, #1692) on a playable ghost is not dead here either. That fix wraps EA's
        // method and never runs when this copy lies over it; without it the switch is unknown, which reads as off.
        static bool ScpDead(SimDescription d)
        {
            return SchoolParentCore.PlayDateDead(d.IsDead, d.IsDead && ShortcutOn(kScpGhostSwitch), d.IsGhost, d.Household != null && !d.Household.IsServiceNpcHousehold, d.IsNeverSelectable);
        }

        // Switch or hh twin off, before EA's alarm (read-only, the copy's loops without the roll or the list): would = a
        // second-branch child whose check on the other child answers other than EA's check on the other parent; pet would =
        // a liked puppy, kitten or foal EA's first branch takes as the other child.
        static void ScpPlayDateScan()
        {
            Household ah = Household.ActiveHousehold;
            if (ah == null) return;
            int[] c = PatchCounters();
            foreach (Sim sim3 in ah.Sims)
            {
                SimDescription sd = sim3.SimDescription;
                if (sd == null || !sd.Child) continue;
                foreach (Relationship r in Relationship.GetRelationships(sd))
                {
                    SimDescription o = r.GetOtherSimDescription(sd);
                    Household h = o == null ? null : o.Household;
                    if (o == null || !o.Child || !ScpGuestFamily(h, sd.Household) || ScpDead(o)) continue;
                    if (!SchoolParentCore.PlayDateChild(o.Child, o.IsHuman) && r.LTR.Liking >= PlayDateManager.kChildLikingMinimumThreshold) c[kScpPdPetWould]++;
                }
                foreach (Genealogy p in sim3.Genealogy.Parents)
                {
                    SimDescription par = p.SimDescription;
                    if (par == null || ScpDead(par) || par.Household != sim3.Household) continue;
                    foreach (Relationship r3 in Relationship.GetRelationships(par))
                    {
                        SimDescription op = r3.GetOtherSimDescription(par);
                        Household h2 = op == null ? null : op.Household;
                        if (!ScpGuestFamily(h2, par.Household)) continue;
                        foreach (SimDescription kid in h2.CurrentMembers.SimDescriptionList)
                        {
                            if (kid == op || !kid.Child || !kid.Genealogy.Parents.Contains(op.Genealogy) || ScpDead(op) || r3.LTR.Liking < PlayDateManager.kParentalLikingMinimumThreshold) continue;
                            if (ScpKidOk(sim3, kid) != ScpKidOk(sim3, op)) c[kScpPdWould]++;
                        }
                    }
                }
            }
        }

        static bool ScpKidOk(Sim sim, SimDescription other)
        {
            Relationship r = sim.GetRelationship(other, false);
            return SchoolParentCore.LikingOk(r != null, r == null ? 0f : r.LTR.Liking, PlayDateManager.kChildLikingMinimumThreshold);
        }

        // EA's PlayDateManager.OnDailyPlayDateCheckAlarm (PlayDateManager.cs:147-265), line for line, with the second
        // branch's child check run on the other child (EA: on the other parent, otherSimDescription2), and the first
        // branch kept to human children (EA: any `.Child`, pets included).
        static void ScpPlayDateRun()
        {
            List<Pair<SimDescription, SimDescription>> lazyList = null;
            sScpPdRemove.Invoke(null, null);
            sScpPdNext.Invoke(null, null);
            if (!RandomUtil.RandomChance01(PlayDateManager.kChanceOfPlayDate)) return;
            PatchCounters()[kScpPdRuns]++;
            foreach (Sim sim3 in Household.ActiveHousehold.Sims)
            {
                SimDescription simDescription = sim3.SimDescription;
                if (!simDescription.Child) continue;
                Relationship[] relationships = Relationship.GetRelationships(simDescription);
                foreach (Relationship relationship in relationships)
                {
                    SimDescription otherSimDescription = relationship.GetOtherSimDescription(simDescription);
                    Household household = otherSimDescription.Household;
                    if (!otherSimDescription.Child || !ScpGuestFamily(household, simDescription.Household) || ScpDead(otherSimDescription)) continue;
                    if (!SchoolParentCore.PlayDateChild(otherSimDescription.Child, otherSimDescription.IsHuman)) { PatchCounters()[kScpPdPet]++; continue; }  // EA pairs a puppy, kitten or foal here
                    foreach (Genealogy parent in otherSimDescription.Genealogy.Parents)
                    {
                        SimDescription simDescription2 = parent.SimDescription;
                        if (simDescription2 == null || ScpDead(simDescription2) || simDescription2.LotHome != otherSimDescription.LotHome || relationship == null || relationship.LTR.Liking < PlayDateManager.kChildLikingMinimumThreshold) continue;
                        foreach (Genealogy parent2 in simDescription.Genealogy.Parents)
                        {
                            SimDescription simDescription3 = parent2.SimDescription;
                            if (simDescription3 == null || ScpDead(simDescription3) || simDescription3.LotHome != simDescription.LotHome) continue;
                            Relationship relationship2 = simDescription3.GetRelationship(simDescription2, false);
                            if (relationship2 == null || !(relationship2.LTR.Liking < PlayDateManager.kParentalLikingMinimumThreshold))
                            {
                                Pair<SimDescription, SimDescription> item = new Pair<SimDescription, SimDescription>(simDescription2, simDescription3);
                                if (!Lazy.Contains(lazyList, item)) Lazy.Add(ref lazyList, item);
                            }
                        }
                    }
                }
                foreach (Genealogy parent3 in sim3.Genealogy.Parents)
                {
                    SimDescription simDescription4 = parent3.SimDescription;
                    if (simDescription4 == null || ScpDead(simDescription4) || simDescription4.Household != sim3.Household) continue;
                    Relationship[] relationships2 = Relationship.GetRelationships(simDescription4);
                    foreach (Relationship relationship3 in relationships2)
                    {
                        SimDescription otherSimDescription2 = relationship3.GetOtherSimDescription(simDescription4);
                        Household household2 = otherSimDescription2.Household;
                        if (!ScpGuestFamily(household2, simDescription4.Household)) continue;
                        foreach (SimDescription simDescription6 in household2.CurrentMembers.SimDescriptionList)
                        {
                            if (simDescription6 == otherSimDescription2 || !simDescription6.Child || !simDescription6.Genealogy.Parents.Contains(otherSimDescription2.Genealogy) || ScpDead(otherSimDescription2) || relationship3.LTR.Liking < PlayDateManager.kParentalLikingMinimumThreshold) continue;
                            bool kidOk = ScpKidOk(sim3, simDescription6);
                            if (kidOk != ScpKidOk(sim3, otherSimDescription2)) PatchCounters()[kScpPdFixed]++;  // EA's answer (the other parent) differs
                            if (kidOk)
                            {
                                Pair<SimDescription, SimDescription> item2 = new Pair<SimDescription, SimDescription>(otherSimDescription2, simDescription4);
                                if (!Lazy.Contains(lazyList, item2)) Lazy.Add(ref lazyList, item2);
                            }
                        }
                    }
                }
            }
            if (lazyList == null || lazyList.Count <= 0) return;
            Pair<SimDescription, SimDescription> randomObjectFromList = RandomUtil.GetRandomObjectFromList(lazyList);
            SimDescription first = randomObjectFromList.First;
            SimDescription second = randomObjectFromList.Second;
            Sim sim = first.CreatedSim;
            if (sim == null) sim = first.Instantiate(first.LotHome);
            sScpPdLot.SetValue(null, Household.ActiveHousehold.LotHome);
            sScpPdVisitors.SetValue(null, null);
            List<Sim> visitors = null;
            Lazy.Add(ref visitors, sim);
            sScpPdVisitors.SetValue(null, visitors);  // EA's Lazy.Add(ref mPlayDateVisitors, ...): the same list object from here on
            foreach (Genealogy child in sim.Genealogy.Children)
            {
                SimDescription simDescription5 = child.SimDescription;
                if (simDescription5 != null && simDescription5.Child)
                {
                    Sim sim2 = simDescription5.CreatedSim;
                    if (sim2 == null) sim2 = simDescription5.Instantiate(simDescription5.LotHome);
                    Lazy.Add(ref visitors, sim2);
                }
            }
            string text = (visitors.Count != 2) ? Localization.LocalizeString(first.IsFemale, "Gameplay/ChildAndTeenUpdates/PlayDateManager:AcceptCancelTextMultipleChildren", first) : Localization.LocalizeString(first.IsFemale, "Gameplay/ChildAndTeenUpdates/PlayDateManager:AcceptCancelTextSingleChild", first);
            PlayDateManager.PlayDateCall call = new PlayDateManager.PlayDateCall(text, second.CreatedSim);
            PhoneService.PlaceCall(call, OpportunityManager.PhoneCallTimeout);
        }

        public class ScpPlayDateHook
        {
            public static void AlarmHook()
            {
                bool copy = false;
                try { copy = ScpPlayDateOwns(); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kScpPdErr]++; copy = false; }
                if (!copy) { AlarmOrig(); return; }
                try { ScpPlayDateRun(); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kScpPdErr]++; throw; }  // EA's own code: its exceptions stay
            }
            public static void AlarmOrig() { } // receives PlayDateManager.OnDailyPlayDateCheckAlarm's original header
        }

        // ---- 5. schoolwarnreset ------------------------------------------------------------------------------------
        static void ScpWarnAfter(School s)
        {
            if (s == null || sScpFailWarned == null || sScpHonorShown == null) return;
            SimDescription d = s.OwnerDescription;
            Sim sim = d == null ? null : d.CreatedSim;
            if (sim == null || sim.CareerManager == null || sim.CareerManager.School == null) return;  // EA's handler returned before its notices
            School.Tuning t = s.SchoolTuning;
            if (t == null) return;
            bool fail = SchoolParentCore.RearmFailing((bool)sScpFailWarned.GetValue(s), s.Performance, t.GradeThresholdF);
            bool honor = SchoolParentCore.RearmHonor((bool)sScpHonorShown.GetValue(s), s.ConsecutiveDaysWithA, t.DaysWithAForHonorRoll);
            if (!fail && !honor) return;
            int[] c = PatchCounters();
            if (!SchoolParentCore.Applies(ShortcutOn("schoolwarnreset"), ShortcutOn("schoolwarnresethh"), IsPlayerDesc(d))) { c[kScpWrWould]++; return; }  // read-only up to here
            if (fail) { sScpFailWarned.SetValue(s, false); c[kScpWrFail]++; }
            if (honor) { sScpHonorShown.SetValue(s, false); c[kScpWrHonor]++; }
        }

        public class ScpWarnHook
        {
            public void EndHook()
            {
                EndOrig();
                try { ScpWarnAfter((School)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kScpWrErr]++; }
            }
            public void EndOrig() { } // receives School.RegularWorkDayEndAlarmHandler's original header
        }

        // ---- 6. dreammanagerfirst ----------------------------------------------------------------------------------
        static SleepDreamManager ScpDreamNew(Sim sim, SleepDreamManager ea, bool hadBefore)
        {
            if (sim == null) return ea;
            SleepDreamManager now = sim.SleepDreamManager;
            if (!SchoolParentCore.DreamUseNew(ea == null, hadBefore, now != null)) return ea;
            if (!SchoolParentCore.Applies(ShortcutOn("dreammanagerfirst"), ShortcutOn("dreammanagerfirsthh"), IsPlayerSim(sim))) { PatchCounters()[kScpDrWould]++; return ea; }
            PatchCounters()[kScpDrFixed]++;
            return now;
        }

        public class ScpDreamHook
        {
            public static SleepDreamManager DreamHook(Sim sim)
            {
                bool had = true;
                try { had = sim == null || sim.SleepDreamManager != null; }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kScpDrErr]++; had = true; }
                SleepDreamManager ea = DreamOrig(sim);
                if (ea != null || had) return ea;
                try { return ScpDreamNew(sim, ea, had); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kScpDrErr]++; return ea; }
            }
            public static SleepDreamManager DreamOrig(Sim sim) { return null; } // receives SleepDreamManager.GetSleepDreamManagerForSim's original header
        }

        // ---- check -------------------------------------------------------------------------------------------------
        static string ScpSw(string name) { return (ShortcutOn(name) ? "1" : "0") + (ShortcutOn(name + "hh") ? "1" : "0"); }

        static string ScpResult(string sw, int would, int fixedSlot, int err, string extra)
        {
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed "
                + fixedSlot + "=" + c[fixedSlot] + ", errors " + err + "=" + c[err] + extra;
            DiagLine(line);
            return line;
        }

        // 'status': hooks in place (6 on a full install) and, per fix, how often it acted this session: boarding-school
        // swaps made (and trait put back), forgiveness stamps, recital re-offers skipped, play-date alarms run as the copy
        // (and child checks whose answer differs from EA's, and pet "children" skipped in the first branch), failing / honor-roll notices re-armed, dream managers returned.
        // 'result <switch>': one line "<sw> result (switch on|off): would <slot>=n, fixed <slot>=n, errors <slot>=n[, ...]",
        // also written to ts3native.log (queue logRequire).
        public static string SchoolParentCheck(string op)
        {
            int[] c = PatchCounters();
            if (op == "result boardingtraitswap") return ScpResult("boardingtraitswap", kScpBsWould, kScpBsFixed, kScpBsErr, ", put back " + kScpBsBack + "=" + c[kScpBsBack]);
            if (op == "result forgivedecay") return ScpResult("forgivedecay", kScpFgWould, kScpFgFixed, kScpFgErr, "");
            if (op == "result recitalreoffer") return ScpResult("recitalreoffer", kScpRcWould, kScpRcFixed, kScpRcErr, "");
            if (op == "result playdatepair") return ScpResult("playdatepair", kScpPdWould, kScpPdFixed, kScpPdErr, ", runs " + kScpPdRuns + "=" + c[kScpPdRuns]
                + ", pet would " + kScpPdPetWould + "=" + c[kScpPdPetWould] + ", pet skipped " + kScpPdPet + "=" + c[kScpPdPet]);
            if (op == "result schoolwarnreset") return ScpResult("schoolwarnreset", kScpWrWould, kScpWrFail, kScpWrErr, ", honor " + kScpWrHonor + "=" + c[kScpWrHonor]);
            if (op == "result dreammanagerfirst") return ScpResult("dreammanagerfirst", kScpDrWould, kScpDrFixed, kScpDrErr, "");
            if (op != "status") return "schoolparent <status|result boardingtraitswap|result forgivedecay|result recitalreoffer|result playdatepair|result schoolwarnreset|result dreammanagerfirst>";
            int hooks = EpSwapCount(typeof(ScpBoardingHook)) + EpSwapCount(typeof(ScpForgiveHook)) + EpSwapCount(typeof(ScpRecitalHook))
                + EpSwapCount(typeof(ScpPlayDateHook)) + EpSwapCount(typeof(ScpWarnHook)) + EpSwapCount(typeof(ScpDreamHook));
            string missing = (sScpBsChance == null ? " kDailyChanceTraitChange" : "") + (sScpBsGained == null ? " mTraitsGained" : "") + (sScpBsLost == null ? " AddTraitLost" : "")
                + (sScpTrouble == null ? " mTroublePoints" : "") + (sScpDecayAt == null ? " mLastTimeDecayedTroublePoints" : "")
                + (sScpRecitalFlag == null ? " HasHadRecitalOffered" : "") + (sScpAuditionFlag == null ? " HasHadAuditionOffered" : "")
                + (sScpPdRemove == null ? " RemoveDailyPlayDateCheckAlarm" : "") + (sScpPdNext == null ? " SetPlayDateAlarmForNextNonWeekday" : "")
                + (sScpPdLot == null ? " mPlayDateLot" : "") + (sScpPdVisitors == null ? " mPlayDateVisitors" : "")
                + (sScpFailWarned == null ? " mReceivedFailingWarning" : "") + (sScpHonorShown == null ? " mReceivedHonorRollTNS" : "");
            int errors = c[kScpBsErr] + c[kScpFgErr] + c[kScpRcErr] + c[kScpPdErr] + c[kScpWrErr] + c[kScpDrErr];
            return "schoolparent: status hooks=" + hooks + "/6 boardingtraitswap=" + c[kScpBsFixed] + " put-back=" + c[kScpBsBack] + " forgivedecay=" + c[kScpFgFixed]
                + " recitalreoffer=" + c[kScpRcFixed] + " playdate-runs=" + c[kScpPdRuns] + " playdatepair=" + c[kScpPdFixed] + " pet-skipped=" + c[kScpPdPet]
                + " schoolwarnreset=" + c[kScpWrFail] + "/" + c[kScpWrHonor] + " dreammanagerfirst=" + c[kScpDrFixed] + " errors=" + errors
                + " not-found=" + (missing.Length == 0 ? "none" : missing.Trim())
                + " switches=" + ScpSw("boardingtraitswap") + ScpSw("forgivedecay") + ScpSw("recitalreoffer") + ScpSw("playdatepair")
                + ScpSw("schoolwarnreset") + ScpSw("dreammanagerfirst");
        }
    }
}
