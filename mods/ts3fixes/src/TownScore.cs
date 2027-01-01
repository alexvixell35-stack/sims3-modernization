using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using AutonomyT = Sims3.Gameplay.Autonomy.Autonomy;

namespace Ts3Fixes
{
    // Where the townies go (docs/11503). None of these scores is ever asked for an order of the player.
    //   laundryleave   [102040-102042] a townie whose washer or dryer at the laundromat is done takes his clothes and can leave
    //   venuelastplace [102043-102045] the last free place of a venue pulls by EA's share, not as hard as an empty one
    //   nightday       [102046-102048] after midnight a bar has the pull of the day it opened on
    //   venuenowant    [102049-102051] a lot that wants nobody now is not tested and scored for every Sim (same answer)
    //   familyfits     [102052-102054] OFF: a townie brings only as many along as the place still wants
    //   staffguests    [102055-102057] staff does not take the places of the guests in EA's count
    // would / fixed / errors each, in that order. venuenowantverify (off): every skipped lot is scored as well: [102058] checked,
    // [102059] a score above 0 was there (must stay 0).
    public static partial class Fixes
    {
        const int kTscLaundry = 102040, kTscLast = 102043, kTscDay = 102046, kTscNowant = 102049, kTscFamily = 102052, kTscStaff = 102055;
        const int kTscChecked = 102058, kTscMismatch = 102059;

        static MethodInfo sTscRemove, sTscCount;  // WashingMachine.RemoveClothes, Lot.NumSimsGoingToOrAtThisLot (private)
        static FieldInfo sTscWash;                // WashingMachine.mWashState (private enum)
        static int sTscClean;                     // WashState.HasCleanLaundry
        // The worker may not ask the switch table: the last answers of the sim thread. Both rules only calculate, so it may use them.
        static volatile bool sTscLastOn, sTscDayOn;

        static void ApplyTownScore()
        {
            const BindingFlags inst = BindingFlags.Instance | BindingFlags.NonPublic;
            if (ShortcutOn("laundryleave"))
            {
                sTscRemove = typeof(WashingMachine).GetMethod("RemoveClothes", inst, null, Type.EmptyTypes, null);
                sTscWash = typeof(WashingMachine).GetField("mWashState", inst);
                if (TscHave("laundryleave", sTscRemove, "WashingMachine.RemoveClothes") && TscHave("laundryleave", sTscWash, "WashingMachine.mWashState"))
                {
                    sTscClean = Convert.ToInt32(Enum.Parse(sTscWash.FieldType, "HasCleanLaundry"));
                    Patch(typeof(Sim), "get_IsSimInSituationWhichRulesOutMetaAutonomy", Type.EmptyTypes, typeof(TscRuledHook), "RuledHook", "RuledOrig");
                }
            }
            if (ShortcutOn("venuelastplace"))
                Patch(typeof(AutonomyT), "ScoreMetaObject", new Type[] { typeof(float), typeof(float), typeof(float), typeof(float) }, typeof(TscLastHook), "ScoreHook", "ScoreOrig");
            if (ShortcutOn("nightday"))
                Patch(typeof(MetaAutonomyTuning), "GetIntensity", new Type[] { typeof(IMetaObject), typeof(Sim) }, typeof(TscDayHook), "DayHook", "DayOrig");
            if (ShortcutOn("familyfits"))
                Patch(typeof(VisitCommunityLot), "GetFollowers", new Type[] { typeof(Sim) }, typeof(TscFamilyHook), "WithHook", "WithOrig");
            sTscCount = typeof(Lot).GetMethod("get_NumSimsGoingToOrAtThisLot", inst, null, Type.EmptyTypes, null);
            if (ShortcutOn("staffguests"))
                Patch(typeof(Lot), "get_NumSimsGoingToOrAtThisLot", Type.EmptyTypes, typeof(TscStaffHook), "CountHook", "CountOrig");
            if (ShortcutOn("venuenowant") && TscHave("venuenowant", sTscCount, "Lot.NumSimsGoingToOrAtThisLot"))
                Patch(typeof(AutonomyT), "ScoreInteractionsForMetaObject", new Type[] { typeof(IMetaObject), typeof(CommodityKind) }, typeof(TscNowantHook), "MetaHook", "MetaOrig");
        }

        const BindingFlags kTscAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). TscDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool TscTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void TscDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool TscHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }

        // Like TscTry, for a rule the worker calculates as well: off means "would".
        static bool TscPure(string sw, int would, ref bool last, bool worker)
        {
            if (!worker) last = ShortcutOn(sw);
            if (last) return true;
            PatchCounters()[would]++;
            return false;
        }

        // ---- laundryleave ------------------------------------------------------------------------------------------------

        // His machines on this lot that are done. EA's own last steps: the washer is emptied (EA gives the fresh clothes to the household when the
        // cycle ends), the dryer's TakeClothes gives the clean sheets.
        static int TscCollect(Sim s, bool count)
        {
            int n = 0;
            ulong id = s.SimDescription.SimDescriptionId;
            foreach (ILaundryObject o in s.LotCurrent.GetObjects<ILaundryObject>())
            {
                if (o.LaundryOwnerId != id || o is Sims3.Gameplay.Abstracts.GameObject && ((Sims3.Gameplay.Abstracts.GameObject)o).InUse) continue;
                WashingMachine w = o as WashingMachine;
                Dryer d = o as Dryer;
                if (w != null && Convert.ToInt32(sTscWash.GetValue(w)) == sTscClean)
                {
                    n++;
                    if (!count) ((TscVoidFn)Fixes.Bind(typeof(TscVoidFn), w, sTscRemove))();
                }
                else if (d != null && d.CurDryerState == Dryer.DryerState.Done)
                {
                    n++;
                    if (!count) d.TakeClothes(true, id);
                }
            }
            if (n > 0 && !count)
            {
                EventTracker.SendEvent(EventTypeId.kDidLaundry, s);
                ActiveTopic.AddToSim(s, "Did Laundry");  // so he does not start another load
            }
            return n;
        }

        delegate void TscVoidFn();

        // EA keeps a Sim at the laundromat while a machine there is his. The next step (dryer, taking the clothes) is free will on the lot,
        // which stops when the player leaves, so an unwatched Sim waited for good.
        public class TscRuledHook
        {
            public bool RuledHook()
            {
                bool r = RuledOrig();
                if (!r || OnWorker()) return r;  // the worker's search ends with "not now"; the sim thread asks again
                try
                {
                    Sim s = (Sim)(object)this;
                    if (IsPlayerSim(s) || s.LotCurrent == null || !s.LotCurrent.IsCommunityLot || s.CurrentInteraction != null || s.Autonomy == null || s.Autonomy.ShouldRunLocalAutonomy) return r;
                    if (TscCollect(s, true) == 0 || !TscTry("laundryleave", kTscLaundry)) return r;
                    TscCollect(s, false);
                    TscDone(TscCollect(s, true) == 0, kTscLaundry);
                    return RuledOrig();
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTscLaundry + 2]++; }
                return r;
            }
            public bool RuledOrig() { return false; }
        }

        // ---- venuelastplace ----------------------------------------------------------------------------------------------

        // Pure: EA gives the full pull when less than one Sim is missing. That is right for a quiet place that wants half a Sim (empty: share 1),
        // but the number is nearly never whole, so a full park pulled for its last fraction as hard as an empty one. The daily chance stays EA's.
        internal static float TscShare(float score, float current, float desired)
        {
            float miss = desired - current;
            return score > 0f && miss > 0f && miss < 1f && current > 0f ? score * (miss / desired) : score;
        }

        public class TscLastHook
        {
            public static float ScoreHook(float randomChanceThatChangesOnceADay, float currentNumSims, float desiredNumSims, float intensity)
            {
                float r = ScoreOrig(randomChanceThatChangesOnceADay, currentNumSims, desiredNumSims, intensity);
                float v = TscShare(r, currentNumSims, desiredNumSims);
                if (v == r) return r;
                bool on = sTscLastOn, go = TscPure("venuelastplace", kTscLast, ref on, OnWorker());
                sTscLastOn = on;
                if (!go) return r;
                PatchCounters()[kTscLast + 1]++;
                return v;
            }
            public static float ScoreOrig(float randomChanceThatChangesOnceADay, float currentNumSims, float desiredNumSims, float intensity) { return 0f; }
        }

        // ---- nightday ----------------------------------------------------------------------------------------------------

        // Pure: do the hours before closing still belong to the day before?
        internal static bool TscLastNight(bool hasHours, float opens, float closes, float now) { return hasHours && closes < opens && now < closes; }

        static float TscDayPull(MetaAutonomyTuning t, DaysOfTheWeek day)
        {
            float f;
            return t.EncouragedDays != null && t.EncouragedDays.TryGetValue(day, out f) ? f : 1f;
        }

        public class TscDayHook
        {
            public float DayHook(IMetaObject metaObject, Sim sim)
            {
                float r = DayOrig(metaObject, sim);
                MetaAutonomyTuning t = (MetaAutonomyTuning)(object)this;
                if (!(r > 0f) || t.EncouragedDays == null) return r;
                try
                {
                    Lot l = metaObject as Lot;
                    float opens = 0f, closes = 0f;
                    bool hours = l != null ? l.GetHoursOfOperation(ref opens, ref closes) : t.TryGetHoursOfOperation(ref opens, ref closes);
                    if (!TscLastNight(hours, opens, closes, SimClock.HoursPassedOfDay)) return r;
                    float today = TscDayPull(t, SimClock.CurrentDayOfWeek), before = TscDayPull(t, SimClock.Subtract(SimClock.CurrentTime(), TimeUnit.Days, 1f).DayOfWeek);
                    if (today == before || !(today > 0f) || metaObject != null && Sim.ActiveActor != null && metaObject.IsActorHereOrComingHere(Sim.ActiveActor)) return r;  // 2000 there, no day in it
                    bool on = sTscDayOn, go = TscPure("nightday", kTscDay, ref on, OnWorker());
                    sTscDayOn = on;
                    if (!go) return r;
                    PatchCounters()[kTscDay + 1]++;
                    return r / today * before;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTscDay + 2]++; }
                return r;
            }
            public float DayOrig(IMetaObject metaObject, Sim sim) { return 0f; }
        }

        // ---- venuenowant -------------------------------------------------------------------------------------------------

        delegate int TscIntFn();
        static int TscCount(Lot l) { return ((TscIntFn)Fixes.Bind(typeof(TscIntFn), l, sTscCount))(); }

        // Lot.HowMuchItWantsSimToCome gives 0 to every Sim when as many are there or on the way as the place wants. Same count, same number.
        static bool TscWantsNobody(Lot l)
        {
            if (!l.IsCommunityLot || l.IsWorldLot || l.GetMetaAutonomyType == Lot.MetaAutonomyType.FestivalLot) return false;  // festivals: another row by season
            MetaAutonomyTuning t = MetaAutonomyManager.GetTuning(l.GetMetaAutonomyVenueType());
            if (t == null) return false;
            float want = AutonomyT.GetDesiredNumSimsForMetaObject(l, t, SimClock.HoursPassedOfDay, true);
            Gig gig = l.GetScheduledGigForToday();
            if (gig != null)
            {
                float until = SimClock.HoursUntil(gig.StartTime);
                if (until < 2f && until > 0f) want = gig.DesiredAudienceSize;
            }
            return want <= 0f || TscCount(l) >= want;
        }

        // "This lot wants somebody" is kept for 2 sim-minutes. That answer only means that EA scores the lot itself, as without the fix, so a late
        // one changes nothing. "Wants nobody" leaves EA's score out and is worked out fresh each time. Ids and ticks only.
        const int kTscKeepTicks = 75;
        static readonly Dictionary<ulong, long> sTscWanted = new Dictionary<ulong, long>();
        static int sTscAsks, sTscKept;  // read by VenuenowantCheck("asks")

        internal static void TscWorldLoad() { sTscWanted.Clear(); sTscAsks = 0; sTscKept = 0; }

        static bool TscLeaveOut(Lot l)
        {
            if (!l.IsCommunityLot) return false;
            sTscAsks++;
            long now = SimClock.CurrentTicks, at;
            if (sTscWanted.TryGetValue(l.LotId, out at) && now >= at && now - at < kTscKeepTicks) { sTscKept++; return false; }
            if (TscOnlyVisits(l.MetaAds) && TscWantsNobody(l)) return true;
            sTscWanted[l.LotId] = now;
            return false;
        }

        // Only EA's two visits, which are scored by that method alone.
        static bool TscOnlyVisits(ArrayList ads)
        {
            for (int i = 0; i < ads.Count; i++)
            {
                InteractionObjectPair p = ads[i] as InteractionObjectPair;
                if (p == null || !(p.InteractionDefinition is VisitLot.Definition) && !(p.InteractionDefinition is VisitCommunityLot.Definition)) return false;
            }
            return true;
        }

        static void TscShadow(AutonomyT a, ArrayList ads)
        {
            PatchCounters()[kTscChecked]++;
            for (int i = 0; i < ads.Count; i++)
                if (a.CalculateScore((InteractionObjectPair)ads[i]) > 0f)
                {
                    PatchCounters()[kTscMismatch]++;
                    DiagLine("venuenowant mismatch: " + ads[i] + " for " + a.Actor.FullName);
                }
        }

        public class TscNowantHook
        {
            public void MetaHook(IMetaObject metaObject, CommodityKind c)
            {
                AutonomyT a = (AutonomyT)(object)this;
                bool skip = false;
                Lot l = metaObject as Lot;
                if (l != null && !OnWorker() && !a.IsRunningLocalAutonomy)  // with free will on the lot EA scores by needs
                    try
                    {
                        skip = TscLeaveOut(l) && TscTry("venuenowant", kTscNowant);
                        if (skip)
                        {
                            if (ShortcutOn("venuenowantverify")) TscShadow(a, l.MetaAds);
                            PatchCounters()[kTscNowant + 1]++;
                        }
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kTscNowant + 2]++; }
                if (!skip) MetaOrig(metaObject, c);
            }
            public void MetaOrig(IMetaObject metaObject, CommodityKind c) { }
        }

        // ---- familyfits (off) --------------------------------------------------------------------------------------------

        // Pure: how many may come along? EA's loop for buildings (RabbitHole.ConsiderAddingFollowers): one while a place is free, then stop below 1.
        internal static int TscFits(float free, int family)
        {
            if (!(free > 0f)) return 0;
            int n = 0;
            while (n < family) { n++; free--; if (free < 1f) break; }
            return n;
        }

        public class TscFamilyHook
        {
            public List<Sim> WithHook(Sim leader)
            {
                List<Sim> all = WithOrig(leader);
                if (all == null || all.Count == 0 || IsPlayerSim(leader)) return all;
                try
                {
                    Lot l = ((VisitCommunityLot)(object)this).Target;
                    MetaAutonomyTuning t = MetaAutonomyManager.GetTuning(l.GetMetaAutonomyVenueType());
                    if (t == null || sTscCount == null) return all;
                    int n = TscFits(AutonomyT.GetDesiredNumSimsForMetaObject(l, t, SimClock.HoursPassedOfDay, true) - TscCount(l), all.Count);
                    if (n >= all.Count || !TscTry("familyfits", kTscFamily)) return all;
                    List<Sim> some = new List<Sim>();
                    foreach (Sim s in all) if (s.IsHuman && some.Count < n) some.Add(s);
                    foreach (Sim s in all) if (!s.IsHuman && some.Count < n) some.Add(s);  // people before pets
                    TscDone(some.Count == n, kTscFamily);
                    return some;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTscFamily + 2]++; }
                return all;
            }
            public List<Sim> WithOrig(Sim leader) { return null; }
        }

        // ---- staffguests -------------------------------------------------------------------------------------------------

        // Works here: a role (bartender, bouncer, pianist, merchant ...) or a service job that is running.
        static bool TscStaff(Sim s)
        {
            return s.SimDescription != null && (s.SimDescription.HasActiveRole || s.Service != null && ServiceSituation.FindServiceSituationInvolving(s) != null);
        }

        static volatile bool sTscStaffOn;  // the worker may not ask the switch table: the last answer of the sim thread

        public class TscStaffHook
        {
            public int CountHook()
            {
                int r = CountOrig();
                if (r <= 0) return r;
                try
                {
                    Lot l = (Lot)(object)this;
                    if (!l.IsCommunityLot) return r;
                    int staff = 0;
                    foreach (Sim s in l.GetSims()) if (s != null && TscStaff(s)) staff++;  // people only, as EA counts (deer and raccoons have a role, too)
                    if (staff == 0) return r;
                    bool worker = OnWorker(), on = sTscStaffOn, go = TscPure("staffguests", kTscStaff, ref on, worker);  // managed fields only, so the worker counts as well
                    if (!worker) sTscStaffOn = on;
                    if (!go) return r;
                    TscDone(staff <= r, kTscStaff);
                    return Math.Max(0, r - staff);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTscStaff + 2]++; }
                return r;
            }
            public int CountOrig() { return 0; }
        }
    }
}
