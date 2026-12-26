# 2529: love and kraken letters with no home or mailbox (`lettermailnull`)

2026-12-21. Built from decompiled code. NOT RUN in game. Switch `lettermailnull` (tuning `kLetterMailNull`), default ON because it restores EA's intended behavior. Counters 13360-13362 (13363-13369 spare). Code: `mods/ts3fixes/src/LetterMailNull.cs`, check `LetterMailNullChecks.cs`.

## Cause

- [verified, decompiled] `LoveLetter.CreateLetterAndPlaceInMailbox` and `KrakenInsuranceLetter.CreateLetterAndPlaceInMailbox` make the letter out of the world, then call `receiver.LotHome.FindMailbox()` and `mailbox.AddMail(...)` with no null check. A receiver with no `LotHome` (a homeless townie), or a home with no mailbox, throws a NullReferenceException, and the letter just made stays out of the world.
- [verified] EA guards the sibling paths: `Gift.SetGiftParametersAndPutInMailbox` uses `LotHome?.FindMailbox()` and returns when there is none; the Computer book mail, `Skill` certificates and `RewardsManager` check too.
- Callers that lose work on the throw [verified]:
  - `AttractionNPCBehaviorController.AttractionLoveLetterAlarm`: the call comes before `SetLoveLetterAlarm()`, which re-arms the one-shot alarm. One throw ends love letters for that relationship for good, while the gift alarm next to it keeps running.
  - `KrakenManager.KrakenHelper.DoKrakenAttack`: the boat driver may be a homeless townie. The throw skips the `PushGetOut` of every occupant of the destroyed boat and the rest of the payout loop.
  - `Lifeguard`'s fake-drowning rescue: a lifeguard with no home skips the Flirt and the notice.

## Fix

- Before each EA method: when the receiver has no `LotHome` or no mailbox, skip it (no letter is made), as EA's gift code does. The caller then goes on: the love-letter alarm re-arms, the kraken attack gets everyone out of the boat.
- Otherwise EA's method runs unchanged. No EA tuning value changes. The hooks go in only when the switch is on at load.

## Proof status

Not run in game. Offline rows and a live count of Sims with no home or mailbox in `LetterMailNullCheck run`.

Forced repro `lettermailnull-force`, queue `tools/harness/queues/force-lettermailnull-1221.json`. The agent step
`lettermailnull_force` calls both EA methods for a homeless NPC, off arm then on arm. Counters: would 14130 (love) and
14131 (kraken) with the switch off, fixed 13360 / 13361, errors 13362; `LetterMailNullCheck result` writes them to the log.
Built from code, not yet run in game.

Forced repro plan: call `KrakenInsuranceLetter.CreateLetterAndPlaceInMailbox` and `LoveLetter.CreateLetterAndPlaceInMailbox` for a homeless townie, and for a household whose mailbox was deleted with buydebug.
- Off: NullReferenceException.
- On: no exception; counters 13360 / 13361 count one each, no out-of-world letter left.
Chain check: fire `AttractionLoveLetterAlarm` by reflection on a controller whose selectable Sim has no mailbox; on, `mLoveLetterAlarmHandle` is valid again afterwards.

## Overlap

simler90's core mod replaces `Lifeguard` but keeps this call unchanged; this hook sits on the callee, so there is no clash. `attractionalarm` runs before this point and does not cover it. NRaas: none known.
