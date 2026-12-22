# 11702. The stadium and the game tables (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/StadiumAndTables.cs`, checks in `StadiumAndTablesChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

In juice pong the names of the clips could not be read back from the game data, so "x wins" is taken as "the one who is x now wins": that is how table tennis in the same file does it, and it is the only reading in which EA's own order is right for a throw of the host. To be looked at in the first run.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `campusgame` | on | 104120 / 104121 / 104122 | at University the stadium opens for the campus games, not on the days of the professionals |
| `campussound` | on | 104123 / 104124 / 104125 | the noise of a campus game ends with the game |
| `concertopen` | on | 104126 / 104127 / 104128 | on a concert day the stadium counts as open in the evening, not from 10:00 to 10:00 of the next day |
| `juicepongwin` | on | 104129 / 104130 / 104131 | juice pong: the winner celebrates, whoever threw last |
| `arcadetablefx` | on | 104132 / 104133 / 104134 | the arcade table shows "win" for a win and "lose" for a loss |
| `arcadetabletime` | on | 104135 / 104136 / 104137 | two players at the arcade table play as long as one |
| `poolblocked` | on | 104138 / 104139 / 104140 | a pool player who cannot reach the ball three times ends the game |
| `poolrefused` | on | 104141 / 104142 / 104143 | nobody waits for a pool player who never comes |

104144-104179 are spare.

## campusgame

- Cause: lights, boards and score follow the campus games, but "Attend Game", concerts, classes and "is it open" ask for the days and hours of the professional league. "Go and watch" is also offered twice to the neighbours.
- When: Shipped: professionals Sunday and Wednesday at 15:00 (`ProSports`), campus Monday to Friday at 18:00 (`PlayCollegiateSport`), three hours each. At University the lights go on, the crowd cheers and the doors stay shut. On Sunday they open for a game of 0:0 that nobody plays.
- Fix: At University, for the length of one question, the four values of the professional league (days, start, kick-off, length) are the four that EA has for the campus games under the same names; nothing in between waits, and they are put back in the same call. No number is new. It covers "Attend Game" alone and in a group, its progress bar and name, concerts, classes, "is a game on" and "is it open". Of the two equal offers "go and watch" one is taken away when the stadium is set up. In all other worlds nothing changes.

## campussound

- Cause: the training starts the crowd of the stadium and at the end stops two sounds of its own, which nobody ever started.
- When: Your student plays soccer in the morning: the crowd roars until the next game day, five minutes before 21:00, or until the game is loaded again.
- Fix: When the player's Sim has left the pitch, no game of the day is running and no other Sim of the player practises, EA's own `EndGameSounds` runs.

## concertopen

- Cause: whether there is a concert is thrown at 10:00, and from then until the next throw the answer to "is it open" is yes. The hour that the question gives along is not looked at; for games it is.
- When: Friday and Saturday (EA's days in the code): the town keeps sending Sims to a closed stadium, at night too. The answer is used by the plan for where the neighbours go (`IsShowing` in its data).
- Fix: For the concert of the town the hour that is asked for must lie in EA's own hours for open doors (`DoorsOpen`: 17:00 to 21:00 with the shipped 17, 6 hours, 120 minutes). A concert of the player and games stay as they are.

## juicepongwin

- Cause: after each throw the two change the roles x and y. The end picks "x wins" for six points of the guest and "y wins" for six of the host, which is right only when the host threw last.
- When: Half of all games: the guest hits or misses the deciding ball and the loser jumps for joy. (The lead said "after a miss"; the hit of the guest is wrong too.)
- Fix: Between the last throw and the exit the two scores are changed over when the guest threw last, so that EA's rule picks the winner. The scores are not used for anything else after that.

## arcadetablefx

- Cause: the names of the two effects are swapped where the table uses them. The upright machine uses the right one; the Candy machine has its two names swapped in itself and is not touched.
- When: Every game at the three tables of Late Night.
- Fix: For "win" and "lose" EA's steps run with the right effect. Title and play are EA's own.

## arcadetabletime

- Cause: both players add the passed time to the one clock of the table.
- When: A game for two is over after half of the time that was drawn for it.
- Fix: With both seats taken each player adds half of the passed time.

## poolblocked

- Cause: after three tries the table sets the count back to zero and answers "no", and the player's loop does not read the answer.
- When: A wall or a chair is too close to one side of the table: the player walks up, shakes his head and tries again until somebody cancels it. The other one waits.
- Fix: When the table has counted to three and answers "no", the shooter's game ends with "finished". The others leave by EA's own rule "the shooter is gone". A player who reaches the ball at the second or third try plays on.

## poolrefused

- Cause: the invitation is put into the guest's queue and only then is he written down as expected. When his queue drops it at once for something more important, or refuses it, he is expected for ever.
- When: A Sim who plays pool by his own choice invites one who is busy with an order: he takes the cue and stands at the table, "waiting for the others".
- Fix: After the invitation every expected guest who has no game at this table in his queue is taken off the list by the same method that EA uses for one who cancels before he has begun.

## Overlap

- simler90's core mod changes `Stadium.PlayerWinPercentage` only (docs/data/mod-method-diff.csv). It is not hooked here. All hooks run the installed body.
- `pingpongopponent` (on `main`, on) already keeps babies, toddlers, children and pets out of both games when a Sim picks by himself, so that part of the lead needs nothing. `juicepongslave` (own branch) frees the table after a broken-off game: another method.
- #1752 (pool odds, trampoline) does not touch `DoAction` or the invitation.
- `FinishLinkedInteraction` is shared by many actions; the hook looks at the class first and passes everything else on.

## Looked at and left alone

- **The guest's throws use the skill of the host** (shipped bonus 0 to 0.6): true, but the number is read once at the start of a method of 250 lines, and it cannot be changed from outside without a copy of the whole method. Left, listed for later.
- The other stadium classes: `EquestrianCenter`, `ServoBotArena` ask their own days and hours; the combined buildings pass every question on to the stadium inside. Clean.
- `Theatre.IsOpenAt` ignores the hour too, but a show there is ended by an alarm, so the answer is right.
- The free tickets, the field trip and the Sim finder: see the answers to the questions in docs/11703.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
