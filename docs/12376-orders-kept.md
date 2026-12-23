# 12376. Things around the Sim leave the player's orders alone (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/OrdersKept.cs`; the dog's part is in the hook of `soakedpetselfreact` (`EpBatch5bLogic.cs`). The swaps always go in; the switches are read at each call. No tuning value changes. All code claims are [verified, decompiled] unless marked otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `dogshakequeue` | on | 118791 / 118792 / 118793 | a shaking wet dog, a splashing horse at the trough and an ordinary ghost make nobody drop orders, running or waiting |
| `petwatchyield` | on | 118794 / 118795 / 118796 | a Sim who stops by himself to watch a pet makes way for a click |
| `videowatchnext` | on | 118797 / 118798 / 118799 | watching a phone video doesn't go in front of a waiting order |
| `rockyield` | on | 118800 / 118801 / 118802 | rocking on by himself makes way for a click |

118803-118830 are spare.

## dogshakequeue

- Cause: the reaction has rank High and is added at the END of the queue. EA's queue then cancels everything of lower rank before it: the running order and all waiting ones.
- Fix: a Sim with an order (not autonomous, rank UserDirected) running or waiting is left out and doesn't react. Everybody else reacts as in EA's game.
- "Order" is what EA's flags say, so an order that EA itself gave a Sim with these flags counts as well, for townies too. A visitor who talks with the player's Sim on an order keeps talking.
- Ghosts: only the ordinary ghost's reaction. A Sim who was left out is not noted as "has reacted" and still reacts when he meets the ghost again without an order. A coward reacts as before, his fright is his trait. What gets smaller: a busy Sim shows no reaction to a ghost and gets no "ghost story" topic from it.
- `soakedpetselfreact` keeps its own switch. With both off EA's body runs. The released hook body stays as `RunHook_v036` (docs/1021).

The same pattern elsewhere, left as it is:

| Place | Why |
|---|---|
| `FlamingBag` (pets), `AgeUp` (pets at a birthday) | same fault, rare; not built |
| `AgeUp` (people), `BarBrawlSituation`, `UFOInvasionSituation`, `GhostHunter.OnPanicStart` | a big event or the job itself; the UFO cancels everything on purpose |
| `Pregnancy.StartReaction`, burglar, fire, death | real emergencies |
| `Sim.CheckDoReactToHuman` (Servos afraid of people) | a trait |
| `TeppanyakiGrill`, `ChocolateFountain` (Store) | only Sims who stand idle react |
| `DancerServiceSituation` | EA already lowers the rank for the player's Sims |

## petwatchyield

- Cause: the watch is pushed with the rank of a click, so a click of equal rank waits until it ends (20 to 30 minutes, shipped).
- Fix: when the watch starts, EA's own `LowerPriority()`, as in the hot tub and at the stereo. A click then replaces it. "Watch" chosen at the cat gym is the rest of an order (a continuation) and stays.
- Not claimed: that a playing cat breaks off a player's order. It doesn't. The start of a watch, which can break off a Sim's own meal, is not changed.
- Another reaction with the rank of a click can now end the watch, too. At the cat gym the short walk there still has the old rank.

## videowatchnext

- Cause: `AddNext`, where EA's neighbours use `AddNextIfPossible`. Fix: EA's rule of `AddNextIfPossible` is asked first. A Sim with nothing or only an own idea waiting watches as before; a running order is not touched in either case.

## rockyield

- Cause: when the queue is empty EA tosses a coin, and rocking on is pushed with the rank of a click. Fix: `LowerPriority()` on that one instance. Rocking the player orders is not pushed there and stays.

## Repros

Queue `orderskept-1223`. Expected: off `verdict: BROKEN`, on `verdict: FIXED`, errors 0. Townies stand in for the player's Sims, test orders with the flags of a click for clicks.

- `dogshakequeue-force`: a real shake of a made dog. `dogshakeghost-force`: EA's callback, with a townie who is a ghost for seconds. Control in both: a Sim with only an own idea loses it to the reaction. The horse trough has no repro; it asks the same question.
- `petwatchyield-force`: the base watch without a pet and without an end. Control: a watch that is a continuation keeps the click waiting.
- `videowatchnext-force`: EA's method for one phone owner; nobody watches a real video. Control: a Sim with only an own idea waiting watches.
- `rockyield-force`: the posture's own step, nobody sits in the chair. Control: ordered rocking stays.
