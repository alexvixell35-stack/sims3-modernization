# 1010: Auto-repin when a new build set is registered

Status: built 2026-12-12 (branch `feature/auto-repin-1212`), harness tooling only, no game run. Rodney 2026-12-12: "repin immediately by code when new builds come in". Automates the manual rule "every queued, not-yet-started test is repinned to the newest fix build each time a fix lands" (2026-11-27, reinforced 12-05 and 12-06).

## What it does

1. **Lineage.** A build set (the tag `<set>` of `ts3native.asi.<set>`, `ts3native.ini.<set>`, `ts3fixes.package.<set>` / lane `ts3fixes.<set>`, `ts3agent.package.<set>`) declares its lineage: `node tools/builds.ts register <set> --lineage <integration | lane name>`. This writes `"lineage"` on each of the set's builds.json entries, its ts3fixes tuning variants `<set>-*` included. A newer set supersedes every set of the same lineage registered before it, in builds.json order (`repin.ts superseded`). A set with no lineage supersedes nothing, and nothing supersedes it.
2. **Hook.** `register` then runs `node tools/harness/repin.ts --auto <set>`. Opt-out: `--no-repin`, for baseline work only.
3. **Candidates** (`repin.ts candidates`): every waiting or running queue of a live `chain.ts` chain (`probe-out/queue/chain-<name>.json`; live = its pid is a `chain.ts` process of that name, so a stale state with a reused pid does not count; the queue file lives in the chain's worktree), plus `tools/harness/queues/*.json` and `probe-out/queue/backlog/*.json` without results (`started()`: a jsonl row or a results md). Queues of a chain count as not started because the chain state says so.
4. **Selection.** A queue is repinned when its live units pin a superseded set. Live means not `pinReason`, not `keepPin` (a baseline arm; it stays even under `--include-pinned`), and not under `"repin": false`. `repinText` moves every live job, so a queue that also pins a set of another lineage (or a newer one) is skipped with "repin by hand". Pins of sets without lineage do not block.
5. **Rewrite.** `repinText`, the same code as `repin.ts <set>`, changes the asi / iniBase / fixesPackage (tuning variant kept) / agentPackage paths, the `^ts3native <ver> ` read-back keys in logRequire / logForbid / regexCases, and the regexCases match lines. A tuning variant of the old set (`<set>-x`, nested `<set>-x-y` too) is compared with every plain package its name builds on (each `-` prefix with a tuning record in builds.json); when the closest package of the new set does not carry the switch values that make it a variant, the queue is skipped (`missing tuning variant`, the switches are named) and stays on its old set. Build the variant, `builds.ts add` it, then register again.
6. **Dry-run, all or nothing.** Each new text runs through `queue.ts <copy> --dry-run` first. One failure writes nothing at all: no queue, no marker. The REFUSED row lists the failures. The dry-run covers the jobs the launchers run (`launchFlags`, 2026-12-12): the `--only` / `--from` flags of the queue's entries in live chains and of backlog `.sh` / `.sh.hold` scripts of the same worktree, one dry-run per flag set; no launcher, or one that starts the whole queue, checks the whole queue. A narrowed OK row says `(checked --only ..)`: the jobs outside it are repinned but not checked. A failure keeps the whole stderr plus the problem lines of stdout (`dryRunWhy`; `reach: ERROR` goes to stdout, so the reason used to be empty).
7. **Running queue.** Its file is never rewritten. The repinned copy goes beside it as `<name>-rp-<set>.json`, and the marker `probe-out/queue/repin-pending-<name>.json` gets written. queue.ts checks the marker after each job, before the next one (`takePending`, never mid-job). If the marker exists, queue.ts writes the remaining job ids into it, logs `REPIN:`, adds a line to the results md, and ends the queue the normal way (Bin, Mods and player baseline restored). Then chain.ts (`pendingNext`) closes the marker (`.done`) and inserts `<cwd>:<name>-rp-<set>.json?--only=<remaining>` as the next queue. If the queue ended without taking the marker (its last job, or a STOP), the marker is closed and nothing moves.
8. **Worktree builds.json.** A worktree line checks its pins against its own `docs/data/builds.json`, so the new set's entries are added there (union by name, uncommitted, like propagate.ts).
9. **Log.** Every row and every file written is appended to `probe-out/queue/repin-auto.log`. `--dry-run` writes nothing.

Usage: `node tools/builds.ts register m1212c --lineage integration`, or by hand `node tools/harness/repin.ts --auto m1212c [--dry-run]`.

Relation to propagate.ts (docs/377): propagate merges ledger fixes into each waiting line, rebuilds, and repins that line to its own `<line>-p<n>` set before the queue starts. Auto-repin moves queues to a newly registered set of their lineage at registration time. Both use `repinText`.

## Static review (against this design)

- Superseded detection uses builds.json order, and register stamps exact tags plus `<set>-*` ts3fixes variants only (`setEntries`). A set named `m1-lane` registered by its asi is not treated as a variant of `m1`. [verified] self-test.
- keepPin: `pinned()` replaces every `pinReason` check in repinText / unitPairs / deepMap / livePins. `--include-pinned` drops only `pinReason`, so a keepPin job stays pinned. [verified] self-test (keep.json).
- Running job untouched: only `<name>-rp-<set>.json` and the marker are written for a `run` queue. queue.ts acts only after a job's row is written (after the STOP check, before the AI-usage pause) and only when `next` exists. [verified] self-test (run.json byte-equal). The queue.ts hook is one call, `repinBoundary` (tested: last job and dry run never take the marker); the repin self-test checks its place in the job loop by source.
- Dry-run failure: rows with `fail` lead to an early return before any write. [verified] self-test (all files byte-equal, no marker).
- regexCases: the existing versionPairs path. The auto self-test checks the new key matches its match line. [verified]
- Chain insertion: `splice` right after the current queue. `for...of` over the array visits it next. [verified] chain self-test.
- Mutants: repin.ts 19 killed / 0 survived, chain.ts 2 / 0, queue.ts hook 3 / 0 (killed by the repin self-test wiring check: hook in the job loop after the STOP check, breaks on the marker), builds.ts 3 / 0 (stampLineage). Recorded with gate-check.

## Pre-mortem

- **A worktree line runs an older queue.ts without the hook.** The marker is never taken and the queue finishes on the old build; chain.ts then closes the marker (the old behaviour, no harm). Mitigation: propagate the harness fix (fix-ledger row, scope all) so each waiting line's worktree gets the hook.
- **Queues listed only in a bash chain script** (`chain-*.sh`, `.sh.hold` in backlog) that live in a worktree are not seen. Queues in the main `tools/harness/queues` and `backlog/` are. chain.ts chains are seen.
- **Half-registered set.** `register` before every `add` (asi only) repins the asi key only: repinText repins a key only when the new set has that entry. Register after the last `add`. A second `register` finishes the rest (stamping is idempotent).
- **One bad candidate blocks all.** A stale queue whose dry-run fails refuses the whole repin. That is intended ("refuse on any dry-run failure"). The log names the queue: fix it or give it `"repin": false`, then re-run `repin.ts --auto <set>`.
- **Marker for a queue name used twice** (same base name in two worktrees): the marker stores the absolute queue path and `takePending` / `pendingNext` compare it, so the other queue ignores it.
- **The chain stops between queues** (`--stop-on-fail` with a failed job before the boundary): the inserted remainder does not run. That is the chain's own rule; the copy stays for a hand rerun.
- **Long dry-runs.** Each queue.ts `--dry-run` takes up to 600 s; with many matching queues the register call takes minutes. It runs synchronously in `register`, with a 1 h cap.

## Tests

`node tools/harness/repin.ts --self-test` (autoSelfTest: superseded, setEntries, livePins, candidates with live / dead / ended chains, refusal, dry-run mode, no-lineage set, keepPin, other lineage, mixed lineages, started queue, backlog, worktree wait queue, running queue copy + marker, worktree builds.json union, takePending once, pendingNext insert + close, untaken marker). `node tools/harness/chain.ts --self-test` (remainder runs right after its queue). `node tools/builds.ts --self-check` (lineage format).
