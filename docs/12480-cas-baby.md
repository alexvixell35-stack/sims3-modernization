# 12480: six slips around children in Create-a-Sim and the designed baby

Status 2026-12-25: decompiled and read, built, NOT RUN. Code: `mods/ts3fixes/src/CasBaby.cs`. Each has its own switch, all ON. No tuning is changed, nothing of ours is saved, nothing already saved is rewritten.

| Switch | EA | Now |
|---|---|---|
| `petgeneticstree` | Genetics screen: every puppy, kitten or foal that is rolled is entered as a child of both parents. | It is not, as with humans. |
| `babydnasex` | Future hospital, "customize baby" opened again for a boy: the boy button is lit, the window stores a girl. | It stores the lit button. |
| `babydnatest` | The same order is offered to a Sim who isn't pregnant. It reads the pregnancy and breaks. | It is not offered. |
| `babydnahair` | A custom hair colour from the last designed baby goes to the next one. | The window starts without it. |
| `eyesnotloaded` | Eye colour: a grandparent who isn't loaded can be picked, the baby then gets random eyes. | Such grandparents are skipped, as for the hair colour. |
| `genesseed` | Genetics screen: another age or sex uses the same dice again, but the face is rolled with other ones. | The face follows the same dice. |

## Notes on each

- **petgeneticstree** (`CASLogic.MakeDescendant`): the pet branch passes `true` where the human branch passes the caller's value. The only caller of this method is the genetics screen (`CASGenetics.CreateChild`), and it asks for `false`. The pet that is accepted becomes a new description, so the entries stay behind in the parents. In the family screen they can make a real second pet a sibling of an unseen one, with both genetics parents. Births in play (`PetPregnancy`), clones and the pet pool call `GeneticsPet` directly: not touched. Entries already saved stay.
- **babydnasex** (`CustomizeBabyDNAUI.Init`): `SetBackground` lights the right button and then sets the field to female in every case.
- **babydnatest** (`Hospital.CustomizeBabyDNA.Definition.Test`): asks for a pregnancy, not for a visible one, because EA's order works from the first day. So the order's presence tells that a Sim is pregnant before she shows. What a player sees when the order breaks was not traced.
- **babydnahair** (`CustomizeBabyDNAUI.Init`): both openings make a new model and throw it away, which looks like a reset that was meant. We call EA's own `RefreshSelection`. A baby that already has a colour that isn't in the list gets it back from the pregnancy, otherwise the reset would lose it. That also helps after loading a save, where EA offers the first colour of the list.
- **eyesnotloaded** (`Genetics.InheritEyeColor`): only a baby with such a grandparent takes our path, with EA's chances. All others stay in EA's code. simler90's core skips them itself: with it the hook is not put in.
- **genesseed** (`Genetics.InheritFacialBlends`): the genetics screen makes the child from the seed it already has when only age or sex changes. Skin and hair colour follow it, the face regions are rolled with the game's common dice. That EA wanted the same child is our INFERENCE. For the child of the genetics screen the common dice are replaced by the child's own for this one method. The hook knows that child by its dice object, so births in play, clones and the time machine roll as before.

Callers of `ICASModel.MakeDescendant`: one, `CASGenetics.cs` (searched in the game's decompiled assemblies).

Counters (found while off / done / errors): 120211-120213 `petgeneticstree`, 120214-120216 `babydnasex`, 120217-120219 `babydnatest`, 120220-120222 `babydnahair`, 120223-120225 `eyesnotloaded`, 120226-120228 `genesseed`.

## Test

Queue `casbaby-1225`: `casbaby-tree`, `-sex`, `-test`, `-hair`, `-eyes`, `-face`. SIMULATED: EA's own method is called on a case made for the call, one command per arm, with a control in each. The window is set up but not shown.

By hand only: the genetics and family screens of Create-a-Sim with pets and with humans, the real window with its buttons and colour picker in the future world, and the order in the hospital's menu.
