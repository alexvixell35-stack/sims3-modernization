using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;

namespace Ts3Agent
{
    // Forced repros for docs/12565. Each op is one step and puts everything back before it ends; without Seasons both stop with "setup:".
    // holidaymidnight_force: EA's own methods make season after season (each starts where the last one ended) and set the holiday; the
    //   clock is put at the season's start for that and at noon to ask "is today the holiday?".
    //   run = the first holiday from day 340 on that EA's sums put before midnight; control = one near day 20, right in both arms;
    //   ticks = no switch: which day the game reads for the ticks around midnight of day 400, 700 and 1000, and if (float) rounds the count.
    // ownholidayparty_force: the selected Sim gets a party of this season's kind, then EA's alarm method for the neighbours' party runs.
    //   run = own party later today; control = own party tomorrow, where the neighbours have theirs in both arms.
    // Lines: "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" (holidaymidnight: SETUP when nothing was tested),
    //   "<switch> control, switch off|on: ...; verdict: OK|WRONG".
    public static partial class Handlers
    {
        const int kFhdMidnight = 120560, kFhdOwn = 120563;

        static void RegisterForceHolidayDay()
        {
            Dispatcher.Register("holidaymidnight_force", ForceHolidaymidnight);
            Dispatcher.Register("ownholidayparty_force", ForceOwnholidayparty);
        }

        static object ForceHolidaymidnight(Args a)
        {
            RequireLive();
            string op = a.Str("op", "run");
            if (op != "run" && op != "control" && op != "ticks") throw new McpException("op: run | control | ticks");
            Dictionary<string, object> r = Util.Obj();
            if (op == "ticks") { r["line"] = "holidaymidnight ticks: " + FhdTicks(); return r; }
            bool control = op == "control", on = ModOn("holidaymidnight") == true, bug = false, right = false;
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            string what, setup = null;
            int would = 0, fix = 0, err = 0;
            if (c == null || c.Length <= kFhdMidnight + 2) what = setup = "ts3fixes counters missing or too short";
            else if (!SeasonsManager.Enabled || HolidayManager.Instance == null) what = setup = "the test needs Seasons and a home world";
            else
            {
                would = c[kFhdMidnight]; fix = c[kFhdMidnight + 1]; err = c[kFhdMidnight + 2];
                what = FhdHoliday(control ? 20 : 340, !control, on, out bug, out right, out setup);
                would = c[kFhdMidnight] - would; fix = c[kFhdMidnight + 1] - fix; err = c[kFhdMidnight + 2] - err;
            }
            string verdict = setup != null ? "SETUP"
                : control ? (right && would == 0 && fix == 0 && err == 0 ? "OK" : "WRONG")
                : !on && bug && would == 1 && fix == 0 && err == 0 ? "BROKEN" : on && right && would == 0 && fix == 1 && err == 0 ? "FIXED" : "NOBUG";
            r["line"] = "holidaymidnight " + (control ? "control, switch " + (on ? "on" : "off") : "force (switch " + (on ? "on" : "off") + ")")
                + ": " + what + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: " + verdict;
            return r;
        }

        static object ForceOwnholidayparty(Args a)
        {
            RequireLive();
            const string sw = "ownholidayparty";
            const int slot = kFhdOwn;
            string op = a.Str("op", "run");
            if (op != "run" && op != "control") throw new McpException("op: run | control");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kFhdOwn + 2) throw new McpException("setup: ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (!SeasonsManager.Enabled || HolidayManager.Instance == null) throw new McpException("setup: the test needs Seasons and a home world");
            if (SimClock.CurrentTime().Hour < 8f || SimClock.CurrentTime().Hour > 15f) throw new McpException("setup: the test needs a time between 8:00 and 15:00");
            bool control = op == "control", bug, right;
            int would = c[slot], fix = c[slot + 1], err = c[slot + 2];
            string what = FhdParty(control, out bug, out right);
            would = c[slot] - would; fix = c[slot + 1] - fix; err = c[slot + 2] - err;
            bool on = ModOn(sw) == true;
            string tail = what + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: ";
            Dictionary<string, object> r = Util.Obj();
            if (control) r["line"] = sw + " control, switch " + (on ? "on" : "off") + ": " + tail + (right && would == 0 && fix == 0 && err == 0 ? "OK" : "WRONG");
            else r["line"] = sw + " force (switch " + (on ? "on" : "off") + "): " + tail
                + (err != 0 ? "NOBUG" : !on && bug && would == 1 && fix == 0 ? "BROKEN" : on && right && would == 0 && fix == 1 ? "FIXED" : "NOBUG");
            return r;
        }

        // ---- holidaymidnight ----
        delegate DateAndTime FhdEndFn(DateAndTime now, float remainingDays);
        delegate bool FhdBool();

        // Season (14 days) after season from the given day on, by EA's own methods. want: is the holiday wanted whose date reads as the wrong day?
        // Everything is back before the step ends and nothing else of EA's runs: no alarm, no moodlet, no weather.
        static string FhdHoliday(int fromDay, bool want, bool on, out bool bug, out bool right, out string setup)
        {
            bug = right = false; setup = null;
            const int kDays = 14;  // day 340 + 14: wrong from day 351 when the game keeps the tick count exact, from 687 when it rounds it to a float
            object seasons = FdtGet(null, typeof(SeasonsManager), "sInstance");
            object progress = FdtGet(seasons, typeof(SeasonsManager), "mProgressManager");
            Type tp = progress.GetType(), th = typeof(HolidayManager);
            object perSeason = FdtGet(progress, tp, "mDaysPerSeason");
            int[] days = (int[])FdtGet(perSeason, perSeason.GetType(), "mValues");
            int[] hadDays = (int[])days.Clone();
            object hadStart = FdtGet(progress, tp, "mStartTime"), hadEnd = FdtGet(progress, tp, "mExpectedEndTime");
            HolidayManager hm = HolidayManager.Instance;
            object hadHoliday = FdtGet(hm, th, "mStartDateTimeOfHoliday");
            long hadAdvanced = (long)FdtGet(null, typeof(SimClock), "sTicksAdvanced");
            FhdEndFn endOf = (FhdEndFn)Delegate.CreateDelegate(typeof(FhdEndFn), progress, tp.GetMethod("GetEndTimeForSeason", kFdtAll, null, new Type[] { typeof(DateAndTime), typeof(float) }, null));  // bind-ok: EA's method
            FdtVoid setDate = (FdtVoid)FdtFn(typeof(FdtVoid), hm, th, "CalculateDateTimeOfHoliday");  // bind-ok: EA's method, swapped by the fix
            FhdBool isToday = (FhdBool)FdtFn(typeof(FhdBool), hm, th, "get_IsHolidayToday");  // bind-ok: EA's getter
            long day = SimClock.ConvertToTicks(1f, TimeUnit.Days);
            try
            {
                for (int i = 0; i < days.Length; i++) days[i] = kDays;
                DateAndTime start = endOf(new DateAndTime((fromDay - 1) * day + day / 2), 0f);  // the change of season on that day
                for (int n = 0; n < 200; n++)
                {
                    DateAndTime end = endOf(start, kDays);
                    // the same two sums as CalculateDateTimeOfHoliday, to know EA's date in both arms
                    DateAndTime eas = SimClock.Subtract(SimClock.Subtract(end, TimeUnit.Hours, end.Hour), TimeUnit.Days, 2f);
                    long real = (eas.Ticks + day / 2) / day;
                    DaysOfTheWeek realDay = SimClock.IntToDay((int)(real % 7));
                    if ((eas.DayOfWeek != realDay) != want) { start = end; continue; }

                    FdtSet(progress, tp, "mStartTime", start);
                    FdtSet(progress, tp, "mExpectedEndTime", end);
                    FhdClock(start.Ticks);
                    setDate();
                    DateAndTime got = (DateAndTime)FdtGet(hm, th, "mStartDateTimeOfHoliday");
                    FhdClock(real * day - day / 2);
                    bool before = isToday();
                    FhdClock(real * day + day / 2);
                    bool today = isToday();
                    if (!on && got != eas) setup = "EA's method gave another date than EA's sums";
                    bug = got.DayOfWeek != realDay && before && !today;
                    right = got.DayOfWeek == realDay && !before && today;
                    return "season ends on day " + (real + 2) + " at " + end.Hour + " h; EA's date " + (eas.Ticks - real * day) + " ticks from midnight of day " + real + " (" + realDay
                        + ") reads " + eas.DayOfWeek + "; stored " + (got.Ticks - real * day) + " ticks, reads " + got.DayOfWeek
                        + ", holiday at noon the day before " + before + ", on the day " + today + (setup != null ? "; " + setup : "");
                }
            }
            finally
            {
                FdtSet(null, typeof(SimClock), "sTicksAdvanced", hadAdvanced);
                Array.Copy(hadDays, days, days.Length);
                FdtSet(progress, tp, "mStartTime", hadStart);
                FdtSet(progress, tp, "mExpectedEndTime", hadEnd);
                FdtSet(hm, th, "mStartDateTimeOfHoliday", hadHoliday);
            }
            setup = "no such holiday in 200 seasons from day " + fromDay;
            return setup;
        }

        // The script clock only: the engine's clock (World.SetAdvancedTime) is not told.
        static void FhdClock(long ticks)
        {
            FdtSet(null, typeof(SimClock), "sTicksAdvanced", (long)FdtGet(null, typeof(SimClock), "sTicksAdvanced") + ticks - SimClock.CurrentTicks);
        }

        // Day of the week (0 = Sunday) as EA's DayOfWeek reads it from 6 ticks before to 3 ticks after midnight.
        static string FhdTicks()
        {
            long day = SimClock.ConvertToTicks(1f, TimeUnit.Days);
            string s = "";
            foreach (int n in new int[] { 400, 700, 1000 })
            {
                s += "day " + n + " (" + n % 7 + ") -6..+3:";
                for (int o = -6; o <= 3; o++) s += " " + SimClock.DayToInt(new DateAndTime(n * day + o).DayOfWeek);
                s += "; ";
            }
            long t = 1000 * day - 1;
            float f = (float)t;
            return s + "(float)" + t + " used at once " + (long)(double)(float)t + ", from a float variable " + (long)f
                + ", days " + SimClock.ConvertFromTicks(t, TimeUnit.Days).ToString("R");
        }

        // ---- ownholidayparty ----
        static readonly string[] kFhdNpcStatics = { "sNpcPartyType", "sLastPartyLot", "sPendingRequestHighestCelebrityLevelForForcedNpcParty", "sHighestCelebrityLevelForForcedNpcParty" };

        static string FhdParty(bool control, out bool bug, out bool right)
        {
            Sim host = PlumbBob.SelectedActor;
            if (host == null || host.LotHome == null || host.LotHome.IsWorldLot) throw new McpException("setup: no selected Sim with a home");
            if (NpcParty.GetScheduledNpcParty() != null) throw new McpException("setup: the neighbours have a party already");
            if (NpcSeasonalPartyManager.sStartNpcSesonalPartyAlarm != AlarmHandle.kInvalidHandle || FdtGet(null, typeof(NpcSeasonalPartyManager), "sPlayerScheduledPartyEvent") != null)
                throw new McpException("setup: the save has a holiday today, its party alarm would be lost");
            foreach (Situation s in Situation.sAllSituations)
            {
                Party p = s as Party;
                if (p != null && p.Host != null && p.Host.IsSelectable) throw new McpException("setup: the played family has a party already");
            }
            object hadLatest = FdtGet(null, typeof(Party), "sLatestPartyTime");
            object[] had = new object[kFhdNpcStatics.Length];
            for (int i = 0; i < had.Length; i++) had[i] = FdtGet(null, typeof(NpcParty), kFhdNpcStatics[i]);
            FdtVoid ea = (FdtVoid)FdtFn(typeof(FdtVoid), null, typeof(NpcSeasonalPartyManager), "ScheduleNpcParty");  // bind-ok: EA's static method, swapped by the fixes
            Party own = null;
            bool made;
            try
            {
                own = FhdOwn(host, SimClock.Add(SimClock.CurrentTime(), TimeUnit.Hours, control ? 24f : 8f));
                ea();
                made = NpcParty.GetScheduledNpcParty() != null;
            }
            finally
            {
                NpcParty theirs = NpcParty.GetScheduledNpcParty();
                if (theirs != null) theirs.Exit();  // before its invitation, which comes by alarm
                if (own != null) own.Exit();
                FdtSet(null, typeof(Party), "sLatestPartyTime", hadLatest);
                for (int i = 0; i < had.Length; i++) FdtSet(null, typeof(NpcParty), kFhdNpcStatics[i], had[i]);
            }
            if (NpcParty.GetScheduledNpcParty() != null || Situation.sAllSituations.Contains(own)) throw new McpException("a party of the test is still there");
            if (!made && (control || ModOn("ownholidayparty") != true)) throw new McpException("setup: EA found no host or guests for the neighbours' party");
            bug = made; right = control ? made : !made;
            return "own " + own.GetType().Name + (control ? " tomorrow" : " later today") + ", neighbours' party made " + made;
        }

        // Made as if phoned in the day before: Phone.cs tells EA's listener, the constructor does not. No guests, so nobody is called.
        static Party FhdOwn(Sim host, DateAndTime start)
        {
            List<SimDescription> none = new List<SimDescription>();
            switch (SeasonsManager.CurrentSeason)
            {
                case Season.Fall: return new CostumeParty(host.LotHome, host, none, OutfitCategories.Everyday, start);
                case Season.Summer: return new PoolParty(host.LotHome, host, none, OutfitCategories.Everyday, start);
                case Season.Winter: return new FeastParty(host.LotHome, host, none, OutfitCategories.Everyday, start);
            }
            return new HouseParty(host.LotHome, host, none, OutfitCategories.Everyday, start, false);
        }
    }
}
