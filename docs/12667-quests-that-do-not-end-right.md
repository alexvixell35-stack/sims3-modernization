# 12667. Three quests that end wrongly (2026-12-31)

Status: proven in game 2026-12-31 (forced run solo-2377a and solo-2377d). Source `mods/ts3fixes/src/QuestEnd.cs` (checks: `QuestEndChecks.cs`); the first two run from the hook in `OppUpdateFast.cs` (docs/3506). No tuning file changes, nothing new in a save.
Three bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `questgonefinal` | on | 121610-121612: quests left in the list (off) / taken off it (on) / errors |
| `questchainwait` | on | 121620-121625: finished steps whose next step got no window (off) / kept to be offered later (on) / errors / offered later / dropped, another quest came or its Sim did not / refused by the game at the later offer. The first two also count a next step whose own requirements are not met |
| `powercellroom` | on | 121630-121632: quests cancelled over a missing place (off) / starts with a place missing (on) / errors |

## What happens

- **A quest whose giver or target is gone.** On arrival `AddOpportunityFromTravel` notes it, and the next `UpdateOpportunities` calls `OnTargetDeleted`: the notice "cannot be completed". Every other end of a quest also calls `OpportunityHistory.RemoveCurrentOpportunity`, this one does not. So the quest is back in the panel in the next world, the same notice comes at every later arrival, and `CheckRepeatOpportunity` keeps a quest given once per household closed for the others. It ends when the player cancels it or a new quest takes its slot.
- **A next step that is never offered.** `UpdateOpportunities` ends a finished step first and offers the next one after that. `AddOpportunityNow` returns at once when it should ask the player and no window may open: a trip is ordered (`TravelUtil.PlayerMadeTravelRequest`), a video is recorded, a save runs, build or buy mode is open. Nobody looks at that answer.
- **Helping the Time Traveler.** `SetUpOpportunityState` places 10 power cells and cancels the quest when one finds no place, but the loop goes on. The cells placed after that stay, and only a Sim with the quest may pick them up. The quest needs 5.

## The fix

- `questgonefinal`: the entry leaves the history before the game's notice. Only when the one that the game missed belongs to this world and is still not found when looked up again. `AddOpportunityFromTravel` stops at a missing giver, before it looks for the target, so the target is judged only when the giver was not the reason. The entry stays when the missing one is a Sim who is alive, also one who lives in another world now (the game then only has a `MiniSimDescription`; it finds none when that world is not installed, and the Sim counts as gone; so does one whose note names this very world, as after a move out in Edit Town, or has no name). It also stays when it could be a Sim but no number was stored: without a number only a building or a lot counts as gone. `vacimportfix` (in main) refreshes the numbers of such a quest; its wait for a Sim who is not in the world yet, and `questsimspawn`, are in open PRs. Without them such a quest does come this far, and this rule keeps it. A quest with a building as target and a hand-in choice there also needs `oppgone` (docs/12599, PR #2256) to end after one message: with that building missing, or not looked up because the giver is gone, the game's clean-up throws and the notice comes again at every update of that Sim until the game is left.
- `questchainwait`: the next step is kept and the game's own offer runs at the first update that may open a window. The finished step is not held back: `StoreOpportunityForTravel` does not store that its last part was done, and a passed time limit fails the quest on arrival, so holding it back could lose it together with its reward. A next step that waits when a trip starts is offered at home after it. One that was finished on a trip is offered at home only when it asks for no world and needs neither the giver nor the target of that step; otherwise it waits until the family is in that world again. Giver and target are looked up again before every offer. If a needed one is not there within 24 sim hours, the step is dropped (our number). The window waits, so the frames around it hold no class of ours (docs/51 section 873).
- `powercellroom`: all cells are tried first. The quest starts with at least `kNumPowerCellsToFixTimePortal` of them. With fewer, also after an error while placing, the game's own cancel runs once and takes them away.

## Not covered

- A next step that waits is kept in memory only. Saving and leaving the game before it is offered loses it, as before. That also goes for one that waits for another trip to the same world.
- A quest whose missing giver or target is an object of another kind (no Sim, building or lot) stays in the list, as before.
- Steps with a chance below 100% (`CompletionWinChance`): whether they have a next step is rolled inside the game's code and can't be seen from outside.
- `powercellroom` shows no message when the quest can't start, the game has none for it.

## Test

`questgonefinal-force`, `questchainwait-force` and `powercellroom-force`, each in one step, with everything put back. For `questchainwait` the requirements of the next step (skill, career, steps before) are set aside during the check, because no Sim of a new game meets them. The rewards of the finished step are set aside too, so the check gives nothing. No trip is made: that a next step waits through a real trip is not tested.

## Result (2026-12-31, runs solo-2377a and solo-2377d)

Sunset Valley, simler90's core installed. No errors counted.

| Switch | Case | Off | On |
|---|---|---|---|
| `questgonefinal` | The giver of a quest taken along does not exist any more | Still in the list, closed for the rest of the family | Gone from the list, open for the family |
| `questgonefinal` | The giver was taken out of this world | Still in the list | Gone from the list |
| `questgonefinal` | The giver is alive (with a target, without one, or living in France) | Stays | Stays |
| `questchainwait` | A step is finished while a trip is ordered, then the order is taken back | The next step is never offered | It is offered |
| `powercellroom` | Every power cell finds a place | Quest runs, 10 cells | The same |
| `powercellroom` | One finds none | Quest cancelled, 7 cells stay | Quest runs with 9 cells |
| `powercellroom` | Seven find none | Quest cancelled, 2 cells stay | Quest does not start, no cells stay |

Forced: no real trip was made. For `questchainwait` the requirements of the next step and the rewards of the finished one were set aside, because no Sim of a new game meets them. Not seen in a natural run.
