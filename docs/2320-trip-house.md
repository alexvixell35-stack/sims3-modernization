# 2320. A trip never ends after NRaas MasterController moved the whole travelling family

Switch `triphouse`, on by default. Code: `mods/ts3fixes/src/TripHouse.cs`. Players with NRaas Traveler and NRaas MasterController are affected.

## What the player sees

On a trip or in a university term, the player uses MasterController's Add Sim to put every travelling Sim into another household, for example a
lone student into the house of a local. From then on no day of the trip is counted, the world is an ordinary home town, and nobody can go home.
Saving and loading does not help.

## Cause

1. MasterController takes the Sims out one by one and keeps the last one selected.
2. At the last removal Traveler notes the active household as the household that travels. The selected Sim has no household at that moment, so
   Traveler notes nothing. The new household gets the Sim only afterwards.
3. Without a travelling household Traveler counts no days, sets the world type to an ordinary home town and refuses the way home.

## Fix

When a household takes in the played Sim, that Sim is one of the travellers, a trip is running and no household is noted for it, this household
becomes the travelling one. Traveler is told to follow its next changes. Nothing is done in any other case. Without Traveler the game keeps the old
household and the fix has nothing to do.

A save that is stuck already cannot be helped: Traveler drops the trip when it loads it.

## Test

`triphouse-trip`, Steam 1.67, both NRaas mods and simler90's core loaded, a real trip from Bridgeport to France with two Sims.

| after the move | switch off | switch on |
|---|---|---|
| travelling household | none | the new one |
| world type | home town | vacation |
| day of the trip before and after midnight | 1, 1 | 1, 2 |
| may go home | no | yes |
| trip home | not possible | done |

The two columns come from separate starts of the game. A stuck save was also loaded after a new start of the game: the trip was gone.

Not tested: a university term, and a move with some travellers left behind.
