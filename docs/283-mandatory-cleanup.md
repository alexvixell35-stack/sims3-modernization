# 283. Mandatory disk cleanup (worktrees, build intermediates, harness saves)

2026-11-17. Branch `bugfix/mandatory-cleanup-1117`. Tool: `tools/harness/cleanup.ts`. Skill: `.claude/skills/ts3-cleanup/SKILL.md`.

## 1. Why

On 2026-11-17 drive C: reached 0 bytes free and broke builds and game runs. The space went to about 120 Apex/GI/DXVK worktrees under `game-copy/rewind-bridge-1115` (2-3 GB each), agent worktrees under `.claude/worktrees`, build intermediates, `ApexRunner-*` and other harness saves, crash dumps (1.5-2.3 GB each) and frame folders. Nothing removed finished work's worktrees or old artifacts automatically. Cleanup is now part of the code paths that create and finish work, and of every game run.

A one-off sweep the same day also removed a fresh agent worktree (no commits yet, so its HEAD was "merged"). Because of that, the worktree rule below protects worktrees that have a recent checkout or an agent reservation [verified: it happened to this branch's worktree].

## 2. What `cleanup.ts` removes

Every mode is a dry run unless `--apply`. A dry run prints the plan with sizes. Each line also goes to `probe-out/cleanup/<date>.log` in the main checkout.

| Mode | Scope | Removed only when |
|---|---|---|
| `worktrees` | this repo's `.claude/worktrees/*`, and every worktree of the separate repos under `game-copy` (`game-copy/*/.git`, `game-copy/*/*/.git`: Apex, GI, DXVK, remix; each repo's own git) | the branch is merged into a target (this repo: `master`; other repos: `feature/realtime-gi`, `main`, `master` and their `origin/`; `--target` overrides), or its PR is merged or closed (`gh pr list --head`, `GH_TOKEN=$PERSONAL_GITHUB_TOKEN`, 60 s) **and** `git status` is clean **and** no commit is outside the remotes and targets **and** neither the path nor the folder name appears in a running process's command line, a running chain script (`probe-out/queue/*.sh`), a queue json those name, or `job-running` **and** the worktree is not git-locked **and** it has no agent reservation (`docs/data/registry-reservations.json`) younger than 24 h **and** no commit or checkout in the last 2 h |
| `builds` | every worktree and main checkout of the repos above, unless a process names it or an intermediate was written < 30 min ago | git-**ignored** intermediates only: `obj` dirs next to a `.csproj`/`.vcxproj`/`.sln`, `*.tlog` dirs, meson `*.p` dirs next to `build.ninja`, files `.obj .o .iobj .ipdb .pch .ilk .idb`. Outputs (`.asi .dll .exe .pdb .package`) and tracked files stay. Never follows a link, never enters a nested repo, `game-copy` or `probe-out` |
| `saves` | live `Saves/` (every save, §8; `--harness-only`, the queue-end sweep, `all` and the gate: only `ApexRunner-*`, `Matrix-*`, `QuitCrash-*`, `QuitStop-*`, `Repro-<tag>-HHMM*`), `.sims3` and `.sims3.backup` as one save; `probe-out/{queue,profile}/*-frames`, `probe-out/rewind-*`; dumps: `.dmp` under `probe-out/dumps` (any depth), `probe-out/*.dmp`, `%LOCALAPPDATA%\CrashDumps\{TS3W,NvRemixBridge}*` | saves: the §8 rules (a backup holds the save unchanged, not baseline/story/referenced, not the newest 2 of its family). Artifacts: older than `--days` (default 3) and not referenced (as above). Dumps: deleted once `<name>-stacks.txt` holds cdb stacks (`dump-stacks.ts` extracts them first); no stacks after `--days`: deleted; a `keep` file in the folder or the name in docs/ keeps it. Each delete logs its path relative to its dump dir and its size; dry run unless `--apply`; never through a junction/symlink (game-copy is one in worktrees) and never outside those dump dirs. |
| `backups` | backup roots (§7: `D:\Sims3-backup`, `Documents\Electronic Arts\ts3-save-backups`), `Documents/ts3-backup-gate-*`, `game-copy/backups/*` | older than the newest 2 scoped `docs-*` / newest 1 `*-full` per root (gate and game-copy backups: newest 1); baseline sets (`spring-`, `Baseline`, `pre-fixes`, `2026-10-11`, `saves-2026-10-14`, `test-saves`) and other names never; a family always keeps one |

`--branch <b>` (used by `agent-merge.cjs finish`) names one worktree. It skips the 24 h and 2 h guards, because the merger has just finished that work. Any other blocker gives exit 1 with the reason.

Worktree removal uses `tools/worktree-clean.ts` `removeWorktree`. It unlinks a `game-copy` junction first (the link only, checked as a reparse point, with its target checked afterwards), refuses a worktree with real files in `game-copy` or other links inside, then runs `git worktree remove --force` and `git worktree prune`. It never recurses through a junction.

## 3. Where it is mandatory (code)

| Path | What runs | Failure |
|---|---|---|
| `tools/harness/queue.ts` start (not `--dry-run`, not the smoke child) | `cleanup.ts gate` | exit 5, `STOP: not enough free disk space` before any job |
| `tools/harness/queue.ts` start, before the smoke child (not `--dry-run`) | `backup-docs.ts --tag <queue>` (`--full` when a job has `run.matrix`) | exit 5, `STOP: user-folder backup failed` |
| `tools/harness/queue.ts` end | `cleanup.ts saves --apply --harness-only`, then `backups --apply` | logged (`end sweep:`), the exit code does not change |
| `tools/harness/apex-run.ts` start, before Bin is touched | `cleanup.ts gate`, then `backup-docs.ts --tag apex-run` | exit 2 `refused: not enough free disk space` |
| `tools/harness/night-run.ts --close`, before apps are closed | `cleanup.ts gate` | exit 2 |
| `node tools/agent-merge.cjs finish <branch>` after the merge commit | branch must be in HEAD with no merge in progress, then `cleanup.ts worktrees --apply --branch <b> --target HEAD` | exit 1 with the reason (not merged, dirty, unpushed, locked, used by a chain, REFUSED junction); then `cleanup.ts lane` and `backups --apply` |
| `agent-merge.cjs` conflict resolver | prints the `finish` command for the branch in `MERGE_MSG` | reminder only |
| `tools/selftest-all.ts` | `cleanup.ts --self-check` (found automatically) | FAIL |

**Gate thresholds:** free space below **60 GB** (`--auto-gb`, env `TS3_CLEANUP_AUTO_GB`) runs `cleanup.ts all --apply`. If free space is still below **20 GB** (`--min-free-gb`, env `TS3_CLEANUP_MIN_GB`), the gate refuses (exit 3) and names the next step. The drive checked is the one holding the main checkout (`statfs`).

Agents (AGENTS.md "Rules"): run `node tools/harness/cleanup.ts gate` before every `git worktree add` (this repo and the Apex/GI/DXVK repos). After a branch is merged, or its PR is opened and pushed, run `node tools/harness/cleanup.ts worktrees --apply --branch <b>`. Chain scripts start with `node tools/harness/cleanup.ts gate || exit 1`. The Agent tool's own worktree isolation cannot be hooked, so that part stays a rule.

## 4. Self-check

`node tools/harness/cleanup.ts --self-check` (about 13 s) builds a temp repo and checks:

- regexes against real names and lines, with match and non-match cases: temp save names, GitHub origin URLs, queue json mentions in chain lines, worktree-name references, intermediate extensions
- a dry run changes nothing
- a fresh worktree is kept by the 2 h guard
- a merged clean worktree with a `game-copy` junction is removed and the junction target's files survive
- a merged worktree of a separate repo under `game-copy` is removed with that repo's git
- worktrees that are unmerged, dirty, named by a running chain's queue, reserved or git-locked are kept, each with its reason
- a worktree is removed once the chain ends
- "PR merged" with only local commits is kept
- `--branch` on a blocker gives exit 1; `--branch` ignores the reservation guard; a branch with no worktree gives exit 0
- builds: ignored `.obj/.pch/.p/obj` are removed, while `.asi`/`.dll` outputs, a tracked `mesh.obj` and the files behind a junction stay; a fresh intermediate skips the worktree
- saves: the older member of a family is deleted and the newest kept; a Baseline save is kept; a save named by a running queue is kept; an old dump is deleted and a new one kept; dumps: stacks present = deleted, keep marker / lock-only text / young without stacks = kept, a dump behind a junction or outside the dump dirs is skipped, a dry run deletes nothing and logs `would delete dumps/<rel> <size>`

`node tools/agent-merge.cjs --self-check` adds two checks: `finish` refuses a branch that is not merged into HEAD, and the `MERGE_MSG` branch regex matches real lines and rejects non-matching ones. `tools/worktree-clean.ts --self-check` is unchanged and still passes after `removeWorktree` was extracted.

## 5. Known limits

- A PR that was squash-merged and whose remote branch is gone keeps its worktree, because its commits are on no remote. Remove it by path with `node tools/worktree-clean.ts <path> --yes` after a manual check.
- Reference matching works on text. Any mention of a worktree's folder name in a running chain counts, comments included. This errs toward keeping.
- `builds` in the main checkout is skipped while any process command line names the main checkout path, which is usually the case during a chain.

## 6. Leftovers: %TEMP%, raw probe-out data, game-copy copies, dropped lanes (2026-11-23)

Branch `feature/cleanup-auto-1123`, tooling only. On 2026-11-23 `%TEMP%` held 165 GB in 38,712 entries [verified: counted], `probe-out/profile` + `probe-out/queue` ~22 GB and `game-copy` 65 GB (cc-synth 25.9 GB, rewind-bridge-1115 16.1 GB, compat-mods 11.0 GB) [verified: measured]. Nothing removed them.

| Mode | Scope | Removed only when |
|---|---|---|
| `temp` | top-level entries of `%TEMP%` (`TS3_TEMP` overrides) whose name starts with a prefix in `TEMP_CLEAN`: only `frida-` (Frida's own helper dirs) and `ts3-publish-` (`tools/publish-public.ts`), Rodney 2026-11-23. Every other prefix our scripts create stays. The creator list in the log comes from a scan of `tools/` source (`mkdtemp(join(tmpdir(), 'x-'))`, `join(tmpdir(), \`x-${pid}\`)`, python `mkdtemp(prefix='x-')`, ps1 `$env:TEMP "x-..."`) and widening the set is a one-line change. The rest of the name must be `[\w.-]+` | newest file inside older than `--temp-days` (2), no junction/symlink inside, not named by a running process / chain / queue. A locked or AV-held entry (EPERM/EBUSY/EACCES, Kaspersky on `.tmp`) is skipped and counted, never fatal |
| `probe` | raw per-job data in `probe-out/{profile,queue}`: `-frames.csv -hitches.jsonl -seconds.csv -freezes.jsonl -simstack.jsonl -activity.jsonl -moved.jsonl -shadow.jsonl -autshadow.jsonl -machine.jsonl -samplers.jsonl -probe.log`. Results (`<queue>-<date>.jsonl`), logs, json, reports, gifs and chain scripts never match | older than `--probe-days` (14), not of a queue a running chain / queue / `job-running` names, and neither the file name nor its job stem (name without the raw suffix) is a token anywhere in `docs/` (any depth: results, crashes, ledger), `PLAN.md`, `README.md` |
| `gamecopy` (by name only; not in `leftovers` / `all`: Rodney 2026-11-23 keeps cc-synth and compat-mods) | `game-copy/cc-synth/<set>` (generated by `cc-gen*.ts`, rebuilt with the same `--seed`); `game-copy/compat-mods/<mod>` (MTS downloads) | cc-synth: unused > `--gc-days` (14) and not named by a running chain/queue or by a queue json / chain script written in the last `--gc-days`. compat-mods: every `docs/data/compat-matrix.csv` row for the folder has a recorded verdict (`no overlap`, or `overlap` with a status) and no running or recent queue names it |
| `leftovers` | `temp` + `probe` | also part of `all` (so the < 60 GB gate runs it) |
| `lane --branch <b>` | `game-copy/<name>` copies of the lane's builds (`docs/data/builds.json` names ending `.<lane>`, `.<lane>b`, `.<lane>-x`; lane = branch name without `feature/` and an issue number) | not a link, not named by a running or recent queue. Hashes stay in builds.json |
| `dropped --branch <b>` | `lane` + the branch's worktree (any repo) even unmerged + the lane's raw probe-out outputs at any age | worktree: clean, not locked, not referenced, and the branch ref exists (it is never deleted, so every commit stays reachable). Docs-linked raw files stay |

Automatic hooks:

| Path | What runs |
|---|---|
| `tools/harness/queue.ts` end (via `sweepSaves`, queue.ts itself unchanged) | after `saves --apply` and `worktrees --apply`: `leftovers --apply` in its own child (60 min timeout); the end-sweep line gets the freed totals |
| `node tools/agent-merge.cjs finish <branch>` | after the worktree is removed: `lane --apply --branch <b>` (a non-zero exit is reported, finish still succeeds) |
| design judged not good | by hand: `node tools/harness/cleanup.ts dropped --branch <b>` (dry run), then `--apply` |

Chains run queue.ts per queue, so every chain also gets the end sweep.

### 6.1 First dry run (2026-11-23, nothing applied)

| Category | Would free | Count | Kept |
|---|---|---|---|
| temp `frida-*` | 83.1 GB | 2,247 | 565 newer than 2 d |
| temp `ts3-publish-*` (`tools/publish-public.ts`) | 18.5 GB | 3,169 | 238 newer |
| temp `ts3-diag-selfcheck-*` (`tools/diag/ts3-hang-diag.ps1`) | 0.4 GB | 3 | |
| temp `jit-replay-*` (`tools/jit-replay.ts`) | 0.2 GB | 205 | 3 newer |
| temp `mts-key-*` / `mts-root-*` (`tools/mts-helper/cli/chrome.ts`), `install-lot-*` (`tools/install-lot.ts`), 15 more prefixes | < 0.1 GB | ~2,600 | `ts3-cleanup-check-*` / `wt-clean-check-*` with a junction inside kept |
| probe-out raw files > 14 d | 14.1 GB | 17,160 | 421 linked from docs, 7,675 younger |
| game-copy cc-synth (11 sets incl. `.il` cache) | 5.2 GB | 11 | `cc-2k`, `cc-2k-v2`, `many-mods-cc`, `pkgs-2000`: named by a queue < 14 d |
| game-copy compat-mods (verdict recorded) | ~2.1 GB | 87 | 234 without a recorded verdict |
| total | ~124 GB | | |

Rodney's decision on this list (2026-11-23): clean `frida-*`, `ts3-publish-*` and the probe-out raw files; keep the other temp prefixes, cc-synth and compat-mods. The code now does exactly that (`TEMP_CLEAN`, `gamecopy` left out of `leftovers` / `all`). The first real `leftovers --apply` ran the same day (§6.3).

Not ours, never touched: `%TEMP%\claude` (17 GB), `remoteIpMoProxy_*` (PowerShell compatibility sessions, ~4 GB in 20k entries), `gi-triage-build`, `pv-*`, `flow-ui-*`, `4edm*` and other names no tool of ours creates [verified: no source match]. `hotspots-st-*` (57 entries, ~0 GB) has no creator on master any more and stays.

`game-copy/rewind-bridge-1115` (16 GB) is Apex/GI worktrees: `worktrees` keeps 36 of them as "not merged and no merged/closed PR" and many more as dirty. Those are parked or dropped designs: they go only with `dropped --branch <b>` once someone names the branch as dropped.

### 6.3 First apply (2026-11-23, approved by Rodney, nothing running: track.ts status no job/game/chain/queue)

`node tools/harness/cleanup.ts leftovers --apply` freed 115.6 GB [verified: log `probe-out/cleanup/2026-11-23.log`]: temp `frida-*` 2,247 entries 83.1 GB (565 newer than 2 d kept), `ts3-publish-*` 3,173 entries 18.5 GB (267 newer kept), probe-out raw 17,162 files 14.1 GB (421 linked from docs, 7,673 younger kept). 0 entries locked (no EPERM). Free space 94.2 GB before, 217.4 GB after.

### 6.2 Known limits

- Temp entries with a junction inside (killed self-check fixtures) stay; remove them with `node tools/worktree-clean.ts <path> --yes`.
- The probe rule judges a raw file by name tokens. A doc that cites only a queue name (not the job file or stem) does not keep that run's raw data past 14 days; worst-hitches / route-stutter re-analysis of such runs needs a rerun.
- `gamecopy` by name: deleted compat-mods folders must be downloaded again for a `compat-scan.ts` rescan or a `mod-set.ts` set that uses them.
- `lane` matches build names by the branch's lane tag; a build named with a different tag is not found.

## 2026-11-29: why the sweeps freed 0 GB at 72 GB free

- **Worktrees:** merged branches stayed for `uncommitted changes` that were only `docs/ai-usage.md`, `docs/data/change-ledger*.jsonl`, CRLF-only noise (`CheckLiveMap.cs`) and untracked queue results. `dirtyReal` now ignores those; untracked `docs/data/results/*.md` and `tools/harness/queues/*.json` are copied into the main checkout before the worktree goes. Real edits still block.
- **Backups:** nothing rotated them. New mode `backups` (part of `all`): `ts3-save-backups/*-full` newest 2 (newest 1 since §7), `Documents/ts3-backup-gate-*` newest 1, `game-copy/backups/*` newest 1; other names (baseline saves) are never touched.
- **probe-out:** default age 14 d -> 7 d (docs-linked files still stay). Gate: auto sweep < 60 GB (was 30), refuse < 20 GB (was 15).

### 6.4 Rule changes 2026-12-07 (branch `bugfix/cleanup-rules-1207`)

On 2026-12-07 C: was at 122 GB free with ~28 GB of old worktrees, ~16 GB of `ts3-publish-*` / `frida-*` in %TEMP% (973 dirs, ~456 made in the last 24 h) and ~16 GB of `rewind-bridge-1115`. Why the sweeps missed them [verified: dry runs]: temp kept everything under 2 days; worktrees stayed on "probe-out not digested" or "no merged PR" although their branch was long pushed; `game-copy` experiment copies had no rule.

| Rule | Change |
|---|---|
| `temp` | age gate 2 h (`--temp-hours`, was `--temp-days 2`); live-process check, link check and the two prefixes unchanged |
| `tools/publish-public.ts` | the producer: `publish()` made its `ts3-publish-XXXX` dir and never removed it on an error, on a dry run, or in its own self-check (4 leaks per `--self-check`, which `selftest-all` runs in every agent and queue). Now removed in a `finally` on every error and on `--yes`; only a successful dry run keeps the clone (the CLI prints its path). Self-check asserts the temp root holds nothing after failures |
| `worktrees` | a branch whose commits are all on a remote (remote-tracking refs; `git fetch` first for a fresh answer), tree clean, idle > `--days` (3; idle = newer of HEAD commit time and worktree creation) counts as done; the newest `--keep-newest` (40) stay regardless. A worktree's `probe-out` no longer blocks: it is archived first (tar.gz, verified with `tar -tzf`) to `D:\Sims3-backup\worktree-probe-out\<name>.tar.gz`, else `probe-out/archive/worktree-probe-out/`; an archive error keeps the worktree. Dry run: `git status` of every worktree runs in parallel (`prefetchStatus`) and the per-worktree `gh pr list` is skipped when the commits are on no remote (it could not free the worktree anyway) |
| `gamecopy` (also in `leftovers`) | `game-copy/rewind-bridge-*`, `apex-*`, `fix-review-*`: newest file older than `--gc-days` (14) and the name in no queue json (`tools/harness/queues`, `probe-out/queue`, any age), `docs/data/builds.json`, `tools/*.ts` source (`queue.ts` reads `rewind-bridge-1119/install/fork.json`) or running process; nested repos and copies with a link inside stay |
| `probe` | `probe-out/mod-audit-*` of the main checkout: the same age + not-referenced rule |
| `outside` (count in `leftovers`) | report only: `boundless-atlas*` and `ba-*` roots beside the repo, sizes with `cleanup.ts outside`; never deleted |

Self-check: 3 h temp dir goes and a 1 h one stays; the publish self-check leaves nothing; pushed worktree kept at < 3 d, removed at 10 d, newest N kept, dirty and local-only commits kept, branch ref kept; probe-out archived and readable; prefetched status equals serial status; game-copy prefix cases (process, queue json, tool source, builds.json, young, foreign name, nested repo); mod-audit; outside report.

## 7. One user-folder backup: `backup-docs.ts` (2026-11-29)

Rule (CLAUDE.md, Rodney 2026-11-29): before a test, back up from `Documents\Electronic Arts\The Sims 3\` only `Saves`, `Mods`, `CurrentGame.sims3` and the top-level `.ini`/`.xml` files; a full copy only before a save-path patch test. Agents had made ad-hoc copies (22 GB full copies, duplicate 15 GB Saves copies on C:) and filled the disk. Nobody backs up by hand any more:

```
node tools/harness/backup-docs.ts [--full] [--tag <name>] [--root <dir>] [--dry-run]
node tools/harness/backup-docs.ts --self-check
```

- **Root:** `--root`, else `TS3_BACKUP_ROOT`, else `D:\Sims3-backup` when D: exists, else `Documents\Electronic Arts\ts3-save-backups`. Target `docs-<yyyymmdd-hhmmss>[-<tag>][-full]`, written as `partial-docs-*` and renamed when complete (a killed run leaves a partial that the next run deletes). `backup-docs.json` in it lists every file with size and mtime.
- **Skip:** the newest backup of the same kind (scoped / full) has the same file list, sizes and mtimes: nothing is copied, the line says `skipped: identical to <dir>`.
- **Space:** a file unchanged since the newest backups (same path, size, mtime) is a hard link to that backup's copy, so a repeat backup costs only the changed saves. Everything else is copied (mtime kept). It never hard-links to a live file: the game rewrites `Options.ini` and saves in place [inferred], and a write through the link would change the backup too. So on the fallback root (same volume as the user folder) the first backup is a real copy; later ones are links.
- **Refusals:** less free space on the root than the bytes to copy + 2 GB: exit 4. A file it cannot read (AV lock): exit 1, partial removed. Junctions/symlinks are not followed (listed in the result line).
- **Callers:** `queue.ts` start (before the smoke child; `--full` when a job has `run.matrix`, i.e. the save matrix; `--dry-run` prints the plan line), `apex-run.ts` start. First dry run on this machine: scoped set 2503 files, 20.2 GB, to `D:\Sims3-backup` (all to copy: no backup of ours yet).
- **Rotation (`cleanup.ts backups`):** per root `docs-*` scoped newest 2, `*-full` newest 1 (was 2); baseline sets (`spring-`, `Baseline`, `pre-fixes`, `2026-10-11`, `saves-2026-10-14`, `test-saves`) and other names are never listed; every family keeps at least one, so the only backup never goes. Each delete is listed. Runs at the queue end (`sweepSaves`) and in `agent-merge.cjs finish`. Sizes of hard-linked files count fully in the "freed" line (less is really freed).

## 8. Live `Saves` pruning: `cleanup.ts saves` (2026-11-29)

The live Saves folder was 15.7 GB (460 entries), mostly harness output (`Repro-*` 288 saves, `Matrix-*`, `ApexRunner-*`). One save = `X.sims3` + `X.sims3.backup`. A save is **kept** when any of these holds:

- `Baseline-*` or `Story-*` (queue.ts guards both);
- its name is a token in a queue json (`tools/harness/queues`, `probe-out/queue`) modified in the last 14 days, `tools/harness/*.ts`, `repros.json`, `docs/*.md`, `PLAN.md`, or a running chain/queue;
- it is one of the newest 2 of its family (`saveFamily`: harness names one family per prefix, `Repro`, `Matrix`, `ApexRunner`, `QuitCrash`, `QuitStop`, `ApexTest`; other names without the trailing `-N`/`-rN`);
- no `backup-docs.ts` backup (any root) holds every file of it with the same size and mtime;
- with `--harness-only`: its name does not match `TEMP_SAVE` (self-check cases).

Everything else is deleted, dry run unless `--apply`. `--apply` refuses while `TS3W.exe` runs or `job-running` names a live job (the `track.ts status` game/job lines). The queue-end sweep, `all` and the gate run it with `--harness-only`; a plain `cleanup.ts saves --apply` also deletes other backed-up saves past the newest 2 of their family.

First dry run (2026-11-29, nothing applied, no job or game): keep 415 saves (15.1 GB: newest 2 of family 26 / 1.1 GB, referenced 70 / 3.5 GB, baseline 17 / 0.6 GB, no backup holds it 302 / 10.0 GB), would delete 0. Against a manifest of the current folder (what the first queue-start backup will hold): would delete 302 saves, 10.0 GB (284 `Repro`, 18 `Matrix`), keep 113 (5.1 GB); `--harness-only` gives the same 302.

## 9. chain.ts and the queue preflight (2026-11-30)

Harness tooling, same rule as cleanup: scripts before agents (AGENTS.md "Token discipline").

- `node tools/harness/chain.ts start <name> [--stop-on-fail] <queue-spec>...` runs queues one at a time, detached, outside any AI session. A queue-spec is `path/to/queue.json` (this checkout) or `<worktree-dir>:<queue.json>` (cwd = that worktree, so its own queue.ts, `game-copy` junction and pinned builds). It prints the PID and the log `probe-out/queue/chain-<name>.log`; state is `chain-<name>.json` next to it.
- Before each queue it polls every 30 s until `track.ts status` shows no job, game or queue (and takes `chain-run.lock`, so two chains never start at once), then runs `node tools/harness/queue.ts <q>` and logs start / end / exit. A FAIL (non-zero exit) goes on to the next queue unless `--stop-on-fail`.
- `chain.ts status <name>`: current queue, done with exit codes, left. `chain.ts stop <name>`: kills the chain and its queue child by PID (no game close: `track.ts stop --after-job` is the clean stop). `track.ts status` lists a running chain as `chain-<name>.ts`; `track.ts stop|switch|wait-chain` treat it like a chain script.
- `queue.ts` preflight (also `--dry-run`, first second, before any job): `game-copy` must exist in the cwd (a worktree without it gets the junction to the main checkout's `game-copy`, logged); every pinned file a job names (`asi` unless `tested`, `iniBase`, `fixesPackage`, `agentPackage`, `extraAsi.asi`, `d3d9Dll`, `defaultIni`, `optionsIni`, `s3ppIni`) must exist; every repro id must be in `repros.json`. One `preflight: <job>: <key> missing: <path>` line per problem, exit 2. Past miss: `asi missing: game-copy/ts3native.asi.npm671-1129a` in a worktree without its junction (2026-11-29).
- Self-tests: `node tools/harness/chain.ts --self-test`, `queue.ts --self-check` (preflight cases), `track.ts --self-check` (chain.ts process classified as a chain).

## 10. Build-aware preflight: `preflight.ts` (2026-12-04, branch `bugfix/preflight-1204`)

About 65% of the 12-04 FAIL/hollow jobs were harness bugs: required log regexes written from source that no longer matched how the
pinned Atlas build words the line, and builds pinned before a fix. `node tools/harness/preflight.ts <queue.json> [--cwd <root>] [--all]`
checks a queue against the binaries it pins, no game, no model:

- **Log rules.** Every `extraAsi.logRequire` / `logForbid` (atlas.log) and job `logRequire` / `logForbid` (ts3native.log) regex is
  intersected (`regex-intersect.ts`, exact NFA product) with the line language of the pinned build: `log-formats.json` next to the asi
  when present (boundless-atlas manifest), else the asi's strings as printf formats (any module-tag prefix) and the pinned packages'
  #US strings (C# literals, `{0}` formats, concatenation fragments; managed non-ASCII is `_`, as IcAtlasLog writes it). Coverage: the
  share of the rule's literal letters that only a `%s` / `{n}` value could supply (module tag not counted). <= 60% OK, <= 75% WARN,
  more or no common line = FAIL. A lower-case rule word no build string holds = FAIL ("Rd registry census"). Forbid rules that cannot
  match = WARN (silent no-op) unless listed in `preflightGone` (queue or job). Runtime values cannot be checked statically
  (`G map sites 5/5` vs 13/13, internal call counts) [verified: self-check fixtures].
- **Pins.** `extraAsi.sha256` vs the file, modSet `set.json` `files[].sha256` vs the package, asi vs package build commit
  (`commit <sha>` in the version line / `atlas:script pkg=` line, once Atlas stamps it).
- **`atlasRequires`** (queue or job): Atlas commits the build must contain. Proof: commit stamp (`git merge-base --is-ancestor` in
  `../boundless-atlas`, `ATLAS_REPO` overrides), else commits in the set.json note; a commit authored after the asi build stamp = FAIL;
  else WARN unproven.
- **Wiring.** `queue.ts` (also `--dry-run`) runs it after reading the queue; FAIL refuses the start with exit 4 (`--no-preflight`
  skips). `chain.ts start` refuses to arm on FAIL (`--no-preflight`); the chain runner checks each queue with its own copy before it
  starts it (queues in older worktrees are covered) and logs `FAIL-preflight <queue>`, then follows `--stop-on-fail`.
- **Lines built at run time (fixed 12-04).** A required rule with no whole-format match is WARN, not FAIL, when it is a run-time
  line: (a) on a manifest build it matches only `partial` formats, checked with boundless-atlas `tools/log-formats.ts` `ruleMatches`
  / `segsOf` (loaded from `../boundless-atlas`, else `git show` of the manifest commit / origin/main, copied as `.mts`); (b) the
  build's managed pieces spell it without the one-string anchor gate (`matchRule(..., relaxed)`) and at least half of the rule's
  adjacent word pairs are explained (`pieceCover`: a pair one string holds, or a join of two pieces of the rule's own text, one of
  them 2+ words: `"p1: RESULT " + "PASS drop "`, `"atlas:save bracket SaveGame " + "ok"`). A lower-case rule word no build string
  holds stays FAIL, and so does a rule that generic one-word fragments spell word by word (`Rd registry census: N root types with
  positions`: 1 of 8 pairs). Forbid rules that can match such a line are OK (not silent no-ops). Module tag letters no longer count
  against the concatenation path. [verified: self-check fixtures + mutation runs (7 mutants killed)]
- **Commit stamp.** Atlas PR #74 (main 593c30f): the start line ends `link stamp 0x%08X, commit <sha7>[+dirty]`, the script half
  says `atlas:script pkg=<id> (script half loadA-5), commit <sha7>[+dirty]`. Preflight reads `-dirty` and `+dirty`; older builds
  without a stamp fall back to the set.json note / build date. Queue regexes ending `link stamp 0x[0-9A-F]{8}$` or `loadA-5\)$`
  stop matching on stamped builds (preflight FAILs them): drop the `$` when repinning.

## 2026-12-30: sweeps must not remove uncommitted work (branch `bugfix/cleanup-dirty-1230`)

Bug [verified on a temp repo]: a lone ` M` status line was trimmed and read as clean; staged, added and renamed entries read as clean too. Rule review also found: modified queue JSONs counted as autogen, a differing or failed salvage was ignored.

Fix: status read untrimmed with `-z` and again before `--force`; unknown or failed reads keep the worktree; queue edits count as dirty; salvage keeps the worktree on a differing target or failed copy; autogen edits are saved as a `.patch` in the probe-out archive folder. Ignored files other than `probe-out` are still disposable.

Pre-mortem: (1) more worktrees are kept (queue repins left uncommitted), so disk use grows; the disk gate still reports it. (2) Old worktree copies of `cleanup.ts` keep the bug until they are updated or removed. (3) A salvage clash keeps a worktree until someone looks; the keep line names the file.

Static review: ts3-rule-reviewer PASS on `6d4b06261b`; `cleanup.ts --self-check` passes with fixtures for each case.
