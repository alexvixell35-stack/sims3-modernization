# Clouding pins: what EA reaches into, and one keep-row design (static RE, 2026-12-11)

**Status (2026-12-11):** built on `feature/clouded-pins-keep-1211`, not run: kind 1 resident vehicle (docs/370 §217), kind 2 urnstone (§217.1), kind 3 role-giver M5 sets (§217.2), kind 4 empty-port gangway + hull-to-port trigger (§217.3), kind 5 named-warp step 1 (§217.4: any object with its own name holds, not only linked names); step 2 not built.

Branch `docs/clouding-pins-re-1211` off dev `bugfix/ea-stone-repro-1211` @3ae940ca2. Static only (decompiled Steam 1.67 script
DLLs, local only; EA 1.69 DLLs not compared), no game runs, nothing built. Ledger: docs/51 §974-§965.

Question (Rodney 12-11): the pinned classes that keep lots loaded today (rabbit holes / careers / role givers, resident vehicles,
houseboats / gangways / docks, urnstones, named warps; refusal lines `pin:rabbit hole`, `pin:resident vehicle`, `pin:urnstone`,
`pin:named warp`, `pin:Gangway`, `houseboat`, 6-35 lots per world in EA runs). Replace the piecemeal fixes with one design based
on how EA reaches into each class while its lot is out.

Base docs: docs/370 §27 (exact page-in replay), §44 / §172-§174 (houseboat units), §50 (no-owner pin families), §52 (reader proxy),
§56 (per-object keep), §70 (named warp hold), §71 / §135 / §199 (urns), §201 (careers settled); docs/376 §2-3 (B10: every outside
reader by type ends in a `Queries.GetObjects` entry point); docs/924 (WeatherStone, dev `docs/weatherstone-re-1211`).

## 1. The common shape

Every class here pins for the same reason: EA reads the object **from another lot**, by a world-wide type query
(`Queries.GetObjects<T>()`) or by an owner link (`LotHome`, `CareerLoc.Owner`, gangway / hull ids), at a time no Sim is on the
pinned lot. docs/376 B10 names this family. A clouded object is not in the query result, so EA's answer changes (a list is
shorter, a random pick differs, a picker misses an entry, a fallback runs). Nothing else of the lot is read from away.

So the minimal needed set is the read object (plus what it is parented to), not the lot. The mechanism for "object live, rest of
the lot clouded" already exists: the §56 keep row (`kCloudedKeepObjects` + `[Clouded] KeepObjects=1`, `CloudedCore.KeepKind` /
`KeepPlan`, native mark op 6, `CL_KEEPS`), with the §56.2 destination rule (a Sim on the lot or bound for one of its objects pages
the rest in). §201 already chose it for rabbit holes. The keep load now runs on EA 1.69 (France keep rows in foldfd, docs/51
§799), so it is no longer an untested path, only an unproven one for the classes below.

**One design:** each pinned class becomes a keep kind with its own keep set (table §2, last column). The lot clouds except that
set; the destination rule pages the rest in. Classes whose away-reader also *moves something onto the lot* that is not a Sim
(a hull, a teleport) get one page-in trigger at that reader (§3.4, §3.5).

## 2. Per-class table

Line numbers are in the local decompiled tree (`game-copy/decompiled`, Steam 1.67). V = read in the body, I = inferred.

| Class (refusal) | EA entry points that reach in from away | What they touch | What breaks when clouded whole | Minimal needed set |
|---|---|---|---|---|
| Rabbit hole (`pin:rabbit hole`) | 78 paths of docs/370 §201.2 (`RabbitHole.OnLoad` -> `CareerLocation.OnLoadFixup` -> `Career.OnLoadFixup` at load; `FindClosestCareerLocation`, job lists, coworkers, work alarms, ProSports, carpools, map tags) [V, §201.2] | the `RabbitHole` object (48 paths), `Career.Locations` (18), `CareerLocation.Workers` (20); lot content only for the enter / exit route (54-55) and stadium lights (66) | load-drops (job moved to `Locations[0]` or nulled), coworker / boss loss, NREs at unguarded `CareerLoc.Owner` reads (50 of 55 sites) [V, §201.1, §74] | the rabbit hole + combo children + door jigs (`KeepPlan` closure over parent / child; §56 M1-M2). Built as §201 keep tier |
| Role giver (`role giver`) | `RoleManagerTask.FillRoleGiverObjects` `RoleManagerTask.cs:295-298` (`Queries.GetObjects<IRoleGiver>()`, community lots only, every >= 120 sim-min) [V]; `RoleManager.VerifyRoleGivingObjectRoles` `RoleManager.cs:134` drops a role whose giver is gone [V]; opportunity counts `OpportunityManager.cs:4511/4726/4779`, `Opportunity.cs:3227/3248` (`lot.GetObjects<IRoleGiver>()` per lot) [V] | the giver object; `Role.StartRole` needs it in the world (§56 M4) | no role Sim assigned while out (bartender, pianist, register), a running role is dropped at a re-cloud, opportunity requirement counts differ [V path, effect I] | the giver; for M5 givers (Piano + instruments, bars + extenders, ShowStage, VelvetRopes, PoolBar) the partner objects too (§56 M5, today refused = whole lot) |
| Resident vehicle (`pin:resident vehicle`) | `Sim.GetVehicle` `Sim.cs:51642` -> `GetOwnedAndUsableVehicle` `:51188`: reserved and preferred vehicle by object (`:51207`, `:51240`), then parked vehicles on the current lot and **on `LotHome`** (`GetMostExpensiveUsableParkedVehicle(LotHome)` `:51274-51279`) [V]; route / group legs `SimRoutingComponent.cs:2887, 3465` (`LotHome`) [V]; `SocialTest` car boasts and `Vehicle.IsOwnershipMeaningful` (`LotHome`) [V, §50] | the vehicle and the holder it is parented to (`ParkingSpace`, `BikeRack`, `BroomStand`) | an NPC resident leaving another lot gets `GetNpcVehicle()` (`Sim.cs:51661`, `:51677`) instead of its own car: different model, its own car never moves; boast socials answer "no car" [V path, visual effect I] | each vehicle + its holder (parent link). Nothing else of the home |
| Houseboat / port (`pin:Gangway`, `houseboat`) | `Helm.GetValidPortsForHousehold` `Helm.cs:1530` (every `kEP10_Port` lot, `IsUnoccupiedPortLot`) [V]; its callers: the NPC daily move `Houseboat.NpcMovePortCallback` `Houseboat.cs:2168/2200` [V], the helm port pick `Helm.cs:487/522` [V], **the social "ask to change port" `SocialCallback.OnAskToChangePort` `SocialCallback.cs:9740-9751`** [V, new]; `MovingDialog`, map tags (§44.1) | `Lot.GetGangway` `Lot.cs:9577` = first `Gangway` of the port lot; `IsUnoccupiedPortLot` `:9597` = gangway live and no hull bound [V] | a clouded empty port is never offered: the NPC move and the change-port social pick among fewer ports (the social can answer `AskToChangePortNoneAvailable` where vanilla moves the boat) [V path]. A docked unit: hull, lot and pairing (§172) | empty port: the `Gangway` (+ mooring posts it slots to [I]). Docked NPC unit: §174 whole-unit rule stays (hull + lot + gangway move together) |
| Urnstone (`pin:urnstone`) | 18 world-wide `Queries.GetObjects<Urnstone/IUrnstone>()` sites [V, grep]: resurrection and ghost pickers `PhilosopherStone.cs:49`, `MagicWand.cs:707`, `SpellBook.cs:328`, `CrystalBall.cs:1995`, `BabyDragon.cs:2662`, `HauntedGnome.cs:149`, `BuffHaunted.cs:193`; descriptions `SimDescription.cs:342, 6223, 6293, 6326, 6340, 6376, 6403`; purge `LifeEventManager.cs:2224`; travel `GameStates.cs:2103, 2361`; `Urnstone.cs:3085`. Lot-local: `BurialGround`, `Spirit` | the urn and its `DeadSimsDescription` (script half) | without the urn the dead Sim is missing from every picker and query above. §65.9 / §135 serve only `Find`, `GetSimDescriptionsInWorld`, purge roots, `DoesUrnstoneExistForSimDescriptionId`, `FindGhostsGrave` refusal; the pickers (Philosopher's Stone, wand, spell book, crystal ball, dragon, gnome, haunted buff) are not served [V sites, I not served: no clouded hook names them] | the urn (its script half binds as at any world load; no park, transplant or held description) |
| Named warp (`pin:named warp`) | `DiveWell.GetNamedWarpWell` `DiveWell.cs:1082-1101` and `UnderwaterCave.GetNamedDestination` `UnderwaterCave.cs:1377-1396`: `Queries.GetObjects<DiveWell>` / `<IUnderwaterCaveDestination>` matched by name, random pick [V]. `ClosestWarpWell` wells read `LotCurrent.GetObjects<DiveWell>()` only (`DiveWell.cs:1062-1066`) [V] | the named target objects (`mDiveWellName` == some `mLinkedDiveWellName`; destination `Name` == some `mLinkedDestinationName`) | target out: `null` -> no warp (`UnderwaterCave.cs:482`: tunnel blocked TNS or nothing), or the random pick runs over fewer targets [V] | the named **targets** only. Today every lot with any `DiveWell` / `UnderwaterCave` / `IUnderwaterCaveDestination` pins when any named link exists (§70): sources and closest-type wells pin for nothing |
| WeatherStone (docs/924, new pin) | `WeatherStone.Instance` singleton; EA re-creates an unbound stone elsewhere (docs/924 §4) [docs/924] | the stone | a second stone, stone pair repairs (§202) | the stone (docs/924 pins the whole lot; a keep row with the stone is the narrower follow-up) |

## 3. Per class: unpin or not

Household rule for all: a keep row only clouds objects nobody reads from away; every Sim on the lot or bound for one of its objects
pages the rest in (§56.2), household, selected and unknown-scope Sims included; household lots never cloud (rules 3-5). No answer
any EA path gets differs from vanilla, so nothing is decided per Sim and `HouseholdToo` is not involved.

### 3.1 Rabbit holes: settled, keep tier
§201 stays the design. Open item there: the keep tier (`KeepObjects=1`) needs `sv-` / `bp-careers-settle-keep`. Nothing new here.

### 3.2 Role givers: keep row, same tier
`KeepKind` already includes `IRoleGiver` (§56.2). With the giver kept, `FillRoleGiverObjects` assigns the role as vanilla; the role
Sim routes to the giver and the destination rule pages the lot in before it arrives [I: same timing question as §56.4 K2]. M5
givers need their partner set added to `KeepPlan` (piano instruments, bar extenders, stage floor, other ropes) instead of
refusing; one row each. Risk: a role Sim already on its way when the giver lot re-clouds (re-cloud keep set, §56.4 K3).

### 3.3 Resident vehicles: keep row (largest gain)
Add `Vehicle` (all subclasses) with its holder to `KeepKind` on an NPC home: the keep set is each vehicle + the `ParkingSpace` /
`BikeRack` / `BroomStand` it is parented to (`KeepPlan` closes parent / child links; a link off the lot refuses). Every reader in
§2 then sees the real car and holder: `GetMostExpensiveUsableParkedVehicle(LotHome)` returns the same car, the car leaves its space
and comes back as vanilla. The home's other objects cloud; a resident returning home is a Sim bound for the lot (page-in).
Replaces the `OwnableHold` / reader-proxy vehicle path (§50, `CbProxyVehOk`). Risks: a car unparked while its lot is a keep row
(the space is live, so EA's re-park works [I]); the §50 replay `CbOwnablesReplay` must not run twice on kept objects.

### 3.4 Houseboats / ports: keep the gangway, plus one trigger
Empty port: keep the `Gangway` (and its mooring posts [I: check which objects the docking slots live on]). Then
`IsUnoccupiedPortLot` answers as vanilla, so the NPC move, the helm pick and the change-port social see every port. New trigger:
a hull ordered to a port (`Helm.MoveToPort` with a clouded port lot, pushed by `PushSimToMoveHouseboatToPort` `Houseboat.cs:1860`
or the helm) pages the port lot in at queue time; the hull is not a Sim, so the §56 destination rule does not see it.
Docked NPC unit: keep §174 (whole unit). **Gap in today's code [V path]:** the change-port social (`SocialCallback.cs:9746`) is
player-initiated and reads the port list while the actor need not be on a houseboat, so the §44.2 / §172.2 gate ("every port
loaded while the household lives on or stands on a houseboat") does not cover it: a household Sim asking an NPC can get
`AskToChangePortNoneAvailable` where vanilla moves the boat. The gangway keep row closes it; without it, page all ports in at
the social (as `CbPageAll` does for the move dialog) [I: whether the script half is up before the query, §50 timing].

### 3.5 Urnstones: keep row replaces park and transplant
Keep the urn itself. Its world-file script record binds as at any world load, so the §71.6 park / destroy / transplant, the held
description set and the twin-urn risk (V-660-60c) are not needed for born lots, and every one of the 18 world-wide readers sees
the dead Sim. The ghost alarm (`mGhostAlarm`) runs on the kept urn; a spawned ghost is a Sim on the lot, which pages it in [I:
ghost appears before the rest of the cemetery, one pass]. Re-cloud of a cemetery keeps the same set (§56.4 K3). Risk: low; it
removes code paths rather than adding them.

### 3.6 Named warps: narrow the pin to targets, page in on use
Step 1 (exact, no keep needed): pin only lots holding a named **target** (name matched by some source link), not every lot with a
well or cave; `ClosestWarpWell` wells are lot-local and never need it. Step 2: a keep row with the targets, plus a page-in of
the target lot when a dive / explore interaction on a source starts (the Sim is teleported, not routed, so the destination rule
would see it only after landing). Divers are mostly household Sims in tombs: until step 2 runs clean, keep step 1 only.

### 3.7 WeatherStone
Pin the stone's lot as docs/924 says (one lot per world with Seasons). A keep row with only the stone is the later narrowing; it
needs the singleton binding to survive the keep load [I].

## 4. Which unpinnings free the most lots

Offline counts, 14 installed worlds, world files (`docs/data/clouded-holders-matrix-1205.md` and docs/370 §44.4 / §50 / §56.3);
"sole" = the class is the lot's only holder. EA-run refusals (6-35 lots per world) are the same families on a live game.

| Rank | Class | Lots held | Sole | Where | Freed by |
|---:|---|---:|---:|---|---|
| 1 | resident vehicle | 155 | 116 | all worlds | §3.3 keep row (new kind) |
| 2 | rabbit hole | 134 | 111 | all worlds (BP 19, SV 14, TB 15) | §201 keep tier (built) |
| 3 | role giver | 63 | 25 | OL 22, BP 15, SS 10 | §3.2 (built kind; M5 sets new) |
| 4 | urnstone | 39 | 12 | TB 8, AP 6 | §3.5 keep row (new kind) |
| 5 | houseboat ports / units | 6-22 | 6-14 | Isla Paradiso only | §3.4 gangway keep + §174 |
| 6 | named warp | not counted | - | tomb / dive worlds | §3.6 step 1 |
| - | WeatherStone | 1 per world | - | Seasons | stays pinned |

Order of work by lots per effort: rabbit-hole keep tier first (built, runs pending), then resident vehicles (one new keep kind,
the largest count), then urns (one kind, removes code), role-giver M5 sets, gangways, named-warp step 1.

## 5. Past symptoms and their causes

| Symptom (docs/370) | Cause | Marker |
|---|---|---|
| SV 1208s 35 `careers load-drop ... gone rec-lot=0x0` (§201.1) | managed marked rabbit-hole lots as keep rows; native ran with `KeepObjects=0`, cleared the keep flag and skipped the lot whole; no record existed | V (§201.1) |
| BP 41-46 NPC jobs `-> -/-`, `none-hooked` rows (§169, §201.7) | same keep-flag fault on 12 keep rows + combo children | I (§201.7) |
| `rhhh read before init` from `Urnstone.WorldBuilderDeathProcessSim` (§191, §199) | lend stand-in with no `Owner` skipped EA's per-worker `RemoveCoworker` / boss reset in `Career.LeaveJobNow` | V (§199); moot once no rabbit hole is out |
| `rhleave partial` false positives (§191) | career classes without their own `LeaveJobNow` (Culinary, Political, ...) | V (§191) |
| Resident car `kind=changed` in a round trip (§102) | the car left the lot through `GetVehicle` (owner drove it), no rebuild | V (§102) |
| IP rerun3: born docks held houseboat hulls (§30) | the hull is a product of the dock's mooring-post block, so it rides in the dock layer (§44.1) | V (§44.1) |
| Pairing `ok=9 bad=1` after a unit round trip (§206) | hull lost its port binding after the unit page-in (world-builder `PortGangwayId` rebind) | I (§206 fix built, not run) |
| Houseboat lot `pose=differs` with books at -20000 (§207) | inventory / out-of-world items read as placed objects in the pose compare | I (§207) |
| Stale sliced queue entry after a unit page-in (§204) | `HbPageUnit` paged a partner whole while its sliced entry stayed queued | V (§204) |
| Ghost / urn twin and stranded description risk (§71.3) | a born urn's script half has no native object to bind to (V-660-60c) | V; gone with the §3.5 keep row |
| (none yet) change-port social answers "none available" | §3.4 gap | V path, never seen in a run |

## 6. Open questions

1. Does the destination page-in land before a kept role giver's Sim or a returning resident reaches the lot (§56.4 K2)? Needs the
   keep-tier runs.
2. Which objects hold the gangway docking slots (gangway alone or mooring posts too)? Decides the port keep set. **Answered
   (docs/370 §217.3):** the gangway alone (`Gangway.CreateAndDockHouseboat` places the hull at the gangway's own docking slot) [V].
3. Is the change-port social reachable at all in a normal save with clouded ports (NPC household with LTR >=
   `Houseboat.kLtrForNpcAcceptRequestToChangePort`)? A forced repro would show it.
4. Named-warp counts per world (targets vs all wells / caves) need a census pass of `clouded-world-scan.ts`.
5. EA 1.69: none of the line numbers above are checked against the 1.69 script DLLs (not in game-copy).
6. NRaas (local source, read only, file-level grep): world-wide urn reads in the shared `Urnstones` helper, Porter `Pack` and
   Traveler `GameStatesEx`; Register's `RoleManagerTaskEx` and `FindEmpty` read role givers world-wide. A keep row serves them as
   it serves EA (the object is live); a proxy or a held record would not. Vehicle and port readers: no hit. Not read in detail.
