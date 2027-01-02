# 12762. One look for a place (2027-01-02)

Status: proven in game 2027-01-02 (forced run multi-25a and multi-25f). Source `mods/ts3fixes/src/SearchOnce.cs`, check `SearchOnceChecks.cs`, and the end of `FgfSane` in `FglFamily.cs`. No tuning file changes, nothing new in a save. Mutation run: skipped.
The first is a side effect of our own switch `fglnsaneany` (docs/931), the second a fault of the game.

| Switch | Default | Counters |
|---|---|---|
| `fglnonce` | on | 125180-125184: fallbacks that repeat the outdoor search (off) / last stage asked alone (on) / errors / repeats answered from memory / engine searches inside such calls |
| `passoutonce` | on | 125190-125192: second looks from the same place (off) / spared (on) / errors |

## What happens

- **`fglnonce`**: `GlobalFunctions.FindGoodLocationNearby` asks the engine in stages: the same room, outdoors, the whole lot, and at last anywhere without conditions. From a garden with no free spot these are four searches, 15 to 35 ms each in the logs. With `fglnsaneany` we ran the stages but the last, then a search for a routable spot, and then the game's own code with "outdoors" and "anywhere", which searches outdoors once more. That is five. For a dog's hole with `dognospot` (#899) the call enters itself once more from inside, and both halves are repeated: seven, 0.22 s per dig in a natural run.
- **`passoutonce`**: `BuffExhausted.PassOut` has four tries to find room for the sleeping Sim. It walks a few metres only after the second, so tries 1 and 2 start from the same tile, and so do 3 and 4. In a natural run two stops of 0.6 s, again at the next alarm.

## The fix

- **`fglnonce`**: when the stages and the routable spot have failed, the game's last stage is asked alone, with the same start, no conditions, and the outdoor check if the caller asked for outdoors. For the length of one call each engine search that failed is remembered with all it was asked with. The same search again in that call is answered "no". The memory ends with the call and is not shared between tasks.
- **`passoutonce`**: a second look for the same collapse from the same point within a quarter of a sim-minute is answered "no". The Sim goes straight to the walk and looks again from there.

## Why the answer stays the same

Read in the code, not proven by a run:

- The outdoor search that is left out is the one that has just failed: same object, start, conditions and ignore list. `FglnScan` gives "nothing" only when no spot of any asked stage passed, and when it is not sure the game's own stages run.
- Nothing can move between the two: no script of another Sim runs inside the call, and the call places nothing.
- A search tries every allowed facing of a tile. Only which one it tries first is random. So a miss does not depend on chance, and of a spot only the facing does.
- If the start is on no lot, the game skips its outdoor stage, and the last stage is asked the same way.
- A spot that `fglnsaneany` finds still goes before the game's last stage, as since docs/931. That one differs from the game on purpose and is not changed here.

Not done: asking the search without conditions first, which would foresee most misses after one short search. It is the same answer only if no other placement test reads the conditions, and that has not been read in full. It also fails for starts below ground, for starts in a room when the rooms next to it are asked, and for conditions that allow more. The check counts how often it would have been wrong.

Not covered: starts on no lot are not in the check. The routable-spot search itself stays, so a call for "outdoors" and "anywhere" only still asks three instead of two.

## Test

`fglnonce-force` lets every spot be refused, so the engine walks the whole lot, and counts the searches of the game's code, of ours as before, and of ours now. `compare` runs with the switch on only. It asks up to 45 s of ordinary searches, shared equally between the home lot and five more, from gardens and rooms: a dog's hole, a two-person jig, a sleeping jig and an igloo; with and without "routable", on grass, and on carpet outdoors, where only the last stage finds a spot. Each question goes to the game's own body, to our code as before and to our code now, and the spot must be the game's. Two counts must be 0: "different" (neither one of the answers we gave before nor the game's) and "other spot than the game". Where another switch of ours takes another spot on purpose (`fglnsaneany`, `fglnadjroom`, `fglnnearspot`), only found or not is compared with the game, and those cases are counted. The engine may have two answers to one question, so a question whose answers differ is put up to 40 times more before it counts (six were too few: in the second run the game gave one of its two spots so rarely that it did not show). An answer that is the game's spot is right, also when our code as before gave the other one (counted as "the game's spot but not ours as before"; seen once in the first run, two spots one metre apart). At least 60 searches on at least four lots are needed. `passoutonce-force` lets a test Sim collapse, first with the search answered "no", then with room.

## Result (2027-01-02, run multi-25a and multi-25f)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `fglnonce` | A search that finds nothing takes 5 engine searches from the garden (181 to 384 ms) and 7 from a room, one more than the game itself | 4 and 6, as the game (143 to 290 ms). In 338 ordinary searches on six lots every spot was one the game gives too |
| `passoutonce` | A Sim without room to collapse looks four times, twice from a place that has just failed | She looks twice, once from each place. With room she falls asleep as before |

Forced: every spot was refused for the searches that find nothing. The times are single measurements. Not played: the dog's hole together with #899, where 7 searches should become 4. The comparison of spots failed in two earlier runs (multi-25a and multi-25d) with one answer one metre away from the one it was compared with: the game's engine has two right spots there and gives one of them rarely. Now the check measures against the game's own code and asks up to 41 times; the fix was not changed.
