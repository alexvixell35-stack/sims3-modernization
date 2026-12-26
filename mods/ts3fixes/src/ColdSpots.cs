using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // coldspotnull / coldspotempty (tunings kColdSpotNull / kColdSpotEmpty, both ON by default; docs/4301). The player's
    // "cold spots": community lots the player has not visited in kGlobalTimeWindowToTrackPlayersPopularLotPreference (5) days,
    // which the venue population curve treats as dead zones (MetaAutonomyTuning: VenuePopulationCurveType.VenueIsDeadZone).
    //
    // coldspotnull [verified, decompiled MetaAutonomyManager.SelectTodaysUnpopularLots]: the candidate list (community and
    // dorm lots missing from sLotPopularityMapForPlayer) is turned into a weighted list only for lots whose venue type has
    // tuning (GetTuning non-null); the weighted list stays null when none has, and the loop after it reads list2.Count
    // with no null check. [verified, extracted Venues tuning, not committed] There is no row for venue type None (Lot's
    // default) and four rows are world-restricted. So once every unvisited community lot is untuned, the daily alarm
    // (Autonomy.OnceADayCallback) throws a NullReferenceException in DecidePlayersLotPreferences, every day, and its two
    // later lines never run: OpportunityManager.ResetOpportunityPhoneCallDailyLimit and LifeEventManager.PurgeLifeEvents.
    // Fix: the case is seen before EA's body runs (EA's own candidate rule and GetTuning) and EA's selection is skipped
    // (no cold spot can be picked: there is no tuned candidate). Also, with the switch on, a throw from anything else in
    // DecidePlayersLotPreferences is counted and swallowed, so the rest of the daily callback still runs.
    //
    // coldspotempty (logic improvement, on top of upstream's lotprune, docs/590 B14): PruneLotsThatAreNotPlayerPreferred
    // sets the map to null once it is empty, and DecidePlayersLotPreferences / SelectTodaysUnpopularLots then pick no cold
    // spot at all, although every community lot is then unvisited. Before lotprune the map never shrank, so this hardly
    // happened; with it, a player who visited no community lot for 5 days loses all cold spots. Fix: a null map counts as
    // an empty one: EA's own selection runs with an empty map for the call (the map is null again before anything else can
    // read it, so the saved state is EA's). Same 5-day gate, same cap and weights.
    //
    // Counters: [39410] coldspotnull throws avoided, [39411] coldspotnull would (EA throws, switch off), [39412] other
    // throws in DecidePlayersLotPreferences caught (coldspotnull on), [39413] coldspotempty selections run with an empty map,
    // [39414] coldspotempty would (switch off), [39415] errors (EA's code ran unchanged). Check: ColdSpotsChecks.cs.
    public static partial class Fixes
    {
        const int kCspNullFixed = 39410, kCspNullWould = 39411, kCspCaught = 39412, kCspEmptyFixed = 39413, kCspEmptyWould = 39414, kCspErrors = 39415;
        static readonly FieldInfo sCspMap = typeof(MetaAutonomyManager).GetField("sLotPopularityMapForPlayer", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);

        static void ApplyColdSpots()
        {
            if (!ShortcutOn("coldspotnull") && !ShortcutOn("coldspotempty")) return;
            if (sCspMap == null) { AppliedLog().Add("coldspots: not found: MetaAutonomyManager.sLotPopularityMapForPlayer"); return; }
            Patch(typeof(MetaAutonomyManager), "SelectTodaysUnpopularLots", Type.EmptyTypes, typeof(CspHook), "SelectHook", "SelectOrig");
            Patch(typeof(MetaAutonomyManager), "DecidePlayersLotPreferences", Type.EmptyTypes, typeof(CspHook), "DecideHook", "DecideOrig");
        }

        // Pure (also used by the check). What SelectTodaysUnpopularLots does: 0 = EA's body as is, 1 = skip it (EA would throw:
        // candidates but none tuned), 2 = EA's body with an empty map in place of null.
        internal static int CspPlan(bool pastWindow, bool mapNull, int candidates, int tuned, bool nullOn, bool emptyOn)
        {
            if (!pastWindow || candidates == 0) return 0;
            if (mapNull && !emptyOn) return 0;          // EA: a null map picks nothing (and cannot throw)
            if (tuned == 0) return nullOn ? 1 : 0;      // EA's NullReferenceException case
            return mapNull ? 2 : 0;
        }

        static List<Lot> CspLots()
        {
            List<Lot> r = new List<Lot>();
            foreach (Lot lot in LotManager.AllLots) r.Add(lot);
            return r;
        }

        public class CspHook
        {
            public static void SelectHook()
            {
                int[] c = PatchCounters();
                int plan = 0;
                bool mapNull = false, nullOn = ShortcutOn("coldspotnull"), emptyOn = ShortcutOn("coldspotempty");
                try
                {
                    bool past = SimClock.ElapsedCalendarDays() > (int)MetaAutonomyManager.kGlobalTimeWindowToTrackPlayersPopularLotPreference;
                    IDictionary map = sCspMap.GetValue(null) as IDictionary;
                    mapNull = map == null;
                    int cand = 0, tuned = 0;
                    if (past)
                    {
                        List<Lot> lots = CspLots();  // a copy and an index loop: the venue read can wait, and the game cannot save an enumerator
                        for (int i = 0; i < lots.Count; i++)
                        {
                            Lot lot = lots[i];
                            if (lot == null || (!lot.IsCommunityLot && !lot.IsDormitoryLot) || (map != null && map.Contains(lot.LotId))) continue;
                            cand++;
                            if (MetaAutonomyManager.GetTuning(lot.GetMetaAutonomyVenueType()) != null) tuned++;
                        }
                    }
                    plan = CspPlan(past, mapNull, cand, tuned, nullOn, emptyOn);
                    if (past && cand > 0)
                    {
                        if (tuned == 0 && !nullOn && !mapNull) c[kCspNullWould]++;
                        if (mapNull && !emptyOn) c[kCspEmptyWould]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kCspErrors]++; plan = 0; }
                if (plan == 1) { c[kCspNullFixed]++; return; }
                if (plan != 2) { SelectOrig(); return; }
                bool swapped = false;
                try
                {
                    sCspMap.SetValue(null, Activator.CreateInstance(sCspMap.FieldType));
                    swapped = true;
                    SelectOrig();
                    c[kCspEmptyFixed]++;
                }
                finally { if (swapped) sCspMap.SetValue(null, null); }
            }
            public static void SelectOrig() { } // the original

            public static void DecideHook()
            {
                bool wasNull = false;
                try { wasNull = sCspMap.GetValue(null) == null; }
                catch (Exception) { PatchCounters()[kCspErrors]++; }
                try { DecideOrig(); }
                catch (ResetException) { throw; }
                catch (Exception)
                {
                    if (!ShortcutOn("coldspotnull")) throw;
                    PatchCounters()[kCspCaught]++;  // the daily callback's later work still runs
                    return;
                }
                // EA's DecidePlayersLotPreferences skips the selection when the map was null; with a null map EA's selection
                // picks nothing, so this call is EA's result with coldspotempty off and counts the would there.
                if (wasNull) SelectHook();
            }
            public static void DecideOrig() { } // the original
        }
    }
}
