# Save guard: no doubles from a second load (2026-12-13, WIP, not run in the game)

Branch `bugfix/save-paged-empty-fix2-1212`. Answers R1, R2 and part of R4 / R6 of the review `save-empty-lot-review2-1213.md`.

## Done (native, builds, native selftest passes; mutant proof: Open 1)
- **Point 1, `ClBesideSkip` (`clouded.cpp`)**: a record whose id is live on the same lot with the same resource key (obj +0x18, 16 bytes) is skipped. Other key or other lot: remap and log line as before.
  - The review's "answer 0 in `ClReserveRetry`" is wrong: `0x939B60` then returns before the record and the stream reads out of step (docs/370 §56 N4). So the record is read in full under a fresh id, the fresh object is destroyed at once (`0x939420`) and the create returns 0 with the report byte clear (docs/370 R1).
  - Contained objects [verified, capstone 1.67]: each is a record of its own. The transform reader queues {child id, parent saved id, slot} (`0x95ADB0`, context +0x28 / +0x2C, 0x18 bytes) and `0x95ABA0` resolves both by id, skipping a missing one. A missing child links to the parent that stands there. The skipped fresh object's row finds nothing.
  - A child loaded by the first try without its parent: `ClBesideLink` gives the row to the live child when its transform parent (+0x30) is 0.
  - Scripts [verified]: the drain `0x94FB60` and `ClBindRows` skip gone ids and bound components (+0x20).
  - [inferred] The other component contexts also name ids or tolerate a gone object. The append order of the lot vector is checked at run time (`ClFixupNewOnly`), else EA's whole fix-up runs.
  - Log: `identity collisions=N fails=N already-there=N`. Skipped records are not collisions and leave no pair, so counts and the census see the live object. `Reserve` op 15: skip is live; op 16: skipped by the last page-in.
- **Point 3, `ClReloadWhole`**: a paged row from an earlier manifest is not taken when the lot holds at least the row's count; line `paged row not taken lot=`.

## Done in the second session (managed compile passes, saveguard selftest 110 cases + 10 source checks)
- **Point 2**: `SgHold` = partial and `Reserve(15) != 1`. With the skip live a partial lot is tried again in play (its 5 s to 5 min backoff) and in a save. rc 0 / -21 clears mark, entry and question; still partial = refused. What stands on it is its own page: no kept spawn, no hidden ids (`SgSpawns`).
- **Point 4 (R4.1)**: `SgLastTry` after the retry ceiling of a travel or town-move save, deferred rows only. Never household-born, without a Lot, or held. `CbClearEnsure` keeps placeholders in use and tells native the real object count.
- **Point 5**: R6.1 done (`DisposeSpread.cs` `SaveHook`, normal saves only). EA's failure message for that inner save is not shown, log line only. R6.2 (barrier left up after a save task died inside its sleep) not built: thaw in `CbStep` when the barrier is up, not travel, and the gate is stale.
- **Point 6**: `NEVER_LOG` in `queue.ts` (a `tools/harness` change: merge between game runs only). Seven guard logs of 12-12 gave no hit. They are from older builds without `already-there=`; that form is covered by the self-check only.
- Mutants, managed: `CloudedSaveGuard.cs` 86/86, `CloudedSaveGuardCore.cs` 37/37. After that run only the field `sSgLast` was renamed `sSgLastTry` (name clash the stub test could not see).

## Open, in this order
1. **Native mutants**: done 2026-12-13, 34 of 34 killed (numbers 11 to 44 of `tools/selftest/rhcloud/native-mutate.ts`, four new ones for the 1.69 switch). Two survived at first (another record's pair, a gone foreign lot) and got a test case.
2. **Queue mutants**: done 2026-12-13, all 17 markers of `queue.ts` killed. Three `NEVER_LOG` markers were not found at first: they ended in a newline and the checkout has CRLF; they match without it now. The mutation record of the new file blob is not written: run `gate-check.ts --run-mutants tools/harness/queue.ts` (about 25 min) before the merge gate.
3. **EA 1.69 bytes**: compared 2026-12-13, all rows equal. The skip stays off there by default until a game run (last section).
4. PLAN.md, fix ledger, docs/51 rows, full selftest-all, gate-check, build registration.

## Pre-mortem
- The keep gate (KeepObjects=1) still uses twins destroyed in EA's tail, not this path.
- A page smaller than EA's few fix-up objects is now left out with an earlier manifest (backstop cost).
- EA 1.69: checked in the exe, not run, so the skip is off there by default (next section). A half loaded lot stays half loaded for the session and its saves are refused.
- A spawn placed on a half loaded lot counts as its content and can hide one lost object of a lot compared by count only.
- A lot whose page always fails makes every save wait the 10 s ceiling before it is refused.
- The last try can leave a doubled placeholder or spawn on the lot; the alternative is the lot's whole content lost.

## EA 1.69: checked in the exe, off by default (branch `bugfix/beside-skip-ea-1213`)
Checked 2026-12-13, static only, no game run. Image: the decrypted 1.69.47 memory image of docs/230 rewritten as a file (local, `game-copy/ea169/ts3-ea169-file.exe`, PE timestamp 0x6707155C, `.text` entropy 6.58). The note that no readable image was left was wrong.

**All rows below are verified and no offset differs, so no new `TS3A_PICK` or address row is needed.** Two sources per address:
- A: `docs/data/ea169-clouded-addr-map-1208.csv` (2026-12-08, made with both exes: whole functions compared instruction by instruction), and a second read of the 1.69 code in this check (capstone).
- B and C: read in 1.69 and placed by structure. The Steam exe is not on this machine, so the Steam side is the list of instruction addresses that was here before. Each one sits at the same distance from its function start in 1.69.

**Switch**: `[Clouded] BesideSkip`. Without the row: 1 on Steam 1.67, 0 on EA 1.69. EA then logs `SKIP clouded: beside-skip off: BesideSkip=0` and behaves as before: old remap, `Reserve(15)` 0, a partial lot's save is refused. Turn it on for a test with `BesideSkip=1`. Retail 1.67 stays off whatever the ini says (`exe edition not verified`).

Guards when it is on, the same as on Steam: the call at the create site must go to CreateFromStream (`PatchCalls`), the record's object must have the same resource key and be in this lot's object vector and not destroyed, the fix-up runs on new objects only when the last old object is still at its place, else EA's whole run.

### A. Addresses
| Role | Steam 1.67 | EA 1.69 | Seen in 1.69 | State |
|---|---|---|---|---|
| CreateFromStream | 0x939B60 | 0x939F20 | all exits `ret 0x2C`, 0 when ReserveId gives 0; one caller, the record loop | verified |
| its call in the record loop | 0xC71067 | 0xC703A3 | E8 to the row above, 11 pushes, argument 10 is the byte tested at 0xC70402; a 0 return jumps over the push to the local vector (0xC703C8 to 0xC703FB), with the byte 0 also over message 0x7E44AD3, to the next record (0xC7045B) | verified |
| ReserveId, and its call | 0x9399F0, 0x939B94 | 0x939DB0, 0x939F54 | id 0 draws a new one, a live id gives 0, `ret 8` | verified |
| id generator, its two calls | 0x7CFC00, 0x93968B, 0x9396D7 | 0x7D09A0, 0x939A4B, 0x939A97 | cdecl, one argument, 64-bit answer, never the last value again | verified |
| FindById | 0x939560 | 0x939920 | 0 for a missing id, `ret 8` | verified |
| DestroyById | 0x939420 | 0x9397E0 | `ret 8`; the bit at 0x939848 | verified |
| GetComponent | 0x935770 | 0x935BE0 | mask test on +0x2C, array +0x34, `ret 4`, 0 when absent | verified |
| transform component key (data) | 0x11E9158 | 0x12431F8 | stored at 0x93453D from the descriptor named `Transform` (0x11D1A38, size 0x40, alignment 16); the resolver and the fix-up pass it to GetComponent | verified |
| script context vtable | 0x1043F8C | 0x108EF9C | slot +8 0x950920, slot +0xC the drain 0x950240 | verified |
| transform fix-up | 0xAB5130 | 0xAB3D00 | reads lot +0x14 and +0x18 once, skips objects with a parent | verified |
| script drain | 0x94FB60 | 0x950240 | skips ids FindById does not find, and bound components (+0x20) | verified |
| context set fill | 0x9375A0 | 0x937970 | set +4 = count, +8 = pointer array | verified |

### B. Functions that had no EA row
Only their layout matters; the code never calls them.

| Role | Steam 1.67 | EA 1.69 | How found | State |
|---|---|---|---|---|
| object constructor | 0x9361D0 | 0x936670 (not in the range 0x9365A0 to 0x936640 guessed before) | called at 0x93A32C = CreateFromStream +0x40C, as on Steam (0x939F6C) | verified |
| queue a parent row | 0x95ADB0 | 0x95B4C0 | called by the two transform readers (0x95B8DF, 0x95BB57) with the object's id +8 / +0xC first; 0x210 bytes after the resolver, as on Steam | verified |
| resolve the parent rows | 0x95ABA0 | 0x95B2B0 | the transform context's end slot (vtable 0x108F87C +0xC, 0x95B480) calls it; FindById twice, a missing id skips the row, then GetComponent twice | verified |

### C. Struct offsets (all equal to Steam)
| Struct | Offset | Meaning | EA 1.69 instruction | State |
|---|---|---|---|---|
| object | +0x08 / +0x0C | id, low and high | 0x936754, 0x93675B | verified |
| object | +0x18 to +0x24 | resource key, 4 dwords | 0x936766, 0x93676C, 0x936776, 0x936782 | verified |
| object | +0x28, bit 0x400000 | destroyed | 0x939848 | verified |
| object | +0x2C, +0x34 | component mask and array | 0x935BE0, 0x935C23 | verified |
| transform component | +0x30 | parent object | 0x95B395, 0xAB3D44 | verified |
| transform context | +0x28 / +0x2C | begin and end of the parent rows | 0x95B2BD, 0x95B2C0; 0x95B4C3, 0x95B4CB; set to 0 at 0x95822C | verified |
| parent row | 0x18 bytes: +0 child id, +8 parent id, +0x10 slot, +0x14 and +0x15 flags | | 0x95B4D6 to 0x95B4FE | verified |
| lot | +0x14 / +0x18 | begin and end of the object vector | 0xC6E940, 0xC6E943 (lot writer) | verified |
| world manager | +0x9C / +0xA0 | begin and end of the lot nodes | 0xD4345B to 0xD43461, on the global 0x1246C54 | verified |

### Left before the default can be 1 on EA 1.69
1. Compile the branch and run the native selftest without a mutant. Not done: a game chain was running. The two new or changed mutants of `native-mutate.ts` (`--grep "beside: on"`) are not run. The tool has no `--help`: any unknown flag starts all mutants.
2. One EA run of a half loaded lot with `BesideSkip=1`: `already-there=N`, `collisions=0`, the same census before and after a save and a load.
3. Both editions, read in our source, effect [inferred]: `ClBesideLink` leaves the script context out by its vtable, but a sliced load or the cost timers give that context a private vtable (`g_clCtxVt` in `ClLayerPre`). It is then not left out, and a script row of the skipped record can be handed to the object on the lot, only when that object has no transform parent. The drain skips a bound script, so this matters only for an object whose script did not load the first time. Decide: compare with `g_clCtxVt` too, plus a test case. The skip is on by default on Steam.
