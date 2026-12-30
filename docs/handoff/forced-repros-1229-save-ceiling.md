# Forced repro: save that waits for a clouded lot (ceiling)

Repro `clouded-save-refused-sv` (id historical, rewritten), draft queue
`tools/harness/queues/drafts/save-ceiling-forced-1229-ea.json.draft` (pins FILL). Not run.

Read in source (not measured):
- A save is not refused for a lot: `SgWriteJudge` (CloudedSaveBarrier.cs:763) drops the answers of the refusal checks,
  `SgOutRefuse` clears the result under `sSgWrite` (CloudedSaveGuard.cs:407). The asked name is written.
- The write goes to a new name only if the full copy fails (CloudedSeparateSave.cs `SgCopyFirst`).
- Ceiling: `SgRetry` (CloudedSaveGuard.cs:908) stops after 30 s (`kSaveRetryTravelMs`, CloudedCore.cs:371-375). It runs in two
  settles per save (copy first, then the write; `SgBegin` resets the clock), so one save can wait about 60 s.
- Notice: "save-guard: ERROR written with lots still out: ..." (log) plus an in-game notification.

Forced by: re-cloud lot 0x6C11001CBF267060, `saveguard-fail`, `save_game` under a new name.
Void: no `save retry ... left>0` line (N/A), or the lot never goes out (`targetLotIn`).
Not checked: live run; `ms` of the second retry line; `same: ref` lot count across a reload may drift.
`queues/save-pagein-first-1224.json` still runs the id and was written for the refusal: its log rules are stale.
Not run before commit (another agent is the only starter): selftest-all, native selftest, gate.
