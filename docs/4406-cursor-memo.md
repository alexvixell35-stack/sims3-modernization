# 4406. Hover cursor retests the object's interactions every 3 UI ticks (cursormemo, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `cursormemo` (tuning `kCursorMemo`), default ON (performance, UI only;
only the cursor icon can lag, by at most 100 ms). Source `mods/ts3fixes/src/CursorMemo.cs`, check
`Fixes.CursorMemoCheck run|result`.

## Cost

- [verified, decompiled `SceneMgrWindow.OnTick`, `mPickUpdateFrequency = 3`] every third UI tick, mouse at rest or not,
  `ChangeCursorIfNeeded` asks `HudModel.CurrentSimHasValidInteractionsOn(object under the cursor)`.
- [verified] that runs `IGameObject.HasAnyInteraction` for the active Sim. For an ordinary object it asks every open
  opportunity, then tests the object's pairs until one passes. An object whose pairs all fail runs every Test about
  10-15 times a second while the mouse rests on it. Sim targets are cheap (no Tests in the Sim override).
- [verified] only the cursor icon depends on the answer: the callers are `ChangeCursorIfNeeded` and
  `HudModel.LotHasValidInteractions` (also a cursor check).
- Sibling of `tooltipthrottle` (docs/74): the same mouse-at-rest shape, not covered by it.

## Fix

One swap, installed only when the switch is on at load: `HudModel.CurrentSimHasValidInteractionsOn` keeps its last answer
with its key (object id, pick type, cursor pixel, active Sim, the Sim's posture, its queue count and head) and returns it
for the same key within `PollGate.PeriodMs` (100 ms, the tooltipthrottle window in `TickMemo.cs`) of wall time. Any change
of key (mouse moves, another object, a new active Sim, a posture change, a player order) or an older answer runs EA's
method and renews the memo. One entry only.

Nothing but the cursor icon changes: clicks build the pie menu through `OnPick` as before, and no interaction is tested,
queued or blocked differently.

## Counters

| Slot | Meaning |
|------|---------|
| 40060 | answer from the memo while the active Sim is an NPC (never in play) |
| 40061 | answer from the memo, household or selected active Sim |
| 40062 | errors (the probe also adds a memo answer that differs from a fresh one) |
| 40063 | would: switch off, a repeat with the same key within 100 ms |

## Proof status

Forced repro `cursormemo-force`, queue `tools/harness/queues/force-cursormemo-1222.json`. The agent calls
`Fixes.CursorMemoProbe(object id)` on an object of the active Sim's lot: two cursor checks back to back, then EA's answer
worked out fresh. Off: `would` 40063 rises (BROKEN). On: `fixed` 40061 rises and no mismatch (FIXED). Errors 40062 at 0.
Built from code, not yet run in game.

Save safety: the key is kept as plain values and game types (locals in the hook, static fields for the kept answer), no object of ours, so the hook's frame can be saved while EA's method runs (`waitinglocals`). No key object is made per call any more.
