using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.CAS;
using Sims3.UI.Hud;
using DnpFunctions = Sims3.Gameplay.Objects.DreamsAndPromises.DreamsAndPromisesDelegateFunctions;

namespace Ts3Fixes
{
    // Lifetime-wish fixes (docs/2031). EA defects in the lifetime wish (LTW) code, the same in simler90's core [verified,
    // decompiled]. A fix that can touch a household Sim has a base switch and an `...hh` switch that widens it to
    // household, selected and unknown-scope Sims (both default on: EA bug, EA's own path); LTWs belong to Sims with
    // a wish manager, which are household Sims, so the hh switch does the work. Display-only fixes and the crash guard
    // have one switch. Rules: LtwFixCore.cs, tools/selftest/ltwfix. No counters, nothing saved; the numbers are statics
    // read by LtwFixCheck.
    //
    // Items 1 (Fortune Teller branch checks) and 8 (Canine Companion little dogs) of the scan are not here: open PR #1013
    // fixes them (wishfortunebranch, wishcaninelittle) with swaps on the same two check functions.
    // 2. ltwcashcount: NSimoleonsInCashCountFunction shows "funds of InputNumber"; the cash LTW's target is the node's
    //    InternalCount, which the node raised by the cash at pick time. The text shows InternalCount.
    // 3. bsltwguard: BoardingSchool.RemoveCommon shows a young adult graduate the no-cancel LTW picker and calls
    //    sim.DreamsAndPromisesManager.TryAddLifetimeWish() with no test: for a Sim without a wish manager (any household
    //    but the active one) that throws after the dialog, and the rest of the graduation is lost. A Sim that had an LTW
    //    before is asked again (AgingState asks only when there is none). EA skips the step when both pick lists are
    //    empty, so inside RemoveCommon the two lists come back empty for that graduate.
    // 4. ltwretest: RetestVisibleNodes starts at promise slot 1, so the LTW in slot 0 is never retested, and the five
    //    "Level 10 of <active career>" LTWs have no check function: a Sim already at level 10 never completes. At EA's
    //    own retest points the slot-0 LTW of those primitives runs EA's check and its career feedback with the event its
    //    careers send on a level-up, and completes as TryAddLifetimeWish completes it.
    // 5. ltwrecurse: TryAddLifetimeWish calls itself with ChooseRandomLifetimeWish(), which is 0 for an empty pick list:
    //    endless recursion. The pick is made first; the call goes on only when the pick is a key EA can find.
    // 6-7. ltwcountnull: the progress texts of "Raise $n children" and "Have $n friends" read records their check
    //    functions guard (a child with no description, a friend whose genealogy is not a Genealogy), and the friends
    //    text looks the friend up in the other order. The texts use the checks' own lookup and guards.
    // 10. ltwcareerhighest: ReachLevel5In4CareersMajorDreamCheckFunction (and its feedback, which calls it) counts the
    //    level a career is at now, so a career left or demoted after level 5 does not count. EA's check runs; when it
    //    says not yet, the hook counts the highest level reached in each career and completes the wish at 4.
    public static partial class Fixes
    {
        static readonly FieldInfo sLtwRetestFlag = typeof(DreamsAndPromisesManager).GetField("mSouldRetestVisibleNodes", kInstAll);
        static readonly FieldInfo sLtwPromises = typeof(DreamsAndPromisesManager).GetField("mPromiseNodes", kInstAll);
        static SimDescription sLtwBsStudent;  // the graduate inside BoardingSchool.RemoveCommon
        static bool sLtwBsHad, sLtwBsSkip;
        static int sLtwCash, sLtwBs, sLtwRetest, sLtwRecurse, sLtwCountNull, sLtwCareers, sLtwErrors;

        static void ApplyLtwFix()
        {
            Type[] node = new Type[] { typeof(ActiveDreamNode) };
            Patch(typeof(DnpFunctions), "NSimoleonsInCashCountFunction", node, typeof(LtwCashHook), "CashHook", "CashOrig");
            Patch(typeof(BoardingSchool), "RemoveCommon", new Type[] { typeof(SimDescription), typeof(BoardingSchool.RemovalReasons), typeof(BoardingSchool.BoardingSchoolData) }, typeof(LtwBsHook), "RemoveHook", "RemoveOrig");
            Patch(typeof(DreamsAndPromisesManager), "GetTopMajorDreamMatches", new Type[] { typeof(SimDescription) }, typeof(LtwBsHook), "TopHook", "TopOrig");
            Patch(typeof(DreamsAndPromisesManager), "GetAllMajorDreamMatches", new Type[] { typeof(SimDescription) }, typeof(LtwBsHook), "AllHook", "AllOrig");
            Patch(typeof(DreamsAndPromisesManager), "TryAddLifetimeWish", Type.EmptyTypes, typeof(LtwRecurseHook), "TryHook", "TryOrig");
            Patch(typeof(DnpFunctions), "HaveNFriendsOrBetterCountFunction", node, typeof(LtwCountHook), "FriendsHook", "FriendsOrig");
            Patch(typeof(DnpFunctions), "RaiseNChildrenFromBabyToYoungAdultCountFunction", node, typeof(LtwCountHook), "ChildrenHook", "ChildrenOrig");
            Patch(typeof(DnpFunctions), "ReachLevel5In4CareersMajorDreamCheckFunction", node, typeof(LtwCareersHook), "CareersHook", "CareersOrig");
            if (sLtwRetestFlag == null || sLtwPromises == null) AppliedLog().Add("ltwretest: not found: DreamsAndPromisesManager.mSouldRetestVisibleNodes / mPromiseNodes");
            else Patch(typeof(DreamsAndPromisesManager), "RetestVisibleNodes", new Type[] { typeof(List<ActiveNodeBase>), typeof(List<ActiveNodeBase>) }, typeof(LtwRetestHook), "RetestHook", "RetestOrig");
        }

        // the household rule on the LTW's owner
        static bool LtwApplies(bool on, bool hhOn, Sim owner)
        {
            return LtwFixCore.Applies(on, hhOn, IsPlayerSim(owner));
        }

        // ---- 2. ltwcashcount -------------------------------------------------------------------------------------------
        static string LtwCashText(ActiveDreamNode node)
        {
            if (node == null || node.NodeInstance == null || node.Owner == null || !ShortcutOn("ltwcashcount")) return null;
            int input = node.NodeInstance.InputNumber;
            float target = LtwFixCore.CashTarget(node.NodeInstance.PrimitiveId, node.InternalCount, input);
            if (target == input) return null;  // EA's text is right
            sLtwCash++;
            return Localization.LocalizeString("Gameplay/Objects/DreamsAndPromises/DreamsAndPromisesDelegateFunctions:MoneyProgressText", node.Owner.FamilyFunds, (int)target);
        }

        public class LtwCashHook
        {
            public static string CashHook(ActiveDreamNode node)
            {
                string s = null;
                try { s = LtwCashText(node); } catch (Exception) { sLtwErrors++; s = null; }
                return s ?? CashOrig(node);
            }
            public static string CashOrig(ActiveDreamNode node) { return null; } // receives NSimoleonsInCashCountFunction's original body
        }

        // ---- 3. bsltwguard ---------------------------------------------------------------------------------------------
        // First list of the graduate (EA asks for the top list first): decide once for both lists. The decision is made
        // here, not before RemoveCommon, because RemoveCommon instantiates the Sim (and its wish manager) itself.
        static bool LtwBsDecide(SimDescription d)
        {
            if (d == null || !ReferenceEquals(d, sLtwBsStudent)) return false;
            Sim s = d.CreatedSim;
            bool hasManager = s != null && s.DreamsAndPromisesManager != null;
            sLtwBsSkip = LtwFixCore.BsSkip(ShortcutOn("bsltwguard"), ShortcutOn("bsltwguardhh"), IsPlayerDesc(d), hasManager, sLtwBsHad);
            if (sLtwBsSkip) sLtwBs++;
            return sLtwBsSkip;
        }

        // Second list: the same answer, then the graduate is let go (a later pick inside TryAddLifetimeWish is EA's).
        static bool LtwBsSecond(SimDescription d)
        {
            if (d == null || !ReferenceEquals(d, sLtwBsStudent)) return false;
            sLtwBsStudent = null;
            return sLtwBsSkip;
        }

        public class LtwBsHook
        {
            public static void RemoveHook(SimDescription student, BoardingSchool.RemovalReasons removalReason, BoardingSchool.BoardingSchoolData bsd)
            {
                SimDescription before = sLtwBsStudent;
                bool had = sLtwBsHad, skip = sLtwBsSkip;
                try
                {
                    sLtwBsStudent = removalReason == BoardingSchool.RemovalReasons.Graduated ? student : null;
                    sLtwBsHad = student != null && student.HasLifetimeWish;  // before EA instantiates the Sim (a new wish manager picks one at random)
                    sLtwBsSkip = false;
                }
                catch (Exception) { sLtwErrors++; sLtwBsStudent = null; }
                try { RemoveOrig(student, removalReason, bsd); }
                finally { sLtwBsStudent = before; sLtwBsHad = had; sLtwBsSkip = skip; }
            }
            public static void RemoveOrig(SimDescription student, BoardingSchool.RemovalReasons removalReason, BoardingSchool.BoardingSchoolData bsd) { } // receives BoardingSchool.RemoveCommon's original body

            public static List<IInitialMajorWish> TopHook(SimDescription sim)
            {
                bool skip = false;
                try { skip = LtwBsDecide(sim); } catch (Exception) { sLtwErrors++; skip = false; }
                return skip ? new List<IInitialMajorWish>() : TopOrig(sim);
            }
            public static List<IInitialMajorWish> TopOrig(SimDescription sim) { return null; } // receives DreamsAndPromisesManager.GetTopMajorDreamMatches's original body

            public static List<IInitialMajorWish> AllHook(SimDescription sim)
            {
                bool skip = false;
                try { skip = LtwBsSecond(sim); } catch (Exception) { sLtwErrors++; skip = false; }
                return skip ? new List<IInitialMajorWish>() : AllOrig(sim);
            }
            public static List<IInitialMajorWish> AllOrig(SimDescription sim) { return null; } // receives DreamsAndPromisesManager.GetAllMajorDreamMatches's original body
        }

        // ---- 4. ltwretest ----------------------------------------------------------------------------------------------
        static void LtwRetestSlot0(DreamsAndPromisesManager m)
        {
            if (m == null || !ShortcutOn("ltwretest")) return;
            Sim owner = m.Actor;
            SimDescription d = owner == null ? null : owner.SimDescription;
            if (d == null || d.HasCompletedLifetimeWish || GameUtils.GetCurrentWorld() != d.HomeWorld) return;  // EA's retest runs in the home world only
            ActiveDreamNode[] slots = sLtwPromises.GetValue(m) as ActiveDreamNode[];
            ActiveDreamNode n = slots != null && slots.Length > 0 ? slots[0] : null;
            if (n == null || n.IsComplete || n.NodeInstance == null) return;
            Delegate check = n.NodeInstance.CheckFunction, feedback = n.NodeInstance.FeedbackFunction;
            if (!LtwFixCore.RetestCandidate(check == null ? null : check.Method.Name, feedback == null ? null : feedback.Method.Name)) return;
            if (!LtwApplies(true, ShortcutOn("ltwretesthh"), owner)) return;
            // EA's check (install, owner, vacation), then EA's feedback with the event an active career sends on a level-up
            if (!DreamsAndPromisesManager.RunFeedbackFunction(n, new Event(EventTypeId.kActiveCareerAdvanceLevel, owner), false)) return;
            // completed as TryAddLifetimeWish completes a kMajorDreamComplete LTW; the next full update hands it out
            n.RemoveListenerFromTracker();
            n.SetDebugComplete(ActiveDreamNode.DebugCompleteReasons.kGeneral);
            m.SetToUpdate(true, false);
            sLtwRetest++;
        }

        public class LtwRetestHook
        {
            public void RetestHook(List<ActiveNodeBase> timeoutList, List<ActiveNodeBase> completedList)
            {
                bool retest = false;
                try { retest = (bool)sLtwRetestFlag.GetValue(this); } catch (Exception) { sLtwErrors++; retest = false; }
                RetestOrig(timeoutList, completedList);  // clears the flag
                if (!retest) return;
                try { LtwRetestSlot0((DreamsAndPromisesManager)(object)this); } catch (Exception) { sLtwErrors++; }
            }
            public void RetestOrig(List<ActiveNodeBase> timeoutList, List<ActiveNodeBase> completedList) { } // receives DreamsAndPromisesManager.RetestVisibleNodes's original body
        }

        // ---- 5. ltwrecurse ---------------------------------------------------------------------------------------------
        // EA's else branch, run here first: the pick is assigned and EA's call finds it at once. A pick EA cannot find is
        // not assigned (the Sim keeps the wish it has) and the call ends.
        static bool LtwRecurseStop(DreamsAndPromisesManager m)
        {
            if (m == null || !ShortcutOn("ltwrecurse")) return false;
            Sim a = m.Actor;
            SimDescription d = a == null ? null : a.SimDescription;
            if (d == null) return false;
            bool completed = d.HasCompletedLifetimeWish, currentIsKey = DreamsAndPromisesManager.GetMajorDream(d.LifetimeWish) != null;
            if (completed || currentIsKey) return false;  // EA's own branches, no call to itself
            uint pick = m.ChooseRandomLifetimeWish();
            if (!LtwFixCore.RecurseStops(true, completed, currentIsKey, DreamsAndPromisesManager.GetMajorDream(pick) != null))
            {
                d.LifetimeWish = pick;
                return false;
            }
            sLtwRecurse++;
            return true;
        }

        public class LtwRecurseHook
        {
            public void TryHook()
            {
                bool stop = false;
                try { stop = LtwRecurseStop((DreamsAndPromisesManager)(object)this); } catch (Exception) { sLtwErrors++; stop = false; }
                if (!stop) TryOrig();
            }
            public void TryOrig() { } // receives DreamsAndPromisesManager.TryAddLifetimeWish's original body
        }

        // ---- 6-7. ltwcountnull -----------------------------------------------------------------------------------------
        // EA's text with HaveNFriendsOrBetterMajorDreamCheckFunction's lookup (description first) and guard.
        static string LtwFriendsText(ActiveDreamNode node)
        {
            if (!ShortcutOn("ltwcountnull")) return null;
            int num = 0;
            foreach (IMiniRelationship item in Relationship.GetAllInAndOutOfWorld(node.Owner.SimDescription))
            {
                if (item.AreFriends() || item.AreRomantic())
                {
                    ulong otherSimDescriptionId = item.GetOtherSimDescriptionId(node.Owner.SimDescription);
                    IMiniSimDescription miniSimDescription = SimDescription.Find(otherSimDescriptionId);
                    if (miniSimDescription == null) miniSimDescription = MiniSimDescription.Find(otherSimDescriptionId);
                    Genealogy genealogy = miniSimDescription == null ? null : miniSimDescription.CASGenealogy as Genealogy;
                    if (miniSimDescription != null && genealogy == null) sLtwCountNull++;  // EA's text would throw here
                    if (genealogy != null && !genealogy.IsBloodRelated(node.Owner.Genealogy)) num++;
                }
            }
            return Localization.LocalizeString("Gameplay/Objects/DreamsAndPromises/DreamsAndPromisesDelegateFunctions:GeneralProgressText", num, node.NodeInstance.InputNumber);
        }

        // EA's text with RaiseNChildrenFromBabyToYoungAdultCheckFunction's guards.
        static string LtwChildrenText(ActiveDreamNode node)
        {
            if (!ShortcutOn("ltwcountnull")) return null;
            if (GameUtils.GetCurrentWorld() != node.Owner.SimDescription.HomeWorld) return "";
            int num = 0;
            if (node.Owner.Genealogy != null && node.Owner.Genealogy.Children != null)
            {
                foreach (Genealogy child in node.Owner.Genealogy.Children)
                {
                    IMiniSimDescription mini = child.IMiniSimDescription;
                    if (mini == null) sLtwCountNull++;  // EA's text would throw here
                    else if (mini.TeenOrAbove) num++;
                }
            }
            return Localization.LocalizeString("Gameplay/Objects/DreamsAndPromises/DreamsAndPromisesDelegateFunctions:GeneralProgressText", num, node.NodeInstance.InputNumber);
        }

        public class LtwCountHook
        {
            public static string FriendsHook(ActiveDreamNode node)
            {
                string s = null;
                try { s = LtwFriendsText(node); } catch (Exception) { sLtwErrors++; s = null; }
                return s ?? FriendsOrig(node);
            }
            public static string FriendsOrig(ActiveDreamNode node) { return null; } // receives HaveNFriendsOrBetterCountFunction's original body

            public static string ChildrenHook(ActiveDreamNode node)
            {
                string s = null;
                try { s = LtwChildrenText(node); } catch (Exception) { sLtwErrors++; s = null; }
                return s ?? ChildrenOrig(node);
            }
            public static string ChildrenOrig(ActiveDreamNode node) { return null; } // receives RaiseNChildrenFromBabyToYoungAdultCountFunction's original body
        }

        // ---- 10. ltwcareerhighest --------------------------------------------------------------------------------------
        public class LtwCareersHook
        {
            public static ActiveNodeBase.CheckResult CareersHook(ActiveDreamNode node)
            {
                bool fix = false;
                try { fix = node != null && ShortcutOn("ltwcareerhighest") && LtwApplies(true, ShortcutOn("ltwcareerhighesthh"), node.Owner); } catch (Exception) { sLtwErrors++; fix = false; }
                ActiveNodeBase.CheckResult ea = CareersOrig(node);
                if (!fix || ea == ActiveNodeBase.CheckResult.kMajorDreamComplete) return ea;
                // EA said not yet: count again with the highest level reached in each career, and complete at 4
                try
                {
                    Occupation current = node.Owner.Occupation;
                    var quit = node.Owner.CareerManager.QuitCareers;
                    int n = quit == null ? 0 : quit.Count, i = 0;
                    bool[] isCurrent = new bool[n];
                    int[] levels = new int[n], highest = new int[n];
                    if (quit != null)
                        foreach (OccupationNames key in quit.Keys)
                        {
                            Occupation o = quit[key];
                            isCurrent[i] = current != null && key == current.Guid;
                            levels[i] = o == null ? -1 : o.CareerLevel;
                            highest[i] = o == null ? -1 : o.HighestLevelAchieved;
                            i++;
                        }
                    int reached = LtwFixCore.ReachedCount(current != null, current == null ? -1 : current.CareerLevel, current == null ? -1 : current.HighestLevelAchieved, isCurrent, levels, highest);
                    if (!LtwFixCore.CareersPromote(false, reached)) return ea;
                    sLtwCareers++;
                    return ActiveNodeBase.CheckResult.kMajorDreamComplete;
                }
                catch (Exception) { sLtwErrors++; return ea; }
            }
            public static ActiveNodeBase.CheckResult CareersOrig(ActiveDreamNode node) { return default(ActiveNodeBase.CheckResult); } // receives ReachLevel5In4CareersMajorDreamCheckFunction's original body
        }

        // ---- check -----------------------------------------------------------------------------------------------------
        static string LtwSw(string name, bool hh) { return (ShortcutOn(name) ? "1" : "0") + (hh ? (ShortcutOn(name + "hh") ? "1" : "0") : ""); }

        // 'status': hooks in place (9 on a full install) and, per fix, how often it acted this session: cash texts with the node's target, graduate LTW steps left out, slot-0 LTWs completed,
        // endless calls stopped, progress-text rows EA would have thrown on, 4-careers checks completed that EA's
        // check would not.
        public static string LtwFixCheck(string op)
        {
            if (op != "status") return "ltwfix <status>";
            int hooks = EpSwapCount(typeof(LtwCashHook)) + EpSwapCount(typeof(LtwBsHook)) + EpSwapCount(typeof(LtwRetestHook))
                + EpSwapCount(typeof(LtwRecurseHook)) + EpSwapCount(typeof(LtwCountHook)) + EpSwapCount(typeof(LtwCareersHook));
            string missing = (sLtwRetestFlag == null ? " DreamsAndPromisesManager.mSouldRetestVisibleNodes" : "") + (sLtwPromises == null ? " DreamsAndPromisesManager.mPromiseNodes" : "");
            return "ltwfix: status hooks=" + hooks + "/9 ltwcashcount=" + sLtwCash + " bsltwguard=" + sLtwBs + " ltwretest=" + sLtwRetest
                + " ltwrecurse=" + sLtwRecurse + " ltwcountnull=" + sLtwCountNull + " ltwcareerhighest=" + sLtwCareers
                + " errors=" + sLtwErrors + " not-found=" + (missing.Length == 0 ? "none" : missing.Trim())
                + " switches=" + LtwSw("ltwcashcount", false) + LtwSw("bsltwguard", true) + LtwSw("ltwretest", true)
                + LtwSw("ltwrecurse", false) + LtwSw("ltwcountnull", false) + LtwSw("ltwcareerhighest", true);
        }
    }
}
