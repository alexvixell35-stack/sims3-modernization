# 2055. Script questions about objects and Sims answered from lists

Status: two modules of `ts3native`, both on by default, each with a runtime switch for `--ab`.

## 1. What is slow

A script asks the game for "all objects of type T", "all of type T on this lot" or "all Sims within r metres of here". The game answers by
looking at everything. `Queries.GetObjects<T>()` tests every script object of the world: 27,548 on Icopolis, about 4 ms a call, 8 times a
second at ultra. The lot form tests the 2,255 objects of the world lot, 130 times a second. The range question walks the shape tree, which
keeps 78,000 shapes in linked lists and loads each one to test its type, a cache miss each. A 10 m question looks at 961 shapes on average, and
only 142 of the shapes are Sims.

## 2. How each module answers

- `typeindex.cpp` `[TypeIndex]` keeps a list of objects per class. It follows the script host's inserts and erases, so the list is always the
  host's map as it is now. The three questions (all of type, all of type on a lot, count of type) read the list. Same objects, same order.
- `simrange.cpp` `[SimRange]` keeps a list of the shapes of Sims and vehicles, filled where the realm adds a shape and emptied where it removes
  one. A question for only these types is answered from the list with the game's own test: enabled bit, and the distance from the feet or the head.
  Every other question still goes to the tree. The Sims are the same, in the order of the list.

Both leave the game's walk in place for any case they cannot answer (index not ready, unknown class, a route worker asking).

## 3. Proof with Check=N

With `Check=N` in the ini section, every Nth question is also answered by the game's own walk and the two answers are compared. For
`[TypeIndex]` a difference turns the index off for the session and the log says so ("type index:"). For `[SimRange]` the log counts Sims that
were left out ("sim range:"). `Check=0` is the default: no extra work.

## 4. Measured

Icopolis, about 119 active Sims, ultra speed, moving camera. Times are per question, from the modules' own log lines.

| Question | Game | List |
|---|---|---|
| All objects of type T in the world | 4 to 5 ms | 0.04 ms |
| All objects of type T on a lot | 48 us | 24 us |
| Sims within r metres | 31 us | 3 us |

- Compared answers: 40,213 of `[TypeIndex]` in 28 minutes and 57,197 of `[SimRange]` in 28 minutes, none wrong.
- `typeindex` switched on and off every 3 minutes, together with the collector's `FinishTries`: script time per sim pass 17.8 ms off and
  16.4 ms on, 6 % more passes a second. The two shares were not measured apart.
- 572,000 range questions took 1.7 s in 28 minutes. At the tree's 31 us each they would have taken 17.7 s.

## 5. Not covered

- Questions for other object types in the shape tree (only Sims and vehicles are listed).
- The order of the answer in `[SimRange]`: it is the list's, not the tree's.
