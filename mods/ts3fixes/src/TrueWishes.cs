using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.DreamsAndPromises;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;
using Sims3.UI.CAS;
using Sims3.UI.Hud;
using CheckResult = Sims3.Gameplay.DreamsAndPromises.ActiveNodeBase.CheckResult;

namespace Ts3Fixes
{
    // Three wishes that could not come true or came true by themselves (docs/12749), each ON by default. No tuning change, nothing new in a save.
    //   visithomewish   "Visit the home of ..." is not offered while that Sim has no home (its trigger can bring it up again later), and a knock at the own door of an apartment neighbour fulfils it
    //                   (EA's judge only knows houses; Door.RingNPCDoor sends the door instead of the lot).
    //   careerwish      starting university is no career: it fulfils neither "Join a career" nor "Change jobs", as in EA's "Go to work".
    //   parentwish      "Get attention from Mom / Dad" only when such a parent is alive or a ghost who can be played. A parent entry without a description is skipped (EA fails on it).
    // A promised wish is never taken away by these checks. EA's retest every two hours (RetestNode) drops a promised wish on the answer "throw away" (parentwish);
    // "hidden" (visithomewish) only takes back wishes that are not promised yet, so there the test for a promise is a safety.
    public static partial class Fixes
    {
        const int kTrwHome = 124780;    // wishes offered or visits not counted (off) / held back or counted (on) / errors
        const int kTrwCareer = 124790;  // wishes fulfilled by university (off) / kept open (on) / errors
        const int kTrwParent = 124800;  // wishes for a dead parent offered (off) / not offered (on) / errors

        static void ApplyTrueWishes()
        {
            Type t = typeof(DreamsAndPromisesDelegateFunctions);
            Type[] check = { typeof(ActiveDreamNode) }, judge = { typeof(Event), typeof(ActiveDreamNode) };
            Patch(t, "VisitTheHomeOfSimCheckFunction", check, typeof(TrwHomeHook), "OfferHook", "OfferOrig");
            Patch(t, "VisitLotOfSimFeedbackFunction", judge, typeof(TrwHomeHook), "VisitHook", "VisitOrig");
            Patch(t, "JoinACareerFeedbackFunction", judge, typeof(TrwCareerHook), "JoinHook", "JoinOrig");
            Patch(t, "ChangeJobsFeedbackFunction", judge, typeof(TrwCareerHook), "ChangeHook", "ChangeOrig");
            Patch(t, "IHaveAMomCheckFunction", check, typeof(TrwParentHook), "MomHook", "MomOrig");
            Patch(t, "IHaveADadCheckFunction", check, typeof(TrwParentHook), "DadHook", "DadOrig");
        }

        // Counts, and answers whether to act.
        static bool TrwAct(bool on, int slot)
        {
            PatchCounters()[on ? slot + 1 : slot]++;
            return on;
        }

        // A Sim of this town, known in full, with neither a house nor an apartment. Visitors from other towns are left to EA.
        static bool TrwNoHome(ActiveDreamNode node)
        {
            if (node.IsPromised || node.Subject == null || node.Subject.mType != DreamNodePrimitive.InputSubjectType.Sim) return false;
            SimDescription d = node.Subject.SimDescription as SimDescription;
            return d != null && d.HomeWorld == GameUtils.GetCurrentWorld() && d.LotHome == null && d.VirtualLotHome == null;
        }

        // Does the door of this visit belong to the Sim of the wish? An apartment belongs to a household, or to one Sim (service people).
        static bool TrwOwnDoor(Event e, ActiveDreamNode node)
        {
            Door door = e.TargetObject as Door;
            if (door == null || door.LotCurrent == null || node.Subject == null || node.Subject.mType != DreamNodePrimitive.InputSubjectType.Sim) return false;
            IMiniSimDescription who = node.Subject.SimDescription;
            object lives = door.LotCurrent.GetAssociatedNPCResident(door);
            if (who == null || lives == null) return false;
            SimDescription one = lives as SimDescription;
            if (one != null) return one.SimDescriptionId == who.SimDescriptionId;
            Household all = lives as Household;
            return all != null && all != node.Owner.Household && all.CurrentMembers.GetSimDescriptionFromId(who.SimDescriptionId) != null;
        }

        public class TrwHomeHook
        {
            public static CheckResult OfferHook(ActiveDreamNode node)
            {
                CheckResult r = OfferOrig(node);
                if (r != CheckResult.kBecomeActive) return r;
                try { if (TrwNoHome(node) && TrwAct(ShortcutOn("visithomewish"), kTrwHome)) return CheckResult.kBecomeActiveButNonVisible; }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTrwHome + 2]++; }
                return r;
            }
            public static CheckResult OfferOrig(ActiveDreamNode node) { return CheckResult.kBecomeActive; }  // receives VisitTheHomeOfSimCheckFunction

            public static FeedbackResult VisitHook(Event e, ActiveDreamNode node)
            {
                FeedbackResult r = VisitOrig(e, node);
                if (r != null && r.Result) return r;
                try { if (TrwOwnDoor(e, node) && TrwAct(ShortcutOn("visithomewish"), kTrwHome)) return new FeedbackResult(true, node.Subject.SimDescription, node.NodeInstance.SubjectType); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTrwHome + 2]++; }
                return r;
            }
            public static FeedbackResult VisitOrig(Event e, ActiveDreamNode node) { return null; }  // receives VisitLotOfSimFeedbackFunction
        }

        // A wish that names university itself, should there ever be one, is left to EA.
        static FeedbackResult TrwJob(FeedbackResult r, Event e, ActiveDreamNode node)
        {
            if (r == null || !r.Result) return r;
            try
            {
                CareerEvent job = e as CareerEvent;
                if (job == null || job.Guid != OccupationNames.AcademicCareer) return r;
                if (node.Subject != null && node.Subject.mType == DreamNodePrimitive.InputSubjectType.Career && (OccupationNames)node.Subject.EnumValue == OccupationNames.AcademicCareer) return r;
                if (TrwAct(ShortcutOn("careerwish"), kTrwCareer)) return new FeedbackResult(false);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kTrwCareer + 2]++; }
            return r;
        }

        public class TrwCareerHook
        {
            public static FeedbackResult JoinHook(Event e, ActiveDreamNode node) { return TrwJob(JoinOrig(e, node), e, node); }
            public static FeedbackResult JoinOrig(Event e, ActiveDreamNode node) { return null; }  // receives JoinACareerFeedbackFunction
            public static FeedbackResult ChangeHook(Event e, ActiveDreamNode node) { return TrwJob(ChangeOrig(e, node), e, node); }
            public static FeedbackResult ChangeOrig(Event e, ActiveDreamNode node) { return null; }  // receives ChangeJobsFeedbackFunction
        }

        // Is there a parent of this sex who can give attention? The same rule for the dead as EA's RunCheckFunction has for the Sim of a wish.
        static bool TrwHasParent(ActiveDreamNode node, bool mom)
        {
            List<Genealogy> parents = node.Owner.Genealogy.Parents;
            for (int i = 0; i < parents.Count; i++)
            {
                IMiniSimDescription p = parents[i] == null ? null : parents[i].IMiniSimDescription;
                if (p != null && (mom ? p.IsFemale : p.IsMale) && (!p.IsDead || p.IsPlayableGhost)) return true;
            }
            return false;
        }

        // Our whole answer, before EA's code, which reads the sex of every parent entry without asking whether there is a description. True: answered.
        // Left to EA: the switch is off, or a promised wish without such a parent.
        static bool TrwParent(ActiveDreamNode node, bool mom, out CheckResult r)
        {
            r = CheckResult.kThrowAway;
            try
            {
                if (!ShortcutOn("parentwish")) return false;
                if (TrwHasParent(node, mom)) { r = CheckResult.kBecomeActive; return true; }
                if (node.IsPromised) return false;
                if (TrwAnyParent(node, mom)) PatchCounters()[kTrwParent + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kTrwParent + 2]++; }
            return false;
        }

        // A parent of this sex, dead or alive: with one of them EA offers the wish.
        static bool TrwAnyParent(ActiveDreamNode node, bool mom)
        {
            List<Genealogy> parents = node.Owner.Genealogy.Parents;
            for (int i = 0; i < parents.Count; i++)
            {
                IMiniSimDescription p = parents[i] == null ? null : parents[i].IMiniSimDescription;
                if (p != null && (mom ? p.IsFemale : p.IsMale)) return true;
            }
            return false;
        }

        // EA's answer: only counted, with the switch off.
        static CheckResult TrwParentSeen(CheckResult r, ActiveDreamNode node, bool mom)
        {
            try { if (r == CheckResult.kBecomeActive && !node.IsPromised && !ShortcutOn("parentwish") && !TrwHasParent(node, mom)) PatchCounters()[kTrwParent]++; }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kTrwParent + 2]++; }
            return r;
        }

        public class TrwParentHook
        {
            public static CheckResult MomHook(ActiveDreamNode node)
            {
                CheckResult r;
                return TrwParent(node, true, out r) ? r : TrwParentSeen(MomOrig(node), node, true);
            }
            public static CheckResult MomOrig(ActiveDreamNode node) { return CheckResult.kThrowAway; }  // receives IHaveAMomCheckFunction
            public static CheckResult DadHook(ActiveDreamNode node)
            {
                CheckResult r;
                return TrwParent(node, false, out r) ? r : TrwParentSeen(DadOrig(node), node, false);
            }
            public static CheckResult DadOrig(ActiveDreamNode node) { return CheckResult.kThrowAway; }  // receives IHaveADadCheckFunction
        }
    }
}
