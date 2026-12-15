using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/370 §130 kCloudedRhHhProSports (default off, needs kCloudedRabbitHoleHousehold): a household ProSports job may park like
    // any other household job (§74). Readers of the stadium [verified, decompiled 1.67 ProSports.cs / Stadium.cs]:
    // - the stadium simulates every game (ResetScore at kick-off advances the static season counter, score alarms, StopScore,
    //   PlayerWinPercentage) and the career's game-day alarms read it (hour-before push via Sim.CareerLocation, game-day carpools,
    //   StartGame, GameDayEndAlarmHandler reads the live score): the row is in on every game day from the first stadium or career
    //   alarm minus the page-in margin to the take-home carpool drop-off plus the end margin (CloudedRhHouseholdCore.GameDayWindow),
    //   whether or not this Sim plays, so the season counter runs as vanilla.
    // - GamesTillSeasonEnds (career panel, any time) reads mCareerLoc directly: served from Stadium's statics (every IStadium,
    //   combo stadiums included, answers kGameDaysInSeason - mGamesPlayedInSeason), no page-in.
    // - ScheduleGameDayCarpool, StartGame, GameDayEndAlarmHandler on a parked job: lent (§74.9), EA's body runs bound.
    //   GameDayEndAlarmHandler parked = the window failed (page-in refused): logged "rhhh prosports late", the score is not vanilla.
    // - Stadium.PlayerWinPercentage and PlayGame.Definition.Test read CareerLoc.Owner: the §74.10 getter stand-in (frame match).
    // Unknown readers (mods) of a parked job's CareerLoc read null, as for every parked job. Counters [6029] game-day window holds,
    // [6030] lends, [6031] season answers served.
    public static partial class Fixes
    {
        static bool RhHhPsOn() { return RhHhOn() && Instantiator.kCloudedRhHhProSports; }
        static bool sHkPsSeason, sHkPsCarpool, sHkPsStart, sHkPsEnd;
        static FieldInfo sPsPlayed, sPsDays;
        static int sPsLate;

        static void RhHhInstallProSports()
        {
            if (!Instantiator.kCloudedRhHhProSports) return;
            const BindingFlags st = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
            sPsPlayed = typeof(Stadium).GetField("mGamesPlayedInSeason", st);
            sPsDays = typeof(Stadium).GetField("kGameDaysInSeason", st);
            sHkPsSeason = sPsPlayed != null && sPsDays != null && Patch(typeof(ProSports), "get_GamesTillSeasonEnds", Type.EmptyTypes, typeof(RhHhPsHook), "SeasonHook", "SeasonOrig");
            sHkPsCarpool = Patch(typeof(ProSports), "ScheduleGameDayCarpool", new Type[] { typeof(bool) }, typeof(RhHhPsHook), "CarpoolHook", "CarpoolOrig");
            sHkPsStart = Patch(typeof(ProSports), "StartGame", Type.EmptyTypes, typeof(RhHhPsHook), "StartHook", "StartOrig");
            sHkPsEnd = Patch(typeof(ProSports), "GameDayEndAlarmHandler", Type.EmptyTypes, typeof(RhHhPsHook), "EndHook", "EndOrig");
        }
        // reader rows: with the switch off ProSports never parks (RhHhNoPark), so the old rows stay true
        static bool RhHhPsSeasonOk() { return !Instantiator.kCloudedRhHhProSports || sHkPsSeason; }
        static bool RhHhPsCarpoolOk() { return !Instantiator.kCloudedRhHhProSports || sHkPsCarpool; }
        static bool RhHhPsGameOk() { return !Instantiator.kCloudedRhHhProSports || (sHkPsStart && sHkPsEnd); }
        static bool RhHhPsOwnerOk() { return !Instantiator.kCloudedRhHhProSports || sHkLocRead; }

        // the stadium row must be in now: today is a game day and the clock is inside the game-day window
        static bool RhHhPsWindow()
        {
            if (!RhHhPsOn()) return false;
            double first = Math.Min(ProSports.GameStartTime - 1.0, Math.Min(ProSports.GameStartTime - Career.kHoursBeforeStartCarpoolArrives,
                Math.Min(ProSports.GameKickOffTime - 1.0, ProSports.GameKickOffTime - TheatreSandwichBoard.TimeBeforeShowToUpdate)));
            bool w = CloudedRhHouseholdCore.GameDayWindow(ProSports.IsGameDay(SimClock.CurrentDayOfWeek), SimClock.HoursPassedOfDay, first, ProSports.GameEndTime + 1.0);
            if (w) PatchCounters()[6029]++;
            return w;
        }

        public class RhHhPsHook
        {
            public int SeasonHook()
            {
                ProSports c = (ProSports)(object)this;
                if (RhHhPsOn() && RhHhParkedOcc(c))
                {
                    try { PatchCounters()[6031]++; return (int)sPsDays.GetValue(null) - (int)sPsPlayed.GetValue(null); }
                    catch (Exception) { }
                }
                return SeasonOrig();
            }
            public int SeasonOrig() { return 0; }
            public void CarpoolHook(bool bReschedule)
            {
                ProSports c = (ProSports)(object)this;
                List<RhHhLent> l = RhHhPsOn() && RhHhParkedOcc(c) ? RhHhPsLend(c, "game-day carpool") : null;
                try { CarpoolOrig(bReschedule); } finally { RhHhUnlend(l); }
            }
            public void CarpoolOrig(bool bReschedule) { }
            public void StartHook()
            {
                ProSports c = (ProSports)(object)this;
                List<RhHhLent> l = RhHhPsOn() && RhHhParkedOcc(c) ? RhHhPsLend(c, "start game") : null;
                try { StartOrig(); } finally { RhHhUnlend(l); }
            }
            public void StartOrig() { }
            public void EndHook()
            {
                ProSports c = (ProSports)(object)this;
                List<RhHhLent> l = null;
                if (RhHhPsOn() && RhHhParkedOcc(c))
                {
                    if (sPsLate++ < 20) CbDiag("cloudedborn: rhhh prosports late sim=" + (c.OwnerDescription == null ? "?" : c.OwnerDescription.FullName));
                    l = RhHhPsLend(c, "game end");
                }
                try { EndOrig(); } finally { RhHhUnlend(l); }
            }
            public void EndOrig() { }
        }

        static List<RhHhLent> RhHhPsLend(ProSports c, string why)
        {
            PatchCounters()[6030]++;
            return RhHhLend(c.OwnerDescription, "prosports " + why);
        }
    }
}
