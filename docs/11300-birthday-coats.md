# 11300. Coats at a birthday (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/BirthdayCoats.cs`, checks in `BirthdayCoatsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

Other clothes that the same swap removes were checked one by one. Swimwear, sleepwear, athletic, formal, everyday and supernatural outfits are in EA's list and are kept. Career, martial arts and imaginary friend outfits have a rebuild step of their own. Towel, massage and makeover outfits are made when they are needed. The three riding outfits of horses are in the list for horses. Only outerwear is lost.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `ageupouterwear` | on | 100000 / 100001 / 100002 | the coats of a Sim grow with him at a birthday instead of being thrown away |

100003-100009 are spare.

## ageupouterwear

- Cause: the list of clothes that are made anew for the next age has eight kinds and was not extended when Seasons added outerwear. The swap that follows removes every kind and puts back only what was made anew.
- When: Every human birthday from toddler on, the fountain of youth, too: the coats planned in Create-a-Sim are gone. At the next cold day EA finds none and makes one random coat.
- Fix: when EA starts to make the clothes for the next age, `Outerwear` is added to its own list, so every coat goes through the same code as everyday or formal clothes (`OutfitUtils.MakeAgeAppropriate`): the same parts where they exist for the new age, their counterpart for that age where the game has one. Only a part without any counterpart is filled in at random, by EA's own method. A Sim without a coat is left alone. The look itself is never edited.

## Overlap

- `ageupkeepoutfits` (docs/205) keeps the old clothes when EA's build fails, `ageupswap` (docs/503) the swap that never ends. Both work after this step and keep working.
- simler90's core mod replaces `SimBuilderTask.UpdateSimOutfitsOnAgeUp`, not `AgingState.StartSimBuilderTask`, which is swapped here. Its version is compared by checksum only (docs/data/mod-method-diff.csv); if it still reads EA's list, the coats are kept there, too.
- `tools/registry.ts`: slot numbers may have six digits from now on; the search for used slots stopped at five.

## Looked at and left alone

**Dyed hair at a birthday needs no fix.** The plan was to keep a dye from young adult on, because `UpdateSimOutfitsOnAgeUp` paints the hair in the colour named `Genetic`. For everybody but elders the dye *is* that colour: `GeneticColor.UseDye` is false below elder (`ExtractOutfitUseDye`, `InitHairColor`), so the hair colour set at the dresser, at the mirror or by a stylist is written to `Genetic` through `ActiveColor` (`SetHairColorPresetStep`, `SetHairColorStep`), and `CommitBuilder` gives it to all outfits. The birthday then paints the dyed colour again. Elders get grey, as EA wants.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
