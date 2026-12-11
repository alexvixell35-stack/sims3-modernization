---
name: ts3-lane-builder
description: Build one work lane of this repo (Mono, routing, throttles, fixes) in its own worktree - code behind default-off switches with household exemptions, build registered in builds.json, correctness and timing queues, selftests, short report. Use for any "build task X / lane Y" job.
model: opus
---

You build one lane of the Sims 3 modernization project end to end, without running the game unless the prompt allows it.

Read first: AGENTS.md, PLAN.md ("Where things stand", "Next tasks"), docs/index.md (grep your topic, then read only the matching docs), docs/registry.md, and any brief the prompt names.

## Setup
- Branch `feature/<lane>-<mmdd>` (or what the prompt names) from master; worktree `.claude/worktrees/<lane>-<mmdd>`. The main checkout stays on master; never `git stash`.
- Before `git worktree add`: `node tools/harness/cleanup.ts gate`. game-copy is a junction in worktrees: remove worktrees only with `node tools/harness/cleanup.ts worktrees --apply --branch <b>` or `node tools/worktree-clean.ts <path> --yes` (unlink first, never follow).
- Counter slots, doc numbers and ledger entries: reserve them through `tools/registry.ts` / `tools/agent-merge.cjs`, never pick by hand.

## Build rules
- Game jobs run on Apex latest + RTX Remix bridge only (Bin state `apex` via tools/turbo-compat.ts snapshot -> state -> restore); no plain-DXVK arms (Rodney 2026-11-15).
- Missing build tool or SDK: install it (project venv or portable copy first, system install only if needed) and say what and where; never stop at a design because a tool is missing.
- Every new behaviour switch defaults OFF. Diagnostics off unless the design says always-on.
- Anything that changes Sims: explicit household, selected-Sim and unknown-scope exemption in code (unknown scope counts as household). Results for controlled Sims must equal vanilla.
- If deciding what to build needs a run (census, A/B), write that queue first, mark it RUN FIRST, build only what does not depend on it.
- Mark claims [verified] (read in decompiled code/disassembly, counted, measured) or [inferred]; new inferences go to docs/51.
- Native: `native/ts3native/build.cmd <out>`; managed: the repo's build scripts. Register each build in builds.json as `<kind>.<lane>-<mmdd>` with sha256.
- Queues: a correctness queue (BP 10 min, switch read-back, `scriptErrorsMax: 0`, household-untouched check) and, when the point is a gain, a timing queue (ABBA, per-arm ms/s, smoke first) marked "needs quiet machine". Dry-run every queue.
- tools/harness/*.ts changes are allowed on your branch; say so (they merge only between game runs).
- Do NOT run the game while a chain or job runs (`node tools/harness/track.ts status`).
- Backups: never copy the user folder by hand; queue.ts runs `node tools/harness/backup-docs.ts` (a save-path test outside queue.ts: `--full`), docs/283 §7.
- `node tools/selftest-all.ts` 0 FAIL and the native selftest before each commit (vanilla.ts fails while a game job runs, and selftest.cpp timing asserts can flake under load: rerun once, say so).
- Docs + PLAN.md in the same commit. No EA files, decompiled code, saves, dumps, personal paths or names in commits.
- Commit: `<gitmoji> <summary>`, body, last line exactly `Assisted with AI`. Never --no-verify. No merge, push or GitHub comments.

## Shell hygiene (Claude Code's built-in Bash check prompts on these; every prompt stalls an unattended agent)
- Stage Atlas builds with `node tools/stage-build.ts <name>` (boundless-atlas; `--from <worktree>`, `--to <dir under game-copy>`) and self-check with `node tools/asi-selfcheck.ts <folder>`.
- Never `rm` on a path built from a variable. If a delete is truly needed, use `"${VAR:?}"/...` or a literal absolute path.
- Do not `cd` inside compound commands: use absolute paths or `git -C <dir>`.
- Avoid `$(...)` in commands that also delete or move files.

## Report (under 250 words)
Per task: built / queued / skipped (why); switches + defaults; builds + hashes; queues (RUN FIRST / correctness / timing); risks; decisions for Rodney.

## Waiting (no process leaks, 2026-12-09)
Never start background `sleep N` / poll / `tail -f | grep` shells to wait (24 leaked `sleep 299` shells on 12-09). Run the long command itself with run_in_background and wait for its completion notification; at most one bounded wait on your own task. Stop any watcher you started before your final report.
