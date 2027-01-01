# 2804. resortmgrnull: resort lots whose ResortManager is not made yet

2026-12-22. Status: built from decompiled code, offline checks pass, sites 2 and 3 seen to throw in game with the switch off; sites 1 and 4 **read in the code only**.
Switch `resortmgrnull` (tuning `kResortMgrNull`), **default ON**: a crash guard that gives EA's own "no manager" answer.
Counters 30140-30149 (`kCounterSlots` 30150). Code: `mods/ts3fixes/src/ResortMgrNull.cs`, check `ResortMgrNullChecks.cs`,
agent step `resortmgrnull_force` (`mods/ts3agent/src/plugin/Handlers/ForceResortMgrNullHandlers.cs`), repro
`resortmgrnull-force`, queue `tools/harness/queues/force-resortmgrnull-1222.json`.

## 1. Cause [verified, decompiled]

`Lot.ResortManager` is a saved field that EA creates lazily: `ResortManager.ThoughtBubbleCheck`, `ResortDegradationCheck`,
`HourlyCheck`, `SendNPCsToFeed` and `DailyUpdate` (static world alarms), `RealEstateManager` on buying the lot,
`EditTownModel.ChangeLotTypeHelper` and a VIP door's `CommonDoor.LoadWorldBuilderData` all do
`if (lot.ResortManager == null) lot.ResortManager = new ResortManager(lot)`. `EditTownModel.EndPlaceLotContents` (placing a
lot from the library) sets `CommercialLotSubType = kEP10_Resort` and nothing else, so a resort lot placed that way, and any
resort lot of a world before the first of those alarms, has a null manager. `Lot.IsCheckedInResort`, `ResortWorker`,
`SimRoutingComponent`, `GameObject` and `Terrain` all null-test it, so EA knew it can be null.

Four sites read it without the test:

| # | Site | Read | What the throw does |
|---|------|------|---------------------|
| 1 (code only) | `CommonDoor.IsAllowedThrough(int, int, Sim)`, `tLock.VIPRoom` case | null-tested inside the owner branch, then `resortManager.Closed` | NRE in a routing portal test |
| 2 | `InteractionDefinitionUtilities.ResortTests` (from `SpecialCaseTooltipTests`) | `resortManager.Closed` for an NPC, or anyone on a lot the household does not own | NRE in every interaction test on the lot |
| 3 | `Sim.RouteToVIPRoom.Definition.AddInteractions` | `allLot.ResortManager.GetAssignedVIPGroupId` over every resort lot | the self menu loses the VIP entries of the other resorts |
| 4 (code only) | `Sim.Kill(DeathType, GameObject, bool)` | `allLot.ResortManager.CheckOutSim` over every resort lot, after `Urnstone.KillSim` is queued | Kill throws to its caller with the death queued; later resorts keep the dead Sim checked in |

## 2. Fix

Each hook calls EA's body unchanged inside `try`; only a `NullReferenceException` while the null-manager state holds is
answered, every other exception goes on. The answers are EA's own for "no manager" (a new `ResortManager` has `mClosed =
false`, no VIP rooms, nobody checked in, so these equal what EA returns once its alarm made the manager):

1. door: `PortalRestriction.DoorRestriction` (the not-Closed answer; the VIP lock is never opened). State: VIP lock, resort lot, null manager.
2. `ResortTests`: `true` (not Closed). Nothing earlier in the method can throw for a non-null actor and lot (`IsCheckedInResort` null-tests).
3. VIP menu: the rows EA added are dropped and EA's loop is run again with manager-less lots skipped (`GetAssignedVIPGroupId` would be 0 there).
4. Kill: only when a new `KillSim` is in the queue (so the throw came after EA queued the death) and a resort lot has no manager:
   `CheckOutSim` on every resort lot with a manager (a no-op where the Sim is not checked in, so repeating the ones done is safe), then `true`.

Switch off: the throw is counted as would (30140) and rethrown, EA's behaviour. Hooks go in only when the switch is on at load
(`ApplyTuned`). All Sims: a crash guard skips nothing EA would have done.

Counters: 30140 would, 30141 fixed, 30142 errors, 30143 door, 30144 tests, 30145 vipmenu, 30146 kill (per site, either arm).

Off path (2026-12-22): the door guard had a `try` inside its `catch`. The game's Mono then drops the pending exception, and its `throw;`
raised `ExecutionEngineException` instead of EA's `NullReferenceException` (docs/8100, `fix/hookoffpath`), so the off arm below could not
pass. The test is a method of its own now. The force step also calls the hooked `AddInteractions` through a delegate: `MethodInfo.Invoke`
throws `TargetException` on a swapped method (docs/312).

## 3. Forced repro

`resortmgrnull_force` on Isla Paradiso (`Baseline-IP-Spring`): a resort lot, or if there is none any community lot, which then counts as a
resort for the calls (SIMULATED; a deed of the active household for it is out of its list during the calls, else site 2 short-circuits
before `Closed`), and an NPC human Sim that is not a resort worker, Bonehilda or a service Sim. The trigger, in one synchronous stretch,
sets the lot's manager to null, calls EA's methods of sites 2 and 3 directly and puts everything back in `finally`. Off: two throws,
would +2, verdict BROKEN. On: no throw, ResortTests true, fixed +2, verdict FIXED.

Site 1 (door) is read in the code only. In game (2026-12-25, switch off) the same calls at sites 2 and 3 threw, but the door with a VIP lock,
no owner and no manager answered `DoorRestriction` without a throw; why is not known. The guard there is harmless: it runs EA's method
first, passes its answer on unchanged, and speaks only after a `NullReferenceException` at a VIP door of a resort without a manager, with that
same `DoorRestriction`. Site 4 is read in the code only as well: forcing it would kill a Sim.

## 4. Siblings (ast-grep/grep over the decompiled gameplay code: `X.ResortManager.Y` and `resortManager = X.ResortManager` without a null test)

Fixed here: the four sites above. Leads, not fixed (each needs its own reachability proof or a whole-body change):
- `RealEstateManager.PurchaseVenue`: `lot.ResortManager.UpdateRating()` when buying a resort venue; a resort placed from the library and bought before the next alarm throws after the money is taken.
- `ResortTower` rabbit hole `Test` (`target.LotCurrent.ResortManager.IsCheckedIn`) and `GetPotentialLovers` (`resortLot.ResortManager.IsCheckedIn`).
- `SocialCallback.InviteToVIP` (`lotCurrent.ResortManager.VIPRooms` / `IsCheckedIn` / `CheckInSim`).
- `CommonDoor` Set VIP lock interaction `Run` (`lotCurrent.ResortManager.VIPRooms` first line).
- `ResortFrontDesk` interactions and its import/export (`LotCurrent.ResortManager.VIPRooms`, `Price`, `Closed`, `Inoperative`): the desk's own startup paths create the manager, so these are lower odds.

## 5. Efficiency

No clear waste in the hooked code: the hooks add one `try` per call and do nothing else until EA throws; EA's own scans in
sites 3 and 4 (every lot) run only on a self menu or a death. No efficiency switch.

The swap itself did have a cost: a swapped method reads as declared by the hook's class, so `DoorMirror.cs` (`ModDoorRule`, `Overridden`)
and `DoorShare.cs` (`DshCommonRule`) took every ordinary door for a mod's door. Door tables were refused and read again at each route
start, and the door memo's rule turned each such door down as "own door rule". Speed only, no door opened or closed wrongly.
Repair (1 Jan 2027, proven in game, run multi-09c): `RmnEaDoorRule` compares the method handle with `CommonDoor.IsAllowedThrough`'s own, so these three places
count our guard on EA's body as the game's rule. A mod that replaced the method before or after us still counts as a mod.
A kept answer cannot go wrong by it: the guard only ever says "locked", at a VIP door of a resort lot. The door memo keeps "unlocked"
answers only, and none of a door on a resort lot; `doorshare` and the door table's plain-door rule answer only for the lock type Anybody.
This alone makes the door table readable again. Kept door answers, and the door table's one-handler flag, come back only together with
pull request #1280: `portalask` (on by default) swaps `Sim.OnPortalPathPlan`, and `DoorGenHold` and the one-handler flag still know that
method by class and name, so every lot with that handler stays held.
Merge note: the self-check of `doorgenholdswap` (pull request #1055) fails on any `Patch` of `CommonDoor.IsAllowedThrough`, so it is red with
both in until it allows this one swap.
Check: `ResortMgrNullCheck doors`, a step of the on arm of `resortmgrnull-force`.

## 6. Unbounded worlds

No fixed sizes; the lot scans are EA's own `LotManager.AllLots`, only after a throw.
