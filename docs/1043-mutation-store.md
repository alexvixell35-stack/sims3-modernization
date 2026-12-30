# 1043 Shared mutation store and incremental mutation (rules-to-code L6, decision 9)

Status: built on `feature/rules-l6-1221`, not merged, no game run. Design: decision 9 of the rules-to-code design.

## What it does
- `tools/harness/mutation-store.ts`: records live on branch `records/mutation` of the dev remote, one `<blob sha>.json` per file, written with git plumbing only (temp index, commit-tree, push; fetch + retry on a non-fast-forward). `recordStale` rejects a record whose `inputs` hash (selftest-cache `planInputs` of the file's check) or `mutantCount` no longer matches. Older local records without those fields stay valid [verified in the gate self-check].
- `run-mutants.ts`: records now carry `inputs` and `mutantCount`; `--publish` pushes the record to the store (the mutant gate `TS3_SELFTEST_FULL=1` still applies).
- `gate-check.ts`: `stamp('mutation')` tries the local file, then the store (fetched once per run); a stale record FAILs check 2 ("rerun its mutants"). New `--run-mutants-missing --branch <b>`: runs mutants only for changed core files without a valid record and publishes them, so the merger at fold runs none for those.
- `tools/harness/mutation-plan.ts`: candidates (changed core files with `// mutant:` lines and no valid record) split near / far. Near = commit on the file younger than 2 h, or no lane gate stamp for the head; far = the rest. `--post` writes one `<!-- ts3-mutation-request sha=<sha12> files=a,b -->` comment on dev PR #3 (skipped if that sha already has one).
- Scope guard: `TS3_ROLE=helper` in the hook's environment counts like CI (Duet launcher sets it). Full selftests and mutants then pass the guard.

## Open (not built)
- Poller take step on Duet (claims scheme of `tools/ci/claims.ts`): needs one Duet round trip to prove, about 30 min. The command it runs: `TS3_SELFTEST_FULL=1 node tools/harness/gate-check.ts --run-mutants-missing --branch <b>`.
- Near/far from the live chain's feature map and pending ledger rows: waits for L5a; today branch age + gate stamp only [inferred better rule].
- `records/selftest/<tree sha>.json` (decision 9 item 7) not built.
- Memory files and the AGENTS.md mutation sentence are not deleted here.
- Line-level incremental mutants (only mutants on changed lines) not built: the design reuses whole-file records by blob + inputs.

## Static review
Diff vs design: items 1-6 covered except the poller step and item 7. The store is read-only on the lane path (`stamp` only reads); publish writes only `refs/heads/records/mutation` on the dev remote, never the public repo, never master. No game, save, household or Sim code touched; the household exemption rule does not apply.

## Pre-mortem
- Dev remote unreachable: `fetchStore` false, stamp falls back to local only, publish returns false and says so; the local record stays.
- Two machines publish at once: non-fast-forward, refetch, retry (4 tries); names are content hashes so no collision.
- Record for a blob but selftest weakened: `inputs` mismatch makes it stale. `inputsHash` unknown (non-.ts, planInputs throws): inputs not compared (record kept); same limit as before.
- A wrong far call costs one wasted Duet run; a stale far record is caught by `inputs`.
- A lane agent setting `TS3_ROLE=helper` itself: only the hook's environment counts, and the hook runs outside the agent's command.
- Circular import run-mutants <-> mutation-store: both use the other only inside functions.
