# 12255. Moodlets, part 6: two that a trip breaks, a lost picture, and the caravan (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/Moodlets6.cs`, checks in `Moodlets6Checks.cs`. Hooks are installed only when
their switch is on at load. All code claims are [verified, decompiled] unless marked otherwise; no player report is known for any of them. No
tuning value changes. One number is ours, not EA's: the repair after a trip runs 2 Sim minutes after each load, so that the travellers stand in the world by then.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `betrayaltrip` | on | 115340 / 115341 / 115342 | a betrayal that runs out on a first visit to a world ends as it does at home |
| `heartbrokentrip` | on | 115343 / 115344 / 115345 | the reaction to the ex works again after a trip |
| `royalthumb` | on | 115346 / 115347 / 115348 | "Slept Like A King / Queen" shows its own picture |
| `caravanpartner` | on | 115349 / 115350 / 115351 | after WooHoo in the gypsy caravan each Sim is asked whether his clothes may change |

115352-115369 are spare.

## betrayaltrip

- Cause: `BuffInstanceBetrayed.ImportContentSpecial` looks for the betrayed Sim with `SimDescription.Find`. On a first visit he is not in his household yet, so the short travel record (`MiniSimDescription`) is kept. `BreakUpWithBetrayer` acts only on a full description. On a later visit, and at home, the full one is found.
- When: a Sim cheats, the couple travels, and the betrayal runs out on the trip. The notice says that the relationship is over, the betrayer leaves the list, and nothing happens. The liking is read from the record as it was at departure, so making up on the trip does not count either.
- Fix: 2 Sim minutes after each load, every Betrayed moodlet that holds the short record of its own Sim gets that Sim's description. EA's code then does the rest at its own time: it compares the liking and breaks up, or not. The fix breaks up nobody. A betrayal with less than 2 minutes left on arrival still ends as in EA's game.
- When it was settled meanwhile (the step runs after every load) [all read in EA's code, none of it run]:
  - Made up: EA compares the liking at the end, now with today's value and not the one from departure. Risen by 25 or more (shipped tuning): saved, no break-up.
  - Broken up already: EA looks for the bond between the two at that moment. There is none, so nothing is ended.
  - One of them died: EA ends only a bond that still exists, as at home. A betrayer the game no longer knows is just taken off the list.
  - The betrayer lives in another world: EA's branch for travel records, which also takes 20 points of liking (shipped tuning) in the records, even after a break-up. That is so at home too.
  - Still running: only the description is exchanged. Time left, list and apologies stay.
  - Run out before the load: the betrayer is off the list, so nothing is made up for later.
  - Twice: after the first time the moodlet holds the full description, so the step finds nothing to do. EA takes each betrayer off the list when his time is up.
- Player's Sims: treated as EA treats them at home, no more and no less. EA orders the break-up for them too.
- Save: only EA's own field is written, with the value EA gives it at home. A save made on such a trip is repaired when it is loaded [inferred: that the record stays in the save].
- A betrayer who stayed at home is handled by EA's branch for travel records, as on every later visit.

## heartbrokentrip

- Cause: `StoreBuffsForTravel` takes the moodlets off, which ends the reaction (`Dispose`), and only then the household is written. "Had one" is always written as no.
- When: a Sim is left, travels, and the Heartbroken moodlet comes along (two days). The thought about the ex near the Sim who left does not come back.
- Fix: in the same step after a load, a Heartbroken moodlet from a break-up without a reaction gets EA's own one on the ex, if the ex is a Sim in this world. Nothing is made after a death, which has none here in EA's game either.
- `heartbrokentravel` (docs/2029, #1104, off in the released version) works on the same field. It corrects who gets the reaction when EA says there was one, which EA never does. The two do not meet: this one acts only when there is none.
- Not covered: the ex travels and the Heartbroken Sim stays at home. What becomes of his reaction then was not looked at.

## royalthumb

- Cause: `BuffInstance.SetThumbnail(string, Sim)` hands on `ThumbString` (the picture it has), not the name it was given. The tent `TentSultansTabernacle` calls it with the name of the royal picture.
- When: each night in the Sultan's tent (World Adventures): name and text of the royal sleep, with the plain Well Rested picture.
- Fix: after EA's step, the picture's key is set to `moodlet_sleptlikeaking` or `moodlet_sleptlikeaqueen` with the group of World Adventures. EA's method would take the group of the base game, where they are not. Both pictures are in the game's files, in World Adventures' own package with that group [verified, package index].
- Only the key is set, as EA does for the vampires' "Slept Like The Dead". Thought balloons go by the name and stay as they are. Vampires keep their picture, because EA sets it afterwards.
- Another bed: each night makes a new moodlet, so the picture does not stay.

## caravanpartner

- Cause: after WooHoo in the gypsy caravan EA asks the starter for an occult body without clothes, a transformation and Singed, then changes the clothes of both Sims (`WooHooCaravanB.Run`). The partner is not asked, and the Singed that comes from electricity is forgotten.
- When: a singed or transformed Sim follows a partner into the caravan and comes out in sleepwear, or in the singed outfit, while the moodlet goes on.
- Fix: while a Sim is in the caravan in one of these two orders, his change to sleepwear or the singed outfit is left out when EA's questions, or the electric Singed, say so. The other Sim is still changed. When the starter fails EA's own test, nobody is changed, as before.
- `singedtwin` (docs/12251, #1941) is of the same family (places that forget the electric Singed) but shares no method. Merge #1941 first; this branch then only needs its registration lines merged.

## Question for the player, not built

- `traveltwins`: some moodlets are deleted by a trip although their twin travels (Valedictorian, Parents' Blessing, Supremely Fulfilled and others). It is a flag in EA's table, so changing it is the player's choice.

## Other mods

simler90's core has no other body for the methods used here (docs/data/mod-method-diff.csv). Its `BuffBetrayed` has the same gap, so `betrayaltrip` helps there too.

#1870 (`betrayalsaved`, `betrayalover`, `betrayalclock`) works on `OnTimeOutUpdated` and reads the field that is repaired here. No shared method; merge in any order.

## Repros

Forced, one per switch: `<switch>-force`, queues `force-<switch>-1223`, agent steps `<switch>_force`. Off = `verdict: BROKEN`, on = `verdict: FIXED`, errors 0. `betrayaltrip-force` also lets a couple make up on the visit and stops with "control: ..." if that one is broken up. The two trip repros use EA's own steps and the travel record, not a real trip.

Two more, both needed before the merge; agent step `moodlets6_trip`, two test Sims of our own in the active household, one betrayed, the other heartbroken over her:

- `moodlets6-save`: a save made in the broken state is repaired by its load, and the repaired state is saved and loaded once more. Then the betrayal runs out and EA orders the break-up.
- `moodlets6-trip` (last and alone): a real first trip to France with both. There both moodlets are whole and the break-up is ordered; at home the reaction hangs on the ex again.
