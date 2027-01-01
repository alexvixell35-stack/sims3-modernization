# 12701. What a trip, a move, a shoot-out and a contest leave behind (2027-01-01)

Status: proven in game 2027-01-01 (forced run multi-01a and multi-03a). Source `mods/ts3fixes/src/ChipsStay.cs`, checks in `ChipsStayChecks.cs`. No tuning file changes, nothing new in a save.
Four bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `chipsstay` | on | 123020-123022: copies that took the chips' effects along (off) / whose chips were let go (on) / errors; 123023: lifetime wishes given back after loading |
| `splitrelic` | on | 123030-123032: moves that break off (off) / objects that stay (on) / errors |
| `soccertickets` | on | 123040-123042: payments for a broken-off match (off) / left out (on) / errors |
| `contestlist` | on | 123050-123052: names left on the list (off, each look counts) / taken off (on) / errors |

## chipsstay

After a trip, `GameStates` merges the travelling copy of each Sim into the Sim at home and then throws the copy away. `SimDescription.Dispose` calls `TraitChipManager.Dispose`, and each chip takes its effects from its owner. A chip finds its owner by number (`SimDescription.Find`), and the copy has the same number as the Plumbot at home. So the one at home loses the hidden traits, the learned skills, the lifetime wish and a name given after the Sentience chip, while his own chips are still shown. The same happens on arrival in a world that still keeps him from an earlier visit.

The fix hooks `TraitChipManager.Dispose`. When another description with the same number lives on and has a chip manager of its own, the chips being thrown away forget their owner first; the game then destroys them. A Plumbot who died, was deleted or sold has no such second description, and is cleaned up as before. `chipsbodygone` (docs/12215) hooks a different method, `OnSimDisposed`; docs/12660 hooks the merge.

**Saves where it already happened:** loading gives the effects back by itself, because `SimDescription.Fixup` puts every installed chip on its Sim again. The learned skills are kept aside in the save and come back too, except those the Plumbot has started to learn again since (`SkillManager.AddRobotLearnedSkills` takes a stored skill only when there is none now, or one at level 0).

The lifetime wish does not come back by itself. Its promise is gone, but the description still names it, so choosing the same wish again does nothing in the game's dialog. With the switch on, the wish is set again after loading, by the game's own `TryAddLifetimeWish`. This is done only for a Plumbot with the Sentience chip who has no promised lifetime wish, has not completed it, and whose wish the game knows. It also helps a Plumbot whose Sentience chip was taken out and put back, and one who lost the wish on a first arrival (docs/12660). Progress that the game had counted on the lost promise starts again. The name given after the Sentience chip is not stored anywhere and has to be given again.

## splitrelic

When a part of the family moves out, `UniqueObject.GameEntryMovingModel_SplitMergeHouseholds` wants to put Pangu's Axe or the Eye of Horus into the family inventory of those who stay. It calls `ItemComp.InventoryParent.TryToRemove`, and an object that stands in the world has no `InventoryParent`. The exception ends the move before the Sims are put into the new household, and before the "Processing" window is closed.

With the fix such an object stays where it is, and the household keeps its mark for it. If its owner is one of those who move out, a Sim who stays takes the claim, by the step that the game uses when an owner dies. Only the case that would break off is changed. An object in an inventory, a move of the whole family, and a target household that already has one run as before.

The other listeners of the same two events were read: nothing but `UniqueObject` listens to the first one, and for the second one `UniqueObject` and `UniqueObjectSpawner` test for null. `moveapplyguard` and `mergeguard` clean up after a move that broke off; they stay as they are.

## soccertickets

`SoccerGoal.ShootOut.Run` pays festival tickets for any score, also for 0:0 when the match was cancelled before the first kick. That is a draw and pays 10 tickets each, more than the 5 for losing a full match. For its tournament the game asks for `mScore + mOpponentScore == 2 * kNumKicks`. The same test now decides about the tickets. Skill, friendship and the tournament are not touched.

Left out on purpose: the skating half-pipe pays its flat 5 tickets for a ride that is cancelled at once.

## contestlist

`Arboretum.EnterGardeningCompetition` and `VaultOfAntiquity.EnterTriviaCompetition` put the Sim on a list and never take him off when he is cancelled. He can't enter again and sees no reason, in the worst case also the next day, because the list is emptied only if somebody looked at the building between the two contests. In the arboretum a family member who finishes is placed behind him, without first prize and trophy.

The fix looks at the list whenever the game asks whether the contest is on, which everybody inside does all the time. Who is on the list but not in that contest is taken off, and so are names from another day. A Sim counts as out from the moment he is called away, also while he still walks out of the building, so he takes no place from the others when the contest closes just then. Once the contest is closed the list stays as it is, so that all who finished are counted. The game's made-up rivals stay. A cancelled contest stays cancelled; the Sim may enter again the same day.

In the vault the game sorts the lowest score first, which is another bug (`vaulttriviarank`).

## Test

`chipsstay-force`: a Plumbot with three chips, a learned skill, a lifetime wish and a new name. A second one is given his number, as a travelling copy has it, and is thrown away by the game's own step. Then his wish is ended with the chips still in, as in an older save, and the step after loading is called. Nothing is really loaded. No real trip is made, and the merge is not run.
`splitrelic-force`: a claimed axe on the home lot, and the game's own event for one grown Sim who moves to another household. Nobody really moves.
`soccertickets-force`: the payment that `Run` makes, for four scores. The home lot counts as a festival lot for that moment.
`contestlist-force`: an arboretum and a vault in no world, two family Sims on each list, one with the contest as his first order. Then the contest closes while the cancelled one still has the order, once just cancelled and once walking out. Then the clock goes a day on, and back. The states of the orders are set by hand.

## Result (2027-01-01, run multi-01a and multi-03a)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `chipsstay` | When a copy of a trait chip goes, a Plumbot loses the trait, the learned skill, the wish and the name of the chip still inside | All stay. Taking the chip out still works, and an old save gets the wish back after loading |
| `soccertickets` | A shoot-out broken off before the first kick pays both 10 festival tickets, one broken off at 1:0 pays 25 and 5 | Nothing. A full match pays as before (10 and 10 for a draw, 25 and 5 for a win) |
| `splitrelic` | A move breaks off with an error when the mover owns a relic that stands in the world | The move goes on and the family keeps the relic |
| `contestlist` | Who cancels stays on the list of the arboretum and vault contest, and neither can enter the next day | Taken off the list, both may enter the next day. Who finished still counts |

Forced: the game's own code was called with test Sims and objects. No whole match or contest was played.
