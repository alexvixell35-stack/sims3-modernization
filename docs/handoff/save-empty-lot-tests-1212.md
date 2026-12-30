# Tests for the save-loss fix (2026-12-12)

## State: steps and repros built, queue missing

Built and self-checked: `page-files.ts` (`page_files` mark / away / back), `lot-check.ts` (`lot_census`, `save_lot`), `neverLogControl` in `queue.ts`. Written, never run in the game: `clouded-save-during-pageout-sv` (a), `clouded-save-during-pageout-sv-off` (b), `clouded-save-refused-sv` (c), `clouded-travel-during-pageout-sv` (d). `repro-wiring-selftest.ts` passes.

**Left to do:** `tools/harness/queues/save-empty-lot-1212.json` (placeholder pins as in `desim-return-1212.json`), dry run, `test-audit.ts`, `queue-wiring-selftest.ts`. Estimated minutes per job: a 20, b 16, c 18, d 22 (second pass up to 15 min at worst).

Log rules for the queue:
- all: `recloud: sliced lot=0x6C11001CBF267060 .* flushed-by=save` (d: `flushed-by=travel`)
- (b): `neverLogControl` plus `logRequire` for `clouded: save kept paged`, and `save-guard: TEST MODE guard off`
- (c): `save-guard: TEST MODE page-ins refused` and `\(save refused: EA keeps the old file\)`
- (d): `logForbid` `\(travel: cannot be refused, written without their objects`
- Do not require `cloudedsaveload: save retry tries=`: it goes to `ShortcutLog` (a 40-line list in the game), not to ts3native.log.

Answers and open points:
- The loss shows in the saved `.nhd` without a reload: the evidence save gives 0 objects for the lot, Baseline-SV-fresh 82. (b) therefore has no reload.
- Missing page files: native returns -2 and ts3fixes starts no mark for a save load, so no refill from the world file was found [read in the source, not measured].
- `vacant=True` in the log can also mean an NPC home whose residents can be taken out (`CloudedCore.VacantRow`). The lot is probably Jamie Jolina's home, so the repros call `vacate_home` with count 12 and then check `"household":null`. If 12 does not include it, the job stops as HOLLOW-PRE targetLotVacant.
- Not checked: that a save made in Egypt holds the Sunset Valley `.nhd`; that a refused save clears `save_in_progress` and leaves no dialog that blocks the next save.
- b671cf4b5 on `bugfix/save-paged-empty-1212` is newer than this branch's base; its log texts were read for the rules above.

# First design (before the build)

Branch `bugfix/save-empty-lot-tests-1212` from `bugfix/save-paged-empty-1212` b447b0e71. This commit holds only this note: no repro, no queue, no harness step, no dry run, no audit. The first session read the code and stopped at the context cap. No mod or agent code change is needed. Everything below was read in the source or in the evidence log, unless marked as inferred.

## Hitting the drop step without fixed waits

The ops exist (`reflect_call` `Ts3Fixes.Fixes.CloudedBornCheck`). `quit-recloud-sv` in `repros.json` uses the same chain; copy its steps 0-3 and the hold block.

1. `recloud-quithold`, answer `^recloud: quithold on$`. The drop stops after its first slice (`RcSliceStep`), a save still flushes it. The flag clears at world quit, so a later re-cloud in the same world holds too.
2. `recloud:0x6C11001CBF267060`, answer `recloud: begun ...`. Runs on unpaused frames only.
3. Poll `recloud-quitstate` until `lot=0x6C11001CBF267060 at=[1-9][0-9]* hold=1$`.
4. `save_game`. Expect `recloud: sliced lot=0x6C11001CBF267060 ... flushed-by=save`.

Two things to solve first:
- **Busy:** the born second pass uses the same single job slot and may answer `REFUSED busy with ...`, or take this lot by itself (that is how the evidence run hit it). Poll `recloud-poll` until it is not `running`, then begin, and retry on REFUSED. Treat "never begun" as HOLLOW.
- **Vacant:** the evidence log calls this home `vacant=True`, but `recloud-auto-homes-sv` treats it as the home of Jamie Jolina. `vacate_home` takes no lot argument and moved other homes in the evidence run (Garden Cottage, Sur La Plage). Check with `lot_info` (`lot:7787005354166349920`) before relying on it. The log flag may only mean that nobody was there [not checked].

## Comparing the lot

`lot_objects {lot: "lot:7787005354166349920", samples: 500}` is agent code and does not use our clouding code. It gives the total, walls, doors, windows, and name and position of every other object (Sims are left out). Take it before the re-cloud and after the reload, and compare the totals and the count per name. Report position differences, do not fail on them.

There is no harness step that compares two answers, so the new step below must do it. `saveload-roundtrip` does not fit: it only covers lots on the defer list, and a lot re-clouded in the session is never listed (docs/370 §208). Before counting, `RcIsOut` must be false. Expected from the evidence: 75 managed objects before, about 3 after the loss.

## Moving the page files (new harness step, to build)

Put it in `tools/harness/page-files.ts` with a self-check. Wire it in `repro.ts` next to `save_hash`, add it to `LOCAL_OPS` in `reach-check.ts` and to `tools/selftest-pure.txt`.

- The folder is `<user>\ts3native\lw\clouded\SunsetValley\<game guid, 16 hex lower case>\` with `page.<lot>.<gen>.pkg`, `.pkg.hdr` and `born.<ticks>.txt`.
- `mark`, in the world: find the guid. No harness op answers it as text, and JSON numbers lose precision on 64-bit ids. Proposal: the one folder under `SunsetValley` that holds `page.6c11001cbf267060.*.pkg` written after this repro started; none or more than one = error.
- `away`, only when `game_state.in_world` is false: rename the whole folder to `<guid>.away`. One rename is all or nothing. Retry for a short time if a file is still open.
- `back`: native creates `<guid>` again at the load (`ClDir`), so merge file by file, the original wins, then remove the empty `.away`. Also run it from the exit handler of `repro.ts` and at the start of the next `mark`: a FAIL exit calls only agent commands in `cleanup`.
- Path check: world `^[A-Za-z0-9]+$`, guid `^[0-9a-f]{16}$`, the resolved parent must be exactly that world folder, refuse a link or junction. Self-check cases: `..`, another world, a link, an existing `.away`, the merge after a re-created folder.

With the folder gone the load logs `clouded: born pages-missing: the ledger lists this game and world, its manifest folder is empty` and returns -2. Not checked: whether ts3fixes then refills the lot from the world file. If it does, the control shows no loss.

## Jobs

Minutes are estimates from the evidence run (world load 3.5 min, save about 0.5 min, reload 0.5 min) plus start-up.

| Job | Minutes | Main expectations |
|---|---|---|
| (a) `clouded-save-during-pageout-sv` | ~12 | `flushed-by=save`; no `save kept paged`; `save retry tries=... left=0` or a refusal line; pages away, reload, lot equal |
| (b) control, `saveguard-off` before the save | ~12 | `save-guard: TEST MODE guard off`, `save kept paged`, lot differs after the reload; equal = HOLLOW |
| (c) `saveguard-fail`, then `saveguard-on` | ~14 | a first good save and `save_hash`; refused save; `save_check` with `same`; game still live; second save works |
| (d) travel, from `quit-travel-recloud-sv` | ~15 | `flushed-by=travel`, retry line (30 s ceiling), no counter 9334 line |

- **(b) cannot pass today:** `NEVER_LOG` in `queue.ts` fails every job that logs `clouded: save kept paged`, with no exemption. It needs an explicit per-job key (for example `neverLogControl: "<reason>"`) that is accepted only when the log also has `save-guard: TEST MODE guard off`, with self-check cases.
- **(c):** the forced refusal waits the full 10 s of `SgRetry` in each pass. A refused save gets no `.bad` folder check here.
- **(d):** a travel save cannot be refused. A failed retry writes the lot empty, so the job must fail on `(travel: cannot be refused, written without their objects`.

## Log lines for regexCases

Real, from the evidence log:
- `ts3fixes: recloud: sliced lot=0x6C11001CBF267060 ticks=2 total-ms=5026.6 busy-ms=52.7 max-tick-ms=28.9 max-slice-ms=0.0 max-absorb-ms=0.0 budget-ms=10 flushed-by=save`
- `ts3fixes: cloudedborn: pagein-after-flush lot=0x6C11001CBF267060 why=save deferred`
- `clouded: save kept paged lot=0x6C11001CBF267060 gen=1 (page-in before save did not run)`
- `ts3fixes: save-barrier: passes=2 ms=328.9 paged=1 kind=save r=0`

New, only in the source of b447b0e71, never seen in a log (mark them so): `save-guard: TEST MODE guard off`, `save-guard: TEST MODE page-ins refused`, `save-guard: off=1 fail=0`, `save-guard: page-in refused by the harness lot=0x... why=...`, `cloudedsaveload: save retry tries=N left=N ms=N`, `cloudedsaveload: ERROR N deferred lots did not page in before the save (save refused: EA keeps the old file) lots 0x...`. The other branch is still changing this code: read the texts again before writing the cases.

## Next steps

1. `page-files.ts` with its self-check, then the compare step.
2. The `NEVER_LOG` exemption for the control.
3. The four repros and `tools/harness/queues/save-empty-lot-1212.json`, placeholder pins as in `desim-return-1212.json`.
4. Dry run, `test-audit.ts`, `queue-wiring-selftest.ts`.

The worktree has no `game-copy` junction yet. No background run is alive from this session.
