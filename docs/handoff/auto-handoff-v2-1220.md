# Handoff: auto-handoff hook v2, 2026-12-20

Branch `feature/auto-handoff-v2-1220`. **The hook is built** (16e1ca9d5d), wired in `.claude/settings.json` and described in the handoff skill; not merged.
Review findings 1 to 8 are fixed (see "Review fixes"). Live cases A, B and C have run (see "Live cases"). Open points: "Next steps".

## Measured (Claude Code 2.1.353, Windows 11, Haiku, real interactive sessions; 3 runs: f1, d1, p1)
- Stop always carried `session_crons` and `background_tasks`; with nothing running both are `[]`, not omitted (every Stop in the 3 runs).
- `session_crons[]`: `id`, `schedule` (a cron expression), `recurring`, `prompt`, `next_fire_at` (ms). Prompts over 1,000 characters end in `… [+109 chars]`.
- A ScheduleWakeup job is listed too: own id, `recurring: false`, `loop: true`. Its `next_fire_at` equals `tool_response.scheduledFor` of the call,
  so that links the two (1 job).
- `background_tasks[]`: `id` (the agentId), `type: subagent`, `status`, `description`, `agent_type`. The end of an agent starts a turn, so a Stop follows.
- PostToolUse, full input plus a structured result:
  - CronCreate: `tool_input.{cron,prompt,recurring}` (prompt not cut), `tool_response.{id,recurring,durable,nextFireAt,maxAgeMs}`; recurring: 30 days.
  - CronDelete: `tool_response.id`. ScheduleWakeup: `tool_response.{scheduledFor,clampedDelaySeconds}`.
  - Agent: `tool_response.{isAsync,status:"async_launched",agentId,description}`. `tool_input.prompt` was 4.7 KB: do not journal it.
- **A CronDelete that fails (unknown id) fires no PreToolUse, PostToolUse or PostToolUseFailure** (2 calls; all three hooks registered for 1 of them).
  Only PostToolBatch and the transcript show it. Deleting a lost loop is exactly this case.
- `/clear`: SessionEnd `reason: clear`, then SessionStart `source: clear` after the SessionEnd hooks end. New session id, same pid, loops and agent go on.
- `--resume` and `--continue` (1 each): same session id, new pid. In these runs `session_crons` was `[]` after a kill.
  **Corrected by the live cases: `--resume` did restore the loop, with the same id.** Why the first runs differ is not known.
- `taskkill /F`: no SessionEnd. Closing the terminal: SessionEnd `reason: other`. `/exit`: `prompt_input_exit`. Esc in a turn: no Stop.
- SessionEnd got its time: with `timeout: 20` a hook lived 18 s on `/clear` and on `/exit` (it stopped by itself). After a closed terminal it lived at
  least 15 s, **while the next session had already started**: a dead process's hook can still write after its file was adopted.
- Hooks get `CLAUDE_PID`. `~/.claude/sessions/<pid>.json` already exists at SessionStart; its `procStart` equals the OS start time as a Windows file
  time (1/1). It is gone at SessionEnd of `claude -p`.
- `claude -p`: `CLAUDE_CODE_ENTRYPOINT=sdk-cli`, also with `cli` and a foreign `CLAUDE_PID` in its parent environment (1/1). Its session file says
  `kind: interactive`, so `kind` is useless as a test. Sub-agent tool hooks carry `agent_id`.

## Design (built)
Files in `memory/auto-handoff/`, key `<pid>-<procStart>` (`procStart` from the session file, else from the OS):
- `<key>.jsonl`: journal, append only, never truncated, prompts redacted before writing. Events: create, delete, wakeup (or stop), agent launch.
- `<key>.md`, then `<key>.json`: temp file + rename, with a short retry on EPERM (a virus scanner may hold the file).
- State: `session`, `savedAt`, `liveAt`, `loops`, `agents`, `lostLoops`, `lostAgents`, `users`, `read` (transcript name to offset), `adopted` (keys).
- `auto-handoff.md`: only an index, rebuilt from the state files on each save, one line per file with session id and save time. Two writers do no harm.
  Rename an old-format `auto-handoff.md` once and link it, so the switch to v2 loses nothing.

One function gives what a process had: last live list, plus journal events after `liveAt`. Used by save, SessionEnd and adoption, so a crash in the middle
of a turn is covered. A cut prompt is filled from the journal by id, or by `next_fire_at` for a wakeup. No live list: keep the last one and say so.

Transcript: read only from the saved offset (first time: last 4 MB). It gives the user messages, the ids given to CronDelete, and CronCreate prompts
as a second source. Keep the last 10 messages over `/clear` and adoption.

Adoption, at SessionStart only:
- Dead: the pid is gone, or the start time differs. Unknown counts as alive. Do the slow OS check before taking the lock.
- Under a lock (`mkdir`, stale after 30 s) write the own state with the key in `adopted`. That one write is the commit; the dead file is not changed.
  A file is free when no state names it in `adopted`. This also covers the late SessionEnd write and a crash between two steps.
- Inherit `adopted` from the dead file. Prune only adopted files older than 14 days, and old `.tmp` files.

A lost loop goes away when its id was given to CronDelete, when the same prompt exists again (several lost loops with that prompt: same cron too), or when
it expired: recurring after 30 days. A one-shot whose time passed while nothing ran is shown as MISSED for 24 h. `next_fire_at` replaces `firedBetween`.
Lost agents go after 24 h, or when the id is live again.

Removed by this: `claim`, `otherOwner`, `sameProcess`, the prev file, `settle`, most of `scan`, `firedBetween`.

Differences from the list above: `read` holds only the current transcript; `seen` (journal lines already used) replaces the `liveAt` cut; messages are
deduplicated by time and text. `MAIN_SLUG` is gone: the slug comes from the folder the hook file is in, so a copy in `<run>/.claude/hooks/` just works.

## Interface for the auto-clear mod
- In `memory/auto-handoff.md` find `- session <own session id> pid <pid> savedAt <ISO>: auto-handoff/<key>.md (...)`; the json has the same name.
- Json fields: `session`, `savedAt` (ISO, UTC), `liveAt` (ms, last save with both live lists), `loops`, `agents`, `lostLoops`, `lostAgents`, `users`.
- Saved when json `session` = own id, json `savedAt` >= the start of the Stop, and the md has the same `savedAt:` line. Take the time from the json, not from
  the index: another session may rewrite the index from an older read. `liveAt` = `savedAt` in ms: the loops were confirmed by Claude Code at that save.

## Results
- Self-check ok (11 groups). 21 rules reverted one by one: 20 fail it. The one that survives: the second look at `adopted` under the lock. The check before
  the lock hides it, so only a real race of two starting sessions can prove it.
- Stop on an 87 MB transcript: 379 ms first, then 231 to 248 ms (3 runs). 2.7 s only if all 87 MB were new since the last save. PostToolUse 115 ms.
- Live smoke (`smoke.ts`, 1 good run): loop with a 1,110-character prompt, `/clear`; the new conversation said it was running; the state had the same id, the
  full prompt, the new session id and equal `savedAt`. An earlier run was void: the model did not finish copying the prompt, so `/clear` stayed queued.

## Review fixes (2026-12-20)
1. The start text always begins with one line: the session id, its own file, and `adopted N ended processes` when N > 0. The skill reads only that file.
2. A lock that cannot be removed no longer drops the start text.
3. A state file that is no valid state is never saved over. It goes aside with its md as `bad-<key>-<ms>.json` (never deleted, listed in the index). That one save
   fails; the next starts from the journal, and the next session start adopts the freed files again. A broken file of a dead process is repaired at any session
   start, so its journal is still adopted. While a live process's file, or any file held by another program, is unreadable, saves go on but nothing is adopted.
   Limit: after such a repair a lost loop that the user had stopped (failed CronDelete) can be listed again when the process that stopped it is dead.
4. A lost ScheduleWakeup loop: `NOT RUNNING, restart with /loop`, kept 30 days.
5. Prompts are compared with white space collapsed; stored prompts stay exact.
6. Redaction also covers `pw`, `--pass`, `PASS=`, `auth`, `credentials`, `signature` and `SECRET_KEY_BASE`. These are ordinary words too, so `pass:`, `auth`,
   `credentials` and `signature` need a random-looking value, and `PASS=` that or a word with a digit. Not covered by choice: `PASS=swordfish`, `auth=hunter2`.
   `-p x`: only a random value that is not hex, because `-p` is mostly a path, port, commit or prompt; `-p hunter2` stays outside docker login, sshpass and mysql.
7. The finding holds only for loops read from the first v1's md (no state file): they are now labelled "line breaks lost" (`flat: true` in the json).
   Prompts from v1's `auto-handoff-state.json` were stored exactly and keep "full prompt".
8. `newestReadFirst` skips `auto-handoff.md` and `auto-handoff/`.

Self-check ok (18 groups). 19 reverts of these fixes, one by one: all 19 fail it, each in its own group.
Interface: no field changed. New: optional `flat` on a loop, `- unreadable state, kept aside: ...` lines in the index, `bad-*` files in the folder.

## Live cases (2026-12-20, `live.ts`, Haiku, one loop with a one-line prompt of about 340 characters)
Judged by the replies, CronList and the state files. a1 and b1 are void: Haiku dropped the line break of the test prompt, so the setup did not happen.
- **A, plain start after `taskkill /F`** (a2, a4): at "Hi, I'm back" the model named the lost loop with its id and cron, unasked, and paraphrased the prompt.
  Asked for the prompt, it gave it word for word (2 of 2). /handoff recreated it exactly in a4. In a2 it asked first, because it saw the session of
  a test running at the same time in ListAgents. Run the cases one at a time.
- **A, `--resume`** (a3, a5, old text): the loop was **running again** with the same id (CronList and `session_crons`), but the start text said NOT RUNNING.
  The model noticed the conflict through CronList and made no second loop. Fixed: on `source: resume` the text says that the loops may be restored and that
  CronList decides. The first Stop corrects the files. Self-check group "12 --resume may have restored the loops" fails when the fix is reverted.
  Rerun with the new text: a6, with `--continue`. The loop was restored, the model said it is live and must not be created again, /handoff made no second one.
- **B, second terminal** (b2, b3): the loop was not in the new session's state, not offered, not recreated; CronList there stayed empty and the first terminal
  kept its loop. /handoff as first turn (b3) read only its own file. In b2, asked "anything from before?", the model also read the other file through the
  index and mentioned that loop as belonging to another process.
- **C, running loop stopped by the user** (c1), then /clear, then kill and plain start: not offered, not recreated, also not by /handoff.
- **C, the same but restarted with `--resume`** (c3): the stopped loop did not come back.
- **C, lost loop stopped by the user** (c2), then the same steps: same result. "Stop it for good" was enough for the model to call CronDelete. Error text:
  `<tool_use_error>No scheduled job with id 'f6191b6d'</tool_use_error>` (`is_error: true`). The next Stop removed the loop from the state.
## Next steps
1. Not tested live: two terminals started at once, `claude -p`, ScheduleWakeup (also its `stop`) over a kill, lost agents, a prompt with line breaks or over
   1,000 characters over a kill, another model than Haiku.
2. Close a terminal and start a new one within seconds: if the old process still lives at SessionStart, its loops are offered only at the next start.
   They stay in its own file and in the index until then.
3. Hook text of v1 that the mod reads (`auto-handoff-state.json`) is gone: change the mod before both are merged.

## Driver: `tools/claude-handoff-lab/`
Copy it to a scratch folder outside the repo, `npm i`, `mkdir runs`, then `node facts.ts <name>` (also `del.ts`, `pid.ts`). `node sum.cjs runs/<name>` prints
the hook inputs, `tr.cjs` the cron calls in the transcript. `lab.ts` has the session class; `project()` takes a second hook command, so a copy of the hook
in `<run>/.claude/hooks/` can run beside the probe (`node smoke.ts <name> <hook file>` and `node live.ts <case> <name> <hook file> <SKILL.md>` do this). Its memory folder is then that slug's own, not the real one.
It kills only processes it started. Each run leaves a trust entry and a transcript folder.
