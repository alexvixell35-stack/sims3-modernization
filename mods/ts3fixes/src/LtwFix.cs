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
    // have one switch. Rules: LtwFixCore.cs, tools/selftest/ltwfix. Nothing saved. Counters (block 22640-22679, 22661-22679
    // spare), each fix: would (switch off: the case was seen and EA's code ran; the detection is the on path's own read-only
    // test), would hh (household Sim with the hh twin off), fixed (the fix acted), errors (its catches):
    //   ltwcashcount 22640 would / 22641 fixed / 22642 errors; bsltwguard 22643 would / 22644 would hh / 22645 fixed / 22646
    //   errors; ltwretest 22647 would / 22648 would hh / 22649 fixed / 22650 errors; ltwrecurse 22651 would / 22652 fixed /
    //   22653 errors; ltwcountnull 22654 would / 22655 fixed / 22656 errors; ltwcareerhighest 22657 would / 22658 would hh /
    //   22659 fixed / 22660 errors. LtwFixCheck("result") writes one line per switch.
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
        static int sLtwCareers;  // of v0.3.6, used only by the kept released bodies
        static int sLtwErrors;  // of v0.3.6, used only by the kept released bodies
        static readonly FieldInfo sLtwRetestFlag = typeof(DreamsAndPromisesManager).GetField("mSouldRetestVisibleNodes", kInstAll);
        static readonly FieldInfo sLtwPromises = typeof(DreamsAndPromisesManager).GetField("mPromiseNodes", kInstAll);
        static SimDescription sLtwBsStudent;  // the graduate inside BoardingSchool.RemoveCommon
        static bool sLtwBsHad, sLtwBsSkip;
        const int kLtwCashWould = 22640, kLtwCashFixed = 22641, kLtwCashErr = 22642;
        const int kLtwBsWould = 22643, kLtwBsWouldHh = 22644, kLtwBsFixed = 22645, kLtwBsErr = 22646;
        const int kLtwRetestWould = 22647, kLtwRetestWouldHh = 22648, kLtwRetestFixed = 22649, kLtwRetestErr = 22650;
        const int kLtwRecurseWould = 22651, kLtwRecurseFixed = 22652, kLtwRecurseErr = 22653;
        const int kLtwCountWould = 22654, kLtwCountFixed = 22655, kLtwCountErr = 22656;
        const int kLtwCareersWould = 22657, kLtwCareersWouldHh = 22658, kLtwCareersFixed = 22659, kLtwCareersErr = 22660;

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
            if (node == null || node.NodeInstance == null || node.Owner == null) return null;
            int input = node.NodeInstance.InputNumber;
            float target = LtwFixCore.CashTarget(node.NodeInstance.PrimitiveId, node.InternalCount, input);
            if (target == input) return null;  // EA's text is right
            int[] c = PatchCounters();
            if (!ShortcutOn("ltwcashcount")) { c[kLtwCashWould]++; return null; }
            c[kLtwCashFixed]++;
            return Localization.LocalizeString("Gameplay/Objects/DreamsAndPromises/DreamsAndPromisesDelegateFunctions:MoneyProgressText", node.Owner.FamilyFunds, (int)target);
        }

        public class LtwCashHook
        {
            public static string CashHook(ActiveDreamNode node)
            {
                string s = null;
                try { s = LtwCashText(node); } catch (ResetException) { throw; } catch (Exception) { PatchCounters()[kLtwCashErr]++; s = null; }
                return s ?? CashOrig(node);
            }

            // CashHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public static string CashHook_v036(ActiveDreamNode node)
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
            bool on = ShortcutOn("bsltwguard"), player = IsPlayerDesc(d);
            sLtwBsSkip = LtwFixCore.BsSkip(on, ShortcutOn("bsltwguardhh"), player, hasManager, sLtwBsHad);
            int[] c = PatchCounters();
            if (sLtwBsSkip) c[kLtwBsFixed]++;
            else if (LtwFixCore.BsSkip(true, true, player, hasManager, sLtwBsHad)) c[on ? kLtwBsWouldHh : kLtwBsWould]++;  // EA's picker runs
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
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLtwBsErr]++; sLtwBsStudent = null; }
                try { RemoveOrig(student, removalReason, bsd); }
                finally { sLtwBsStudent = before; sLtwBsHad = had; sLtwBsSkip = skip; }
            }

            // RemoveHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public static void RemoveHook_v036(SimDescription student, BoardingSchool.RemovalReasons removalReason, BoardingSchool.BoardingSchoolData bsd)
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
                try { skip = LtwBsDecide(sim); } catch (ResetException) { throw; } catch (Exception) { PatchCounters()[kLtwBsErr]++; skip = false; }
                return skip ? new List<IInitialMajorWish>() : TopOrig(sim);
            }

            // TopHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public static List<IInitialMajorWish> TopHook_v036(SimDescription sim)
            {
                bool skip = false;
                try { skip = LtwBsDecide(sim); } catch (Exception) { sLtwErrors++; skip = false; }
                return skip ? new List<IInitialMajorWish>() : TopOrig(sim);
            }
            public static List<IInitialMajorWish> TopOrig(SimDescription sim) { return null; } // receives DreamsAndPromisesManager.GetTopMajorDreamMatches's original body

            public static List<IInitialMajorWish> AllHook(SimDescription sim)
            {
                bool skip = false;
                try { skip = LtwBsSecond(sim); } catch (ResetException) { throw; } catch (Exception) { PatchCounters()[kLtwBsErr]++; skip = false; }
                return skip ? new List<IInitialMajorWish>() : AllOrig(sim);
            }

            // AllHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public static List<IInitialMajorWish> AllHook_v036(SimDescription sim)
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
            if (m == null) return;
            Sim owner = m.Actor;
            SimDescription d = owner == null ? null : owner.SimDescription;
            if (d == null || d.HasCompletedLifetimeWish || GameUtils.GetCurrentWorld() != d.HomeWorld) return;  // EA's retest runs in the home world only
            ActiveDreamNode[] slots = sLtwPromises.GetValue(m) as ActiveDreamNode[];
            ActiveDreamNode n = slots != null && slots.Length > 0 ? slots[0] : null;
            if (n == null || n.IsComplete || n.NodeInstance == null) return;
            Delegate check = n.NodeInstance.CheckFunction, feedback = n.NodeInstance.FeedbackFunction;
            if (!LtwFixCore.RetestCandidate(check == null ? null : check.Method.Name, feedback == null ? null : feedback.Method.Name)) return;
            // EA's check (install, owner, vacation), then EA's feedback with the event an active career sends on a level-up
            // (both read-only, so the switch-off path runs the same test and counts would)
            if (!DreamsAndPromisesManager.RunFeedbackFunction(n, new Event(EventTypeId.kActiveCareerAdvanceLevel, owner), false)) return;
            int[] c = PatchCounters();
            if (!ShortcutOn("ltwretest")) { c[kLtwRetestWould]++; return; }
            if (!LtwApplies(true, ShortcutOn("ltwretesthh"), owner)) { c[kLtwRetestWouldHh]++; return; }
            // completed as TryAddLifetimeWish completes a kMajorDreamComplete LTW; the next full update hands it out
            n.RemoveListenerFromTracker();
            n.SetDebugComplete(ActiveDreamNode.DebugCompleteReasons.kGeneral);
            m.SetToUpdate(true, false);
            c[kLtwRetestFixed]++;
        }

        public class LtwRetestHook
        {
            public void RetestHook(List<ActiveNodeBase> timeoutList, List<ActiveNodeBase> completedList)
            {
                bool retest = false;
                try { retest = (bool)sLtwRetestFlag.GetValue(this); } catch (ResetException) { throw; } catch (Exception) { PatchCounters()[kLtwRetestErr]++; retest = false; }
                RetestOrig(timeoutList, completedList);  // clears the flag
                if (!retest) return;
                try { LtwRetestSlot0((DreamsAndPromisesManager)(object)this); } catch (ResetException) { throw; } catch (Exception) { PatchCounters()[kLtwRetestErr]++; }
            }

            // RetestHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void RetestHook_v036(List<ActiveNodeBase> timeoutList, List<ActiveNodeBase> completedList)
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
            if (m == null) return false;
            Sim a = m.Actor;
            SimDescription d = a == null ? null : a.SimDescription;
            if (d == null) return false;
            bool completed = d.HasCompletedLifetimeWish, currentIsKey = DreamsAndPromisesManager.GetMajorDream(d.LifetimeWish) != null;
            if (completed || currentIsKey) return false;  // EA's own branches, no call to itself
            // the pick EA's else branch makes next (switch off: the same pick test, then EA's branch picks again and calls itself)
            uint pick = m.ChooseRandomLifetimeWish();
            bool stops = LtwFixCore.RecurseStops(true, completed, currentIsKey, DreamsAndPromisesManager.GetMajorDream(pick) != null);
            int[] c = PatchCounters();
            if (!ShortcutOn("ltwrecurse"))
            {
                if (stops) c[kLtwRecurseWould]++;
                return false;
            }
            if (!stops)
            {
                d.LifetimeWish = pick;
                return false;
            }
            c[kLtwRecurseFixed]++;
            return true;
        }

        public class LtwRecurseHook
        {
            public void TryHook()
            {
                bool stop = false;
                try { stop = LtwRecurseStop((DreamsAndPromisesManager)(object)this); } catch (ResetException) { throw; } catch (Exception) { PatchCounters()[kLtwRecurseErr]++; stop = false; }
                if (!stop) TryOrig();
            }

            // TryHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void TryHook_v036()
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
            bool on = ShortcutOn("ltwcountnull");
            int num = 0, bad = 0;
            foreach (IMiniRelationship item in Relationship.GetAllInAndOutOfWorld(node.Owner.SimDescription))
            {
                if (item.AreFriends() || item.AreRomantic())
                {
                    ulong otherSimDescriptionId = item.GetOtherSimDescriptionId(node.Owner.SimDescription);
                    IMiniSimDescription miniSimDescription = SimDescription.Find(otherSimDescriptionId);
                    if (miniSimDescription == null) miniSimDescription = MiniSimDescription.Find(otherSimDescriptionId);
                    Genealogy genealogy = miniSimDescription == null ? null : miniSimDescription.CASGenealogy as Genealogy;
                    if (miniSimDescription != null && genealogy == null) bad++;  // EA's text would throw here
                    if (genealogy != null && !genealogy.IsBloodRelated(node.Owner.Genealogy)) num++;
                }
            }
            if (LtwCountRows(on, bad)) return null;
            return Localization.LocalizeString("Gameplay/Objects/DreamsAndPromises/DreamsAndPromisesDelegateFunctions:GeneralProgressText", num, node.NodeInstance.InputNumber);
        }

        // EA's text with RaiseNChildrenFromBabyToYoungAdultCheckFunction's guards.
        static string LtwChildrenText(ActiveDreamNode node)
        {
            bool on = ShortcutOn("ltwcountnull");
            if (GameUtils.GetCurrentWorld() != node.Owner.SimDescription.HomeWorld) return on ? "" : null;
            int num = 0, bad = 0;
            if (node.Owner.Genealogy != null && node.Owner.Genealogy.Children != null)
            {
                foreach (Genealogy child in node.Owner.Genealogy.Children)
                {
                    IMiniSimDescription mini = child.IMiniSimDescription;
                    if (mini == null) bad++;  // EA's text would throw here
                    else if (mini.TeenOrAbove) num++;
                }
            }
            if (LtwCountRows(on, bad)) return null;
            return Localization.LocalizeString("Gameplay/Objects/DreamsAndPromises/DreamsAndPromisesDelegateFunctions:GeneralProgressText", num, node.NodeInstance.InputNumber);
        }

        // The rows EA's text would throw on: counted as would (switch off; then EA's text runs) or fixed. True: EA's text.
        // Switch off, the detection is the same loop EA's text runs.
        static bool LtwCountRows(bool on, int bad)
        {
            if (bad > 0) PatchCounters()[on ? kLtwCountFixed : kLtwCountWould] += bad;
            return !on;
        }

        public class LtwCountHook
        {
            public static string FriendsHook(ActiveDreamNode node)
            {
                string s = null;
                try { s = LtwFriendsText(node); } catch (ResetException) { throw; } catch (Exception) { PatchCounters()[kLtwCountErr]++; s = null; }
                return s ?? FriendsOrig(node);
            }

            // FriendsHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public static string FriendsHook_v036(ActiveDreamNode node)
            {
                string s = null;
                try { s = LtwFriendsText(node); } catch (Exception) { sLtwErrors++; s = null; }
                return s ?? FriendsOrig(node);
            }
            public static string FriendsOrig(ActiveDreamNode node) { return null; } // receives HaveNFriendsOrBetterCountFunction's original body

            public static string ChildrenHook(ActiveDreamNode node)
            {
                string s = null;
                try { s = LtwChildrenText(node); } catch (ResetException) { throw; } catch (Exception) { PatchCounters()[kLtwCountErr]++; s = null; }
                return s ?? ChildrenOrig(node);
            }

            // ChildrenHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public static string ChildrenHook_v036(ActiveDreamNode node)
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
                // 0 = the fix runs; 1 = switch off; 2 = household Sim with the hh twin off; -1 = no node
                int gate = -1;
                try { gate = node == null ? -1 : !ShortcutOn("ltwcareerhighest") ? 1 : LtwApplies(true, ShortcutOn("ltwcareerhighesthh"), node.Owner) ? 0 : 2; }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLtwCareersErr]++; gate = -1; }
                ActiveNodeBase.CheckResult ea = CareersOrig(node);
                if (gate < 0 || ea == ActiveNodeBase.CheckResult.kMajorDreamComplete) return ea;
                // EA said not yet: count again with the highest level reached in each career, and complete at 4 (read-only
                // with the switch off: would counts)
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
                    if (gate > 0) { PatchCounters()[gate == 2 ? kLtwCareersWouldHh : kLtwCareersWould]++; return ea; }
                    PatchCounters()[kLtwCareersFixed]++;
                    return ActiveNodeBase.CheckResult.kMajorDreamComplete;
                }
                catch (Exception) { PatchCounters()[kLtwCareersErr]++; return ea; }
            }

            // CareersHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public static ActiveNodeBase.CheckResult CareersHook_v036(ActiveDreamNode node)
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

        // 'status': hooks in place (9 on a full install) and, per fix, how often it acted this session: cash texts with the
        // node's target, graduate LTW steps left out, slot-0 LTWs completed, endless calls stopped, progress-text rows EA would
        // have thrown on, 4-careers checks completed that EA's check would not. 'result': one line per switch
        // "<sw> result (switch on|off): would <slot>=<n>[, would hh <slot>=<n>], fixed <slot>=<n>, errors <slot>=<n>", each also
        // written to ts3native.log (DiagLine) for the queue's logRequire.
        public static string LtwFixCheck(string op)
        {
            int[] c = PatchCounters();
            if (op == "result")
            {
                string[] lines = {
                    LtwResult(c, "ltwcashcount", kLtwCashWould, -1, kLtwCashFixed, kLtwCashErr),
                    LtwResult(c, "bsltwguard", kLtwBsWould, kLtwBsWouldHh, kLtwBsFixed, kLtwBsErr),
                    LtwResult(c, "ltwretest", kLtwRetestWould, kLtwRetestWouldHh, kLtwRetestFixed, kLtwRetestErr),
                    LtwResult(c, "ltwrecurse", kLtwRecurseWould, -1, kLtwRecurseFixed, kLtwRecurseErr),
                    LtwResult(c, "ltwcountnull", kLtwCountWould, -1, kLtwCountFixed, kLtwCountErr),
                    LtwResult(c, "ltwcareerhighest", kLtwCareersWould, kLtwCareersWouldHh, kLtwCareersFixed, kLtwCareersErr) };
                foreach (string l in lines) DiagLine(l);
                return string.Join("\n", lines);
            }
            if (op != "status") return "ltwfix <status|result>";
            int hooks = EpSwapCount(typeof(LtwCashHook)) + EpSwapCount(typeof(LtwBsHook)) + EpSwapCount(typeof(LtwRetestHook))
                + EpSwapCount(typeof(LtwRecurseHook)) + EpSwapCount(typeof(LtwCountHook)) + EpSwapCount(typeof(LtwCareersHook));
            string missing = (sLtwRetestFlag == null ? " DreamsAndPromisesManager.mSouldRetestVisibleNodes" : "") + (sLtwPromises == null ? " DreamsAndPromisesManager.mPromiseNodes" : "");
            int errors = c[kLtwCashErr] + c[kLtwBsErr] + c[kLtwRetestErr] + c[kLtwRecurseErr] + c[kLtwCountErr] + c[kLtwCareersErr];
            return "ltwfix: status hooks=" + hooks + "/9 ltwcashcount=" + c[kLtwCashFixed] + " bsltwguard=" + c[kLtwBsFixed] + " ltwretest=" + c[kLtwRetestFixed]
                + " ltwrecurse=" + c[kLtwRecurseFixed] + " ltwcountnull=" + c[kLtwCountFixed] + " ltwcareerhighest=" + c[kLtwCareersFixed]
                + " errors=" + errors + " not-found=" + (missing.Length == 0 ? "none" : missing.Trim())
                + " switches=" + LtwSw("ltwcashcount", false) + LtwSw("bsltwguard", true) + LtwSw("ltwretest", true)
                + LtwSw("ltwrecurse", false) + LtwSw("ltwcountnull", false) + LtwSw("ltwcareerhighest", true);
        }

        static string LtwResult(int[] c, string sw, int would, int wouldHh, int fixedSlot, int err)
        {
            return sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + would + "=" + c[would]
                + (wouldHh < 0 ? "" : ", would hh " + wouldHh + "=" + c[wouldHh]) + ", fixed " + fixedSlot + "=" + c[fixedSlot] + ", errors " + err + "=" + c[err];
        }
    }
}
