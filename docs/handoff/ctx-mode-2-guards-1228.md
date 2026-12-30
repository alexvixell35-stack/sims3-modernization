# Handoff: context-mode 2.x guard names (2026-12-28)

Branch `bugfix/ctx-mode-2-guards-1228`, base 332866d2c8. Not pushed or merged. This commit holds only this note.

2.2.25 names (read from its server source): `ctx_batch` takes `commands` as plain strings; `ctx_execute` has an optional `file`; `ctx_index` takes `path`, `content` or `url`. The 1.x names stay in use by running sessions.

## Open in this repo
The one command holding all edits below was refused by the log guard, because its new self-check cases name guarded paths. Nothing was edited.
- `.claude/hooks/log-read-guard.ts` line 247: match `ctx_batch(_execute)?$` and accept string commands. The current code reads only `c?.command`, so string commands would pass unjudged.
- Same file line 248: refuse when `ti.file` is a guarded log.
- Same file, self-check table: cases for both shapes, refused and allowed.
- `.claude/settings.json` line 15 and the tool lists of `ts3-fail-triage`, `ts3-lane-builder`, `ts3-static-re`: add `ctx_batch`.

## Open in the global guard
- Edited in the local hooks fork, uncommitted: `hooks/tool-guard.ts`, `hooks/guard-cases.json`, `setup/hooks.ts`. Guard cases 236/236 before, 244/244 after.
- NOT rendered: the live guard still knows only the 1.x names.
- Next: render with `CLAUDE_CONFIG_DIR` set to a scratch folder holding a copy of `settings.json` and compare. Then run `node setup.ts hooks`, check that only the guard files and the guard matcher changed, and test the live copy.
- Backup: `~/.claude/maintenance/backups/guard-20261228/`. Restore it if a check fails.
