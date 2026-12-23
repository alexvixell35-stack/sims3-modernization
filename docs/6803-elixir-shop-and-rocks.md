# 6803. Elixir and bot shop stock, the money challenge's fee cut, Gatherer space rocks (2026-12-22)

Status: `gathererrocks` proven in game 2026-12-23 (off value 54 = cost times rock type, on 230 = ten times 23, errors 0) and still off. The results of the other switches are in the PR. Source `mods/ts3fixes/src/ElixirShop.cs`, checks in `ElixirShopChecks.cs`.
Each fix has its own switch. A swap is installed, with an original stub, only when its switch is on at load. No tuning value changes.
All code claims are [verified, decompiled, shipped XML] unless marked otherwise.

| Switch | Tuning | Default | Counters (would / fixed / errors) |
|---|---|---|---|
| `shopstockorphan` | `kShopStockOrphan` | on | 57060 / 57061 / 57062 |
| `potionfeecut` | `kPotionFeeCut` | on | 57063 / 57064 / 57065 |
| `gathererrocks` | `kGathererRocks` | **off** | 57066 / 57067 / 57068 |

57069-57079 are spare.

## shopstockorphan

The elixir shop (`PotionShopConsignmentRegister`) and the bot shop (`BotShopRegister`) keep their stock as real objects out of the
world. The list is a static without `PersistableStatic`, so a load forgets it, while the objects are saved. The shop then makes 15 to
20 new ones, and the old ones stay in the save for good: one full stock for every session in which the shop was opened. EA's own
load-time clean-up of out-of-world objects (`LotManager`) spares objects whose interactions are switched off, which is how the shops
keep their stock.

Fix: when a shop is used and its list holds no living object, leftover stock is destroyed before EA makes new stock. An object counts as
leftover only when all of this holds:

- it is of a class the two shops can stock;
- it is out of the world, in no inventory, has no parent and nobody uses it;
- its interactions are switched off;
- no register's stock and no seller's consigned list (elixir, bot, Ambitions and the Store's produce stand) holds it.

`ConsignmentRegister` keeps its list in the object, which is saved, so it has no such leak. The search runs once per session and shop.

The other half of the lead, objects dropped by the daily rotation and by expiry, is already fixed upstream by `consignmentstockleak`
(docs/587 EP3 §8.3, on).

## potionfeecut

The consignment challenge for money earned promises a lower fee: 0.85 of it. The elixir shop then multiplies by
`kBonusForPotionsEtcMultiplier` (1.2) in the same branch, so the result is 1.02 and the reward raises the fee. The three sibling
registers (`ConsignmentRegister`, `BotShopRegister`, `FVShoppingRegister`) apply only the 0.85.

Fix: the second factor counts as 1 while EA's daily sale runs. Nothing else reads it. That the factor was meant for something else is
[inferred] from its comment ("replaces tunable bonus from design") and from the siblings.

## gathererrocks (off)

`Rock.AnalyzeMe` stores the rock's value and then multiplies a local by `GathererTraitSpaceRocksAnalyzeBetter`. The local only picks
the notice, so a Gatherer is told "rare" about an ordinary rock. With the switch on, the value is multiplied as well.

The factor is EA's shipped 10, used unchanged. Still off by default: the notice names the value from before the factor, because EA
builds the text inside the same method. A Gatherer would read a tenth of what the rock is really worth. The notice has to name the new
value first.

Siblings ("computed, then unused"): the Gatherer's gem cut (#1142) and werewolf hunt (`gathererhunt`, docs/6100, on by
default in #1639). Insect, metal, harvest and seed quality apply theirs.

## Works with

- `consignmentstockleak` swaps `ItemDictionary` too, `consigngoneowner` swaps `OnDailyAlarm`. The swaps chain.
- The current simler90 core mod (242) leaves every hooked method as EA has it (bodies compared).
- Larger or streamed worlds: the search is by class over loaded objects, once per session and shop.

## Proof status

Forced repros `<switch>-force`, each with queue `force-<switch>-1222` and agent step `<switch>_force`
(`ForceElixirShopHandlers.cs`). `gathererrocks` needs a package built with `--on kGathererRocks`.

| Repro | What it does |
|---|---|
| `shopstockorphan-force` | EA's shop makes its stock, the list is emptied as a load does, the shop is used again. |
| `potionfeecut-force` | EA's daily sale with ten elixirs of a seller who has done the money challenge. |
| `gathererrocks-force` | An NPC with Gatherer analyzes a space rock. |

Off must read `verdict: BROKEN` with `would` up, on `verdict: FIXED` with `fixed` up, errors 0. `undo` takes the changes back. The first
repro does not make a real save and load, and the bot shop (same helper) is not forced.
The proof for `shopstockorphan` is its repro with a real save and reload; the short one only empties the list by hand and counts nothing.

`gathererrocks-force` ran on 2026-12-23: off BROKEN, on FIXED, errors 0.
