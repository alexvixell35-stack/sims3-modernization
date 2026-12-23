# Five shipped tuning values that are slips (2026-12-23)

`TuneSlips.cs`, five switches, all ON by default, counters 118051-118080. Decompiled code and shipped tuning read; not run in game yet.

**The number EA meant is inferred every time.** No text by EA names it. The evidence stands in the table. No tuning file is changed: the value is read rightly in memory, behind a switch.

**`gradgnomestudy` and `feelingbluemusic` make learning slower than it is today.** The other three only help the player.

| Switch | Shipped value | What happens | Used instead | Evidence |
|---|---|---|---|---|
| `conjureapplecrit` | `ConjureApple.kChanceToCriticalFailConjuring` 0.33, 0.1, 0.9, 0.8 ... 0.1 (levels 0-10) | a failed apple is a critical failure in 10 % at Spellcasting level 1 and 90 % at level 2; it is poisoned unless the witch is Evil | a tenth for levels 2-10: 0.09 ... 0.01 | 0.33, 0.1, 0.09, 0.08 ... falls evenly; EA's code default has the same slip |
| `botshopprice` | `BotShopRegister.kSaleProbabilityValueXValues` 50, 1250, 2500, 400 | EA's `Curve` sorts its points, so goods worth about 400 get the best price part of all, dearer ones up to 1,250 a worse one, and above 2,500 the chance rises too fast | 50, 1250, 2500, 4000 | both sibling registers ship that list with the same Y values |
| `surftopskill` | `SurfArea.kChanceToFail` ... 0.15, 0.1, 0.5 (percent per loop) | the best surfer falls five times as often as at level 9 | the value of level 9 (0.1) | the list falls at every other step |
| `gradgnomestudy` | `GraduationGnome.kInventoryStudyMultiplier` / `kNearbyStudyMultiplier` 3 | light study at a computer or phone counts 3.5 instead of 0.5, normal 4 instead of 1, hard 5 instead of 2 | `AcademicCourse`'s 0.25 (pocket) / 0.5 (near) | same names, comments and code default (0.2) in both classes |
| `feelingbluemusic` | `BuffFeelingBlue.kSkillGainModifierFeelingBlue` 1.25 | musical skills grow 2.25 times as fast: the multiplier is added to a sum that starts at 1 | 1.25 times | nearly every other caller adds "multiplier - 1", such as `BuffProCerebralBoost` with its 1.25 |

For surfing our reading of the meant value is 0.05. The fix does not use that number; it uses level 9's.

## A player's own tuning

Each fix acts only while the slip is there, on the loaded values:

- apple: level 2 above level 1, falling from there, a tenth of level 2 not above level 1. Otherwise the list stays.
- bot shop: only the last point is out of order and the others equal the sibling's list, which rises.
- surfing: levels 0-9 fall and level 10 is above level 9.
- gnome: the value is above 1 and the class value is smaller. A mod that sets, say, 2 on purpose is therefore lowered too; its owner must switch the fix off.
- Feeling Blue: the value is exactly the shipped 1.25.

## How it works

- The apple and surf fixes put a corrected copy of the list into EA's static when the order starts; EA's `Run` follows. With the switch off, EA's own list goes back at the next order. A Sim already surfing keeps the list that stands there.
- The bot shop curves are built once, when EA loads its data at start-up. A hook on the daily sale routine sets the value curve before each day's rolls, so switching while the game runs works from the next daily roll on. It lies on top of `consignskillcurve`, which sets the skill curve of the same class.
- Above 4,000 the curve goes on in a straight line, as in the sibling registers: the price part is 1.0 at 4,000 and 1.6 at 10,000 (weight 0.2). EA has no upper limit there and none is added. Shipped: 0.74 and 0.31. The chance of a sale rises by about 5 points at 4,000 and 26 at 10,000.
- The gnome's value replaces EA's in the one function computer and phone ask. It never adds.
- Feeling Blue: 1 comes off when the learning speed is read. The saved sum keeps EA's 1.25 and EA takes the same 1.25 off again, so a moodlet that runs during a load or a switch change can't leave anything behind. No save repair is needed. If the moodlet is there but its amount is not in the sum, EA's result stays (118066).

## Other fixes at the same places

- #1641 `applequality` hooks `GetQualityFromWeights`, this one `Run`: different methods and fields, any order.
- #1823 `bookgnome` calls the gnome function for textbooks and adds its answer once. With both, books get the small value, in either order.
- #1474 `skillgainmult` hooks the same `ComputeSkillGainMod` for other moodlets and leaves Feeling Blue out. Each takes off its own 1; the order does not matter.
- #2013 only lists `SurfArea.Surf` for the skill start; `surfline` hooks its `Cleanup`.

## Repros

Queue `tuneslips-1223`; each switch off, then on.

- `conjureapplecrit-force`: EA's `Run`, 100 failures at level 1 (control) and 100 at level 2. It stops after the rolls; no apple is made, so the poisoned apple itself is not shown.
- `botshopprice-force`: EA's daily routine with nothing on consignment, then EA's sale chance at 400, 1,250 and 2,000 (1,250 to 2,000: control). Read, not rolled. A first run (12-23) showed that dearer goods above 2,500 do not sell worse, as this page said before: EA's curve sorts the points.
- `surftopskill-force`: EA's `Run` without a surf area, then the list its loop reads. Numbers only; nobody surfs. Works without the Store object.
- `gradgnomestudy-force`: EA's function and the tones of a phone study order, without (control) and with a gnome in the pocket. The gnome standing near is not tested.
- `feelingbluemusic-force`: EA's moodlet on a Sim; Guitar and Painting (control) before, with and after.
