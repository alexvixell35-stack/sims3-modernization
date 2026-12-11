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
- queue.ts: a queue with `"gateBranch": "<branch>"` refuses to start (live only, not `--dry-run`) unless the stamp sha equals the branch tip; `"gateWaived": "<reason>"` overrides. Queues without `gateBranch` are not checked (the build's source branch cannot be derived from the pinned set name), so lanes set it and the merger gates fold inputs.
- ts3-lane-builder agent carries the 9-step checklist.

## Pre-mortem
- Stamp written from a dirty tree that differs after the commit: tree key mismatches, gate fails (safe side).
- Queue hook not live-tested (a chain held the queue lock before the hook): read-checked only; first live use must confirm the refusal text.
- Household check is a line heuristic: false positives are WARN only, misses are possible; the rule-reviewer stays the real check.
- Mutation records are self-reported by the lane; the gate checks presence and counts, not that the mutants were meaningful.

## Static review
Diff reviewed against this doc: checks 1-5 map 1:1 to the lines above; `--self-check` covers every check (pass and fail cases).
