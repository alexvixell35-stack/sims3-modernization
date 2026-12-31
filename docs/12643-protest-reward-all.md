# 12643. A won protest does not reward the whole household (2026-12-31)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/ProtestRewardAll.cs`, check in `ProtestRewardAllChecks.cs`. No tuning file changes, nothing new in a save. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `protestrewardall` | on | 121182-121184: members left out (off) / moodlets given (on) / errors |

A won protest for happiness, skills or university grades gives everyone in the active household a moodlet. The three methods of `ImprovedProtestSituation.ProtestOutcomeVictory` (`GiveLifetimeHappiness`, `AffectSkills`, `AffectAcademics`) use `CreatedSim` without a test. A member at boarding school is in the household but has no body, so the loop throws there and everybody after him in the list gets nothing.

What else the exception skips: nothing in the protest. The reward is the last step of the state, and the alarm that ends the celebration is set before it. Only a script error is left.

The fix: when a member has no body, EA's method still runs once, so its message appears once. Its exception ends in the hook, and the members after him get the same moodlet with the same origin. The absent member gets none. When everybody has a body, EA's method runs alone.

The raise reward is not touched: it reads the job from the description and needs no body. `QueueOrders.cs` (another PR) hooks `Init` of the same state; these are other methods.

## Looked at and left out: a borrowed horse on a group trip

`GoHereWithSituation.IsValidChildAndCarrier` accepts a horse and rider only from one household, so the rider of a borrowed horse is told to dismount at the start of the trip. The loan itself is meant to go on in a group (`BorrowHorseSituation.OnAddedToGroupingSituation`).

Accepting the loan there is not enough. The same method also wants the partner in the list of travellers. For a group that list is the group's members, and a pet cannot be one (`GroupingSituation.CanStartGroupingSituation`). So for the rider the horse is never in the list, and he is told to dismount also from a horse of his own household. A fix has to bring the horse into the trip as well.

## Test

`protestrewardall-force`, needs University Life. EA's three methods run on the active household, first with everybody at home, then with a new member without a body put first in the list for the length of one call. The victory state has no organizer, so the test shows no message.
