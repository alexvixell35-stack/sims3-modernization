# 2186. Autonomous Eat Leftovers takes the plate that spoils soonest (leftoversoonest, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `leftoversoonest` (tuning `kLeftoverSoonest`), default ON: this is an
improvement to an EA choice, not an EA bug, and ON because it is a clear improvement. Source `mods/ts3fixes/src/LeftoverSoonest.cs`, check
`Fixes.LeftoverSoonestCheck run|result` (`LeftoverSoonestChecks.cs`).

## How EA does it

- [verified, decompiled `Fridge_EatLeftovers`] The fridge's autonomous "Eat Leftovers" is the `Singleton` definition,
  whose `ChosenContainer` is null. `Init` then lists the shared fridge's serving containers that pass `Definition.HasFood`
  for the actor (food left, not spoiled, the vegetarian rule) and takes a random one (`RandomUtil.GetRandomObjectFromList`).
- [verified] A player never reaches that pick: the pie menu (`AddInteractions`) builds one definition per dish with its
  container, and the high chair passes its own container.
- [verified, decompiled `PreparedFood`] Each plate has its own spoilage alarm (`mSpoilageAlarm`); a fridge only stretches
  the time by its multiplier. So with a fresh plate and an old one in the fridge, a Sim eats the fresh one half the time and
  the old one spoils.

## The better rule

Of EA's own candidate list, take the plate whose spoilage alarm fires first.

- Plates without a running alarm (a recipe that cannot spoil, a fridge that stops spoilage) count as last.
- When EA's random pick is already among the soonest it is kept, so equal plates stay a random choice.
- Nothing else changes: the same candidates (not spoiled, vegetarian rule, in-use check), the same interaction, the same
  route and animation. Fewer plates spoil, so there is less spoiled food to throw away.
- Only the autonomous pick changes. A dish the player orders is never touched (the hook returns when the definition
  carries a container or the instance is not autonomous).
- Scope: all Sims, household included. It is a choice among EA's own valid candidates, not a teleport, a fake or a save
  change (CLAUDE.md, docs/1024).

## Code

A swap of `Fridge_EatLeftovers.Init` (method-body swap with an original stub, as the other ts3fixes hooks), installed only
when the switch is on at load. After EA's `Init`, for an autonomous instance of the null-container definition, the hook
rebuilds EA's list with EA's `HasFood` delegate, reads each plate's alarm time (`GameObject.GetTimeLeft`, then the global
alarm manager: EA adds the alarm to whichever manager fits where the object was at that moment) and sets
`ChosenContainer` when another plate spoils sooner than EA's pick. `Fridge_EatLeftovers` is internal and the alarm handle
private, so they are read by reflection, bound once.

- No EA tuning value changes.
- Cost: one list walk per autonomous Eat Leftovers instance; fridges hold a handful of plates.
- Unbounded worlds: per-interaction work on one household's fridge; nothing tied to world size.
- Overlap: none found in this repo (FoodFix / FoodData cover ingredients and leftovers data, not this pick). simler90's
  core mod was not checked for this method.

## Counters

| Slot | Meaning |
|------|---------|
| 47010 | would: the runtime switch is off and another plate spoils sooner than EA's random pick (EA's pick kept) |
| 47011 | soonest plate taken, NPC |
| 47012 | soonest plate taken, household or selected Sim |
| 47013 | errors (EA's pick kept) |
| 47014 | EA's pick was already the soonest (nothing to do) |

47015-47017 are spare. The contributor counter range is full, so the block 47010-47017 was written by hand under the
registry lock, above every reservation and every origin branch.

With it off at load the hook is not installed and no counter moves. With the default (on at load), normal play shows 47011 /
47012 each time autonomy would have left the older plate, and 47014 when the random pick was already right.

## Proof status

Forced repro `leftoversoonest-force`, queue `tools/harness/queues/force-leftoversoonest-1222.json` (the default package: the
switch is on at load). The agent step `leftoversoonest_force` puts four finished group meals in the active household's
fridge (alarms at 1 h and 30-32 h) and calls EA's `Singleton.CreateInstance` as autonomy does, 16 times per arm. Off (runtime
switch) must show later plates picked and `would` 47010 counting up; on must show the 1 h plate every time and `fixed hh`
47012 counting up; errors 47013 at 0. `LeftoverSoonestCheck result` logs that line. Built, not yet run in game.
