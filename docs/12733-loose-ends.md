# 12733. Won games, an insect jar, a punished teen and a marked diving spot (2027-01-01)

Status: proven in game 2027-01-01 (forced run multi-06a and multi-08a). Sources `mods/ts3fixes/src/LooseEnds.cs` and `LooseEndsChecks.cs`. No tuning file changes, nothing new in a save.
Four bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `dominowins` | on | 124200-124202: finished games that do not count (off) / counted (on) / errors |
| `jarfree` | on | 124210-124212: jars left in use (off) / set free (on) / errors |
| `grownpunished` | on | 124220-124222: played teens who became young adults, punished or not: left to the game (off) / ended (on) / errors |
| `diveglow` | on | 124230-124232: live marks lost, or expired marks met by the clerk (off) / kept, or taken away (on) / errors |

Two of these count a little more than the bug. With `grownpunished` off, a punishment of the selected Sim is counted too, which the game ends by itself a moment later. For `diveglow` an expired mark is also counted when the Sim may dive deeper by now, where the game marks the new spot by itself.

## What happens

- **Dominoes and juice pong** (Showtime `DominoTable.PlayDominoes`, University Life `PingPongTable.PlayJuicePong`): both name a winner, and dominoes counts wins and losses in the skill. Neither sends `kGamePlayed`, `kGameWon`, `kGameLost` or `kWonGameAgainstSim`, which chess, darts, shuffleboard and others send. The wishes to win a game or to play a game with somebody stay open, and a Sim with the Loser trait gets no talk about it. That EA meant these two to count is taken from the other tables.
- **Insect jar** (Into the Future, `Terrarium.EatBug`): `RunFromInventory` marks the jar as in use and then has three ways out without a meal: no insect could be made, there is no free spot, or the short walk there failed or was cancelled. None takes the mark away. The jar is grey in the pocket, and the mark is saved.
- **Punishment** (Generations, `AgeUp`): the birthday removes only the curfew moodlet. Grounded, Privilege Revoked and Got In Trouble are left. The game's own clean-up is in `Sim.SetupSelectableSimManagers`. `AgeUp.Run` reaches it at its end by `PlumbBob.ForceSelectActor`, but only when the birthday Sim is the selected one. For a birthday without a cake the game selects that Sim at the start, so there all is well unless the player selects somebody else meanwhile. The punishment stays on the young adult in two cases: a birthday with a cake while another family member is selected, or a change of the selected Sim during the birthday. Then nobody can forgive it any more, because only children and teens can be punished, and it stays until it runs out, the game is loaded or the family is changed.
- **Diving spot** (Island Paradise): the resort clerk marks a spot, which should glow on the map for `kGlowTimeout` (6) hours. `Household.CleanupHighlightedDiveLotDictionary` runs whenever any lot is cleaned by magic (maid, wand, genie, all lots at 3:00). With the pack installed it forgets every mark, and only without the pack does it look at their age. And `AskAboutDivingSpots` takes a mark that no longer glows for the spot the Sim already knows, so it shows its notice and marks nothing.

## The fix

- `dominowins`: dominoes sends the four messages from the winner's order, which the game runs once per game, with everybody at the table as the others. Juice pong sends them once from the host's order, when somebody has six points. The winner is taken from the last throw, which always decides the game: a hit wins for the one who threw, a miss for the other. So it does not matter whether `juicepongwin` (docs/11702) has swapped the two scores. The game with coins is the same order and counts too.
- `jarfree`: when the order ends without a meal, also by an error, the jar is set free. A mark that was there before the order began is left alone.
- `grownpunished`: in the game's own step for moodlets during the birthday, a punishment of a Sim who is now neither child nor teen is ended with the same two lines as in `SetupSelectableSimManagers`. `Punishment.Cleanup` also ends the alarm for a scolding still to come. When the birthday Sim is the selected one, this only comes a moment before the game's own clean-up. A child who becomes a teen stays punished, as the game has it.
- `diveglow`: after the clean-up, marks that the game's own careful branch would keep are put back: the Sim is there and played, the lot is there, the six hours are not over. Before the clerk answers, a mark whose time is over is taken away.

## Not covered

- A jar that is grey already in an existing save. It is freed when that Sim is reset (`resetinusefree`, docs/576).
- Games that were broken off count for nobody, as at the other tables.

## Test

`dominowins-force`, `jarfree-force`, `grownpunished-force` and `diveglow-force`. The first plays both games with two Sims made for the test, from the order to the end. Only the last stone and the score before the last throws are set by hand, and every throw hits. For juice pong the guest wins. For `grownpunished` the step of the birthday is called while another Sim is selected, not a whole birthday: a whole one of a played teen opens dialogs. That the game's clean-up at the end does not come in that case is read from the code. For `diveglow` the home lot passes for a diving lot within one step, so it needs a town without diving lots.

## Result (2027-01-01, run multi-08a, the other three multi-06a)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `dominowins` | A finished game of dominoes or juice pong is not counted as played, won or lost | It is counted once, for the right Sims |
| `jarfree` | Your Sim can't start the meal where she stands, and the jar stays in use | The jar is free again. A jar that another order has marked stays marked |
| `grownpunished` | The teen is a young adult and the punishment has not ended | It ends. A punished child who becomes a teen stays punished in both |
| `diveglow` | After a lot was cleaned the marked spot no longer glows, and 7 hours later the spot is not marked again | It glows, and is marked again after 7 hours |

Forced: the Sims and things are made for the test, the orders are the game's own. For the punishment the step of the birthday was called while another Sim was selected, not a whole birthday. For the diving spot the home lot stood in for a diving lot.
