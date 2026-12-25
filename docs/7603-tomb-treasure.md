# 7603. Tomb treasure: the locked chest, lost coins, pedestals, dried food, hoarders (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/TreasureFixes.cs`, checks in `TreasureFixesChecks.cs`. Each swap goes in,
with an original stub, only when its switch is on at load. No tuning value changes. All Sims (docs/1024).

| Switch | Tuning | Default | Counters (would / fixed / errors) |
|---|---|---|---|
| `keystonelock` | `kKeystoneLock` | on (EA bug fix) | 65070 / 65071 / 65072 |
| `coinpilecredit` | `kCoinPileCredit` | on (EA bug fix) | 65073 / 65074 / 65075 |
| `pedestalextras` | `kPedestalExtras` | on (EA bug fix) | 65076 / 65077 / 65078 |
| `driedfoodtrait` | `kDriedFoodTrait` | on (EA bug fix) | 65079 / 65080 / 65081 |
| `hoardernorelic` | `kHoarderNoRelic` | on (EA bug fix) | 65082 / 65083 / 65084 |

65085-65099 are spare. All code claims below are [verified, decompiled and shipped Treasures data].

## Causes and fixes

- **`keystonelock`**: "Insert keystone" on a chest queues two steps: insert, and behind it open. The open step carries a flag that skips the lock test. When the player
  cancels the insert, or the Sim cannot reach the panel, EA puts the keystone back into the inventory, and the open step still runs: the treasure
  is free. Fix: the open step looks at the lock again and ends when it is closed. The lock is never bypassed, and a keystone that was inserted works as before.
- **`coinpilecredit`**: ancient coins are credited in the pile's acquisition message. EA plays that for the first treasure of a find only and destroys every
  pile. A sarcophagus, dive well or wall hole that holds an adventure item and coins puts the item first, so the coins are lost. So are coins of a hole whose
  inspection was reset after the pick. Fix: a pile that has not credited anybody yet does so before EA destroys it. EA notes the amount in the pile, so no
  pile pays twice.
- **`pedestalextras`**: a pedestal shows the first object of its treasure and forgets the others: 4 dried foods, 2 bottles of nectar, all bars of a metal.
  They stay outside the world for good and the save grows at each arrival. Fix: the others wait with the shown one and go to the same inventory a moment after
  it is picked up. They are kept in EA's own `TreasureComponent`, on the shown object, the way EA keeps an adventure item in a chest. So they are saved with it,
  also for a game without this mod. When the pedestal or the shown object is deleted, they go too. Objects that were lost in older saves cannot be
  told from other objects outside the world. They stay.
- **`driedfoodtrait`**: gems, metals, seeds, keystones, relics and coins get better odds only with Learned Relic Hunter. Dried food gets them for everybody: 40%
  instead of 25% for the best grade. Fix: the same trait test.
- **`hoardernorelic`**: for a Historical Hoarder the three relic picks raise the relic's value before they ask whether there is one. A home town has no relic
  culture, so a custom tomb or dig site there ends in a script error. Fix: EA's empty answer, which every other Sim gets.

## Read and not built

| Item | Reason |
|---|---|
| A pedestal with a statue on it when an adventure item arrives | The item stays hidden until the next trip and the old one is orphaned. EA's rule that a statue covers a pedestal is by design; showing the item when the statue leaves needs a new trigger. Listed for later. |
| A coin pile saved in the second between pickup and removal | `RemoveItemFromInventory` hangs on a never-saved alarm. One second of game time. The coins are credited already. |
| `TrashPile`, the other class that controls its own acquisition | Places itself. Clean. |
| Chests, dive wells, wall holes, sarcophagi, dig sites | Hand over the whole list. Clean. |
| Reward coins of adventures (`GetTreasureForAdventures`) | No EA reward uses a coin row. `coinpilecredit` covers it anyway. |

## What "fixed" counts

`fixed` goes up only after the hook has read the changed state back. When it is not there, `errors` goes up instead. Read back: the pile is credited, the extras
wait in the shown object, there is dried food in the answer. `keystonelock` and `hoardernorelic` change an answer only. Extras that find no
room when they are handed over count an error too.

Repaired with this (2026-12-22): an extra that a non-Sim inventory refused stayed outside the world for good. It is destroyed now, as EA
does with a chest's treasure.

## Works with

- `sandscoins` (docs/587) adds the bonus coins of a chest, `tspawninvdup` (docs/607) works on pedestals after a travel. No method is shared.
- `chestuselist` swaps the Cleanup of the chest interactions, not their Run.

## Proof status

Forced repros `<switch>-force`, queues `force-<switch>-1222`, agent steps `<switch>_force` (World Adventures needed).
`pedestalextras-force` is SIMULATED: the shown food is put into a played Sim's inventory, nobody walks or picks it up.

Repro built, not yet run in game.
