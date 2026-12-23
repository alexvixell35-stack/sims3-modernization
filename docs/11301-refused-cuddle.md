# 11301. Who says no has done nothing (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/RefusedCuddle.cs`, checks in `RefusedCuddleChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**The hook of the wish (12-23, `makeoutwish`).** Installed from `Fixes.Apply`, always, with the switch read per call. Before that it was installed at app startup and refused in game ("already compiled"), because EA builds its delegates for the wishes at app startup [the refusal is verified, the reason inferred]. So this part did nothing. `Check run` now says UNEXPECTED when this hook is missing. Not run in game since.

Checked, in the right order already: `CuddleSeatedKiss`, `CuddleSeatedMakeOut`, `SocialInteractionA`, `WooHoo`, the hot tub, the shower, the leaf pile, the elevator and the rabbit holes report after the answer. `CuddleRelaxing` starts only after a yes. `kCuddled` is sent after a yes at all four places, "made out" in a rabbit hole as well.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `cuddlecheatorder` | on | 100010 / 100011 / 100012 | a Sim who refuses a cuddle, a kiss or making out is not reported as cheating |
| `makeoutwish` | on | 100013 / 100014 / 100015 | the wish to make out in a hot tub is fulfilled only when the other Sim agrees |

100016-100019 are spare.

## cuddlecheatorder

- Cause: the action reports the cheating of both Sims before it asks the other one. "Refused" is still false at that moment, so the one who is asked is always reported, whatever he says and even when he never comes.
- When: Ask a married Sim for a cuddle on the sofa or on a bed, or for a kiss, for making out or for the vibrating bed while cuddling. He says no. He still "committed a disgraceful act: cheating"; for a celebrity that can become a scandal. Six actions have this order: sofa cuddle, bed cuddle, the three on the bed, and the cuddle in the Store sauna.
- Fix: the report about the Sim who is asked waits until he has answered (`Conversation.UpdateOnSelectingInteraction`, the call EA takes the answer from). On yes it goes out exactly as in EA's game, on no it does not, and when he never comes there was no answer and no report. The report about the Sim who asks goes out at once, as today. On the bed (kiss, make out, vibrate) both Sims run the action and report; both reports about the one who is asked wait.

## makeoutwish

- Cause: the event "made out" is sent after the action, also when it was refused. The wish looks only at the hot tub and the partner.
- When: The player promises "Make Out in Hot Tub with ...", the other Sim says no, and the wish pays its lifetime happiness.
- Fix: the wish does not count an event of a "make out" that was refused. All other tests are EA's. WooHoo, which uses the same function, is not touched.

## Overlap

- simler90's core mod replaces `Run` of `CuddleRelaxingKiss`, `CuddleRelaxingMakeOut` and `CuddleSeatedMakeOut`. No `Run` is swapped here, so both stay in place and work together: the report and the answer go through the same two methods there.
- #1810 (`fix/socialties1222`) also swaps `Conversation.UpdateOnSelectingInteraction` (`StxSelectHook`). The two swaps stack; each only looks at the result.

## Looked at and left alone

- `MakeMoveSimA` (sit closer on the sofa) reports no cheating at all, also when accepted. Whether EA wanted one there is not clear.
- `ChallengeDelegateFunctions.HotTubSocialFeedbackFunction` is a copy for challenges; no shipped challenge uses it.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
