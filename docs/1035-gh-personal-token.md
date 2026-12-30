# 1035: gh against the project repos uses the personal token

2026-12-21, branch `bugfix/detach-personal-token-1220`, tools and hooks only, no Sim code, no game run.

## Problem
Detached children (chain autoshares, PR #3 watchers) and tool scripts ran `gh` with whatever token the parent had. In a session where `GITHUB_TOKEN` belongs to another account, `gh` against `rodneypantonial/*` answers "Repository not found" (private dev repo) and autoshare posts were lost once the Claude session that started them ended.

## Change
- `tools/harness/gh-dev.ts`: `childEnv()` (moved from detach.ts) sets `GH_TOKEN` from `PERSONAL_GITHUB_TOKEN` (process env or `HKCU\Environment`), drops `GITHUB_TOKEN`, no fallback; `ghDev(args, opts)` runs gh with that env. The token is never logged or put on a command line.
- `tools/harness/detach.ts`: detached children get `childEnv()`.
- Call sites switched to `ghDev`/`childEnv`: pr3-watch, create-issues, lead-queue, pr-preflight, cleanup, turbo-compat, experimental, publish-public. Opt-outs (`// gh-token-ok:`): report-crash (player's own gh login), native-result (CI token).
- `tools/gh-token-lint.ts` (selftest-all): fails on a gh spawn under tools/ without `ghDev()`/`childEnv()` nearby and without an opt-out.
- `.claude/hooks/orchestrator-guard.ts`: denies a `gh` call against the project's owners (read from the origin/dev remotes) unless `GH_TOKEN` is set from `PERSONAL_GITHUB_TOKEN` in or before that segment; only active when `PERSONAL_GITHUB_TOKEN` is set in the hook env, so contributors are not blocked. Its stale self-check case ("subagent: chain and doc edit rules do not apply") used `rm -rf x`, which the later delete check denies for everyone; it now uses `make x` (a chain main denies, a subagent may run).

## Pre-mortem
- A machine without `PERSONAL_GITHUB_TOKEN`: `childEnv()` has no fallback, so gh runs unauthenticated and fails loudly ("Repository not found") instead of posting as the wrong account; the hook rule is off there.
- A new gh spawn added without the helper: caught by gh-token-lint in selftest-all.
- The hook could block a legitimate gh call to another owner: owners come only from this project's remotes; other owners pass.
- Running autoshares keep the old env until re-armed through detach.ts after the merge.

## Static review
Read the diff of all 16 files: every gh spawn under tools/ goes through `ghDev`/`childEnv` or carries a `gh-token-ok` reason; no token value is read by the hook or printed; `GITHUB_TOKEN` is removed from child envs. Self-checks: orchestrator-guard (672 cases ok), gh-token-lint, gh-dev, detach.
