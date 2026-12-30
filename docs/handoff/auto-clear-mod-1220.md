# Handoff: auto-clear mod (safe "/clear then /handoff"), 2026-12-20

Branch `feature/auto-clear-mod-1220`, from master ae1e025c60. **Built, partly tested: see "State 2" at the end.** The first agent spent its
context on reading (the skill list and API types are large) and stopped at the 120k line. This file holds what it learned and a design.
The task brief (parts 1 to 3, tests 1 to 10) is in the main session's launch prompt; pass it on again with this file.

Labels: [read] = read in our code or on disk. [docs] = stated by the Claude Code 2.1.353 type file, not yet tried. [idea] = design choice.

## Facts

### Auto-handoff hook (`.claude/hooks/auto-handoff.ts`)
- [read] `scan(path)` reads one transcript only, so loops and agents from before an earlier `/clear` are lost. Confirmed cause.
- [read] `render()` prints the false heading "session-only; they die on /clear" and cuts output to 80 lines. Long loop prompts are one line each.
- [read] It is wired to SessionEnd and SessionStart in `.claude/settings.json`, not to Stop. It only writes when the transcript folder is `MAIN_SLUG`.
- [docs] Stop input has `session_crons` (`id`, `schedule`, `recurring`, `prompt` cut at 1,000 characters with a `... [+N chars]` marker) and
  `background_tasks` (`id`, `type` such as `subagent` or `shell`, `status`, `description`). Both are optional fields: absent is not the same as empty.
- [docs] A subagent's hook input carries `agent_id`; the main thread's does not.
- [read] Recent main transcripts are 1 to 2 MB, the largest old one is 84 MB. Scan time on Stop is not measured.
- [read] `~/.claude/sessions/<pid>.json` holds `pid`, `sessionId`, `kind`, `entrypoint`, `cwd`, `status`. The folder also holds `.key` files: never open those.

### Orchestrator guard
- [read] At 180k the main session loses only Agent and SendMessage (by day). Write and Edit on `STATUS.md` at the repo root and on the
  memory folder go through the normal main rules, which allow them. Read of a file over 200 lines needs `limit` <= 200.
- So the handoff prompt must ask for Read/Write/Edit on those files only: no Agent, no Bash. Not yet proven by piping JSON through the guard.

### Mod API (all [docs]; grep the type file for the name)
- `turn.start` / `turn.complete`: `agentId` is absent on the main loop. `turn.complete` has `answer`, `turnId`, `isAborted`, `reason`.
- `$.session.usage()` gives `context.tokens`. `$.session.info()` gives `transcriptPath` and `state` (`busy`, `waiting`, `idle`).
- **`busy` also covers a running background agent**, so `busy` must not block the clear. Track main turns with `turn.start`/`turn.complete`; use `state` only for `waiting`.
- `classic.Stop` is hookable and carries the same input as the Stop hook: the mod can read the live crons and tasks directly.
- `prompt.submit` has `origin.kind` (`composer`, `task-notification`, `scheduled-trigger`, `plugin` with `name`, ...).
- `prompt.edit` fires on each edit of the draft; `$.prompt.read()` returns the draft. `session.stop` is Esc or Ctrl+C.
- `$.prompt.submit({ text })` starts its own turn once idle and resolves when that turn starts. Never await it inside a turn hook (it hangs).
- `$.command.run({ command, args })` is **queued until the session is idle**. It rejects inside a hook the turn waits on, so call it from a `$.clock.after` timer.
  Open question: does "idle" wait for background agents? Test 7 answers it. Fallback allowed by the brief: `$.session.load({ messages: [] })`.
- `session.load` fires before a clear; returning `{ skip: reason }` without `next` vetoes it. A guard that throws is skipped, so it needs `.catch`.
- After `/clear`: `session.end` with `reason: 'clear'`, and **no** `session.start`. `classic.SessionStart` has `source: 'clear'`.
- `$.ui.toast(text, { timeoutMs })`, `$.ui.status(text)`, `$.ui.log(text)`, `$.env.get`, `$.fs.read/write/stat/exists`, `$.clock.now/after/every`.
- A module that reloads loses its variables and timers, the veto included.

## Design [idea]

### Part 1, hook
1. `scan(path, seed?)`: start the maps with the open agents and loops saved earlier, so notifications and `CronDelete` in the new transcript close them by id.
2. Save them in `auto-handoff-state.json` next to `auto-handoff.md`: owner session id, open agents, loops with the full prompt, last live lists.
   Apply the secret filter to what is written there too.
3. On Stop: skip if `agent_id` is set. Present live lists win: drop ids that are not live, add unknown live ones, take the full prompt from the seed
   or transcript, and mark a prompt that is only known cut. If a list is absent, keep the guess.
4. On SessionEnd: drop what was created before the last live list and is not in it, so an expired cron does not come back from the rescan.
5. Second sessions in the same folder (`claude -p`, another terminal) share the slug and would overwrite the state with empty lists.
   Write only if the state has no owner, the owner is this session, or the owner is not alive in `~/.claude/sessions`. SessionStart `clear` moves ownership to the new id.
6. Skip the `git worktree list` work (328 worktrees) on Stop if timing is bad; measure first.
7. Heading text: loops survive `/clear` and die when the process ends. Extend the self-check with the four cases in the brief.
8. Add Stop to `.claude/settings.json`; mention `handoff-live.md` in `.claude/skills/handoff/SKILL.md`.

### Part 2, mod (`.claude/mods/auto-clear/`, never under `~/.claude/dev-mods`)
- Phases: `idle`, `asked`, `countdown`, `clearing`. One counter `seq` goes up on every foreign `prompt.submit`, main `turn.start`, `prompt.edit`, `session.stop` and cancel.
- Ask: one prompt, with the live ids from the last `classic.Stop` in it, telling the model to write `memory/handoff-live.md` (fixed headings: Loops, Agents,
  Open questions, Half-done, Next), keep one READ FIRST line for it at the top of `MEMORY.md`, and update `STATUS.md`. It must answer HOLD if a question to the user is unanswered.
- Match the answer by `turnId`: a flag set in our own `prompt.submit` is picked up by the next main `turn.start`.
- Checks in one function that returns a reason or nothing; run it at READY, at the end of the window, and in `session.load`. Any throw counts as a reason.
- After `clear` resolves, compare session ids, then run `handoff` with args that name `handoff-live.md`. No main `turn.start` within a short time: visible failure notice.
- Retry only after a later main turn and a pause of about 10 minutes, because agent notifications can start turns quickly.
- A queued `clear` can outlive the checks (a prompt sneaks in first): the `session.load` veto is what stops that, so test it directly.
- The veto must only touch our own clear, never a `/clear` the user types.

### Part 3, test setup
- No pseudo-console is at hand: `winpty` is not installed for Python 3.15 and a search found no `node-pty`. Options: `npm i node-pty` in the scratch folder
  (brief allows a pseudo-console; check that a prebuilt binary exists), or a small ConPTY host in C#.
- Strip `CLAUDE*` variables from the child's environment. User-level hooks and plugins still load there.
- The scratch project gets its own slug under `~/.claude/projects/`: list it, and remove only that one, at the end.
- Use a scratch copy of the hook with `MAIN_SLUG` replaced, not a new option in the real one.
- Test 3 needs two cases: AskUserQuestion (the turn never ends), and a background agent's permission prompt while the main session is idle (`waiting`).
- To learn if a restart is needed: start without the mod, add it, run `/reload-plugins`. Candidates [docs]: the project's `.claude/skills/<name>` folder,
  which auto-loads plugins for every session of the repo, or a marketplace folder (changes user-level files, so the user runs that).

## State of the machine at stop
- No scratch session, no process, no temp file was made. Only this worktree and branch exist.
- `TS3W.exe` was running at about 13:10 PHT; main claude pid 9856 was alive. Recheck both.

## Next step
Split over fresh agents: (1) part 1 with its self-check; (2) the pseudo-console plus a minimal probe mod for the two open questions
(does `clear` run while an agent runs, does the veto hold), since they decide the design; (3) the full mod and tests 1 to 10.
Tell each one to read this file first and to grep the type file, not page through it.

## State 2: mod built, partly tested (second agent, stopped at the context limit)
Mod: `.claude/mods/auto-clear/`. Driver: `tools/claude-clear-probe/driver/drive.ts`, scenarios `auto` and `autoveto`. NOT ready to install.

**The list of tests 1 to 10 is not in this file or the second launch prompt**; only fragments of tests 3 and 7 are above. The next agent needs the list.

Measured, Claude Code 2.1.353, Haiku, scratch folder, permission mode `default`, scratch copy of the auto-handoff hook from b0b215f002:
| Case | Result |
| --- | --- |
| Full cycle: cron made, 1 agent running, handoff saved and checked, window, clear, /handoff turn (stub skill) | 2/2 pass, both before the last `prompt.edit` fix |
| New session over the limit: no second clear in 45 s | 2/2 pass, same runs |
| Half-typed draft for 15 s (window 10 s): no clear | 3/3 pass |
| Prompt typed and sent after the last check, while the clear is pending (probe op `slow` holds it 4 s) | FAIL 1/1, then fixed, 2/2 pass: `Not cleared` |
| Validator of the handoff file, unit test | pass |

Found on the way:
- `/clear` reaches `session.load` with `messages: []`, not without `messages`. The veto first tested `!e.messages` and never ran.
- Enter while a clear is pending raises no `prompt.submit` until after the clear; the prompt then runs in the new conversation, before `/handoff`.
  The mod counts `prompt.edit` while its clear is pending. Input that raises no `prompt.edit` (a client, another session) in that gap is not covered.
- The mod's own calls skip its own `prompt.submit` and `command.run` hooks, so the own-prompt branch in `prompt.submit` is dead code, and during
  `resuming` it can take a user's prompt for the handoff turn. Remove it, and match the handoff turn by its text.

Not run: open question (AskUserQuestion and HOLD), background agent's permission prompt, several agents, a background shell across a clear (does it survive?),
bypass-permissions, this repo's full hooks and real handoff skill, typed `/clear`, `/resume` during a pending clear, Esc and `/auto-clear cancel|off|on|status`,
handoff not saved or hook state missing, message typed into the handoff turn, crossing the limit again after dropping below it, mod reload in the window, real 140k and 60 s values, `tsc`.
Check first: the hooks auto-handoff, log-read-guard and orchestrator-guard name paths or the memory folder; replace them in the scratch copy so nothing reaches the real one.

Needs from the auto-handoff hook (branch `feature/auto-handoff-fix-1220`, must be merged first; without it the mod only says it cannot clear safely):
- `memory/auto-handoff-state.json` next to the transcript, with `owner.session` = the running session id and `at` = an ISO time from the turn just ended.
- Written on every main Stop within 30 s, and ownership moved to the new id after a clear. Keep the names `owner.session` and `at`.

Rerun: copy `tools` and `.claude/mods` to a scratch folder outside the repo, `npm i` in the driver folder, then
`AUTO_HANDOFF_HOOK=<copy of auto-handoff.ts> node drive.ts auto|autoveto <new-run-folder>` (70 to 100 s each).

Install, only after the missing tests pass: copy `.claude/mods/auto-clear` to the project's `.claude/skills/auto-clear`, then `/reload-plugins` (load path measured with the probe mod, not with this one).
Off: `/auto-clear off`, or start with `AUTO_CLEAR=0`, or take that folder away and `/reload-plugins`. One clear: Esc or `/auto-clear cancel`. None of these is tested yet.

## State 3: test list and results (third agent, stopped at the context limit)
**NOT ready to install.** This section replaces the rerun line and the "not run" list of State 2. The driver no longer needs the real hook: it writes a stub that saves the state file.
Runs below are on the code of fb66452a84, Haiku, permission mode `default`. Scenario = first argument of `drive.ts`.

| # | Case | Scenario | Result |
| --- | --- | --- | --- |
| 1 | Full cycle, cron and agent, one clear only | `auto` | pass 1/1 (second run missing) |
| 2 | Open question, also after it is dismissed | `autoquestion`, `autohold` | pass, `autoquestion` 1/1 (bypass mode), `autohold` 1/1: no clear while the question is open; both then got HOLD and no clear; cleared once answered |
| 3 | Permission prompt of a background agent, from the start and in the window | `autoperm`, `autopermlate` | pass, `autoperm` 1/1: state `waiting` logged, no clear for 25 s, asked again right after the answer. `autopermlate`: 1 run held, but only about 4 s past the planned clear, so weak; window since cut to 30 s, not rerun. An earlier run proved nothing (prompt came after the clear, driver timing) |
| 4 | Several background agents report after the clear | `autoseveral` | pass 1/1: three agents ran across the clear, all three reports came into the new conversation and the model named them |
| 5 | Background shell across a clear | `autoshell` | pass 1/1: the shell survives the clear, its notification comes into the new conversation with its output path. The mod need not wait |
| 6 | Bypass-permissions mode | `MODE=bypassPermissions` with `auto` | pass 1/1, full cycle with cron and agent, mode line seen on screen; also `autoquestion` ran in this mode |
| 7 | Typed `/clear`: in the window, nothing pending, ours pending | `autotyped` | pass 1/1, all three |
| 8 | Esc, cancel, off, also while the clear is pending; `AUTO_CLEAR=0` | `autocancel`, `autoenv` | **FAIL 1/1: Esc in the window does not stop the clear** (see State 4). Pass 1/1: `cancel`, `off`, `AUTO_CLEAR=0` (command not registered, nothing asked). Esc while the clear is pending: no clear, 1/1, but the reason was not read |
| 9 | Handoff gone, of another session; hook state foreign, missing, stale | `autobad`, `autonohook` | pass 1/1 each, limit crossed and the expected reason shown each time: file gone, marker of another session, hook state of another session, hook state missing, hook state not saved after the last turn |
| 10 | Real hook and real handoff skill | none | not run on purpose: the hook is being rebuilt on `feature/auto-handoff-v2-1220` |
| 11 | `/handoff` fails or is stopped; a prompt typed right after the clear | `autolost`, `autolate`, `autostop` | `autolost` 1/1: failure shown; `autolate` 1/1: handoff ran first, the typed prompt after it, no false notice; `autostop` 1/1: Esc in the handoff turn gives the notice with the resume command |
| 12 | Default values; type check | `autodefaults`, `autowindow`, `tsc` | pass 1/1 each: limit 140k shown and nothing asked at 56k; window 59 s; `tsc` clean for the mod and the probe against the 2.1.353 types (older types give errors). Not run: 10 min retry, a real crossing at 140k, `autocross` (new, untried) |

The scenarios marked "not run" are new and untried: a failure may be the driver's. `autocancel` ends with `/auto-clear on`, because `off` is kept in a store that
all sessions of the user share. If a run dies after `off`, turn it on again, or the installed mod starts switched off.

Changed in the mod, found by reading. No run has shown the old faults or exercised the first two fixes directly (in `autolate` the typed prompt ran after the handoff):
- The `/handoff` turn is matched by the marker in its arguments. Before, a prompt typed right after the clear was taken for it, and a handoff turn over 60 s was reported as failed.
- Esc, `cancel` and `off` now stop a clear that is called but has not passed its last check. Before, Esc and `cancel` did nothing there.
- A typed `/clear` is marked only while it runs, so it cannot switch off the check of our own clear.
- A handoff request that never starts is reported after 60 s instead of waiting forever.

Hook state: `hookState()` in `auto-clear.ts` is the only reader (path in `paths()`). When the new format is known, change only these two. Keep the rules: the state belongs
to this exact session id and was saved after the last turn; missing, old or foreign means no clear and a message.

Rerun: copy `tools/claude-clear-probe` to `<scratch>/tools/` and `.claude/mods` to `<scratch>/.claude/`, `npm i` in the driver folder, `node drive.ts <scenario> <new-run-folder>`. Four runs at once worked.
A shell heredoc that holds the driver's source is refused by the repo's sleep-loop guard; write files with the Write tool.

## State 4: live runs (fourth agent, stopped at the context limit)
**NOT ready to install.** The table in State 3 holds the results. The mod itself is unchanged since fb66452a84; only the driver changed.

Open fault, case 8: Esc was sent about 10 s before the clear, with an empty prompt and no turn running. The mod did not cancel and cleared on time, although the
toast and the status line promise "Esc cancels". Likely cause, not confirmed: `session.stop` does not fire when nothing runs. Next: log `session.stop` in the probe,
then find an event that does see the key, or take Esc out of both texts and name `/auto-clear cancel` only. Rerun `autocancel`. Its "want 0" counts are
totals for the session, so after the first failure they read 1 although the later steps passed; make them relative.

Left to run: `autocancel` after the fix, `autopermlate` with the 30 s window, `autocross` (under the limit, over it, cleared, over it again), second runs of 1, 7 and 11, case 10 with the new hook.
Case 1 has a second pass already, in bypass-permissions mode (the case 6 run).

The `off` switch is kept in `~/.claude/plugins/store/auto-clear_inline-<hash>.json` when the mod is loaded with `--plugin-dir`. The file did not exist before the tests; it now
holds `"off": false`, which is the same as on. An installed copy may use another file name (not checked).

Loading a mod writes about 1 MB of type files to its `.claude-plugin/types`, which git does not ignore here: add an ignore rule before installing.
Tool notes: `bash` loops with sleep are refused by a guard, and so are deletes in an agent; use a new run folder each time.

## State 5: Esc fault fixed, not yet proven live (fifth agent, stopped at the context limit)
**NOT ready to install.** Where this section and the tables above differ, this one is right. All runs: 2.1.353, Haiku, mode `default`, 10 s window unless noted.

Cause of the case 8 fault, confirmed: `session.stop` is raised only while a turn or a command runs. The type file says so, and the probe logged it on the unfixed mod:
Esc in the idle countdown raised `ui.key` (`escape`, component `Prompt`) and no `session.stop`, and the clear went ahead. Esc with our clear pending raised both, 3 ms apart;
the mod showed "cancelled" and did not clear. So that older pass was a real cancel through `session.stop`, because the pending `/clear` counts as running.

Fix: the mod also hooks `ui.key` for Escape at the prompt while no main turn runs (in a turn, `session.stop` still does it). Toast and status line now say "Esc at the prompt".
`ui.key` is not raised under an engine dialog, menu or search, or in an agent's view [docs]; there only `/auto-clear cancel` is left. Not tested.
Also fixed, found by reading, not seen in a run: a cancel that came while a tick awaited its checks could be overwritten (countdown started anyway, or "on hold" left in the status line).

| # | Scenario | Result on the fixed mod |
| --- | --- | --- |
| 1 | `auto` | pass, one clear, handoff turn ran. 2 runs in `default` mode in all, the first on the older code |
| 3 | `autopermlate`, 30 s window | pass 1/1: the prompt opened inside the window and stayed open about 13 s past the planned clear; no clear, new handoff and clear after the answer |
| 7 | `autotyped` | pass, all three parts. 2 runs in all, the first on the older code |
| 8 | `autocancel` | see below |
| 11 | `autolost`, `autolate`, `autostop` | pass, one run each. 2 runs each in all, the first on the older code |
| 12 | `tsc`, unit test, `claude plugin validate` | clean for mod and probe, 1 pass, valid |

Case 8 on the fixed mod, one run:
- Esc in the idle countdown: **VOID, so the fix has no valid live run.** The run started while the old-mod run had `off` in the shared store, so no countdown came. The "clears 0" it printed proves nothing.
- `cancel` in the window: pass 1/1.
- Esc while our clear is pending: pass 1/1. `ui.key`, then `session.stop` 6 ms later, "cancelled" shown, no clear.
- `off` in the window: pass 1/1. The store was left at `"off": false`.

The driver now aborts with `VOID: no countdown` in such a case, and counts clears per step. Never start a scenario while an `autocancel` run is near its end (`off` step).

Next, in this order: `autocancel` twice (about 4 min each), reading in `probe.log` that `ui.key` comes before the "cancelled" notice; then `autocross`; then case 10 once the v2 hook is final.

## State 6: Esc at the prompt proven live (sixth agent)
All runs 2.1.353, Haiku, mode `default`, 10 s window, one scenario at a time, scratch folder outside the repo, fixed mod (904110f2d9). Mod code unchanged.

| Case | Runs | Result |
| --- | --- | --- |
| 8 `autocancel`, Esc in the idle countdown | 2 valid, 0 void | **pass 2/2.** Countdown shown ("Clearing in 10 s. Esc at the prompt ..."), Esc sent in it, `probe.log` has `ui.key` (`escape`, `Prompt`) and no `session.stop`, screen shows "cancelled", 0 clears over the 26 s that followed (well past the planned time) |
| 8 `cancel` in the window, `off` in the window | 2/2 each | pass, 0 clears |
| 8 Esc while our clear is pending | 2/2 | pass, `ui.key` then `session.stop` 8 to 9 ms later, "cancelled", 0 clears |
| 8 `AUTO_CLEAR=0` (`autoenv`) | 1/1 | pass: `/auto-clear` unknown (command not registered), asks 0, clears 0 |
| `autocross` (limit 64000) | 1/1 | pass: under the limit asks 0; over it one clear and one ask; over again after the clear: second clear, 2 clears and 2 asks in all |

Not proven: Esc under an engine dialog, menu or search or in an agent's view (`ui.key` is not raised there); `autocross` was not checked for "under the limit again after a clear" (no step for it); case 10 (waits for the v2 handoff hook). Still NOT ready to install.

## State 7: STATUS.md trim, designed, NOT built (seventh agent, stopped at the context limit)
No code changed since State 6. Goal: the mod also moves old status blocks out of `STATUS.md` just before its clear. Everything below is [idea] unless marked.

Layout of the new `STATUS.md`: `## Standing`, `## Now` (holds `### ` blocks, newest on TOP, so the oldest is the LAST one), `## After v0.3.6`.

Script `.claude/mods/auto-clear/status-trim.ts <STATUS.md> [limit]`, no dependencies, so it ships with the mod (`$.plugin.root` gives its folder [docs]):
- At or under the limit: do nothing. Over it: take `### ` blocks from the end of `## Now` until it fits, and always keep at least the top one.
- Unknown layout (one of the three headings missing, double or in another order, text in `## Now` before the first `### `, blocks in another order than newest first if that can be seen): change nothing, say so, exit 1. Ignore headings inside code fences.
- Work on bytes and keep CRLF. Write a new archive `.claude/status-archive-<date>-<time>.md` with flag `wx`, read it back and compare, write a temp file beside `STATUS.md`, compare `STATUS.md` with the first read again, then rename over it. A changed file means abort.
- If the limit cannot be reached because `## Standing` is too long, trim what can go and say so.
- `.claude/status-archive-*.md` is not gitignored (checked with `git check-ignore`): add that line to `.gitignore` on this branch.

Call from the mod: in the `session.load` hook, after `hasPassed = true` and before `next(e)`. That is after the last check, and no cancel can come any more.
`$.process.run([...])` with a short timeout, in its own try/catch, so a failure never reaches the hook's `.catch` (which would refuse the clear). Show the result in the toast.
No `STATUS.md` in the session's folder: skip without a message. A prompt typed while the clear is pending runs after it (State 2), so the extra time loses nothing; confirm that with `autolate`.

Also to do:
- Self-check with asserts: nothing lost across STATUS and archive, limit, Standing and After untouched, unknown layout, concurrent change, existing archive name, CRLF.
- A short separate section in `.claude/skills/handoff/SKILL.md` (`feature/auto-handoff-v2-1220` edits that file too) and the new layout in `docs/STATUS-template.md`: new facts replace old ones in place, blocks stay short, new blocks on top.
- Driver: one scenario with a fake oversized `STATUS.md` in the scratch folder (full cycle, trimmed), and the same file in `autocancel` (byte-identical after the cancel). Never use the real file.

## State 8: STATUS.md trim built and proven live (eighth agent)
Built as designed in State 7: `.claude/mods/auto-clear/status-trim.ts` (limit 20,000 bytes), called in `session.load` after the last check. Where State 7 differs, this section is right.
- The third heading may be any `## After v...`, so the next release does not stop the trim. Any other `## ` heading, loose text under `## Now`, or `### YYYY-MM-DD HH:MM` times that are not newest first: nothing is changed.
- The reason goes to stdout. The first failure run showed a Node warning from stderr instead of the reason; fixed and rerun.
- The handoff request now tells the model to use Edit on `STATUS.md` and leave other lines alone. In the void run below Haiku tried to overwrite the file without its two oldest blocks.
- The real `STATUS.md` still has the old layout: until it is converted, every automatic clear over 20 KB says "not trimmed: unknown layout" and leaves it alone.

All runs: 2.1.353, Haiku, mode `acceptEdits`, 10 s window, scratch folder, fake 22 KB `STATUS.md`.

| Scenario | Result |
| --- | --- |
| `autotrim`, full cycle | pass 2/2 (second on the final code): 21,963 to 18,371 bytes, 2 of 12 blocks moved, nothing lost, one clear, handoff ran, toast shown. One earlier run in mode `default` void: a permission prompt for the model's edit of `STATUS.md` held it, no countdown |
| `autotrimcancel` | pass 1/1 for each step, before the stdout fix: Esc in the countdown, and Esc while our clear is pending: file identical, no archive, no clear |
| `autotrimbad`, unknown layout | 2/2 cleared with the file untouched; the toast gave the right reason only after the fix, 1/1 |
| `status-trim.ts --self-check`, `tsc`, unit test, `claude plugin validate` | pass; `tsc` rerun on the final code, unit test and validate not |

Not proven: the trim timing out or `node` missing (read only); a write to `STATUS.md` in the instant between the last compare and the rename is lost; `autolate` was not rerun with the trim;
Ubuntu and macOS; the mod with its trim in the main checkout. `tools/selftest-all.ts` does not scan `.claude/mods`, so the self-check runs only by hand. Case 10 is still open. NOT ready to install.

## State 9: hook v2 reader built, NOT yet run live (ninth agent, stopped at the context limit)
**NOT ready to install.** Local master 56ec2964d6 is merged in, without conflicts (the handoff skill and `docs/index.md` merged automatically).

Built:
- `hookState()` reads hook v2: every index line of this session id in `memory/auto-handoff.md`, then the newest matching `auto-handoff/<key>.json` (after `--resume`
  two processes can have the same id). It wants `session` = own id, `savedAt` not older than the request and the start of the last main Stop, `liveAt` = `savedAt`, and the md with the same `savedAt:`.
- `paths().state` is gone. What State 2 and 3 say about `auto-handoff-state.json` no longer holds.
- Driver: the stub hook writes the v2 files, `autobad` and `autonohook` spoil those, and the new scenario `autoreal` is case 10: it copies the real hook and the real skill from `REPO`
  and also wires PostToolUse. The probe logs `tokens` at each main `turn.complete`. None of these changes has been run.

Checked: 2 unit tests pass, `claude plugin validate` passes with warnings (not read). **Not run: `tsc`, every live scenario on this code.** All older live passes were on the v1 reader.

Second clear in `autocross`: **not settled.** The State 6 run recorded no token counts, so it cannot show whether the context was below the limit in between.
Found by reading: `session.end` sets `tokens` to 0, and `context.tokens` is left out until a response reported it [docs], so a turn that ended without a figure counted as
"below the limit" and armed the mod again. That would be a false repeat. Fixed: an unknown figure no longer arms it. No run has shown the fault or the fix.

Real `STATUS.md` (copy, 10,174 bytes, 4 blocks under `## Now`):
- Default limit: nothing to do, exit 0; the layout is not parsed below the limit. With limit 8000: accepted, 3 of 4 blocks moved, nothing lost (compared byte by byte).
- **Risk:** its headings read `### TOPIC, ~14:50 PHT 12-20`, not `### YYYY-MM-DD HH:MM UTC, topic`, so the newest-first check sees no times and passes. The last block (14:50) is the newest
  by its heading and would be archived first. Either write the blocks as in `docs/STATUS-template.md`, or make the trim refuse blocks without a template time (not done).

Next, in this order (one scenario at a time, low priority, output to a file):
1. Copy `tools/claude-clear-probe` and `.claude/mods` to a scratch folder as in State 3, `npm i`, `tsc` on mod and probe.
2. `REPO=<this worktree> MODE=acceptEdits node drive.ts autoreal <new-run-folder>`, twice. Want: one clear, same loop id and full prompt in the state after it, no second loop, agent named.
   The real skill may use tools that ask for permission in this mode (ListAgents, an Agent start); a prompt there is a finding, not a pass.
3. `autocross`: in `probe.log`, the handoff turn after clear 1 must show `tokens` below 64000 and the turn before clear 2 above it.
4. `autobad` and `autonohook` with the v2 stub, then `auto` once.
5. Decide the `STATUS.md` heading risk above. Pipe the handoff turn's Read, Write and Edit calls through the orchestrator guard (never done).

## State 10: hook v2, guard and token counts run live (tenth agent)
**Ready for a first install on trial, not for unattended trust**, see the open points. Installing needs the user's OK. All runs: 2.1.353, Haiku, mode `acceptEdits`, scratch folder, up to three at once.
`tsc` is clean for mod and probe, 2 unit tests and the trim self-check pass. `claude plugin validate` passes with two warnings, no author and no icon: neither matters for a local mod.

Trim: with two or more blocks, every `### ` heading under `## Now` must start with `### YYYY-MM-DD HH:MM UTC`. If one does not (no time, or `PHT`), the file stays untouched and the reason is given. Tests added to the self-check.
The real `STATUS.md` now has such headings; a copy trimmed with limit 8000 moved its two oldest blocks.

| Scenario | Runs | Result |
| --- | --- | --- |
| `autoreal` (case 10): real hook v2, real skill, copy of the orchestrator guard, loop and agent | 3 valid, 0 void | pass 3/3 for the cycle: one clear, handoff turn done without help, one loop with the same prompt in the hook's state afterwards. In run 1 the id was also compared in the model's CronList answer. The guard refused nothing in the handoff turns |
| `STATUS.md` trim in those runs | 3 | trimmed in 2. In run 2 Haiku had put loose text under `## Now`, so the trim refused it: file untouched, reason shown |
| `autocross`, limit 64000 | 1 | pass: main turns 56389, 71545, 74156, CLEAR, 56996, 72361, 74803, CLEAR, 56982. The second clear is a real new crossing |
| `autounknown` (new): the handoff turn is stopped before any figure | 1 valid, 1 void | pass: 56396, 59940, CLEAR, unknown, 57211 at limit 1000, one clear. Same scenario with the old two lines put back: a second, false clear (1/1). Void: the driver read `probe.log` in the middle of a write, fixed |
| `autocancel` | 1 | pass, 0 clears in each of the four steps |
| `autobad` | 1 | pass, 0 clears in each of the three steps |
| `autotrimbad` (unknown layout) | 1 | pass: cleared, file untouched, no archive |

The last step of `autoreal` (a Bash call the guard should refuse) timed out in all three runs. It used `git log`, which the guard allows; probably a permission prompt. It now uses `npm run build`, not rerun live.
By piped JSON the guard refuses that command, and allows Read, Write and Edit of `handoff-live.md`, `MEMORY.md` and `STATUS.md` at 141k and at 185k. At 185k it refuses Agent.

Not proven:
- A live refusal by the guard in a scratch session, and a live handoff turn at 140k or more (all live limits were far lower).
- A loop that fires around the clear: run 2 used `*/2 * * * *`, but no turn of that loop was seen in its log. Why was not checked.
- Opus as the main model; `autonohook` on hook v2 (not run); Ubuntu and macOS; the mod in the real checkout. The trim's open points of State 8 also stand.

Next: rerun `autoreal` with `CRON='*/1 * * * *'` and read why run 2 saw no tick; `autonohook`; then ask the user about an install in one session.
Leftovers: `~/.claude/projects/*-scratchpad-acm-runs-*` (test sessions only) and the scratch folder; agents may not delete them.

## State 11: placed for a supervised trial (eleventh agent, 2026-12-20 ~15:15 PHT)
The user approved a SUPERVISED trial in one session of the main checkout (~15:10 PHT). Not approved: unattended use, all sessions, push, merge to master.
**No session has the mod yet:** it starts with the next launch that names it. This section replaces the install and off lines of State 2.

- Copy of e4b58b162f, code unchanged, in `~/.claude/trial-mods/auto-clear-1220/auto-clear`. A copy, because work in this worktree could otherwise reload the mod in the live session.
- It loads only through `--plugin-dir`. No settings file was changed and `STATUS.md` was not touched, so there was nothing to back up.
- Start, after the old session has ended (its agents die with it), in the main checkout:
  `claude --dangerously-skip-permissions --plugin-dir "$HOME/.claude/trial-mods/auto-clear-1220/auto-clear" --resume <session id>`. The first flag is what the old session ran with.
  Then `/auto-clear status` must say `on` and `140k`. Check CronList before making the loop again: `--resume` may restore it.
- Limit: the default 140,000 tokens, 60 s window, 10 min retry. A session starts at about 70k; the guard warns at 120k and refuses Agent and SendMessage at 180k, so this leaves about 40k for the handoff turn.
- Cancel one clear: Esc at the prompt, or `/auto-clear cancel`. It then stays quiet until `/auto-clear on` or until the context was below the limit.
- Off: `/auto-clear off` (kept for later sessions that load this copy). Uninstall: end the session, start without `--plugin-dir`, delete `~/.claude/trial-mods/auto-clear-1220`.

Checked:
| Check | Result |
| --- | --- |
| Copy against the branch | same, apart from line endings |
| `claude plugin validate` | passes with warnings: only what the public plugin directory wants (README, license, icon) |
| Unit tests, trim self-check | 2 of 2 pass, OK |
| Trim on copies of the real `STATUS.md` (14,303 bytes, 6 blocks) | limit 20,000: nothing to do. 11,000: the 3 oldest moved. 100: 5 moved, the newest kept. Nothing lost, `## Standing` with the loop lines identical |
| Hook v2 in the main checkout | Stop, PostToolUse, SessionStart and SessionEnd are registered. Its migration HAS run by now, and the live session's state passes the checks of `hookState()` that need no turn times |
| `claude -p --resume <id> --plugin-dir <copy>`, scratch folder, Haiku | old conversation resumed, module loaded, hooks ran. The mod does nothing in `-p`, so this shows loading only |

Not checked: an interactive `--resume` with the mod, anything in the real checkout. The open points of State 10 stand: a loop firing around the clear, a live guard refusal, a handoff turn at 140k or more, Opus as main model.
The `.gitignore` line for `.claude/status-archive-*` is only on this branch: on master an archive shows as untracked. Do not commit it.

## State 12: outcome counters and self-stop, DESIGNED, NOT BUILT (twelfth agent, stopped at the context limit, 2026-12-20)
**No code changed, no test or live run done, trial copy untouched (still State 11: no counters, no self-stop).** The user asked for both on 2026-12-20 so the mod can run unattended in his session.
At ~15:16 PHT the only `claude.exe` (pid 9856) had no `--plugin-dir`, so no session had the trial copy loaded. Check again before overwriting it.

To save context: read this section and `hooks/auto-clear.ts` only. Do not read `drive.ts`, `status-trim.ts` or the type file in full, and do not load `plugin-authoring` again unless needed.

### Found
- **The tick that was not seen (State 10, run 2) has an explanation, by reading that run's `debug.log` and `probe.log`; not yet confirmed by a new run.** The `*/2` loop was made at 07:00:10 and scheduled
  (`[ScheduledTasks] scheduled ... for`) for 07:02:28.9, so 29 s of scheduler offset after 07:02:00. At 07:02:09 the driver started its last turn (`git log`), which hung and kept the REPL busy until the end.
  `next_fire_at` was the same before and after the clear. To confirm: `CRON='*/1 * * * *'`, idle for 3 minutes after the handoff turn, before the CronList question.
- **`$.store` is shared by all sessions of the user**, also between scratch runs and the trial copy (one file, `~/.claude/plugins/store/auto-clear_inline-<hash>.json`, holds `off`). A self-stop kept there by a scratch run could switch off
  the user's session, and `/auto-clear on` in a scratch run could switch it on again. So keep the self-stop in the per-project record file, not in the store.
- `classic.Stop` gives `session_crons` with `id, schedule, recurring, prompt, next_fire_at` and `background_tasks`. Prompts are cut at 1000 characters with `... [+N chars]`; the hook's state json has the full (redacted) prompt by loop id.
- `prompt.submit` has `origin.kind` `scheduled-trigger` and `task-notification` [docs; the second seen live]. `crypto.subtle` and `TextEncoder` exist in a hooks module [docs]. `$.fs.write` makes folders, `$.fs.rename` exists [docs].

### Design [idea]
- **File:** `<folder of transcriptPath>/auto-clear/attempts.json` = `{ stopped?: { at, why }, attempts: [...] }`, one per project, outside git. Write to a temp file, then rename; run writes one after another.
  Unreadable file: rename it to `.bad`, stay off and say so. No prompts, agent descriptions or secrets: loops as `id, schedule, recurring, hash`, tasks as `id, type`.
- **Attempt:** made in `ask()`, with session id, time and tokens before. Saved at `ask()`, again with the "before" lists just before `/clear` (if that write fails, do not clear), and at the end with tokens after.
  A record without a result that is not the current one counts as unknown ("not finished"), so a crash needs no repair.
- **Ends without a clear** (own count, not a pass and no self-stop): `cancelled` (Esc, cancel, off, typed `/clear`), `postponed` (session in use, HOLD, a veto of our own `session.load` check, the existing `fail()`). Give the reason.
- **Checks**, each `pass | fail | unknown | n/a`. Any fail makes the attempt fail; else any unknown makes it unknown; else pass:
  - `cleared`: fail when `/clear` was called, our check did not refuse it and nobody cancelled, but the session id is the same.
  - `handoff`: pass when the turn ends with `answer`; fail in `lost()`; unknown when the user stopped it.
  - `loops`: "before" from the last Stop before the clear, "after" from the last Stop of the `/handoff` turn. Group by prompt hash, not by id, because the skill may make a loop again with a new id. More than before = duplicated.
    Fewer than before minus successful CronDelete calls = lost, or "prompt changed" when a new loop has the same id or schedule. Schedules of recurring loops must match. A missing one-shot passes only if it was seen firing,
    is unknown if `next_fire_at` has passed, and fails otherwise. A new loop with another prompt on the same schedule: unknown. A cut prompt also needs the full one from the hook's state (wait up to 30 s for its save), else unknown.
  - `agents`: pass when listed, `completed` or `failed` in `$.agent.list()`, its notification or `turn.complete` was seen, or TaskStop was called for it. `killed` = fail. No evidence = unknown.
  - `status`: text of `STATUS.md` before and right after `trimStatus()`: same text, or same `## Standing` and same first `### ` block under `## Now` = pass; no file = n/a; otherwise fail.
- **Counts per attempt:** refusals (`tool.call` result with `deny`, main session, own turns) and loop firings (`scheduled-trigger` prompts from `ask()` to the end of `/handoff`).
- **Self-stop:** after a fail set `stopped` in the file and `isOn = false`, then toast, log and a lasting status line with the reason (after `reset()`, which clears the status line). Read `stopped` in `session.start` and again in `ask()`.
  Only `/auto-clear on` removes it. Unknown: tell, keep running. No loop repair.
- **Not covered by this design:** a duplicate made in a later turn than `/handoff`; a loop deleted in a UI without CronDelete counts as lost and stops the mod.

### Next
1. Build it; put the loop, agent and status checks in pure exported functions next to `lacks()`.
2. Unit tests: pass, lost, duplicated, changed prompt, deliberate delete, unknown, self-stop persists over a second `session.start` (in-memory `fs` hooks). Then `tsc` and `claude plugin validate`.
3. Live, Haiku, `MODE=acceptEdits`, fresh run folders: `autoreal` with a loop for a PASS record; a new scenario where the stub handoff skill makes the same loop again (duplicate) for the self-stop, then a restart in the same folder that must still be off
   and must not ask; the `*/1` run above; one PreToolUse refusal in the handoff turn, to prove that `deny` reaches the mod.
4. Refresh the trial copy if no session has loaded it, else use a new folder. Until then the trial copy is for supervised use only.

## State 13: outcome counters and self-stop BUILT (thirteenth agent, 2026-12-20)
Built as designed in State 12: `hooks/record.ts` (checks, record file, status text) and the calls in `hooks/auto-clear.ts`. `tsc` clean, 11 of 11 unit tests pass, `claude plugin validate` passes.
- Record: `~/.claude/projects/<project>/auto-clear/attempts.json`. A damaged file is kept as `.bad-<time>` and counts as a self-stop; a file that cannot be read also stops the mod.
- `$` may be passed past an import only into a `function` declaration (not an arrow function); the unit tests catch this because the module then does not load.
- New driver scenario `autodup` (forced failure, then a restart); `autoreal` prints the status and the record, `IDLE=<s>` sets the quiet time after `/handoff`.

Live (Haiku, `acceptEdits`, scratch folders):
| Scenario | Result |
| --- | --- |
| `autoreal`, loop and agent, real hook and skill | 1/1: one clear, record PASS on all five checks |
| `autodup`, `/handoff` makes the loop again | 1/1: record FAIL "loop exists 2 times", stopped; after a restart still off, 0 asks; `/auto-clear on` removed the stop |

A refusal by a PreToolUse settings hook reaches the mod as `isError` with the text `PreToolUse:<tool> hook error: ...`, not as `deny`; the mod counts both. Seen live in a user turn, so the counter itself was not seen going up.

Trial copy `~/.claude/trial-mods/auto-clear-1220/auto-clear` refreshed from this code (no running `claude.exe` had it loaded; 11 of 11 tests pass there). Start command as in State 11.

Not proven: the counts of refusals and firings live; a prompt over 1000 characters live (the user's present loop has 218); a lost loop live (unit test only); Opus; a real 140k crossing.
Known limits: a duplicate made after the `/handoff` turn is not seen; a loop deleted in a UI during the clear counts as lost and stops the mod, and so would a recurring loop that expires in that window.

Loop firing (`autoreal`, `CRON='*/1 * * * *'`, `IDLE=200`, 1 run): record PASS, and the loop fired three times in the new conversation (07:28:27, 07:29:27, 07:30:27), 40 s after the `/handoff` turn for the first time.
So the loop does run on after a clear; the tick missing in State 10 fits the busy session. None of the three fell between the handoff request and the end of `/handoff`, so the firing count stayed 0.

## State 14: installed for the main checkout only (fourteenth agent, 2026-12-20 ~16:10 PHT)
The user approved a project install in real mode with the limit 140k. Not approved: user-wide install, push, merge. No mod code changed. This replaces the start line of States 11 and 13: no `--plugin-dir` any more.

**Changed**
- `.claude/settings.local.json` of the main checkout (gitignored): `enabledPlugins["auto-clear@ts3-local"] = true` and `extraKnownMarketplaces["ts3-local"]` (the trial folder). All other keys compared, identical. Backup next to it: `settings.local.json.bak-auto-clear-1220`.
- New `~/.claude/trial-mods/auto-clear-1220/.claude-plugin/marketplace.json`. The mod is read from that folder in place, so a change of the trial copy reaches the next session without a reinstall.
- `~/.claude/plugins/known_marketplaces.json` lists `ts3-local`. That file is user-wide, but enables nothing.

**Measured in scratch projects (2.1.353, interactive, Haiku)**
| Case | Result |
| --- | --- |
| `claude plugin install --scope local` while a session runs there | the running session loads the mod at once. So it was NOT used in the main checkout |
| The two keys written by hand while a session runs there | that session does not load it, also not after a turn or a plugin change in another folder |
| Next session in that folder | installs and loads it by itself: on, 140k, idle, 0 attempts |
| Second session started there while the first still runs | the FIRST session then loads the mod too |
| Session in a git worktree inside that project | not loaded: on Windows each worktree has its own local settings file |
| Session in an empty folder | not loaded |
| Installed and `--plugin-dir` together | loaded once, `--plugin-dir` wins. The two keep separate on/off values |

**Not verified:** a session in the real main checkout. A test session there would have loaded the mod into the live session (row 4). After the restart, `/auto-clear status` must say on, 140k, 0 attempts.
Until that restart, start no second `claude` in the main checkout and do not run `/reload-plugins` in the live session.

- By reading the code: `claude -p` sessions are not touched (`isInteractive`), and turns of sub-agents do not start a clear. Every interactive session in the main checkout gets the mod. A session moved with EnterWorktree was not tested.
- Off: `/auto-clear off`. Undo: end the session, remove the two keys (or restore the backup, if nothing else changed since), start again.
- Leftovers: scratch folders, their `~/.claude/projects` entries and trust entries in `~/.claude.json`.

## State 15: first real use failed twice, fixed in code, NOT run live, NOT installed (fifteenth agent, stopped at the context limit, 2026-12-20)
Evidence: `attempts.json` (two attempts) and the transcripts of sessions 0006643f (before) and 6c44314e (after). Times are UTC, PHT is +8.

| Time | What happened |
| --- | --- |
| 09:07:05 | main turn ends at 144,219 tokens, two agents run |
| 09:07:10.9 | request 1 (4bz9ea) names one loop and two agents |
| ~09:07:28 | agent aa88... gets background shell `brukylhsl` |
| 09:07:36.7 | READY. The last Stop list now has the shell, which the model was never told about |
| 09:07:54 | the shell ends. Its notification goes to the agent, so the mod does not hear of it |
| 09:08:08 | postponed: "the handoff lacks shell ... brukylhsl". Next try was due at 09:18:08 |
| 09:10:07.9 | both agents "stopped from Remote Control", before any clear. The mod has no call that stops agents |
| 09:10:55.6 | `/clear` typed by the user (`<command-name>/clear` in the new transcript, no mod clear in the record) |
| 09:10:56.2 | request 2 (mwsqqq) made, 155,042 tokens, session 0006643f: the figures of the old conversation |
| 09:10:58.5 | the clear is done, the queued request 2 starts in the new conversation |
| 09:11:28.6 | a user message comes into that turn: attempt 2 ends as postponed, "the session is in use" |

**Causes**
1. `unsafe()` wanted every id of the last Stop in the handoff, also of tasks that started after the request.
2. The hook for a typed `/clear` calls `reset($, 0)`, which ended the 10 min pause, and `tick()` did not look at `isTypedClear`. The SessionEnd hooks keep the old conversation alive for about 3 s, enough for a tick.

**Changed** (`hooks/auto-clear.ts`)
- `tick()` asks nothing while the user's `/clear` runs; `ask()` checks it and the session id again after its awaits.
- `withLate()`, `addLate()`: tasks (not loops) that started after the request are added to "## Agents" of the handoff by type and id, without the command text.
- The request allows ToolSearch, because CronList can be a deferred tool.

**Tested:** 14 of 14 unit tests. `tests/typed-clear.test.ts` replays the second failure: with the two `isTypedClear` checks taken out it fails (the request is sent), with them it passes. `withLate()` has a unit test, `addLate()` in `tick()` has none.

**Not done:** `tsc`, every live scenario on this code, the installed copy (still State 14 code).

**Next**
1. `tsc` for mod and probe, then live in scratch folders: `autoreal`, `autocancel`, and a new scenario where the user types `/clear` during the retry pause, over the limit, with a slow SessionEnd hook. Also an agent that starts a shell during the handoff turn.
2. Back up `~/.claude/trial-mods/auto-clear-1220/auto-clear` beside itself, then copy from the commit. Whether a changed copy reloads in a running session was not measured (State 11 assumed it could, State 14 says next session).

**Open:** a typed `/compact` or `/resume` may have the same race (by reading the code, not tested). Any finished agent or loop firing in the 60 s window postpones the clear by 10 min. A late shell that ends before the clear gives "unknown" in the agents check, not a fail.

## State 16: typed /compact and /resume guarded, NOT run live, NOT installed (sixteenth agent, stopped at the context limit, 2026-12-20)
Review of the two commits of State 15: no fault found in the `/clear` guard or in `withLate()` / `addLate()` by reading.

**Same fault for `/compact` and `/resume`: yes**, shown by unit tests that fail on the State 15 code and pass now (the event order in the tests is mocked, not seen live). `/compact` had a second fault by reading: no turn ends after it, so the old token figure stayed and the mod could ask for a clear of the small conversation.

**Changed** (`hooks/auto-clear.ts`)
- `typed` replaces `isTypedClear` and holds the name of the running `/clear`, `/compact` or `/resume`. All three cancel an attempt under way, and `tick()` and `ask()` send nothing while one runs. The quiet time starts again after it.
- Only `clear` switches off the last check in `session.load`, so an open `/resume` list cannot let our own clear through unchecked.
- A `session.compact` hook takes over the new token figure (0 if none is given; not for sub-agents or `precompute`).

**Tested:** 16 of 16 unit tests (`claude plugin test .` in the mod folder, 26 s). With the State 15 mod code the same tests give 14 pass, 2 fail (`/compact`, `/resume`). The `/compact` test covers both faults together, not each alone.

**Postpones by a finished agent or a loop in the countdown:** 0 of 2 attempts in `attempts.json`. One was the missing shell id, the other "the session is in use" from a user message.

**Not done:** the test of the whole late-task sequence, `tsc`, every live scenario, the installed copy (its `hooks/auto-clear.ts` has the same hash as the State 14 code, checked).

**Next**
1. Test of the late-task sequence, in the style of `play()` in `tests/typed-clear.test.ts`: `classic.Stop` with an agent, request, `turn.start` with the request text, write the handoff with its marker, `classic.Stop` with agent and shell, new `savedAt`/`liveAt` in the hook files, `turn.complete` READY, then the ticks.
   Set `AUTO_CLEAR_WINDOW_MS` small with `mock.env`. The mocked `clear` must call `$.session.load` with `messages: []`. Use the `$` of the test there: a call on the `$` of a mock handler is refused.
2. `tsc` for mod and probe. The types are not in this worktree; the trial copy has them in `.claude-plugin/types` (2.1.353). Git does not ignore that folder here: do not commit it.
3. Live, in a scratch copy as in State 3: `autoreal` (needs `REPO`), `autocancel`, and two new driver scenarios: `/clear` typed in the retry pause with a slow SessionEnd hook, and an agent that starts a shell during the handoff turn. Better also a typed `/compact` and a dismissed `/resume` list.
   `TS3W.exe` was running at this stop: one scenario at a time.
4. Only then back up and update the installed copy, as in State 15 point 2. First measure in a scratch project whether a changed copy reloads in a running session: if it does, the update reaches the live session at once.

## State 17: unit and first live proofs, NOT installed (seventeenth agent, stopped at the context limit, 2026-12-20)
Mod code unchanged since 824da20fc6. The installed copy is untouched.

| Check | Result |
| --- | --- |
| `tsc`, mod and probe | pass |
| Unit tests | 17 of 17. New: `tests/late-task.test.ts` (whole late-task sequence). With `addLate()` switched off it fails |
| `autolateshell` (new): agent starts a shell during the handoff turn | 1 of 1: the shell id was added to the file, one clear, one request |
| `autopauseclear` (new): `/clear` typed in the retry pause, SessionEnd hook of 28 s | 1 of 1: 0 requests in the new conversation. Control with the State 14 mod: 1 request, so the test does catch the fault |
| `autopausecompact` (new), `autoreal`, `autocancel` | in the chain below, not read at this stop |
| `autoswap` (new): does a running session take a changed copy of an installed plugin | written, NOT run |

Test limit: the test engine takes no new session id from a mocked `session.load`, so the mock answers `skip: 'bottom'`, which means that the mod let the clear through.

**Running at this stop**, hidden, one scenario at a time, about 25 min from 09:30 UTC. `S` = `<scratch>/ac17`.
`S/out/chain3.txt` ends with `ALLDONE`. Order: `pcold`, `cc1`, `ccold`, `ar1`, `ca1`, `ls3`, `pc3`, `cc2`; output of each in `S/out/<name>.txt`.
`pcold` and `ccold` use the State 14 mod and are expected to fail.

**Next**
1. Read only `grep -hE "want|TIMEOUT|VOID|VERDICT" S/out/<name>.txt | cut -c1-200`. In `autoreal` the last Bash call may time out (State 10): driver, not mod. After `ca1` the last line of the screen must show the mod on, since the on/off value is shared.
2. After `ALLDONE`, run from the main checkout: `node tools/harness/detach.ts --out S/out/chain4.txt --cwd S -- node S/run2.cjs S sw1:autoswap`. The runner sets `TERM`: without it the trust prompt draws `>` and the driver stops.
   It adds a marketplace `ts3-swap-probe` to the user-wide `known_marketplaces.json` (enables nothing). Its "after /reload-plugins" step is the control: that one must show the new copy, else the run proves nothing.
3. If all pass: back up the installed `auto-clear` folder outside `~/.claude/trial-mods/auto-clear-1220`, copy from the commit, verify by hash (the line endings may differ). If `autoswap` shows that a running session reloads by itself, not while an attempt is pending in `attempts.json`.

Leftovers: the folder `S`, entries of its runs in `~/.claude/projects`, trust entries in `~/.claude.json`.

## State 18: installed (eighteenth agent, 2026-12-20 09:41 UTC)
Mod code unchanged since 824da20fc6, installed from d6520f4e7c. All 10 files match the commit by git blob hash. Real mode, 140k, main checkout only.
Backup of the State 14 copy: `~/.claude/trial-mods/auto-clear-1220-backup-state14`. Undo: copy it back, then `/reload-plugins`.
`claude plugin list --json` names the trial folder as `readFromFolder`. The old copy in `plugins/cache/ts3-local` is not the one read.

| Live scenario (Haiku, scratch folders) | Result |
| --- | --- |
| `autoreal` | 1 of 1: one clear, handoff turn ran, loop live, agent result arrived after the clear, `STATUS.md` trimmed |
| `autocancel` | 1 of 1: 0 clears for Esc, cancel, Esc while the clear is pending, off |
| `autopauseclear` | 2 of 2. State 14 mod fails it, as expected |
| `autopausecompact` | 2 of 2: 0 requests, 0 clears. State 14 mod fails it, as expected (1 request, 1 clear) |
| `autolateshell` | 2 of 2: late shell id added to the file, one clear, one request |
| `autoswap` | 1 of 1: the running session kept the old copy after 20 s, a turn, `/clear` and a second session in the folder, and took the new one with `/reload-plugins` |

**Open:** the live session in the main checkout keeps the State 14 mod until `/reload-plugins` or a restart (not tested in that session). `/auto-clear status` does not show the version. Leftovers as in State 17: a guard refuses deletes by agents.

## State 19: hard limit BUILT, unit tests only, NOT run live (nineteenth agent, stopped at the context limit, 2026-12-20)
Branch `feature/auto-clear-hard-limit-1220`. Setting `AUTO_CLEAR_HARD_TOKENS`, default 180000. Below it nothing is meant to change.
- Cause of the postpones: every `prompt.submit`, agent notifications included, and every foreign main turn called `foreign()`, which ended the attempt and started the 10 min pause.
- At the hard limit: READY, checks, clear, no countdown. Retry pause at most 60 s. No HOLD: an open question goes into the file and into the `/handoff` arguments.
- A message that comes in meanwhile is written to `auto-clear/held-<session>.json`, dropped from the old conversation, added to "## Arrived late" of the handoff, and sent as its own prompt after the `/handoff` turn (or to the old conversation when there is no clear).
- A slash command, a picture, or a failed write passes as before and postpones the clear. A half-typed prompt holds it.
- Tests: `tests/hard-limit.test.ts`, 24 of 24 in all pass. `claude plugin validate` passes.

**Next:** `tsc`; live in a throwaway config folder (`CLAUDE_CONFIG_DIR`). Idea: a small fake API server through `ANTHROPIC_BASE_URL` that reports 190k tokens, so no login is needed. Prove: a message typed in the handoff turn, an agent report in it,
`/auto-clear status` in it, Enter while the clear is pending, Esc in the handoff turn with a kept message (the engine may refuse it until the next input), and that `drop` really keeps a task notification out.

## State 20: hard limit run live, one fault fixed (twentieth agent, 2026-12-20)
- Driver: `tools/claude-clear-probe/driver/hard.ts <case> <new-run-folder> <mod-copy>`: throwaway `CLAUDE_CONFIG_DIR` and project, a fake API on localhost that reports the token counts, a stub for the auto-handoff hook. No login, no real tokens. About 30 s a case, five at once work. Run it from a scratch copy with `npm i`.
- Fault found live: the engine puts a dropped prompt back into the prompt box. It counted as half-typed, so a message typed near the clear always blocked it, and Enter would have sent it twice. Now the mod empties the box, only when it holds exactly the kept text (`isSameDraft`).
- Pass, 1 run each unless noted: `hard` (2), `during` (with the fix, 2), `paste`, `two`, `agent` (2), `pending`, `pendingend` (before the fix), `question`, `draft` (2), `soft`, `softmsg`, `softagent`, `status` (the last five before the fix), `veto` (forced failed clear), `esc`.
- `tsc` clean, 29 of 29 unit tests. New ones: reload recovery, resend after Esc, the 60 s retry, the prompt box.

**Open:**
- After Esc the engine refuses the kept message until the next input. The box is empty by then; the text is only in `auto-clear/held-<session>.json` if the session is closed first, and is sent when that session is resumed.
- A crash between the clear and the sending: the messages are in "## Arrived late" of the handoff and in the held file, but a fresh session does not send them by itself.
- A kept message is taken off the disk only after its submit call settles, so a crash in between can send it twice.
- Not run live: the real auto-handoff hook with the hard limit, real model answers, a picture or a typed command in the handoff turn, the 60 s retry, a reload, several agents at once, loops that fire in the window.

## State 21: size limits (0.3.1, 2026-12-22), unit tests only, NOT run live
- Limits: handoff-live.md `liveCap` (default raised 4096 to 8192; loops, agents and open questions alone were about 3.6 KB), status file `statusCap` 12288. The mod reads them and `statusSections` from .claude/claude-autoclear.json; its defaults mirror hooks/config.ts.
- Request states the limits and asks to replace the current block (the old "edit in place, never grow" text conflicted with the size guard, which denies growing an oversized file).
- Before each request the mod copies the status file to `.claude/status-archive-<time>-full.md`; an oversized old handoff goes to `handoff-live-archive-<time>.md`.
- After READY both are measured; too big: one extra request, then the clear goes on whatever came of it.
- status-trim.ts is unchanged except that the mod passes `statusCap` (a single oversized block is already in the full copy).

**Fixed (2026-12-22):** the three second-request cases ended with "postponed, the session is in use". Cause (logged in the test engine): the extra request is sent from the `turn.complete` hook and comes back through the mod's own `prompt.submit` hook (origin plugin `auto-clear`), so `foreign()` raised `seq`; `turn.start` did recognise the turn. Over the hard limit the same path would also have kept the request as a message (new test fails on the old hook: 1 request instead of 2). The hook lets its own marked request through. 45 of 45 mod tests pass (two new: user message during the extra request postpones; over the hard limit the request is sent). Not run live.

**Review fixes (2026-12-22), unit tests only:** without `statusSections` the status file is only edited in place, with no size limit and no trim. A rewrite after the extra request is undone when the text of "## Loops" or "## Open questions" changed in more than white space, also when Esc, a message or a foreign turn ended the attempt; when the undo cannot be written, there is no clear. The /handoff args name the full first version after a shortening. A foreign turn before the extra request postpones the clear, also over the hard limit; the next try starts with a full request.
