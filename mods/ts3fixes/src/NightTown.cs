using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using AutonomyT = Sims3.Gameplay.Autonomy.Autonomy;

namespace Ts3Fixes
{
    // Townies at night (docs/11501). Only Sims the player does not control, and only what they choose themselves.
    //   npcgrouphome  [102010-102012] a group of townies ends when its visit is over, so everybody can choose a place again, home too
    //   nightlifestay [102013-102015] from bed time on an open bar or club keeps the guests EA's table wants there; the others go
    //                 home, with or without a home lot, and nobody is called out of bed for a visit he would have to leave at once
    // Counters: would / fixed / errors each, in that order. Which part acted: [102016] group ended after EA's visit length,
    // [102017] at a closed venue, [102018] members apart, [102019] everybody at home; [102020] guest stays, [102021] push home added
    // for a Sim without a home lot, [102022] push of a core mod taken off a homeless vampire, [102023] visit not offered at bed time.
    public static partial class Fixes
    {
        const int kNtnGroup = 102010, kNtnStay = 102013;
        const int kNtnLong = 102016, kNtnClosed = 102017, kNtnApart = 102018, kNtnHome = 102019;
        const int kNtnKept = 102020, kNtnPush = 102021, kNtnUnpush = 102022, kNtnAsleep = 102023;

        static MethodInfo sNtnCount;   // Lot.NumSimsGoingToOrAtThisLot (private)
        static FieldInfo sNtnChance;   // Lot.mRandomChanceThatChangesOnceADay (private)
        static FieldInfo sNtnSleep;    // Sim.kTypicalNumHoursToSleep (private tunable, shipped 8), read at use
        // The worker may not ask the switch table: the last answer of the sim thread.
        static volatile bool sNtnOn;

        static void ApplyNightTown()
        {
            if (ShortcutOn("npcgrouphome"))
            {
                Patch(typeof(GroupingSituation), "ValidateGroupCallback", Type.EmptyTypes, typeof(NtnGroupHook), "ValidateHook", "ValidateOrig");  // for npcgrouphome
                World.OnWorldQuitEventHandler += delegate { sNtnVisits.Clear(); };
            }
            if (ShortcutOn("nightlifestay"))
            {
                PropertyInfo p = typeof(Lot).GetProperty("NumSimsGoingToOrAtThisLot", kNtnAll);
                sNtnCount = p == null ? null : p.GetGetMethod(true);
                sNtnChance = typeof(Lot).GetField("mRandomChanceThatChangesOnceADay", kNtnAll);
                sNtnSleep = typeof(Sim).GetField("kTypicalNumHoursToSleep", kNtnAll);
                if (!NtnHave("nightlifestay", sNtnSleep, "Sim.kTypicalNumHoursToSleep")) return;
                if (!NtnHave("nightlifestay", sNtnCount, "Lot.NumSimsGoingToOrAtThisLot") || !NtnHave("nightlifestay", sNtnChance, "Lot.mRandomChanceThatChangesOnceADay")) return;
                Patch(typeof(Sim), "get_IsTimeForBed", Type.EmptyTypes, typeof(NtnBedHook), "BedHook", "BedOrig");  // for nightlifestay
                Patch(typeof(Sim.GoToVirtualHomeMeta.Definition), "CalculateScore", null, typeof(NtnVhomeHook), "ScoreHook", "ScoreOrig");
                Patch(typeof(Lot), "HowMuchItWantsSimToCome", new Type[] { typeof(Sim), typeof(float) }, typeof(NtnWantHook), "WantHook", "WantOrig");
            }
        }

        const BindingFlags kNtnAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). NtnDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool NtnTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void NtnDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool NtnHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }

        // ---- npcgrouphome ------------------------------------------------------------------------------------------------

        // Pure: why does this group end now? 0 = it goes on. underWay: a member is on his way to another lot.
        internal static int NtnGroupEnds(bool underWay, bool sameLot, bool atHome, bool closed, float hoursHere, float length)
        {
            if (underWay) return 0;
            if (!sameLot) return kNtnApart;
            if (atHome) return kNtnHome;
            if (closed) return kNtnClosed;
            return length > 0f && hoursHere >= length ? kNtnLong : 0;
        }

        // The visit of a group: since when is the leader on this lot, and how long does he want to stay. Not saved: after a load it
        // starts again. Groups that are gone are dropped at the next group's check.
        sealed class NtnVisit { public ulong Lot; public DateAndTime Since; public float Length; }
        static readonly Dictionary<GroupingSituation, NtnVisit> sNtnVisits = new Dictionary<GroupingSituation, NtnVisit>();

        // EA's rule for buildings (RabbitHole.GetNumHoursToWait) with the row of this place: the table has a length for lots too.
        static float NtnLength(Lot lot)
        {
            MetaAutonomyTuning t = MetaAutonomyManager.GetTuning(lot.GetMetaAutonomyVenueType());
            return t == null || !(t.MaxLength > 0f) ? 0f : RandomUtil.RandomFloatGaussianDistribution(t.MinLength, t.MaxLength);
        }

        static NtnVisit NtnVisitOf(GroupingSituation g, Lot lot)
        {
            NtnVisit v;
            if (sNtnVisits.TryGetValue(g, out v) && v.Lot == lot.LotId) return v;
            List<GroupingSituation> gone = null;
            foreach (GroupingSituation k in sNtnVisits.Keys)
                if (k.Participants == null) { if (gone == null) gone = new List<GroupingSituation>(); gone.Add(k); }
            if (gone != null) foreach (GroupingSituation k in gone) sNtnVisits.Remove(k);
            v = new NtnVisit();
            v.Lot = lot.LotId;
            v.Since = SimClock.CurrentTime();
            v.Length = lot.IsCommunityLot ? NtnLength(lot) : 0f;
            sNtnVisits[g] = v;
            return v;
        }

        // On the way: in the street, or busy with something on another lot.
        static bool NtnUnderWay(Sim s)
        {
            if (s.LotCurrent == null || s.LotCurrent.IsWorldLot) return true;
            InteractionInstance i = s.CurrentInteraction;
            if (i == null) return false;
            Lot to = i.GetTargetLot();
            return i is VisitCommunityLot || i is GoHome || to != null && !to.IsWorldLot && to != s.LotCurrent;
        }

        static int NtnGroupOver(GroupingSituation g)
        {
            Sim lead = g.Leader;
            if (g.Participants == null || lead == null || lead.LotCurrent == null) return 0;
            bool way = false, same = true, home = true;
            foreach (Sim s in g.Participants)
            {
                if (IsPlayerSim(s)) return 0;  // a played Sim in it, or one we know nothing about
                way |= NtnUnderWay(s);
                same &= s.LotCurrent == lead.LotCurrent;
                home &= s.LotCurrent == s.LotHome || s.LotCurrent == s.VirtualLotHome;
            }
            if (way) return 0;
            Lot lot = lead.LotCurrent;
            NtnVisit v = NtnVisitOf(g, lot);
            return NtnGroupEnds(false, same, home, lot.IsCommunityLot && !lot.IsOpenVenue(), SimClock.ElapsedTime(TimeUnit.Hours, v.Since), v.Length);
        }

        public class NtnGroupHook
        {
            public void ValidateHook()
            {
                GroupingSituation g = (GroupingSituation)(object)this;
                try
                {
                    int why = NtnGroupOver(g);
                    if (why != 0 && NtnTry("npcgrouphome", kNtnGroup))
                    {
                        sNtnVisits.Remove(g);
                        g.Exit();  // as EA's own check ends a group of one
                        PatchCounters()[why]++;
                        NtnDone(g.Participants == null, kNtnGroup);
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kNtnGroup + 2]++; }
                ValidateOrig();
            }
            public void ValidateOrig() { }
        }

        // ---- nightlifestay -----------------------------------------------------------------------------------------------

        // Pure: does a shift of these days follow the coming wake-up? start and wake are hours of the day, toWake the hours until then,
        // now the hour of now. The day is the one on which the shift begins. day(n) = is the day n days from today a work day.
        internal static int NtnShiftDay(float now, float toWake, float wake, float start)
        {
            float gap = start - wake;
            if (gap < 0f) gap += 24f;
            return (int)((now + toWake + gap) / 24f);
        }

        // Work or school that really begins after this night.
        static bool NtnShift(Sim s)
        {
            Occupation o = s.GetNextWakeupCareer();
            if (o == null || !(o.StartTime >= 0f) || o.IsDayOff) return false;
            float to = o.HoursUntilWakeupTime;
            if (!(to <= 24f)) return false;
            int days = NtnShiftDay(SimClock.HoursPassedOfDay, to, o.WakeupTime, o.StartTime);
            return (o.DaysOfWeekToWork & SimClock.Add(SimClock.CurrentTime(), TimeUnit.Days, days).DayOfWeek) != 0;
        }

        // Pure: open past midnight, as every bar, lounge and dance club in EA's table is.
        internal static bool NtnNight(bool open, bool hasHours, float opens, float closes) { return open && hasHours && closes < opens; }

        static bool NtnNightVenue(Lot l)
        {
            float opens = 0f, closes = 0f;
            return l != null && l.IsCommunityLot && NtnNight(l.IsOpenVenue(), l.GetHoursOfOperation(ref opens, ref closes), opens, closes);
        }

        // May this townie be out after bed time at all? EA sends no child or teen to the nightlife (SharedVisitTests).
        static bool NtnMayStayOut(Sim s) { return s.IsHuman && s.SimDescription.YoungAdultOrAbove && !NtnShift(s); }

        delegate int NtnIntFn();
        static bool NtnLeaving(Sim s)
        {
            InteractionInstance i = s.CurrentInteraction;
            return i is GoHome || i is Sim.GoToVirtualHomeMeta || i is Sim.GoToVirtualHome || i is Sim.GoToVirtualHome.GoToVirtualHomeInternal;
        }

        // Would EA call him here now, if he were not here yet? The same count, number and rule as for the Sims it calls, so never more
        // than those. Who already goes home does not count: they leave one by one.
        static bool NtnWanted(Sim s, Lot l)
        {
            int others = ((NtnIntFn)Fixes.Bind(typeof(NtnIntFn), l, sNtnCount))() - 1;
            foreach (Sim o in l.GetAllActors()) if (o != s && NtnLeaving(o)) others--;
            float want = AutonomyT.GetDesiredNumSimsForMetaObject(l, MetaAutonomyManager.GetTuning(l.GetMetaAutonomyVenueType()), SimClock.HoursPassedOfDay, true);
            Gig gig = l.GetScheduledGigForToday();
            if (gig != null)
            {
                float until = SimClock.HoursUntil(gig.StartTime);
                if (until < 2f && until > 0f) want = gig.DesiredAudienceSize;  // EA's rule before a show (Lot.HowMuchItWantsSimToCome)
            }
            return AutonomyT.ScoreMetaObject((float)sNtnChance.GetValue(l), Math.Max(0, others), want, 1f) > 0f;
        }

        static bool NtnStays(Sim s)
        {
            Lot l = s.LotCurrent;
            if (l == null || !l.IsCommunityLot) return false;
            Party p = s.GetSituationOfType<Party>();
            if (p != null && p.Lot == l) return true;
            return NtnNightVenue(l) && NtnMayStayOut(s) && NtnWanted(s, l);
        }

        // Every reader of IsTimeForBed gets the same answer: the push home (GoHome, GoToVirtualHomeMeta), the first action after the
        // arrival (Lot.MakeSimDoSomethingAfterArrivingAtVenue) and sleeping without being tired (Autonomy).
        public class NtnBedHook
        {
            public bool BedHook()
            {
                bool r = BedOrig();
                if (!r) return false;
                Sim s = (Sim)(object)this;
                if (OnWorker())
                {
                    if (sNtnOn && s.LotCurrent != null && s.LotCurrent.IsCommunityLot) AutShadowNative.Abort(kReasonModType);  // asked again on the sim thread
                    return true;
                }
                try
                {
                    sNtnOn = ShortcutOn("nightlifestay");
                    if (IsPlayerSim(s) || !NtnStays(s) || !NtnTry("nightlifestay", kNtnStay)) return true;
                    PatchCounters()[kNtnKept]++;
                    NtnDone(true, kNtnStay);
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kNtnStay + 2]++; }
                return true;
            }
            public bool BedOrig() { return false; }
        }

        // Is it bed time for him by the clock, wherever he is?
        static bool NtnBedHour(Sim s) { return s.HoursUntilWakeupTime <= (float)sNtnSleep.GetValue(null); }  // EA's own test, IsTimeForBed

        static bool NtnVampire(Sim s) { return s.SimDescription.IsVampire && s.SimDescription.YoungAdultOrAbove; }

        // vampbedtime (fix/vampday1222, docs/10801) gives a grown vampire a bed time of his own, by day: then he is left out here. Without
        // it in the build that switch is not known. In a variable: the switch list of this branch does not have it.
        static bool NtnVampireDay() { string own = "vampbedtime"; return ShortcutOn(own); }

        static float NtnPush()
        {
            MetaAutonomyTuning t = MetaAutonomyManager.GetTuning(MetaAutonomyVenueType.GoHomeWhenItsLate);
            return t == null ? 0f : GameUtils.IsDowntownWorld() ? t.Intensity_Downtown : t.Intensity;
        }

        // Pure: the score to add. score = what the installed body gave (EA: the push only for playable ghosts; a core mod: for everybody
        // else). The rest of the score is at most the pull of GoHomeToFillQuota (2), far below the push (3000), so its size tells.
        internal static float NtnPushFor(float score, float push, bool bed, bool ghost, bool night)
        {
            if (!(push > 0f) || !bed || ghost) return 0f;
            bool there = score >= push;
            return night ? (there ? -push : 0f) : there ? 0f : push;
        }

        // The same rule at bed time for the Sims without a home lot.
        public class NtnVhomeHook
        {
            public float ScoreHook(InteractionObjectPair interactionObjectPair, AutonomyT autonomy)
            {
                float r = ScoreOrig(interactionObjectPair, autonomy);
                try
                {
                    Sim s = autonomy == null ? null : autonomy.Actor;
                    if (IsPlayerSim(s) || autonomy.SituationComponent != null && autonomy.SituationComponent.Situations.Count > 0) return r;  // at work, at a party
                    if (autonomy.IsRunningLocalAutonomy && s.LotCurrent != null && s.LotCurrent.IsCheckedInResort(s)) return r;
                    bool vampire = NtnVampire(s);
                    if (vampire && NtnVampireDay()) return r;
                    float add = NtnPushFor(r, NtnPush(), s.IsTimeForBed, s.SimDescription.IsPlayableGhost, vampire);
                    if (add == 0f || !NtnTry("nightlifestay", kNtnStay)) return r;
                    PatchCounters()[add > 0f ? kNtnPush : kNtnUnpush]++;
                    NtnDone(true, kNtnStay);
                    return r + add;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kNtnStay + 2]++; }
                return r;
            }
            public float ScoreOrig(InteractionObjectPair interactionObjectPair, AutonomyT autonomy) { return 0f; }
        }

        // At bed time a place that he would have to leave at once does not call him. A gig or an opportunity there keeps EA's answer.
        static bool NtnStaysIn(Sim s, Lot l)
        {
            return l.IsCommunityLot && NtnBedHour(s) && !NtnVampire(s) && !s.SimDescription.IsPlayableGhost && !(NtnNightVenue(l) && NtnMayStayOut(s))
                && l.GetScheduledGigForToday() == null && !l.HasActiveLocationOpportunity;
        }

        public class NtnWantHook
        {
            public float WantHook(Sim sim, float hours24)
            {
                float r = WantOrig(sim, hours24);
                if (!(r > 0f)) return r;
                if (OnWorker()) { if (sNtnOn) AutShadowNative.Abort(kReasonModType); return r; }
                try
                {
                    if (IsPlayerSim(sim) || !NtnStaysIn(sim, (Lot)(object)this) || !NtnTry("nightlifestay", kNtnStay)) return r;
                    PatchCounters()[kNtnAsleep]++;
                    NtnDone(true, kNtnStay);
                    return 0f;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kNtnStay + 2]++; }
                return r;
            }
            public float WantOrig(Sim sim, float hours24) { return 0f; }
        }
    }
}
