using System;
using System.Reflection;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;

namespace Ts3Fixes
{
    // docs/12565, two EA bug fixes, on by default. [read in decompiled HolidayManager, NpcSeasonalPartyManager, SeasonsManager, Phone]
    // holidaymidnight: EA works out the holiday's midnight as "season end minus its Hour", and Hour is a float of the hours since the
    //   game began. From about day 340 the result can be some ticks before midnight, so DayOfWeek is the day before: the day before is
    //   the holiday (free from work, festive), the real day is not. After EA's method the date is put on the nearest midnight. Seen
    //   when a season begins or its length changes: a date already stored in a save stays until then.
    //   [120560-120562] would / fixed (dates that read as another day) / errors
    // ownholidayparty: the listener that calls off the neighbours' holiday party starts at 0:00 of the holiday, the player's party is
    //   often phoned in the day before. When the neighbours' party is due, it is left out if a played Sim hosts a party of that
    //   season's kind that starts the same day. Asked in SeasonalPartyHook (SeasonsLogic.cs), which has the EA method already.
    //   [120563-120565] would / fixed / errors
    public static partial class Fixes
    {
        const int kHdMidnight = 120560, kHdOwn = 120563;
        static readonly FieldInfo sHdDate = typeof(HolidayManager).GetField("mStartDateTimeOfHoliday", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        static readonly MethodInfo sHdClear = typeof(NpcSeasonalPartyManager).GetMethod("ClearData", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        delegate void HdClearFn(bool removeListener);

        // from ApplyTuned
        static void ApplyHolidayDay()
        {
            if (!ShortcutOn("holidaymidnight")) return;
            if (sHdDate == null) AppliedLog().Add("holidaymidnight: HolidayManager.mStartDateTimeOfHoliday not found, not patched");
            else Patch(typeof(HolidayManager), "CalculateDateTimeOfHoliday", typeof(HolidayDayHook), "DateHook", "DateOrig");
        }

        // The midnight nearest to a date.
        internal static long HdMidnight(long given, long day) { return (given + day / 2) / day * day; }

        // The season's own kind of party, as NpcSeasonalPartyManager.OnHolidayDayStarted listens for it. Spring: every party made by phone is a HouseParty.
        internal static bool HdKind(Season season, Party p)
        {
            switch (season)
            {
                case Season.Fall: return p is CostumeParty;
                case Season.Spring: return p is HouseParty;
                case Season.Summer: return p is PoolParty;
                case Season.Winter: return p is FeastParty;
            }
            return false;
        }

        static bool HdOwnParty()
        {
            if (!SeasonsManager.Enabled) return false;
            Season season = SeasonsManager.CurrentSeason;
            DateAndTime now = SimClock.CurrentTime();
            foreach (Situation s in Situation.sAllSituations)
            {
                Party p = s as Party;
                if (p != null && p.Host != null && p.Host.IsSelectable && HdKind(season, p) && SimClock.IsSameDay(p.StartTime, now)) return true;
            }
            return false;
        }

        // True: the neighbours' party is left out, and EA's alarm and listener are cleared as in EA's method.
        static bool HdSkipNpcParty()
        {
            try
            {
                if (sHdClear == null || !HdOwnParty()) return false;
                if (!ShortcutOn("ownholidayparty")) { PatchCounters()[kHdOwn]++; return false; }
                ((HdClearFn)Bind(typeof(HdClearFn), null, sHdClear))(true);
                PatchCounters()[kHdOwn + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kHdOwn + 2]++; return false; }
        }

        public class HolidayDayHook
        {
            public void DateHook()
            {
                DateOrig();
                try
                {
                    DateAndTime given = (DateAndTime)sHdDate.GetValue((object)this);
                    if (given == DateAndTime.Invalid) return;
                    DateAndTime midnight = new DateAndTime(HdMidnight(given.Ticks, SimClock.ConvertToTicks(1f, TimeUnit.Days)));
                    // EA takes no date before now; an alarm for it would be late
                    if (midnight == given || midnight == DateAndTime.Invalid || midnight.Ticks < SimClock.CurrentTicks) return;
                    bool on = ShortcutOn("holidaymidnight"), wrongDay = given.DayOfWeek != midnight.DayOfWeek;
                    if (on) sHdDate.SetValue((object)this, midnight);
                    if (wrongDay) PatchCounters()[on ? kHdMidnight + 1 : kHdMidnight]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHdMidnight + 2]++; }
            }
            public void DateOrig() { } // receives HolidayManager.CalculateDateTimeOfHoliday
        }
    }
}
