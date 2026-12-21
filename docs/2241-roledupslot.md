# 2241 roledupslot: one Sim per role giver (extra consignment merchants)

Status: built from code (2026-12-20), offline rule self-check, **not yet run in game**. Switches `roledupslot` and
`roledupslothh`, both default ON since 2026-12-21. Code: `mods/ts3fixes/src/RoleDupSlot.cs`, rule `RoleDupSlotCore.cs`, hook
`RoleNullPurgeHook.VerifyHook` (shared with `rolenullpurge`). Counters 12380-12385.

## Report

A player removed a role-managing mod and then saw many Sims working the consignment register, and they never left.
Their logs show nothing about roles.

## What EA does [verified, decompiled]

- A consignment register is an `IRoleGiver` with role type `GenericMerchant` (NpcRoles: filled from residents, 9-18).
  Every role giver has one `CurrentRole` slot. `RoleManagerTask.FillRoleGiverObjects` fills only givers whose slot is
  null, and `FillInWorldRole` skips Sims whose `AssignedRole` is set. So EA's intent is one Role per giver.
- **Gap 1.** `Role.RemoveSimFromRole` sets `RoleGivingObject.CurrentRole = null` and `mSim.AssignedRole = null` without
  checking that they still hold this Role.
- **Gap 2.** Nothing checks a Role that names a giver whose slot holds a different Role.
  `VerifyRoleGivingObjectRoles` looks only at destroyed `LocationMerchant` givers. `UpdateAndGetRolesThatNeedPeople`
  counts only Roles without a giver and drops a Role only when its Sim is bad or out of the world during shift hours.
- **Result.** Once a giver is named by two Roles, the extra one keeps its daily start and end alarms
  (`AlwaysPersisted`). Its `RoleLocationMerchant.SimulateRole` sends it back to the register's lot, and `TendRegister`
  runs for any Sim whose Role names the register. When EA does drop the extra Role, gap 1 empties the slot under the
  live Role. The next pass then hires another Sim, and the old live Role becomes the new extra. The count never goes
  down.
- **Where the first extra Role comes from.**
  - Save data written by a role mod that is no longer installed. The Role, the register's slot and the Sim's
    `AssignedRole` are saved as they are, and nothing checks them on load.
  - In Oasis Landing, the servobot branch of `FillInWorldRole`. It picks a bot that has no *active* Role and sets
    `AssignedRole = null` on it, so a Role that is only off shift is left behind.
  - In Oasis Landing, `DestroyAllRoleBotsBeforeSwitchingWorlds`. It clears `AssignedRole` without
    `RemoveSimFromRole`.
- **Save/load and travel do not make copies.** One object graph is saved, `Role.OnLoadFixUp` only removes Roles, and
  the role manager is torn down and loaded again with each world.

## Fix

Before EA's `VerifyRoleGivingObjectRoles` (the first step of each role pass), the Roles in `RoleManager.mRoles` are
grouped by giver:

- The slot's own Role keeps the slot. If the slot is empty, or holds a Role the manager no longer has, the slot goes
  back to a live Role that names it: first one whose Sim is on the giver's lot, else the first one. No new Sim is hired.
- Every other Role that names the giver is released with EA's `RemoveSimFromRole`, and the slot is put back afterwards
  (gap 1). If the released Sim is in the world and away from home, it walks home with EA's `Sim.MakeSimGoHome`, an
  ordinary walk with no teleport.
- These are never touched: a Sim in the active household, a selected or selectable Sim, and (without
  `roledupslothh`) a Sim of a played household. Neither is a Sim whose `AssignedRole` is now a different Role, because
  `RemoveSimFromRole` would end that Role too (counter 12383; the Oasis Landing servobot cases stay a lead). No Sim is
  deleted.
- This covers every role giver, not only consignment registers: shop registers, bars, barista bars, stages, velvet
  ropes, tattoo chairs, styling stations, pianos, kissing booths and food synthesizers. Each of them has a single
  `CurrentRole` slot.

Counters: [12380] extra Roles released, [12381] slots given back to a live Role, [12382] skipped (active, selected,
played without hh), [12383] skipped (Sim holds another Role), [12384] released Sims sent home, [12385] errors.

## Checks

- `node tools/selftest/roledupslot/run.ts`: keeper choice, what happens to each Role, and a model of the
  stale-Role removal (with the fix the count stays at 1, without it the count goes to 2).
- In game: load a save with a duplicated register role and turn `roledupslot` on. [12380] should go up once per extra
  Role, and the register should keep one merchant. A forced repro needs stale save data, so none is written yet.

## Leads

- `FillInWorldRole` servobot branch: it tests `HasActiveRole` where the other branch tests `AssignedRole`.
- `DestroyAllRoleBotsBeforeSwitchingWorlds`: it clears `AssignedRole` without `RemoveSimFromRole`.
- Rule `tools/static/role-slot-clear.astgrep.yml` finds direct clears of `CurrentRole` / `AssignedRole`.

**Default ON (2026-12-21).** `roledupslot`, `roledupslothh` now default to ON (`kRoleDupSlot`, `kRoleDupSlotHh` True in the tuning XML and in `Instantiator.cs`): each restores EA's own intended behaviour (EA's own release, guard or answer path), so it ships on for every Sim. Set the tuning to False to turn it off.

## Forced repro (2026-12-21)

Queue `tools/harness/queues/force-pr1251-1221.json`, repro `roledupslot-force`. The agent step `roledup_force` empties the
slot of a role giver under its one live Role (the state EA's `Role.RemoveSimFromRole` of a stale Role leaves), calls EA's
`RoleManager.VerifyRoleGivingObjectRoles` once per arm and puts the Role back at once. Off: the slot stays empty (would
12386, new: the grouping now also runs with the switch off and only counts). On: the slot holds the live Role again (fixed
12381). `RoleDupSlotCheck("result")` logs the line; the counter dump names 12380-12386. roledupslothh keeps its exemption
(a played-household duplicate needs stale save data). Built from code, not yet run in game.
