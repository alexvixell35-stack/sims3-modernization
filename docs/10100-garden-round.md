# 10100. The round through the garden (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/GardenRound.cs`, checks in `GardenRoundChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

How a round picks the next plant: after each plant EA puts the test of the order (tend, water, weed, harvest, fertilize) to every plant of the lot and takes the closest one that passes. That code is a generic class and is not touched. The hooks sit on the tests: while a Sim runs such an order and asks about other plants, the test passes for one plant only, the one that should be next. The menu, new clicks, autonomy and other Sims get EA's answer. Which plants are looked after does not change, only the order.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `forbiddenkeep` | on | 88000 / 88001 / 88002 | a garden round or a helper does not pick the ripe Forbidden Fruit; an order on that very tree still does |
| `tendanyplant` | on | 88003 / 88004 / 88005 | Tend Garden is offered on every plant as long as one on the lot needs care, and starts with the plant that needs it most |
| `tendorder` | on | 88006 / 88007 / 88008 | the next plant is the nearest free one in the same room, then on the same floor, then elsewhere; plants in use come last; the same for toys and bookshelves |

88009-88019 are spare.

## forbiddenkeep

- Cause: the menu refuses "Harvest" for the Forbidden Fruit, but Tend Garden, the Harvester and the dragon go by the common harvest test, which knows no such exception.
- When: Tend Garden started on a tomato, a Plumbot with the Gardener chip, a dragon or a Harvester nearby: the fruit is picked, the tree is dead, and the order that can give the PlantSim baby is gone. A round of "Harvest" stops at the tree instead of passing over it.
- Fix: the harvest test says no for a ripe Forbidden Fruit when a running garden round, a Plumbot looking for work or the Harvester asks, so the tree is watered and weeded and otherwise passed over. The Harvester and the dragon leave the fruit where it is. Tend Garden clicked on the tree itself picks it as in EA's game (guides use that to get the fruit without a baby), and "Harvest PlantSim" is not touched.

## tendanyplant

- Cause: the menu offers Tend Garden only on a plant that needs something itself, although the order looks after the whole garden.
- When: With 30 plants the player goes from plant to plant with the mouse to find one that is dry or has weeds.
- Fix: EA's test says yes when another plant of the lot passes it, for clicks of the player only. The Sim then does nothing on the clicked plant, as EA's code already allows, and starts with a wilting plant, else with the driest; from there the round goes on as usual. A clicked plant that needs care itself is always looked after first. A dormant plant keeps EA's own message. The cost is one look at the plants of the lot per click.

## tendorder

- Cause: the round takes the plant with the shortest straight line, through floors and walls, and does not see that somebody is at it.
- When: A plant on the roof right above beats one 4 metres away: upstairs, downstairs, for every pair. Two gardeners meet at one plant; the second walks there for nothing and leaves that plant out for the rest of the round.
- Fix: free plants before plants in use; among those the same room, then the same floor, then the rest; then the distance. A plant that was left because somebody was at it is taken up once more at the end of the round. The Plumbot's search for a plant, "put toys away" and the search for a bookshelf use the same rule.

## Overlap

- `dormantchain` (#1711) hooks `Plant.TendTest`, `Plant.FertilizePlant.CanActorFertilize` and the common part of the water test as well. The hooks stack, in either order: what it refuses is refused here too.
- `roommatetend` (#1711) picks the first plant of a roommate itself; the round after it follows the rules above, so roommates leave the Forbidden Fruit alone, too.
- `plantcarry` (#1712) and the tend skip in `TendSkip.cs` sit on other methods.
- docs/data/mod-method-diff.csv: simler90's core mod does not replace any of these methods.

## Looked at and left alone

- Clearing dead plants: one walk to the bin per plant, so the order hardly matters.
- Fires (`FireSource`, `FirefighterEmergencySituation`) use the same plain distance: the fire fixes own that code.
- Water, Weed and Harvest stay on plants that need them: their names speak of this one plant.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
