# 12394. Save join: one save path when the old save is in the way

Status: **not run in game**. Branch `bugfix/save-join-1228` (head at writing 1ae98e4cc). Member docs: [1061](1061-separate-save.md) (new name, second
save while one writes), [1070](1070-save-own-interactions.md), [1071](1071-saveas-keep-old.md) (Save As over a name), [12393](12393-save-held-file.md)
(a program holds a file of the old save: design). Everything below is **by reading the code**, not by running it.

## What it does in ordinary play
A normal save writes over the old save as EA does (`.backup` kept). Only when something is wrong (lots that cannot be loaded back, a held file, a
failed copy, a second save during a write) is the old save kept aside and the player told. "Save As" over a name renames the old save to
`<name>.sims3.keep-<UTC>` instead of letting EA delete it (1071).

## Order of a save
1. `SeparateSaveHook.SaveHook` (CloudedSeparateSave.cs:275): copy-first of the target when lots are missing; a new name if that copy fails.
2. `SbRun` (CloudedSaveBarrier.cs:480): queues behind a running save, settles lots and Sims, then EA's write.
3. Native info step `SaveInfoHook` (savewrite.cpp:1056): refuses a taken new name; full copy if armed; with no copy, the rename is deferred to the
   backup step when the target has a `.nhd` (:1096), done at once when it has none (:1097, :1111); lot manifest (:1105).
4. Package write, then `SaveBackupHook` (savewrite.cpp:1129): pending rename (:1149), or a protected `.backup` (:1164), else EA's backup.
5. Commit. A refused write is retried under a new name, up to 3 names (CloudedSeparateSave.cs:386); then the write over the old save behind
   copy or rename (:428, `SgKeepFirst` :231); the notice names where the old save is.

## Switches and ops
`Instantiator.kCloudedSeparateSave` = True, `kCloudedSaveQueue` = True (XML tunables; the separate save also arms with the save guard alone).
Ini `[Clouded] Born=1`. Carry ops: 13 keep result, 19 full copy, 25 rename, 26 kept code, 27 kept folder name, 28 backstop result.

## Pre-mortem

| Failure | Effect | Guard |
|---|---|---|
| Package write fails after the old save was due to be renamed | no good save under the name | rename waits for `SaveBackupHook` (savewrite.cpp:1096, :1149) |
| Crash or power cut between the rename and EA's copy into place | name gone from the load list; the save is in `.keep-*` | nothing is deleted. Automatic repair or a next-start notice: **not checked** |
| Old save can be neither copied nor renamed | writing over would lose it | not written over (savewrite.cpp:783, :1166); new name, then listed once more (CloudedSeparateSave.cs:439) |
| Second save while one writes | two writers | queued with a ceiling (`SbQueue`, CloudedSaveBarrier.cs:422) |
| A trip destroys a waiting or failed save | progress lost unwarned | owed list (`SbListLost` :383, `SbLateRetry` :411) |
| New name already exists | a save is lost | first free name; native refuses a taken one (savewrite.cpp:1064-1069) |
| Lot left out of the written save | old content gone | full copy before the write; `.keep-*` never removed |
| `.keep-*` folders fill the disk | later saves fail | only the failure notice (1071 "Disk") |
| Hooks not armed after a game update | EA behaviour (delete on replace) | ERROR log lines (CloudedSeparateSave.cs:46-50) |

## Static review against "a save is never refused; warn, copy first, repair afterwards"
By reading, one pass. Paths where this save writes nothing now:

| Where | When | Against the rule |
|---|---|---|
| CloudedSaveBarrier.cs:499 | kept name, a new name follows | no: retried under a new name |
| CloudedSaveBarrier.cs:519 | another save still running and this call cannot wait (not in a task) | partly: told, not queued |
| CloudedSaveBarrier.cs:691, :699 | a Sim cannot be put back and a new name can follow | no: written under a new name (a town move goes ahead even if that fails) |
| CloudedSaveBarrier.cs:757 (`SbLate`) | task hung past the 10 minute ceiling | partly: told; retried later through `SbListLost` / `SbLateRetry` |
| savewrite.cpp:1069, :1088, :1102 | name taken, strict copy failed, copy only | no: armed only when another write follows (strict arm sites not re-checked) |
| savewrite.cpp:1097, :1111, :1155, :1166 | neither copy nor rename possible | see next row |
| CloudedSeparateSave.cs:439 `kept == -1` | every new name failed and the old save cannot be set aside | **yes, in the narrow sense**: the save ends unwritten. It is listed for one more try (`SbListLost`); with the save queue off or no name it only warns (`kSepFailed`). Writing over would destroy the last good save with no copy, so the refusal is deliberate. Needs several faults at once; no work planned (Rodney 12-29, very rare faults) |
| savewrite.cpp:1105 (`ClSaveInfo`) | strict pending lot and no full copy (clouded.cpp:3204) | caller's retry not traced: **not checked** |

No code was changed for this review.

## Not proven
Nothing ran in game. Save As over a name has a repro step (agent `save_game` with `save_as`); the EA 1.69 asi, ini, ts3fixes and agent are built (builds.json `*.save-join-1228-ea169`, from 574171017). A crash between
rename and commit, a late (hung) save and a move with a lost Sim have offline rows at most.

## Mutation record (Redemptor, PR comment 8206717646)
Run on cbe8ce709: 87 markers, 83 killed, 3 survived, 1 invalid. No product fault found.
- Survived: CloudedSaveManifest.cs:22 "a second copy per save" (stale marker, the check is now in CloudedSaveBarrier.cs and CloudedSaveGuard.cs);
  clouded.cpp:4573 "X.sims3 matches X.sims3.keep" and :4575 "a changed file is switched to" (test gap: no native test keeps a save aside after
  setting a page-in source).
- Invalid: CloudedSaveManifest.cs:21 "a world change is left unwritten" (replacement does not compile in C# 5; a compiling variant is killed).
- savewrite.cpp :677, :734, :1096 are killed by `saveaudit` source rules only: no behaviour test.
- Native markers ran on a g++ harness with Windows stubbed; `selftest.exe --clouded` was not run.

## Mutant list for the gate (Redemptor)
Markers in HEAD that the clouding preview 8cb94ce3c does not have. Run one file at a time from the worktree:
`node tools/harness/run-mutants.ts <file> --check "<cmd>"`. A run covers every marker of the file, not only these.
Which suite kills each marker is **not verified**; the suites are chained with `&&`. `saveaudit` fails on any marker that no longer matches its
code, so for `savewrite.cpp` a kill may only mean that: read its rule output. The native files need a `<cmd>` that builds `selftest.cpp` and exits
non-zero on a failed `selftest.exe --clouded` or `--savekeep`; `--clouded` and `--savekeep 1..16` all exit 0 on 574171017 (2026-12-29, run one by one with exit codes read).

### mods/ts3fixes/src/CloudedSeparateSave.cs
Check: `node tools/selftest/savebarrier/run.ts && node tools/selftest/saveguard/run.ts && node tools/selftest/saveaudit/run.ts`

- `// mutant: a Sim is lost from the notice of a save with nowhere to go`
- `// mutant: a failed copy and write stop the town move`
- `// mutant: a failed copy does not set the old save aside`
- `// mutant: a failed write over is never tried again`
- `// mutant: a failed write stops the town move`
- `// mutant: a late save listed again is also told as failed`
- `// mutant: a move stays cancelled after its save under a new name`
- `// mutant: a move stays cancelled after the write over failed`
- `// mutant: a move without its save is told as a plain failure`
- `// mutant: a move without its save is told as a plain failure`
- `// mutant: a name just found taken is tried again`
- `// mutant: a refused write under a kept name reads as final`
- `// mutant: a save with nowhere to go is not tried again`
- `// mutant: a save written over keeps its redirect`
- `// mutant: a warned retry adds a contrary notice`
- `// mutant: a world change drops the Sim`
- `// mutant: one taken name ends the retry`
- `// mutant: our own refused save is written again`
- `// mutant: the first new name is not checked at the write`
- `// mutant: the first taken name is tried again`
- `// mutant: the new name is told without the Sim`
- `// mutant: the old save is moved though EA refuses to save`
- `// mutant: the old save is not copied before the write over it`
- `// mutant: the retry's new name is not checked at the write`
- `// mutant: the worker's failed write over says nothing`
- `// mutant: the write over copies again`
- `// mutant: the write over does not name the copy`
- `// mutant: the write over drops the Sim`
- `// mutant: the write over goes to another name`
- `// mutant: the write over is not told`
- `// mutant: the write over warns of the Sim twice`
- `// mutant: written over with no copy`

### mods/ts3fixes/src/CloudedSaveBarrier.cs
Check: `node tools/selftest/savebarrier/run.ts && node tools/selftest/saveguard/run.ts && node tools/selftest/saveaudit/run.ts`

- `// mutant: a hold that fails stops a move`
- `// mutant: a late save is not tried again`
- `// mutant: a late save that fails into a trip is silent`
- `// mutant: a late save that throws is not tried again`
- `// mutant: a listed request is told as a new name`
- `// mutant: a listed save is told twice`
- `// mutant: a save refused for good gets no second try`
- `// mutant: a save that cannot wait is only told`
- `// mutant: the worker's own write is listed again`
- `// mutant: with the queue off a late save is told twice`

### mods/ts3fixes/src/CloudedSaveGuard.cs
Check: `node tools/selftest/savebarrier/run.ts && node tools/selftest/saveguard/run.ts && node tools/selftest/saveaudit/run.ts`

- `// mutant: a direct save during a town move is listed`
- `// mutant: a direct save not written is only told`
- `// mutant: a new name is written with no check at the write`
- `// mutant: a rename is told twice`
- `// mutant: a save after a town move gets no retry`
- `// mutant: a save not written asks for no new name`
- `// mutant: a save with no copy is written over`
- `// mutant: a save with no new name to come is refused`
- `// mutant: a second copy per save`
- `// mutant: a taken name is not tried again`
- `// mutant: native's set aside is not told`
- `// mutant: native's unwritten save is not told`
- `// mutant: the backstop is not told`
- `// mutant: the list write does not see the armed copy`

### mods/ts3fixes/src/CloudedSaveGuardCore.cs
Check: `node tools/selftest/savebarrier/run.ts && node tools/selftest/saveguard/run.ts && node tools/selftest/saveaudit/run.ts`

- `// mutant: a copy that was not made is promised`
- `// mutant: a failed write over is told as saved`

### mods/ts3fixes/src/CloudedSaveManifest.cs
Check: `node tools/selftest/savebarrier/run.ts && node tools/selftest/saveguard/run.ts && node tools/selftest/saveaudit/run.ts`

- `// mutant: a failed write told as saved`
- `// mutant: a late owner is left unwritten`
- `// mutant: a lot list failure writes over with no copy`
- `// mutant: a second copy per save`
- `// mutant: a world change is left unwritten`
- `// mutant: no hook in the stack is not seen`
- `// mutant: refused with no new name to come`
- `// mutant: the armed copy is made twice`

### mods/ts3fixes/src/DisposeSpread.cs
Check: `node tools/selftest/savebarrier/run.ts && node tools/selftest/saveguard/run.ts && node tools/selftest/savekept/run.ts`

- `// mutant: a late task is told and not tried again`
- `// mutant: a new-name save is written over whatever took the name`
- `// mutant: a relisted save is written a second time`

### native/ts3native/savewrite.cpp
Check: `node tools/selftest/saveaudit/run.ts`

- `// mutant: a copy is told as a rename`
- `// mutant: a copy of a save that is not there counts as failed`
- `// mutant: a failed copy with strict off is written over the old save`
- `// mutant: a missing folder of another name refuses the save`
- `// mutant: a new-name arm refuses a trip`
- `// mutant: a pending rename is dropped`
- `// mutant: a renamed save is not followed by page-ins`
- `// mutant: a save nobody armed answers op 13`
- `// mutant: a target without .nhd is written over unkept`
- `// mutant: an armed copy is made twice`
- `// mutant: an empty target folder is kept`
- `// mutant: the old save is renamed before the package write`

### native/ts3native/clouded-carry.inl
Check: `(native wrapper, see above)`

- `// mutant: a dropped new-name arm refuses a later save`
- `// mutant: a split save is dropped as told`
- `// mutant: a told rename is told again`
- `// mutant: the new-name arm and answer never reach SwKeep`

### native/ts3native/clouded.cpp
Check: `(native wrapper, see above)`

- `// mutant: X.sims3 matches X.sims3.keep`
- `// mutant: a changed file is switched to`


## Trip save judged, rerun2 (2026-12-30, `65480c7aff..704d20ebfb`, harness only, not proven in game)

No mod or native code, switch or default changes.

- The travel job of queue `save-join-rerun2-1230` reads the trip save `Repro-TrB-1230` (saved on vacation), not the file written before the trip.
- `recloud_free` asks again after `REFUSED every candidate`, and with `alreadyOut` counts a compared lot that is already clouded. The jobs re-cloud again before the saves after `travel_home` and after a load.
- Two more compared lots are checked as vacant, and `savecomplete-hold` keeps paged-in lots in. The `save-barrier` line counts the queue expects rise to match.
- An empty `save_lot` reference lot, on steps marked `hollow`, reports `hollow repro:`; `repro.ts` keeps that text, and the `reprostep` selftest expects it.
- The unused `regexCases` key of `save-join-saveas3-sv` is removed. No step changes.

### Pre-mortem (how a PASS or FAIL can mislead)

- Counts are compared per class, not by id: an object replaced by another of the same class passes.
- A re-cloud right after a save is held back, so a job can end hollow although the save is good.
- A `save-barrier ... paged>=1` line is not tied to the trip save. Read by hand that the trip save itself paged lots in.
- `alreadyOut` lets the step pass on a lot that was clouded before this ask, so it does not show that this ask put a lot out.

### Static review

- `tools/harness/recloud-free.ts:111`: only a lot named in the `op` counts as already out; `:114`: "every candidate" is retried until the step times out.
- `tools/harness/repro.ts:322`: the `hollow repro:` text is kept for `value_check` and `save_lot` only.
- `tools/harness/lot-check.ts:45`: the prefix is added only when the step sets `hollow`; the answer is still not ok.
- `tools/harness/repros.json:503977`: the trip save is compared with `base`, then per lot with `ref0` to `ref2`.
- Read from the diff. Not proven in game.

## Rerun 3 (2026-12-30)

Rerun 2 (chain207) ended 3 HOLLOW: Metropolitan Lofts (0x6C11001D738A2AE0) still had a household after `vacate_home count=12`, so no save ran. This is a test fault.
Its place in the compare set is now Cottage Cheese (0x6C11001B93EA37D0). Chain207 showed it vacant after the vacate step, and earlier Sunset Valley runs re-clouded it (98 objects).
The two facts have not been seen together in one run. No step after the third vacancy check has run in any of the three jobs.
Queue: `tools/harness/queues/save-join-rerun3-1230.json`, same build and pins. Not run.
