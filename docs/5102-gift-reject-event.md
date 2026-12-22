# 5102. Rejected gift reports "Give Gift", not "PillowFight" (giftrejectevent)

2026-12-22. Built from code; offline checks pass; not yet run in game.

## Bug [verified, decompiled Sim.GiveGift, DreamsAndPromisesDelegateFunctions, wish tuning]
- `Sim.GiveGift.DoAcceptReject`, not-spoiled branch: when liking plus the trait scores of the gift stays below `GiveGiftTuning.kLTRToAcceptGift`, EA sends `SocialEvent(kSocialInteraction, actor, target, "PillowFight", wasAccepted: false)`.
- The accept path (`TransferGiftFromActorToTarget`) sends "Give Gift" with wasAccepted true.
- Every listener keyed on the social name sees a rejected pillow fight that never happened and never sees the rejected gift. Wish feedback (`BaseSocialFunction`, `AnySimSocialFeedbackCommon`) matches the social name and, through `SuccessRequirementFlags`, wasAccepted; the wish primitives "PillowFight" and "Give Gift" both use it.
- [inferred] A copy-paste slip: nothing in the reject branch relates to a pillow fight.

## Fix (giftrejectevent, ON: logic fix, user rule 12-22)
- For that one outcome, our copy of EA's not-spoiled branch (trait learning, the same notice) sends "Give Gift" with wasAccepted false.
- Every other outcome (accept, spoiled reject, no relationship) runs EA's method unchanged.
- Event data only: all Sims. The hook goes in only when the switch is on at load.

## Counters 44220-44223
| Slot | Meaning |
|---|---|
| 44220 | rejections reported as "Give Gift" (NPC giver and target) |
| 44221 | rejections where EA sent "PillowFight" (switch off) |
| 44222 | errors |
| 44223 | as 44220, with a household or selected Sim involved |

## Proof
- Forced repro `giftrejectevent-force`, queue `force-giftrejectevent-1222.json`.
- Two NPC Sims (not selectable, so no notice shows); a relationship is made if missing (liking starts below the accept bar); an object near the target that EA's rule rejects stands in as the gift (nothing moves on a reject). EA's `DoAcceptReject` runs and a listener lists the social events sent.
- Not yet run in game.

## Sibling: Pillow Fight target event (pillowrecipient, ON: logic fix)
- [verified, decompiled Sim.PillowFight.Run] at the end of a fight EA sends `SocialEvent(Actor, Target, "PillowFight", wasRecipient: false)` and `SocialEvent(Target, Actor, "PillowFight", wasRecipient: false)`.
- Every other paired social site sends true for the second Sim (for example "Pet On Floor"). Listeners that check `WasRecipient` (wish and memory feedback) never see the target's side of a pillow fight.
- Fix: our copy of `PillowFight.Run` sends the second event with wasRecipient true. EA's jig, props, state machine, loop, outcome and relationship code are unchanged; private members are reached by reflection. The not-yet-accepted entry path runs EA's method.
- Counters: 44224 fights that sent the target's event as recipient, 44225 would (switch off: EA's pair sent after a started fight), 44226 errors.
- Proof: forced repro `pillowrecipient-force`, queue `force-pillowrecipient-1222.json`. The closing event pair is sent through EA's `EventTracker` as the hooked `Run` sends it, between two NPC Sims, and a listener on the target reads `WasRecipient`. The fight itself is not forced (two Sims must route and animate for about 20 sim-minutes). Not yet run in game.
