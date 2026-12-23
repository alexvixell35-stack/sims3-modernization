# 12218. Costumes at a costume party, and SimFests without a performer (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/PartyStage.cs`, checks in `PartyStageChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**When a SimFest is ended.** Only when it can never start any more: nobody has signed up, no performer is on the way, EA's time for accepting performers is over, and EA would not announce a new SimFest today either. The last condition matters because EA's limit for announcing one is later than its limit for performers; ended in between, the same SimFest would be announced again. A performer who is on the way keeps the SimFest waiting, up to EA's own end when the venue closes.

**Decision: on by default, and silent.** EA ends a SimFest that did not begin with the same method, and shows no message there. The shipped English texts were searched for every line that names the SimFest and for shows, performances and events that are cancelled or called off; no fitting cancel notice was found. "The magic show has been cancelled." and the text for a cancelled steady gig are about something else, and "That's it for today's SimFest! See you all next time!" belongs to the end after the awards, so none of them is shown.

**Where the numbers come from.** The fixes add none of their own. The ten-minute step and all time limits are EA's.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `costumeguest` | on | 114030 / 114031 / 114032 | a guest in a costume is no longer treated as wrongly dressed at a costume party |
| `simfestnostars` | on | 114033 / 114034 / 114035 | a SimFest without a performer asks for another one, and ends when it is too late |

114036-114049 are spare.

## costumeguest

- Cause: a costume party that is planned on the phone has everyday wear as its dress code, and the party's rule calls every other outfit wrong. EA's own code puts the hosts and all guests into costumes when the party begins.
- When: Every costume party of a player household: Sims around react to each guest in a costume as to somebody who is dressed wrongly, and the one who changes back into everyday wear is dressed right.
- Fix: at a costume party the outfit category of the costumes is not wrong. Every other answer stays EA's.

## simfestnostars

- Cause: performers are called once, when the SimFest is announced. When none of them arrives, EA's ten-minute check only sends the host back to his place; the check during the show, in contrast, calls a new performer each time. Once no more performers are accepted, the wait still goes on until the venue closes.
- When: The performers called at the start are stopped on their way: they get another task, cannot reach the lot or leave again. Guests and map tags then stay with a SimFest that never begins.
- Fix: after EA's own ten-minute step, and only when that step has neither started nor ended the show, the fix looks at who is coming. Somebody has signed up, is just asking to join, performs, or is a performer on the way to this lot: nothing happens. Otherwise, while performers are still accepted, one performer is called with EA's own method and sent to the stage, exactly as EA does it during the show. When it is too late for a performer, the SimFest is ended with EA's own silent `CleanupSimFest`.

## Overlap

- simler90's core mod changes `Party.IsClothingStyleInappropriate` and already lets costumes pass at costume parties. `costumeguest` is then not installed.
- simler90's core mod also changes `ShowStage.CreateAnNPCPerformer` and `ValidPerformer`. This fix calls the installed version and does not hook them; the waiting step itself is not changed by that mod.
- #1751 hooks `PullAudienceToLot`, `CreateAnNPCPerformer` and `ValidPerformer`. No method is hooked twice, and its choice of performers also applies to the ones called here.
- `SimFestKeep.cs` works on the award at the end of a SimFest, a different method.

## Looked at and left alone

- EA's method takes a random townie and gives him a performer's job when he has none. The fix calls it once more every ten minutes at most, and not while a performer is on the way; EA does the same during the show. #1751 is about that choice.
- Costume parties given by townies have costumes as their dress code already and are not affected.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1223`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

`simfestnostars-force` needs Showtime. The buy catalogue lists no show stage (run of 2026-12-23: 3225 products tried, none makes one), so the
agent step makes the small stage by its key, puts it on the home lot or else the first lot with room, and removes it at the end. That it can be
placed there is not proven yet; "setup: ..." is no verdict.
