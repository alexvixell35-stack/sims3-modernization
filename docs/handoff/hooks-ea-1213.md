# hooks-ea-1213 (session hooks for the EA laptop)

Done: orchestrator guard with a cap per model (Fable 400k, others and unknown 200k), narrow main-session allow rules with cases and mutants; night-ask guard mutants.

Verified (captured hook input, Claude Code 2.1.346): `prompt_id` changes with each task or agent notification, so the 8-call budget starts again.

Off switches, created only by the user: `.claude/orchestrator-off` in the main checkout; the night guard has none (remove its block from `.claude/settings.json`).

Left: `feature/log-read-guard-1213` is not merged and not registered in `.claude/settings.json`; on the EA laptop it needs the user's file `.claude/log-guard-off` first, or it refuses the queue log reads allowed here.

Next: `node .claude/hooks/orchestrator-guard.ts --self-check`
