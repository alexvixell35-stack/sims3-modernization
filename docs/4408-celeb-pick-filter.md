# 4408. Celebrity picker filter restarts its scan after every removal (celebpickfilter, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `celebpickfilter` (tuning `kCelebPickFilter`), default ON (performance,
same rows, EP3 only). Source `mods/ts3fixes/src/CelebPickFilter.cs`, check `Fixes.CelebPickFilterCheck run|result`.

## Cost

- [verified, decompiled `PieMenu.HideNonSocializableCelebritySimsAndPickerIfNecessary`] called at pie open for every
  enabled picker item whose definition is not valid for strangers. With EP3 installed and a first row that is a Sim, it
  walks the rows and, after each row it removes (a celebrity the actor may not socialize with,
  `CelebrityManager.CanSocialize`), takes a fresh enumerator and starts again from row 0.
- With k removals over n rows that is up to n*k `CanSocialize` calls per picker item; Sim pickers can list the whole town.
- [verified] `CanSocialize` only reads state (household, pet, celebrity, age, mini relationship, impressed list, online
  dating), so the restart changes nothing but the cost.

## Fix

One swap (on the internal `Sims3.Gameplay.UI.PieMenu`, not the public window `Sims3.UI.Hud.PieMenu`; the first build named
the window and never installed, seen in the 2026-12-22 load), installed only when the switch is on at load: the same checks as EA (EP3, empty lists, first row a Sim, which
Sim's rules apply), then one `List.RemoveAll` pass with EA's test. The same rows are left, in the same order, and the
method answers the same (true when no row is left). With the runtime switch off the hook runs EA's method and counts the
rows it removed (`would`).

Scope: the pie menu's pickers (player UI). No interaction is tested, queued or blocked differently.

## Counters

| Slot | Meaning |
|------|---------|
| 40080 | rows removed in one pass (each would have restarted EA's scan), NPC actor |
| 40081 | the same, household or selected actor |
| 40082 | errors |
| 40083 | would: switch off, rows EA removed, each restarting its scan |

## Proof status

Forced repro `celebpickfilter-force`, queue `tools/harness/queues/force-celebpickfilter-1222.json`. The agent makes up to
four adult NPCs level-1 celebrities the active Sim may not socialize with (levels restored on undo), builds a picker item
mixing them with socializable Sims and calls EA's private method. Off: `would` 40083 rises (BROKEN). On: `fixed` 40081
rises (FIXED). Both arms must leave the same rows (the read line compares with the expected count). Errors 40082 at 0.
Needs EP3. Built from code, not yet run in game.
