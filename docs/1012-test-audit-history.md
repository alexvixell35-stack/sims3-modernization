# 1012. test-audit history index, redundancy, wall time and hollow risk (docs/1011 packages 5 and 6, 2026-12-12)

Two `tools/harness/test-audit.ts` plugins (contract: `tools/harness/audit/types.ts`), built on branch `feature/audit-history-1212`.
Harness only: no game, no build, no switch, no queue is changed. Every finding is a **proposal** (exit 0); nothing blocks yet.

## 1. What was built

| File | Rules (docs/1011 §2) | Moments |
|---|---|---|
| `tools/harness/audit/history.ts` | 32 redundant job, 34 wall time (budget + estimate drift), 38 rerun order, 44 no data (index), 83 crash fix needs two clean runs (inside 32) | write, start |
| `tools/harness/audit/hollow.ts` | 40 hollow risk + `unproven` first, with the repro's static reach-check WARNs | write, start |

**History index** (`loadHistory`): job rows of `probe-out/queue/*.jsonl` in this checkout and the main checkout, plus
`docs/data/results/*-queue-*.md` for runs whose jsonl is not on this machine (job, minutes, result only). Kind per row from
`verdict.ts judge()` (PASS / FAIL / HOLLOW / MISMATCH), N/A from the row. Rule 44: killed rows, rows without `end`, VOID rows and N/A rows
under 0.5 min (never launched: SKIPPED-FIXED, save missing) are dropped. Cache `probe-out/audit/history.json` by file size + mtime,
rebuilt when `history.ts` or `verdict.ts` changes. Measured 2026-12-12: 3556 rows (2121 jsonl PASS, 679 FAIL, 34 N/A, 4 HOLLOW, 24
MISMATCH; 694 md rows) [verified, `history.ts --stats`]; ~0.4 s import + ~0.4 s load from cache, ~6 s cold.

**Rule 32 key** (all must match a jsonl PASS row of the same job id): `run` (stable JSON), `save`, asi sha256 (row `buildCheck.asiSha` or
the 12-char `asiSha`), fixes sha256 (none on both sides when the job pins none), job ini = row ini apart from keys queue.ts adds itself
(`CrashReport.Enabled`, `CrashForensics.Light`, `Startup.DxDiagCache`, `PkgLock.*`, `ProbeSnap.CallSites`, `Rewind.*`), the
`repros.json` entry of every repro now = at the row's harness commit (`git show <row.build>:tools/harness/repros.json`), and the agent
package and ini base not modified after the row ended. Exempt: `repeat` / `times`, queue names with release / validation / verify,
timing or measuring jobs (`timing`/`abba` queue, `profile.ab`, profile without repro, id with `profile`). Rule 83: a job whose note
names a crash needs two such PASS rows. Output: one line per job plus the `queue.ts ... --only <rest>` command.

**Rule 34**: estimate per job = median minutes of the job id in history, else of the same run kind + save, else `queue-merge.ts estMin`.
Sum over the queues of the call against the budget = budget proposal, redundant drops listed first as the cheapest cut. Since
2026-12-12 (docs/1014 §6 #1) this is the only budget estimator (queue-lint.ts lost its timeoutMin one): at chain start it is a
violation only when the history-backed part (job or run-kind medians) alone is over; timeout-only estimates stay a proposal. Budget:
`--cutoff HH:MM` (`chain.ts start --cutoff`, `TS3_AUDIT_CUTOFF`) = minutes to the next cutoff (night chain), else
`TS3_AUDIT_BUDGET_MIN` (default 240). The chain finding (queue `chain`) is waived by `"auditWaive": { "chain:34": "<reason>" }` in any
queue of the chain; a plain `"34"` waives only that queue's own line. Per queue, the queue-merge estimate of the jobs with history vs their history median, off by more than 15% and 5 min =
`estimate drift` (the package-5 target "estimate within 15%").

**Rule 38**: a queue named `rerun` / `triage`, or with a `rerunOf` job, not ordered by estimated minutes = proposal with the order.

**Rule 40**: per repro (job id for a repro-less job), the last 3 rows; 2 or more HOLLOW, N/A that launched, or a verdict line saying the
condition was never reached (`UNREACHED`: hollow, never reached, not reached, rule not met, 0 events) = `hollow-risk`. A repro with no
row = `unproven`; when an unproven job is not already at the front, the proposal gives the order. Both carry the repro's
`reach-check.ts` WARNs (check right after `picker_play` with no until-wait); save, world and agent-op ERRORs stay in `queue.ts --dry-run`.

First real use (2026-12-12, 2 queues): `fold-smoke-1211` gets `redundant sv-venuetype: PASS 2026-12-12 (fold-smoke-1211)` and an
estimate drift (queue-merge 80 min, history 14 min); `release-verify-v034-rerun1-1211` an estimate drift (40 vs 23 min) [verified].

## 2. Not done here

- Wiring: `test-audit.ts` (package 3, branch `feature/test-audit-1212`) loads `tools/harness/audit/*.ts`; these modules only export `audit()`.
- `verdict.ts` side of rule 83 (two PASS rows before a crash fix counts) and rule 77: other packages.
- Budget from the night cutoff: done 2026-12-12 (`--cutoff`); `night-plan.ts --start` still checks its own est vs cutoff and does not call the start audit.
- Agent package sha in rows: queue.ts does not record it; the mtime check stands in (shortcut comment in `history.ts`).

## 3. Pre-mortem

1. A drop is proposed for a job whose inputs did change: guarded by the full key, and a proposal is never applied (`--only` printed).
   Residual: a change outside the key (Bin state, Apex version, Mods content) is not seen. Release validation and timing are exempt.
2. Stale cache hides new rows: keyed by size + mtime per file and by the code hash.
3. A worktree has no `game-copy` or `probe-out`: files are looked up in the main checkout too; a missing file gives no proposal.
4. Slow audit at queue write: one call reads the cache (~3 MB) and hashes pinned files once; ~1 s warm.
5. Hollow risk on a repro renamed between runs: it shows as `unproven` (runs first), the safe direction.
6. md rows without shas count only for estimates and hollow risk, never for redundancy.
7. Budget proposal on every long night queue: proposal only; turning it into a violation needs the night cutoff (decision for Rodney).

## 4. Static review

Diff read against docs/1011 §2 rows 32, 34, 38, 40, 44, 83 and §3.1: key fields as in row 32 except the agent sha (not in rows,
mtime instead) and "repro text hash" (taken from git at the row's harness commit); estimator order as in row 34; threshold 2 of 3 and
`unproven` first as in row 40 and §3.1; no clock in the PURE self-checks (budget and order take no "now"); no write outside
`probe-out/audit/`; no queue edited. Household rules: not applicable (no game code).

## 5. Tests

`node tools/harness/audit/history.ts --self-check --mutants` (15 of 15 mutants killed), `node tools/harness/audit/hollow.ts --self-check
--mutants` (9 of 9 killed); fixtures inline (real row shapes from the 12-12 jsonl).
