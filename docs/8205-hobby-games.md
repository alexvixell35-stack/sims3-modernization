# 8205. Chess, bowling, tattoos and murals (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/HobbyGames.cs`, checks in `HobbyGamesChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `chessrankstale` | on | 69130 / 69131 / 69132 | a ranked chess challenge that never happened does not count for the next two players at the table |
| `bowlingturn` | on | 69133 / 69134 / 69135 | a bowler who has thrown all his frames gets no further turn |
| `tattoolate` | on | 69136 / 69137 / 69138 | a tattoo or its removal that was cut off does not go on by alarm |
| `muralstartover` | on | 69139 / 69140 / 69141 | "Start Over" on a mural cleans in the tuned share of the time |

69142-69159 are spare.

## chessrankstale

- Cause: Challenge for Rank marks the table and stores both Sims before anyone sits down; the end of any two-player game reads the mark and never compares the players, and no reset clears it.
- When: If the opponent never comes and the challenger wins alone, the mark stays. The next two Sims to finish a game there decide a ranked match they do not play: the stored challenger gets the win, the rank and the notice, or the loss.
- Fix: at the end of a game the two players are compared with the two stored Sims. If they are others, EA ends the game as a normal one. The mark is cleared, unless both challenged Sims have an action at this table waiting: then their match comes next and keeps its mark. Old marks in saves are cleared the same way.

## bowlingturn

- Cause: StopBowling gives the turn to the first name in the list, without asking whether that bowler has frames left.
- When: Two players, five frames: one has thrown all five, the other quits before his last throw. The first throws a sixth ball and runs past his score list: script error, reset, no score.
- Fix: a bowler who is done and is asked whether it is his turn passes it to the next one in the list who has frames left. If there is none, all get EA's own "finished", as after a normal last throw, and see their scores.

## tattoolate

- Cause: the alarms "Display CAS" and "Remove Tattoos" sit on the chair; the Cleanup of the tattooist does not take them off.
- When: When only the tattooist is reset, the alarm still fires: the tattoo screen opens and the money goes for a tattoo nobody is making, or it throws because the partner is gone.
- Fix: the alarm does nothing when its action is no longer the running action of its Sim. No screen, no money, no error.

## muralstartover

- Cause: kStartOverReducedMultiplyer shortens only the moment the picture changes; the loop ends at the full kDurationCleanup.
- When: The tuned 0.5 for starting over is read and half used, so the Sim goes on wiping a clean wall.
- Fix: the loop also ends when the tuned share of the full time is over. Cleaning a wall for good keeps its full time.

## Overlap

- `bowlingturn` swaps `BowlingLane.IsSimsTurn`; `bowlinglane` swaps four other methods of the same classes. They work together: `bowlinglane` drops bowlers who are gone, this one skips bowlers who are done.
- simler90's core mod changes `TattooChair.DisplayCAS` (docs/data/mod-method-diff.csv), which `OnDisplayCas` calls; `tattoolate` decides before that call and does not touch it. The table lists none of the methods swapped here.

## Looked at and left alone

- Chess games EA never ends: #847. The start wait of the bowling lane and joining bowlers: `bowlinglane` (docs/559), which stays as it is.
- A second Sim queued at a mural: #1673.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
