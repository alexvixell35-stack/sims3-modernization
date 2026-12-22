# 11304. What is yours stays yours (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/KeptThings.cs`, checks in `KeptThingsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**`trainboost` (docs/569, ON), extended.** A trainer who is reset leaves the trainee with a doubled gain for good, and it is saved. The same lines stand in four Store actions with a `Run` of their own: "Train" at the ballet barre and at the basketball hoop (Athletic and body shape), and the abacus and the mirror of the playpen (Logic of a Genius, Charisma of a Friendly toddler, + 1.5). They get the same repair and the same counters (2566 undone, 2567 errors). The new hooks go in only when the switch is on at load. Not forced in the repro of `trainboost`: the Store objects are not in the test save.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `littermomkeep` | on | 100070 / 100071 / 100072 | the mother of a neighbour's litter who has moved in with the player is not deleted |
| `scavengerkeep` | on | 100073 / 100074 / 100075 | gems and metals that were picked up during a scavenger hunt stay with the Sim |
| `holidayselect` | on | 100076 / 100077 / 100078 | when the parents have left on holiday the game stays with the Sim being played |
| `stallionrefresh` | on | 100079 / 100080 / 100081 | the studs at the equestrian centre change every night like the horses for sale |
| `mayordispose` | on | 100082 / 100083 / 100084 | the mayor made for one award ceremony does not stay in the save |

100085-100089 are spare.

## littermomkeep

- Cause: when no neighbour has a female pet, EA makes a mother for one household and marks her to be deleted at the end of the adoption. Only for the pups does it ask whether they have moved in with the player.
- When: The neighbour moves in and brings the cat along, but not all of her kittens. Three days after the birth (shipped `kNeighborLitterRemoveDays` 3) she fades out in the player's house and is gone for good.
- Fix: a mother who belongs to the active household is marked with EA's own "keep her" (`ReserveMom`), at the moment she becomes playable and once more before the deletion. The mark is saved with the game, so she is also safe when the player goes on to another household before the three days are over. A mother who still lives with a neighbour goes as in EA's game. A save test (`littermomkeep-save`) is part of the repros.

## scavengerkeep

- Cause: every gem and metal placed for the hunt is destroyed at its end, wherever it is by then.
- When: Scavenger hunts of Generations. Hand in three metals of your own and the ones you had just picked up vanish, too. When the time runs out, everything collected is gone.
- Fix: finds that are in a pocket or in the family's store, or that have been collected and laid out again, are left out of the clean-up. What nobody found is removed as before. Handing in counts as before.

## holidayselect

- Cause: when the taxi leaves, the first Sim of the household who stays is selected, whoever is being played.
- When: You play the teenager, the parents drive off, and the game jumps to the toddler.
- Fix: if the Sim being played stays at home, he stays selected. If he is one of those who leave, the game goes to a teenager of the family; EA's choice is left only when there is none.

## stallionrefresh

- Cause: the nightly refresh takes one to three animals (shipped `kRefreshNumber` 1, 3) from each of the pools for cats, dogs, horses to adopt and horses for sale. The pool of the studs is left out.
- When: Breed a mare at the equestrian centre in the first week and again a year later: the same stallions are on offer.
- Fix: the same draw from EA's own numbers (`kRefreshNumber`) is made for the studs, and EA fills the pool again. The father of a foal that is not born yet is not taken: the birth looks for him in the pool, and without him the foal would not get his looks.

## mayordispose

- Cause: for each ceremony a new Sim is made, with clothes and a name. At the end only the figure is removed from the world, the Sim stays in the hidden household of the services.
- When: After each award ceremony of the medal of honour there is one more mayor in the save whom nobody will ever see again.
- Fix: at the end of the ceremony the Sim is disposed of, too, in the way EA does it with the babysitters of the day care. He stays when somebody got to know him better than an acquaintance, or when he has a partner or a child.

## Overlap

- simler90's core mod replaces `ClearLitterInNeighborhood`, `CreatePetByMom` and `CreatePetInNeighbor`, but not `CheckRemoveMom`, which is swapped here and which its version still has to call. None of the other methods is replaced there.
- `vacexport` (`VacPickupHook`) swaps `FreeVacationPickupSituation.Dispose` as well; the swaps stack. `petpoolghost` cleans the pool list before EA draws from it; `stallionrefresh` draws from the horses that are really there.
- `scavengernolot` swaps the start of the hunt, `scavengerkeep` its end.

## Looked at and left alone

- "The celebration starts now" is given `IsMale` where every other call gives `IsFemale`. The English text has no gender; the texts of other languages were not at hand. A fix would need a copy of the whole method.
- Other opportunities take back what was handed in by exact count: right.
- Pups of a litter are handled by EA. Clean-ups of services and roles were covered by earlier branches.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
