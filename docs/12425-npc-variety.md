# 12425: what a Sim chooses among

Status 2026-12-25: decompiled, built. `kinds` was shown broken and repaired in game (2026-12-25); `facepaintloop` is not run yet (its test failed on its own call). Code: `mods/ts3fixes/src/NpcVariety.cs`. Both switches are ON. No tuning value changes, nothing of ours is saved.

| Switch | EA | Now |
|---|---|---|
| `onebestperkind` | A Sim's free choice is drawn from the ten best scored actions (`BestScores.Add`, `PriorityQueue(10)`). Every copy of an object takes a place of its own, and an equal score never replaces one that is there. Ten chairs keep everything out that scores the same or less. | When all ten places are taken, a different thing gets the place of the lowest spare copy. A further copy only competes with other copies. |
| `facepaintloop` | A Sim who has his face painted by himself draws designs until one fits his age (`FacePaintingBooth.GetPainted.Run`). The list the loop watches is never shortened and there is no wait: with no fitting design the game stands still. | EA's test for the autonomous order says no when none of the booth's designs fits. |

## `onebestperkind`

- A copy: the same interaction definition (EA's own test in `AddInteractionOnlyIfBest`) and the same class of object. A spare copy: one with a better or equal copy in the list.
- The result with a full list: the best of every thing first, up to ten things, then the best copies in the places that are left.
- Unchanged: the scores, EA's random pick, a list with free places, and a list of ten different things. So several copies stay in the list where there is little else, and Sims who sit down at the same time don't all pick the same chair.
- It is not "one copy only". That would send every Sim of a group to the same nearest seat when EA looks for one kind of thing (`FindBestActionForCommodityOnLot`).
- Never treated as copies: two Sims (whom to talk to) and places in town (`IMetaObject`: lots, rabbit holes and so on). An offer to go to a place in town follows EA's rule, so the `autlive` replay of that part still matches.
- `FindActions` (`AllowZeroScore`) and the rows with EA's own `AlwaysChooseBest` are left to EA. Those rows still join at the end only if they beat the lowest place.
- It holds for every Sim, played ones with free will too.
- Cost: nothing is allocated. A list with free places costs one comparison of numbers. With a full list at most 10 + 90 comparisons of references and numbers per offer. Measured on the Legion Go S outside the game (.NET 10, not the game's Mono): about 0.02 µs more per offer, 1.4 µs more for a search with 64 offers. The forced test prints the time of 100,000 offers in the game.
- The rule was compared outside the game with a plain sort (best of every thing, then the best copies) in 200,000 random lists: no difference.
- How often it matters in a real town isn't measured. `120041` (switch off) or `120042` (on) against `120044`, the offers to a full list, will show it.

## `facepaintloop`

- Latent: with EA's designs it probably never happens. A mod or a missing pack part could cause it.
- The player's own order is untouched: he picks from the designs that fit.

## Left out

- `seasonplaces` (favourite places after a season change): not borne out.
  - EA does work the list out before the festival lot changes, but the four festivals like the same trait (`LovesTheOutdoors`) with factor 1. A wrong entry changes no score.
  - The holiday moodlet can't matter at that moment. It is given on the holiday near the end of the season and removed when the season changes.
  - `NumSimsWithEncouragedTraits`, the other reader of the list, has no caller in the decompiled gameplay code.
  - Repeating the step would do harm: on the day the lot is a building site (`ConstructionFestival`), Sims with `Angler`, `GreenThumb` or `LovesTheOutdoors` would be drawn there with factor 5.
- `npcpaintings` (a neighbour keeps a picture): EA has no part for it. Nothing in the game code looks for a free place on a wall, pictures are only hung by the player's hand. Leaving the picture on the easel would block the easel, and putting it into the family inventory shows nothing and piles up in the save.

## Test

- Queue `npcvariety-1225`: `npcvariety-kinds`, `npcvariety-paint`. Each is one command per arm (`npcvariety_force`), SIMULATED, with controls that must be the same on and off.
- EA's endless loop itself is not started.
- No save test: no field of EA's and none of ours is written that goes into a save. The choice list is emptied after each decision.

Counters: 120041-120043 `onebestperkind` (would, fixed, errors), 120044 offers to a full list, 120045-120047 `facepaintloop`.
