# 377. Fix propagation: every queued test line gets every triage fix

2026-12-05, harness tooling only, no game run. Branch `feature/propagate-1205`. Tool: `tools/harness/propagate.ts`, hooked into `tools/harness/chain.ts`.

## Why

On 2026-12-05 a whole chain failed again on bugs that were already fixed: its lane builds were old and its worktree junctions were missing. Rodney's rule (memory "repin queued on every fix", reinforced 12-05): every fix found in triage goes into every test line that still has queued jobs. That covers game code, harness and repro fixes, and setup fixes. Until now an agent copied each fix by hand. propagate.ts does it by script. It spends agent tokens only on a merge conflict that the known-conflict rules cannot resolve.

## Fix ledger

`docs/data/fix-ledger.jsonl` holds one row per fix: `{at, branch, commit, kind: game|harness|setup, scope, note}`.

- **Who writes it:** triage agents call `node tools/harness/propagate.ts add <branch> --kind <k> --scope <s> [--commit <c>] [--note <t>]`. The row goes into the main checkout's ledger. `--commit` pins the fix commit; it defaults to the branch tip. Pin it when the branch tip is a lane-only repin commit.
- **Scope:** a fix applies to a line when its scope is `all`, or when a comma-separated token is part of the queue name or the worktree's branch name. For example, `clouded` matches `clouded-integ-1205b` and `clouded-npchome-1205`. A `release/*` branch is the exception: it takes a fix only when a token is the full branch name (`release/v035`), because every commit there ends the gate stamp and changes the tested product.
- **Merge order:** fixes merge in ledger order.

## Run

`node tools/harness/propagate.ts run [--dry-run] [--line <spec|name>] [--no-agent] [--session <url>]`

1. **Lines:** the tool reads `probe-out/queue/chain-*.json`. Each queue with status `wait` in a live chain is a line. It skips:
   - a queue whose worktree has a running queue,
   - a queue in the main checkout (propagate those by hand),
   - a worktree with a merge in progress or uncommitted tracked changes.
2. **Merges:** for each in-scope fix that is not yet an ancestor (`git merge-base --is-ancestor`), the tool runs `git merge --no-edit` with a gitmoji message. The message ends with `Assisted with AI` and, from `--session` or `PROPAGATE_SESSION`, the `Session:` line.
3. **Known conflicts:** first `tools/agent-merge.cjs` (counters, registry, docs/51, PLAN rows, the tuning XML). Then:
   - `docs/data/builds.json`: union of the entries by name,
   - `docs/index.md` and `*.jsonl`: keep both sides,
   - the `TS3NATIVE_VERSION` define in `native/ts3native/ts3native.cpp`: keep ours, because the rebuild sets it again.
4. **Rebuild:** the tool rebuilds only what the line's queue pins and what changed since the line's last good head:
   - `native/ts3native/*` (not .ini/.md): `build.cmd`, with the version set to `<x.y.z>-<line>p<n>`, letters and digits only, the form `builds.ts asiVersion` reads,
   - `ts3native.ini`: copied into the set,
   - `mods/ts3fixes` or `build-fixes.ts`: `build-fixes.ts --tag <set>`. The old package's tunings are carried over as `--on k=value` wherever the new defaults differ, and the tool asserts the carry-over after the build,
   - `mods/ts3agent` or `build-agent.ts`: `build-agent.ts`.

   Each build gets `TS3_BUILD_DIR=<worktree>/build/propagate/<set>`. The files are copied to `game-copy/<kind>.<set>` and registered in that worktree's `builds.json` as set `<line>-p<n>`. If native did not change, the old asi is registered again under the new set name, because repin.ts needs `ts3native.asi.<set>`. Before building, the tool runs the worktree's own `queue.ts --dry-run`, which heals the game-copy junction and `build/` (bugfix/worktree-heal-1205).
5. **Repin and commit:** `repin.ts <set> --queues <line>` (version read-back regexes included), then `queue.ts <queue> --dry-run`, then a commit, then `git push dev HEAD:<branch>`. The push uses `$PERSONAL_GITHUB_TOKEN` through `GIT_CONFIG_*` env when set, so the token is never in argv. It never pushes to `pub`.
6. **Harness-only merges:** no build and no repin. The queue runs the worktree's own `queue.ts`, so the merged harness code is live.

## Conflicts that are left

- **Ticket:** after `git merge --abort`, the tool writes `probe-out/propagate/<line>-<fix>.md` with the conflicting files and up to 200 diff lines.
- **Agent:** then ONE headless agent runs: `claude -p --model sonnet --max-turns 30 --permission-mode acceptEdits`, allowed tools Read/Edit/Write/Grep/Glob/git/node, 20 min timeout, windowsHide. Its fixed prompt says: resolve the merge in that worktree, keep both behaviours, run the self-tests of the touched scripts, commit; never push, arm, run the game or touch another worktree. The tool counts the agent as successful only when the fix is in HEAD and no merge is left open.
- **Usage pacing:** no agent runs when `~/.claude/usage-latest.json` is at or above `PROPAGATE_USAGE_MAX` % (default 90). Then the tool writes the ticket only.
- **Blocked:** the second failure on the same line x fix pair (auto-resolve plus agent, or two `--no-agent` runs) marks the pair blocked in `probe-out/propagate/state.json`. The queue keeps its pin. The chain status shows `propagate: <line>: ... BLOCKED <fix>: conflict, ticket ...`. Clear it with `propagate.ts unblock <line> <commit>`.

## Build failures

A build failure never leaves a half-built set pinned:

- The tool restores its own edits (version define, builds.json, queue file). The merges stay.
- The result line says `WARNING build failed, queue runs on its existing pin: ...`.
- The line's last good head is not moved, so the next run tries the build again.
- If the tool is killed mid-build, the next run restores those three files first (`building` flag in state.json).

## chain.ts hook

Before each waiting queue, after the run lock is taken (so no game runs during the build) and before the queue is marked `run`, chain.ts runs `propagate.ts run --line <spec>`:

- **Time box:** `TS3_PROPAGATE_MIN`, default 45 min.
- **Off switch:** `TS3_PROPAGATE=0` turns the hook off.
- **On failure or timeout:** the hook aborts any merge left open in the worktree and logs `WARNING propagate.ts failed (...): queue runs on its existing pin`. The queue then starts as before. Chains that are already running use the chain.ts they started with, so the hook takes effect only for chains armed after this branch is merged.

## Status

`propagate.ts status` prints a table of line x fix: `merged`, `pending`, `conflict` (one failure), `blocked`, or `-` (out of scope).

## Self-tests

`propagate.ts --self-test` uses temp git repos and a worktree. It covers:

- a clean merge followed by a build and a repin commit with the trailers last,
- ancestor skip,
- an out-of-scope fix,
- builds.json and index.md auto-resolution,
- a real conflict: ticket, then an agent stub via `PROPAGATE_AGENT_CMD` resolves it,
- an agent failure leading to blocked (and `--no-agent` blocks on the second run),
- a build failure: pin kept, edits restored, retried next run,
- a dirty worktree skipped,
- line listing: a running queue's worktree, the main checkout, dead and ended chains are never touched.

`chain.ts --self-test` covers the hook order and the warning line.

## Limits

- **Two pins of one kind:** a queue whose live jobs pin two different asi or ts3fixes builds is not rebuilt. The result says to repin by hand.
- **Unknown pin names:** the builds.json entries are written by propagate.ts with repin.ts names (`ts3native.asi.<set>`, `ts3fixes.package.<set>`, ...). Pins with other names are not read.
- **Base drag (fixed 2026-12-05):** a ledger row carries `base` (merge-base with master, or `add --base`). A line that contains it gets a merge; any other line gets only `base..commit` cherry-picked with `-x` (patch-id filtered, so a fix is never picked twice). A conflict on a pick follows the same ticket and agent path and rolls back only that fix.
- **Partial progress (fixed 2026-12-05):** a conflict aborts only its own fix; fixes merged before it are still built, repinned and committed. A queue whose jobs all carry a `pinReason` (a consolidated line) used to look pin-less, so nothing rebuilt: its pins now count and repin swaps them by text, because repin.ts skips such queues.

## Skip fixed failures (2026-12-08, `tools/harness/skip-fixed.ts`)

Problem: a running chain keeps the build it started with. After a triage fix lands, later jobs of the same chain hit the known failure again (clouded-1207r1f: `bp-clouded-proxy` failed at the careers step, then `bp-clouded-rhhh` failed at the same step and spent 31.6 min on it). propagate runs only at queue start, so the check runs per job inside queue.ts.

- **Record:** a ledger row may carry `fixed: FailSig[]`, `FailSig = { job, world, cmd?, args?, mustMatch?, logRe? }` (`world` `*` with `--any-world`). Triage writes it with `propagate.ts add <branch> --kind .. --scope .. --queue <queue.json> --job <id> --fail "<FAIL text>" [--any-world]`. The FAIL text is parsed (`repro step <cmd> answer does not match /<re>/: `, else `events not fired: log /<re>/ N lines (want`); step args and world come from the job's repro in the queue's own checkout (world = the first `load_world` step's `args.file`). On a commit already in the ledger the signature is added to its row.
- **Gate:** queue.ts calls `skipFixedGate` before each job (try/catch: an error means the job runs). Only ledger rows with `fixed` count, so it is opt-in per record. `TS3_SKIP_FIXED=0` turns it off.
  - **skip:** a hard step with the same cmd, mustMatch and args (or a `logRequire` key equal to `logRe`) in the same world (or `*`) AND the fix is provably not in the job's build. Verdict `N/A: SKIPPED-FIXED <branch> <commit>: ...`, the job goes to the deferred list, the queue continues. Only inside a live chain (`liveChainOf`: a live `chain-*.json` whose `run` queue is this file); outside one it only logs "would skip".
  - **known:** a `soft` or `optional` step matches: the job runs, `row.knownFixed` is set and logged.
  - **ambiguous (runs, logged):** other world, other args, fix in the build, or any "unknown".
- **Fix in the build (`fixInJob`):** the fix's changed files (`base..commit`) map to pins with `needsOf`; each pinned build's builds.json `commit` is tested with `containsFix` (ancestor of the commit, or `rev-list --right-only --cherry-pick` empty = cherry-picked). Files under `tools/` (repros.json, harness) are tested against the worktree HEAD. A pin without a `commit`, a missing commit or nothing pinned = unknown = the job runs. Any part missing = not in the build.
- **Deferred list:** `probe-out/queue/<chain>-deferred.json` (`{chain, jobs:[{at,cwd,queue,job,fix,sig,why}]}`, deduplicated on cwd|queue|job). `node tools/harness/skip-fixed.ts deferred <chain>` prints `<worktree>:<queue>?--only=a,b` chain specs for the merger's repin. `chain.ts status` shows `deferred: N job(s)`.
- `skip-fixed.ts check <queue.json> [--job id]` is a dry run.
- Self-test: real lines from chain-clouded-1207r1f (careers: bp record skips bp-rhhh and leaves sv-rhhh ambiguous; `rhhh parked 0`: sv record leaves bp ambiguous, `*` skips, sv-proxy has no rhhh step; the soft desim step gives known), `containsFix` on a temp repo (ancestor, cherry-picked, absent, missing), deferred round trip, `liveChainOf`, the gate and `makeSig`.
- Merge timing: harness code; merge to master only at a chain gap. Running chains use their worktree's queue.ts and pick this up after the merge plus `propagate.ts add feature/chain-skip-fixed-1208 --kind harness --scope all`.
