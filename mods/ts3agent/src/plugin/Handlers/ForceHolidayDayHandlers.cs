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
    // shortseasonholiday_force: a season that began today at 8:00 is given a length, then EA's own method sets the day of the holiday.
    //   run = 4 days; control = 7 days and 1 day, where EA's day stays in both arms.
    // ownholidayparty_force: the selected Sim gets a party of this season's kind, then EA's alarm method for the neighbours' party runs.
    //   run = own party later today; control = own party tomorrow, where the neighbours have theirs in both arms.
    // Lines: "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG", "<switch> control, switch off|on: ...; verdict: OK|WRONG".
    public static partial class Handlers
    {
        const int kFhdShort = 120560, kFhdOwn = 120563;

        static void RegisterForceHolidayDay()
        {
            Dispatcher.Register("shortseasonholiday_force", ForceShortseasonholiday);
            Dispatcher.Register("ownholidayparty_force", ForceOwnholidayparty);
        }

        static object ForceShortseasonholiday(Args a)
        {
            RequireLive();
            return FhdRun(a, "shortseasonholiday", kFhdShort);
        }

        static object ForceOwnholidayparty(Args a)
        {
            RequireLive();
            return FhdRun(a, "ownholidayparty", kFhdOwn);
        }

        static object FhdRun(Args a, string sw, int slot)
        {
            RequireLive();
            string op = a.Str("op", "run");
            if (op != "run" && op != "control") throw new McpException("op: run | control");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kFhdOwn + 2) throw new McpException("setup: ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (!SeasonsManager.Enabled || HolidayManager.Instance == null) throw new McpException("setup: the test needs Seasons and a home world");
            if (SimClock.CurrentTime().Hour < 8f || SimClock.CurrentTime().Hour > 15f) throw new McpException("setup: the test needs a time between 8:00 and 15:00");
            bool control = op == "control", bug, right;
            int would = c[slot], fix = c[slot + 1], err = c[slot + 2];
            string what = slot == kFhdShort ? FhdSeason(control, out bug, out right) : FhdParty(control, out bug, out right);
            would = c[slot] - would; fix = c[slot + 1] - fix; err = c[slot + 2] - err;
            bool on = ModOn(sw) == true;
            string tail = what + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: ";
            Dictionary<string, object> r = Util.Obj();
            if (control) r["line"] = sw + " control, switch " + (on ? "on" : "off") + ": " + tail + (right && would == 0 && fix == 0 && err == 0 ? "OK" : "WRONG");
            else r["line"] = sw + " force (switch " + (on ? "on" : "off") + "): " + tail
                + (err != 0 ? "NOBUG" : !on && bug && would == 1 && fix == 0 ? "BROKEN" : on && right && would == 0 && fix == 1 ? "FIXED" : "NOBUG");
            return r;
        }

        // ---- shortseasonholiday ----
        static string FhdSeason(bool control, out bool bug, out bool right)
        {
            if (!control)
            {
                int hours = FhdHours(4);
                bug = hours == 8; right = hours == 32;
                return "season of 4 days: the holiday begins " + hours + " hours before the season changes";
            }
            int week = FhdHours(7), one = FhdHours(1);
            bug = false; right = week == 56 && one == 8;
            return "season of 7 days: " + week + " hours before the season changes, season of 1 day: " + one;
        }

        // Hours from the holiday's midnight to the change of the season, as EA's method (and the fix) sets it. Nothing else of EA's runs:
        // no alarm, no moodlet, no weather. The game reads none of the four values before they are back.
        static int FhdHours(int length)
        {
            object seasons = FdtGet(null, typeof(SeasonsManager), "sInstance");
            object progress = FdtGet(seasons, typeof(SeasonsManager), "mProgressManager");
            Type tp = progress.GetType();
            object perSeason = FdtGet(progress, tp, "mDaysPerSeason");
            int[] days = (int[])FdtGet(perSeason, perSeason.GetType(), "mValues");
            int[] hadDays = (int[])days.Clone();
            object hadStart = FdtGet(progress, tp, "mStartTime"), hadEnd = FdtGet(progress, tp, "mExpectedEndTime");
            HolidayManager hm = HolidayManager.Instance;
            object hadHoliday = FdtGet(hm, typeof(HolidayManager), "mStartDateTimeOfHoliday");
            FdtVoid ea = (FdtVoid)FdtFn(typeof(FdtVoid), hm, typeof(HolidayManager), "CalculateDateTimeOfHoliday");  // bind-ok: EA's method, swapped by the fix
            long hour = SimClock.ConvertToTicks(1f, TimeUnit.Hours);
            DateAndTime now = SimClock.CurrentTime();
            DateAndTime start = new DateAndTime(now.Ticks - SimClock.ConvertToTicks(now.Hour, TimeUnit.Hours) + 8 * hour);
            DateAndTime end = new DateAndTime(start.Ticks + length * SimClock.ConvertToTicks(1f, TimeUnit.Days));
            DateAndTime got;
            try
            {
                for (int i = 0; i < days.Length; i++) days[i] = length;
                FdtSet(progress, tp, "mStartTime", start);
                FdtSet(progress, tp, "mExpectedEndTime", end);
                ea();
                got = (DateAndTime)FdtGet(hm, typeof(HolidayManager), "mStartDateTimeOfHoliday");
            }
            finally
            {
                Array.Copy(hadDays, days, days.Length);
                FdtSet(progress, tp, "mStartTime", hadStart);
                FdtSet(progress, tp, "mExpectedEndTime", hadEnd);
                FdtSet(hm, typeof(HolidayManager), "mStartDateTimeOfHoliday", hadHoliday);
            }
            if (got == DateAndTime.Invalid) throw new McpException("setup: EA set no holiday for a season of " + length + " days");
            return (int)Math.Round((end.Ticks - got.Ticks) / (double)hour);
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
