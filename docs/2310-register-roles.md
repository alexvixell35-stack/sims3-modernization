# 2310. More paparazzi and other role Sims at each load with NRaas Register

Switch `registerroles`, on by default. Code: `mods/ts3fixes/src/RegisterRoles.cs`, and one test in `RoleNullPurge.cs`. Players with NRaas Register are affected.
The cause is our own fix `rolenullpurge`, not EA's code and not Register.

## What the player sees

The town fills with paparazzi (and, in the same way, role animals). Each load of a save that was made while the game was running can add one more.
They come on top of the number that the game wants, and nobody ends their role.

## Cause

1. NRaas Register runs the town's roles by itself. At a world load it puts a mark in place of EA's role lists: one entry, `LocationMerchant`, with
   no list. EA's own role task must fail on it at its first pass and stop. At the first clock tick Register puts the real lists back.
2. `rolenullpurge` removes role entries without a list, because a damaged save can have them. It took Register's mark for such damage.
3. EA's task then went on with empty lists. It saw no paparazzi and hired one. Register put the old lists back over it.
4. The new role Sim stood in no list. It was not counted and never ended. The next load added another one.

A save that was made while the game was paused does not show it: Register is then quicker than EA's task.

A second loss has the same source. If the player loads, stays paused and saves, the save holds the mark in place of the lists, and every role Sim of
the town is in no list.

## Fix

- `rolenullpurge` leaves Register's mark alone. It knows it by its content, by EA's role task still being valid, and by Register being loaded.
- EA's task ends at the mark, without an error. Without `rolenullpurge` it would fail there, as Register means it to. The first version let it wait until
  Register removed it. After that removal EA's pass went on by itself and threw "Attempting to yield in a non-yielding context" at its first pause.
- Once per load, role Sims that are in no list are put back, up to the number that the game wants. Any above that number lose the role. The Sims
  themselves stay in town. Household members of the player are left alone.

## Test

`registerroles-force`, Steam 1.67, NRaas Register and simler90's core loaded, Bridgeport. Each row is one save and one load.

| load | switch | role Sims in no list |
|---|---|---|
| start | | 0 |
| 1, saved while running | off | 1 paparazzo |
| 2, saved while running | off | 2 paparazzi |
| 3 | on | 0: one put back (the town was one short), one ended |
| 4, kept paused after the load | on | 39, as Register's mark stands in place of the lists |
| 5, a save made in that state | on | 0: all 39 back, same numbers per role as before |

Not tested: role animals, and a town that gathered extra role Sims over many weeks.
