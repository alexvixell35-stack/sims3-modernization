# 12372: life in an owned second home

Five switches, all ON by default, in `mods/ts3fixes/src/SecondLife.cs`. Built 2026-12-23 from code. **Not run in game yet.**

A second home is a villa or an empty house the played family has bought. It is nobody's `LotHome` and its `Household` is null. EA's newer tests know it (`Lot.CanSimTreatAsHome`, `Sim.HouseholdOwnsResidentialLot`, both ask the property list); the older code below asks only the two others.

| Switch | EA's fault [verified, decompiled] | What the fix does | Counters (would / fixed / errors) |
|---|---|---|---|
| `secondhomeclean` | `CleanableComponent.CleaningScoringFunction` is 0 away from `LotHome` except for Neat Sims, cleaners and a few more. All 48 shipped orders that use it apply it to the whole score, and `BestScores.Add` takes only scores above 0. | For who lives with the family, in its own second home: EA's number for a Sim at home (1, or the tuned factor while Admonished). | 118691-118693 |
| `secondhomecurfew` | `Sim.IsSupervised` knows only `LotHome`. | A teen in the family's own second home counts as supervised: no Out After Curfew, no police. | 118694-118696 |
| `secondhomepizza` | `FindSimForPizza` looks only in the lot's household and at Sims who are at home. EA's order Receive Pizza in the same file allows the second home. | When EA finds nobody: EA's own choice among the family's Sims who are there. | 118697-118699 |
| `secondhomepets` | The Tests for filling a bowl, filling a trough and cleaning a box stall ask `LotHome` when free will asks. | Bowl and stall as at home. The trough gets EA's "only when low" limit, which was missing there. | 118700-118702 |
| `secondhomebutler` | `Butler.CanRequestServiceFromPhone` refuses only base camps and vacation worlds. `ServiceTerminated` and the weekly wage then ask the lot's household, which is null: he never cooks, and the wage fails. | He is not offered for an owned second home. One already hired or on order stays on the list, so that he can be sent away. | 118703-118705 |

## Whose home
The lot is residential, nobody lives there, it is not the family's `LotHome`, and it is on the played family's property list. A sold lot is off that list. For a Sim it also needs the same `LotHome` as the family, which is EA's test at home; roommates pass it, guests don't. The answer is kept for one lot, one household and one tick of the game clock and is cleared at world load. Nothing goes into a save.

## Downsides
- Free will has more to choose from in the second home, so Sims there spend time on cleaning.
- A teen can stay up there at night without an adult and without police.
- The trough is no longer topped up by free will while it is not low.
- A butler can no longer be hired for the second home. A butler who works there already still does not cook and is not paid.

## Not built
- EA's nightly cleaning of lots (`LotManager.CleanUpLotsAndInventories`): it leaves out owned second homes with `CanSimTreatAsHome`, on purpose, as it leaves out the home.
- A child alone in the second home: EA's child curfew is unchanged.
- A butler who works in the second home: at least four places in his code need the household, two of them near #1289 and #1898 and one in code that simler90's core replaces.

## With other code
- The cleaning score is hooked before EA's start-up binds all scoring functions, the other six at the usual time. (First test in the game: hooked later it was refused, and `secondhomeclean` did nothing.)
- `AutShadow.cs` (test only, off) lists the cleaning score. With our hook in, its guard gives such an order back to the game's own code. Its pilot covers no cleaning order.
- simler90's core changes none of the hooked methods (docs/data/mod-method-diff.csv). Every hook calls the body it finds first and acts only on its answer.

## Test
Queue `secondlife-1223`: `secondhomeclean-force`, `secondhomecurfew-force`, `secondhomepizza-force`, `secondhomepets-force`, `secondhomebutler-force`, each off then on. An empty house goes on the family's property list for the length of a step. Test Sims and things are set there by EA's "current lot" field; nobody walks. The step asks EA's own tests and prints one line. Controls: home, neighbour or community lot, a guest or an absent family where it applies, and the same lot after the sale.

Not shown by it: that a Sim then walks and cleans, that no police car comes, the whole delivery, that a real purchase gives the same state, how often free will chooses these orders there.
