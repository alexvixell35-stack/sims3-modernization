# 4705. Skin colour change built and dropped every 2 sim-minutes (skintandup)

2026-12-22. Built from code; offline checks pass; not yet run in game.

## Waste [verified, decompiled 1.67]
- Every 2 sim-minutes, each Sim outdoors in strong sun or frost reaches `SimTemperature.AddGetSkinColorChangeInteraction` from the SimUpdate temperature block. Three buffs lead there: Sunburnt, Suntanned and Frostbitten.
- Each call builds these objects:
  - a new `GetSkinColorChange.Definition`;
  - an instance of it;
  - for the sun buffs, three `PosturePreconditionSetData` objects plus their options object.
- Then `InteractionQueue.AddAfterCheckingForDuplicates` drops all of them when the queue already holds an interaction of the same definition type, actor and target (`DoesQueueContainDuplicateInteraction`).
- A busy Sim keeps the queued one for a long time, so every call in that time is garbage.

## Fix (skintandup, ON)
- Before EA's body, the hook runs EA's own duplicate test on the Sim's queue: same definition type, same actor, same target.
- When the test holds, the hook returns. EA would add nothing in that case either, and nothing else in the method has an effect. The result is exact.
- The hook goes in only when the switch is on at load.

## Counters 41850-41852
- 41850: calls answered early.
- 41851: calls EA would drop (switch off).
- 41852: errors.

## Proof
- Forced repro `skintandup-force`, queue `force-skintandup-1222.json`.
- `SkinTanDupCheck("force")` works on the active Sim:
  1. It removes the Suntanned moodlet.
  2. It makes one real call, which queues EA's own interaction.
  3. It makes three more calls.
- Expected results:
  - off arm: would +3;
  - on arm: early +3;
  - both arms: exactly one interaction queued.
- Not yet run in game.
