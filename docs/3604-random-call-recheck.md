# 3604: randomcallrecheck, random calls are not rechecked when answered

2026-12-22. Static read of the decompiled 1.67 code (kept local in `game-copy/`). Built, forced repro written, not yet run in game.

Switch `randomcallrecheck` (tuning `kRandomCallRecheck`), **default ON**: an EA bug fix that applies EA's own caller rules a second time. Counters 35240-35242.

## The bug [verified, decompiled]
- `Phone.FindCallParticipants` picks the caller of a random chat or invitation call from `GetAppropriateCallers`, which runs `Call.CanCallSim(caller, callee, ...)`: the caller is refused when dead (and not a playable ghost) or not contactable.
- `PhoneService.PlaceCall` then rings for `kRandomCallTimeout` (25 sim-minutes), and the answering Sim may walk to the phone for longer. The caller can die (old age, fire) or leave town (story progression moves the household out, the description is disposed) in that time.
- When the phone is picked up (`Phone.Answer.Run` -> `Phone.AnswerCall` -> `PhoneCall.Pickup`), nothing looks at the caller again:
  - `RandomChatCall.GetQueryResponse` asks the player, then `OnChat` creates a relationship with the caller and runs `CallChat.DoChat` (a 30-60 minute chat). Only `OnAnswered`, which runs after the chat, tests `IsValidDescription`.
  - `RandomInvitationCall.GetQueryResponse` reads `mCaller.Household.LotHome` first thing: a caller whose household is gone throws inside the Answer interaction, and the answering Sim is reset. `invitecallreply` (docs/573 §5) guards only the later `OnAnswered` step, which this throw never reaches when a played Sim answers.

## The fix
A hook on `PhoneCall.Pickup` (EA's "picked up" step; `Phone.AnswerCall` is its only caller). For a `RandomChatCall` or `RandomInvitationCall` that is still pending, the caller is checked with `CanCallSim`'s caller rules (null, not a valid description, dead and not a playable ghost, not contactable) plus "has a household". When it fails, the call is ended with EA's `Abort(callMissed: false)`, the path EA uses for a call that stops before pick-up: the phone drops it, and `AnswerCall` plays EA's own `JustHangup` branch and returns. Other call kinds are untouched.

- No Sim is moved and no tuning is changed. The player's "Answer" order runs: the Sim picks up and hangs up, because the call is over.
- Hook installed only when the switch is on at load; with the runtime switch off the hook only counts (35240).

## Counters
| Slot | Meaning |
|---|---|
| 35240 | would: a gone caller was picked up (runtime switch off) |
| 35241 | random calls hung up at pick-up |
| 35242 | errors |

## Proof status
Not run in game yet. Forced repro `randomcallrecheck-force`, queue `tools/harness/queues/force-randomcallrecheck-1222.json`: EA's `RandomChatCall` built with a stand-alone dead, household-less caller record (never placed on a phone, so nothing rings), then EA's `PhoneCall.Pickup`. Off: picked up, would 35240 up (BROKEN). On: hung up and no longer pending, 35241 up (FIXED). Errors 0.

## Overlap
`invitecallreply` (docs/573 §5) hooks `RandomInvitationCall.GetQueryResponse` and `OnAnswered`; this fix hooks `PhoneCall.Pickup`, which runs before both, so no method is hooked twice. `foreigndead` (docs/3602) covers foreign callees. No NRaas, zoezoe or simler90 code read.
