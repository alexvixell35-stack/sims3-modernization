# 12539. The turn at the gift pile, and letters of the dead (2026-12-26)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/GiftLetter.cs`, rules in `GiftLetterCore.cs` (offline check `tools/selftest/giftletter`). A swap is installed, with an original stub, only when its switch is on at load. For all Sims. No tuning value changes, nothing is saved. All code claims are [verified, decompiled] unless marked otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `giftpileorder` | on | 120491 / 120492 / 120493 | a Sim who cancels his turn at the gift pile no longer sends the round back to the start |
| `letterdeadreply` | on | 120494 / 120495 / 120496 | no reply to a love letter from a Sim who died in the meantime |

120497-120520 are spare.

## giftpileorder

- Cause: when the Sim whose turn it is cancels, `GetGift.Cleanup` calls `RemoveSim` and then `OpenNextGift`. The second looks him up in the list the first has just taken him from. He is not found, and EA starts again at the first Sim.
- The player sees: the first ones open a second present, and the last ones may get none (there is one present per Sim).
- Fix: before EA's `RemoveSim`, the turn goes back to the Sim before him. EA's own pick then finds the next one. When he was the first, nobody has the turn and EA starts at the first one left, who is the next. When he is the only one, nothing changes.
- With `giftpileempty` (docs/2045): that switch hooks `OpenNextGift` and handles the empty list. It reads the Sim whose turn it was, so the last Sim to leave stays noted.
- Not measured: how often a Sim cancels on his turn in play.

## letterdeadreply

- Cause: the reply comes 1 to 2 days after the letter was sent. EA tests only at sending whether the other Sim is dead. One who died in between still accepts or refuses, and the liking changes by 10.
- No other EA code takes such a letter away: outside `LoveLetter.cs`, only the mailbox, the attraction controller and the lifeguard career name the class (search over all decompiled game code). The death code does not.
- Fix: when a reply is taken from the mailbox and its writer is dead, there is no message and no change of liking. EA destroys the letter as usual.
- A playable ghost still answers, also when he has no body at the moment: a dead Sim who lives in a home of his own counts as alive.
- `mailgonesender` (docs/12201, PR #1874) hooks the same method for a writer who no longer exists. This switch leaves that case alone. Both hooks stack through their original stubs, in either order.

## In-game test

Repros `giftpileorder-force` and `letterdeadreply-force` (Baseline-BP-Spring, both arms in one load), queues `force-<switch>-1226`. Each arm sets up, calls EA's own methods and reads in one command.

- `giftpileorder_force`: four townspeople are ready at a gift pile made for the test, and the third one cancels on his turn. Off: guest 1 is next. On: guest 4.
- `letterdeadreply_force`: a dead person and a grave are made for the test, and the active Sim takes this person's reply. Off: liking -10. On: 0. No Sim of the town dies.
