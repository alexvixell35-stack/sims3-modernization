# 3606: groupinvitedialog, one availability dialog per invitee in a group invitation

2026-12-22. Static read of the decompiled 1.67 code (kept local in `game-copy/`). Built, forced repro written, not yet run in game.

Switch `groupinvitedialog` (tuning `kGroupInviteDialog`), **default ON**: a UX logic fix that follows EA's own sibling path. Counters 35260-35262.

## The bug [verified, decompiled]
- `Phone.Call.DetermineOutcomeForMultipleSims` (Invite Over and Invite to Lot with 2 or more Sims) asks every invitee with `DetermineCallOutcome(..., showDialog: false, ..., showFailDialog: true)`.
- `DetermineSimAvailabilityAndShowFailDialogIfNecessary` then opens a modal "too late" / "too early" / "at work" dialog for each unavailable invitee: 7 invitees at 23:00 make 7 dialogs in a row, then EA's own summary.
- EA's summary already says who declined (the `RejectedTns` notice, or the `RejectedAll` dialog), and EA's other group path, `DetermineOutcomeForInviteOver`, asks every invitee with `showFailDialog: false`.

## The fix
Inside one group call, the first unavailable invitee still shows EA's availability dialog (the reason stays visible); later invitees are asked without it, as in `DetermineOutcomeForInviteOver`. Answers, EA's liking hits and EA's summary are unchanged. Single-Sim calls are untouched. No tuning, no Sim moved.

## Counters
| Slot | Meaning |
|---|---|
| 35260 | would: a repeat availability dialog shown (runtime switch off) |
| 35261 | repeat dialogs left out |
| 35262 | errors |

## Proof status
Not run in game yet. Forced repro `groupinvitedialog-force`, queue `tools/harness/queues/force-groupinvitedialog-1222.json`: at 23:00, EA's `DetermineOutcomeForMultipleSims("InviteOver", ...)` for 3 adults on an EA `CallInviteOver` instance, on its own task; `auto_dialog` steps close the dialogs. Off: dialogs 2 and 3 shown, would 35260 = 2 (BROKEN). On: left out, 35261 = 2 (FIXED). Errors 0.

## Overlap
`datecallhours` (#1456) is untouched. No NRaas, zoezoe or simler90 code read.
