# 8606. Pool, trampoline, and the pension of active careers (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/ShowRest.cs`, checks in `ShowRestChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `poolodds` | on | 73180 / 73181 / 73182 | the pool skill decides who is likely to win, not who came to the table first |
| `pooljoin` | on | 73183 / 73184 / 73185 | a Sim who never got to the pool table does not end the game of the others |
| `trampolinelevel` | on | 73186 / 73187 / 73188 | finished turns on the trampoline no longer listen to the skill |
| `pensiontravel` | on | 73189 / 73190 / 73191 | a trip keeps the earnings that the pension of an active career is made of |

73192-73209 are spare.

## poolodds

- Cause: at the start of a game the skill points of both teams are added up and a roll over the sum is made, but its result is thrown away. The first team always gets one of the games in which the first team wins; the list with the other games is never used.
- When: Whoever gets to the table first wins every game of pool, and so do the Sims on that side. The skill plays no part, and the challenge for won games is a matter of walking.
- Fix: the roll EA makes over the skill points of both teams is used: if it falls to the second team, one of EA's own games in which that team wins is played. Two beginners without any points have even chances. Playing alone stays as it is.

## pooljoin

- Cause: an order to play that never began reports in its Cleanup that a player has left, and that ends a running game for everybody.
- When: Three Sims play, a fourth one wants to join and cannot get to the table, or the order is cancelled on the way: the game of the other three ends without a winner.
- Fix: a Sim who is not among the players leaves without ending a running game. When a player leaves, the game ends as before.

## trampolinelevel

- Cause: every turn on the trampoline, and every jump across it on the way to somewhere else, adds a listener to the skill of the Sim and never takes it off.
- When: The list grows with every turn and is kept with the finished actions. At the next level all of them are called and set the parameters of animations that ended long ago; if one of them fails, EA's own steps for the new level are lost.
- Fix: Cleanup takes the listener of this turn off the skill.

## pensiontravel

- Cause: the pension of an active career is a share of all that was earned in it, and a trip writes neither that sum nor the day the Sim retired. The age at which the job was started is written, but on the way back something else is stored in its place.
- When: A firefighter, stylist, singer or other Sim of an active career goes on holiday: afterwards the pension counts only what is earned from then on, and a Sim who has retired already gets nothing any more.
- Fix: the sum of the earnings and the day of leaving the career travel along under keys of their own, and the age at the start of the job is read into its own field. A Sim who lost the sum on an earlier trip does not get it back; it is stored nowhere.

## Overlap

- docs/data/mod-method-diff.csv lists none of the methods swapped here for simler90's core mod.
- `gigtravelkeep` (branch fix/showgigs1222) swaps the export of `PerformanceCareer`, this one the export of its base class; both call the original.
- `skillcbclone` cleans the listeners that EA registers by name; the trampoline adds its listener in another way and is not in that list. `queuedcleanup1222` fixes the `pooljoin` shape for CPR, competitions, hot tubs and others.
- `jazzparamremap` lets a failed pool trick for tips look failed.

## Looked at and left alone

- Ping pong: the tuned numbers for "a bit juiced" and "super juiced" look swapped. They are EA's tuning, so they stay. In juice pong the wrong Sim cheers when the guest threw last: only the animation; it would need a copy of EA's whole action.
- Dance floors and the vending machine: nothing found. Moodlets after a show: the three tables fit the five results.
- Big show door, SimFest schedule and proprietor role: nothing new.
- Wishes for gigs: the venue tests fit the jobs. The counters of the lifetime wishes were not traced.
- SimPort: a Sim who is away can be called back from the household panel without a login, and all other steps need EA's service. Nothing to fix offline.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
