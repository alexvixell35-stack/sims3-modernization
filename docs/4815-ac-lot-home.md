# 4815: Active-career work lots measured from the owner's home (`aclothome`)

2026-12-22. Built from decompiled code. NOT RUN in game. Switch `aclothome` (tuning `kAcLotHome`), default ON: a logic improvement and a crash guard. Counters 42550-42552 (42553-42559 spare). Code: `mods/ts3fixes/src/AcLotHome.cs`, check `AcLotHomeChecks.cs`.

## Cause

- [verified, decompiled `ActiveCareer.GetNearestLotForActiveCareer`] The lot behind `ActiveCareerLotID` and `OfficeLocation` is the commercial lot of `RequiredLotType` nearest to `Household.ActiveHousehold.LotHome`, for every owner.
- So NPC Stylists and Firefighters get the salon or station nearest the player's home. That lot also feeds the Firefighter `MaintenanceComponent` test (`ownerLot.LotId == ActiveCareerLotID`), `VisitCommunityLot`'s work name and the work map tag.
- It calls `lotHome.GetDistanceToObject` with no null check. That throws `NullReferenceException` whenever the active household has no home lot (travel, a homeless active household) and the world has a lot of that type.

## Fix

- Home used: the owner's own home (`OwnerDescription.LotHome`), else the active household's home (EA's). EA's nearest rule is kept: a strictly nearer lot replaces, so the first lot wins ties.
- When the home used is the active household's home, EA's own body runs, so the household's own Sims get EA's exact answer.
- With no home at all, the first lot of the type is returned instead of a throw.
- Results differ from EA only for owners living elsewhere than the active household, and on the no-home crash. No EA tuning value changes, no Sim is moved, no player order is touched. The hook goes in only when the switch is on at load.
- Not built: lead C1 (memo of this lookup). Its readers are UI names, one interaction `Run`, map-tag polling and a 10-minute Firefighter decay test, and each call is one pass over the world's lots. That reach is not shown to be hot.

## Proof status

Pure-check repro `aclothome-force`, queue `tools/harness/queues/force-aclothome-1222.json` (Baseline-BP-Spring). A forced repro needs an NPC with an active career in a world with two lots of its type, or an active household with no home lot. `Fixes.AcLotHomeCheck("probe")` runs the hook's nearest rule (`AlhNearest`) on the world's community lots. It measures from the active home (EA's choice) and from the first NPC home whose answer differs (the fixed choice), and logs the no-home answer:
- EA's choice differs from the owner's: would counter (42550) +1, verdict `BROKEN`.
- Fixed: fixed counter (42551) +1, verdict `FIXED`.

Built 2026-12-22 from code; not yet run in game.

## Overlap

None found in the repo. NRaas and simler90 code were not consulted.
