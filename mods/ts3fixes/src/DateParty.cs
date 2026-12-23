using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // Dates and parties that end in the middle (docs/12230). Five switches, all ON by default. No tuning value changes and no number
    // of our own. [verified, decompiled; moodlet and date values read from the shipped GameplayData.package]. Counters: would / fixed / errors.
    //
    //   partybuffstay   [114550-114552] Awesome Party and Life of the Party run out (EA: 180 min) after NPC parties and parties cut off
    //   dateownleave    [114553-114555] a good date gives its result when the own Sim falls asleep or goes where the group can't come
    //   datehalfresult  [114556-114558] the Bad Date moodlet goes with the lost liking
    //   dateageup       [114559-114561] the date ends without result when the two no longer fit by EA's age rule
    //   partyswitchlot  [114562-114564] the party of a family that isn't played goes on, without its notices
    public static partial class Fixes
    {
        const int kDatBuff = 114550, kDatOwn = 114553, kDatHalf = 114556, kDatAge = 114559, kDatLot = 114562;
        const BindingFlags kDatAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). DatDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool DatTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void DatDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool DatHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        delegate void DatScoreFn(Sim participant, GroupingSituation.LeavingReasons reason, bool showGroupResult);
        delegate GroupingSituation.HappinessLevel DatLevelFn(Sim participant, bool isDate);
        delegate bool DatReasonFn(GroupingSituation.LeavingReasons reason, Sim participant);
        delegate void DatShowFn(IEnumerable<Sim> left, GroupingSituation.HappinessLevel level, bool showTNS);

        static readonly List<Sim> sDatAsked = new List<Sim>();  // Sims whose player is asked, right now, whether they leave the group
        static HouseParty sDatParty;  // the party whose beginning or end is being told
        static EventListener sDatAged;

        static void ApplyDateParty()
        {
            // Not behind the switches: the pass and the listener ask for them.
            World.OnWorldLoadFinishedEventHandler -= DatLoaded;
            World.OnWorldLoadFinishedEventHandler += DatLoaded;
            if (ShortcutOn("partybuffstay"))
            {
                Patch(typeof(HostedSituation), "CleanUp", Type.EmptyTypes, typeof(DatOverHook), "OverHook", "OverOrig");
                Patch(typeof(NpcParty), "OnSimGoingHome", new Type[] { typeof(Sim) }, typeof(DatHomeHook), "HomeHook", "HomeOrig");
            }
            if (ShortcutOn("dateownleave"))
            {
                Patch(typeof(GroupingSituation), "LeaveGroup", new Type[] { typeof(Sim), typeof(GroupingSituation.LeavingReasons) }, typeof(DatLeaveHook), "LeaveHook", "LeaveOrig");
                Patch(typeof(GroupingSituation), "ConfirmLeaveGroup", new Type[] { typeof(Sim), typeof(string) }, typeof(DatAskHook), "AskHook", "AskOrig");
            }
            if (ShortcutOn("datehalfresult"))
                Patch(typeof(GroupingSituation), "OnParticipantRemoved", new Type[] { typeof(Sim), typeof(GroupingSituation.LeavingReasons) }, typeof(DatOutHook), "OutHook", "OutOrig");
            if (ShortcutOn("partyswitchlot"))
            {
                Patch(typeof(HouseParty.Prepare), "Init", new Type[] { typeof(HouseParty) }, typeof(DatReadyHook), "ReadyHook", "ReadyOrig");
                Patch(typeof(HouseParty.Happening), "Init", new Type[] { typeof(HouseParty) }, typeof(DatBeginHook), "BeginHook", "BeginOrig");
                Patch(typeof(HouseParty), "OnStartedPartyFinishes", Type.EmptyTypes, typeof(DatEndHook), "EndHook", "EndOrig");
                Patch(typeof(StyledNotification), "Show", new Type[] { typeof(StyledNotification.Format), typeof(string) }, typeof(DatNoticeHook), "ShowHook", "ShowOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // The leaving of the own Sim that is to be scored: asleep, or the player has just agreed to leave the group for a place it
        // can't enter. "End Date" and all other ways out stay EA's.
        internal static bool DatOwn(bool selectable, bool userDirected, bool asleep, bool asked) { return selectable && userDirected && (asleep || asked); }

        // Only a result that EA itself would call good.
        internal static bool DatGood(int level) { return level == DatingFixCore.kHappy; }

        // The half result: the own Sim is taken out and scored as unhappy, and the other one is no played Sim (two played: dateresult).
        internal static bool DatHalf(bool selectable, bool otherSelectable, bool show, int level) { return selectable && !otherSelectable && show && level == DatingFixCore.kUnhappy; }

        // ---- partybuffstay -----------------------------------------------------------------------------------------------

        static BuffInstance DatPaused(Sim s, BuffNames n)
        {
            BuffInstance b = s == null || s.HasBeenDestroyed || s.BuffManager == null ? null : s.BuffManager.GetElement(n);
            return b != null && b.mTimeoutPaused ? b : null;
        }

        // EA's own clean-up of a party that ends normally, for one Sim: both timers start and his cheers are forgotten.
        static void DatRunOut(Sim s)
        {
            if (s == null || s.HasBeenDestroyed || s.BuffManager == null) return;
            bool paused = DatPaused(s, BuffNames.AwesomeParty) != null || DatPaused(s, BuffNames.TheLifeOfTheParty) != null;
            if (!paused && (s.PartyAnimalWooList == null || s.PartyAnimalWooList.Count == 0)) return;
            if (!DatTry("partybuffstay", kDatBuff)) return;
            s.BuffManager.UnpauseBuff(BuffNames.TheLifeOfTheParty);
            s.BuffManager.UnpauseBuff(BuffNames.AwesomeParty);
            if (s.PartyAnimalWooList != null) s.PartyAnimalWooList.Clear();
            DatDone(DatPaused(s, BuffNames.AwesomeParty) == null && DatPaused(s, BuffNames.TheLifeOfTheParty) == null, kDatBuff);
        }

        static void DatRunOut(List<Sim> l) { if (l != null) foreach (Sim s in l.ToArray()) DatRunOut(s); }

        public class DatOverHook
        {
            public void OverHook()
            {
                try
                {
                    Party p = (object)this as Party;
                    if (p != null)
                    {
                        DatRunOut(p.Host);
                        DatRunOut(p.OtherHosts);
                        DatRunOut(p.Guests);
                        DatRunOut(p.SimsWhoLeftParty);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDatBuff + 2]++; }
                OverOrig();
            }
            public void OverOrig() { }
        }

        public class DatHomeHook
        {
            public void HomeHook(Sim sim)
            {
                HomeOrig(sim);
                try { DatRunOut(sim); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDatBuff + 2]++; }
            }
            public void HomeOrig(Sim sim) { }
        }

        // ---- dateownleave ------------------------------------------------------------------------------------------------

        // The result EA would give this dater now, by EA's own methods and values.
        static int DatLevel(GroupingSituation g, Sim s, GroupingSituation.LeavingReasons reason)
        {
            DatLevelFn f = (DatLevelFn)Bind(typeof(DatLevelFn), g, sDfHappiness);
            bool early = SimClock.ElapsedTime(TimeUnit.Hours, (DateAndTime)sDfDateStart.GetValue(g)) < GroupingSituation.kMinimumTimeForSuccessfulDate;
            return DatingFixCore.DateLevel((int)f(s, true), early, g.Count, (int)reason);
        }

        // Before the own Sim is gone: a good date is scored as "End Date" scores it, once. The leaving itself gives nothing (EA).
        static void DatOwnLeave(GroupingSituation g, Sim s, GroupingSituation.LeavingReasons reason)
        {
            if (s == null || !g.RomanticGrouping || !DatOwn(s.IsSelectable, reason == GroupingSituation.LeavingReasons.UserDirected, s.IsSleeping, sDatAsked.Contains(s))) return;
            Sim other;
            if (g.Leader == null || !g.Leader.IsSelectable || !g.IsSimInDate(s, out other) || other == null || other.HasBeenDestroyed || !g.IsSimInGroup(other)) return;
            Sim who = other.IsSelectable && other == g.Leader ? s : other;  // EA scores a played leader never
            if (!DatGood(DatLevel(g, who, GroupingSituation.LeavingReasons.Disband))) return;
            if (!DatTry("dateownleave", kDatOwn)) return;
            DatScoreFn score = (DatScoreFn)Bind(typeof(DatScoreFn), g, typeof(GroupingSituation).GetMethod("ScoreDateParticipant", kDatAll));
            score(who, GroupingSituation.LeavingReasons.Disband, true);
            DatDone(true, kDatOwn);
        }

        public class DatLeaveHook
        {
            public void LeaveHook(Sim participant, GroupingSituation.LeavingReasons reason)
            {
                try { DatOwnLeave((GroupingSituation)(object)this, participant, reason); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDatOwn + 2]++; }
                LeaveOrig(participant, reason);
            }
            public void LeaveOrig(Sim participant, GroupingSituation.LeavingReasons reason) { }
        }

        public class DatAskHook
        {
            public bool AskHook(Sim s, string key)
            {
                sDatAsked.Add(s);
                try { return AskOrig(s, key); }
                finally { sDatAsked.Remove(s); }
            }
            public bool AskOrig(Sim s, string key) { return false; }
        }

        // ---- datehalfresult ----------------------------------------------------------------------------------------------

        static bool DatHalfNow(GroupingSituation g, Sim s, GroupingSituation.LeavingReasons reason)
        {
            Sim other;
            if (s == null || !s.IsSelectable || !g.RomanticGrouping || g.Leader == null || !g.Leader.IsSelectable || !g.IsSimInDate(s, out other) || other == null || other.IsSelectable) return false;
            if (!((DatReasonFn)Bind(typeof(DatReasonFn), g, sDfScoreReason))(reason, s)) return false;
            return DatHalf(true, false, true, DatLevel(g, s, reason));
        }

        public class DatOutHook
        {
            public void OutHook(Sim participant, GroupingSituation.LeavingReasons reason)
            {
                GroupingSituation g = (GroupingSituation)(object)this;
                bool half = false;
                try { half = DatHalfNow(g, participant, reason); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDatHalf + 2]++; }
                OutOrig(participant, reason);
                if (!half) return;
                try
                {
                    if (g.Participants == null || !DatTry("datehalfresult", kDatHalf)) return;
                    // EA's own next line for a dater who isn't played: the notice, and the moodlet for each played member
                    ((DatShowFn)Bind(typeof(DatShowFn), g, sDfShowResult))(new List<Sim>(g.Participants), GroupingSituation.HappinessLevel.Unhappy, true);
                    DatDone(true, kDatHalf);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDatHalf + 2]++; }
            }
            public void OutOrig(Sim participant, GroupingSituation.LeavingReasons reason) { }
        }

        // ---- dateageup ---------------------------------------------------------------------------------------------------

        static void DatFits(Sim s)
        {
            GroupingSituation g = s == null || s.HasBeenDestroyed ? null : s.GetSituationOfType<GroupingSituation>();
            Sim other;
            if (g == null || !g.RomanticGrouping || !g.IsSimInDate(s, out other)) return;
            SimDescription a = s.SimDescription, b = other.SimDescription;
            if (DatingFixCore.DateAge(a.YoungAdultOrAbove, b.YoungAdultOrAbove, a.Teen, b.Teen) || !DatTry("dateageup", kDatAge)) return;
            g.Exit();  // EA's silent end: nobody is scored
            DatDone(s.GetSituationOfType<GroupingSituation>() != g, kDatAge);
        }

        static ListenerAction DatAged(Event e)
        {
            try
            {
                SimDescriptionEvent d = e as SimDescriptionEvent;
                if (d != null && d.SimDescription != null) DatFits(d.SimDescription.CreatedSim);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kDatAge + 2]++; }
            return ListenerAction.Keep;
        }

        // ---- partyswitchlot ----------------------------------------------------------------------------------------------

        public class DatReadyHook
        {
            public void ReadyHook(HouseParty parent)
            {
                HouseParty was = sDatParty;
                sDatParty = parent;
                try { ReadyOrig(parent); }
                finally { sDatParty = was; }
            }
            public void ReadyOrig(HouseParty parent) { }
        }

        public class DatBeginHook
        {
            public void BeginHook(HouseParty parent)
            {
                HouseParty was = sDatParty;
                sDatParty = parent;
                try { BeginOrig(parent); }
                finally { sDatParty = was; }
            }
            public void BeginOrig(HouseParty parent) { }
        }

        public class DatEndHook
        {
            public void EndHook()
            {
                HouseParty was = sDatParty;
                sDatParty = (HouseParty)(object)this;
                try { EndOrig(); }
                finally { sDatParty = was; }
            }
            public void EndOrig() { }
        }

        // Every notice of a party carries EA's party picture; other notices that come up in the same moment are shown.
        public class DatNoticeHook
        {
            public static StyledNotification ShowHook(StyledNotification.Format format, string overrideThumbnailPngName)
            {
                HouseParty p = sDatParty;
                if (p != null && overrideThumbnailPngName == "w_party")
                {
                    try
                    {
                        if (p.Host != null && Household.ActiveHousehold != null && p.Host.Household != Household.ActiveHousehold && DatTry("partyswitchlot", kDatLot))
                        {
                            DatDone(true, kDatLot);
                            return null;
                        }
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kDatLot + 2]++; }
                }
                return ShowOrig(format, overrideThumbnailPngName);
            }
            public static StyledNotification ShowOrig(StyledNotification.Format format, string overrideThumbnailPngName) { return null; }
        }

        // ---- after a load ------------------------------------------------------------------------------------------------

        static void DatLoaded(object sender, EventArgs e)
        {
            sDatAsked.Clear();
            sDatParty = null;
            try
            {
                if (sDatAged != null) EventTracker.RemoveListener(sDatAged);
                sDatAged = EventTracker.AddListener(EventTypeId.kSimAgeTransition, DatAged);
                if (AlarmManager.Global != null) AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, DatSweep, "Ts3Fixes.DateParty", AlarmType.NeverPersisted, null);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kDatAge + 2]++; }
        }

        public static void DatSweep()
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                try { DatClear(s); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDatBuff + 2]++; }
                try { DatFits(s); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDatAge + 2]++; }
            }
        }

        // A stopped timer of one of the two moodlets while the Sim belongs to no party: left behind by a party that is over.
        public static void DatClear(Sim s)
        {
            if (s == null || s.HasBeenDestroyed || s.Autonomy == null || s.Autonomy.SituationComponent == null) return;
            if (DatPaused(s, BuffNames.AwesomeParty) == null && DatPaused(s, BuffNames.TheLifeOfTheParty) == null || Party.IsGuestOrHostAtAParty(s) || !DatTry("partybuffstay", kDatBuff)) return;
            if (DatPaused(s, BuffNames.AwesomeParty) != null) s.BuffManager.RemoveElement(BuffNames.AwesomeParty);
            if (DatPaused(s, BuffNames.TheLifeOfTheParty) != null) s.BuffManager.RemoveElement(BuffNames.TheLifeOfTheParty);
            if (s.PartyAnimalWooList != null) s.PartyAnimalWooList.Clear();
            DatDone(DatPaused(s, BuffNames.AwesomeParty) == null && DatPaused(s, BuffNames.TheLifeOfTheParty) == null, kDatBuff);
        }
    }
}
