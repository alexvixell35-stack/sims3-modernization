# 2741. streetparkseed, streetparkfull: street spots held by cars that left, and cars stacked on spot 0

2026-12-22. Code-read fixes, built, offline checks pass, NOT RUN in game. Switches `streetparkseed` and `streetparkfull`,
both default ON. Counters 29910-29917. Forced repros `streetparkseed-force` and `streetparkfull-force`, queue
`tools/harness/queues/force-streetparkseed-1222.json`.

## 1. The bugs [verified, decompiled `StreetParking`]

1. **Seed.** The constructor builds ten spots and gives each one, as holder, the first `Car` within 8 m
   (`Queries.GetObjects<Car>(pos, 8f)`). It adds no disposed listener for that car, and `FreeParkingSpotForCar` only runs
   for cars that asked for a spot. The holder is never cleared: not when the car drives away, not when it is destroyed.
   Any `Car` counts (a household car in a driveway near the road, a parked NPC car, a passing taxi). `Lot` builds the
   object again at every load (`mStreetParking == null`), so the seed repeats.
2. **Pair.** For a car that fills two spots (limo, school bus, fire engine) the search tests only the first spot of a
   pair, then writes the car into both. The second spot's holder is overwritten and two cars stand in each other.
3. **Full.** With no spot free the method sets `mat` to spot 0, writes no holder, adds no listener and returns true.
   Every carpool, school bus, service car, ice cream truck and food truck sent to a full lot is told to stand on spot 0.

Together: a lot loses spots for the session through (1); once all are held, (3) piles cars up in front of the house.

## 2. streetparkseed

Before EA's search, each held spot is tested. A holder is stale, and its spot cleared, when:

- its object no longer exists (also for a car that was granted the spot: its listener goes with it); or
- it was seeded (no entry in `mObjectIdToEventListenerDictionary`: it never asked) and it is destroyed, out of the
  world, farther than EA's own 8 m seed radius from the spot, or is the very car that is asking now.

A car that was granted a spot and still exists is never touched: it may still be driving there. No spot is taken from a
car that is really standing on it.

## 3. streetparkfull

- **Pair:** pair starts whose second spot is held are hidden from EA's search for that one call, so EA picks a pair
  that is really free.
- **Full:** when the parking has no free run for the car, the nearest other lot with valid street parking is asked:
  `LotManager.GetNearestLot(pos, ignore, requireStreetParking: true)`, the fallback EA itself uses in
  `CarNpcManager.InitCarForLotRoute` when a lot has no parking. EA's own grant runs there (up to three lots, the first
  spot at most 80 m away; the 80 m is ours, not EA tuning). Only when none has room does EA's spot 0 stay.
- **Free side:** the lent spot goes back when the caller frees on the lot it asked (new hook on
  `FreeParkingSpotForCar`), when the car asks again anywhere, and through EA's disposed listener on the lending lot.
  The car-to-parking table is cleared at world load.

The spot pick is EA's in every case. No tuning value is read or changed. No Sim is moved; nothing teleports.
Result that differs from EA on purpose: a car sent to a full lot parks at the next lot's street spots (a reserved
place) instead of on top of the cars at spot 0.

Hooks: both ride `ParkingSpotHook` (UnseenThrottle.cs), outside `streetparkinglisten`'s listener handling;
`StreetParking.FreeParkingSpotForCar` is new (`SksFreeHook`).

Defaults: both ON. The seed part is an EA bug; the full part is a car logic improvement, on by the user's 2026-12-22
decision for cars and taxis (their top priority).

## 4. Counters

| Slot | Meaning |
|---|---|
| 29910 | stale holders cleared (seed fixed) |
| 29911 | stale holders seen, `streetparkseed` off (would; a spot counts again at every ask) |
| 29912 | errors |
| 29913 | full asks granted on the nearest other lot (full fixed) |
| 29914 | full asks or bad pairs with `streetparkfull` off (would) |
| 29915 | full asks left to EA's spot 0: no lot in range has room |
| 29916 | pair starts hidden (second spot held) |
| 29917 | lent spots freed |

29918-29919 spare. The slots were written by hand under the registry lock: the contributor counter range is full.

## 5. Proof

Agent step `streetpark_force`. Both ops use a `StreetParking` of their own, built by EA's real constructor at a lot's
street entrance. The lot's own parking object is not changed by the step.

- `streetparkseed-force` (`op: seed`): a catalogue test car stands on the lot's first street spot while the constructor
  runs, is taken out of the world, then a second test car asks once.
  Off: the first car still holds its spots, would 29911 up, BROKEN. On: none held, fixed 29910 up, FIXED.
- `streetparkfull-force` (`op: full`): EA grants all ten spots to one test car, a second car asks, then is freed on that
  parking. Off: spot 0, the car holds nothing anywhere, would 29914 up, BROKEN. On: it holds a spot on a lot's real
  parking, fixed 29913 up, and the free gives it back (29917 up), FIXED.
- Errors 29912 must stay 0.

Not forced: the pair part (the repro uses one-spot test cars only). Its rule is covered by the rows of
`Ts3Fixes.Fixes.StreetParkSeedCheck("run")`; counter 29916 shows it in play.

## 6. Works with

- `streetparkinglisten` (docs/651 §4): unchanged, it wraps EA's grant inside our step.
- `unseencars`, `unseentraffic`: unchanged; a turned-down ask is not a grant, so nothing is lent for it.
- Lead B4 (food trucks in every world) and B6 are not part of this.

## 7. Larger worlds

Ten spots per ask; the lot scan for the lending lot runs only for a full parking. No world-size constant.
