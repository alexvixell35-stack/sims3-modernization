# Rules-to-code lane L2 (guard rows), handoff 2026-12-21

Branch `feature/rules-l2-guard-rows-1221`. Spec: rules-to-code design section L2 (scratch, not tracked).

## Done (all with self-check cases, registered in selftest-all)
- E1 night window 21:00-08:00 PHT everywhere: new `.claude/hooks/night-window.ts` (own `--self-check`, mutants), imported by `night-ask-guard.ts` and `orchestrator-guard.ts` (comment fixed; the expired 12-19 one-off lift removed); `tools/harness/log-guard.config.json` nightStartPht 20 -> 21 (log-request.ts check updated).
- C6 log guard has no off path: env `LOG_GUARD_OFF` and file `.claude/log-guard-off` removed (code, .gitignore, AGENTS.md, CONTRIBUTING.md, docs/index.md, config doc text); the self-check asserts the source has no off path. Same rule on both laptops. `.claude/orchestrator-off` stays (Rodney's override).
- C8 STATUS guard: main Edit/Write of STATUS.md only when the latest user prompt names handoff, status, auto-clear or /ac, max 12 KB (`statusVerdict`; `ctx.userPrompt` reads the transcript tail; unknown prompt = refused).
- Hygiene rows (sub-agent Bash/PowerShell): `merge-side` (A8), `worktree-delete` (D10), `ci-watch` (I4), `launcher-cmdline` promoted warn -> refuse (D7). Already refusing before: follow-tail, sleeps over 60 s, sleep loops, live queue.ts, --no-verify.

## Pass 2 (same day)
- Built with allowed+refused self-check cases (orchestrator-guard --self-check, 770 cases): A3 (--body-file, last line AI line for the origin owner: rodneypantonial -> @rodneypantonial, postnord-group -> @rodney-pantonial_postnord), A6 (refuse when git rev-parse --show-toplevel of -C dir or cwd is the main checkout), A7, A9/A13 (draft or handoff label, gh pr view, fail open), C4 (ts3-test-auditor model: sonnet in frontmatter; Agent override above frontmatter refused for lean, poster, rule-reviewer, test-auditor), C5 (usage >= 95 refuses lane-builder, fail-triage, crash-triage, contributor-pr; >= 90 warns), C10 (logic), D2, D14 (Rodney hold refused, other hold allowed with reason echoed), D15, F3.
- Mechanism: Hygiene rows take optional when(cmd, hc) plus note; injected HState (toplevel, mainRoot, jobRunning, chainOrJob, readFile, remoteOwner, prInfo, incomingHarness, holdText, gateOk, exists, usage, laneBuilders, timingJob, agentModel). Missing or null state = unknown = row does not fire (fail open). hygieneHits(cmd) without hc stays regex-only (table tests).
- STILL OPEN: D8 (bare track.ts stop needs --all): lane L4 has uncommitted track.ts edits, so it stays in L4. C10 real sources: realSt.laneBuilders and timingJob return null (no hook-side source for running agents or the running job timing flag); the rows are live and tested via injection, they fail open until a source exists. Mutant lines for the new rows are not added (merger runs mutants at the fold).

## Deletable once merged
CLAUDE.md line 38 sentence "Small jobs (Rodney 2026-12-20) ..." (guard code is the truth; L3 deletes). AGENTS.md "The Lenovo needs the empty file .claude/log-guard-off" is already cut here. Memory: night-defer-decisions, no-manual-log-reading (log guard has no off), handoff-only-when-needed and status-latest-handoff-only (STATUS guard). The name-kill and A-row memory files only after the open rows ship.
