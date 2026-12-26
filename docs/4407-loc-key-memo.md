# 4407. Tuned interaction name key rebuilt on every name lookup (lockeymemo, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `lockeymemo` (tuning `kLocKeyMemo`), default ON (performance, same
answers). Source `mods/ts3fixes/src/LocKeyMemo.cs`, check `Fixes.LocKeyMemoCheck run|result`.

## Cost

- [verified, decompiled `InteractionDefinitionUtilities.GetInteractionLocalizationKey`] for a tuned pair, every call builds
  the key with a StringBuilder from the tuning's `FullObjectName` (Substring, Replace) and `ShortInteractionName` (or a name
  guessed from the definition type), and asks the native `StringTable.HasLocalizedString` for the target type and then
  each base type up to the first non-Sims3 type.
- [verified] it runs for every pie item name twice (`PieMenu.InitInteractionMenuItems` and `CreateInteractionMenuItem` both
  reach `GetInteractionName`), for each HUD queue entry name and for the `OnMenuItemSelect` telemetry.
- The answer depends only on the target type, the tuning (both name fields are `readonly`), the definition type when the
  short name is empty, and the string tables, which do not change after load.

## Fix

One swap, installed only when the switch is on at load: the answer is kept per (target type, tuning, definition type) and
returned on a repeat. A call that throws in EA (bad tuning) keeps nothing and throws as before. Untuned pairs (EA returns
the empty string) run EA's method. At most 4096 keys; the table is emptied when full.

Not done here (from the same lead): passing the name from `InitInteractionMenuItems` into `CreateInteractionMenuItem`
(the second call goes through private UI methods and the EP4 punishment suffix; the memo already removes the costly part)
and dropping the dead `Attribute.IsDefined` in the untuned branch of the generic `GetInteractionName` (a generic base
method; not worth a swap of its own).

## Counters

| Slot | Meaning |
|------|---------|
| 40070 | key from the memo |
| 40071 | unused (the key does not depend on a Sim) |
| 40072 | errors (the probe also adds memo answers that differ from a fresh one) |
| 40073 | would: switch off, a repeat of a key already worked out |

## Proof status

Forced repro `lockeymemo-force`, queue `tools/harness/queues/force-lockeymemo-1222.json`. The agent calls
`Fixes.LocKeyMemoProbe(active Sim, object)`: each tuned pair's key asked twice, then EA's fresh answer with the memo
bypassed. Off: `would` 40073 rises (BROKEN). On: `fixed` 40070 rises and mismatches are 0 (FIXED). Errors 40072 at 0.
Built from code, not yet run in game.

Save safety: the key object is made and used only inside `LkmFind` and `LkmKeep`, which have returned before EA's method runs, so the hook's frame holds only game types (`waitinglocals`). A repeat costs the same as before; a first ask makes one more small key object.
