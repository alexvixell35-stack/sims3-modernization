# 997. NPC population and role churn: what the logs show, three default-off switches

2026-12-04. Sources: the `phase-*` run folders of the local run archive (198 `ts3native-full.log` with door counters, 70
`health.jsonl`, 214 runs with `leak-*.json` snapshots), decompiled Sims3GameplaySystems (`Sims3.Gameplay.Roles`,
`Sims3.Gameplay.Services.Service`, `Household`, `SimDescription`, `Sim`), `NpcRoles` XML from the base game's
GameplayData.package (read locally, not committed). Built, default off, **not yet run in game** (built from code + log
evidence). Branch `post/npcpop-1204`, counters 6800-6839, `NpcPop.cs` / `NpcPopCore.cs`, selftest `tools/selftest/npcpop`.

## 1. What the logs show [measured]

| question | evidence | verdict |
|---|---|---|
| Role Sims assigned / released in loops | no role line exists in any log; RoleManager frames in hitch rows: `Bouncer.EndRole` is the top alarm in 49 `lotpass` rows of 4 runs, 13 ms max (2:15 and 4:15 each day: two shift ends); hot-call census: `RoleManagerTask.FillRoleGiverObjects` `GetObjects<IRoleGiver>` 51 calls / 107 ms in 10 min (2 ms a pass) | no hitch; churn not measurable from existing logs: `npcpopcensus` added (§4) |
| Sims instantiated then gone | 1,520 health snapshots in 70 runs: 9,903 Sims seen, 3,749 absent-then-present returns, all NPC; the top returners come back once a sim day at the same venue (bouncers, bartenders, mixologists: role shifts) | EA's daily role cycle, not a loop; the census counts returns within 3 sim-h to find the real loops |
| Townies spawned and culled | `simdescs` in leak snapshots: 185 descriptions at load, 230-250 after 13 sim-days, households 45 -> 48-52; most of the growth in the first 2.5 days (+48 in the runs from 2026-11-16 on, +10 before) | growth, no cull cycle visible; the census counts households the role task makes (6825) |
| Overwatch resets | 524 `owreset` lines (267 `Perform`, 256 `InstantiateAtHome`), all at 05:0x-05:3x, about 10 Sims a night | already docs/655 (`owelevidle`), not repeated here |
| Lot-wide door inputs | final DoorGen counters of 198 runs, 18,912 sim-hours: lot handler 17.7 / sim-h, greeting 7.7, lock 5.3, household 2.3, hidden rooms 0.9, role 0.8, age / gender 0.3, occult 0.1 | greeting, household and role are lot-wide: each clears every replan memo of PR #920 and ts3native's DoorMemoX / DoorShare generation; part of them are no-ops (§2) |

`NpcRoles` (base GameplayData): every Townies / Residents role allows Adult, so `SimUtils.HouseholdCreationSpec
.MakeFamilyForRoles` (always Adult outside the kissing booth) makes Sims that can take the role; no role-giver type has a
`NumIn*Spec` count, so `RoleManagerTask.Simulate`'s `mSimsToAdd.Add` (Dictionary.Add, throws on a repeated key) never
meets the same type twice in vanilla data [verified, data]. `FillForeignRole`'s occult-proprietor branch keeps the
rejected, already unpacked description (it is used later as if accepted), but Proprietor fills from Townies in the data,
so that branch is dead in vanilla [verified, data]: lead only.

## 2. `doorbumpdedup` (our code, exact) [verified, decompiled]

DoorGen (docs/585) bumps after `Household.AddGreetedLotToHousehold` / `RemoveGreetedLotForHousehold`, `Household.Add`
and `RoleManagerTask.FillInWorldRole` whatever the call did. A bump is skipped when nothing a door reads changed:

- greeting: Add only adds (the lot to `mGreetedLots`, the Sim to `mSimsGreetedOnLot[lot]`), Remove only removes; the
  rest of both bodies is rich-info learning and the active lot's display level. Equal counts before and after = no-op.
  `Sim.GreetSimOnLot` has 90 call sites, most without an "already greeted" test.
- `Household.Add` of a member (`Members.Add` answers false; EA's body then does nothing).
- `FillInWorldRole` returning null: its no-role paths only shorten its own candidate lists and the preferred-Sim list;
  the one path that clears a role (Future servobot pick) always ends in `Role.CreateRole`, which bumps itself.

Counters [6800] greeting skipped, [6801] would (off), [6802] greeting kept, [6803] / [6804] FillInWorldRole skipped /
would, [6805] / [6806] Household.Add skipped / would, [6807] errors. Off = DoorGen as before (the would counters still
count). No Sim behaviour changes, so no `hh` variant. With PR #920 merged, fewer lot-wide clears of replanmemo; how many
is what 6800-6806 measure.

## 3. `sendhomenull` / `sendhomenullhh` (EA bug, crash guard) [verified, decompiled]

`SimDescription.SendSimHome`, home lot and no Sim: `Instantiate(lotHome.EntryPoint())` then
`MoveToRoutablePointInsideNearFrontDoor` on the result with no null check. `Instantiate(Vector3, ...)` returns null when
`GlobalFunctions.CreateObjectWithOverrides` refuses the object. On the role task
(`RoleManagerTask.AddMoreInWorldSims` moves a new resident household in and calls `SendSimHome` per member) the
NullReferenceException ends `RoleManagerTask.Simulate` (catches only ResetException): no role is filled again until the
next load. With the switch on, that branch runs in the hook with EA's calls in EA's order and no move when no Sim came
back; every other branch is EA's. NPC descriptions only (`IsPlayerDesc` exempt); `sendhomenullhh` lets household ones
through. No log line shows a null instantiation yet (the NRaas instantiation path reports `null 0` in all 267 `owreset`
Perform lines), so this is a code-confirmed crash shape with no measured rate: `npcpopcensus` counts null results (6827).
Counters [6810] null Sims caught, [6811] household exempt, [6812] guarded calls, [6813] errors.

## 4. `npcpopcensus` (log only)

Hooks `Role.CreateRole`, `Role.RemoveSimFromRole`, `RoleManagerTask.AddMoreInWorldSims`,
`SimDescription.Instantiate(Vector3, ResourceKey, bool, bool)` (every instantiate overload ends there, docs/325). One
`ts3fixes: npcpopcensus: day N: ...` line per sim day with the day's deltas. Counters [6820] roles made, [6821] removed,
[6822] removed within 2 sim-h of being made, [6823] removed with no Sim in the world, [6824] removed with the Sim no
longer good, [6825] households made while the role task added Sims (household list delta; its 5-minute sleeps can let
another creator in), [6826] instantiations, [6827] null, [6828] same Sim again within 3 sim-h, [6829] household,
[6830] role Sims, [6831] service Sims, [6832] errors, [6833] day lines. Bounded maps (4096 roles, 8192 Sims).

## 5. Siblings

- Instantiate-null shape: `tools/static/npcpop-siblings.semgrep.yml` (semgrep, `--no-git-ignore` on the decompiled
  tree): 30 sites. Fixed here: `SimDescription.SendSimHome`. Leads (population paths first): `StoryProgression.AddRoommate`
  :131, `AlienUtils` :840 (alien visits), `Urnstone` :655 / :2352 (night ghosts; `Urnstone.AlarmCallbackSpawnGhost` is a
  top alarm in 42 `lotpass` rows), `Household` :4270, `Passport` :813, `SocialWorkerPetAdoptionSituation` :220,
  `Pregnancy` :1385 / :2223, `PetPregnancy` :284; the rest are player-started (clones, Bonehilda, genie, time machine).
- Unconditional-bump shape (DoorGen): the occult hooks bump even when `AddOccultType` / `RemoveOccultType` answer false,
  the fire-buff hooks bump on every OnFire / Torched add and removal; both are below 0.1 / sim-h, left as leads.
- Role task death on any exception: covered by `taskloopguard` (PR #905). Its sibling `Services.Simulate` (the task that
  runs every service: maids, repair, pizza, ...) also catches only ResetException and is not in #905's list; lead for #905.
  One way it throws: `Service.CreateOrUpdateServiceNpc` calls `FindSuitableVirtualHome` on `CreateRobotSim`'s result,
  which is null when the robot uniform is invalid (EP11 servobot services).

## 6. Game check (not run)

One spool job, Bridgeport, 3 sim days, `npcpopcensus` + `doorgen` on, `doorbumpdedup` off then on (rewind): pass = day
lines present, 6832 / 6807 / 6813 zero, 6800 + 6803 + 6805 > 0 on the on arm with no new `door memo x` mismatches. A 4x
or streamed world changes nothing here: every rule is per call, the maps are keyed by object and description id.
