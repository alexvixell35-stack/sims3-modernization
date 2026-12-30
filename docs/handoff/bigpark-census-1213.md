# BigPark census difference and the DestroyPark suspicion (2026-12-13)

Branch `bugfix/bigpark-census-1213`. Triage, then the fix of part 1 (built, offline tests, nothing run in the game). The raw logs had not arrived in the exchange folder when this was written, so part 1 works from the lines quoted in PR #3 comment 7671545575.

## 1. bp-careers-settle-whole, lot 0x6C1100342B1C14A0 (Butterfly Esplanade), build 0.36.354-int1212d

**Verdict: our bug, in the check only.** The lot is whole. A wild bird from a spawner stands on the lot, and our census subtracts the bird's value (527) from a lot worth that never held it.

### What each number is
| Field | Meaning | Tag |
|---|---|---|
| `census equal`, `diff none` | Every class of the mark is there as often as at the mark, nothing extra after the spawn rule | verified, quoted line |
| `objects=98/99 outside=1/0` | `PageInCountSame` (`CloudedCore.cs:2337`) compares count + outside: 98 + 1 = 99 + 0. **The count part passes** | verified, code |
| `worth 73416/73943` | The only compared value that differs (-527), so it is what fails the check, unless `twins` was also above 0 (`twins` is not printed; a `replay-fail=` would be) | verified, code (`CloudedBorn.cs:2156`) |
| `simheld=1/1`, `simheld-worth=0[TipJar]` | The tip jar of a busker playing on the lot (docs/370 §220.6). Left out of the count on purpose, worth 0. Harmless, not part of the failure | verified, code |
| `rc=-21` | The native count alone was 100 for 99. The managed check turns -21 into 0 when it passes, so here it only stays because of the worth | verified, code (`CloudedBorn.cs:2159`) |

### The fault
`CbSpawnOut` (`CloudedWorldTypes.cs:158-167`) takes every spawner-made object out of the state: `Count -= n` and `Worth -= value`, for each of them. It does not ask whether the object was in the lot's native list.

- `World.GetLotWorth` adds up only the lot's native object list [verified, Steam exe: `0x7881A0` -> `0xACBD10` -> `0xABB390` / `0xAC6D90`, both loop over `0xC6E2F0` / `0xC6E300`, which read the vector at lot +0x14 / +0x18]. That is the same vector `ClLotObjects` counts.
- A wild minor pet is made out of the world (`MinorPet.Make` -> `CreateObjectOutOfWorld` [verified, decompiled]) and was seen in the global object manager before (`MinorPetBirdLarge@global`, docs/370 §156). The lot query lists it, the native list does not hold it. `CbState` counts it in `Outside`.
- `CbSpawnOut` then removes it from `Count`, where it never was, leaves it in `Outside`, and subtracts its value from a worth that never had it. The two count errors cancel in the sum. The worth error does not.

One bird therefore gives all four readings at once: count 99 - 1 = 98, outside 1, census equal, worth 73943 - 527 = 73416.

### Which object
**Most likely a Yellow-naped Amazon (class `MinorPetBirdLarge`)** [inferred]. EA rolls one value per species and session between `MinValue` and `MaxValue` (`MinorPetData.ParseRow` [verified, decompiled]). In EA's MinorPets table only one of all species has a range that holds 527: `BirdYellowNapedAmazon`, 500 to 550. A Parakeet is worth 3 to 8, so the Parakeet named in the report cannot be the 527. Docs/370 §157 already has a `MinorPetBirdLarge` on this same lot.

**Not excluded without the log:** a marked lot object worth 527 that moved to the global manager gives the same four numbers. The elided fields of the `parts` line decide:

| | `spawn=` | `raw=` |
|---|---|---|
| Spawned bird (this verdict) | 1 | 100 |
| Marked object moved out of the lot list | 0 | 99 |

The `left-out lot=0x6C1100342B1C14A0 via=pagein fx=.. spawn=..` line also has the number, and the objdiff `extra` rows should name a `MinorPetBirdLarge`.

### Does the player lose anything?
No for this lot: the classes are equal and the bird is a live wild bird. The check only sets the counter and the round trip verdict.

One path can reach the player [verified in code, not seen in a run]: `SgPageShort` (`CloudedSaveGuard.cs:471-487`) falls back to a plain count when a lot has no source list (a save-load deferred lot). It reads `st.Count` without `Outside`, so one such bird reads as one object short and the save guard reports a loss that did not happen ("the next save asks"). This lot has its mark, so it is not affected. That makes the fix more than cosmetic.

### Compared with 1212c, lot 0xF590003350CDCE20 (97/98, MovieSetPiece)
A different cause. There the census differed and one class was really missing: EA's containment slot was empty after the page-in (docs/370 §220.5b). Fixed by `d6f25ead9`, which is in the 1212d build (`c191ff1ec`).

### Known or fixed already?
Not fixed. `CloudedWorldTypes.cs` is identical in `c191ff1ec` and this base, and the function is the same on all 70 of the 80 newest dev branches that contain it. The spawn worth subtraction came with docs/370 §167 (right for seeds in the lot list, wrong for objects outside it).

### Fix (built 2026-12-13, not run in the game; docs/370 sec. 232)
The triage's reasoning was checked against the code and holds. Built as designed, with three differences:

- **`Outside` goes down for the bird**, not only `OutIds` / `StrayIds`. Left in `Outside`, a spawned bird would stand in for a lost list object in `PageInCountSame` (98 + 1 = 99 + 0).
- **`Held` is not touched.** A spawn in the lot's list leaves count and worth exactly as before.
- **Kept spawns and random objects in `CbState` are not changed** (design point 3). Same shape, but no known case, and their rules were tuned over many runs. They are counted instead: `cut-outside=N` at the end of the `parts` line. The foreign-owned value (the third place of point 3) is fixed: it leaves the worth only with its count.

| What | Where |
|---|---|
| Arithmetic | `CloudedCore.SpawnOutParts` (pure), 8 mutant markers |
| Glue | `CbSpawnOut` (`CloudedWorldTypes.cs`), `OutIds` + `CutOut` in `CbLotState`, `CbState` (`CloudedBorn.cs`) |
| Callers | all 13 go through `CbStateMk` -> `CbSpawnOut`; the save / reload snaps use plain `CbState` and never had the subtraction |
| EA 1.69 | `GetLotWorth` path mapped and compared: same calls in the same order, list readers byte-equal (`0xACB4B0` -> `0xAC64E0` -> `0xC6D660` / `0xC6D670`) |
| Tests | `cloudedcensus` (bird outside, seed in the list, loss beside the bird, held spawn, stray, wiring), `saveguard` (deferred lot: bird alone passes, loss beside it is refused), `recloud` pin updated |
| Mutants | `run-mutants.ts mods/ts3fixes/src/CloudedCore.cs`: 14 killed, 0 survived (8 new, one of them the old rule) |
| Builds | `ts3fixes.package.bigpark-census-1213` (Steam 1.67), `-ea169` (EA 1.69): compile proof, not for a run |

Not done: `selftest-all` (not allowed today), no game run.

## 2. DestroyPark=1: can a parked object strip the footprint of a returned object with the same id?

**Verdict: ruled out from the code.** No wait and no `P5cFlush` before a page-in is needed, and `P5cFlush` would not be the right call: it frees blocks, it does not apply footprint records.

Case checked: route job J runs, the page-out destroys O (id X, lot L), the page-in makes O' with id X, J still runs.

1. **The parked object's free does not touch footprints.** `P5cFlush` -> `0x7460F0` -> `0x935DF0` -> `Object_Destruct 0x935860`, which calls each component's destructor through a pointer. The footprint component's (`0x947A70` -> `0x947910`) only releases its own polygons [verified, Steam disassembly]. The removal by id comes from object event `0xA`, sent inside `DestroyById` (docs/89 §16), so at the page-out, not at the flush.
2. **That removal is queued while J runs** (`Fp2Hook` kind 2, `discourage.cpp:674-734`) with X, lot L and **the pointer O**.
3. **At the drain the record is compared by pointer** (`DiscApplyOne`, `discourage.cpp:218-250`). The id now finds O', O' is not O, and the by-id removal runs only for `applied || !obj`. So it is dropped (`fp2Dropped[1]`). Plain removes, usf and private records have the same test.
4. **O' cannot have O's address while O is parked.** Parking is what makes the test safe here.
5. **The new object's records come behind the old one.** With J running, the insert becomes a kind 3 record in the same first-in, first-out list (`UofQueue`). With no job, `UolFlushFor` applies the older records of X before the insert.
6. **Drain between page-out and the return:** the id finds nothing, the removal runs on lot L, as in EA's own order. O' inserts its footprint by its own event 9, after it exists. `clouded.cpp` has no step that loads routing footprints ahead of the objects [verified, search of the source].
7. **The dropped removal leaves O's old footprint for a moment.** The insert core `0x8321F0` removes by id and then adds (docs/107), so O' replaces it.

Smallest window left [inferred, not a practical case]: `GetOptionHook` calls `DiscPoll` and then `P5cFlush`. If J ends between the two, O is freed while its record is still queued, and O' could get the same address. Point 5 still applies the old record first. It can only go wrong if the insert also runs inside a job callback or with the routing lock held, which is counted in `fp2lrOrderMiss` (expected 0).

Detection that exists already: `fp2lrOrderMiss` above 0 in a clouded run is the sign to look again. If a guard is ever wanted, it is `DiscDrain(true, ..)` at the page-in start (`ClPageInPrep`, `clouded.cpp:1945`), not `P5cFlush`; the cost is a wait for the running job.

Correction for docs/88 line 128: it says stream loads run only with no job. Clouded page-ins do not wait for a job. The result stays the same because of points 3 to 5.

Not checked: whether another component of O (its script component) does anything by id when it is freed late. EA 1.69 addresses were not read again; the queue and pointer test are our code and the same on both.

## Left
- Read `spawn=` and `raw=` of the `parts` line when the log arrives in `to-lenovo\bigpark-1213` (100 and 1 confirm the bird; the folder did not exist at the end of the build).
- Fold into `merge/integration-1212e` before the next clouded sweep; run `node tools/selftest-all.ts` there. docs/370 sec. 232 may clash with another branch's section number.
- After the next clouded run: `cut-outside=` on any `parts` line means kept or random objects outside the lot's list exist, and `CbState` needs the same list test for them.

Commands: `node tools/selftest/cloudedcensus/run.ts --quick`, `node tools/selftest/saveguard/run.ts`, `node tools/selftest/recloud/run.ts`.
