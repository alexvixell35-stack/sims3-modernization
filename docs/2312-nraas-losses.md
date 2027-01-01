# 2312. Two losses with NRaas mods: the family inventory, and booked days off

Switches `addsimstuff` and `tripdaysoff`, both on by default. Code: `mods/ts3fixes/src/NraasLosses.cs`. Seen with the installed NRaas
MasterController (1.35) and Traveler 90.

## addsimstuff: Add Sim destroys the family inventory and the fridge

**What the player sees.** MasterController's "Add Sim" takes Sims of another household into yours. When the last member of that household comes
over, its money and property come along, but everything in its family inventory and its fridge is gone.

**Cause.** `Households.TransferData` hands over saved money, coins, opportunities and property, but not the two shared inventories. The mod then
removes the last member, and the game destroys the empty household with both inventories. The game's own merge moves them first
(`BinCommon.MoveInventoryInto`).

**Fix.** After the mod's `TransferData` the contents of both inventories move to the new household. This happens only when one member is left, both
households are normal ones, and for the fridge when both have a home (spoiled food asks for the household's lot). If the move fails, the mod still
goes on.

`marrymoveinventory` (pull request 1117) covers the same loss on the game's own marriage path. It does not act here.

## tripdaysoff: a trip wipes booked days off

**What the player sees.** A Sim has days off booked: wedding days, a paid day, or an unpaid leave. The household goes on a trip with Traveler. Back
home the days off are gone, and the Sim has to work.

**Cause.** After a trip Traveler's `OccupationMerger` copies the days off from the travelling copy of the job to the job at home. That copy never
gets them, because neither the game nor Traveler writes them into it, so it holds 0.

**Fix.** The larger of both values stays.

## Test

`nraaslosses-force`, Steam 1.67, simler90's core loaded.

| case | without | with |
|---|---|---|
| MasterController's own Add Sim moves the only member of a town household; an item in the family inventory and one in the fridge | both destroyed with the old household | both with the new household |
| Traveler's own job merger on a job with 2 paid and 1 unpaid day booked | 0 and 0 | 2 and 1 |

The second case calls Traveler's merger directly. A whole trip was not run.

## Same loss in NRaas StoryProgression

By its source, a town household whose last Sim moves in with another one (marriage, for example) loses its family inventory and fridge in the
same way (`ManagerHousehold.MoveSim`, `ProcessAbandonHouse`). It is not handled here, because it could not be tested: the mod is not installed on
the test PC.
