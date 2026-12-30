# Question batch: open questions no longer hold the auto-clear (12-29)

State: built on `bugfix/question-batch-1229`, not merged, not live. Contains `bugfix/session-cost-hooks-1229` @ d44f788905.

## What it does
- `.claude/hooks/questions.ts` (SessionStart, UserPromptSubmit, Stop): one file per terminal, `.claude/questions/<pid>-<start time>.json`, gitignored. Batch after a start or clear, "1a 2b 3 yes" closed by code, questions of a closed terminal move to the next session that starts. Rules for use: handoff skill, "Open questions".
- `orchestrator-guard.ts`: the main session may Write its own questions file only; the content is checked by `questions.ts` `check()`.
- auto-clear mod (since 0.3.2): an open question is written down and answered READY at every size; HOLD below the hard limit only for a half-done step that cannot be undone.

## Goes live
With the merge to master in the main checkout: hooks and settings are read from there. Terminals that are open must be restarted for the new hook entries and the mod.

## Only the user's typed reply is an answer (review fixes)
- A rule closes nothing. After 6 h the model may add a suggestion with a committed line of CLAUDE.md or AGENTS.md; the batch shows it. `~/.claude/CLAUDE.md` counts only when `~/.claude` is a git repository (it is not today, so there is no committed text to check).
- The hook input does not say where a prompt came from (probe on 2.1.358). The auto-clear mod (0.3.3) sees it and runs first: it notes prompts of origin `composer` in `.claude/questions/typed-<session>.json` (last 20). A resent message has origin `plugin` even with `asUser`, so it is never noted; the same for scheduled prompts. No mod: nothing is closed by code.
- "1a" closes only as the first typed prompt after the batch stood word for word in an answer (Stop), with no other numbered list in between.
- A model record needs `by: "model"` and `words`; the words must stand in a transcript row of origin `human`, typed or queued, sent after the question was written down or last closed, pasted blocks left out. It is shown to the user once as recorded by the model.
- An answer is fixed; only opening again is allowed, and then only later words close it.
- The guard compares real paths (links, 8.3 names, trailing dots and spaces, `::$DATA`).

## What code cannot prove
- That the model's `answer` means what the quoted words say, or that the words were about that question. The user sees both once.
- An accepted prompt suggestion that is only "1a" probably reaches the mod as `composer`: it may count as typed (he pressed the keys, the model wrote the text). In the transcript check it does not count.
- A short paste that Claude Code does not mark as pasted counts as typed. So does anything another program types into the terminal.
- A shell command can write the questions file, the journal or the transcript; the guard sees the file tools only.
- A list of choices without numbers at the line start, shown after the batch, is not seen: "1a" then still counts for the batch.
- A message from the phone app (origin `bridge`) or one that was kept and resent is not taken as an answer by code.
- The model decides whether to write a question down; a question it forgets is only in `handoff-live.md` or lost.
- A pid that is in use again without a known start time counts as alive (Linux, macOS), so its questions wait until it ends.
- Transcript fields (`origin`, `promptSource`) are not documented: if they change, records are refused and questions stay open.
- Not run: selftest-all, a live clear with the new hook, the changed `autohold` case of `tools/claude-clear-probe/driver/drive.ts`, Linux and macOS.

## Mod tests
`claude plugin test .claude/mods/auto-clear` needs about 510 s. Under `timeout 110` two test files are killed ("the file did not load", exit code 143) and count as 2 failures; with 580 s the unchanged code gave 81 pass, 0 fail.
Full run at 9b29e97bbe (0.3.3): 84 pass, 0 fail, 487 s.

## Follow-ups (recorded at the merge, 12-29; no code change yet)
- `questions.ts:66-69` ignores mid-turn messages stored as `queued_command`, so an answer typed mid-turn is not accepted as a record.
- `questions.ts:200`: a numbered list in the same message as the batch keeps "1a" valid.
