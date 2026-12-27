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
    // shortseasonholiday: with a season under 7 days EA puts the holiday on the season's last day, but the season changes that day
    //   at 8:00, so message and moodlet (5:00) last three hours and parties and trick or treat never come. After EA's method the
    //   holiday is one day earlier, not before the first midnight of the season and not in the past. [120560-120562] would / fixed / errors
    // ownholidayparty: the listener that calls off the neighbours' holiday party starts at 0:00 of the holiday, the player's party is
    //   often phoned in the day before. When the neighbours' party is due, it is left out if a played Sim hosts a party of that
    //   season's kind that starts the same day. Asked in SeasonalPartyHook (SeasonsLogic.cs), which has the EA method already.
    //   [120563-120565] would / fixed / errors
    public static partial class Fixes
    {
        const int kHdShort = 120560, kHdOwn = 120563;
        static readonly FieldInfo sHdDate = typeof(HolidayManager).GetField("mStartDateTimeOfHoliday", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        static readonly MethodInfo sHdClear = typeof(NpcSeasonalPartyManager).GetMethod("ClearData", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        delegate void HdClearFn(bool removeListener);

        // from ApplyTuned
        static void ApplyHolidayDay()
        {
            if (!ShortcutOn("shortseasonholiday")) return;
            if (sHdDate == null) AppliedLog().Add("shortseasonholiday: HolidayManager.mStartDateTimeOfHoliday not found, not patched");
            else Patch(typeof(HolidayManager), "CalculateDateTimeOfHoliday", typeof(HolidayDayHook), "DateHook", "DateOrig");
        }

        // One day before EA's date, or EA's date itself when that day is no full day of the season or is past. The hour is for EA's float rounding.
        internal static long HdMoved(long given, long seasonStart, long now, long day, long hour)
        {
            long moved = given - day;
            return moved < now || moved + hour < seasonStart ? given : moved;
        }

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
                    if (given == DateAndTime.Invalid || SeasonsManager.GetSeasonLength(SeasonsManager.CurrentSeason) >= 7 || !SimClock.IsSameDay(given, SeasonsManager.ExpectedEndTime)) return;
                    DateAndTime start = SeasonsManager.StartTime;
                    long day = SimClock.ConvertToTicks(1f, TimeUnit.Days);
                    long first = start.Ticks - SimClock.ConvertToTicks(start.Hour, TimeUnit.Hours) + day;  // the first midnight of the season
                    long moved = HdMoved(given.Ticks, first, SimClock.CurrentTicks, day, SimClock.ConvertToTicks(1f, TimeUnit.Hours));
                    if (moved == given.Ticks) return;
                    bool on = ShortcutOn("shortseasonholiday");
                    if (on) sHdDate.SetValue((object)this, new DateAndTime(moved));
                    PatchCounters()[on ? kHdShort + 1 : kHdShort]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHdShort + 2]++; }
            }
            public void DateOrig() { } // receives HolidayManager.CalculateDateTimeOfHoliday
        }
    }
}
