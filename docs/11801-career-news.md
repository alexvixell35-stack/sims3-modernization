# 11801. Promotions out of the world and news about strangers (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/CareerNews.cs`, checks in `CareerNewsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**A correction to the lead about elder ghosts.** It said that a ghost without a grave in this world ends in a script error every day. The IL has a null test for the grave: nothing happens, and he simply stays until his grave is there. Only the message without a test is left.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `raidnotice` | on | 105030 / 105031 / 105032 | a promotion whose reward needs the Sim in the world goes on without him, and "may now raid criminals" is told for the player's Sims only |
| `strangernotes` | on | 105033 / 105034 / 105035 | "his time has come" and "found a falling meteor" are told for the player's Sims only |
| `swdaycareempty` | on | 105036 / 105037 / 105038 | the social worker leaves a day care when there is nobody to scold and nobody to take |

105039-105059 are spare.

## raidnotice

- Cause: the reward of Special Agent level 10 shows a notice with no test whose Sim it is, and takes the id of the Sim in the world without a test. The reward comes before the new level is set.
- When: Any townie who reaches that level: the player is told about a stranger. If the townie is not in the world, the promotion ends in a script error: he stays at level 9, has the promotion bonus already, and gets it again at each new try. Journalist, film and sports agent rewards fail in the same way.
- Fix: for an agent who is not one of the player's Sims the right to raid is set and no notice is shown. The player's own Sims run EA's method unchanged. For a Sim out of the world: a reward that is only a topic for a conversation is left out; a reward object (film and sports agent) goes into the family inventory, where EA puts it when the pockets are full; the award is listed for pick-up. The promotion then goes on by EA's own rule.
- Repair (1 Jan 2027, proven in game, run solo-1867r): the change of level itself failed too for a Sim out of the world in music (rock from level 7, symphonic from level 9) and pro sports (from level 8), because the topic for conversations and the rocker trait were asked of the missing body. At night that error also ended the other town events still to come. Now the level is set as in EA's basic method, the rocker trait is given at once, and the topic when the Sim next gets a body. That last part is kept until the game is closed, also over a trip to another world or the loading of a save, but not in the save itself. Hooks: `Music.SetLevel`, `ProSports.SetLevel`; check word `stage`.

## strangernotes

- Cause: both messages have no test whose Sim it is.
- When: A playable elder ghost of another family goes back to his grave; a guest or passer-by finds a meteor at a telescope.
- Fix: the message is shown for a selectable Sim only. The meteor lies there and the ghost goes back to his grave as before.

## swdaycareempty

- Cause: she reads the first Sim to take when there is no adult to scold. With a complaint about the day care only, that list is empty and the visit ends in a script error.
- When: A day care whose owner is not in the world at that moment: she stays on the lot, and the day care is not suspended.
- Fix: only that error is caught, and only when the list is empty: the day care is suspended and she leaves, as the last lines of EA's method do for a complaint without children to take.

## Overlap

- `butlerweeklyactive` (branch fix/services-1214) already covers the butler's weekly pay message. Nothing here.
- `jobbits1222` hooks `Business.GivePromotionRewardObjects`; this branch does not.
- `socialteen`, `takenaging` and `daycaresocialnull` work on other methods of the same situation.
- simler90's core mod changes none of the hooked methods. In `AgingManager` it replaces `DayPassedCallback`, `AgeVacationWorldSims` and the mini-Sim test, in the social worker's situation `WaitToRoute.Init`, `DeleteSims` and `MoveSimDescriptionToNewHousehold`.

## Looked at and left alone

- A maid or repairman who finishes while another household is played is not paid. EA tests for the active household on purpose (`ServiceSituation.ChargeForService`), and no EA text says otherwise. Not changed.
- `Science` (harvest rewards) hands the Sim to a helper that tests for null: right. `Military` and `Criminal`: right.
- The police reward "impressive story" at level 8 is covered by the same switch.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
