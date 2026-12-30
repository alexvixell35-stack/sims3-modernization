# Handoff: carry-save reads the real lot record (2026-12-12)

Branch `bugfix/carry-layout-1212` from `feature/clouded-carry-save-1211` 0d1ca2d96.

## Step 1: is the old carry-save wrong? Yes, and it refused every lot (safe)
- Both wrong beliefs are in the code [verified]: every object has exactly one script part (`clouded-carry.inl` `ClCarryObjAt` `s == 1`,
  `ClCarryBuild` `chains != 1`); the stack number must be -1 (`ClCarryPatch` -4, `ClCarryStacks`). `carry-diff.ts` copies them.
- It reads the same record: `0x4D1A5589` of the held .nhd copy.
- Its parser on the 467 real lots of 4 saves (SV 134, IP 139, BP 97, CloudedFar-bp 97) [measured]: 69 parsed, **0 carried** (no lot
  has all stack numbers -1).
- On a mismatch it refuses before the pick and the lot is paged in as without carry-save. No wrong bytes can be written: the patch
  checks every field before it changes one. So: no damaged save, but the feature did nothing.

## Step 2: native DONE (2026-12-12). START HERE for the rest
Native (`clouded-carry.inl`, `clouded-carry-test.h`, CL_IC_VERSION 15): builds and its selftest passes (`native/ts3native/build.cmd <absolute out>`,
over 3 minutes, so run it in the background). Ops: 1 = stack index of object i of the current lot (op 0 sets it), 11 = FNV-1a of
its class name ("a" = 0xE40C292C), 7 = old script index / group, 8 = set new (i = 0x7FFFFFFF group, **0x7FFFFFFE shared stack entry**);
past the end 1 and 7 answer int.MinValue. `ClCarryPatch` refuses a script or stack index < 0 (-4) or no shared entry (-7).
`#ifndef CL_CARRY_PURE` guards everything below the pure part, for an offline exe (it needs only ClDbpf / RefpackRef stubs).

**Until step A is done, ts3fixes still has the old op 1 meaning and never sets 0x7FFFFFFE: every picked lot would fail the save (patch -7). Do not run this build.**

### A. Managed (not started)
- `CarryOn` / `CarryReset`: `CloudedIc.Version() >= 15`.
- `CloudedCarryCore`: replace MapOk + the `stacks` bool by one check giving a reason, run before the pick, with selftest cases and mutants
  (tools/selftest/cloudedcarry). Reasons: no-map (group or object not held, or old index < 0: the native patch would refuse it AFTER the
  pick, which fails the save, so today's "-1 allowed" must go), class (op 11 != FNV-1a of `CslAt(old).GetType().FullName`), sims
  (held object is a `Sim`), sleeper, stack (out of range / unreadable). `CarryPick` logs the reason (`why=`); one refusal total per save by reason.
- Sleeper [verified, TaskStateCollection.cs]: this load's collection is kept in `sCslTasks`; private `SavedTaskContext[] mSavedTaskContexts`.
  Entry null = not sleeping (saved -1) = carry. Not null = asleep, or saved as 0 ("failed", EA resets it) = refuse. Held lots' entries were never taken.
- Shared entry, in `CarryEmit`, once per save session: a live, not destroyed, non-Sim `GameObject` with `TaskControl.GetTaskContext(id, false, out c)`
  true and `c.mFrames == null`; then `((TaskStateCollection)sCslTasksF.GetValue(null)).AddTaskState(id)` (during a save that static is
  the save's own collection); op 8 with 0x7FFFFFFE; also refuse when none is found. Cache by collection reference. Reads -1 at `Write`; a held
  object's id gives `Failed` = 0 = reset [verified]. An object may have several entries; a load only reads them [verified].
  Better: look for the awake object in `CarryPick`, so that none found = page in, not a failed save.
- Counts: reset state on load is `proxy.mResetSavedObject`; a count of it over a carried lot's objects after its page-in is the read-back for step D.

### B. carry-diff.ts (DONE, branch `bugfix/carry-layout-test-1212`)
Port `patchFields` from `ClCarryBuild` (types list, head, tail, name) and allow 8 bytes per object (script + stack); all stack fields of one
save must be equal. `tools/save-lot-records.ts` has most of it, but refuses the empty-name object (both -1), which native carries unchanged.

### C. Offline test on real records (DONE 2026-12-12, branch `bugfix/carry-layout-test-1212`)
`tools/carry-records.ts [--mutants] <copies>` + `native/ts3native/carry-records.cpp` (the native reader itself); `--reader <dir>` until
`save-lot-records.ts` / `save-objs.ts` are on the same branch. Result [measured]: 467 lots, native / carry-diff port / independent reader agree on
467, 0 findings; layout accepted 403 (8 of them with an empty-name object), refused 64, all "nothing scripted" (-6). Of the 403 a save would carry 391: 8
have a sleeper, 4 a Sim on the lot, 0 a class mismatch (the not-held objects, the household and the live-only checks are not in a file).
Patched and restored byte-equal 403 of 403; 2418 damaged records refused by all three; 12 of 12 mutants killed (wrong stack number, missing
script part, cut record, ...). The sleeper read uses the collection's entry table (header 257, count, 20 = its offset, k, offset of k x 8 bytes).
The original plan, for reference:
Copies (not in the repo): `carry1212/{SV,IP,BP,FAR}.nhd` in the session scratchpad of 2026-12-12; else copy the .nhd of Baseline-SV-Spring,
Baseline-IP-Spring, Baseline-BP-Spring and CloudedFar-bp (134 + 139 + 97 + 97 lots). `save-lot-records.ts` fits 459; the other 8 have the empty-name object.
Plan: `native/ts3native/carry-records.cpp` (`#define CL_CARRY_PURE`) + `tools/carry-records.ts`: extract each 0x4D1A5589, build, patch with
other numbers, compare with carry-diff's own parser, patch back, byte-equal. Sleepers: the OBJS `TaskStateCollection` record (u32 257, count, 20,
then count x i32; -1 = not sleeping; 5 bytes of tag + class first [inferred]). Mutants: wrong stack number, missing script part, sleeper, household.

### D. Build set `.clouded-carry-save-1212`, queues
As the task: asi, ini, ts3fixes, ts3agent from one tree, register, `builds.ts check`, repin the 5 `clouded-carrysave-*-1211.json` + dry-run.
Carried 0 and reset/lost object must FAIL. docs/51 V-827-11 / V-827-12 are named in the code but NOT yet written; docs/1001 §5 and §7 still
describe the old layout; V-827-5's "exactly one", I-827-2 and I-827-3 are refuted.

## Step 3: A DONE (2026-12-12, third agent, stopped at the context cap). START HERE; do not read the rest
- Managed done: `CloudedCarryCore.Record` / `AwakeOk` / `IcOk`, selftest `tools/selftest/cloudedcarry/run.ts` PASS, mutants 30/30 + 8/8 source.
- Native safety written, **selftest NOT yet seen to pass**: the emitter is now named `CarryEmit15` (an older ts3fixes gets 0 from op 6, so op 0 is
  never ready and every lot pages in); op 2 refuses an unprepared lot (-3); one failed carried write sets `g_clCarryBroken`, so the next save
  pages every lot in. A failure after the pick still fails that one save, on purpose: the live lot is empty and EA would write it empty.
- Version `0.36.343-carry1212`. dev b8fab5435 (check-log-paths, log-sinks) is in; both checks ok. 0d1ca2d96 was already in.
- Queues and repros edited (pins `.clouded-carry-save-1212`, new op `carry-held` in a and c: lost=0 reset=0); d also needs `saved lots=[1-9]`.

Left, in order:
1. `build/native.log`: the native build and selftest started 2026-12-12 in the background. Rerun `build.cmd <absolute build\native>` if it did not end in "built".
2. Native mutants to record (`gate-check.ts --record-mutation native/ts3native/clouded-carry.inl`): emitter name "CarryEmit" accepted; `g_clCarryBroken`
   dropped in ClCarryPrepare; op 2 without ClCarryGet; `prepared &&` dropped. Managed: CloudedCarryCore.cs 30/30, CloudedCarry.cs 8/8.
3. Commit, then build ts3fixes (`tools/setup/build-fixes.ts`) and ts3agent (`tools/harness/build-agent.ts`) from that commit. Copy asi, ini, ts3fixes and
   ts3agent to `game-copy/<file>.clouded-carry-save-1212` (game-copy is a junction here), register them, `node tools/builds.ts check`.
4. Dry-run the 5 `clouded-carrysave-*-1211.json` queues. Queue d has no carry-held step, because its travel save needs lots that are still out.
5. Remove the junction with `cleanup.ts` / `worktree-clean.ts` only. docs/51 V-827-11 / V-827-12 and docs/1001 §5 / §7 are still to be written.

Update: the native build compiled; its selftest failed on one old assert (op 2 marked an unprepared lot, now -3). The test is changed to prepare a lot first, NOT rerun: do item 1 (rebuild).

## Step 4: save retry built (2026-12-12, fourth agent, stopped at the context cap). START HERE; do not read the rest
- Merged dev `bugfix/carry-layout-test-1212` 0937bbf4f (no conflicts).
- **A failed save is redone automatically** (`SbRun` in CloudedSaveBarrier.cs; pure rules `CloudedCarryCore.Redo` / `RedoWrite`): a game save that
  carried lots and returned an error runs the whole barrier once more at once, with carry off and every lot paged in. If a lot is still out then, or
  the second write fails, EA's own "save failed, error code 12" dialog shows. docs/1004 stage 3 (write once more) exists only as a design, so there
  was nothing to reuse. Selftest PASS, mutants 34/34 managed.
- Why it is safe [verified, Steam 1.67]: on an error 0xAB1030 skips the backup 0xAB0F80 and the copy over the save (0xAB1329 to 0xAB1375) and
  only copies the working file to `<name>.sims3.bad`; only OptionsModel.SaveGame shows an error, after `LoadSaveManager.SaveGame` returned;
  `BeginSaveObjects` makes a new writer and task collection each time; page-ins read the mod's own snapshot or the pinned original. Not run yet.
- Native selftest PASS on the merge (native code = this head), asi in `build/native`. clouded-carry.inl did
  change after 211dd9a23, so carry-records must be rerun.

Left, in order:
1. Record the native mutants (Step 3 item 2 above).
2. `node tools/carry-records.ts <SV|IP|BP|FAR>.nhd --mutants` (copies: `carry1212` in the session scratchpad).
3. Queue e and its repro `clouded-carrysave-e-bp` still expect the save to fail. CarryFailTest=1 must now give: `FAIL clouded: carry write`, then
   `clouded carry: save written again r=0` (logRequire + regexCases), `.bad` present, the save loads, `carry-held` / census clean. Its `same=prev` check
   then no longer holds (the second write replaces the save). To keep the old-save proof add a test-only CarryFailTest=2 (after EA's write in
   `ClCarryWrite`, also fail the unmarked lots once `g_clCarryBroken` is set): both writes fail, `same=yes bad=present`, `written again r=12`.
4. b1 (queue b) and d: lost=0 reset=0 check (op `carry-held`, as a and c). d has none yet, because its travel save needs lots that are still out: run
   it after the travel return.
5. Build set as in Step 3 items 3 and 4 (one tree, after the last native change), register, `builds.ts check`, dry-run the 5 queues.
6. docs/1001 §5 (the retry), docs/51 V-827-11 / V-827-12 still to be written.
7. The 64 "nothing scripted" (-6) lots: **listed, not done.** Such a lot is not known to be empty (objects without a script, and its group index must still
   be re-emitted), so just skipping it at the write could drop content. The right fix is to carry it: `ClCarryBuild` returns 0 with n = 0 and
   `CloudedCarryCore.Record` accepts 0 objects when the group is held; plus the carry-diff port, carry-records' expectation, and mutants. First count
   in those 64 records the objects and whether the group is >= 0.

After that, the gate agent does, in this order: (a) `node tools/selftest-all.ts --max-hours 3` green on the head; (b) `node tools/harness/gate-check.ts
--branch bugfix/carry-layout-1212 --json`, fix every failing row (mutation stamps for `native/ts3native/clouded-carry.inl`, CloudedCarryCore.cs 34/34,
CloudedCarry.cs 8/8); (c) only then the backlog rename and unlinking game-copy through `tools/worktree-clean.ts`.

## Step 5 (2026-12-12, fifth agent): items 1-5 and the records rerun DONE; head = the commit pushed after this note
- Native `CarryFailTest=2` (test only, needs CarrySaveArmed): the write after the failed carry fails too. Queue e: job 1 (`=1`) now requires `save written again r=0`, `.bad` present, the save loads, `carry-held` lost=0 reset=0; new job `bp-carrysave-failtest2` + repro `clouded-carrysave-e2-bp` keeps the old-save proof (`same=yes bad=present`, `written again r=12`). b1 and d got a `carry-held` step. NOT RUN.
- Build set `.clouded-carry-save-1212` (asi, ini, ts3fixes, ts3agent; one tree, commit dd64decff, registered, `builds.ts check` OK x4). All 5 queues dry-run rc 0.
- carry-records on the head: layout 403 of 467, agree 467, damaged refused 2418, findings 0, would carry 391; `--mutants` 12/12 killed (recorded for clouded-carry.inl and carry-records.ts).
- Still to do: item 6 (docs/1001 §5, docs/51 V-827-11/12), item 7 (the 64 "nothing scripted" lots), then the gate agent steps (a) (b) (c) above. Native mutants listed in Step 3 item 2 were not run as separate native builds.

## Step 6 (2026-12-12, gate agent): items 6 and 7 closed, head = the commit pushed after this note
- docs/1001 §5, docs/51 V-827-11 / V-827-12 written; the 64 "nothing scripted" lots are listed as OPEN (not carried, they page in at the save).
- Native mutants run as four real native builds (selftest killed each): `CarryEmit` accepted, `g_clCarryBroken` check dropped, op 2 without `ClCarryGet`, `prepared &&` dropped. Recorded for clouded-carry.inl: killed 16 (12 records + 4 native), survived 0.
- `CarryFailTest` default 0 and absent from every ini (checked the pinned ini); the 5 queues carry `gateBranch` bugfix/carry-layout-1212.

## Step 7 (2026-12-12, seventh agent): self-test failures fixed
- Exemption bugs fixed in `CarryExempt`: `HouseholdExempt` (lifted by `HouseholdToo`) became `IsPlayerSim`; property the household bought and
  household-owned objects now refuse too. Only ts3fixes changed: pins are `ts3fixes.package.clouded-carry-save-1212b` + asi / ini / ts3agent `-1212`.
- keepidentity pin 15; `0x654321` (a test constant in carry-records) was the only hook-sites / ts3a-raw-addr-check hit, no save-write site clash.
- Residual, accepted: op 2 marks cannot be undone within one save. A lot that turns exempt between two settle passes and whose page-in then fails
  is written from its cached record by native (the alternative is an empty lot).
- Left: selftest-all stamp, gate-check, backlog 33 to 24-carrysave.sh.
