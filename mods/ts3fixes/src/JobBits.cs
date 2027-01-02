using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CelebritySystem;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.RealEstate;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // Ordinary jobs and the doors of their buildings (docs/9703). Ten switches, all ON by default. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   errandtowork      [84080-84082] after handing in a job opportunity elsewhere the Sim goes back to work
    //   meetingunlockall  [84083-84085] every Business Sim at the top holds meetings in all buildings, not only the first in town
    //   fakesickfired     [84086-84088] being fired for a faked sick day counts as being fired
    //   jobpayevent       [84089-84091] bonuses, game pay, meetings, lectures and concerts count as earned money
    //   casesolvedtext    [84092-84094] a solved independent case no longer says it was lost
    //   investwhy         [84095-84097] partnership and buyout are shown greyed out when money is short
    //   doorlinecancel    [84098-84100] a Sim whose order was cancelled leaves the line at the door
    //   drugstextsim      [84101-84103] the moodlet text of the drug trial goes to the Sim who passed out
    //   donatetext        [84104-84106] the message about a donation uses the right grammar
    //   careeruiskip      [84107-84109] job metrics are not worked out for panels nobody looks at
    public static partial class Fixes
    {
        const int kJbtErrand = 84080, kJbtMeet = 84083, kJbtSick = 84086, kJbtPay = 84089, kJbtCase = 84092, kJbtWhy = 84095, kJbtLine = 84098, kJbtDrug = 84101, kJbtGive = 84104, kJbtUi = 84107;
        const BindingFlags kJbtAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). JbtDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool JbtTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void JbtDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool JbtHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sJbtMeetPay = typeof(Business).GetField("kMoneyForHoldingMeetings", kJbtAll), sJbtLecturePay = typeof(Education).GetField("kMoneyForLecture", kJbtAll), sJbtYearPay = typeof(Occupation).GetField("kWorkAnniveraryBonusPay", kJbtAll),
            sJbtPerfUi = typeof(CareerManager).GetField("CareerPerformanceChanged", kJbtAll), sJbtPerf = typeof(Career).GetField("mPerformance", kJbtAll);
        static readonly PropertyInfo sJbtConcertPay = typeof(ShowVenue).GetProperty("ConcertPayAmount", kJbtAll);

        // Runs before ApplyObjShare (ApplyTuned): JbtLineHook does EA's wait itself and never calls a hook below it, so it has to
        // be the innermost one. rhshare / rhsharehh and crowdport (OjsRhHook) then decide first, as without this fix, and come
        // here only for a Sim who really has to stand in EA's line.
        static void ApplyDoorLineCancel()
        {
            if (ShortcutOn("doorlinecancel"))
                Patch(typeof(RabbitHole), "WaitForEnterSlot", new Type[] { typeof(Slot), typeof(Sim) }, typeof(JbtLineHook), "WaitHook", "WaitOrig");
        }

        static void ApplyJobBits()
        {
            if (ShortcutOn("errandtowork"))
                Patch(typeof(RabbitHole.TurnInAtRabbitHole), "InRabbitHole", Type.EmptyTypes, typeof(JbtErrandHook), "InHook", "InOrig");
            if (ShortcutOn("meetingunlockall"))
                Patch(typeof(Business), "GivePromotionRewardObjects", new Type[] { typeof(CareerLevel) }, typeof(JbtMeetHook), "GiveHook", "GiveOrig");
            if (ShortcutOn("fakesickfired"))
                Patch(typeof(Occupation), "LeaveJob", new Type[] { typeof(Career.LeaveJobReason) }, typeof(JbtSickHook), "LeaveHook", "LeaveOrig");
            if (ShortcutOn("jobpayevent") && JbtHave("jobpayevent", sJbtMeetPay, "Business.kMoneyForHoldingMeetings") && JbtHave("jobpayevent", sJbtLecturePay, "Education.kMoneyForLecture") && JbtHave("jobpayevent", sJbtYearPay, "Occupation.kWorkAnniveraryBonusPay")
                && JbtHave("jobpayevent", sJbtConcertPay, "ShowVenue.ConcertPayAmount"))
            {
                Patch(typeof(ProSports), "GameDayEndAlarmHandler", Type.EmptyTypes, typeof(JbtGameHook), "GameHook", "GameOrig");
                Patch(typeof(Occupation), "RegularWorkDayEndAlarmHandler", Type.EmptyTypes, typeof(JbtYearHook), "YearHook", "YearOrig");
                Patch(typeof(Career), "CheckForHolidayBonus", Type.EmptyTypes, typeof(JbtHolidayHook), "HolidayHook", "HolidayOrig");
                Patch(typeof(Business.HoldMeetingInAtRabbitHole), "InRabbitHole", Type.EmptyTypes, typeof(JbtMeetPayHook), "MeetHook", "MeetOrig");
                Patch(typeof(Education.GiveLectureInAtRabbitHole), "InRabbitHole", Type.EmptyTypes, typeof(JbtLectureHook), "LectureHook", "LectureOrig");
                Patch(typeof(ShowVenue.PerformConcert), "InRabbitHole", Type.EmptyTypes, typeof(JbtConcertHook), "ConcertHook", "ConcertOrig");
            }
            if (ShortcutOn("casesolvedtext") && JbtHave("casesolvedtext", sJbtPerf, "Career.mPerformance"))
            {
                Patch(typeof(LawEnforcement.BuildCaseTone), "OnTimePassed", new Type[] { typeof(InteractionInstance), typeof(float), typeof(float) }, typeof(JbtCaseHook), "TimeHook", "TimeOrig");
                Patch(typeof(Occupation), "ShowOccupationTNS", new Type[] { typeof(string) }, typeof(JbtCaseTextHook), "TextHook", "TextOrig");
            }
            if (ShortcutOn("investwhy"))
                Patch(typeof(RabbitHole.InvestInRabbithole.Definition), "Test", new Type[] { typeof(Sim), typeof(RabbitHole), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(JbtWhyHook), "TestHook", "TestOrig");
            if (ShortcutOn("drugstextsim") || ShortcutOn("jobpayevent"))
                Patch(typeof(Medical), "ChooseAndDoRandomExperimentalDrugResult", new Type[] { typeof(Sim), typeof(Sim) }, typeof(JbtDrugHook), "DrugHook", "DrugOrig");  // for drugstextsim
            if (ShortcutOn("donatetext"))
                Patch(typeof(Political), "CampaignDonation", new Type[] { typeof(Sim), typeof(Sim), typeof(float), typeof(bool) }, typeof(JbtGiveHook), "GiveHook", "GiveOrig");
            if (ShortcutOn("careeruiskip") && JbtHave("careeruiskip", sJbtPerfUi, "CareerManager.CareerPerformanceChanged"))
                Patch(typeof(CareerManager), "UpdatePerformanceUI", new Type[] { typeof(Occupation) }, typeof(JbtUiHook), "UiHook", "UiOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Funds after less funds before less what a nested step has accounted for already.
        internal static int JbtOwn(int before, int after, int nested) { return after - before - nested; }

        // The end of EA's text key for a donation: giver first, then the campaign's Sim.
        internal static string JbtGiveKey(bool giverFemale, bool simFemale) { return simFemale ? giverFemale ? "Female_Female" : "Female" : giverFemale ? "_Female" : ""; }

        // ---- errandtowork --------------------------------------------------------------------------------------------------

        public class JbtErrandHook
        {
            public bool InHook()
            {
                RabbitHole.TurnInAtRabbitHole i = (RabbitHole.TurnInAtRabbitHole)(object)this;
                bool job = false;
                try { RabbitHole.TurnInAtRabbitHole.Definition d = i.InteractionDefinition as RabbitHole.TurnInAtRabbitHole.Definition; job = d != null && d.Opportunity != null && d.Opportunity.IsCareer; }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kJbtErrand + 2]++; }
                bool r = InOrig();
                try
                {
                    Sim s = i.Actor;
                    Career c = r && job && s != null ? s.OccupationAsCareer : null;
                    // the shift is on, free will is on as for EA's own way to work, and no order waits
                    if (c == null || c.CareerLoc == null || c.CareerLoc.Owner == null || c.IsAtWork || !c.ShouldBeAtWork() || s.InteractionQueue.GetNextInteraction() != null || !s.IsNPC && AutonomyRestrictions.GetLevel() < AutonomyLevel.Two) return r;
                    if (!JbtTry("errandtowork", kJbtErrand)) return r;
                    InteractionInstance work = c.GetInteractionToTakeSimToWork();
                    JbtDone(work != null && s.InteractionQueue.PushAsContinuation(work, false), kJbtErrand);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kJbtErrand + 2]++; }
                return r;
            }
            public bool InOrig() { return false; }
        }

        // ---- meetingunlockall ----------------------------------------------------------------------------------------------

        public class JbtMeetHook
        {
            public void GiveHook(CareerLevel level)
            {
                GiveOrig(level);
                try
                {
                    Career me = (Career)(object)this;
                    Sim s = me.OwnerDescription == null ? null : me.OwnerDescription.CreatedSim;
                    if (s == null || level == null || level.PromotionRewardData != "UnlockMeetingsOnAllRabbitHoles") return;
                    int added = 0;
                    foreach (Career c in CareerManager.CareerList)
                        foreach (CareerLocation l in c.Locations)
                        {
                            if (l.Owner == null) continue;
                            bool has = false;
                            foreach (InteractionObjectPair p in l.Owner.Interactions)
                            {
                                Business.HoldMeetingInAtRabbitHole.Definition d = p.InteractionDefinition as Business.HoldMeetingInAtRabbitHole.Definition;
                                if (d != null && (d.Actor == null || d.Actor == s)) { has = true; break; }  // null: the business building, open to all of them
                            }
                            if (has) continue;
                            if (added == 0 && !JbtTry("meetingunlockall", kJbtMeet)) return;
                            l.Owner.AddHoldMeetingInAtRabbitHoleInteractionForSim(s);
                            added++;
                        }
                    if (added > 0) JbtDone(true, kJbtMeet);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kJbtMeet + 2]++; }
            }
            public void GiveOrig(CareerLevel level) { }
        }

        // ---- fakesickfired -------------------------------------------------------------------------------------------------

        public class JbtSickHook
        {
            // this overload is for quitting; EA calls it with "fired" for a faked sick day and for a revoked daycare license
            public void LeaveHook(Career.LeaveJobReason reason)
            {
                try
                {
                    Occupation o = (Occupation)(object)this;
                    Sim s = o.OwnerDescription == null ? null : o.OwnerDescription.CreatedSim;
                    if (reason == Career.LeaveJobReason.kFired && s != null && JbtTry("fakesickfired", kJbtSick))
                    {
                        // EA's steps of being fired, without its text: the caller has one of its own
                        Career c = o as Career;
                        if (c != null) s.Motives.ChangeValue(CommodityKind.Fun, c.FiredStressPenalty);
                        EventTracker.SendEvent(new DisgracefulActionEvent(EventTypeId.kSimCommittedDisgracefulAction, s, DisgracefulActionType.JobSetback));
                        EventTracker.SendEvent(new CareerEvent(EventTypeId.kCareerFired, o));
                        EventTracker.SendEvent(new CareerEvent(EventTypeId.kCareerDataChanged, o));
                        JbtDone(true, kJbtSick);
                        o.LeaveJob(false, reason);
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kJbtSick + 2]++; }
                LeaveOrig(reason);
            }
            public void LeaveOrig(Career.LeaveJobReason reason) { }
        }

        // ---- jobpayevent ---------------------------------------------------------------------------------------------------

        static int sJbtNested;  // money the inner end-of-day step moved, for the game day around it

        static int JbtFunds(SimDescription d) { return d == null || d.Household == null ? 0 : d.Household.FamilyFunds; }

        static void JbtPaid(Sim s, int amount, GotPaidEvent.PayType kind)
        {
            if (s == null || amount <= 0 || !JbtTry("jobpayevent", kJbtPay)) return;
            EventTracker.SendEvent(new GotPaidEvent(s, amount, kind));
            JbtDone(true, kJbtPay);
        }

        public class JbtGameHook
        {
            public void GameHook()
            {
                SimDescription d = ((Occupation)(object)this).OwnerDescription;
                int before = JbtFunds(d);
                sJbtNested = 0;
                GameOrig();
                try { if (d != null) JbtPaid(d.CreatedSim, JbtOwn(before, JbtFunds(d), sJbtNested), GotPaidEvent.PayType.kCareerNormalPay); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kJbtPay + 2]++; }
            }
            public void GameOrig() { }
        }

        public class JbtYearHook
        {
            public void YearHook()
            {
                Occupation o = (Occupation)(object)this;
                SimDescription d = o.OwnerDescription;
                Anniversary a = o.WorkAnniversary;
                bool due = a != null && a.ShouldCelebrate;
                int before = JbtFunds(d);
                YearOrig();
                try
                {
                    sJbtNested += JbtFunds(d) - before;
                    if (due && !a.ShouldCelebrate && d != null && JbtFunds(d) > before) JbtPaid(d.CreatedSim, (int)sJbtYearPay.GetValue(null) * a.AnniversaryCount, GotPaidEvent.PayType.kCareerBonus);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kJbtPay + 2]++; }
            }
            public void YearOrig() { }
        }

        public class JbtHolidayHook
        {
            public void HolidayHook()
            {
                SimDescription d = ((Occupation)(object)this).OwnerDescription;
                int before = JbtFunds(d);
                HolidayOrig();
                try { if (d != null) JbtPaid(d.CreatedSim, JbtOwn(before, JbtFunds(d), 0), GotPaidEvent.PayType.kCareerBonus); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kJbtPay + 2]++; }
            }
            public void HolidayOrig() { }
        }

        public class JbtMeetPayHook
        {
            public bool MeetHook()
            {
                Sim s = ((InteractionInstance)(object)this).InstanceActor;
                Business b = s == null ? null : s.Occupation as Business;
                int held = b == null ? 0 : b.MeetingsHeldToday;
                bool r = MeetOrig();
                try { if (r && b != null && b.MeetingsHeldToday > held) JbtPaid(s, (int)sJbtMeetPay.GetValue(null), GotPaidEvent.PayType.kCareerBonus); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kJbtPay + 2]++; }
                return r;
            }
            public bool MeetOrig() { return false; }
        }

        public class JbtLectureHook
        {
            public bool LectureHook()
            {
                Sim s = ((InteractionInstance)(object)this).InstanceActor;
                bool r = LectureOrig();
                try { if (r && s != null && s.Occupation is Education) JbtPaid(s, (int)sJbtLecturePay.GetValue(null), GotPaidEvent.PayType.kCareerBonus); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kJbtPay + 2]++; }
                return r;
            }
            public bool LectureOrig() { return false; }
        }

        public class JbtConcertHook
        {
            public bool ConcertHook()
            {
                InteractionInstance i = (InteractionInstance)(object)this;
                Music m = i.InstanceActor == null ? null : i.InstanceActor.Occupation as Music;
                int done = m == null ? 0 : m.ConcertsPerformed;
                bool r = ConcertOrig();
                try { if (m != null && m.ConcertsPerformed > done && m.CurLevel.Level >= Music.LevelToGetPaidForConcerts) JbtPaid(i.InstanceActor, (int)sJbtConcertPay.GetValue(i.Target, null), GotPaidEvent.PayType.kCareerBonus); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kJbtPay + 2]++; }
                return r;
            }
            public bool ConcertOrig() { return false; }
        }

        // ---- casesolvedtext ------------------------------------------------------------------------------------------------

        static Occupation sJbtCaseJob;
        static string sJbtCaseText, sJbtCaseOther;  // EA's text of the lost case, held back; the last other text, passed on (read by casesolvedtext_force)
        const string kJbtCaseLost = "Gameplay/Careers/LawEnforcement/BuildCaseTone:BuildCaseSuccessText";  // EA's name for it, the text is the one of a failure

        public class JbtCaseHook
        {
            public void TimeHook(InteractionInstance i, float total, float delta)
            {
                Career c = ((CareerTone)(object)this).Career;
                float before = c == null ? 0f : c.Performance;
                sJbtCaseJob = c;
                sJbtCaseText = null;
                try { TimeOrig(i, total, delta); }
                finally { sJbtCaseJob = null; }
                try
                {
                    string text = sJbtCaseText;
                    if (text == null) return;
                    sJbtCaseText = null;
                    // solved: EA has added the performance, but both ends use the text of the failure, and the game has no other one
                    if (c.Performance > before && JbtTry("casesolvedtext", kJbtCase))
                    {
                        text = c.OwnerDescription.FirstName + " built an independent case, and this time it stuck. The boss is impressed.";
                        JbtDone(true, kJbtCase);
                    }
                    c.ShowOccupationTNS(text);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kJbtCase + 2]++; }
            }
            public void TimeOrig(InteractionInstance i, float total, float delta) { }
        }

        public class JbtCaseTextHook
        {
            public void TextHook(string text)
            {
                if (sJbtCaseJob != null && (object)this == (object)sJbtCaseJob)
                {
                    // only EA's text of the lost case waits for the end; any other one (buildcase, docs/12603, shows the game's own praise) is right as it is
                    if (text == Localization.LocalizeString(sJbtCaseJob.OwnerDescription.IsFemale, kJbtCaseLost)) { sJbtCaseText = text; return; }
                    sJbtCaseOther = text;
                }
                TextOrig(text);
            }
            public void TextOrig(string text) { }
        }

        // ---- investwhy -----------------------------------------------------------------------------------------------------

        public class JbtWhyHook
        {
            public bool TestHook(Sim a, RabbitHole target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                bool r = TestOrig(a, target, isAutonomous, ref tip);
                try
                {
                    if (r || isAutonomous || tip != null || a == null || a.Household == null || !target.RabbitHoleTuning.kCanInvestHere || a.SimDescription.DeathStyle != SimDescription.DeathType.None || !a.Household.RealEstateManager.HasBeenFixedupInHomeworld) return r;
                    bool buyout = ((RabbitHole.InvestInRabbithole.Definition)(object)this).IsBuyout;
                    PropertyData p = a.Household.RealEstateManager.FindProperty(target);
                    if (buyout ? p == null || p.IsFullOwner : p != null) return r;  // money is not the reason
                    if (!JbtTry("investwhy", kJbtWhy)) return r;
                    tip = InteractionInstance.CreateTooltipCallback(Localization.LocalizeString(a.IsFemale, "Gameplay/Interactions/InteractionInstance:CantAfford"));
                    JbtDone(tip != null, kJbtWhy);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kJbtWhy + 2]++; }
                return r;
            }
            public bool TestOrig(Sim a, RabbitHole target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        // ---- doorlinecancel ------------------------------------------------------------------------------------------------

        public class JbtLineHook
        {
            public void WaitHook(Slot slot, Sim s)
            {
                if (!ShortcutOn("doorlinecancel") || s == null || s.IsInRidingPosture)
                {
                    WaitOrig(slot, s);
                    if (s != null && s.HasExitReason(ExitReason.Default)) PatchCounters()[kJbtLine]++;
                    return;
                }
                // EA's method with one more way out: the order was cancelled. The caller then takes the Sim off the lists.
                RabbitHole h = ((RabbitHole)(object)this).RabbitHoleProxy;
                DateAndTime since = SimClock.CurrentTime();
                ObjectGuid first, now;
                h.ReservedEnterSlotsPerPerson.TryGetValue(slot, out first);
                List<ObjectGuid> line;
                if (!h.WaitingToEnterSims.TryGetValue(slot, out line)) h.WaitingToEnterSims.Add(slot, line = new List<ObjectGuid>());
                line.Add(s.ObjectId);
                while (h.ReservedEnterSlotsPerPerson.TryGetValue(slot, out now) || h.ReservedEnterSlots.Contains(slot))
                {
                    s.LoopIdle();
                    Simulator.Sleep(10u);
                    if (now == s.ObjectId) { h.ReservedEnterSlots.Add(slot); return; }
                    if (s.HasExitReason(ExitReason.Default)) { JbtDone(true, kJbtLine); return; }
                    if (SimClock.ElapsedTime(TimeUnit.Minutes, since) > 15f)
                    {
                        h.ReservedEnterSlots.Remove(slot);
                        if (now == first && now != ObjectGuid.InvalidObjectGuid) { h.ReservedEnterSlotsPerPerson.Remove(slot); continue; }
                        first = now;
                        since = SimClock.CurrentTime();
                    }
                }
                h.ReservedEnterSlots.Add(slot);
                h.ReservedEnterSlotsPerPerson.Add(slot, s.ObjectId);
            }
            public void WaitOrig(Slot slot, Sim s) { }
        }

        // ---- drugstextsim, and the pay of the trial for jobpayevent ----------------------------------------------------------

        public class JbtDrugHook
        {
            public float DrugHook(Sim actor, Sim target)
            {
                SimDescription d = actor == null ? null : actor.SimDescription;
                int before = JbtFunds(d);
                bool was = target != null && target.BuffManager.HasElement(BuffNames.KnockedOut);
                float r = DrugOrig(actor, target);
                try
                {
                    if (d != null) JbtPaid(actor, JbtOwn(before, JbtFunds(d), 0), GotPaidEvent.PayType.kCareerBonus);
                    BuffInstance b = was || target == null || target == actor ? null : target.BuffManager.GetElement(BuffNames.KnockedOut);
                    if (b == null || !JbtTry("drugstextsim", kJbtDrug)) return r;
                    b.mDescription = "Gameplay/Excel/buffs/BuffList:KnockedOutByExperiment";  // EA's text, on the Sim EA put to sleep
                    JbtDone(true, kJbtDrug);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kJbtDrug + 2]++; }
                return r;
            }
            public float DrugOrig(Sim actor, Sim target) { return 0f; }
        }

        // ---- donatetext ----------------------------------------------------------------------------------------------------

        public class JbtGiveHook
        {
            public static void GiveHook(Sim actor, Sim target, float amount, bool show)
            {
                bool wrong = show && actor != null && target != null && actor.IsFemale != target.IsFemale && target.IsFemale && JbtTry("donatetext", kJbtGive);
                GiveOrig(actor, target, amount, show && !wrong);
                if (!wrong) return;
                try
                {
                    // EA tests the giver twice, so a woman who gives to a man gets the text for two women
                    Political p = actor.Occupation as Political;
                    string text = Localization.LocalizeString("Gameplay/Careers/Political:DonateText" + JbtGiveKey(true, false), target, (int)Math.Round(amount, 0), actor, p.CampaignMoneyRaised);
                    StyledNotification.Show(new StyledNotification.Format(text, ObjectGuid.InvalidObjectGuid, actor.ObjectId, StyledNotification.NotificationStyle.kGameMessagePositive));
                    JbtDone(true, kJbtGive);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kJbtGive + 2]++; }
            }
            public static void GiveOrig(Sim actor, Sim target, float amount, bool show) { }
        }

        // ---- careeruiskip --------------------------------------------------------------------------------------------------

        public class JbtUiHook
        {
            public void UiHook(Occupation o)
            {
                // the method only hands its numbers to the panel of the selected Sim
                try { if (sJbtPerfUi.GetValue(this) == null && JbtTry("careeruiskip", kJbtUi)) { JbtDone(true, kJbtUi); return; } }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kJbtUi + 2]++; }
                UiOrig(o);
            }
            public void UiOrig(Occupation o) { }
        }
    }
}
