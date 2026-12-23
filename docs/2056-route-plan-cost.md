# 2056. Route plan cost: two slow steps of a plan

Status: `[RouteSpeed] PlanFast`, one module of `ts3native` (`planfast.cpp`), on by default, with a runtime switch for `--ab`.
`ClassMemo` and `OpenHint` of the same section (`cellspeed.cpp`) are described in docs/669 and are on by default too.

## 1. What is wrong

A Sim that asks for a route waits for the plan. Two steps of the plan are slow without need: the clear of the search's cell table,
and the test of a segment against the polygons of the world search. In samples of the sim thread while it waited for an answer on
Icopolis (about 119 active Sims) they took 17 % and 5 % of the time. [measured]

## 2. Causes and fixes

| Step | Cause | Fix |
|---|---|---|
| Cell table clear (`0x61C020`, the start of every search) | For each cell the game drops the cell, its search node and the parent of that node. Each of the three is a cache miss, one after the other | The cells are walked in the same order, and the memory of the next ones is asked for ahead |
| Polygon edges (`0x67B190`, world search) | The segment is tested against every edge of every polygon | An edge whose box is away from the segment's box cannot cross it, so it is left out |

The same answers come out. Only the order of the reads and the number of tests change.

## 3. How the check proves it

- `PlanFastCheck=1` asks the game too: every 64th polygon set. A difference counts as `bad` and
  logs `plan fast: ...`. `bad` has to stay 0.
- `planfast-test.cpp` loads the game's own code from the exe and compares the clear and the polygon test with the
  game's functions on random input.
- `ts3native_planfast` holds the counters of both modes (`mode`), so `native_set planfast` flips the module in one run and the log line
  `plan fast: mode ...` shows time and counts of each side.

## 4. Measured

Icopolis, about 119 active Sims, ultra speed. The switches flipped every few minutes in one run. [measured]

| Step | Off | On |
|---|---|---|
| Cell table clear, a cell | 131 ns | 74 ns |
| Polygon set of the world search | 10.4 us | 5.0 us |
| `OpenHint`: nodes walked for an insert into the open list | 76 | 7.7 |
| `ClassMemo`: cell class recompute, share of an answer | 11.5 % | 3.5 % |

Answers compared with the game in one run: `PlanFast` about 175,000, `ClassMemo` 5.5 million, `OpenHint` 1.7 million; none was different.

Limits: the time the sim thread waits for routes fell from 521 to 417 ms a minute with `OpenHint` and `ClassMemo`, which is inside the
noise of that run. The gain is worker time, not a proven frame time gain. One world and one machine.

## 5. Not covered

- The search itself (cell A*, world A*) keeps the game's work.
- Lot edges (`0x631050`, after every footprint change on a lot, 7 % of the time in those samples). Asking for strips of tiles instead
  of single tiles gave the same answers, but took 18 us a tile where the game takes 10 us: too many strips hold something that blocks
  and are asked again in halves. That part is not in the module. [measured]
