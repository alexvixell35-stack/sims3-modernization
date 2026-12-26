# 2129. Fish bowls: the global autonomous feeder goes stale (fishfeeder, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `fishfeeder` (tuning `kFishFeeder`), default ON because it restores
EA's intended behavior. Source `mods/ts3fixes/src/FishFeeder.cs`, check `Fixes.FishFeederCheck run|result`.

## EA's defect

- [verified, decompiled `FishBowlBase.FeedAutonomously`] The autonomous feed keeps one global feeder: static `sFeeder`,
  set in `Run`, and static `sClearFeederAlarmHandle`, a 60 minute `NeverPersisted` alarm added by the bowl that was fed.
  Only that alarm's callback (`ClearFeeder`) clears the two statics after a successful feed.
- The autonomous `Test` answers false for every Sim but `sFeeder` while it is set.
- The alarm is owned by one bowl and is not saved, and neither static is cleared at world quit. Selling or replacing
  that bowl inside the hour, or loading a save in the same session, kills the alarm and leaves `sFeeder` set.
- [verified, `GameObject.AddOrResetAlarm`] When the feeder itself feeds again, a non-invalid handle is only re-timed
  (`SetNewAlarmTime`), which does nothing for a handle the manager no longer holds. No new alarm is ever added.
- In game [inferred from the code]: from then on no other Sim, in any household, feeds fish on their own until the
  game is restarted; fish starve unless fed by hand.

## Fix

- Swap of the autonomous definition's `Test`. Before EA's body, on autonomous tests only, a stale feeder state is
  cleared the way `ClearFeeder` clears it: the feeder Sim is destroyed, or the handle names no live `ClearFeeder` alarm
  (looked up in the alarm managers of the bowl's lot, the feeder's lots and the global one; one dictionary lookup each).
  A feeder that is this Sim with no alarm yet (its own running feed) is left alone.
- World quit: both statics are cleared.

A player's "Feed" order never reaches this test (EA's own first line refuses non-autonomous use there). Nothing is saved.

## Counters

| Slot | Meaning |
|------|---------|
| 28830 | would: switch off, stale feeder at Test, or statics set at quit |
| 28831 | stale feeder cleared at Test |
| 28832 | statics cleared at quit |
| 28833 | errors |

The slots were picked by hand above every reservation: `tools/registry.ts` has no free contributor block left, so they
are not in `registry-reservations.json` and may need renumbering at import.

## Proof status

Not run in game. Offline: Roslyn build, refs-resolve-check, fix-repro-check, swap-stack-audit, queue dry-run.

Forced repro `fishfeeder-force`, queue `tools/harness/queues/force-fishfeeder-1222.json`. `setup` makes another Sim the
feeder and the handle a removed alarm; `trigger` runs EA's autonomous Test on a fish bowl for the active Sim (or the
Test's first step alone when the world has no bowl); `read`: off the other Sim is still the feeder (BROKEN, would
28830), on both statics are cleared (FIXED, fixed 28831).

Overlap: none. docs/907 covers other `FishBowlBase` members.
