# Handoff: rc1219-pagein-recloud (RC lane A, clouding RC 2026-12-19)

Branch `bugfix/rc1219-pagein-recloud`, worktree `.claude/worktrees/rc1219-pagein-recloud`, base `dev/integration/clouding-1216-main` (a13e7c886f, ts3native 0.36.368-cm1216).
State: investigation only, no code changed, no counters reserved yet, no build. The first agent stopped at its context cap.

## Task (from the orchestrator)
1. Lots stall while paging back in (`page-in stalled: no pagein line in 120 s`): ip (12-15 clouding-1215-steam, lot 0x08F30052956C2AB0; Dalexlol 0x08F30052CF70AD60), mf (0x5DE5004991D19730, 0x5DE50049F4EC9F40 venue), su (0x5DE5004E441C51B0, 0x5DE5004F9C9E93E0). Verify or refute Duet's inferred cause (dev PR #3 comment 7793584349: AW34 museum page-in fix on dev `redemptor/clouding-1217-fixes` be505a3247; "a sliced page-in that hits the settle wait returns with no line and its queue entry is gone"; "recloud-in answered started 1 for a lot SpiWantLot left out").
2. Census differs after a recloud: ip (`recloud census=differs`), ol (objects=502/527), france lot 0xB128002ADF784A80 (976/1067, first differing poses are `Ingredient` objects). Treat as possible data loss.
Deliver: fixes behind existing clouding switches (default ON), selftests + mutants, builds.json `<kind>.rc1219-pagein-recloud-1217`, docs + PLAN line, repro queues `tools/harness/queues/rc1219-A-<world>.json` for ip, mf, su, ol, france (short: page-out/page-in cycle + recloud census check, version read-back regex + regexCases, est. minutes line, `gateBranch`). No game runs. Push to dev, no merge.

## Evidence read so far
- Local ip log: `.claude/worktrees/clouding-1215-steam/probe-out/queue/clouding-1215-steam-2026-12-15-ip-clouded-sweep-1215-0053-ts3native.log` (8087 lines) and the job section in `probe-out/queue/chain-clouding-1215-steam.log` lines 187-278.
- ip stall lot 0x08F30052956C2AB0 ("Nautical Museum", venue ArtGallery) is the lot the repro's own `recloud` step re-clouded at 00:58:42, 4 s before the sweep started (00:58:46).
  - ts3native.log 6250-6254: that re-cloud's sliced drop was flushed by `pagein must-load: near the camera` (camera preload, `clouded-preload: start ... why=cam`).
  - 6273-6298: play paged it straight back in: `recloud in lot=0x08F30052956C2AB0 census=equal objects=196/196 ... pose=equal`.
  - No later `pagein` / `recloud in` line for the lot.
- [inferred, likely] The ip stall is a harness false FAIL, not a game stall: in `tools/harness/clouded-sweep.ts` step 1, a lot play paged in first (`early = true`) is judged from `fromSweep`. `fromSweep` is taken after `ring('off')` at sweep start, so a page-in by play between the repro's recloud step and the sweep start (line 6298) is never seen. Check:
  - What the sweep's `recloud-in:<hex>` answered for this lot: job log `.claude/worktrees/clouding-1215-steam/probe-out/queue/clouding-1215-steam-2026-12-15-ip-clouded-sweep-1215.log`, grep `956C2AB0`.
  - Whether line 6298 precedes the sweep start, by byte offset or timestamps in the probe log.
  - If both hold, the fix: an early lot is judged by its latest pagein / recloud-in line in the whole job's log (`d.logSince(0)`), not from `fromSweep`. Add a self-test case.
- Also seen on that lot: both sliced page-ins end `sliced-pagein: done ... rc=-21` with `create-fail-msg-on-fiber object=0x3A7A0056CCCF5F10` (line 4389), census still ok. Not yet explained. Check what rc=-21 means in native/ts3native (grep `-21` in the sliced page-in source).
- Not read yet: mf / su stall logs (Dalexlol only, issue #1084, 12-16 comments; ask him for the `pagein-lag`, `requeued`, `not queued`, `recloud: instate` lines if no local log), Duet's be505a3247 diff (`git fetch dev redemptor/clouding-1217-fixes` was done; `git show be505a3247 --stat`, then the AW34 merge d6d0b9bec).
  - If mf / su show `started 1` with no pagein line and no early-play page-in, Duet's settle-wait cause is the candidate. Read `RcFinish` / `SpiWantLot` / `CbPageIn` in mods/ts3fixes (CloudedSliced.cs, CloudedRecloud.cs, CloudedBorn.cs).
- Census bug 2 not started. Start points:
  - france: `Ingredient` pose differs and 976/1067 objects. 91 objects are missing on the way back in; ingredients are inventory/fridge items. Check whether inventory children are counted in the out census but not restored, or restored with a new pose.
  - Tools: `tools/harness/clouded-objdiff.ts`, `clouded-digest.ts`.
  - ip `recloud census=differs`: lots 6/8/9/13/14/15 of the 12-15 ip sweep FAIL with `unresolved=280|448 first 1:3A7A0055411FA3A0` (houseboat ids 0x3A7A...), a separate pattern worth naming.

## Next steps for the fresh agent
1. Reserve counters if needed: `node tools/registry.ts reserve ...` (skill ts3-agent-merge).
2. Confirm or refute the ip early-play inference above (2 targeted greps), then fix clouded-sweep.ts plus a self-test.
3. Read Duet's diff and decide on the mf / su stall; read the CbPageIn settle-wait path.
4. Census: find the missing objects (france Ingredient, ol 502/527).
5. Repro queues rc1219-A-{ip,mf,su,ol,france}, then dry-run, `selftest-all`, `gate-check --branch bugfix/rc1219-pagein-recloud`.

## Agent 2 (2026-12-17), stopped at the context cap
Done:
- ip false FAIL [verified, logs]: the sweep's `recloud-in:08F30052956C2AB0` answered `started 0` (ts3native.log 6923, `recloud: in asked 1 started 0`),
  so the lot took the early path; play's `recloud in ... census=equal ... pose=equal` (6298) comes before the sweep's first ask (6320, lot 1).
  Fix in `tools/harness/clouded-sweep.ts`: an early lot is judged by `latestInLine` (its latest pagein / recloud-in line in the whole job log,
  after its latest `recloud out`), `fromSweep` dropped; 4 self-test asserts; `--self-test` PASS. Not yet: mutants, selftest-all, PLAN line.
- rc=-21 + `create-fail-msg-on-fiber object=0x3A7A0056CCCF5F10 live=0 report=0` [verified, code + docs/384 §15.1]: not a bug. EA's create
  0x939B60 refuses one record (live=0: not a live id clash), EA's missing-object message runs on the fiber; native count 195 vs row 196 gives
  rc=-21 (ClPageInEnd), the managed census decides and says equal 196/196 (same pattern as Sacred Spleen / Fort Gnome since 12-05).
- mf / su: no local log (Dalexlol only; issue #1084 comments carry only the FAIL rows, no native lines). Duet AW34 (duet/aw34-museum-pagein
  3878fb6b5, f89f6a2a5, 47f83ca48; merged on dev only in d6d0b9bec) is NOT in this branch's base.
  - AW34 row 1 [verified, code]: `CbPageIn` CloudedBorn.cs:1773 SettleWait returns false with no line; the sliced flight's entry left
    `sSpiQueue` at SpiStart, so a held fill never asks again. Row 3 [verified]: CloudedSliced.cs:390 drops a lot with a stuck re-cloud drop silently.
  - AW34 row 6 overlaps our ip fix (it moves fromSweep before the CbIndex reads); ours does not depend on ordering. Take AW34's managed
    rows 1-3 + 7 (state line); drop its row 6 in favour of `latestInLine` when merging (conflict in clouded-sweep.ts expected).
  - Which row hit mf / su is still [inferred]: needs AW34's `requeued` / `not queued` / `recloud: instate` lines from a run.
Next: cherry-pick 3878fb6b5 f89f6a2a5 47f83ca48 (resolve clouded-sweep.ts: keep latestInLine), reserve the AW34 counter slot
(ts3-agent-merge), build ts3fixes, builds.json `ts3fixes.rc1219-pagein-recloud-1217`, mutants on latestInLine (`gate-check --record-mutation`),
queues rc1219-A-{ip,mf,su} (+ ol, france for bug 2's lane), selftest-all, PLAN line, gate-check.

## Agent 3 (2026-12-17), pass 2 done, no game runs
- Cherry-picked AW34 (3 commits); sweep conflict: kept `latestInLine` for an early lot inside AW34's `waitPageIn(from0, earlyLot)`; `fromSweep` removed. `--self-test` PASS. Mutants (3 new markers) via `gate-check --run-mutants`.
- Counter slot 9577 (`fixes-9577`): sliced flights requeued after a settle wait (`SpiRequeueLag`). ts3fixes compiled (build-fixes.ts), builds.json `ts3fixes.package.rc1219-pagein-recloud-1217`, lineage `integration` (no repin happened).
- Queues `tools/harness/queues/rc1219-A-{ip,mf,su}.json` (set clouding-1216-steam167 asi/ini/agent + the new package; gen script `.claude/gen-rc1219q.cjs`, untracked). Dry-run: queue parses; open V rows: `wait-progress` in repro `clouded-sweep-mf` (repros.json, not looked at), `fix-missing` for 2 older ledger fixes (86c588d27, 2d1ca4fed; ancestors of HEAD, so likely a stale-build-time check: rerun after commit), save guard note only.
- mf / su cause: still [inferred]. A run prints `sliced-pagein: requeued` (row 1), `not queued:` (row 2), `pagein-retry-refused` (row 4); mf/su queues FAIL on any of them plus a counted `rc=-7 census=none` first line.
- Open: ol / france queues (bug 2) not made; selftest-all --changed and gate-check: see commit message / report.
- Stopped at context cap: mutant run (`gate-check --run-mutants tools/harness/clouded-sweep.ts`) was cut by an external timeout, no record: rerun it without `timeout`, in the background. `selftest-all --changed` was still running (log `.claude/rc1219-stall-changed.log`, may be false-FAIL from an external timeout 1500). Then gate-check, dry-run recheck (fix-missing rows, mf wait-progress), ol/france queues.

## Agent 4 (2026-12-17), pass 3, no game runs
- Mutants `clouded-sweep.ts` (no external timeout): 13 killed, 0 survived, recorded (`gate-check --run-mutants`). The earlier `selftest-all --changed` FAIL of `clouded-sweep.ts --self-test` was false: the mutant run swapped the file while it ran; `--self-test` PASS on the clean file.
- `hexOf` in clouded-sweep.ts uses `BigInt(id)` (Number lost bits of 64-bit lot ids).
- Queues `rc1219-A-ol.json` and `rc1219-A-france.json` (same generator and fail-on-first-retry rules as ip/mf/su, `gateBranch`, regexCases). Census differs lot-level: ol objects=502/527, france lot 0xB128002ADF784A80 976/1067 (Ingredient poses). The census bug itself (missing objects on re-cloud) is NOT fixed here: needs a run to see which objects go missing; queues only reproduce it.
- Dry-run all 5: 0 errors. The two fix-missing rows (86c588d27, 2d1ca4fed) did not reappear (stale). `wait-progress` on `clouded-sweep-mf` was real: three waits over 60 s lacked a progress guard; added the same guards as `clouded-sweep-ip` (repros.json).
- Open: census bug 2 fix, game runs (not run), repin of the build at integration.

## Gate recipe (Agent 5, 2026-12-17)
Cause [verified]: the lane is 8 commits / 20 files past `dev/integration/clouding-1216-main` (a13e7c886f) but 2555 commits / 1881 files past master, so gate-check against master counted the whole fold as the lane's.
Command (from the main checkout's tools, run in/for the lane worktree, no external `timeout`, background): `node <main>/tools/harness/gate-check.ts --branch <lane> --base dev/integration/clouding-1216-main --json`. `--base` is the supported option (gate-check.ts header line 22); gate-check.ts needs no change.
With that base the remaining rows are the lane's own: selftest stamp (needs one full `node tools/selftest-all.ts --max-hours 2` on the FINAL tree, run after the last commit, never two selftest-all at once: parallel runs gave 32 load-flake FAILs), mutation per changed `.cs` (`--run-mutants <file> --check "node tools/selftest/<x>/run.ts"` when the file has `// mutant:` markers; without `--check` it says "0 scripts selected"), docs (a `docs/NNN-*.md` with "static review" + "pre-mortem", PLAN.md, `docs/data/fix-ledger.jsonl`).
Rows still failing for A1 after that: `build+queues` dry-run of `clouded-sweep-a-1208zf.json` and `clouded-sweep-allworlds-1208x3.json` ("P sweep ... uncovered", gate pulls them in because they name repro ids ip/mf that A1 changed in repros.json) [inferred: world coverage, not A1's change; not checked at base]; `mutant-left` open journal of another worktree is a known harness gap.

## Stopped 12-17 night (Agent 5)
Head 56c3f9a1f6 pushed to dev; worktree clean (tracked). Committed: doc 1027, docs/51 s866, ledger row, 4 mutants (14/14, record written), gate recipe above. The full `selftest-all` on this tree was killed at the stop (log `.claude/rc1219-st6.log`, no stamp yet).
Next: `node tools/selftest-all.ts --max-hours 2` (alone, background), then `gate-check.ts --branch bugfix/rc1219-pagein-recloud --base dev/integration/clouding-1216-main --json`; then decide the 2 sweep-queue dry-run rows (see recipe); push refs/notes/gates on PASS.
