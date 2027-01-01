# 12575. The Sims on a lot and its call box without a search (2026-12-28)

Status: proven in game 2026-12-28 (solo-2212b, Bridgeport). Source `mods/ts3fixes/src/LotLists.cs`, check in `LotListsChecks.cs`. No tuning file changes, nothing new in a save.
Code claims are [verified, decompiled] unless marked. Mutation run: skipped. Needs docs/12574 (`AbsentQuery.cs`), whose hooks it uses.

| Switch | Default | Counters |
|---|---|---|
| `lotlists` | on | 120625 would / 120626 fixed / 120627 errors / 120628 compared / 120629 differed / 120630 same Sims in another order / 120631 call box answers / 120632 Sim answers |

## Cause

`Lot.GetObjects<Sim>()` walks every object of the lot. `Autonomy.ScoreInteractionsForLocalAutonomy` asks it once per need a Sim looks at. `Lot.FindCallbox` walks the lot again each time a Sim thinks about a visit. The lot already keeps its Sims in two lists (`mSims`, `mAnimals`), and a call box hardly ever moves.

Script sampler, two new towns, 5,721 samples: 14 in the first, 11 in the second, 0.4 % of all time together [measured].

## Fix

Sims: the answer is `Lot.GetAllActors()`. The lists leave out Bonehilda, so once her coffin has been seen the engine searches as before. Only the form without a room is answered. The world lot is left out: the engine finds no Sims there, the lists hold those in the open (first run solo-2212a: 0 against 10).

Repair: the searches of docs/12574 go in before every other fix that waits for the tuning, and the call box hook of this one right after, near the top of the list. Together with other fixes that search for Sims while they go in, the searches took no hook and the Sims were searched as before. If a hook is refused, a line "lotlists: OFF for this session" names the part that is off. Check: `LotlistsCheck first` in `lotlists-force`. (1 Jan 2027, proven in game, run multi-10b)

Call box: the one found last time, while it exists, is in the world and stands on that lot. "None" is not remembered.

Every 64th answer is compared with the engine's; other Sims or another call box end the shortcut for the session (120629 must stay 0). The order of the Sims may differ and is counted.

`kSpatialCache` (docs/20) remembered whole answers for one tick, copied them on every hit and showed no gain in two runs. This one keeps no copies and is not emptied every tick.

## Test

`lotlists-force`: every lot of the town, Sims and call box against the engine's search, and the time of both.

Result solo-2212b (2026-12-28, Bridgeport, ts3native v0.3.7): 83 lots, 72 Sims, 28 call boxes: the same Sims and boxes as the engine's search, 0 wrong. A Sim search 65.9 -> 6.4 us, a call box 91.2 -> 43.6 us. 16 compared, 0 differed, errors 0. The first run (solo-2212a) found the world lot: the engine gives no Sims there, the lists do; it is left out since.
