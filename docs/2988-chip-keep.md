# 2988: trait chips in the family inventory survive a load (`chipkeep`)

ts3fixes, `ChipKeep.cs`, switch `chipkeep` (`kChipKeep`, default on), repro `chipkeep-force`. Needs Into the Future.

## The bug

The game's start-up list runs `TraitChip.NukeZombieTraitChips` at every load. It destroys each trait chip whose `Owner` is null,
wherever the chip lies. A new chip has no owner. It gets one in two ways only:

- it is installed in a Plumbot;
- it lies in the personal inventory of a Sim while a save loads (`SimDescription.Fixup`, which runs before the clean-up).

So these chips are lost at the next load, without a message:

| Where the chip is | How it gets there |
| --- | --- |
| family inventory | the game puts unsold consigned goods there, and the things of a Sim who died or moved out |
| for sale at the consignment register or the bot shop register | the player consigns it in the session in which it was made |

A sale that is still open then points to an object that no longer exists.

## The fix

Before the clean-up runs, a chip without an owner gets one, as `Fixup` does it for a Sim's inventory:

- in an inventory: the Sim, or a member of the household that owns the inventory;
- for sale: the seller.

A chip that nobody holds is destroyed as before. The owner of a chip that is not installed has no other effect: installing it
sets the owner again. Existing saves need nothing. Chips that an earlier load destroyed do not come back.

## Test

`chipkeep-force` makes four chips: one in the family inventory, one consigned at each of the two registers, one that nobody
holds. Then it runs the game's own clean-up.
Bridgeport, no core mod loaded, two runs with the same result (cks-1229b):

| chip | switch on | switch off |
| --- | --- | --- |
| in the family inventory | there | destroyed |
| consigned at the consignment register | there | destroyed |
| consigned at the bot shop register | there | destroyed |
| held by nobody | destroyed | destroyed |

Not shown: a real save and load. The test calls the clean-up directly.
