---
name: handoff
description: Resume work after /clear or in a new session from the saved handoff - read the handoff memory and STATUS.md, check what is really running, then continue the next tasks. Use for "handoff", "/handoff", "continue from handoff", "resume". Not for writing a handoff.
---

# Resume from the handoff

1. Read with the Read tool (the orchestrator guard blocks Bash in the main session):
   - `auto-handoff.md` in the auto-memory folder is an index with one line per claude process. Read only the file of your own session: the start note names it ("Auto-handoff file of this session"). No start note: find your session id in the index, and if it is not there, ask the user instead of taking another line: active loops with full prompts, loops marked NOT RUNNING or MISSED, agents, last user messages, git. The other lines belong to other terminals: never recreate their loops.
   - `STATUS.md` in the repo root first (it holds the latest handoff, one `## Now` block).
   - Then `handoff-live.md` in the auto-memory folder, only if it is newer than STATUS.md.
2. Call ListAgents. Agents from before the `/clear` may still run and own work: never start that work again.
   Also call CronList. If the handoff records an active loop ("Active loops" in that file) that CronList does not show, recreate it with CronCreate using the same cron and the exact prompt, unless its end condition is met or the user stopped it. Do the same for loops marked NOT RUNNING there: they died with an earlier claude process. A self-paced loop (NOT RUNNING, restart with /loop) is restarted with the loop skill, not with CronCreate. MISSED is a one-shot whose time has passed: ask the user before doing it now. If the user stopped one of those, call CronDelete with its job id (the error is expected), which removes it from the handoff. Never recreate a loop whose prompt is marked ALTERED (a secret was removed) or CUT as is: take the original from CronList or ask the user. Never create the same loop twice. Tell the user which loop it was.
3. Launch one read-only Sonnet agent to check the live state: game and chain status, verdicts, gates, branch heads, new PR comments. Skip it if nothing was running and no result is pending, or while game runs are paused. The handoff is not proof; the agent must name the source of each fact.
4. Tell the user briefly: what runs, what finished, what is next, and what needs their decision.
5. When the agent reports, update `STATUS.md` and continue with the next tasks through sub-agents. Decisions the user already made, as recorded in the handoff, stand: do not ask again. Anything not yet approved there still needs their OK.

If the user adds text after `/handoff`, treat it as the priority or as a correction to the handoff.

## Writing a handoff

Record every active loop (cron, exact prompt, job id, end condition) at the top of the handoff.

STATUS.md holds ONLY the latest handoff. `## Now` holds ONE block `### YYYY-MM-DD HH:MM UTC, topic`. A new handoff REPLACES it, never adds a block above it. Copy the old file to `.claude/status-archive-<MMDD>-<HHMM>.md` first (never `git add` it). Limit 12 KB; keep the three `## ` sections (Standing, Now, After v0.3.6).

`handoff-live.md` does not repeat STATUS.md. It holds only the auto-clear first line, active loops, running agents, half-done steps and the newest decisions not yet in STATUS.md, at most 4 KB.

The auto-clear mod (`.claude/mods/auto-clear`) may move old `### ` blocks of `## Now` to `.claude/status-archive-<time>.md` when STATUS.md is over 20 KB; with the single-block rule above it has nothing to move.
