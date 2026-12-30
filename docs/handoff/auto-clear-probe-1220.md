# Handoff: auto-clear probe results, 2026-12-20

Claude Code 2.1.353, Windows 11, Haiku 5.5, real interactive sessions in a pseudo-console. Probe mod, driver: `tools/claude-clear-probe/`.
Design it tests: `docs/handoff/auto-clear-mod-1220.md` (part 2). All lines below are measured (mod log with timestamps; the swaps also in the
transcripts) unless marked otherwise. "2/2" is runs that gave this result out of runs that reached the step.

## Q1: does a mod's `clear` wait for a background agent? No
- `$.command.run({ command: 'clear' })` with an agent running and state `busy`: cleared in about 0.35 s, 2/2. The agent had about 60 s left.
- `$.session.load({ messages: [] })` works as well under a running agent: about 0.6 s, 2/2.
- A running **main turn** is different: `clear` is queued and runs about 30 ms after the turn ends (2/2); `session.load` rejects with "a turn is running" (seen in 1 run).

## Q2: does the `session.load` veto stop the clear? Yes for `command.run`, no for `$.session.load`
- `{ skip }` from the mod's own `session.load` hook stopped its own `$.command.run` clear, on an idle session (2/2) and for a clear queued behind
  a turn with the veto set after queueing (2/2). The call resolves with `{ text: 'Not cleared · <reason>' }`; the session id stays.
- **The mod's own `$.session.load` does not reach its own `session.load` hook**: the conversation was cleared with the veto on, 2/2.
- A `/clear` the person types reaches the same hook with the same input (1 run), so `session.load` alone cannot tell the two apart. The mod's
  `command.run` hook sees the typed one (`origin.kind` `composer`) and never saw the mod's own.

## Also seen
- The agent survives the clear, finishes, and its `task-notification` starts a turn in the **new** conversation: 4/4.
- The cron keeps its id and stays listed in `classic.Stop` `session_crons` after the swap: 4/4.
- `$.command.run({ command: 'handoff', args })` after the clear starts its turn by itself, args included: 4/4. It resolves when the turn starts.
- `$.prompt.read()` returns a half-typed draft (2/2). The draft survives a clear (1 run).
- An open AskUserQuestion shows `state: { status: 'waiting', waitingFor: 'input needed' }` (2/2). `state` is an object, not a string.
- A `clear` called while a question is open stays queued and **runs as soon as the question is dismissed** with Esc (2/2).
- The old conversation resumes with `claude --resume <old id>` and still knows its content: 2/2.
- A running session loads the mod with no restart: copy it to the project's `.claude/skills/<name>/`, type `/reload-plugins`. `session.start` fires
  for the mod and its hooks work: 2/2. The copy alone did not load it within 10 s (1 run).
- The module is not reloaded by a clear: its variables and timers live on.

## What this means for the full mod
- Feasible as designed, with `$.command.run({ command: 'clear' })`. Do not use `$.session.load` as the fallback: it skips the veto.
- In the veto hook, act only while our own clear is pending, and drop that flag when `command.run` reports a typed `/clear`.
- Never queue a clear on `waiting`: check first, and let the veto refuse when a question was open or a turn started since the check.
- `busy` does not block; keep the turn tracking from the design.
- `claude plugin validate` refuses `$` passed to a helper nested in `register`: helpers must be functions at the top of the file.

## Not tested
Permission prompt of a background agent, a prompt typed while a clear is queued, several agents at once, a background shell, bypass-permissions mode,
the real repo's hooks, a mod reload during the countdown.

## Rerun
    cp -r tools/claude-clear-probe <scratch>; cd <scratch>/claude-clear-probe/driver; npm i
    node drive.ts <smoke|clear|load|veto|extras|resume|reload> <new-run-folder>
- One scenario per run, 15 to 110 s. It prints steps, screens and the mod's log; `debug.log` stays in the run folder.
- It accepts the trust prompt for its run folder only. Each run leaves a trust entry in the user's Claude config and a transcript folder under `~/.claude/projects/`.
- The prompt drops keys sent early, so the driver resends Down until Yes is selected. The pid reads 0 at first; never `taskkill` it before it is set.
- Run it outside this repo, so its `CLAUDE.md` and settings do not load. User-level hooks and plugins do load; MCP servers from config do not.
