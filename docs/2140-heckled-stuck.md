# 2140. Heckled flag kept when the heckler's reset alarm is lost (heckledstuck, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `heckledstuck` (tuning `kHeckledStuck`), default ON because it restores EA's
intended behavior. Low impact. Source `mods/ts3fixes/src/HeckledStuck.cs`, check `Fixes.HeckledStuckCheck run|result`
(`HeckledStuckChecks.cs`). Found by the 2026-12-22 "leaks" sweep (state on one Sim that only an alarm on another Sim undoes).

## EA's code

- [verified, decompiled `Sim+Heckle`] `Run` sets the target's `Heckled` (field `Sim.mHeckled`, saved with the Sim object), adds the
  SlippedUp buff and arms `Actor.AddAlarm(kHeckleCooldown` (shipped 30 min), `HeckleReset)`: the alarm belongs to the heckler. `HeckleReset`
  clears the target's flag; for a Sim outside a stage show nothing else does (a stage show's own `Cleanup` clears its performer,
  and the stage heckle's watch interaction clears it in its `Cleanup`).
- [verified, decompiled `AlarmManager`] the manager drops all alarms of a disposed owner. The heckler is usually an NPC passer-by;
  if it leaves and despawns within the 30 minutes, the target stays Heckled until its own Sim object is re-created.
- [verified] Effects: Heckle's `Definition.Test` refuses a Heckled target (nobody can heckle it), and
  `BuffFeelingUnlucky.ShouldAdd` lets the Feeling Unlucky moodlet in for a Heckled Sim as if it had the Unlucky trait.

## Fix

Lazy repair at the two read sites: before EA's Heckle `Definition.Test` and before `BuffFeelingUnlucky.ShouldAdd`, a Heckled Sim
for whom `AlarmManager.Global` keeps no `HeckleReset` timer naming it (a `Sim+Heckle` instance whose target is this Sim) gets
EA's own clear (`Heckled = false`, what `HeckleReset` does). Any other pending `HeckleReset` (the stage show's watch interaction)
counts as pending, and an alarm table that cannot be read keeps the flag. All Sims (EA-intent restoration: no teleport, fake or
new save data; CLAUDE.md, docs/1024). No EA tuning value changes; no player order is blocked or redirected.

- Cost: the hooks go in only when the switch is on at load. Nothing runs for a Sim that is not Heckled. For a Heckled Sim the
  whole alarm table is scanned (the heckler is unknown); after a scan that found a pending reset, that Sim is not scanned again
  within a sim-minute.
- Unbounded worlds: the scan is proportional to the number of pending alarms and runs only in the 30 minutes after a heckle.

## Counters

| Slot | Meaning |
|------|---------|
| 28628 | Heckled cleared |
| 28629 | would: a stale flag seen with the runtime switch off (kept) |
| 28630 | errors (flag kept) |
| 28631 | spare |

## Proof status

Forced repro `heckledstuck-force`, queue `tools/harness/queues/force-heckledstuck-1222.json`. The agent step
`heckledstuck_force` sets an NPC's Heckled flag with EA's setter and arms no reset (the state a despawned heckler leaves), then
calls EA's own Heckle `Definition.Test` with another NPC as actor. Off must show `would` 28629 up and the flag kept; on `fixed`
28628 up and the flag cleared; errors 28630 at 0. Built from code, not yet run in game.
