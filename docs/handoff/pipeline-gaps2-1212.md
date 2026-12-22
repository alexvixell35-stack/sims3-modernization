# Handoff pipeline-gaps2-1212 (docs/1015 gaps 10, 9, N12; harness tooling only, no game run)

Base: master 0b536f7ba plus `bugfix/mutant-repair-live-owner-1212` (694d32ec7). Built and verified: docs/1015 §10.

- **Mutants (0 survived, 0 no data):** input-exists.ts 9, chain.ts 4, test-audit.ts 10, history.ts 24 killed. history.ts needs the combined
  `--check` from docs/1015 §10. The records belong to these file contents: a merge that changes one of the files needs a new run.
- **Dry-run:** `queue.ts --dry-run --only` (two jobs, the left-out one with the missing Baseline-Rivervue) drops the job and its finding; without
  `--only` it stops on the missing save. Checked while a live job ran: `job-running` and the live queue files untouched; the only write is
  `probe-out/audit/history.json` of its own worktree. The queue was a scratch copy: the integration queues use the job key `needs`,
  which the `queue.ts` of this branch (master) does not know yet.

Left for the merge:
1. Full selftest with `--timing` and the gate on the merged head (not run here, the game chain is running).
2. Merge to integration: `queue.ts`, `chain.ts` and `cleanup.ts` also changed there; 3-way, then rerun the chain.ts mutants.
3. From 2026-12-15 12:00 PHT rule 86 is a violation.

Open decisions (not built):
- Rule 34 estimates `save: menu` repro jobs at ~4 min each (docs/1015 §10). Proposal: no kind median for `menu`, use the queue's own estimate.
- Gap 9: docs/1015 asks to refuse a night chain without `--cutoff`; only the hint is built. Add `--cutoff` to the backlog scripts first.
- **N12, not built, confirmed by reading:** `repin.ts fixesTarget` falls back to the plain `<set>` without a word when the new set
  has no matching variant (its self-check asserts this: `old1-arrive` -> `new2`). Plan: in `unitPairs`, find the old variant's plain
  package (longest `<set>` prefix of its tag with tuning), take the switches where the two differ, and if the target does not
  carry the same values make `repinText` return `skip` (that queue stays on its old set) with "build the variant, builds.ts add,
  register again"; `builds.ts register` lists such variants of the previous set. Build it after
  `bugfix/compile-timeout-repin-only-1212` merges (same file).
