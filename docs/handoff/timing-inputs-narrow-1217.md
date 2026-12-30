# Handoff: narrow TIMING check inputs (bugfix/timing-inputs-narrow-1217, 2026-12-17)

Status: WIP, no code change yet. Context cap hit during analysis. Branch from master 52446dd6b5. Tooling only, no game run.
No background runs left alive.

## Task (from the orchestrator)
1. TIMING checks whose `planInputs` (tools/selftest-cache.ts) list a whole top-level dir (`docs`, `tools`, `mods`, `native`, ...):
   narrow to the files they really read; keep broad (with a reason) where a check reads arbitrary docs.
2. Report before/after rerun counts for (a) a one-doc diff, (b) a `docs/index.md` diff, (c) a code-only diff (docs/1015 §11).
3. Lane `selftest-all`, gate-check (run from main tools), merge to master, master `selftest-all` (forces TIMING; master has no TIMING
   stamp since 52446dd6b5), push dev master (+ refs/notes/gates on gate PASS). Update docs/1015 §11 with the counts.

## Findings [verified, measured with probe.ts on this worktree]
- Probe TIMING set: `TIMING` lines of tools/selftest-pure.txt + TIMEOUT_S keys = 62 checks (§11 measured 50 with the real classifier;
  use the same probe for before/after so the numbers compare).
- Baseline: 53 of 62 have a whole top-level input. one-doc diff (docs/1015-pipeline-gaps.md): rerun 46, carry 16.
  docs/index.md diff: rerun 46, carry 16. code diff (tools/registry.ts): rerun 47, carry 15.
- Cause: the import closure. 139 tools files name bare `'docs'`, 217 `'tools'`, 104 `native`, 44 `release`, 42 `mods` (who.ts).
  Most closures reach a hub (queue.ts, gate-check.ts, publish-public.ts, selftest-lock.ts, cleanup.ts...) that names ~20 top-level
  entries in non-self-check code paths. Hand-narrowing per file is not feasible; per-check narrowing from a measured trace is.

## Design (agreed in analysis, not yet built)
- `tools/selftest-trace.ts` (generator, test-only): runs each listed check's self-check (`selftest-all.ts --list` gives the command)
  with `NODE_OPTIONS=--import <hook>`; the hook (prototype `trace.mjs.txt`) records every repo path read via fs (sync + promises),
  module loads (`module.registerHooks` load) and spawn/exec argument tokens that name an existing path (`git ls-files docs`, csc .cs
  args, `HEAD:path`). Only a PASS run's trace is used.
- Per check C and top-level dir T in C's static inputs: if the trace reads T itself (readdir/stat of the top) keep broad; else list
  the traced paths under T/ (a path not in git maps to its longest git prefix; prefix == T -> keep broad), minus exact static inputs.
  Write `tools/selftest-inputs.json`: `{ "<check>": { "unit": "<unit blob/tree hash at trace>", "tops": { "docs": [...] } } }`.
- `planInputs`: in `addPath`, when p is a top-level name with a valid entry (unit hash still equal) and every listed path is in git,
  add the listed paths (scan true) instead of p; otherwise broad (fail closed). Add tools/selftest-inputs.json to `CARRY_MACHINERY`
  (selftest-lock.ts) so a change to it forces full TIMING.
- Self-check (selftest-cache.ts tmp repo): narrowed entry -> listed paths, no top; unit edited -> broad; listed path deleted -> broad.
  Mutants: `narrow-ignores-unit`, `narrow-missing-path`.
- Pre-mortem: a check that starts reading a new doc through an edited import (unit unchanged) carries a stale PASS; bounded by
  CARRY_DEPTH 3 and `--full-timing`; rerun the generator after big harness changes. The selftest-cache.ts entry must be traced
  after its own edit (its unit hash changes).

## Prototype files (docs/handoff/timing-inputs-narrow-1217/, .txt so selftest-all does not scan them)
- probe.ts.txt: `node probe.ts <root> [--detail] [--names <out>]` before/after counts via `carrySelect` + `planInputs`.
- who.ts.txt: which files add whole top-level entries.
- trace.mjs.txt: the read-trace hook (env TRACE_OUT, TRACE_ROOT). Tested: fs reads, `git ls-files docs/data -- HEAD:AGENTS.md`.
- runner.ts.txt: `SCRATCH=<dir> node runner.ts <root> <list.txt> <checks.txt>`, sequential, 600 s per check. A first run did
  12 checks in ~1.2 min (all exit 0), so the 62 should take minutes, except heavy csc/selftest-all ones.

## Next steps
1. Promote trace hook + runner into `tools/selftest-trace.ts` (+ hook file), classify it in tools/selftest-pure.txt, give it a
   `--self-check` (narrowing rules on a fixture trace).
2. Build the `selftest-inputs.json` reader in planInputs + self-check + mutants; record with gate-check `--record-mutation`.
3. Run the generator, then probe.ts for after counts; docs/1015 §11 (or new §12) with before/after; PLAN.md line.
4. Then task steps 3-5 above.

## Session 2 (2026-12-17): built, not yet gated (context cap again)
Built [verified by self-checks]:
- `tools/selftest-trace-hook.mjs` (preload, from the prototype; NO_SELF_CHECK entry in selftest-all.ts) and `tools/selftest-trace.ts`
  (generator, TIMING in selftest-pure.txt): `node tools/selftest-trace.ts [--only <check>...] [--stale] [--self-check]`. Runs each TIMING
  check (selftest-all --list + classOf, TIMEOUT_S scripts heavy) with the hook, one at a time under the shared TIMING lock; PASS only;
  `narrow()` = per top: top read itself -> broad, path not in git -> longest git prefix (== top -> broad), listed dir covers its files.
  Self-check: hook records fs sync/promises/readdir, module load, git args, `HEAD:path`, node child; narrow rules.
- `selftest-cache.ts`: `unitOf`, `INPUTS_FILE`, `narrowOf` (entry valid only while unit hash equal; a top whose listed path is gone
  stays whole), `planInputs(..., traced = true)`; narrowed paths added unscanned; a path first added unscanned still scans on a later
  scanning add. Self-check: narrowed, traced=false, unit edited, listed path gone, broken file. Mutants 5/5 killed (incl.
  `narrow-ignores-unit`, `narrow-missing-path`): record with gate-check `--record-mutation tools/selftest-cache.ts --killed 5`.
- `CARRY_MACHINERY` += `tools/selftest-inputs.json` (a regenerated file forces full TIMING).
Freshness decision: per-entry unit hash (fail closed) + `--stale`; the merger reruns the generator after a fold that edits harness
hubs (doc this in docs/1015 §12 + ts3-merger.md). Known hole (pre-mortem): an edited import (unit unchanged) that starts reading a new
doc carries a stale PASS, bounded by CARRY_DEPTH 3 / `--full-timing`; node children started with an env lacking NODE_OPTIONS are not traced.
Open: generator run result (tools/selftest-inputs.json, uncommitted if absent), probe after-counts
(`node docs/handoff/timing-inputs-narrow-1217/probe.ts.txt` copied to scratch as .ts, `<root>`), mutation of selftest-trace.ts narrow(),
docs/1015 §12 (static review + pre-mortem), PLAN.md line, fix-ledger line, docs/index.md 1015 line, lane selftest-all, gate-check,
merge, master selftest-all, push.
Generator run (session 2): started, 2 checks traced in several minutes (orchestrator-guard: `.claude` broad, 7 tops narrowed;
agent-merge.cjs: 8 tops narrowed), then stopped at the context cap (no process left). It now saves after every check, so a
killed run keeps its entries. Next agent: start it first, in the background, from the worktree:
`timeout 10800 node tools/selftest-trace.ts > <scratch>/gen.log 2>&1` (waits on the shared TIMING lock per check; slow when other runs
hold it). Then probe after-counts, docs, gate, merge as listed above.

## Session 3 (2026-12-18): full read-set traces (WIP, context cap)
Not merged into master (verified: afdb40dcca not an ancestor of master). Design changed from "narrow whole top dirs" to "a traced check's
inputs ARE its read set" (orchestrator 12-18: every check imports shared harness hubs, so narrowing tops left 43/41 reruns):
- `tools/selftest-inputs.json` entry = `{ unit, reads: { path: hash } }` (code reads carry their blob hash, data/dirs ''), one line per check.
- `selftest-cache.ts`: `TraceEntry`, `traceValid` (unit hash equal AND every code read's hash equal, else stale -> static import-chain
  inputs, fail closed), planInputs returns `{ inputs: unit + reads, traced: true }` and keeps the static never reason. Old `tops`
  narrowing removed. Mutants now `trace-ignores-unit`, `trace-ignores-code`: 5/5 killed (`node tools/selftest-cache.ts --mutants`).
- `selftest-lock.ts carrySelect`: a traced check is picked only by a changed read (or CORE), not by a path its source names (selectChanged);
  plans memoized; mutant `traced check picked by name` (test in lock self-check). `CARRY_MACHINERY` no longer lists
  tools/selftest-inputs.json (entries validate themselves; a retrace must not force full TIMING).
- `selftest-all.ts`: carry/timing-carry planOf closures pass `traced`. Gate-check needs no change: it already accepts
  `timingCarriedFrom` stamps on every gate (gate-check.ts:76) and the full-timing carry path is unchanged.
- `selftest-trace.ts`: `readSet()` replaces `narrow()`; traces every TIMING check (51 by the real classifier); `--stale` retraces only
  stale/untraced entries, `--stale --dry` lists them; drops entries of checks no longer TIMING. Self-checks green (trace, cache, lock).
Open (next agent, in this order):
1. Wait until the fold/rc1219 merger gate has released the TIMING lock (`probe-out/selftest/lock`; never steal a live pid). Then from
   the worktree, background: `timeout 10800 node tools/selftest-trace.ts > <scratch>/gen.log 2>&1` (all 51; old tops entries are stale).
2. Measure with the probe (handoff prototype probe.ts.txt, carrySelect + planInputs): (a) docs-only diff, (b) one-line tools/harness/queue.ts
   (CORE: always reruns itself), (c) docs/data/builds.json row. Before: 43 (docs-only), 41 (code-only) of 63.
3. ts3-merger.md: add `node tools/selftest-trace.ts --stale` after a fold that edits harness code (not yet added).
4. docs/1015 §12 rewrite (design, static review, pre-mortem: untraced node children with a stripped env, data files that list paths can
   shift a read set without making the entry stale, bounded by CARRY_DEPTH 3 and --stale), PLAN.md line, fix ledger, record mutation
   (`gate-check.ts --record-mutation tools/selftest-cache.ts --killed 5`), selftest-all (no --timing), gate-check --branch, push. Do NOT merge
   (Rodney 12-18: merge after the RC fold gate verdict).
