# 7301. Alien brain power, abduction chance and night visits (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/AlienPowers.cs`, checks in `AlienPowersChecks.cs`. A swap is
installed, with an original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified,
decompiled] unless marked otherwise. The UFO is in docs/7300.

| Switch | Tuning | Default | Counters (would / fixed / errors) |
|---|---|---|---|
| `shockwavelot` | `kShockwaveLot` | on | 62020 / 62021 / 62022 |
| `meltdownrearm` | `kMeltdownRearm` | on | 62023 / 62024 / 62025 |
| `rockcreditactive` | `kRockCreditActive` | on | 62026 / 62027 / 62028 |
| `alienvisithour` | `kAlienVisitHour` | on (improvement) | 62029 / 62030 / 62031 |

62032-62039 are spare.

## shockwavelot

`AlienShockwave.ApplyShockwave` (Mental Meltdown) hits every Sim and every breakable object within `kShockwaveDistance` (15). EA's tuning
text for that value says "within this distance, on the same lot". The code compares no lots, so a TV next door can break and the
neighbours get Brain Fry. Fix: when something on another lot would be hit, our own pass over the same list, with EA's tuning, chance and
effects, leaves other lots out. Otherwise EA's code runs.

Siblings: Meteor and MeteorShower also hit across lots, on purpose (a natural event). `InventingSkill` breaks one object only.

## meltdownrearm

The meltdown moodlet sets a one-shot timer of 20-200 minutes. `MentallyRavenousAlarmCallback` queues the blast and forgets the result; it sets
the timer again only when the alien is at work. A refused or later cancelled blast leaves the alien at -100 brain power with the moodlet and
without a timer. Fix: the timer is set again with EA's `ResetMentallyRavenousAlarm`. A normal blast gives +50, the moodlet ends and
its `Dispose` removes the new timer.

## rockcreditactive

`RockGemMetalBase.RegisterCollected` counts every space rock in `SpaceRocksFound`, whoever finds it. The night roll uses the count for the
player household: +15% each, at most +60%, on a base of 1%. The two telescope writers of the same helper test `Household.IsActive`. Fix: a
find by anyone else is taken off again. The collecting skill and everything else stay.

## alienvisithour

`AlienUtils.Startup` draws an hour from 0 to `kAlienHouseholdLatestVisitHour` once and makes a daily timer with it, so all visits of a session
come at the same hour. Now the hour is drawn again after each night, always for the coming night. Same range.

## Leads that were wrong or are left alone

- **"Pets count as adults in the abduction rule": wrong.** `Household.SimDescriptions` holds humans only (`Members.Add`); pets have their own
  list.
- **"A visiting alien that is reset never leaves": wrong on a lot.** `Situation.AlarmManager` is the global manager, and a Sim reset asks the
  manager of the lot he stands on (docs/352). The leave timer survives, except on the street. The same holds for the autograph and
  vaccination sessions and the other visitors with such a timer.
- **"A stolen space rock is lost when it does not fit": cannot happen.** A Sim's inventory has no limit (`InventoryComponent` without a
  capacity).
- **Alien repair** (`RepairableComponent.AlienRepair`) and the **alien and UFO wishes** (16 callbacks) were read in full: clean. All their events are
  sent, and the wish checks look at the lot, all inventories and the family inventory.

## With unbreakablemore (docs/6903, #1673), corrected 2026-12-22

Both fixes swap `AlienShockwave.ApplyShockwave`. `shockwavelot` runs its own loop when something of another lot is in range, so the mark that `unbreakablemore` sets in its own hook could be missing, and Unbreakable
objects broke again. `AlpHit` now asks for Unbreakable itself while `unbreakablemore` is on. The order of the two hooks, and of the merges, no longer matters.

## Repros

`<switch>-force` (steps `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off `verdict: BROKEN`, on
`verdict: FIXED`, errors 0.
