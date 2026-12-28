# 12581. Three cheap questions asked first (2026-12-28)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/CheapFirst.cs`, check in `CheapFirstChecks.cs`. No tuning file changes, nothing new in a save.
Code claims are [verified, decompiled] unless marked. simler90's core (UPDATE242) has the same bodies. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `doorpublicfirst` | on | 120681 would / 120682 inner sides skipped / 120683 errors / 120684 spots remembered / 120685 plans run |
| `traitpairkeep` | on | 120686 would / 120687 fixed / 120688 errors / 120689 copies kept |
| `islandonce` | on | 120690 would / 120691 fixed / 120692 errors / 120693 town counts |

120694-120700 are spare.

## How they were found

The freezes of four Bridgeport runs of 22 minutes (natural play, stall watch with script stacks) were sorted by the script that ran in them. In each run 116-183 route plans of the played family were logged, about 9 s together, inside 25-37 freezes. Part of them come as up to 13 plans in a row to the same few spots. Not every logged plan has its caller in the log, so the share of `doorpublicfirst` is measured by the test, not claimed here.

## doorpublicfirst

`SimDescription.Instantiate(Lot, ResourceKey)` puts a resident of an apartment building at its own door. For each side of the door it asks `PlumbBob.SelectedActor.IsPointInLotSafelyRoutable`: one full route plan by the selected Sim to the corners and edges of the lot. Only when that succeeds it asks `LotLocationIsPublicResidential`, which is a table lookup and never true for the inner side. The spot memory `spotedgememo` (docs/636) does not help here, because `residentspawnslot` (docs/582) needs the plan's own list of locked doors and goes around it.

While that method places a resident, a door side that is not public is answered with no before a plan. The game would have dropped it one line later. A public side that could be reached is remembered for 6 Sim hours per lot, so the next resident of the same door does not plan again; outside live mode the memory is emptied. If a door is locked in those hours, a resident may appear in front of its own door although the selected Sim could not walk there. The elevator part of the method and `Service.CreateSim` are untouched: there the answer is used without the second question. `RoutableCacheHook.RoutableHook` changes, its released body is `RoutableHook_v037`.

## traitpairkeep

`TraitManager.DoTraitsConflict` fetches both traits with `GetTraitFromDictionary`, which makes a new `Trait` each time. Our own `discouragetrait` (docs/2480) asks it for every trait of a Sim while actions are scored. One copy per trait is kept. A copy shares its data object with the game's own trait, so a later change of the data is seen. Other threads run the game's body.

## islandonce

`LotManager.AllLotsWithoutCommonExceptions` asks every lot for uncharted island markers, which counts objects on each lot. The markers of the whole town are counted once per Sim hour in live mode; none means no for every lot. A town with a marker runs the game's body.

## Test

`cheapfirst-force`: for up to 12 households with an apartment door the game's own order and the hook must pick the same side of the door, twice; about a third of all trait pairs and all lots must get the same answers; the time of both is printed.
