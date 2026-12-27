# 1013. Audit lint rules, batch 2 (docs/1011 package 10) (2026-12-12)

Status: built, self-checks and mutants recorded, no game run. Branch `feature/audit-lint-1212`, harness tooling only (merges
between game runs). Plugin contract: `tools/harness/audit/types.ts` (docs/1011 §3.1); each module exports
`audit(ctx): Finding[]`, prints nothing, changes nothing.

## Rules built

| docs/1011 # | Rule id | Module | Moment | Kind | Check |
|---|---|---|---|---|---|
| 17 | `timing-heavy-guard` | `lint-timing.ts` | write, start | violation | timing job (profile, `noiseCheck` not false) with `CrashForensics.Enabled=1` and a guard switch on (Guards defaults 1, DrawGuards, EffectLog, ObjResLog, DbIndexLog, SceneTreeGuard); `crashHunt` jobs exempt |
| 19 | `ab-minutes` | `lint-timing.ts` | write, start | violation | natural-play A/B profile (`ab`, no repro loop) under 10 min unless id/note says smoke, crash, switch or route-cost |
| 23 | `pack-scope` | `lint-timing.ts` | write, start | violation | `pack` on a timing, load-profile, Atlas, clouded, save/reload/matrix/worldimage or rewind job |
| 21 | `repro-sim-wait` | `lint-repro.ts` | write, start | proposal | an `until` wait on a Sim condition with no `setup_sims` before it |
| 22 | `wait-progress` | `lint-repro.ts` | write, start | violation for new or changed repros, proposal for old ones | `until.maxS` over 60 with no `progress` / `sameMaxS`; loading, travel, menu and CAS/Buy/Build commands are covered by `game-alive.ts` and exempt |
| 25 | `save-matrix` | `lint-save.ts` | gate | violation | diff vs base touches the save path (`native/ts3native/save*.{cpp,h}`, `decompress`, `footprint`, `mods/ts3fixes/src/*Save*.cs`) and no queue has a `saveMatrix` job pinning a build this branch registered |
| 59 | `flake` | `lint-flake.ts` | gate, start | proposal | a selftest check FAILED in one stamp and passed in a later full stamp of the same branch with its own file unchanged between the two commits; `node tools/harness/audit/lint-flake.ts [--write]` appends the lines to `probe-out/selftest/flakes.md` |
| 69 | `heavy-during-timing` | `lint-machine.ts` | start | violation | the chain holds a timing queue while compilers, `dotnet build`, `selftest-all` or `gate-check` run |
| 73 | `launcher-cmdline` | `lint-machine.ts` | start | violation | a `bash -c` process whose command line names a chain script (track.ts `CHAIN`); our own ancestors skipped |

Shared helpers: `lint-util.ts` (no `audit()`, not loaded as a plugin). The 22 ratchet exists because 362 of the 1397 repros hold a
wait over 60 s without a guard [verified, counted]: only repros new or changed against the base ref are violations.

## AGENTS.md "Rules" cleanup

Ten rules shrank to one or two lines each (about 2.1 KB less) and name the tool or audit rule that now enforces them: rewind,
measurement smoke, repro Sim setup, light crash forensics, clouded queue authors, regex tests, selftest lock, backlog, watch.ts,
worktree self-heal. Household, safety, judgment, token-discipline, quality-gate and shell-hygiene rules are unchanged.

## Static review

- Each module reads the queue json and repros read-only; `lint-machine.ts` and `lint-flake.ts` run `git` / a process list and
  return no finding when either is unavailable (never a false stop).
- No Sim-affecting code: nothing here changes game behaviour, so the household / selected-Sim exemption does not apply (test tooling only).
- Rule 22 reads `until.maxS`, the key the repros use (counted: 2373 `until` steps, `maxS` on all). Rule 25 treats an unreadable
  `builds.json` as "builds unknown" and then only requires some `saveMatrix` job.
- Mutants: 37 real mutants over 6 files, all killed (`gate-check.ts --record-mutation`, records keyed by blob sha).

## Pre-mortem

- Rule 22 flags a long wait that a different guard covers (a `failOn`, or the command's own timeout): add the command to `LOADING` or give the step `progress`; the rule is a violation only for new or changed repros.
- Rule 69 sees our own `selftest-all` run as heavy: `test-audit.ts` at chain start should run it after the agent's runs end; if an agent's run is still alive the chain waits, by design.
- Rule 73 cannot tell a deliberate `bash -c "bash chain-x.sh"` starter from the trap; the starter itself is the trap per memory (11-18), so it stays a violation.
- Rule 59 misses a flake whose fix touched the check's file; stamps are keyed by tree sha, so two runs of one tree overwrite each other (the rule compares stamps of different commits).
- Rule 25 lists save-path files by name: a new save file outside the list is missed; extend `SAVE_PATH`.
- Not built: `acquireHeavy` waiting on a timing `job-running` marker (the marker carries no job kind); rule 69 is enforced at chain start only.
