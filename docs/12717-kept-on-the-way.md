# 12717. Five things that are forgotten on the way (2027-01-01)

Status: proven in game 2027-01-01 (forced run multi-01b). Sources `mods/ts3fixes/src/MoveKept.cs` and `MoveKeptChecks.cs`. No tuning file changes, no type of ours in a save. Five bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `pizzakept` | on | 123540-123543: pizzas that lost their cooking process (off) / given it back (on) / errors / boxes mended at a load |
| `schoolkept` | on | 123550-123552: graduates written without their school (off) / put back (on) / errors |
| `friendkept` | on | 123560-123563: friends written without their traits, or dolls that look for their owner in vain (off) / traits put back (on) / errors / owner found in a merge |
| `ringcolour` | on | 123570-123572: coloured rings written without the colour (off) / put back (on) / errors |
| `nanitemade` | on | 123580-123582: self-made nanites written without the mark (off) / put back (on) / errors |

## What happens

A trip, a move to another town, a move with furniture and the library make new objects and Sims and copy the state with `ExportContent` and `ImportContent`.

- **Pizza** (`PizzaBox`, `PizzaSlice`): `PreparedFood.ImportContent` reads every dish into a plain `CookingProcess`, which calls itself bad when the dish has no recipe. A pizza has none. The box stays, its cooking process is null. Without a process the game takes the box for empty (`ServingContainerGroup.HasFoodLeft`), so the order to take a slice is not offered and Sims tidy the full box away. Spoiling (`PreparedFood.ForceSpoil`) calls a method on it and breaks off. A fridge takes no such box: one that lay in the fridge is destroyed when the fridge comes out of the library or the move (`Inventory.ImportContent`). The number of slices is not written either, so a half eaten box would be full.
- **Boarding school** (`SimDescription`): `AlmaMater`, the name of the school, travels. `BoardingSchool`, the record that he graduated there, does not. Without it there is no better start in a career the school recommends, no salute or peace sign and no talk about the old school.
- **Imaginary friend** (`ImaginaryDoll.WriteOutImaginaryFriendData`, `ReadAndCreateImaginaryFriend`): the doll writes that there is a living friend and how well the two get on. In the new town the game makes another Sim with random traits.
- **The same doll in a merge**: `BinCommon.MergeHouseholdFromExportBin` (a library family moves in with another one) calls `Household.PostImport` first, which throws the list of old and new ids away, and makes the pockets after that. A normal placing does it the other way round. A doll in a pocket then looks for its owner by the old id. It finds nobody and belongs to nobody, or, when the family the copy was made from still lives in town, it takes that child as its owner. A doll in the family inventory is not affected.
- **Giant Ring of Fire**: no class of it writes anything, so the colour of the flames is gone.
- **Nanite** (`Terrarium.ExportContent`): maker and price travel, the mark "made by a Sim" does not. It is then called wild, and gives more chips when taken apart.

## The fix

- **Pizza**: the box gets the process the game gives a new box, and the game's own reader fills it from the file: quality, spoiled, leftover and the rest are in there already. Only the number of slices has a key of ours. A box without that key has at most as many slices as its look allows. As for any other dish, the time to the next step of spoiling starts anew.
- **Pizza boxes broken before the fix**: mended when the save is loaded (`PizzaBox.OnStartup`) or on the next trip. What such a box was like is gone: it is a fresh one of normal quality, with no more slices than it looks. A slice that is broken already is mended only by the next trip. A box mended at the load gets the plain 8 hours to the next step of spoiling: a broken box never lies in a fridge, where food keeps longer.
- **Boarding school**: both schools, for child and teen, are written and put back with `SetGraduatedSchoolType`, which only writes the field. Nobody is enrolled, and there is no reward, memory, event or notice.
- **Imaginary friend**: his visible traits are written and replace the random ones of the Sim the game has just made. A trait the game refuses there (missing pack) is filled up with a random one, as the game does for a new friend. Face and skills are not kept.
- **The doll in a merge**: during the merge the list of ids is remembered, and lent to the import of a doll whose owner is on it.
- **Ring and nanite**: one value each. The game makes copies of a thing with the same export and import (`GameObject.Clone`: Buy mode, a thief on another family's lot, the stand-in while a thing is placed), so a copy of a coloured ring has the colour too. A nanite is never copied; a thief gets the thing itself.

## Files and other fixes

Every key is a name of our own. The game looks keys up one by one and never sees ours, so a library file, a save or a trip made with the fix loads without it, and one made without it loads here as before. The game's own data is written first and in its own order.

The other fixes for the same export (docs/12362, docs/12365, docs/12485) use other keys and stack on the same methods; each runs the one below it first. The fix that lets a merge make the pockets before the family is linked (docs/12384) leaves nothing to do for the doll here.

Not covered: graduates and friends who moved before the fix; a pupil who is still at the school; whether a box stood open. A pizza box has to be served again after the way, as in the game.

## Test

`pizzakept-force`, `schoolkept-force`, `friendkept-force`, `ringcolour-force` and `nanitemade-force`. Each makes its own things and Sims, writes them with the game's own export and reads them into second ones, in memory and in one step, and takes them away again. For the merge the game's two steps are called in the merge's order; the file and the question around it are left out. No test travels.

## Result (2027-01-01, run multi-01b)

Sunset Valley, simler90's core installed, in one game together with 11 other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `pizzakept` | A leftover box with 4 of 8 slices: full again, no slice can be taken, the fridge refuses it, it never spoils | 4 slices left, a slice can be taken, the fridge takes it, it spoils. A box broken before is mended by the step after a load |
| `schoolkept` | A graduate of two boarding schools is no graduate any more and starts a career at level 0 | Graduate of both, career start at level 2 as before |
| `friendkept` | The friend has other traits after a move; in a merge the doll does not find its new owner | Same traits both times, and the doll finds its owner |
| `ringcolour` | The blue ring is ordinary | Blue, also in a copy. An ordinary one stays ordinary |
| `nanitemade` | Self-made nanite is wild | Self-made. A wild one stays wild |

Forced: the game's own export and import were called for test objects and Sims. No real trip or move was made.

Repair (1 Jan 2027, proven in game, run multi-08a): the hooks now go in after `simdescindex` (docs/359). That fix checks the unswapped `SimDescription.ImportContent` and stood down when this one came first, so looking up a Sim by id was as slow as in the unmodded game.
