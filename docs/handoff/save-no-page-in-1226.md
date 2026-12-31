# save-no-page-in sample save (2026-12-26)

Built: op `saveguard-nopagein`, queue `save-nopagein-sample-1226`, build `ts3fixes.package.save-no-page-in-1226-ea169` (docs/1060 11.15).
Not run in game. Left: independent review; selftest-all and gate-check (held: v0.3.7 gate slot ran); queue run; then feed
`MergeSample-Full-1226` / `Repro-MergeSample-NoPageIn-DO-NOT-PLAY` to the merge tool. The queue pins a locally found 1223s asi and ini/agent
(the 1223t files are not on disk).
The sample ends up under `probe-out/workday-repro-1213/<stamp>-Repro-MergeSample-NoPageIn-DO-NOT-PLAY/`, not in Saves.
Rule-review fixes done (2026-12-26): queue pins `ts3fixes.package.save-no-page-in-1226b-ea169`. selftest-all and gate-check still not run.

## Review fixes (2026-12-26): source done, package not built

- Done: `saveguard-nopagein` refuses a household or unknown-scope lot out, a half loaded or script-less lot, guard off; keeps `SgRefuse`
  and `SgKeepWrite`; only the normal game save (kind `save`). Sample names are `Repro-*` with `no_save`. Save matrix queue requires the
  barrier line. Offline tests in `tools/selftest/saveguard`.
- Open: build the ts3fixes EA 1.69 package from the new source, register it in builds.json, repin both `save-nopagein` queues (they still pin
  `save-no-page-in-1226b-ea169`, which lacks the fixes: do not run them before), queue dry-runs, `test-audit --at gate`, fix-ledger row,
  full `selftest-all`, then the gate (base: last gated head; savenopagein47 gate exit 2, test-audit V: no saveMatrix job pins a registered build).

## Build, repin and checks (2026-12-26, later)

- Built and registered `ts3fixes.package.save-no-page-in-1226c-ea169` (sha256 `c80240116812223159a9b4339ebeaf4777c663aeeb70e6d5a23f23bc7be6e468`, from 3437892ff); both queues repinned (f400a3785). Replaces the "Open" list above.
- Exit 0: both queue dry-runs; `test-audit --at gate --base 0a2614b4f` with the save-matrix queue (only a P flake line); selftests cloudedcensus, saveguard, saveaudit, travelhold; `builds.ts --self-check`.
- Left to the gate: `selftest-all` (incremental) on this head, then `gate-check --base 0a2614b4f` (merge-base with dev/master). No `probe-out/gate` record exists for this branch: it never passed. Then rule review, push. No mutant run (fold's job).
- `feature/exit-saves-clouded-1226` (fd497bf39) lacks eee42635c and 3437892ff: its sample write has no `SgSampleRefuses`, `SgRefuse` or `SgKeepWrite`. Merge-tree conflicts: PLAN.md, docs/51, docs/index.md, CloudedSaveBarrier.cs, save-nopagein-sample-1226.json, repros.json, selftest saveguard/run.ts and travelhold/run.ts.

## Rule-review 2 (2026-12-26): finding 1 fixed, 2-6 open

- Done (1, verified: only `delete_scratch`, last step, removed the two saves): `scratch-files.ts` claimSave / exitClaimed / sweepClaimed. A failed run deletes its claimed saves on exit and keeps the claim; `repro.ts` start and `queue.ts` start and end sweep claims of dead runners (`<user>\ts3native\repro-claimed-saves.json`). `no_save` now refuses a lone `.backup` / `.keep-*` too. Ran: `scratch-files.ts --self-test` 0, sample queue dry-run. Not run: a real failing or killed job, selftest-all, test-audit.
- Open 2: registered `ts3native.asi.thirdfold1223s-ea169` (b336341b) was not found on this machine. Plan: build EA asi (`CL=/DTS3A_TABLE`, `native\ts3native\build.cmd <out>`; selftest.exe may not compile under it, docs/232) from a known commit (head native = 5868bf3a3e plus version 0.36.376-thirdfold1223t), register, pin both queues, change the save-matrix `thirdfold1223s ` regex, keep the ini, fix the builds.json lnv note and pinReason.
- Open 3: `SgNoPageIn(kind)` path (CloudedSaveGuard.cs:214/:103, Barrier:287) must refuse (return 11, `SgNoPageInDone` clears the flag) unless the save name starts `Repro-`.
- Open 4: CloudedSaveBarrier.cs ~:290 logs `TEST SAMPLE ... out=N` before the refusals; move after them, log refusal with reason, keep queue logRequire / regexCases.
- Open 5: tools/selftest/saveguard: SgSampleRefuses and the name check can run in SaveGuardTest.cs (compiles the real CloudedSaveGuard.cs); the barrier delegate is regex only (run.ts shape list).
- Open 6: reserve doc 1060 (`tools/registry.ts`). Then rebuild the EA ts3fixes package (new name), register, repin, ledger, docs, listed checks.
- Seen, not touched: `repro.ts list` exits 1 (an entry lacks id or save).

## Findings 3, 4, 5, 7, 8 (2026-12-26, later): stopped at the context cap

- 3, 4, 5 done (5e8189070): `SgSampleWrite` (CloudedSaveGuard.cs) refuses a name not starting `Repro-` (CnSave reads it while armed), logs refusals with a reason, logs TEST SAMPLE only for a written file; saveguard selftest runs it (308/308, exit 0). Sample queue forbids `save-nopagein: refused`. Mutant line added, not run. ts3fixes package not built with it: C# compiled only as far as the selftest (Barrier and ClearNpc are not in it).
- 7: `repro.ts list` exit 1 is not from this branch: base 0a2614b4f has the same 7 entries without `save`. Not fixed.
- 8 done: the queue end called `closeGame()` on any running TS3W; now it closes nothing and sweeps only when no game runs. Queues without claims behave as before this branch. Wiring asserted by text in `scratch-files.ts --self-test` (exit 0).
- Open, in order: 2 (native pin, see Rule-review 2); 6 (doc number: the doc is already named 1060, reserve it with `tools/registry.ts`, note it in docs/1060 §11.15 with the findings above); build the EA ts3fixes package from the head under a new name (1226d), register, repin both queues; fix-ledger; then `builds.ts --self-check`, selftests scratch-files, saveguard, saveaudit (exit 0 after its bu-write wiring followed the move), travelhold, savebarrier, cloudedcensus, repro-loop, repro-order-check, both queue dry-runs, `test-audit --at gate --base 0a2614b4f`.
- No run of ours is still alive.

## Native pin and 1226d (2026-12-26, latest)

- Done: items 2-5 above. Pins: ts3fixes 1226d (783858b4) and ts3native.asi.save-no-page-in-1226-ea169 (9149ed4e, /DTS3A_TABLE, version thirdfold1223t), both from 6629c8cfa; ini/agent thirdfold1223s-ea169 (registered hashes match).
- Doc 1060 is NOT reserved: `registry.ts reserve doc` only gives the next free number (1061 even with our file moved aside; released again) and has no `--at`. Only docs/1060-save-no-page-in.md uses 1060 on any ref.
- Left to the gate: selftest-all, gate-check --base 0a2614b4f, rule review, push.

## Commit messages reworded (2026-12-27)

- The unpushed commits after a14434fcb were reworded (messages only, identical trees, not rebuilt); hashes above and in builds.json, ledger, queues and docs are the new ones. Old head 6629b2ee1 is `refs/backup/save-no-page-in-1226-6629b2ee1` (local), new equivalent d840d208e. `check-range a14434fcb HEAD` passes.
- Known and kept: 9 pushed commits without a body (bbc71542b ae45bbf16 c0d7b51b9 b873bd33e ff855c864 f1a583402 c0fd3f0c4 9aef3949a a14434fcb). No force push (Rodney 2026-12-25), so `check-range 0a2614b4f HEAD` exits 1 on exactly these. `feature/exit-saves-clouded-1226` shares them.
- Who would reject that range (read in the code, gate not run): not `gate-check.ts` (it reads commit bodies only for merge `Side:` lines) and not a local merge into dev with a push (hooks check new commit messages and, on push, the branch name). A pull request whose base lacks them does: `.github/workflows/commit-check.yml` runs `check-range <base> <head>` and fails.
