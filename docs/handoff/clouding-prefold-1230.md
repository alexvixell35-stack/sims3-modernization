# Clouding pre-fold, increment 1 (2026-12-30)

Branch `merge/clouding-prefold-1230`, from master a71324fbe3. Code head 369e9a820a (on dev). Not on master, not gated, nothing registered in builds.json, no queue repinned.

## In
- Merged: 9825e06952, 87c65ea176, 5aa50b8d5b, 176aa0f170 (contains 212608563), b85b181a8, f0a11e96c, 84b54971b, 68828a0abf (only clouding product change: `CloudedOwnedHold.cs`, test-only op).
- Merged, from fold1-1227 and not on the Ready list: 9a29714d6b, 8607a11821, 255dbd6892, dce53d3be4, 6fb7d44d84, 1cfafcffe4, cd8c717059.
- Cherry-picked: 5f8bea7452 (probe logging, own commit of the 731c48c3f line).
- Resolved: `tools/registry.ts` = fold1-1227's file; `chain.ts` self-test keeps both sides; `live-read.ts` = fold1-1227's file (placeholder HOME); PLAN.md, docs keep both.

## Left out
- 03e242428c + f5061d355e: need the turbo-compat EA commits under them (4c4a4751b is on Do NOT fold); conflict in `tools/turbo-compat.ts`. merge/fold1-1227 DOES contain 4c4a4751b and that chain: do not merge fold1-1227 as it is.
- 318c5009e3: master's newer log guard refactor conflicts; port the sed case by hand if still wanted.
- 731c48c3f: its branch sits on 113 unlanded commits (rt-homes visit hold, FarLife, recloud trigger) absent from master and from the Lenovo's candidate. Needs an orchestrator decision; its own doc commit needs docs/1050, which master lacks.
- f86596f750 (StrayHook save-frame remap) and 559f82a345 (EA telemetry append): product fixes, not clouding or far-Sim.
- 9a589b3e5b: bookkeeping, large conflict in `registry-reservations.json`.
- "More for the fold" and "Gate first" lists: not in this increment. af3a5a322 and c6980de54 are already in the Lenovo's candidate; 9bd1f96bc7 sits on savefail commits (Do NOT fold).
- "In the fold" tasks not done: registry duplicate rows, registry.ts LF, repin.ts:49, build.cmd pin.

## Lenovo merge (trial: 5daaec4581 into 369e9a820a, worktree removed, nothing pushed)
8 conflicting files; mods and native merge clean.
- `CHANGELOG.md`, `PLAN.md`, `docs/1011`, `docs/1015`, `docs/ai-usage.md`, `docs/index.md`: keep both sides (check docs/1015 section numbers).
- `tools/harness/repros.json`: take theirs (it has the pet-recreate rows elsewhere, 4 ids on both sides).
- `tools/harness/save-matrix.ts`, 5 hunks: (1) imports: keep the listed-dialogs lines and add `TRANSIENT` to the recloud-free import; (2) options: both, one `recloud-first`; (3) self-check blocks: both; (4) `newGame` block first, then the `setup-repro` line; (5) keep `dialogs: !strict` and theirs' `async function putOut()` in place of `if (values['recloud-first']) {`.
- One more Lenovo commit is expected (hide-spawns and interaction-sweep-report self-checks: preflight.ts:292 windowsHide, repros.json order). Tooling only.

## Checks
- Per sha: not ancestor of master and no patch-equal commit on master or the candidate (5aa50b8d5b and 731c48c3f have 1 and 2 patch-equal commits only).
- Build: `build-fixes.ts` OK at 369e9a820a (main checkout assemblies). Native: only a test header, not built.
- Rule review of a71324fbe3..369e9a820a: PASS. Minor: 8 merge commits end in `# Conflicts:` lines (not rewritten, pushed).
- Self-checks exit 0: hook, input-exists, gate-check, listed-dialogs, live-read, preflight, queue, save-matrix, test-audit, chain, pr-preflight, publish-public, registry, pre-gate, g11-check.
- `registry.ts check`: exit 1, 5 problems (slot rows, known on master).
- Queue dry runs: NOT passing. The first 7 changed queues exit 2 (rest stopped): `V fix-missing` (their old pinned builds lack later ledger fixes, e.g. e33f6c2e92) and `P pending-ledger` rows. Repin to the fold's build set, then rerun all changed queues.
- NOT run: selftest-all, gate-check, mutants (another agent's gate was alive).
- Duet request: PR #3 comment 8219410758 (self-checks, mutants, second rule review).

## After the Lenovo's merge, rerun
Build (asi, package, ts3fixes, ts3agent), full `selftest-all.ts --full` with TIMING after `selftest-trace.ts --stale`, mutants, rule review of the new delta, queue dry runs and repins, gate-check. Check docs/index.md line for this handoff.

## Second agent (2026-12-30, evening)

Done:
- c3c9927dac: registry.ts per-checkout slot read and self-check GIT isolation restored (Duet Job C, lost in 9f6f8580f4); duplicate 9688-9696 rows removed; fixes-9657 narrowed; FireLeftover.cs local `k` renamed `ticks` (slot scan read a false 7902). `registry.ts check --root <this worktree>`: 0 problems; without `--root` it reads master's reservations file and still shows 9657 until landed. `--self-check` exit 0.
- 131394cf6f: PLAN.md + docs/370 hunks of 731c48c3f, without the docs/1050 citations. Rule review of 5e611dc17d..131394cf6f: PASS.
- 34cc55d463: the Duet's two stale mutant rows (test-audit.ts, input-exists.ts; both self-checks exit 0), 8 run or replaced queues archived, selftest-inputs.json retraced (19 TIMING checks).
- Duet (PR #3): Job A 14/15 (gate-check self-check timeout row fails on master there too, comment 8219619047), Job B 118/120 (8220200385), Job C one finding (fixed above), all on 369e9a820a.

Exact next step:
1. `TS3_SELFTEST_FULL=1 node tools/selftest-all.ts --full` was started on 34cc55d463; read its stamp or rerun.
2. 7 waiting queues (fsbempty-riders-1224, lostsim-census-smoke-1224, pet-recreate-rerun9-1226, recloud-boats-rerun1-1226, recloud-scripttask-rerun2-1227, save-audit-1222, save-trip-hold-1222) still dry-run exit 2: one row, `V fix-missing` e33f6c2e92 (in HEAD; the pinned follow-up-fold-1224 builds predate it). Build and register the fold's set, `node tools/harness/repin.ts <set> --include-pinned`, check each (editions ea169 / arrive; repin.ts:49 may pick the wrong variant), dry-run all 7. No pre-fold set was built.
   Still to do as well: `clouding-recskip-count-rerun1-1224` and `clouding-recskip-gates-rerun1-1224` (from 028a1968cd; no PASS found in docs/data/results or fix-ledger, probe-out not read): repin, dry run, game run. Both have `"repin": false`, so repin.ts skips them.
3. Mutants (`TS3_SELFTEST_FULL=1 node tools/harness/gate-check.ts --run-mutants <file>` per changed core file; the Duet's records are local to its machine), then gate-check --full-timing. No gate has run.

Full selftest with TIMING on 34cc55d463: 860 PASS, 1 FAIL (tools/harness/hide-spawns.ts: kitbench/run.ts:23 had no windowsHide), 0 TIMEOUT, 0 SKIP, 2682 s. Fixed in the next commit (hide-spawns self-check rerun only; the stamp predates it). selftest-all.ts margin: 550 of 900 s. Log was /tmp/st.log.
