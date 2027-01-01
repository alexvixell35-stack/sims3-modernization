# docs/2298: A packed small pet loses its cage in a move to another town, and the food falls to one serving (`terrariumkeep`)

ts3fixes `TerrariumKeep.cs`, switch `terrariumkeep` / `kTerrariumKeep`, on by default.

## What happens

A move to another town with packed furniture, and the library, make new objects and copy their state with `ExportContent` / `ImportContent`. Two
things are missing there. [verified, decompiled 1.67]

- **The home of the pet.** A packed cage and its pet are two separate items. `MinorPetTerrarium.OnHandToolPlacement` puts the pet back when
  `MinorPet.MyTerrarium` is the cage that was put down. The export never writes that field, so the cage stays empty and the pet stays in the
  family inventory until the player uses Put Away on the cage.
- **The food.** The cage never writes `mNumFoodServings`. A new cage has 1 serving, a filled one had 4.

## The fix

Both are written under keys of our own and read back into the new objects. The pet names its cage only when both are packed in the same
inventory. EA's reader ignores keys it does not know, so an export stays readable without this fix, and an export without the keys changes nothing.

## Test

Repro `terrariumkeep-force`: a full cage and its pet are packed into the family inventory, each goes through `ExportContent` and into a new
object through `ImportContent`, and EA's `OnHandToolPlacement` runs on the new cage. Switch off: `verdict: BROKEN`. Switch on:
`verdict: FIXED`. Passed in game on 2027-01-01 (Steam 1.67, Isla Paradiso).

Not covered: a real move to another town, a library copy, and the game's own creation of the new objects.
