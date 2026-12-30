# 407. Build lane quality gate (2026-12-10)

Rule: AGENTS.md "Build lane quality gate". Tool: `tools/harness/gate-check.ts` (`--branch <b> [--base <ref>] [--json]`, `--record-mutation`, `--self-check`). Exit 0 pass, 2 fail.

## Evidence the checks read
- selftest: `probe-out/selftest/<tree sha>.json` in the main checkout, written by every `tools/selftest-all.ts` run (tree of the working copy via a temp index, so it still matches after the commit; `partial: true` for `--only` / `--ci` runs, which fail the gate). A different tree = stale.
- mutation: `probe-out/mutation/<blob sha of the file>.json` from `gate-check.ts --record-mutation <file> --killed N [--survived N --equivalent a,b]`; needs killed >= 1 and no survivor outside `equivalent`. A `.ts` with an inline `MUTANTS` list in its self-check counts without a record. Core file = `mods/*/src/*Core.cs` or logic under `tools/**/*.ts`; it also needs a selftest naming it (or a `--self-check` for a tool).
- docs: a changed `docs/*.md` has "pre-mortem" and "static review"; code changed also needs PLAN.md and `docs/data/fix-ledger.jsonl` in the diff.
- build and queues: native/mods change needs a `builds.json` row naming the lane slug; each changed queue passes `queue.ts --dry-run` in the branch's worktree (its parse enforces `regexCases` for every log regex).
- household (WARN): added line with cap/skip/throttle/teleport/defer in `.cs/.cpp/.h` and no `HhExempt` / `HouseholdExempt` within 30 lines.

A pass writes `probe-out/gate/<branch>.json {sha}`.

## Wiring
- ts3-merger agent and ts3-agent-merge skill run it on every input branch before folding; exit 2 = refuse that branch.
- queue.ts: a queue with `"gateBranch": "<branch>"` refuses to start (live only, not `--dry-run`) unless a gate stamp of that branch covers the pinned set (since 2026-12-13, no code freeze: `tools/harness/gate-stamp.ts`): `builds.json` at the stamp's sha lists every pinned file by sha256, built from a commit that is part of that sha. The branch tip may move on; a rebuilt, unregistered or commit-less set, a missing stamp or a FAIL stamp is refused. Every pin counts, so a control arm built on another lane needs a `gateBranch` whose gated sha contains it; `"gateWaived": "<reason>"` overrides. Queues without `gateBranch` are not checked (the build's source branch cannot be derived from the pinned set name), so lanes set it and the merger gates fold inputs.
- ts3-lane-builder agent carries the 9-step checklist.

## Rule: player options at apply time (2026-12-10, docs/409 row 9, 15, rule 4)
Any far-model, catch-up or clouding life event or day plan (age, death, move, occult, pregnancy, career day, NPC day plan) reads EA's own option at the moment it is applied, never cached: no field, no value copied at start, no read in a setup pass. The option can change mid-game (free will, Seasons holiday calendar, story progression, aging). A pure core takes the option as a parameter or a probe delegate; the game side calls EA's getter inside the call. Pin it with a shape test (no field, getter inside the body) and a mutant that caches it. Household, selected and unknown-scope Sims are excluded before the option is read.

## Pre-mortem
- Stamp written from a dirty tree that differs after the commit: tree key mismatches, gate fails (safe side).
- Queue hook not live-tested (a chain held the queue lock before the hook): read-checked only; first live use must confirm the refusal text.
- Household check is a line heuristic: false positives are WARN only, misses are possible; the rule-reviewer stays the real check.
- Mutation records are self-reported by the lane; the gate checks presence and counts, not that the mutants were meaningful.

## Static review
Diff reviewed against this doc: checks 1-5 map 1:1 to the lines above; `--self-check` covers every check (pass and fail cases).

## Speed (2026-12-12, branch `bugfix/gate-check-speed-1212`)
- **Cause [measured]:** one `queue.ts --dry-run` took 61-70 s on the loaded machine, ~85% of it in `preflight.ts` `matchRule` (can this log regex match a line of the pinned build). Each dry-run is its own process, so every queue computed the same regexes against the same builds again. Hundreds of queues: a lane built on an unmerged fold diffs against master, so every queue of the fold counts as changed (~634 for a lane on `merge/1208z-1211`, 1 against that fold head).
- **Verdict cache:** `tools/harness/dryrun-memo.ts`, preloaded into each dry-run with `node --import`, keeps `matchRule` verdicts in `probe-out/gate-memo` of the main checkout. It is a pure function; the key holds the regex, the flag, every candidate string of the pinned build and the text of the lane's own `preflight.ts` plus imports. Every dry-run still runs. A whole dry-run is not cached: it reads saves, the Bin state, installed worlds and git, which no list of inputs covers. The wrapper is added at load time, so lanes get it without a commit. Second run of the same queue: 3 s, same output.
- **Base:** a changed queue that is byte-identical to the base's tip is dropped (with several merge bases `git diff base...branch` lists queues the base already holds). For a lane on an unmerged fold pass `--base <fold head>`; that gate covers only the lane, so the fold head needs its own pass.
- **One run per branch:** Exit 4 = a gate-check for that branch already runs (stderr names holder pid/start/command, plus `[log <path>]` if started with env `GATE_LOG`): do not restart it, wait for it and read its output.
- **Locks are shared across worktrees (2026-12-17):** timing lock, heavy slots and the per-branch single-instance claim all resolve through `sharedDir` (git common dir's parent, `probe-out/selftest`), so every worktree sees the same files; self-check in `selftest-lock.ts`. Run gate-check from the main checkout's tools (`node <main checkout>/tools/harness/gate-check.ts --branch <lane>`) so lanes branched before a tooling fix still get it.
- **Run it from any checkout:** `node tools/harness/gate-check.ts --branch <lane>` reads the commit, and dry-runs in the worktree that has the lane checked out, with that worktree's `queue.ts`. The stamp is the same file with the same fields. Conditions: the lane is checked out in some worktree, and the selftest stamp of its tree exists (`selftest-all.ts` still runs in the lane). New row `tip`: FAIL when the branch moved during the gate, WARN when its worktree has uncommitted edits.
- Dry-runs: at most 4 at once whatever `--jobs` says, low priority, killed (a FAIL that says so) after 600 s instead of 120 s.

### Pre-mortem (speed)
- A later `matchRule` reads something outside its arguments (a file, an env var): the key misses it. `PREFLIGHT_DEBUG` is the only such read today and only prints.
- `matchRule`'s signature changes: the wrapper finds no match and the gate is slow again, never wrong.
- `--base` names a fold that never passed the gate: the fold's own queues go unchecked. The gate does not test this.
- Two gates at once run 8 dry-runs; the limit is per gate.

### Static review (speed)
Diff reviewed against this section: no row removed, the dry-run verdict is still exit code 0 and nothing else; `--self-check` covers a changed input (strings, code, regex, flag) and failing dry-runs in the parallel run; mutants killed 12 of 12 (gate-check) and 10 of 10 (dryrun-memo).

## Selftest fail-fast (2026-12-12, branch `feature/selftest-failfast-1212`, docs/1011 package 2: rules 47, 52, 53)
- **Class rule (47):** a self-check in no class of `tools/selftest-pure.txt` (PURE / SLOW / TIMING) FAILs `selftest-all.ts` at once, before compile and before any check runs, with a static suggestion per file (`UNCLASSIFIED <path>  suggest PURE|SLOW|TIMING`; a TIMEOUT_S script always TIMING). The old default (unlisted = TIMING) misfiled 102 checks. Four unlisted checks found on dev master were listed TIMING (what they ran as). `classOf` keeps TIMING as its fallback for a claim that fails verification. Tests only: `SELFTEST_CLASS_FILE` points the run at another class file.
- **`--failed` (52):** `node tools/selftest-all.ts --failed` runs the checks named in `failed` of the newest per-commit stamp of this worktree, plus `--changed` (vs `--base`, default master). The stamp it writes has mode `changed`; the one full run before handoff stays. No stamp: it says so and runs `--changed` only. Rule 50 (a partial stamp is refused by a master merge) is the separate `gate-changed-partial-1212` branch; this one does not touch it.
- **`--run-mutants` (53):** `tools/harness/run-mutants.ts` (called by `gate-check.ts --run-mutants <file> [--check "<cmd>"]`) reads marker lines in the file, `// mutant: ["name", "exact code text", "replacement"]`, applies each in turn (marker lines masked so `from` is found in code only), runs the file's check (default `selftest-all.ts --only <file> --timing --no-lock`), restores the file (finally, exit handler), and writes `probe-out/mutation/<blob sha>.json` with `ran: true`. Killed = check fails; survived = check passes or `from` not found; invalid (compile error) is not counted as a kill. The unmutated file must pass first. A survivor is never auto-listed as equivalent: a person edits `equivalent` in the record.
- **Hand records:** `--record-mutation` now writes `selfReported: true`; check 2 FAILs such a record on a `--full-timing` gate (fold, merge to master, release) and names `--run-mutants`. Lane gates still accept it. Records written before this change carry neither flag and pass.

### Pre-mortem (fail-fast)
- A new self-check script arrives with no class line: the lane's first selftest run fails at once and names it; the cost is one edit, not a misfiled check.
- The suggestion is static (clock scan), so a PURE suggestion can be wrong: the runtime clock trap still catches it as RED.
- `--failed` after a run that crashed before writing a stamp finds the previous stamp (older failures); a later clean `--failed` stamp hides them until the full run. The full run before handoff is the safety.
- `run-mutants.ts` edits the file in place: a killed process leaves a mutant until the next run (which repairs only journals of dead runs, docs/1015). The exit handler restores on exit and signals; a hard kill is not covered (`git diff` shows it).
- A mutant whose `from` appears earlier in the file than intended mutates the wrong place; the first occurrence outside marker lines is used.

### Static review (fail-fast)
Diff read against this section: `unclassified` runs after the self-check args are known, so scripts without a self-check are not asked for a class; `--failed` only widens `--changed`; hand-entered record flag read only when `fullTiming`; every new path has a self-check case (selftest-lock: unclassified, suggestClass, lastFailed; selftest-all: end-to-end fail-fast and `--failed`; run-mutants: parse, mask, counts, restore; gate-check: three record cases).
