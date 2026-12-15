namespace Ts3Fixes
{
    // docs/370 §164 festival lots clouding (kCloudedFestivalLots, default off): the game-free rules, so the selftest
    // (tools/selftest/festivalcloud) can drive every branch. Season ints are EA's SeasonalLotMarker.LotSeason values (Common 0,
    // Spring 1, Summer 2, Fall 3, Winter 4, Construction 5) [verified, SeasonalLotMarker.cs:24]; the glue maps EA's Season flags.
    public static class CloudedFestivalCore
    {
        public const int kLsConstruction = 5, kLsNone = -1;

        // EA's season pick, as SeasonalLotMarker.UpdateSeason / IsKickNeeded compute it: the Construction set on day 0 when the marker
        // holds one, else the current season (currentLs: the glue's LotSeason of SeasonsManager.CurrentSeason). kLsNone = EA keeps the marker's season
        // (UpdateSeason with Seasons off). IsKickNeeded does not test SeasonsManager.Enabled; UpdateSeason does: enabledGate selects which.
        public static int TargetSeason(bool ep8, bool enabled, bool enabledGate, float daysElapsed, int constructionItems, int currentLs)
        {
            if (!ep8 || enabledGate && !enabled) return kLsNone;
            if (daysElapsed < 1f && constructionItems > 0) return kLsConstruction;
            return currentLs >= 1 && currentLs <= 4 ? currentLs : kLsNone;
        }

        // IsKickNeeded's test (no side effects): the season moved and either set holds items. items[ls] = mSeasonalItems[ls].Count.
        public static bool KickPending(int markerSeason, int target, int[] items)
        {
            if (target == kLsNone || target == markerSeason || items == null) return false;
            return Count(items, target) > 0 || Count(items, markerSeason) > 0;
        }
        static int Count(int[] items, int ls) { return ls >= 0 && ls < items.Length ? items[ls] : 0; }

        // docs/398: the page-in lead in sim hours widens with the game speed (a page-in takes the same real time, a sim hour passes
        // faster): speed 1 normal / paused, 2 double, 3 triple, 4 ultra, as CloudedSliced's ETA factor. Never below the base lead.
        public static float Lead(float baseHours, int speed) { return baseHours * (speed < 1 ? 1 : speed > 4 ? 4 : speed); }

        // docs/398 (I-742-6): EA's SetSeason resets Sims / intersecting objects and regenerates the imposter only in a yielding
        // context. kKickNow = already yielding; kKickDefer = hand the kick to a one-shot task; kKickSkip = do not kick (unknown scope).
        public const int kKickNow = 0, kKickDefer = 1, kKickSkip = 2;
        public static int KickRoute(bool knownScope, bool yielding) { return !knownScope ? kKickSkip : yielding ? kKickNow : kKickDefer; }

        // Open hours [open, close) with the page-in lead before the opening, midnight wrap as CloudedCore.InOpenHours. A lead that
        // reaches past the closing hour covers the whole day (open == close: a 24 h span, always open).
        public static bool InWindow(float hour, float open, float close, float lead)
        {
            float len = close > open ? close - open : close + 24f - open;
            if (lead < 0f) lead = 0f;
            if (len + lead >= 24f) return true;
            float start = open - lead;
            if (start < 0f) start += 24f;
            float end = close;
            return start < end ? hour >= start && hour < end : hour >= start || hour < end;
        }

        // Why a festival lot must stay loaded now (null = it may cloud). on = kCloudedFestivalLots (needs kCloudedSeasonReplay);
        // off = the always-on M4 rule (any marker or the festival sub type refuses). readFail: a fact could not be read -> refuse.
        // job = Occupation.DoesLotHaveAnyActiveJobs (an active-household Sim's job is set up here: EA's 3:00 skips this lot's cleanup
        // and kick that day, Lot.cs:7729) -> the lot stays loaded as vanilla (household scope).
        public static string Hold(bool on, int markers, bool festivalSub, bool readFail, bool job, bool inWindow, bool kickPending, bool noticePending, int markerSeason)
        {
            if (markers <= 0 && !festivalSub) return null;
            if (!on) return "festival";
            if (readFail) return "festival check threw (unknown)";
            if (markers > 1) return "festival markers=" + markers;   // EA reads objects[0] only; two markers = H9 ensure twin, never page out
            if (job) return "festival active job (household)";
            if (inWindow) return "festival window";
            if (kickPending) return "festival kick pending";
            if (noticePending) return "festival notice pending";
            if (markers == 0) return "festival sub type without a marker";   // EA ensures one at the next load; page-out would hide that
            return markerSeason == kLsNone ? "festival season unknown" : null;
        }

        // Live rule for a paged-out festival lot (the CbScan special rule). cached = the page-out snapshot of this lot exists (re-cloud
        // this session); a born festival lot without one keeps the old rule (due at once).
        // docs/1002 G6: a born lot with no page-out snapshot is due at once when either fact makes it a festival lot: the festival sub
        // type, or a SeasonalLotMarker seen at the born mark (before, a marker lot of another sub type was never due).
        public static bool BornDue(bool festivalSub, bool markerAtMark) { return festivalSub || markerAtMark; }

        public static bool Due(bool on, bool cached, bool job, bool inWindow, bool kickPending)
        {
            if (!on || !cached) return true;
            return job || inWindow || kickPending;
        }

        // Page-in replay of the marker (replaces the unconditional UpdateSeason): what vanilla's loaded lot did meanwhile.
        //   kReplayAlarms: the season did not move, or it moved and no 3:00 came yet (vanilla still shows the old set and kicks at the
        //                 next 3:00 itself): only the light alarms are put back (UpdateAlarms, as UpdateSeason's tail)
        //   kReplayKick:   a 3:00 passed since the season moved: vanilla kicked (IsKickNeeded, ChangeSeason, UpdateSeason)
        //   kReplayUpdate: no season log for this lot (born from a save list): EA's PostWorldLoad body (UpdateSeason) as before
        public const int kReplayAlarms = 0, kReplayKick = 1, kReplayUpdate = 2;
        public static int Replay(bool on, bool logged, bool kickPending, bool kickMissed)
        {
            if (!on || !logged) return kReplayUpdate;
            if (!kickPending) return kReplayAlarms;
            return kickMissed ? kReplayKick : kReplayAlarms;
        }
        public static string ReplayName(int r) { return r == kReplayAlarms ? "alarms" : r == kReplayKick ? "kick" : "update"; }
    }
}
