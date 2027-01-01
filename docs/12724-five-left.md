# 12724. Five small ones left over (2027-01-01)

Status: proven in game 2027-01-01 (forced run multi-05a). Sources `mods/ts3fixes/src/FiveLeft.cs` and `FiveLeftChecks.cs`. No tuning file changes, nothing new in a save.
Five bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `triphouses` | on | 123840-123842: houses or lists that would be offered on a trip (off) / left out (on) / errors |
| `machinebaby` | on | 123850-123852: children lost (off) / machine at the father's home used (on) / errors |
| `arcadewatchers` | on | 123860-123862: orders that send the watchers away (off) / kept from it (on) / errors |
| `hopscotchleave` | on | 123870-123872: turns counted with Sims who left (off) / put right (on) / errors |
| `lastparentpupil` | on | 123880-123882: pupils left at school (off) / sent for (on) / errors |

## What happens

- **Houses on a trip** (`RealEstateModel.GetPropertiesForSale`, `RealEstateManager.GetPrivateLotMoveToLots`). In Oasis Landing by phone or computer, at University by computer, the real estate window also sells ordinary houses as second homes. The order to move there then makes the base camp or the rented house the family's property, and the house just paid for is theirs no longer. The game's own rule is elsewhere: the order to buy a second home is allowed in home towns only, and "Move to this lot" asks for the Sim's home world.
- **Try for Baby in the time machine** (`TimeMachine.TryForBabyAlarm.FindTimeMachine`). The child steps out of a machine at the mother's home. The order is also offered with a partner who lives elsewhere, and asks only that both are on the machine's lot. When only the father's home has a machine, the alarm is dropped and no child comes, without a word.
- **Watchers at an arcade game** (`PlayGame.Cleanup` of `ArcadeMachineBase` and of `CocktailTableArcadeMachine`). Each order for the machine that ends tells all watchers that the game is over, also one that never began. Clicking Play twice and taking the second order back is enough. The same step lets the player's Technophobe moodlet run again.
- **Leaving a hopscotch game** (`HopscotchCourt.TakeTurn.DoEndOfTurnChecks`). The round ends when as many Sims have hopped as are in the line. Who leaves goes out of the line only. With three or four players the game then never ends, or it ends before the last one's turn with the Sim who left as winner.
- **The last parent dies** (`BoardingSchool.ShouldSimsBeRemovedFromBoardingSchool`). Pupils are sent home when no grown-up is left. A roommate the game moved in counts as one, so the pupil stays at school. The reaper counts without roommates and takes the dead Sim for the last of the family.

## The fix

- `triphouses`: in a travel world, with somebody in the family whose home world is another one, ordinary houses are not for sale and none is offered for the move. Venues stay. Holiday homes have lists of their own and stay. A house already bought stays in the window and can be sold; its map tag is not shown on a trip.
- `machinebaby`: without a machine at the mother's home, one at the father's home is used. The child joins the mother's family, as in the game. A mother without a home, or a full household: as before, and the alarm ends as before. The family that is played gets such a child only if it was the one played at the try. This is remembered for the session only, so after loading a played mother gets none from a machine elsewhere, as in the game.
- `arcadewatchers`: an order that never got to play, while another one is playing, no longer sends the watchers away. The moodlet of its Sim stays paused only while he still plays or watches by another order; else it runs again, as before. That matters after a game, when his next order is refused because somebody else plays now.
- `hopscotchleave`: before the game counts, Sims who are not in the line are taken out of both lists, and each Sim counts once. With one Sim left the round is void and he goes on practising.
- `lastparentpupil`: when the game says no and somebody is away at boarding school (not still in the school car), its count is made once more without roommates.

Not covered: with no time machine at either parent's home (a try at a friend's home or on a public lot) still no child comes. If the last Sim who has not hopped yet leaves, the next one hops once more before the game ends. In the moment between two games of the same player a cancelled order can still send the watchers away. When one of two players at an arcade table stops his own game, the watchers leave too, although the other one plays on. What the game leaves of a family whose last Sim is taken for dead was not followed.

## Test

`triphouses-force`, `machinebaby-force`, `arcadewatchers-force`, `hopscotchleave-force` and `lastparentpupil-force`. Test Sims, the time machine, the arcade machine and table and the hopscotch court are made on the home lot and taken away again; nobody else can use these objects. Each runs the game's own code in one step; the state before it (the world the game believes to be in, the homes, who plays, who has hopped, the mark of the dead parent) is set for that step only. No natural game, trip or death is played. The two families of `machinebaby-force` are in the game's list of households until they are taken away: only there the game finds the parents. `triphouses-force` and `machinebaby-force` first wait until the game lets a family move in; it refuses while the Grim Reaper is at the home.

## Result (2027-01-01, run multi-05a)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `triphouses` | With the game believing to be in Oasis Landing, 37 houses are for sale and the owned one is offered for the move | None for sale and none offered. The 23 other places stay. At home nothing changes |
| `machinebaby` | The day comes and there is no child | One child, teen or older, in the mother's family |
| `arcadewatchers` | The watcher is sent away when a second order is cancelled or refused, at both kinds of machine | The watcher stays until the game is over |
| `hopscotchleave` | A leaves after his hop: the game goes on. A leaves before it: over at once, A wins | Over after the last hop, B wins. A leaves before it: the others play on |
| `lastparentpupil` | Parent dead, a roommate left: the pupil stays at school | The pupil comes home. With another grown-up of the family left, the pupil stays in both |

Forced: each case was set up by hand and the game's own code was called. No real trip was made.
