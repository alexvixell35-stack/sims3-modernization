# Handoff: log-read-guard false refusals (branch bugfix/log-guard-refusals-1230)

Cause (replayed from the two refused transcripts):
- loop rule: `%(format)`, `for-each-ref`, the ref `HEAD` (read as `head`), a `cat > list` after `done`, grep patterns and `ls`/`grep -l` operands all counted.
- `probe-out/cleanup/**` lists (tsv, keep/delete txt) and `node -e` naming a work subfolder there were refused.
- Still refused on purpose: `grep -o` over `probe-out/queue/*.jsonl`, `head` over `*-stacks.txt` in a loop, `probe-out/cleanup/*.log`.
- "Stored tool result of cleanup.ts source": no such refusal found in the transcripts; covered by the likeliest form (grep pattern holding `for|do|cat|probe-out`) [inferred].

Done: self-check ok (398 cases); the 8 allow cases fail on the master hook; `node tools/selftest-all.ts` 5 PASS 0 FAIL (6 TIMING deferred).

Also allowed (12-30): the exact state file names hold, publish-failed, saveslim-next in the queue folder (job-running, ai-pause-pct, *.lock already passed).

Open before merge: rule review (ts3-rule-reviewer), `gate-check.ts --branch bugfix/log-guard-refusals-1230`, merger. No merge and no change to the live hook from this branch's author.

Seen, not changed: a command whose text holds `log-requests` (an edit script) is refused as a store write.
