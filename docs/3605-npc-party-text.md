# 3605: npcpartytext, the NPC party invitation text can be lost or throw

2026-12-22. Static read of the decompiled 1.67 code (kept local in `game-copy/`). Built, forced repro written, not yet run in game.

Switch `npcpartytext` (tuning `kNpcPartyText`), **default ON**: an EA bug fix that gives the text the rule EA's call version already has. Counters 35250-35255.

## The bug [verified, decompiled]
- With Generations (EP9), `NpcParty.PartyStartingSoon.DoNpcInvitationPhoneCall` sends the "starting soon" step as a call or, on a coin flip, as a text: `PhoneService.ReceiveText(host, guest, ReceiveJoy, icon, "PartyStartingSoon...", DoPartyStartingSoon)`.
- `DoPartyStartingSoon` is the party's own step. It shows the invitation notice, adds the map tag and dresses the host for the party.
- **The call** (`CallInvitationToNpcParty`) runs it when answered and also when missed: `OnMissed` calls `OnAnswered` after `kTimeoutForMissedNpcPartyPhoneCall` (15 sim-minutes).
- **The text** runs it only from `ViewText.OnCallFinished`. `Phone.PushReceiveTextInteraction` queues the `ViewText` as a cancellable UserDirected interaction, so the step is lost or late when:
  - the player cancels the "Receive Text" entry;
  - it fails to start: `Call.Run` returns at `PlaceCall` when the phone is busy, before `OnCallFinished`;
  - it waits behind a long order or sleep, and the party starts without the step.
- `ViewText.OnCallConnected` reads `(mOtherSimDesc as SimDescription).CreatedSim.IsFemale` with no null test whenever a TNS text is set, which both party texts have ("PartyStartingSoon", "MissedTheParty"). If the host has no Sim object when the text is read, the interaction throws, the reading Sim is reset, and the invitation is lost as above.

## The fix
1. `Phone.PushReceiveTextInteraction` hook: when a callback is given (only the party invitation text passes one), the queued `ViewText` is watched with a NeverPersisted alarm at EA's own `kTimeoutForMissedNpcPartyPhoneCall`.
   - If the text has not started by then (`StandardEntryCalled` false: still waiting, cancelled or failed), the callback runs then, as EA's missed call does.
   - The callback is also cleared from the `ViewText`, so a later read only shows the text and the step never runs twice.
   - A text that started is left to EA.
2. `ViewText.OnCallConnected` hook: when a TNS text is set and the sender has no Sim object, EA's body runs without its TNS line. The same TNS is then shown with the sender's description, which supplies the name and gender.

No Sim is moved and no tuning is changed. A cancelled text stays cancelled; only the party's own step runs, as for a missed call. The hooks go in only when the switch is on at load.

Limit: the alarm is not saved. A save and load inside the 15 minutes falls back to EA's behaviour.

## Counters
| Slot | Meaning |
|---|---|
| 35250 | would: an invitation text not started at the deadline (runtime switch off) |
| 35251 | invitations run at the deadline |
| 35252 | tns would: a party TNS read with no sender Sim object (switch off) |
| 35253 | such TNS shown from the description |
| 35254 | invitation texts watched |
| 35255 | errors |

## Proof status
Not run in game yet. Forced repro `npcpartytext-force`, queue `tools/harness/queues/force-npcpartytext-1222.json`:
- EA's `PushReceiveTextInteraction` runs on the active Sim's phone with a test callback (no party is touched).
- The queued text is removed before it starts, as a player cancel does, and the job waits past the 15 sim-minutes.
- Off: the callback never runs, would 35250 up (BROKEN).
- On: it runs once, 35251 up (FIXED).
- Errors 0.

The TNS guard is not forced, because its off arm resets the reading Sim. 35252/35253 show it in play.

## Overlap
docs/573 parks other phone-party leads; this method pair is not hooked elsewhere. No NRaas, zoezoe or simler90 code read.
