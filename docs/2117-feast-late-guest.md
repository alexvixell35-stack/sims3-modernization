# 2117. Feast party: a guest who arrives after the call to eat never gets hungry (`feastlateguest`)

2026-12-22. Built from the decompiled 1.67 code. Forced repro and queue job built, NOT RUN in game yet.

## Cause [verified, decompiled `FeastParty`, `HouseParty`, `Motive`]

- A feast party (Seasons) freezes each guest's hunger when the guest arrives: `FeastParty.OnGuestHasArrived` calls the
  base method and then `DisableHungerMotive`, which is `Motive.DisableMotive` (value set to the ideal value, decay off,
  motive disabled).
- Hunger is released in two places only, each once, for the Sims in `Guests` at that moment: `CallPartyToEat.Run` (the
  host's "call everyone to eat") and `CheckIfGuestsNeedToGoHome` once `kTimeBeforeForcingToEat` (120 minutes) has passed.
  Both run `EnableHungerMotive(guest, makeHungry: true)` (motive enabled, value -50) and set `mStartedEating`.
  `OnSimGoingHome` and `OnReset` release it too, without the hungry value.
- `Guests` holds Sims who are still on their way: the party's prepare state adds every available guest to `Guests` and
  only then sends them with `PushComeToParty`. `OnRouteToPartySucceeded` calls `OnGuestHasArrived` when the travel ends
  (also from the retry path of a failed route, 5 minutes later each time).
- `OnGuestHasArrived` never looks at `mStartedEating`. So a guest who is still travelling at the call is made hungry
  while away, and on arrival is filled up and frozen again. Nothing releases that guest until going home.

In game: every guest who reaches the feast after the host's call (or after the automatic call at 120 minutes) stands
around with a full, frozen hunger bar and never eats the feast.

## Fix

`feastlateguest` (tuning `kFeastLateGuest`, default ON: it restores what EA's own call does for every other guest).
After EA's `FeastParty.OnGuestHasArrived`, when `mStartedEating` is already true, the hook runs EA's own private
`EnableHungerMotive(sim, makeHungry: true)`. The late guest gets the same state the call gave the others. A guest who
arrives before the call is not touched, and no EA value changes.

- All guests, a household Sim at an NPC's feast included: it is a motive fix through EA's method, with no teleport,
  fake, skip or save change.
- The hook is installed only when the switch is on at load. With the runtime switch off the hook only counts.
- The swapped method can sit on a saved stack by the call graph (the base method reaches a state machine request), so
  it has a stub row in `docs/data/swap-stack-audit.csv` (the generic SavedStacks remap covers it).

Source: `mods/ts3fixes/src/FeastLateGuest.cs`, check `FeastLateGuestChecks.cs`.

## Counters (block `fixes-27400`)

| Slot | Meaning |
|---|---|
| 27404 | would: a late arrival seen with the runtime switch off, EA's freeze kept |
| 27405 | hunger released, NPC guest |
| 27406 | hunger released, household or selected Sim |
| 27407 | errors |

`Ts3Fixes.Fixes.FeastLateGuestCheck("result")` writes one line with all four to `ts3native.log`.

## Forced repro

Repro `feastlateguest-force` (`tools/harness/repros.json`), queue `tools/harness/queues/force-feastlateguest-1222.json`,
agent step `feastlateguest_force` (`ForceFeastLateGuestHandlers.cs`).

- setup: an NPC at home or on a community lot with a running hunger motive, in no feast party.
- trigger: a `FeastParty` object that is in no list (made without a constructor, so it is not registered and never
  saved), with the Sim's lot and "already eating" set; then EA's own `OnGuestHasArrived(sim)`, the call
  `OnRouteToPartySucceeded` makes for a late guest.
- off arm (runtime switch off): hunger frozen, would 27404 up, verdict BROKEN.
- on arm: hunger running at EA's hungry value, fixed 27405 up, verdict FIXED. Errors 0 in both.
- undo: hunger running again at its old value; the greeting on the lot removed if the trigger added it.

Case trace: after `OnGuestHasArrived` nothing in `FeastParty` or `HouseParty` enables hunger again except going home or
a reset, so there is no later EA step that would hide the off-arm state.

## Overlaps

- `hostleftscore` (docs/2542, branch `fix/hostleftscore`) swaps `HouseParty.AllHostsHaveLeft.Init` and
  `NpcParty.AllHostsHaveLeft.Init`; its guests leave through `RemoveGuest` / `OnSimGoingHome`, which already release
  hunger. Different methods, no conflict.
- `partymotive` and the other `PartyFixes.cs` hooks swap `HouseParty.RemoveGuest` and the outcome methods, not
  `OnGuestHasArrived`.
- simler90's core mod has an IL patch on the feast party cleanup that re-enables guest hunger (third-party, not read
  for code). It covers the cleanup, not an arrival after the call.

## Unbounded worlds

No world scan and no cached state: one check per guest arrival at a feast party.
