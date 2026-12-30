# 2285: Four slips in EA's shipped tuning (`tuningtypos`)

Status: proven in game with `tuningtypos-force` (2026-12-30, Bridgeport), on by default. ts3fixes `TuningTypos.cs`, tuning `kTuningTypos`.

## What the player sees

1. A Plumbot with the handy chip cannot repair a holo computer.
2. The same Plumbot cannot repair a tattoo chair.
3. An eaten or spoiled wedding cake stands around for good. Nobody cleans it up unasked, not even a neat Sim, a maid or a butler.
4. In a Plumbot shop an expensive Plumbot sells better than a cheap one.

## Cause [verified, shipped XML and decompiled code]

- **Repairs.** The rows of "Repair" for the holo computer and the tattoo chair ask a Plumbot for the handy chip and shut out Plumbots
  (`OccultTypes` 0x1000, Exclusive). The 30 other repair rows have 0x2000 there: visitors from the future, who repair nothing. The two rows
  carry the bit beside it.
- **Wedding cake.** The row `WeddingCake+CleanUpWeddingCake` is there and open to free will, and the action's own test even asks whether the
  Sim is a slob when it is free will. But the row's list of rewards is empty, so the search never offers it. The same action of the
  birthday cake has rewards for neat Sims, maids, butlers and cleaning Plumbots.
- **Plumbot shop.** `BotShopRegister.kSaleProbabilityValueXValues` is 50, 1250, 2500, 400. The other two shops have 4000 as the last price.
  With 400 at the end the curve runs backwards: it answers 1 at 400, 0.7 at 1250 and 1.03 at 4000.

## Fix

After each world load the four values are changed in memory, each only when it still is what EA shipped. A tuning mod wins. The wedding
cake gets what the birthday cake's row holds, with the code that already does this for the bathtub of the future (`EmptyRows.cs`,
docs/12180). Nothing is saved, no method is hooked. The switch turns all four back.

## Test

`tuningtypos-force` buys a wedding cake, empties it, makes a Plumbot with the handy chip and puts each question to EA's own code.

| | off | on |
|---|---|---|
| holo computer, may the Plumbot repair it | `Tuning_OccultTypeNotAllowed` | `Pass` |
| tattoo chair, may the Plumbot repair it | `Tuning_OccultTypeNotAllowed` | `Pass` |
| best free-will score of the 8 neat Sims in town for the eaten cake | 0 | 0.16 |
| Plumbot shop, price part of the sale chance at 400 / 1250 / 4000 | 1 / 0.7 / 1.03 | 0.56 / 0.7 / 1 |

## Where this comes from

All 4,128 action rows and 508 other tables of the shipped tuning were compared with their sister rows and with the code that reads them.
Looked at and left alone:

- Two sculptures (`SculptureFloorFutureTriangles5x5`, `SculptureFloorFutureArchesTilable3x4`) and the large ice rink have their smallest
  viewing distance above the largest. The route planner copes: Sims stand 5.5 m from the first with EA's values and 5.6 m with the
  distances the right way round.
- "Sabotage" at a computer is closed to free will on purpose.
- Rows of actions that EA renamed or removed.
