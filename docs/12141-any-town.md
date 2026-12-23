# 12141. Any town: SimFest wishes, wishes for missing places, pet gnomes (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/AnyTown.cs`, checks in `AnyTownChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**SimFest wishes.** The weekly plan (`SimFestManager.ScheduleSimFests`) has no test of the town. EA's tests for ordinary gigs at the same kinds of place have none either.

**Wishes for a missing place.** For the library, park, pool, gallery, spa, theatre and others EA answers `kBecomeActiveButNonVisible`: the wish is there but not shown. The eleven wishes of `wishplaceexists` have no such test. "Get in a Bar Brawl" follows "Go to a Dive Bar" in the tree and needs none.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `simfestwishtown` | on | 112800 / 112801 / 112802 | the SimFest wishes are offered in every town that can hold a SimFest |
| `wishplaceexists` | on | 112803 / 112804 / 112805 | no new wish to visit or use a place this town does not have |
| `petgnomedowntown` | off | 112806 / 112807 / 112808 | the cat and dog gnomes can appear in Bridgeport too |

112809-112829 are spare.

## simfestwishtown

- Cause: the test whether the town has a place for a SimFest answers no in every town but Starlight Shores, although the SimFest plan of the week runs in every town with a show stage on such a lot.
- When: A Sim with a stage career in any other town that has a park, bistro or hangout with a stage and a proprietor.
- Fix: when EA says no, EA's own list for the weekly plan is asked for a stage on a lot of the kind on which this wish comes true (park, bistro, performance club). Starlight Shores keeps EA's answer.

## wishplaceexists

- Cause: EA hides the wishes for many places when the town has none, but eleven wishes have no such test: go to a dive bar, a dance club or a cocktail lounge, eat at a bistro, see a concert, game, movie or symphony, go to a book store, and buy or sell on consignment.
- When: Any town without that building or lot, for example a small base game town with Late Night or Ambitions wishes.
- Fix: a new wish of these eleven gets the answer EA gives for its other place wishes when the town has no place where it can come true. The place is the one the completion test asks for: a concert also counts at the stadium, a movie also on a movie set, and consignment sales also in the potion shop and the bot shop. A wish that is shown or promised already stays as it is, because EA tests those again and would cancel them.

## petgnomedowntown

- Cause: the two alarms that bring the cat and dog gnomes are started only in towns of the type Base, and Bridgeport is of the type Downtown, although a family can live there with pets.
- When: A family with a cat or a dog that lives in Bridgeport.
- Fix: after each load in a town of the type Downtown the same two alarms are started, with EA's times and EA's methods, and they are never saved. The switch is off by default because nothing proves that EA did not want this. For a mistake speak: the vampire and Elvis gnomes have no test of the town, EA's test for a town one can live in accepts Bridgeport, and the alarm looks only at the home lot of the active family.

## Overlap

- simler90's core mod changes none of the hooked methods.
- Protests at a city hall in a combined building, and jobs whose building is part of one, were on the same list of leads. Both are covered in main already by `comboprotestlot` and `combojob` (docs/551, default on, proven in game). Nothing here.

## Looked at and left alone

- `Occupation.TryCreateJobCreationSpec` looks for the building's lot in a way that a combined building does not meet. Only a cheat and the house calls of doctors use it, and house calls go to homes, so it has no effect in play.
- A diner does not count for "Eat at the Bistro": the completion test asks for a bistro.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

The repros set the answer to "is the place in town" themselves (`Fixes.AtwTestPlace`, back to -1 at undo). They prove the
answer given to the wish, not the search of the town. The gnome repro checks that the two alarms are set, not that a gnome comes. It also checks
that the start after a load leaves an alarm alone that has the handle kept from the save before.
