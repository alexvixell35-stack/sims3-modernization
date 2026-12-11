# 898: venues in view get their visitors from the NPCs nobody can see (`seenlotdirector`)

2026-12-11, branch `fix/seenlotdirector-1211` (on `fix/unseenpark-1211`). Default off, NPCs only, **built from code,
not yet run in game**. The player's idea of 2026-12-11: allocate Sims to lots better, so that parking the autonomy of
unseen NPCs (`unseenparkidle`, docs/897) is not noticeable. A community venue the player can see that holds fewer Sims
than EA's own target for this hour gets EA's own visit interaction queued on idle NPCs nobody can see, parked ones
first. Results may differ from EA's where the outcome is better (approved). Household, selected and unknown-scope Sims
are never directed.

## 1. Why

`unseenparkidle` holds an idle unseen NPC's autonomy for 30-60 sim-minutes. A held Sim runs no search, so it never
answers the pull of a venue that wants people; the risk named in docs/897 §6 is fewer arrivals on lots in view (counter
823). The pull itself is EA's and stays EA's: this switch only makes sure it reaches the Sims we parked, and only for
lots the player can see.

## 2. How EA allocates visitors [verified, decompiled Sims3GameplaySystems]

- **The ad.** `Lot.OnStartup` adds two meta ads to every lot: `VisitLot.Singleton` (homes) and
  `VisitCommunityLot.Singleton` (`Lot.MetaAds`). Venue lots register as public meta objects
  (`Autonomy.AddPublicMetaObject`, by `MetaAutonomyType`).
- **The search.** `Autonomy.ScoreInteractionsForMetaAutonomy` runs inside a Sim's autonomy search when
  `CanRunAnyMetaAutonomy` (`AllowedToRunMetaAutonomy`, not `AutonomyDisabled`, not
  `Sim.IsSimInSituationWhichRulesOutMetaAutonomy`: role, party guest, group, conversation, invite) and
  `CanRunFullMetaAutonomy` (`AutonomyRestrictions.IsMetaAutonomyEnabled`). It walks `sPublicMetaObjects` plus the
  Sim's `mLotsKnownAbout` and scores each ad (`ScoreInteractionsForMetaObject`), then go home / stay home / yard.
- **The score.** `MetaInteractionScoredByVenue.CalculateScore` = `IMetaObject.HowMuchItWantsSimToCome(sim, hour)`
  (times `kGlobalMultiplierForCelebritiesScoreToGoToDeadZone` for a celebrity and a dead zone). For a venue,
  `Lot.HowMuchItWantsSimToCome(MetaAutonomyVenueType, ...)`:
  - current = `Lot.NumSimsGoingToOrAtThisLot`: Sims on the lot + Sims elsewhere on the lot's `ReferenceList` (an
    interaction on the lot in their queue, added by `InteractionInstance.OnAddedToQueue`) + the followers of their
    `VisitCommunityLot`;
  - desired = `Autonomy.GetDesiredNumSimsForMetaObject` = `MetaAutonomyTuning.DesiredNumSims` (the venue's hour curve
    by `VenuePopulationCurveType`: dead zone / household not around / popular for the household / household member
    around, downtown and full-moon variants; hot spot and dead zone of the day from
    `MetaAutonomyManager.DecideTodaysHotSpotsAndDeadZones`; a custom `DesiredSimFunction` for some venues; capped by
    `GetCapForSimsBasedOnDeviceConfiguration` 4 / 9 / 13 / 20) times min(1, Sims in town /
    `MetaAutonomyManager.GetTotalSimsRequired(hour)`);
  - `Autonomy.ScoreMetaObject(randomOfTheDay, current, desired, intensity)`: 0 at or over the target, else
    (desired - current) / desired x `MetaAutonomyTuning.GetIntensity` (0 for an excluded trait; day, trait, rich,
    celebrity and pet multipliers; 2000 when the active Sim is there or coming); a gap under one Sim passes only against
    the lot's random number of the day;
  - 0 for a vampire by day, over `CelebrityMax`; 100 for a gig within two hours or a location opportunity; a rain / hail
    penalty for outdoor venue types.
- **The test.** `VisitCommunityLot.Definition.Test` = `SharedVisitTests` (not the Sim's home, a venue type, NPC teens
  and younger not to nightlife venues, not the last one home next to the player) and `SharedVisitVenueTests` (opening
  hours less `Bartending.kTimeBeforeVenueOpenWhenAllowedToVisit`, big show open, resort not closed, no child diving).
- **The trip and the arrival.** `VisitCommunityLot.Run`: carpool wait, followers (`GetFollowers`: pets and household
  members by chance, `GroupingSituation`), formal outfit for cocktail venues, route to the front door or
  `Lot.PlanToLotEx`, then `Lot.MakeSimDoSomethingAfterArrivingAtVenue` (a first action from the venue's
  `OneShotMotives`). `Lot.AddMotiveForVenue` gives the venue's `ContinuousMotive` while the Sim is there.
- **Homes.** `Lot.HowMuchItWantsSimToCome` for a residential lot uses the `VisitPlayer` / `VisitNeighbor` /
  `VisitOther` tuning, `TimeOfLastVisit` against `kMinTimeSinceLastVisitForActiveLot` / `...NPCLot`, and liking; the
  visit is `VisitLot` with EA's door-knock and greeting rules. Not touched here.
- **Situations.** Parties, invites, gigs and the grouping situation bring their own guests; a Sim in one is ruled out
  of meta autonomy by EA and by us.
- **The filler.** `FakeMetaAutonomy.FindAssignment` puts service-pool Sims on a random rabbit-hole or park lot between
  `kStartTime` and `kEndTime`, at most `kMaxNumAssignedSims`, each in a `FakeMetaAutonomySituation` (route, hang
  around 1.5-2.5 h or enter the rabbit hole, leave). With `kFakeMetaSeen` (docs/854, ON in v0.3.4) only lots in view
  are picked. Those are extra bodies, not residents; they count in `NumSimsGoingToOrAtThisLot` like anyone else.

So where a seen lot gets people today: (1) residents and townies whose search happens to pick it, in proportion to its
gap; (2) the filler, on rabbit-hole and park lots; (3) situations. Only (1) scales with the venue's target, and it is
the one a parked Sim drops out of.

## 3. The design

No swap of its own. The gate sits in the existing `AutonomyManager.Add` hook (`UnseenParkHook.AddHook`,
`UnseenThrottle.cs`), before `unseenparkidle`'s gate, and is armed only when `kSeenLotDirector` (or the measuring
switch `kSeenLotDirectorMeasure`) is True at load (`ApplySeenLotDirector`, from `ApplyTuned`). `Add` is the idle path's
request for a search: the asking Sim has an empty queue, on its own task, right before its own sleep.

1. **Scan** (`SldScan`, at the first request after `kScanTicks` = 40 ticks, about one sim-minute): for every public
   venue lot (`Autonomy.PublicMetaObjects`, a community lot with `MetaAutonomyManager.GetTuning` for its venue type,
   never a home, the world lot or the active household's lot) ask `UfLotSeen` (the camera's lot, or the lot circle in
   the view or within the household viewer rule). For a seen lot read EA's target
   (`Autonomy.GetDesiredNumSimsForMetaObject(lot, tuning, hour, true)`, the call `Lot.HowMuchItWantsSimToCome` makes)
   and EA's count (the `NumSimsGoingToOrAtThisLot` rule: Sims on the lot, off-lot Sims on its `ReferenceList`, their
   followers). A lot seen at two scans in a row and under the target **opens** for one visitor; the camera's lot is
   asked first; at most 8 lots are open at once. Nothing opens outside live mode, while travelling, or in map view
   (every lot counts as seen there).
2. **Take** (`SldGate`, per request while a lot is open): the asking Sim must be an NPC (`IsPlayerSim` false), unseen
   (`UfWhy` 0) and low-LOD; pass EA's meta gates (§2 "the search"); not be in a situation, on a role or service or in
   a conversation (`UpiExempt`); be a plain townie or resident standing on foot (`UpiPlain`: human, not pregnant, no
   ghost, ordinary household, out of tombs); be teen or older, a teen outside `Sim.TeenCurfewIsInEffect`, not due at
   work or school (`Occupation.ShouldBeAtWork`), not the only adult at home with a toddler or baby; have no failure
   motive under -50 and no negative moodlet (`UpiNeedsOk`). Then, for each open lot: EA's
   `lot.HowMuchItWantsSimToCome(sim, hour)` must be above zero **now** (target, celebrity cap, vampire by day, excluded
   trait, gig) and EA's `VisitCommunityLot.Definition.Test` must pass as an autonomous interaction (hours, teens and
   nightlife, last one home). The lot's own `VisitCommunityLot` ad is then created at autonomous priority and added to
   the Sim's queue; the search request is dropped. EA's `Run` does the rest (§2 "the trip").
3. **Parked first.** With `unseenparkidle` on, a parked Sim (a record in `sUpi`; it asks every 2 ticks) is taken at
   once; any other idle unseen NPC only `kPreferTicks` = 8 ticks after the lot opened. The parked pool is what the
   director draws from, so a park costs a seen venue nothing. A directed parked Sim's park ends as "busy" (6993).
4. **With `unseenskipwalk` and the trip shortcuts** (docs/893) an unseen start skips the long walk, and the Sim shows
   up at the lot's entry like any arrival. The director does not place anyone itself.

`seenlotdirectormeasure` runs the same scan, tests and counters but queues nothing (counter 9211 "would"): the off arm
of the soaks.

## 4. Caps

| Cap | Value | Whose |
|---|---|---|
| Sims on a lot | EA's target: a lot opens only under it, and EA's score is asked per Sim right before the push; EA's count includes Sims on their way, so a directed Sim counts at once | EA |
| Visitors per lot | one per `kSeenLotDirectorLotGapMinutes` (10 sim-min, floor 2) | ours |
| Visitors anywhere | one per `kSeenLotDirectorGapMinutes` (2 sim-min, floor 1) | ours |
| Lots open at once | 8, the camera's lot first | ours |
| Dwell | seen at two scans in a row (a camera pan opens nothing) | ours |
| Per Sim | one directed visit in 180 sim-min | ours |
| Failed visit | no arrival within 120 sim-min holds the lot for 60 sim-min | ours |
| Homes, the household's lot | never (EA's `VisitLot`, door knocks and greeting stay EA's) | rule |

None of our values is a population target; they only limit how often we act. Every count of who should be where comes
from EA's tuning.

## 5. Where the result differs from EA

- EA lets the visit ad compete with every other ad in the Sim's search; the chance grows with the lot's gap. Here a
  lot in view and under target gets the next suitable idle unseen NPC for certain, at the lot gap. Seen venues reach
  EA's target sooner and more reliably than in vanilla; never beyond it.
- The Sim is chosen by who asks first (parked Sims first), not by EA's per-Sim weighting (`GetIntensity`: day, trait,
  rich, celebrity). A zero intensity (excluded trait) still refuses the Sim.
- A directed Sim does not weigh its own wants against the trip. Low needs, a negative moodlet, work or school hours,
  curfew and a toddler at home refuse it; anything else EA would have preferred (a hobby at home) loses.
- Unseen venues get nothing from the director and, with parking on, fewer visitors than vanilla: accepted with
  docs/897. When such a lot comes into view it fills from the scan after next.

## 6. Pre-mortem

| What could go wrong | Guard |
|---|---|
| A household Sim is directed | `IsPlayerSim` first (true on any doubt), `UfWhy` household / not live / gone / error all refuse (`SeenLotDirectorCore.Never`); counter 9222 must stay 0 |
| A crowd on one lot | EA's count includes queued visits; EA's score per Sim; lot gap; one per 2 sim-min overall |
| A camera pan or the map view sends Sims everywhere | two-scan dwell; no scan in map view; 8 open lots |
| Sims walk in and stand around | EA's `Run` picks the arrival action (`MakeSimDoSomethingAfterArrivingAtVenue`); the venue motive keeps them busy as for any visitor |
| A venue that cannot be reached is asked forever | no arrival in 120 sim-min holds the lot 60 sim-min (9210, 9221) |
| The same Sim is bounced between lots | 180 sim-min per Sim |
| A Sim is pulled out of a party, a job, a date | `UpiExempt` (any situation, role, service, conversation) and EA's own meta gates |
| A toddler is left alone, a teen breaks curfew, a Sim skips work | `SldFits` |
| Cost on the hot path (`Add` runs 400 times a second) | no open lot: one tick compare; with an open lot a refused Sim is tested once per 40 ticks; the scan is one `UfLotSeen` per venue per sim-minute |
| A yield on a saved stack | nothing yields; the one write is `InteractionQueue.Add` on the asking Sim's own queue |
| An exception in a game read | caught, counted (9223), the request goes on as before; `ResetException` passes |
| Mods that replace the visit singleton | the ad is matched by type on the lot's own `MetaAds`; no ad, no visit |
| A save keeps our state | none is persisted: static tables cleared per world; the queued interaction is EA's own class |

## 7. Static review

- Default off: `kSeenLotDirector` and `kSeenLotDirectorMeasure` False in `Instantiator.cs` and the shipped XML;
  `ApplySeenLotDirector` returns before arming or adding the listener. With the tunings off at load the only change in
  the running game is one `if (sSldArmed && ...)` in `AddHook`.
- Runtime off (an A/B arm): both switches off clears every table and hands back.
- `HowMuchItWantsSimToCome`, `GetDesiredNumSimsForMetaObject`, `Definition.Test`, `CreateInstance` and
  `InteractionQueue.Add` do not yield [verified by reading: no `Simulator.Sleep`, no route]. `DesiredSimFunction` is a
  reflection call EA makes on the same path.
- The scan's own count repeats EA's private getter; the final word per Sim is EA's public method, so a drift between
  the two can only open a lot that EA then refuses (counted 9216).
- `MetaAutonomyManager.GetTotalSimsRequired` before the first `CalculateTotalDesiredNumSims` would throw: caught, the
  scan is skipped for that minute.
- Bug found by the selftest while building: `long.MinValue` as "never tested" overflowed the tick difference.
- Bug found in review: a Sim refused while waiting for the parked pool was stamped for 40 ticks, the scan period, so it
  met the same wait at every scan and was never taken. A wait is no longer stamped (`SeenLotDirectorCore.Stamps`; the
  selftest walks the asks of one scan period).
- A seen or household-scope Sim that asks while a lot is open is stamped too, so its scope test runs once per 40 ticks.
- Not covered offline: the game reads themselves (the selftest pins them by source text), and how the arrivals look.

## 8. Counters 9200-9229

9200 scans / 9201 seen venue lots (sum) / 9202 lots opened / 9203 camera-lot samples / 9204 Sims on the camera's lot
(sum; mean = 9204 / 9203) / 9205 EA's target there (sum) / 9206 directed visits / 9207 of them parked / 9208 directed
arrivals / 9209 on a lot still seen / 9210 no arrival / 9211 would (measure) / refused: 9212 exempt, 9213 not plain,
9214 needs, 9215 Sim gap, 9216 EA's score zero, 9217 EA's test, 9218 waiting for the parked pool, 9219 queue / lots:
9220 lot gap, 9221 held / 9222 household Sims directed (must stay 0) / 9223 errors / 9224 NPC arrivals on seen venue
lots (all arms; the venue part of 823) / 9225 camera lot under target (samples) / 9226 seen once (dwell). Agent names
`seenlotdirector_*` in `patches`; `Ts3Fixes.Fixes.SeenLotDirectorCheck` gives the camera lot's Sims, coming and
target live. The block was taken by hand above every branch (docs/registry.md): the maintainer block is full.

## 9. Proof status and jobs

Built from code, not yet run in game. Offline: `node tools/selftest/seenlotdirector/run.ts` (110 checks; 46 wiring, 5
tuning-XML and 76 core hand mutants, all killed). No forced repro (`fix-repro-check` EXEMPT: needs the camera, the hour
and an under-target venue together).

Held soaks, one package for all arms (`--on kUnseenParkIdle,kSeenLotDirector`, arms by `earlyfix`), Isla Paradiso and
Sunset Valley, 42 job minutes each, in `spool-hold/`:

| Arm | Switches | Jobs |
|---|---|---|
| off | `seenlotdirectormeasure` only | `seenlot1211-off-ip`, `seenlot1211-off-sv` |
| park | + `unseenparkidle` | `seenlot1211-park-ip`, `seenlot1211-park-sv` |
| dir | `unseenparkidle` + `seenlotdirector` | `seenlot1211-dir-ip`, `seenlot1211-dir-sv` |

Read: arrivals on seen lots (823, 9224) and the camera lot's mean population (9204 / 9203 against 9205 / 9203), sampled
through the run by `SeenLotDirectorCheck`; directed visits and refusals (9206-9221); hitches (`hitch_watch`,
`tick_stats`); unseen searches (778-784); script errors. Expected: park at or below off on 823 / 9224 and on the camera
lot's mean; dir back at or above off, with 9208 / 9206 high and 9222 = 0, 9223 = 0. Stop rule: if dir does not bring
9224 and the camera-lot mean back to the off arm's level, or hitches rise, the switch stays off and the cause is read
from the refusal counters before any change.
