# 4301. Player cold spots: daily alarm throw and the empty lot map (coldspotnull, coldspotempty, 2026-12-22)

Status: built from code, NOT RUN in game. Switches `coldspotnull` (tuning `kColdSpotNull`) and `coldspotempty` (tuning
`kColdSpotEmpty`), both default ON. Source `mods/ts3fixes/src/ColdSpots.cs`, checks `Fixes.ColdSpotNullCheck` and
`Fixes.ColdSpotEmptyCheck` (`run|result`, `ColdSpotsChecks.cs`).

Cold spots are community lots the player has not visited within `kGlobalTimeWindowToTrackPlayersPopularLotPreference`
(5) days. `MetaAutonomyTuning` gives them the `VenueIsDeadZone` population curve (fewer NPCs there while the player is away).
The daily `Autonomy.OnceADayCallback` picks them: `MetaAutonomyManager.DecidePlayersLotPreferences` ->
`SelectTodaysUnpopularLots` (cap `kGlobalCapOnUnpopularLotsForPlayer`, shipped 8, weighted by the venue's `ColdSpotPriority`).

## coldspotnull: the daily alarm can throw (EA bug)

- [verified, decompiled] `SelectTodaysUnpopularLots` builds its weighted list only from candidates whose venue type has
  tuning (`GetTuning` non-null). With no such candidate the list stays null, and the `while` loop after it reads
  `list2.Count`: NullReferenceException.
- [verified, extracted Venues tuning, not committed] There is no row for venue type `None` (`Lot`'s default) and four rows
  are world-restricted, so `GetTuning` does return null for some community lots.
- When: after day 5, once every unvisited community lot is untuned (the player has visited every tuned venue; likely in
  small and vacation worlds). It then throws every day [inferred from the code path].
- Effect [verified, decompiled `Autonomy.OnceADayCallback`]: the two lines after it never run,
  `OpportunityManager.ResetOpportunityPhoneCallDailyLimit()` and `LifeEventManager.PurgeLifeEvents()`.
- Fix: a swap of `SelectTodaysUnpopularLots` sees the case first (EA's own candidate rule and `GetTuning`) and skips EA's
  selection, which could not pick anything anyway. A swap of `DecidePlayersLotPreferences` also counts and swallows any other
  throw there while the switch is on, so the rest of the daily callback always runs.

## coldspotempty: an emptied map turns cold spots off (logic improvement on top of lotprune)

- [verified, decompiled] `PruneLotsThatAreNotPlayerPreferred` sets the map to null once it is empty;
  `DecidePlayersLotPreferences` then skips the selection, and `SelectTodaysUnpopularLots` also needs a non-null map for every
  candidate. Upstream's `lotprune` (docs/590 B14) makes pruning work, so a player who visited no community lot for 5 days now
  ends up with no cold spots at all, although every community lot is unvisited. Before lotprune the map never shrank.
- Fix: a null map counts as an empty one. EA's own selection runs with an empty map in place for the call only; the map is
  null again before any other code can read it, so the saved state is EA's. Same 5-day gate, cap and weights. Also covers a
  player who never visited a community lot. Default ON as a clear logic improvement; it also lowers NPC counts on venues the
  player does not use.

The hook holds no enumerator or closure across a game call (`waitinglocals`): the game cannot save one that is asleep at that moment.

## Counters

| Slot | Meaning |
|------|---------|
| 39410 | coldspotnull: throws avoided |
| 39411 | coldspotnull would: EA throws (switch off) |
| 39412 | coldspotnull: other throws in DecidePlayersLotPreferences caught (daily callback continued) |
| 39413 | coldspotempty: selections run with an empty map |
| 39414 | coldspotempty would (switch off) |
| 39415 | errors (EA's code ran unchanged) |

## Proof status

Forced repros `coldspotnull-force` and `coldspotempty-force`, queue `tools/harness/queues/force-coldspots-1222.json`. The
agent step `coldspots_force` stages each case in one synchronous call and restores every static it touched in a `finally`:
the null case fills the lot map with every community lot but one and, when that lot's type is tuned, takes its `sTunings`
row out for the call; the empty case sets the map to null and calls `DecidePlayersLotPreferences`. When the save is inside
EA's 5-day window, the window tunable is set to -1 for the call only (test fixture). Off must show the would counter, on the
fixed counter, errors 0. Built from code, not yet run in game.

Unbounded worlds: one pass over the lot list, once a day.
