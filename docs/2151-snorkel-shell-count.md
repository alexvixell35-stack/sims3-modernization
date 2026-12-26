# 2151: snorkel finds that are not shells count as "Shells Collected" (snorkelshellcount)

Status: built from code 2026-12-22, **default ON** (EA bug fix; water / beach rule of 2026-12-22), **not yet run in game**. Switch `snorkelshellcount`, tuning `kSnorkelShellCount`. Counters 28656-28659 in the water-1222 block 28656-28663 (`kCounterSlots` 28680). Lead A4 of the 12-22 beach research.

## 1. EA code [verified, decompiled]

- `Snorkeling.GiveObject` picks the find type by `kObjectTypeWeights` (shipped: Rock 5, Gem 25, Shell 65, Object 5, Gnome 1). Only the Shell type calls `MakeSeaShell`.
- When the item goes into the Sim's or the family inventory, it raises `ScubaDivingSkill.ShellsCollected` by 1 **for every type**, then hands shells and rocks / gems to the Collecting skill by type.
- The sibling `Seashell.CollectSeaShellCommon` counts real shells under `ShellsCollected` and bottles under `BottlesCollected`.
- `ShellsCollected` is the journal stat "Shells Collected" and feeds the Pearl Diver reward (`PearlDiverCompleted`: `ShellsCollected >= kNumPearlDives`), which raises the value of shells in that Sim's inventory.
- With EA's weights about 36% of snorkel finds are not shells (most of them gems), so the journal count and Pearl Diver run ahead of the shells actually found.

## 2. Fix

- `Snorkeling.GiveObject` is wrapped (whole-method swap; EA's body runs unchanged). The wrapper reads `ShellsCollected` before and after.
- `Snorkeling.MakeSeaShell` is wrapped too, only to mark "a shell was made" in a per-Sim table that the GiveObject wrapper sets and clears.
- When GiveObject raised the count and no shell was made, the wrapper takes EA's +1 back. Item, notice, event and Collecting stay EA's.
- Applies to every Sim (an EA bug fix; no household twin). Swapped only when the switch is True at load (`ApplyTuned`); at runtime the switch off leaves EA's count and counts would-fix.
- Results differ from EA: rocks, gems, toys and gnomes no longer count as shells; Pearl Diver is reached by shells, as its name and the shell-collecting sibling say. Counts already in a save are not changed.

## 3. Counters and check

| slot | meaning |
|---|---|
| 28656 | non-shell find not counted (fixed) |
| 28657 | non-shell find counted with the switch off (would fix) |
| 28658 | errors |
| 28659 | shell find counted (EA's count kept) |

`Fixes.SnorkelShellCountCheck("run" | "result")`; result line `snorkelshellcount result (switch on|off): would 28657=n, fixed 28656=n, shells 28659=n, errors 28658=n`.

## 4. Forced repro

Repro `snorkelshellcount-force`, queue `tools/harness/queues/force-snorkelshellcount-1222.json`, agent step `snorkelshellcount_force` (setup / trigger / read / undo). Setup sets `kObjectTypeWeights` to Rock alone for the repro (EA's array is restored by undo), trigger makes a Snorkeling instance with EA's Singleton for the active Sim and calls EA's GiveObject once. Off arm: ShellsCollected +1, verdict BROKEN, would 28657 up. On arm: unchanged, verdict FIXED, fixed 28656 up. Not yet run in game.

## 5. Not built from the same lead set

- A3 (route failure on every snorkel find): skipped. Whether the find's `AddExitReason(CanceledByScript)` cancels the lap depends on the route's `ExitReasonsInterrupt` mask, whose default is set natively (`Route` is abstract in SimIFace); the managed code alone does not prove that `DoRoute` returns false there.
- B5 (one more lap after a failed ocean lap): skipped, see the PR notes of the water-1222 batch.

Behaviour on a 4x or streamed world: unchanged (per find, no world data).
