# 12591. The proven cuts in the search for a free spot are on (2026-12-28)

Status: defaults changed; shadow run on this version PASS 2026-12-28 (gcall-4s, Bridgeport) for the first two; `[FglInside]` was not asked in it (see the repair below). No tuning file changes, nothing new in a save. Mutation run: skipped.

When a Sim steps into town or something is put down, `FindGoodLocation` tries tiles until one is free. Three cuts were built and tested in November and stayed off. docs/931 already recommended the first one as "the biggest remaining native saving for every caller".

| Switch | What it cuts | Test in November |
|---|---|---|
| `[FglFacing]` | the seven other facings on a tile whose first facing failed (87 % of all tests, docs/671) | shadow s157: 21,752 tests, 0 mismatches; on in s174 and s189 |
| `[FglMemo]` | tests that failed in the search just before, for the same object | shadow s157: 141,409 tests, 0 mismatches; on in s174 and s188 |
| `[FglInside]` with `fglinbound`, `fglinboundhh` | tests on tiles without a room while an indoor spot is wanted | shadow s227: 0 mismatches; s228: 193-197 ms became 40-41 ms, same answer (docs/682) |

`[FglMemo]` is not provably the game's answer: nothing checks that the caller moved an object in the 20 ms between two searches. `fglinboundhh` is on because fixes apply to every Sim (docs/1024).

## Repair: `fglnonescan` kept `fglinbound` from being asked (1 Jan 2027, proven in game, run solo-2238w)

`fglnonescan` (docs/675, on) answers every call that has two or more of the lot-wide stages (indoors, outdoors, same lot), and it was asked first. Nearly all slow calls are of that kind, so the indoors stage was hardly ever announced and `[FglInside]` had nothing to do. That is the likely reason for the "none" in both runs below. Now `fglnonescan` lets `fglinbound` search the announced indoors stage first. Only when that finds nothing does the one scan run, for the later stages. The order is the game's, so the spot is the same. When ts3native does not answer, or `fglnnearspot` is on, the one scan does everything as before. On a lot with no free spot at all there is one extra pass over the indoor tiles.

Test: `fglinbound-check`, step `chain`: whole calls from indoor tiles of many lots by the game's own body, by the one scan alone and by the new order. It prints the spots that differ (must be 0) and the times from starts without a free indoor spot. The times only count with `[FglInside] Shadow=0`: a shadow run still makes every test, so nothing is saved there and the step may say `NOT FASTER`.

## Test

A natural run with `Shadow=1` for all three: nothing is answered, every held answer is compared. Then a long run with them on.

## Result (gcall-4s, Bridgeport, 3,116 game minutes, `Shadow=1`)

| Switch | Held answers compared with the game's own test | Different |
|---|---|---|
| `[FglFacing]` | 2,053 (469 proven tiles, 1,018 searches) | 0 |
| `[FglMemo]` | 41,126 | 0 |
| `[FglInside]` | 0: no search was ever announced to it, see the repair above | - |

For `[FglInside]` only the November runs count (s227: 0 mismatches, s228: 193-197 ms became 40-41 ms).

## Long run with everything on (gcall-4, Bridgeport, 3,125 game minutes)

`[FglMemo]` answered 39,676 tests, `[FglFacing]` 3,444, `[FglInside]` none. No crash. 14 freezes / 4.7 s, against 16 / 4.8 s and 14 / 3.9 s in the two runs before (gcall-3b, gcall-3) without these cuts: no measurable difference in freezes. "Residents stepping into town" was 0.7 s in this run, 0.1 s and 0.3 s in the others.
