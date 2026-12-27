# Handoff: selftest fail-fast (docs/1011 package 2), 2026-12-12

Branch `feature/selftest-failfast-1212` (from dev master ddba0be57). Details: docs/407 section "Selftest fail-fast" (pre-mortem and static review there).

Done: unclassified self-check FAILs `selftest-all.ts` at once (4 unlisted listed TIMING); `--failed`; `gate-check.ts --run-mutants <file>` via `tools/harness/run-mutants.ts` (`// mutant: ["name","from","to"]` markers); hand `--record-mutation` records `selfReported`, FAIL on `--full-timing` gates. Mutant records (all killed, 0 survived): selftest-lock 6, run-mutants 6, gate-check 1, selftest-all 4. `tools/selftest-all.ts` got TIMEOUT_S 240 (its self-check runs ~70 s).

Open:
- The final `selftest-all --timing --only <my 6 files>` run was still running at push; selftest-lock, run-mutants, proctree, gate-check self-checks passed standalone. gate-check --self-check flaked once with EPERM on rmSync of its temp dir (passed on 3 reruns).
- Mutation records are keyed by blob sha: if the merge changes selftest-all.ts / selftest-lock.ts / gate-check.ts, rerun `node tools/harness/gate-check.ts --run-mutants <file>` on the merged file.
- Full `--timing` stamp and gate-check not run (coordinator: the combine agent does one). Doc-1011 reservation row exists uncommitted in the main checkout's registry-reservations.json (not committed here).
- No background processes of mine remain except that `--only` run (log: the task output of the session), which ends by itself.
