# 12716. Dive gear of a pregnancy, the tail of a coloured mermaid, and thunder among many pets (2027-01-01)

Status: proven in game 2027-01-01 (forced run multi-01b and multi-01c). Source `mods/ts3fixes/src/TailAndDew.cs`, checks `TailAndDewChecks.cs`. No tuning file changes, nothing new in a save.
Three bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `specialoutfits` | on | 123510-123513: special outfits added to or taken from the wrong list (off) / the normal list (on) / errors / wrong names found at a load |
| `tailcolour` | on | 123520-123522: coloured mermaids without their tail (off) / with it (on) / errors |
| `thunderonce` | on | 123530-123532: repeated startle checks of a lot in one thunder (off) / left out (on) / errors |

## What happens

- **`specialoutfits`**: a Sim keeps special outfits (snorkel and scuba gear, beekeeping suit, costumes) in a list, and a name for each place in it. A visibly pregnant Sim has a second list for maternity clothes. `SimDescriptionCore.AddSpecialOutfit` and `RemoveSpecialOutfit` count and change the list that is in use, so the maternity one. `GetOutfit` never looks for a special outfit there, only in the normal list. A pregnant Sim who snorkels for the first time gets the outfit that is at that place in the normal list, for example the scuba gear, or none. After the birth the maternity list is thrown away but the name stays. The game thinks the outfit is there and never makes it again. An outfit that is put on by its key (the beekeeping suit at a box, `Sim.SwitchToOutfitWithSpin(ResourceKey)`) is looked for only in the list in use. A suit made before the pregnancy is not found there and she does not change at all. A suit made during the pregnancy is found, but the outfit at that place in the normal list is put on; if there is none, the game throws, and `outfitmissing` keeps her clothes.
- **`tailcolour`**: while a moodlet colours a Sim (dew, glow, poison), a change of clothes always shows the last coloured copy (`Sim.SwitchToOutfitWithoutSpin`). The game makes this copy anew before each change, except in `OccultMermaid.TailSwapHelper.DoSwap`. A mermaid who goes into the water gets the copy of her land clothes, with legs. The game itself thinks that she wears the tail.
- **`thunderonce`**: `RainEvent.DoThunder` goes through all animals of the town and calls `PetStartleBehavior.CheckForStartle` for the lot of each. That check goes through all animals of the lot itself, each with a chance of 10 %. With six pets at home every pet has six chances per thunder (47 % instead of 10 %). Naps are broken and a ridden horse shies more often, the more animals there are.

## The fix

- **`specialoutfits`**: for the length of these calls the game's own code works on the normal list, also during a pregnancy. Also `RemoveSpecialOutfitAtIndex`. An outfit put on by its key is now also found in the normal list. `ApplyBodyTypeToAllOutfits` puts a body part on all outfits (waxed hair that has grown again, PlantSim looks). It goes through the normal list but changes the maternity one. In the game it throws as soon as a pregnant Sim has two special outfits, and when it was called for the body hair, the update of that Sim (needs, mood, autonomy) ends. For a pregnant Sim it now does the special outfits by their names, as the game does for mermaids. Once after each load, all Sims are looked through: a name whose place is outside the list is dropped, and so are names that share one place, with the outfit there, because nobody can tell whose it is. The game makes costumes and gear again at the next use. Two are different. A mermaid's tail is made again at once, because the game does that only on a birthday or when a tattoo changes. The body hair of a waxed Sim (`Growing Hair`) exists nowhere else and comes back after a day: this name keeps its place and its outfit, and only the other names there are dropped. A Sim who wears a special outfit at the load, or is changing clothes, is left for the next load.
- **`tailcolour`**: before the tail is put on, the coloured copy is made of the tail, by the game's own method. Taking the tail off was right already and is not touched. `transformbakeonce` skips only copies made while the game looks for the next outfit, so the two do not disturb each other.
- **`thunderonce`**: in one thunder each lot is asked once. The chance stays at the game's 10 %, and lightning that strikes is not touched.

## Not covered

- `specialoutfits`: a wrong name that is the only one on its place cannot be told from a right one and stays. Body hair of a Sim who was waxed during a pregnancy in an old save may be lost already; that cannot be brought back. A university mascot whose costume is dropped gets it again only when the game next dresses her as the mascot. When a pregnant Sim becomes a PlantSim or a genie, or is cured, the special outfits can still get mixed up, as they do without a pregnancy; `plantspecialoutfits` (docs/7101 of its own branch) leaves pregnant Sims out. Names that then share a place are put right at the next load; a name left alone with another outfit is not. `plantspecialoutfits` is a separate pull request.
- `specialoutfits`: two more methods go through the normal list and change the maternity one, `ReplaceHiddenCasParts` (a pregnant Sim moves in with the played family) and `RemoveBodyTypeOnAllOutfits` (Create a Sim). With two special outfits or more they can still throw, as in the game. Because outfits made during a pregnancy now count in the normal list too, this can also happen when one of the two was made then. The change of clothes by key at the magic mirror and the university kit has its own code, but the game does not allow these two during a pregnancy.
- `tailcolour`: when the moodlet has come this very moment and its first coloured look is still on the way, the mermaid keeps her legs as before. Pregnant mermaids cannot get these moodlets.
- `thunderonce`: a startled pet still loses its nap without regard to the time since the last startle. Animals in the streets share one lot, the world, and so one check.

## Test

- `specialoutfits-force`: a Sim is made, not in the world. Scuba gear is given before, snorkel gear during a pregnant shape, by the game's own calls; then the shape and the maternity list are taken away as after a birth. Then an old save is put together by hand (two names on one place, one behind the end, one right) and our step after a load runs on this Sim alone. The same is done for a waxed Sim whose body hair shares its place with a wrong name. Then shoes are put on all outfits of the pregnant Sim by `ApplyBodyTypeToAllOutfits`, with two special outfits made in the pregnancy and with two made before it. Before all this, another Sim is made in the world, given a pregnant shape and her swimwear as a special outfit, and the game's own interaction `SwitchToOutfit` puts it on by its key (so a suit made during the pregnancy). What she wears is read from the Sim. No beekeeping box is used. No real load is made, and a Sim who is changing clothes at the load is not tested. The outfits are her own clothes, only the lists are tested.
- `tailcolour-force`: a mermaid is made, gets the pink moodlet, and the game's own method puts the tail on and takes it off. What she really wears is read from the Sim in the world. She does not swim.
- `thunderonce-force`: three cats are made at home. The game's own thunder code, with our hook on it, runs three times with a chance of nothing, only to count the checks of the lot, and once with a sure chance, to see that animals are still startled.

## Result (2027-01-01, run multi-01b and multi-01c)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `specialoutfits` | A pregnant Sim told to put on a special outfit keeps her clothes. Scuba and snorkel gear get mixed up after a pregnancy, and shoes put on all outfits stop with an error | She wears it. The right gear comes up, the shoes are on all outfits. Wrong names in an old save are put right at the next dive |
| `tailcolour` | The game thinks the mermaid wears her tail, but it is not seen | The tail is seen, in her colour. On land it is off, colour kept |
| `thunderonce` | With 3 animals at home one thunder gives 3 startle checks at 10 % | 1 check. A sure thunder still startles |

Forced: the game's own code was called for test Sims and animals. No real save and load, and the mermaid does not really swim.
