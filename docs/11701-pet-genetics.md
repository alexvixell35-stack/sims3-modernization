# 11701. Looks that animals inherit (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/PetGenetics.cs`, checks in `PetGeneticsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `petsameegg` | on | 104060 / 104061 / 104062 | a puppy or kitten from the same egg gets the face, body and fur shape of the first one |
| `petcoatmutate` | on | 104063 / 104064 / 104065 | the chance that a coat patch changes its colour or strength reaches the young |
| `petmarkpreset` | on | 104066 / 104067 / 104068 | a marking that changed its kind in a same-egg twin keeps the colour and place of the old one |
| `peteyemix` | on | 104069 / 104070 / 104071 | of a parent with two eye colours either eye can be passed on |

104072-104119 are spare.

## petsameegg

- Cause: the shape of the first one is read twice, for the face with the body and for the fur, and dropped both times. The way for the first one of an egg sets it.
- When: Every litter of two or more. Shipped `kChanceEggSizeTwo` 0.9 ("Chance you get 2 offspring that share the same egg"), three 0.2, four 0.1. The second puppy of a Great Dane has the plain head, body and fur of the species, and never looks like its parents.
- Fix: At the point where EA copies the coat layers of the first one, its face, body and fur values are set on the new one with `SetFacialBlend`, as `InheritBodyShape` and `InheritCatDogFurShape` do, with EA's cap for the length of the fur (`kMaxHairLength`).

## petcoatmutate

- Cause: the patch is copied into the coat of the young one first, and the change is made afterwards on the piece that is thrown away. For markings EA does it in the right order.
- When: Coat patches are exact copies through all generations. Shipped: colour 0.05 ("Chance the color of a marking layer or pelt layer mutates to a random CAP Preset"), strength "0.8, 0.2, 0.2, 0.8" (`kPeltLayerOpacityMutation`).
- Fix: Each patch gets EA's own mutation just before it is copied into the coat or merged with another one, and not a second time afterwards. The number of random draws stays the same.

## petmarkpreset

- Cause: the new marking is added, and the settings of the old one are then put on the old one, which is not in the coat. EA's other way to change the kind keeps the settings.
- When: Rare, shipped `kSameEggMutateEachMarkingLayerChance` 0.01: the marking appears in its default colour, size and place.
- Fix: After EA's method the settings of the old marking are put on the marking that took its layer, as EA's other method does.

## peteyemix

- Cause: the choice "one half" asks `rnd.Next()`, a whole number up to 2147483647, where `NextDouble()` is meant.
- When: A young animal that gets one eye from each side of the family always gets the same eye of an odd-eyed parent.
- Fix: When EA took the second pair of an eye that has two different ones, one throw with EA's odds (0.5) decides whether the first pair is used. Eyes with one colour are not touched.

## Overlap

- simler90's core mod changes `MakePet` and `CreateAndModifyBabyPetSimDescription` in the same class (the pitch of the voice, the name of the breed). None of the methods hooked here, and it does not set the shape either: its `MakeSameEggDescendant` is EA's. So there is no second correction. `CreateAndModifyBabyPetSimDescription` runs after the shape is set, whoever's it is.
- `traitscan` and `easpread` of this mod hook other methods of the class.
- #1113, #1118 and #1128 decide which strays and foals appear, not how they look.

## Looked at and left alone

- Searched the whole tree for results of pure methods that are dropped: only the two lines of `petsameegg`. For `rnd.Next() <=`: only the one of `peteyemix`.
- Foals are never from one egg (EA's method answers nothing for horses). `petcoatmutate` and `peteyemix` count for them too.
- Human twins: no shared egg in EA's code. Not a fault.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
