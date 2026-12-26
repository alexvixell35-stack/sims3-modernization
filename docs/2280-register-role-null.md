# 2280: register tender with no role (regrolenull)

2026-12-21. Built from code (decompiled), offline self-check with mutants, **not run in game**. Default off. EA tuning
untouched. Code: `mods/ts3fixes/src/RegRoleNull.cs`, `RegRoleNullCore.cs`. Check:
`node tools/selftest/regrolenull/run.ts`. Counters 12520-12522 (reservation `fixes-12520`, block 12520-12559).

## How it was found
A whole-codebase scan for self-cancelling null tests (`x == null && x.Y`, `x != null || x.Y`) over the decompiled
gameplay code. 13 `== null &&` hits and 3 `!= null ||` hits; all but one belong to the `role == null &&
role.RoleGivingObject == null` typo that rolenullguard (docs/582 B5 §1) already covers on the barista and future-food
waiter menus and tests. The one left on a gameplay path is `ShoppingRegister.BuyWithRegister.TryGetRegister`.

## The bug
[verified, decompiled] `TryGetRegister(Sim tender)` reads the tender's `AssignedRole` and returns false when
`role == null && role.RoleGivingObject == null`, else stores the giver as the register and returns true. The `&&`
should be `||`: a tender with no role throws NullReferenceException instead of returning false. `BuyWithRegister.Run` calls it on the
customer's side after routing to the tender's lot (`TryGetRegister(Target)`) and again on the tender's side
(`TryGetRegister(Actor)`). A register tender whose role ended at shift end while a purchase was queued throws there. EA's
intent is plain from the `return false` branch: no role, no register, the purchase ends.

## Fix
With `regrolenull` on, a null tender or a tender with no role gets EA's own false before EA's body runs; `Run` then
returns false as it does for a role with no giver. Every other tender runs EA's body unchanged. `ResortFoodStand`
overrides `TryGetRegister` with its own body and is not touched. A null guard with EA's result for valid tenders, so no
household variant. Swapped only when the switch is True at load (`ApplyTuned`).

Counters: [12520] tenders with no role answered false, [12521] seen with the switch off, [12522] hook errors (EA's body
ran).

Overlap: none found in the NRaas, simler90 or zoezoe sources for this method.

## Other leads from the same scan (not built)
- `SocialInteraction.SetupTwoPersonSocial` compares `RouteIsOkToIdleFlags` (a `[Flags]` enum) with `==`. If the engine's
  `IsOkToIdleAtCurrentLocation` (0x7556B0) returns several bits at once (for example in a doorway and too close to a wall),
  the "move the social out of the doorway" branch never runs. Needs a check of the native return value before any fix.
- `OccultManager.CurrentOccultTypes` is a mask but is compared with `==` or switched on in `Backpack` (two sites), `Jetpack`
  and the vampire branch of the temperature cap in `Motive`. Only a Sim with two occult types reaches the wrong branch.
- `SkillBasedCareer.WeeklyStipendAlarmCallback` skips vacation worlds but not the future world, while
  `ActiveCareer.WeeklyStipendAlarmCallback` also checks `!IsFutureWorld() || AvailableInFutureWorld`.
- `WorkInRabbitHole` and `GoToSchoolInRabbitHole.BeforeEnteringRabbitHole` test `!IsAllowedToWork() && IsAllowedToWork()`,
  which is never true, so `WaitForWork` is dead code. Probably switched off on purpose; not a fix candidate.
- `GetOutOfPool` (pet in motive distress) falls back to `Actor.LotHome.LotId` with no null check; a stray pet has no home.

**Default ON (2026-12-21).** `regrolenull` now default to ON (`kRegRoleNull` True in the tuning XML and in `Instantiator.cs`): each restores EA's own intended behaviour (EA's own release, guard or answer path), so it ships on for every Sim. Set the tuning to False to turn it off.
