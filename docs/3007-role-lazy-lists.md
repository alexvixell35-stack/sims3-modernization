# 3007. Role pass: resident and townie lists built at the first role fill (`rolelazylists`, exact)

Written 2026-12-22, built from the decompiled code, not yet run in game. Switch `rolelazylists` (tuning `kRoleLazyLists`), **default ON** (exact efficiency). Counters 31648-31654. Repro `rolelazylists-force`, queue `tools/harness/queues/force-rolelazylists-1222.json`.

## 1. What EA does [verified, decompiled]

`RoleManagerTask.Simulate` runs a role pass about every 2 sim-hours (and right after `RoleManager.sForceSimulate` is set, at the end of the task's current 30-minute sleep). Each pass calls `RoleManager.VerifyRoleGivingObjectRoles`, then builds two lists of every SimDescription: `Household.AllSimsLivingInWorld()` (residents) and `Household.AllTownieSimDescriptions()` (townies). They are passed to `FillRoleGiverObjects` and `FillRoles`, which hand them only to `FillInWorldRole`. Most passes fill no role, so the two lists (every resident and every townie) are built and dropped.

## 2. Change

Four swaps, all only when the switch is on at load:

- `VerifyRoleGivingObjectRoles` (after RoleNullPurge's hook): marks the pass top (and the role task's id) and closes the previous pass's counters.
- `Household.AllSimsLivingInWorld()` / `AllTownieSimDescriptions()`: the first call of each right after that mark, on the role task, gets an empty list of ours; every other call runs EA's body unchanged.
- `RoleManagerTask.FillInWorldRole` (chained over DoorGen's hook): the first call of the pass with those two lists fills both with EA's own builders before EA's body reads them.

**Exact** [verified by reading]: before the first `FillInWorldRole` of a pass nothing yields (EA sleeps only after a fill) and nothing moves a Sim between households: the role-giver object scan and time checks are reads; `UpdateAndGetRolesThatNeedPeople` may end roles (`RemoveSimFromRole` -> `EndRole` overrides: motives, outfits, interactions cancelled, tourist sent home by an interaction), none of which changes a household synchronously. So the late lists hold the same SimDescriptions in the same order. Both lists are filled at the first fill (not just the one that fill reads), because the preferred-Sim path removes its pick from both.

With the switch off at runtime the hooks only count (lists built at the top as EA does).

## 3. Counters, check, repro

31648 would (switch off: a pass built both lists and filled no role), 31649 fixed (a pass built none), 31650 errors, 31651 passes that built them at the first fill, 31652 verify compares, 31653 verify mismatches, 31654 passes seen. A pass is counted when the next pass starts.

`Fixes.RoleLazyListsCheck("run")`: rule rows, and EA's builders called twice give the same lists. `"verify on"` turns on verify mode: EA's lists are also built at each pass top and compared element by element with the late ones (31652 / 31653). Repro `rolelazylists-force`: per arm, a forced pass, then a resident or townie role ended with EA's `RemoveSimFromRole` and a forced pass that refills it, then a forced pass that closes it. Off: BROKEN (lists built and unused); on: FIXED (a pass built none, the late build equals EA's pass-top lists, mismatches 0).

## 4. Overlap

DoorGen (`DoorGenRoleTaskHook`) and RoleNullPurge already swap `FillInWorldRole` and `VerifyRoleGivingObjectRoles`; ours chain over them (installed later, in ApplyTuned). NRaas StoryProgression may run its own role code; a caller other than the role task's pass top always gets EA's lists.
