# docs/2297: A Sim who comes home after a household switch loses the stored inventory (`awayinventory`)

ts3fixes `AwayInventory.cs`, switch `awayinventory` / `kAwayInventory`, on by default.

## What happens

The free vacation and the boarding school take the things out of a Sim's pockets, keep them in a list and give them back with
`Inventory.RestoreInventoryFromList`. That method uses `TryToAdd`, which treats each thing as new. For a Sim outside the played household the
add destroys everything that is not `INonPurgeableFromNPCInventory`, and it still answers true. [verified, decompiled 1.67]

- **Free vacation:** the household switch itself ends the trip (`Household.ResetParentVacationsTrigger`), after the new household is already the
  played one. Every switch between the pickup and the return hits it.
- **Boarding school:** a student who ages up while another household is played.

Lost are the genie lamp, elixirs, caught animals, Plumbot chips, gems, metals, seeds and harvest. Nothing tells the player.

## The fix

For a Sim outside the played household the things go back with EA's own `TryToAddTemporary`. It is the same add without the purge. A thing the
Sim cannot carry any more still goes through EA's loop. Nothing is written to the save.

## Test

Repro `awayinventory-force`: a genie lamp and three caught small pets go through `RestoreInventoryFromList` into the pockets of a Sim outside the
played household. Switch off: `verdict: BROKEN`. Switch on: `verdict: FIXED`. Passed in game on 2027-01-01 (Steam 1.67, Isla Paradiso).

Not covered: a real free vacation with a household switch, and a real student who ages up.
