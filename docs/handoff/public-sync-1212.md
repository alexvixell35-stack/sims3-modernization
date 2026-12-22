# Public sync 2026-12-12: CI failures of PR 1060

Do not name the held-back recording tool in this file: the sync refuses any file that does (`banned` in tools/public-strip.json).

State: public PR 1060 is open and blocked (CI run 48945228474, job `node`). Never merge it with --admin. Master 0b536f7ba is merged into this branch.
The log shows FIVE failures, not four; three are caused by the scrub and strip, not by Linux.

| Check | Cause | Linux (docker node:22.18-bookworm, stripped + scrubbed tree) |
|---|---|---|
| proctree | killTree killed only the pid on POSIX; then the check deadlocked on a circular import | pass |
| gate-check | same killTree; then `git notes` had no identity in its temp repo | pass |
| reap-watchers | the scrub rewrote a made-up home path; then the fixture used pid 1 as a live parent; orphans adopted by systemd --user or WSL /init were missed | pass |
| selftest-all (missed before) | selftest-pure.txt listed tools/mts-helper files, which are export-ignored | pass |
| queue-wiring-selftest | the scrub rewrote a regexCases line; then the dry-run refused without game-copy, worlds and reach keys | pass (18 s on the container file system) |
| release/experimental.ts (new) | its home-path test used the name the scrub list now exempts (`someone`, this branch); failed on Windows too | pass |
| selftest-all, second cause | `--failed` ran against base `master`; a CI checkout has no master ref (hidden behind the mts-helper failure) | pass |

publish-public, queue and waitfor self-checks also pass there (queue before the last queue.ts edit). macOS is unverified (same `ps` code path).

The 300 s limit of queue-wiring-selftest was no hang: the tree was a Windows bind mount, where every file read is slow (170 s alone with
35 s CPU, over 300 s next to other work). On the container's own file system it takes 18 s. Never bind-mount the tree for these checks.

Local CI run, like build.yml job `node`: `git archive HEAD`, `publicStrip()` and `scrub()` from tools/publish-public.ts, tar the result, unpack it
inside node:22.18-bookworm (not root, `--init`), `git init` + one commit, detached HEAD, NO master branch, then `node tools/selftest-all.ts --ci`.
Detached HEAD matters: it runs the TIMING checks, as CI does. Differences left: ubuntu-latest has pwsh, gh and docker, the node image has not.

Result 2026-12-12 on f4a4bfe9c (2 CPUs, 5 min): 306 PASS, 0 FAIL, 0 TIMEOUT, 235 SKIP (nearly all need Windows csc), exit 0. waitfor took 37 s of its 60 s limit.

`queue.ts --dry-run` without `--no-preflight` still refuses there (exit 2). A real run refuses by code reading only: the waiver needs both flags.

## Left
1. `run-mutants.ts` for proctree, queue, queue-wiring-selftest, reap-watchers, gate-check, selftest-all. Not while another worktree runs mutants:
   repairInflight() has no liveness check and reverts the other run's live mutant (seen 2026-12-12 16:12 in compile-repin-1212).
2. Full `selftest-all.ts --timing` on Windows, gate-check --base master, merge to master (game and chains idle), then
   `node tools/publish-public.ts sync --message-file <f> --yes`. That opens a new PR; close 1060 when it merges.
