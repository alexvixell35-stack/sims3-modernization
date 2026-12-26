# 12505: two slips in the hospital's face surgery

Status 2026-12-25: decompiled and read, built, NOT RUN. Code: `mods/ts3fixes/src/FaceSurgery.cs`. Each has its own switch, both ON. No tuning is changed.

| Switch | EA | Now |
|---|---|---|
| `surgeryspecial` | A failed or a corrective face surgery mixes up the special outfits (mermaid tail, mascot, costumes). | Each keeps its clothes and gets the new face. |
| `surgeryrestore` | The corrective surgery gives an average face with at most one shape of the old one; with Pets installed none, and after a load it does nothing. | It gives the old face back. |

## Notes on each

- **surgeryspecial** (`OutfitUtils.InjectBlends`): EA asks for the key of the special outfit at place 0, 1, 2... and removes that outfit before it asks for the next. Every removal moves the later ones down, so every second key is missed. With two outfits the second keeps the old face. From three on, one gets the clothes of another and its own are gone. EA's siblings (`ApplyBodyTypeToAllOutfits`, `RemoveBodyTypeFromAllOutfitsInList`) collect all keys first. We do the same: while a Sim's outfits get a new face, `GetSpecialOutfitKeyForIndex` answers from the keys as they were at place 0. EA's own method does the rest.
- **surgeryrestore** (`OutfitUtils.SaveFacialBlends`): EA makes room for every shape its face presets use, then writes all of them to the first place, because the counter is never raised in the second loop (checked in the IL). Only the last shape is left, the other places are empty. With Pets installed it is worse: `GetPresetBlendsForRegion` compares the bare species of a preset with the Sim's age, gender and species together, which is never equal, so EA finds no preset and stores an empty list (in game 2026-12-26, switch off: stored places 0, all four test shapes gone after the corrective surgery). After a load an empty list counts as none, and the corrective surgery then changes nothing. `RestoreFace` clears all shapes and sets what was stored. Shapes that have a slider but are in no preset (ears, lashes and others) would be missing even with the counter. We store every shape of the worn outfit that is not 0; if a special outfit is worn, those of the first everyday outfit. The same outfit is read when the body has no outfit the game can load, or one without shapes. Before that, the fix left such a Sim to EA without counting the case (in game 2026-12-26, switch off: verdict BROKEN, counter 120374 = 0; that the body's outfit was the reason is concluded from the code).

## The saved field

`PreSurgeryFacialBlends` is EA's own field, written by `ExportSurgeryBlends` as a count and four numbers per shape. We use the same type and form, with fewer places than EA, so a game without this mod loads it and its `RestoreFace` gives the old face back.

- Limit: the keys of the shapes run into the keys of the body values from the 665th shape on, and a key that is there twice makes the reader fail. We stop at 664.
- Teen height is one of the shapes. If the Sim is no longer a teen when the old face comes back, it is left out.
- **Faces stored before this fix** can't be repaired: the shapes were never stored. They restore as today (average face). Keeping the shapes the old list doesn't know was considered and dropped: that would keep nearly the whole failed face, and the player has paid to get rid of it.
- Special outfits that were already mixed up stay so.

## Who calls it

`InjectBlends` is called only by `RandomizeFace` and `RestoreFace`, and those, like `SaveFacialBlends`, only by the hospital. Body surgery uses weight and fitness only. No occult, age-up, genie or magic code calls them. simler90's core replaces `Hospital.PlasticSurgery.OnDisplayCAS`, but only keeps the age in years across Create-a-Sim; the calls are the same, and it doesn't change `OutfitUtils` (`docs/data/mod-method-diff.csv`).

Counters (found while off / done / errors): 120371-120373 `surgeryspecial`, 120374-120376 `surgeryrestore`.

## Test

Queue `facesurgery-1225`: `facesurgery-special`, `facesurgery-restore`. SIMULATED: an adult is made for the call, EA's own methods are called on it, and it is gone again. One command per arm, with a control in each. The second also writes the stored face in EA's save form into memory and reads it back.

`facesurgery-save` (last job of the queue, its own load): real save and loads. Two adults made for the test join the played family of a scratch save, each with four face shapes set and EA's failed surgery done, one with the switch off, one with it on. The switch only acts when the old face is stored, so one save holds both arms. After the load EA's corrective surgery is called and every shape is compared:

| Load | Stored | Corrected | Right answer |
|---|---|---|---|
| 1, switch off | by EA | switch off | BROKEN |
| 1, switch off | by the fix | switch off, as a game without this mod | KEPT |
| 2, switch on | by the fix | switch on | FIXED |

Control in each: the failed face and all places of the stored one came back with the save. Built, not run. Not covered: a game really started without this mod.
