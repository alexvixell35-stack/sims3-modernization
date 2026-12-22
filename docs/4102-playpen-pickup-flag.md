# 4102: playpen "toddler being picked up" slot left after a reset (playpenpickup, playpenpickuphh)

Status: built from code 2026-12-22, **not yet run in game**. Switches `playpenpickup` and `playpenpickuphh` (tunings `kPlaypenPickup`, `kPlaypenPickupHousehold`), both **default ON**. Counters 38220-38224 (block 38220-38229, `kCounterSlots` 38260). Forced repro `playpenpickup-force` (state replay), queue `tools/harness/queues/force-playpenpickup-1222.json`. Branch `fix/playpenpickup`, based on `fix/staleflagclear` (docs/2326): same pattern, same decision (`SfcDecide`).

## 1. EA code [verified, decompiled PlaypenClassic]

`PlaypenClassic+TakeOut.Run` (actor: the adult, target: the toddler in the pen) sets the saved `mToddlerBeingPickedUp1` or `2` to the toddler's `SimDescriptionId` after `StandardEntry`, and clears it only at its normal end. It has no `Cleanup`.

A reset of the adult (or an exception) between those two points keeps the id. The adult's reset does not reset the playpen, because the adult is Standing with no container; only the playpen's own `DoReset` clears the slots.

The kept id makes `IsBeingPickedUp(toddler)` true, and that has four effects:
- The toddler's queued `BeingPickedUp`, which the player cannot cancel, runs `while (Target.IsBeingPickedUp(Actor)) Sleep(1)` forever.
- The in-pen interactions (play, pick up toy, nap) refuse the toddler.
- The pen cannot be dragged.
- The pen cannot take a second toddler.

All of this lasts until the pen is reset.

## 2. Fix

The `TakeOut.Run` hook reads the slots at Run start. When the Run ends by any path, including a reset, it checks each slot. A slot that did not hold the toddler's id at the start, but still holds it at the end, gets EA's release (slot = 0).

The decision is staleflagclear's `SfcDecide`. Household, selected and unknown-scope adults need `playpenpickuphh`, because the slot is saved with the playpen (docs/1024). The hook goes in only when a switch is on at load. With both switches off at runtime, it only counts would (38223).

Counters:

| Counter | Meaning |
|---|---|
| 38220 | slot cleared (NPC) |
| 38221 | slot cleared (household) |
| 38222 | household left to EA |
| 38223 | would |
| 38224 | errors |

## 3. Forced repro (state replay)

A live TakeOut needs a toddler in the pen and a reset of the adult at the right instant. The force step therefore replays the state on a bought playpen:
1. It writes slot 1 exactly as TakeOut does after `StandardEntry`.
2. It runs the hook's end-of-Run path (`Fixes.PlaypenPickupAfter`, what the hook's `finally` runs when the Run ends by a reset).
3. It reads EA's private `IsBeingPickedUp(toddler)`, the test the toddler's `BeingPickedUp` loops on.

Results:
- Off: still picked up, would 38223, verdict BROKEN.
- On: released, cleared 38220, verdict FIXED.

A live arm (put a toddler in, push Take Out, reset the adult mid-pickup) is the next step once a toddler-in-pen setup step exists.

## 4. Not fixed here

- TakeOut's own waits (`while (Target.CurrentInteraction != null && !(... is InPenIdle)) Sleep(5)` and the `CancelAllInteractions` loop) have no exit check. Fixing them needs a rewrite of EA's Run (lead).
- A slot already stale in a save (left before this fix) is cleared only by a playpen reset. A `BeingPickedUp` exit for "no Sim in `ActorsUsingMe` runs TakeOut on this toddler" is a possible follow-up (lead).
