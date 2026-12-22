# 4104: caregiver monitor built and dropped in one call (caregivermonitorlazy)

Status: built from code on 2026-12-22, **not yet run in game**.

- Switch `caregivermonitorlazy` (tuning `kCaregiverMonitorLazy`), **default ON**. This is a performance change with the same result.
- Counters 38240-38242 (block 38240-38249, `kCounterSlots` 38260).
- Forced repro `caregivermonitor-force`, queue `tools/harness/queues/force-caregivermonitor-1222.json`.

## 1. EA code [verified, decompiled]

`CaregiverRoutingMonitor.StartMonitoring(Household, Lot)` has these callers:

- `SimScriptAdaptor`: on every route of a teen-or-older household Sim while a baby or toddler of the household is on the same lot.
- `InteractionQueue`: when an interaction is pushed for such a household.
- `ToddlerWander`, moving, `TraitChip` and the hot air balloon.

When there is no monitor for the lot yet, `Household.GetCaregiverRoutingMonitor(lot, true)` creates one (an object plus a positions `Dictionary`). `StartMonitoring()` then:

1. adds an `AlwaysPersisted` repeating alarm, named with a concatenated string;
2. runs `AlarmCallback` at once.

The callback's first step is `EnoughCaregiversRemain(household, lot, positions, true, out stop, ...)`. In the common case, where enough caregivers are not routing or no baby or toddler is counted, it returns true with `stop`, and `StopMonitoring` removes the alarm and the monitor again. So most routes of a parent at home build a monitor and an alarm, then tear both down.

## 2. Fix

The fix applies only when no monitor exists for the lot. It first runs EA's public static `EnoughCaregiversRemain(household, lot, new positions, true, ...)`, which is the exact call the new monitor's first callback would make. If that call says "enough, stop", nothing is created.

In every other case, and on any error, EA's `StartMonitoring` runs unchanged:

- a monitor already exists;
- the call returns not enough;
- the call returns enough without stop.

The result is the same: EA would have removed the monitor within the same call. The only extra cost is one more count, in the rare case where a monitor really starts.

This is not a save change. The persisted alarm existed only inside the call, so a save could never hold it. It applies to every household (docs/1024).

The hook goes in only when the switch is on at load. With the runtime switch off, the hook counts would-skip (38241) and runs EA's path.

## 3. Forced repro

`caregivermonitor-force` calls EA's static `StartMonitoring(active household, home lot)` with no monitor present, then reads `mCaregiverRoutingMonitors`.

| Switch | Counter | Verdict | Monitor afterwards |
|---|---|---|---|
| off | would 38241 | BROKEN | absent (EA dropped it) |
| on | skipped 38240 | FIXED | absent |

If the household really needs a monitor (not enough caregivers), EA's path runs and the verdict is NOBUG.

## 4. Siblings

- `StartMonitoring()` on an existing monitor runs `AlarmCallback` at every call. That is EA's live check and is not touched.
- `CountBabiesToddlersAndCaregivers` bot handling: docs/4105 (`botcaregiver`).
