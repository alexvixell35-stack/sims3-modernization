# 2500. Repairman done-check uses EA's own repair filters (repairdone, 2026-12-21)

Status: built from code, NOT RUN in game. Switch `repairdone` (tuning `kRepairDone`), ON by default because it restores EA's intended behavior. Source
`mods/ts3fixes/src/RepairDone.cs`, check `Fixes.RepairDoneCheck run|result` (`RepairDoneChecks.cs`).

## Bug

- [verified, decompiled `RepairmanSituation.Fixing`] Fixing arms a repeating `CheckIfEverythingRepaired` alarm
  (`Repairman.CheckTime` minutes) and a `TimeUp` alarm (`Repairman.MaxFixingTime`, 4 h). The check moves to
  `HangAroundBeforeLeaving` only when `Lot.FindBrokenObject()` returns null.
- [verified, decompiled `Lot.FindBrokenObject`] it returns any object whose `Repairable.Broken` is set (outside the active
  home's public and hidden apartment rooms), or a SimBot with the ShortOut buff. It never asks the questions EA asks when
  the repairman picks a repair:
  - `RepairableComponent.CanBeRepairedByHandyman()`: false for `ScratchableRepairable` (furniture a pet scratched),
    `UmbrellaBreakable`, the cheap `StereoRepairable`, the PvZ plants, and the science station when its tunable is off.
    EA's own `CallHandyMan.Test` and `ResortManager` check it.
  - the repair interactions' `IsServiceableBySim(worker)` (for example `TV.RepairTV`).
  - whether he can reach it: `CommonDoor.CanServiceIgnoreLock` leaves the repairman out, so a door locked against him
    keeps him out of the room.
- Effect: one such object keeps the repairman on the lot until `TimeUp`, 4 h after he starts, even when every object he
  can fix is fixed. Any cat or dog household with one scratched sofa sees this on every call.

## Fix

A swap of `RepairmanSituation.Fixing.CheckIfEverythingRepaired`. EA's body runs first. If it left Fixing (nothing broken),
nothing else happens. Otherwise the hook walks the lot's objects the way `FindBrokenObject` does and keeps a broken object
only when:

1. it is in the world,
2. `CanBeRepairedByHandyman()` is true,
3. `IsServiceableBySim(worker)` is true, and
4. he can route to it. A route probe is made only when a door on the lot refuses him (`CommonDoor.IsAllowedThrough`). The
   probe is EA's own 0.5-3 m ring from `ScenarioSituation.RouteToSim`, limited to the object's room.

A shorted-out SimBot still counts, because EA's `RepairFrankenstein` is his to do. If no broken object is kept, the hook
moves to EA's `HangAroundBeforeLeaving`, as EA does when nothing is broken. From there EA's own leave path runs (0.3 h
wait, socials extend it, then `LeaveLot`).

- `Lot.FindBrokenObject` is unchanged. Social tests and the ServoBot use it.
- No EA tuning value changes. Player orders are untouched: only the NPC repairman's leave timing changes.
- Cost: the hook goes in only when the switch is on at load. It runs once per `Repairman.CheckTime` (5 min) while a
  repairman is fixing, and only when EA still sees a broken object. Unbounded worlds: one lot's objects; nothing tied to
  world size.
- Siblings: the Flooding scenario worker uses the same `FindBrokenObject` check. It is left to `scenariohelpcap`
  (docs/2501), which caps that stay at EA's `kTimeToHelp`. `ResortManager.HourlyCheck` sends resort maintenance while
  `FindBrokenObject` sees only objects of this kind (leads-svc-repair lead 1). That is a separate lead and is not fixed here.

## Counters

| Slot | Meaning |
|------|---------|
| 13180 | Fixing ended early: EA still saw something broken, none of it his |
| 13181 | at that moment, broken objects passed over: not for the handyman |
| 13182 | ... not serviceable by him, or not in the world |
| 13183 | ... no route (a door refuses him) |
| 13184 | errors (EA's state kept) |

## Proof status

Not run in game. Offline: build and self-checks only. Forced repro to run later: on the home lot, `BreakObject` a TV and
a sofa with `ScratchableRepairable`, then `Repairman.Instance.MakeServiceRequest(lot, true, ObjectGuid.InvalidObjectGuid)`
and skip time. Measure from the TV's repair to `HangAroundBeforeLeaving`. With the switch off this is about 4 h (TimeUp).
With it on it is one check, 5 min or less, and 13180 counts. Variant: a broken TV in a room behind a door locked against
everyone outside the household (13183 counts).
