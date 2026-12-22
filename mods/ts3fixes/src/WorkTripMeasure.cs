using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // worktripmeasure (tuning kWorkTripMeasure, ON by default: EA-plausible quality of life, bounded by EA's own
    // show-up-early window; docs/2817).
    //
    // [verified, decompiled Career / Occupation / WorkInRabbitHole] EA pushes "go to work" at StartTime - AverageTimeToReachWork
    // (Occupation.CreateGoToWorkHandle; School has an inline twin). AverageTimeToReachWork is the mean of mHoursToReachWork, whose
    // samples WorkInRabbitHole.RouteNearEntranceAndIntoBuilding takes from a clock read made after the outfit check and before
    // the spin and the route, written by Career.UpdateHistoryOfTimeTakeToReachWork. The wait from EA's push until the work
    // interaction starts (sleep, the interaction before it, the spin) is never counted, so the push comes too late for Sims
    // that are busy when it fires, and they are late every day.
    // Better rule: measure push-to-enter (from the time EA's push alarm fires to the successful route into the work rabbit hole)
    // in an in-memory side table and use the larger of it and EA's mean as the next lead, never more than EA's own
    // show-up-early window: lead <= NumHoursEarlyCanShowUpForWork - 5 sim-minutes (the same cap as fix/workleadclamp, docs/2815,
    // which hooks the same getter; the two hooks must be folded into one when both merge).
    //   - no save data change: EA's mHoursToReachWork is never written; the side table is keyed by SimDescriptionId, holds a
    //     weak reference to the Career, and is pruned (career gone or changed, Sim gone, push older than 24 h, trip older than
    //     5 sim-days = the length of EA's own history).
    //   - a trip is used only when the enter follows a recorded push of the same career by 0-24 h (a player's early order,
    //     a carpool or a missing push is discarded).
    //   - all Sims: it moves EA's own autonomy push earlier inside EA's own window; no skip, relax, redirect or teleport. A
    //     household Sim gets EA's push only at autonomy level Two or more (Career.RegularWorkDayGoToWorkHandle), unchanged.
    // Hooks (installed only when the switch is on at load): Career.get_AverageTimeToReachWork (the lead), Occupation.CreateGoToWorkHandle
    // (push time = the alarm EA just added), Career.UpdateHistoryOfTimeTakeToReachWork (enter time, after EA's own write).
    // Counters: [30270] would (runtime switch off, the measured trip is larger than EA's mean: lead would grow), [30271] fixed
    // (lead raised), [30272] capped (lead clamped to the window), [30273] errors, [30274] trips measured, [30275] enters with no
    // usable push (discarded), [30276] side-table entries pruned; 30277-30279 spare. 30270-30272 count only in EA's push
    // (CreateGoToWorkHandle), not in other reads of the getter. Check: WorkTripMeasureChecks.cs.
    public static partial class Fixes
    {
        const int kWtmWould = 30270, kWtmFixed = 30271, kWtmCapped = 30272, kWtmErrors = 30273, kWtmMeasured = 30274, kWtmDiscard = 30275, kWtmPruned = 30276;
        internal const float kWtmMarginH = 5f / 60f;      // 5 sim-minutes inside EA's show-up-early window
        const float kWtmMaxTripH = 24f, kWtmKeepTripDays = 5f;

        internal class WtmEntry
        {
            public WeakReference Career;
            public long PushTicks = -1;   // when EA's push alarm fires (the one CreateGoToWorkHandle added), -1 = none pending
            public float Trip = -1f;      // last measured push-to-enter hours, -1 = none
            public long TripTicks;        // when it was measured
        }
        internal static readonly Dictionary<ulong, WtmEntry> sWtm = new Dictionary<ulong, WtmEntry>();
        static Career sWtmPushing;        // the career whose CreateGoToWorkHandle runs now (counters count only then)
        static FieldInfo sWtmHandle;

        static void ApplyWorkTripMeasure()
        {
            if (!ShortcutOn("worktripmeasure")) return;
            sWtmHandle = typeof(Occupation).GetField("mRegularWorkDayGoToWorkHandle", BindingFlags.Instance | BindingFlags.NonPublic);
            if (sWtmHandle == null) { AppliedLog().Add("worktripmeasure: not found: Occupation.mRegularWorkDayGoToWorkHandle"); return; }
            Patch(typeof(Career), "get_AverageTimeToReachWork", Type.EmptyTypes, typeof(WtmHook), "AvgHook", "AvgOrig");
            Patch(typeof(Occupation), "CreateGoToWorkHandle", Type.EmptyTypes, typeof(WtmHook), "PushHook", "PushOrig");
            Patch(typeof(Career), "UpdateHistoryOfTimeTakeToReachWork", new Type[] { typeof(float) }, typeof(WtmHook), "EnterHook", "EnterOrig");
        }

        // Pure (also used by the check): the lead to use. ea = EA's mean, trip = measured push-to-enter hours (<= 0 = none),
        // early = NumHoursEarlyCanShowUpForWork. The cap applies only when the window is wider than the margin.
        internal static float WtmLead(float ea, float trip, float early)
        {
            float lead = trip > ea ? trip : ea;
            float cap = early - kWtmMarginH;
            if (cap > 0f && lead > cap) lead = cap;
            return lead;
        }

        // Pure: a push-to-enter time is usable when the enter follows the push by more than 0 and at most 24 h.
        internal static bool WtmTripOk(float hours) { return hours > 0f && hours <= kWtmMaxTripH; }

        static float WtmHours(long ticks) { return SimClock.ConvertFromTicks(ticks, TimeUnit.Hours); }

        // The entry for this career, or null (and the entry dropped) when it belongs to an earlier career of the Sim.
        static WtmEntry WtmGet(Career c, bool create)
        {
            SimDescription d = c.OwnerDescription;
            if (d == null) return null;
            ulong id = d.SimDescriptionId;
            WtmEntry e;
            if (sWtm.TryGetValue(id, out e) && (e.Career == null || !object.ReferenceEquals(e.Career.Target, c)))
            {
                sWtm.Remove(id);
                PatchCounters()[kWtmPruned]++;
                e = null;
            }
            if (e == null && create) { e = new WtmEntry(); e.Career = new WeakReference(c); sWtm[id] = e; }
            return e;
        }

        // The measured trip to use for this career now, or -1.
        internal static float WtmTrip(Career c)
        {
            SimDescription d = c.OwnerDescription;
            WtmEntry e;
            if (d == null || !sWtm.TryGetValue(d.SimDescriptionId, out e) || e.Trip <= 0f || e.Career == null || !object.ReferenceEquals(e.Career.Target, c)) return -1f;
            float age = WtmHours(SimClock.CurrentTicks - e.TripTicks);
            return age >= 0f && age <= kWtmKeepTripDays * 24f ? e.Trip : -1f;
        }

        // Drops entries whose career is gone or no longer the Sim's job, whose Sim is gone, or that hold nothing current.
        static void WtmPrune()
        {
            if (sWtm.Count == 0) return;
            long now = SimClock.CurrentTicks;
            List<ulong> drop = null;
            foreach (KeyValuePair<ulong, WtmEntry> kv in sWtm)
            {
                WtmEntry e = kv.Value;
                Career c = e.Career == null ? null : e.Career.Target as Career;
                bool pushOk = e.PushTicks >= 0 && Math.Abs(WtmHours(now - e.PushTicks)) <= kWtmMaxTripH;
                float tripAge = WtmHours(now - e.TripTicks);
                bool tripOk = e.Trip > 0f && tripAge >= 0f && tripAge <= kWtmKeepTripDays * 24f;
                if (c == null || c.OwnerDescription == null || c.OwnerDescription.SimDescriptionId != kv.Key || !GwOwners(c) || (!pushOk && !tripOk))
                    (drop ?? (drop = new List<ulong>())).Add(kv.Key);
            }
            if (drop == null) return;
            foreach (ulong k in drop) sWtm.Remove(k);
            PatchCounters()[kWtmPruned] += drop.Count;
        }

        // After EA's CreateGoToWorkHandle: the push fires when the alarm EA just added fires.
        internal static void WtmRecordPush(Career c)
        {
            AlarmHandle h = (AlarmHandle)sWtmHandle.GetValue(c);
            if (h == AlarmHandle.kInvalidHandle) return;
            float left = AlarmManager.Global.GetTimeLeft(h, TimeUnit.Hours);
            if (left < 0f) left = 0f;
            WtmPrune();
            WtmEntry e = WtmGet(c, true);
            if (e != null) e.PushTicks = SimClock.CurrentTicks + SimClock.ConvertToTicks(left, TimeUnit.Hours);
        }

        // After EA's UpdateHistoryOfTimeTakeToReachWork (the route into the work rabbit hole succeeded): push-to-enter.
        internal static void WtmRecordEnter(Career c)
        {
            WtmEntry e = WtmGet(c, false);
            int[] k = PatchCounters();
            if (e == null || e.PushTicks < 0) { k[kWtmDiscard]++; return; }
            long now = SimClock.CurrentTicks;
            float hours = WtmHours(now - e.PushTicks);
            e.PushTicks = -1;  // one push, one trip
            if (!WtmTripOk(hours)) { k[kWtmDiscard]++; return; }
            e.Trip = hours;
            e.TripTicks = now;
            k[kWtmMeasured]++;
        }

        public class WtmHook
        {
            public float AvgHook()
            {
                float ea = AvgOrig();
                try
                {
                    Career c = (Career)(object)this;
                    float trip = WtmTrip(c);
                    float lead = WtmLead(ea, trip, c.NumHoursEarlyCanShowUpForWork);
                    if (lead == ea) return ea;
                    bool count = object.ReferenceEquals(sWtmPushing, c);
                    int[] k = PatchCounters();
                    if (!ShortcutOn("worktripmeasure")) { if (count && trip > ea) k[kWtmWould]++; return ea; } // switch flipped off after load
                    if (count)
                    {
                        if (lead > ea) k[kWtmFixed]++;
                        if ((trip > ea ? trip : ea) > lead) k[kWtmCapped]++;
                    }
                    return lead;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWtmErrors]++; return ea; }
            }
            public float AvgOrig() { return 0f; } // the original

            public void PushHook()
            {
                Career c = ((object)this) as Career;
                Career outer = sWtmPushing;
                sWtmPushing = c;
                try { PushOrig(); }
                finally { sWtmPushing = outer; }
                if (c == null) return;
                try { WtmRecordPush(c); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWtmErrors]++; }
            }
            public void PushOrig() { } // the original

            public void EnterHook(float hoursToReachWork)
            {
                EnterOrig(hoursToReachWork);
                try { WtmRecordEnter((Career)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWtmErrors]++; }
            }
            public void EnterOrig(float hoursToReachWork) { } // the original
        }
    }
}
