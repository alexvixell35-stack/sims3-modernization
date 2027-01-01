using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Days off for a stay at a resort (docs/12714). Both ON by default (EA bugs). No tuning change.
    //
    // resortfreeze: Occupation.EnsureVacationDays adds unpaid days off "while (HoursUntilWork <= hours)". Each day raises the field mHoursUntilWork, but while
    // a pager call runs Medical and LawEnforcement answer HoursUntilWork with 1 (0 when late), whatever the field says: the loop never ends and the game hangs.
    // Here: for a job whose getter does not answer with the field the same loop runs on the field. Every other job runs EA's own loop.
    //
    // resortdaysback: the days off of a booking stay when the guest checks out early. Here: what a booking and its extensions added is noted, and what is left
    // of it is taken back at the check-out. Days asked for by phone stay. They are used up first, so what is left of a booking is the smaller of note and rest.
    //   The note is one number in the guest's own booking, in EA's saved list of the Sims in the group, so it goes through a save and a load with the
    //   booking and is gone with it. EA looks each number of that list up as a Sim and passes over one that is nobody, so the save also works without us.
    //   A booking without the number (made before, or with the switch off) is left alone.
    //   A Sim can be a guest of two resorts at once. A check-out at one takes nothing then: its days go over to the note of the other stay.
    public static partial class Fixes
    {
        const int kRsf = 123450;  // bookings in a pager call: would hang (off) / days counted on the field (on) / errors / days added
        const int kRdb = 123460;  // check-outs with days left (off) / days taken back (on) / errors / days taken back in all / bookings noted
        static readonly FieldInfo sRsfHours = typeof(Occupation).GetField("mHoursUntilWork", kInstAll), sRsfUnpaid = typeof(Occupation).GetField("mUnpaidDaysOff", kInstAll),
            sRdbTook = typeof(Occupation).GetField("mTookDayOff", kInstAll), sRdbPhone = typeof(Occupation).GetField("mUnpaidTimeOffCooldownTimeStamp", kInstAll),
            sRdbStays = typeof(ResortManager).GetField("mCheckedInSims", kInstAll);
        static FieldInfo sRdbGroup;
        // Days that a booking of the group added for a Sim whose own booking follows in the same call (EA books one guest after the other)
        static readonly Dictionary<ulong, int[]> sRdbAhead = new Dictionary<ulong, int[]>();
        static long sRdbAheadAt;

        static void ApplyResortStay()
        {
            if (sRsfHours == null || sRsfUnpaid == null) { AppliedLog().Add("resortfreeze, resortdaysback: not found: mHoursUntilWork or mUnpaidDaysOff of Occupation"); return; }
            Patch(typeof(Occupation), "EnsureVacationDays", new Type[] { typeof(float) }, typeof(RsfHook), "EnsureHook", "EnsureOrig");
            Type stay = typeof(ResortManager).GetNestedType("CheckinInformation", BindingFlags.Public | BindingFlags.NonPublic);
            sRdbGroup = stay == null ? null : stay.GetField("mSimsInGroup", kInstAll);
            if (sRdbTook == null || sRdbPhone == null || sRdbStays == null || sRdbGroup == null) { AppliedLog().Add("resortdaysback: not found: a field of Occupation, ResortManager or CheckinInformation"); return; }
            // a check-out only takes back what a booking noted, so the order does not matter when one of these is missing
            Patch(typeof(ResortManager), "CheckInSim", new Type[] { typeof(Sim), typeof(int), typeof(ObjectGuid), typeof(List<Sim>) }, typeof(RdbTowerHook), "InHook", "InOrig");
            Patch(typeof(ResortManager), "CheckInSim", new Type[] { typeof(Sim), typeof(int), typeof(ulong), typeof(List<Sim>) }, typeof(RdbVipHook), "InHook", "InOrig");
            Patch(typeof(ResortManager), "ExtendStay", new Type[] { typeof(Sim), typeof(int) }, typeof(RdbExtendHook), "ExtendHook", "ExtendOrig");
            Patch(typeof(ResortManager), "CheckOutSim", new Type[] { typeof(Sim) }, typeof(RdbOutHook), "OutHook", "OutOrig");
        }

        // ---- resortfreeze ----

        // Would EA's loop run on an answer that the added days do not change?
        internal static bool RsfStuck(Occupation o, float hours)
        {
            if (o.DaysOfWeekToWork == DaysOfTheWeek.None) return false;
            float says = o.HoursUntilWork;
            return says <= hours && (says != (float)sRsfHours.GetValue(o) || o.IsSpecialWorkTime);
        }

        // true: the days are added here, EA's loop must not run. Once the case is seen that holds after an error too: EA's loop would never end.
        static bool RsfTake(Occupation o, float hours)
        {
            int[] c = PatchCounters();
            bool mine = false;
            try
            {
                if (!RsfStuck(o, hours)) return false;
                if (!ShortcutOn("resortfreeze")) { c[kRsf]++; return false; }
                mine = true;
                c[kRsf + 3] += RsfAdd(o, hours);
                c[kRsf + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kRsf + 2]++; return mine; }
        }

        // EA's loop on the field. Before work on a free day the first day off does not raise it (DaysUntilWork counts it for that day) and EA goes on, so one
        // such step is right; a second one in a row never comes out of it: stop, without these two days. Every other step gives a day or more, so the stay's
        // days and two weeks are more than it can need: the count ends the loop whatever a job answers.
        static int RsfAdd(Occupation o, float hours)
        {
            int first = (int)sRsfUnpaid.GetValue(o), days = first, flat = 0, most = first + (int)(hours / 24f) + 14;
            o.SetHoursUntilWork();
            float left = (float)sRsfHours.GetValue(o);
            while (left <= hours && days < most)
            {
                sRsfUnpaid.SetValue(o, ++days);
                o.SetHoursUntilWork();
                float now = (float)sRsfHours.GetValue(o);
                flat = now > left ? 0 : flat + 1;
                if (flat == 2)
                {
                    sRsfUnpaid.SetValue(o, days -= 2);
                    o.SetHoursUntilWork();
                    break;
                }
                left = now;
            }
            if (days > first && o.OwnerSim != null) EventTracker.SendEvent(EventTypeId.kOccupationTookUnpaidTimeOff, o.OwnerSim);
            return days - first;
        }

        public class RsfHook
        {
            public void EnsureHook(float hours) { if (!RsfTake((Occupation)(object)this, hours)) EnsureOrig(hours); }
            public void EnsureOrig(float hours) { } // receives Occupation.EnsureVacationDays
        }

        // ---- resortdaysback ----

        // The note: 24 bits of mark, 7 bits of days off work, 7 bits of days off school, 26 bits of the time of the last request by phone.
        const ulong kRdbMark = 0xA7C35EUL;

        static ulong RdbStamp(Occupation job) { return job == null ? 0UL : (ulong)((DateAndTime)sRdbPhone.GetValue(job)).Ticks & 0x3FFFFFFUL; }
        internal static ulong RdbPack(int work, int school, ulong stamp) { return kRdbMark << 40 | (ulong)Math.Min(work, 127) << 33 | (ulong)Math.Min(school, 127) << 26 | stamp; }

        static Occupation RdbJob(SimDescription d, int k) { return d == null || d.CareerManager == null ? null : k == 0 ? d.CareerManager.Occupation : d.CareerManager.School; }
        static int RdbDays(SimDescription d, int k) { Occupation o = RdbJob(d, k); return o == null ? 0 : (int)sRsfUnpaid.GetValue(o); }

        // The guest's own booking: the list of its group, null = no booking here.
        static List<ulong> RdbStay(ResortManager m, ulong id)
        {
            IDictionary stays = (IDictionary)sRdbStays.GetValue(m);
            return stays.Contains(id) ? (List<ulong>)sRdbGroup.GetValue(stays[id]) : null;
        }

        static int RdbNoteAt(List<ulong> group)
        {
            if (group != null) for (int i = group.Count - 1; i >= 0; i--) if (group[i] >> 40 == kRdbMark && SimDescription.Find(group[i]) == null) return i;
            return -1;
        }

        // Days off work and school that are left of this booking now. ahead: days just added, not yet in the note.
        static int[] RdbLeft(ResortManager m, SimDescription d, int[] ahead)
        {
            int[] left = new int[2];
            List<ulong> group = RdbStay(m, d.SimDescriptionId);
            int at = RdbNoteAt(group);
            if (at < 0) return left;
            ulong note = group[at];
            // a request by phone is only taken with no unpaid day left, so after one nothing of the booking is there any more
            if ((note & 0x3FFFFFFUL) == RdbStamp(RdbJob(d, 0))) left[0] = Math.Max(0, Math.Min((int)(note >> 33 & 127), RdbDays(d, 0) - ahead[0]));
            left[1] = Math.Max(0, Math.Min((int)(note >> 26 & 127), RdbDays(d, 1) - ahead[1]));
            return left;
        }

        static void RdbNote(ResortManager m, SimDescription d, int[] days)
        {
            List<ulong> group = RdbStay(m, d.SimDescriptionId);
            if (group == null) return;
            int at = RdbNoteAt(group);
            if (at >= 0) group.RemoveAt(at);
            if (days[0] <= 0 && days[1] <= 0) return;
            group.Add(RdbPack(days[0], days[1], RdbStamp(RdbJob(d, 0))));
            PatchCounters()[kRdb + 4]++;
        }

        static int RdbBack(SimDescription d, int[] days)
        {
            int all = 0;
            for (int k = 0; k < 2; k++)
            {
                Occupation o = RdbJob(d, k);
                int n = Math.Min(days[k], RdbDays(d, k));
                if (o == null || n <= 0) continue;
                sRsfUnpaid.SetValue(o, RdbDays(d, k) - n);
                // back in the middle of today's hours: today stays free (EA's own mark for it, cleared at the end of the day), else the Sim is missing at once
                if (o.IsWorkHour(SimClock.CurrentTime())) sRdbTook.SetValue(o, true);
                o.SetHoursUntilWork();
                all += n;
            }
            if (all > 0) d.CareerManager.UpdateCareerUI();
            PatchCounters()[kRdb + 3] += all;
            return all;
        }

        // What a booking finds before EA's code runs. null: switch off or nothing to note.
        class RdbBook
        {
            public List<SimDescription> Who = new List<SimDescription>();
            public List<int[]> Had = new List<int[]>(), Left = new List<int[]>();
            public void Add(ResortManager m, SimDescription d, int[] ahead)
            {
                if (d == null || Who.Contains(d)) return;
                Who.Add(d);
                Had.Add(new int[] { RdbDays(d, 0), RdbDays(d, 1) });
                Left.Add(RdbLeft(m, d, ahead));
            }
            public int[] Added(int i) { return new int[] { Math.Max(0, RdbDays(Who[i], 0) - Had[i][0]), Math.Max(0, RdbDays(Who[i], 1) - Had[i][1]) }; }
        }

        static int[] RdbAhead(ulong id)
        {
            int[] a;
            // EA books the whole group in one step: at any other time these are leftovers of a booking that broke off
            if (sRdbAheadAt != SimClock.CurrentTicks) { sRdbAhead.Clear(); sRdbAheadAt = SimClock.CurrentTicks; }
            return sRdbAhead.TryGetValue(id, out a) ? a : new int[2];
        }

        static RdbBook RdbBefore(ResortManager m, Sim sim, List<Sim> group)
        {
            try
            {
                if (!ShortcutOn("resortdaysback") || sim == null || sim.SimDescription == null) return null;
                RdbBook b = new RdbBook();
                b.Add(m, sim.SimDescription, RdbAhead(sim.SimDescription.SimDescriptionId));
                if (group != null) foreach (Sim s in group) if (s != null) b.Add(m, s.SimDescription, new int[2]);
                if (group == null)
                {
                    List<ulong> ids = RdbStay(m, sim.SimDescription.SimDescriptionId);
                    if (ids == null) return null;
                    foreach (ulong id in ids) b.Add(m, SimDescription.Find(id), new int[2]);
                }
                return b;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kRdb + 2]++; return null; }
        }

        static void RdbBooked(ResortManager m, RdbBook b)
        {
            if (b == null) return;
            try
            {
                for (int i = 1; i < b.Who.Count; i++)
                {
                    int[] more = b.Added(i), a = RdbAhead(b.Who[i].SimDescriptionId);
                    if (more[0] + more[1] > 0) sRdbAhead[b.Who[i].SimDescriptionId] = new int[] { a[0] + more[0], a[1] + more[1] };
                }
                ulong me = b.Who[0].SimDescriptionId;
                int[] own = b.Added(0), before = RdbAhead(me), left = b.Left[0];
                RdbNote(m, b.Who[0], new int[] { left[0] + before[0] + own[0], left[1] + before[1] + own[1] });
                sRdbAhead.Remove(me);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kRdb + 2]++; }
        }

        // EA's extension also gives days to a Sim of the group who has checked out already: nobody's stay, so these go back at once.
        static void RdbExtended(ResortManager m, RdbBook b)
        {
            if (b == null) return;
            try
            {
                for (int i = 0; i < b.Who.Count; i++)
                {
                    int[] more = b.Added(i), left = b.Left[i];
                    if (more[0] + more[1] == 0) continue;
                    if (RdbStay(m, b.Who[i].SimDescriptionId) == null) RdbBack(b.Who[i], more);
                    else RdbNote(m, b.Who[i], new int[] { left[0] + more[0], left[1] + more[1] });
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kRdb + 2]++; }
        }

        // Before EA's check-out: what is left of the booking; null = no guest here.
        static int[] RdbLeaving(ResortManager m, Sim sim)
        {
            try
            {
                if (sim == null || sim.SimDescription == null || RdbStay(m, sim.SimDescription.SimDescriptionId) == null) return null;
                if (ShortcutOn("resortdaysback")) return RdbLeft(m, sim.SimDescription, new int[2]);
                if (RdbDays(sim.SimDescription, 0) + RdbDays(sim.SimDescription, 1) > 0) PatchCounters()[kRdb]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kRdb + 2]++; }
            return null;
        }

        // Another resort where this Sim is still a guest
        static ResortManager RdbElsewhere(ResortManager m, ulong id)
        {
            foreach (Lot lot in LotManager.AllLots)
            {
                ResortManager other = lot == null ? null : lot.ResortManager;
                if (other != null && other != m && RdbStay(other, id) != null) return other;
            }
            return null;
        }

        static void RdbOut(ResortManager m, Sim sim, int[] left)
        {
            if (left == null || left[0] + left[1] == 0) return;
            try
            {
                SimDescription d = sim.SimDescription;
                ResortManager other = RdbElsewhere(m, d.SimDescriptionId);
                if (other != null)
                {
                    int[] there = RdbLeft(other, d, new int[2]);
                    RdbNote(other, d, new int[] { there[0] + left[0], there[1] + left[1] });
                }
                else if (RdbBack(d, left) > 0) PatchCounters()[kRdb + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kRdb + 2]++; }
        }

        public class RdbTowerHook
        {
            public void InHook(Sim sim, int days, ObjectGuid tower, List<Sim> group)
            {
                long h = SaveHold.Put(RdbBefore((ResortManager)(object)this, sim, group ?? new List<Sim>()));  // only a number in the frame: EA's part can wait, and a save then keeps it
                try
                {
                    InOrig(sim, days, tower, group);
                    RdbBooked((ResortManager)(object)this, SaveHold.Get<RdbBook>(h));
                }
                finally { SaveHold.Drop(h); }
            }
            public void InOrig(Sim sim, int days, ObjectGuid tower, List<Sim> group) { } // receives ResortManager.CheckInSim (tower)
        }

        public class RdbVipHook
        {
            public void InHook(Sim sim, int days, ulong vip, List<Sim> group)
            {
                long h = SaveHold.Put(RdbBefore((ResortManager)(object)this, sim, group ?? new List<Sim>()));  // only a number in the frame: EA's part can wait, and a save then keeps it
                try
                {
                    InOrig(sim, days, vip, group);
                    RdbBooked((ResortManager)(object)this, SaveHold.Get<RdbBook>(h));
                }
                finally { SaveHold.Drop(h); }
            }
            public void InOrig(Sim sim, int days, ulong vip, List<Sim> group) { } // receives ResortManager.CheckInSim (VIP room)
        }

        public class RdbExtendHook
        {
            public int ExtendHook(Sim sim, int days)
            {
                long h = SaveHold.Put(RdbBefore((ResortManager)(object)this, sim, null));
                try
                {
                    int r = ExtendOrig(sim, days);
                    RdbExtended((ResortManager)(object)this, SaveHold.Get<RdbBook>(h));
                    return r;
                }
                finally { SaveHold.Drop(h); }
            }
            public int ExtendOrig(Sim sim, int days) { return 0; } // receives ResortManager.ExtendStay
        }

        public class RdbOutHook
        {
            public void OutHook(Sim sim)
            {
                int[] left = RdbLeaving((ResortManager)(object)this, sim);
                OutOrig(sim);
                RdbOut((ResortManager)(object)this, sim, left);
            }
            public void OutOrig(Sim sim) { } // receives ResortManager.CheckOutSim
        }
    }
}
