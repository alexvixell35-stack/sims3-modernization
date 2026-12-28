# 12582. Memories: seeing a Sim, the heartbeat and rabbit holes ask first too (2026-12-28)

Status: proven in game 2026-12-28 (forced run solo-2221a). Source `mods/ts3fixes/src/MemoryFirst.cs`, check in `MemoryMoreChecks.cs`. No tuning file changes, nothing new in a save.
Code claims are [verified, decompiled] unless marked. Builds on `memoryfirst` (docs/12579). Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `memoryfirstmore` | on | 120701 would / 120702 fixed / 120703 errors / 120704 compared / 120705 differed / 120706 rows / 120707 rows left out / 120708 no row left / 120709 lists made / 120710 rows without a rule |

## Cause

`LifeEventManager.ProcessLifeEvent(Event)` asks every memory of an event's type, for every Sim in town. In the forced run of docs/12579 (Bridgeport, about 90 s of play) the next three after socials and lot changes were:

| Event | Times | us each | Memories |
|---|---|---|---|
| `kSimHeartbeat` | 3442 | 275 | 9: money, chess, martial arts, bartending, celebrity, three kinds of nightlife lot |
| `kEnteredRabbithole` | 83 | 5167 | 1: "Go shopping", whose check function first looks for a shop in the whole town |
| `kSawSim` | 2008 | 209 | 8: ghost (two), mummy, wild horse, deer, unicorn, panicked horse, foal |

For nearly every one of these events no memory can match.

## Fix

The method of docs/12579: each memory's own condition is asked first and only the memories that can match are given to EA's method. The condition is the same as the one in EA's feedback function or a wider one ("is a horse" for "is a wild horse"), so EA's code still decides. A row with other functions than the ones read stays in. Every 64th shortened event also runs the rows left out; one memory from them ends the shortcut for the session.

## Test

`memoryfirstmore-force`: EA's own answer for each memory against the short list. The seen Sim counts as deer, horse, foal, unicorn, mummy and ghost for the question only; the asking Sim gets the skills, ranks and money and is asked on every lot; every rabbit hole in town is entered. The shopping interaction itself is not run. Then 90 s of play with the counters.

Run solo-2221a (Bridgeport):

| | questions | EA says yes | missed |
|---|---|---|---|
| saw a Sim (8 kinds of seen Sim) | 64 | 6, for 6 of 8 memories | 0 |
| heartbeat (83 lots, all skills, ranks and the money) | 774 | 261, for 6 of 9 memories | 0 |
| entered a rabbit hole (29) | 29 | 0 of 1 | 0 |

Never answered yes by EA in the test, so only their rule was read: panicked horse, wild horse, "Go shopping" (needs the shopping interaction) and three of the heartbeat.

90 s of play per arm, one run each:

| Event | off: times, us each | on: times, us each |
|---|---|---|
| `kSimHeartbeat` | 3175, 330 | 3140, 66 |
| `kSawSim` | 1556, 239 | 1134, 32 |
| `kEnteredRabbithole` | 81, 5882 | 36, 32 |
| all three | 1.90 s | 0.25 s |

147 comparisons, 0 differed, errors 0.
