# 12572. Townspeople's parties with a reason (2026-12-28)

Status: proven in game (2026-12-28, Sunset Valley, `reasonparty-force`: off 0 of 4, on 4 of 4, controls OK; 5 passes). Source `mods/ts3fixes/src/ReasonParty.cs`, check in `ReasonPartyChecks.cs`. No tuning file changes, nothing new in a save.
Code claims are [verified, decompiled] unless marked. Mutation run: skipped (small fix).

| Switch | Default | Counters (would / fixed / errors) |
|---|---|---|
| `reasonparty` | on | 120612 / 120613 / 120614 |

## Cause

`StoryProgression.Notifications` hears of a move into another house, a baby, a wedding and a promotion, and calls `ThrowParty` with an invitation of its own for each. The texts are in the game files. `ThrowParty(SimDescription, ...)` has an empty body, so these parties never happen. `HouseParty`, whose constructor takes such an invitation, asks no guests when its host is a townsperson, so filling the body in would not be enough.

EA later added town parties of its own (`NpcParty`): once a day a roll by weekday, any host, always the same text.

## Fix

The four listeners remember the newest reason of a townsperson the household knows (EA's own limit `kLTRMinToBeConsideredKnownNpcHost`). When EA's daily roll starts a town party, that Sim is the only candidate for the host; EA still tests the host and picks the guests. The card shows EA's text for the reason, and the wedding asks for formal wear.

- The number of parties stays EA's. No party is added.
- A bigger reason is not pushed aside by a smaller one: wedding, baby, new house, promotion.
- A reason is kept three days [our number]. If its host has too few guests, EA's own pick gives that day's party and the reason waits.
- One occasion gives one party (1 Jan 2027, proven in game, run solo-2206r). The reason is used up when that family gives any town party in the meantime, or when `friendparty` (docs/12382, a pull request of its own) has called about it, also when the call was declined. The other way round, a town party of that family also takes its occasions off the waiting list of `friendparty`, so no call about the same wedding follows the card. It is dropped when the couple is no longer married, or the promoted Sim has lost the job or the level. Before, the same wedding could bring a phone call and an invitation card, and a card could invite to the wedding of a divorced couple.
- A baby's party is given by a parent in the same household.
- Reasons are kept in memory only. After a load a waiting reason is gone, and a planned party shows EA's ordinary text.
- EA's wedding text says "I'm getting married soon", although EA sends it after the wedding. It is EA's text and stays.

## Test

`reasonparty-force`: for each reason EA's listener gets the news about a townsperson the selected Sim knows, EA's `StartNpcParty` runs, the host and the text of the card are read, and the party is ended. Control: the same news about strangers. Step `twice` (1 Jan 2027, proven in game, run solo-2206r): the same occasion after the family's own party, after its phone call, without a marriage and with the promotion lost must give EA's ordinary party; a party of another family must leave the reason alone. With `friendparty` installed the step also puts a wedding on its waiting list: the other family's party must leave it there, the own party must drop it. Without `friendparty` the line says so and this part is not tested. The first test took the selected Sim as the guest; in 3 of 5 runs that was a household member EA never invites (child or roommate) and the run failed. The test now takes a member EA would ask: 3 of 3 passed. The card is not opened and no party is played.
