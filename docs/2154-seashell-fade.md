# 2154: a refused sea shell pick-up leaves an invisible shell (seashellfade)

Status: built from code 2026-12-22, **default ON** (EA bug fix; water / beach rule of 2026-12-22), **not yet run in game**. Switch `seashellfade`, tuning `kSeashellFade`. Counters 28664-28666 in the water-1222 block 28664-28671 (`kCounterSlots` 28680). Lead A5 of the 12-22 beach research.

## 1. EA code [verified, decompiled]

- `Seashell.CollectSeaShellCommon(Sim, Seashell)` is the shared pick-up of `Seashell.Collect`, `Seashell.CollectUnderwater` and the EP10 treasure chest.
- It calls `Target.FadeOut()` first, then `Actor.Inventory.TryToAdd(Target)`.
- Only the success branch removes the shell from the world and calls `SetOpacity(1, 0)`. The false branch returns at once; Collect and CollectUnderwater ignore the result, so nothing un-fades the shell.
- `TryToAdd` is false when `CanAdd` fails: `ValidForThisInventory` refuses the item, or the inventory has a cap (`mMaxInventoryCapacity`) and no space left.
- The shell then stays in the world at opacity 0. Its spawner (`MaxSpawnCapacity` 1) makes nothing new until EA deletes the untaken object.
- The treasure chest destroys its shell on false, so there the leftover is gone anyway.

## 2. Fix

- `CollectSeaShellCommon` is wrapped (whole-method swap; EA's body runs unchanged).
- After EA's false, a shell that still exists gets EA's own `SetOpacity(1, 0)`. Successful pick-ups are not touched.
- Applies to every Sim (an EA bug fix; no household twin). Swapped only when the switch is True at load (`ApplyTuned`); at runtime the switch off keeps EA's result and counts would-fix.
- Results differ from EA only in that case: the shell is visible again and can be picked up later.

## 3. Counters and check

| slot | meaning |
|---|---|
| 28664 | refused pick-up un-faded (fixed) |
| 28665 | refused pick-up left faded with the switch off (would fix) |
| 28666 | errors |

`Fixes.SeashellFadeCheck("run" | "result")`; result line `seashellfade result (switch on|off): would 28665=n, fixed 28664=n, errors 28666=n`.

## 4. Forced repro

Repro `seashellfade-force`, queue `tools/harness/queues/force-seashellfade-1222.json`, agent step `seashellfade_force` (setup / trigger / read / undo).

- Setup makes a Conch with EA's `Seashell.Make` in front of the active Sim and caps the Sim's inventory at its item count. This is for the repro only; undo restores the cap and destroys the shell.
- Trigger calls EA's `CollectSeaShellCommon` once.
- Off arm: EA's false, verdict BROKEN, would 28665 up. On arm: EA's false, verdict FIXED, fixed 28664 up.
- Not yet run in game.

Behaviour on a 4x or streamed world: unchanged (per pick-up, no world data).
