# docs/2286: pool objects without a pool (`ghostpool`)

ts3fixes `GhostPool.cs`, switch `ghostpool` / `kGhostPool`, on by default.

## What happens

The engine keeps one script object per pool (`Pool`) and per fountain (`BuildableFountain`) of a lot. Some lots hold more objects than
pools: leftovers with no edge to get in at. The game's scripts still take them for pools.

- "Relax" on a pool lounger from the inventory goes to the NEAREST `Pool` object of the lot
  (`PoolLounger.EnterRelaxing.RunFromInventory`). "Ask to Go Skinny Dipping" and the mood modifier take one of the lot's `Pool` objects
  too. If that is a leftover, the Sim finds no way in and gives up.
- "Come and See" walks to an edge the object does not have.
- `Lot.GetSwimmingPoolCount` and the resort rating count it as a pool.
- Each one plays its own `pool_water_loop` sound and has its own reaction area.

## How many there are

Counted in game (Steam 1.67), all `Pool` and `BuildableFountain` objects of the town:

| World | Objects | Engine names the object itself | Leftovers |
|---|---|---|---|
| Bridgeport (EA) | 57 | 50 | 7: 6 pools and 1 fountain on 5 lots |
| Sunset Valley (EA) | 17 | 17 | 0 |
| Isla Paradiso (EA) | 72 | 34 | 38: 13 pools and 25 fountains |
| Icopolis (community world) | 78 | 19 | 59 fountains, 12 of them on one spot |

A save and a load did not add any (Bridgeport: 57 before, 57 after, the same kinds).

## Why the engine's answer is a safe test

- `PoolManager_UpdatePoolObjects` (0xB6D8F0) rebuilds the objects of a lot. It keeps an object when the first tile of the room is the same
  as before, makes a new one otherwise, and destroys the rest [verified: disassembly]. It puts the object on that first tile, so a real
  one always stands on its own water.
- `World.GetPoolObjectIdForPoolBelowPosition` (0x788580, 0xB6A340) reads the tile below a point, its room, and the object id stored for
  that room [verified: disassembly].
- So for a real pool or fountain the answer at the object's own position is the object itself. This held for every object with an edge in
  the four worlds (47, 17, 33 and 13), and for no leftover.

Where the leftovers come from was not found. The rebuild itself removes the objects it replaces; the known cases are already in the world
files.

## The fix

One sim hour after a world is up, once per load, each object of exactly the class `Pool` or `BuildableFountain` is deleted when

- it has no edge to get in at (0 lanes) and nobody uses it,
- the engine does not name it at its own position, and
- the lot has at least one pool room. On a lot without any, the engine's data may just not be there yet, so nothing is deleted.

Real pools and fountains without an edge (three in Bridgeport, one in Isla Paradiso, six in Icopolis) are named by the engine and stay.
Household lots are cleaned too. Nothing of ours goes into the save; the deleted objects are simply not written any more. Off = nothing is
deleted, a deleted object does not come back.

## In game

Steam 1.67, one sim hour after the load: Bridgeport 57 objects before, 50 after, the seven leftovers gone. Icopolis 78 before, 24 after:
the 19 real ones and five on a lot without any pool room, kept on purpose. No script error.

`poolnolane` already refuses free-will swims in a pool without an edge. It does not cover orders, the lounger's own choice
of the nearest pool, the count or the sound; it stays, for real pools without an edge.

## Test

`ghostpool-force` (Steam 1.67, Bridgeport, "Air Spray", the home of the save's household): a Sim stands next to the leftover object and is
ordered to relax on a pool lounger from the inventory, with EA's own action (mods replace it, so the test builds it itself).

| Switch | What the Sim did in 100 s | Result |
|---|---|---|
| off | one route failure, `EnterRelaxing ... FailedBecauseNoDestinationSpecified`, goal = the leftover; never in the water | BROKEN |
| on | after the clean-up: walked to the real pool and got in, no route failure | FIXED |
