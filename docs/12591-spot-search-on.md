# 12591. The proven cuts in the search for a free spot are on (2026-12-28)

Status: defaults changed; new shadow run on this version NOT RUN yet. No tuning file changes, nothing new in a save. Mutation run: skipped.

When a Sim steps into town or something is put down, `FindGoodLocation` tries tiles until one is free. Three cuts were built and tested in November and stayed off. docs/931 already recommended the first one as "the biggest remaining native saving for every caller".

| Switch | What it cuts | Test in November |
|---|---|---|
| `[FglFacing]` | the seven other facings on a tile whose first facing failed (87 % of all tests, docs/671) | shadow s157: 21,752 tests, 0 mismatches; on in s174 and s189 |
| `[FglMemo]` | tests that failed in the search just before, for the same object | shadow s157: 141,409 tests, 0 mismatches; on in s174 and s188 |
| `[FglInside]` with `fglinbound`, `fglinboundhh` | tests on tiles without a room while an indoor spot is wanted | shadow s227: 0 mismatches; s228: 193-197 ms became 40-41 ms, same answer (docs/682) |

`[FglMemo]` is not provably the game's answer: nothing checks that the caller moved an object in the 20 ms between two searches. `fglinboundhh` is on because fixes apply to every Sim (docs/1024).

## Test

A natural run with `Shadow=1` for all three: nothing is answered, every held answer is compared. Then a long run with them on.
