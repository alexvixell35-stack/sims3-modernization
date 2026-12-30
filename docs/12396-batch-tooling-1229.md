# Harness batch 12-29: question batch, report batch, resume recheck

Tooling and hooks only: no Sim code, no switch, no counter, no game build.

- Question batch: `.claude/hooks/questions.ts`, details in `docs/handoff/question-batch-1229.md`. Live once master has it (hooks and settings are read from the main checkout); open terminals need a restart.
- Report batch: `tools/report.ts` + mod `.claude/mods/report-batch`, details in `docs/handoff/report-batch-1229.md`. Merged but off until the plugin is enabled.
- A queued chain resume rechecks supersession before it starts (`tools/harness/chain-resume.ts`, `chain.ts`); `propagate.ts` no longer joins a full queue path onto its worktree.

## Pre-mortem

- A question is closed without the user's answer: only a typed reply closes it; a shell write to the file is not seen (accepted limit).
- A held agent notification loses a result: applies only with report-batch on; `REPORT_BATCH=0` turns it off; a "waiting" notice of an agent that ignores the rule is dropped.
- A queued resume wrongly counts as superseded and does not start: it is reported by the chain status, restart the chain by hand.
- The new SessionStart and Stop hooks fail: a hook error is shown in the terminal; remove the three entries from `.claude/settings.json` to back out.

## Static review

Both batches had review fixes on their own branches (handoffs above). A `ts3-rule-reviewer` run on the final head precedes the landing. Not run: a live clear with the new question hook, a live report-batch delivery, Linux and macOS.
