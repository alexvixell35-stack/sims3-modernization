# 987. Routing for non-adult walkers and special portals: planner asks the portal's own rule (2026-12-04)

Scope (rspec brief): pets and horses (stall, gate, jump portals), toddlers and carried children, ladders (pool, bunk,
attic), pools, boats and houseboat docks, spiral and other non-standard stairs. Elevators are PR #914's and left out.
Status: static (decompiled 1.67 + Ghidra) + existing run logs; one fix built, default off, **built from code, not yet run in
game**; offline selftest passes.

## 1. What the logs show [measured]

Census of the 286 player/soak logs in the runs folder (`routefail job:` lines by interaction, target and result; 525
groups) plus the top-level run logs. Topic rows, with the existing owner:

| Interaction / target | Result | Lines | Already covered by |
|---|---|---|---|
| GetInPool -> Pool | NoPath 83, NoDestination 73 | 156 | `poolfailmemo`, `poolnolane` (docs/645 §2, docs/101 §4.1) |
| PetStartle -> Lot / WorldLot / windows | NoDestination 112, PortalLocked 18, NoPath 17 | 147 | `petstartleskip` (docs/656 §8.1) |
| RouteToWildHorse -> Sim | NoDestination 40 (one run, 4 horses, 0-1 ms each) | 40 | none; harmless (EA's Run ignores the result), not fixed |
| PetFollowSimAround -> Sim | PortalLocked 30, NoPath 24, NoDestination 3 | 57 | EA's own `kMaxRouteFailures` 3 ends it; docs/686 row 1 |
| DoggySwimAround -> Pool | NoDestination 17 | 17 | `poolnolane` (DoggyGetInPool), autonomyfailcooldown |
| PutDownChild -> Sim | NoPath 10 | 10 | `putdownplace` (docs/558) |
| HorseInvestigate / HorseDig / MountedSlave | 1-4 each | 9 | not worth a fix |

`routefail strand:` lines by posture (the census's only age/species hint): CarryingChildPosture 5 (no destination),
SwimmingInPool 2, PetStandingPosture 3; no stuck horse, no stall, ladder or spiral line. No `PortalFailure` text is logged
anywhere (the route follower's portal refusal is not logged by our tools). So the portal finding below is **code-only**:
the saves we run have no spiral stairs with toddlers and no secret bookcase.

## 2. Planner lets a Sim through a portal that refuses it at the crossing [verified, decompiled]

The route planner asks "is this portal locked for this Sim?" through event 59 -> `LotManager.PortalLockedCallback` ->
`Lot.OnPortalPathPlan` -> `Sim.OnPortalPathPlan` (docs/92 §5). EA's handler consults the portal owner's own
`IsAllowedThrough` only for `Door`, `FirefighterPole`, `IBoxStall`, `IHorseJump` and `ElevatorDoors` (plus inline rules for
`DivingBoard` and `Ladder`). Every other portal owner is answered "initialLocked". The sibling rule
`tools/static/rspec-siblings.semgrep.yml` lists every `IsAllowedThrough` that refuses Sims and every `OnPortalStart` that
refuses a Sim by age, species or posture (36 hits in Sims3GameplaySystems / Objects / StoreObjects, 0 in our mods). Sorted:

| Owner | Refuses (own rule) | Portal | Planner asks? | Verdict |
|---|---|---|---|---|
| `StaircaseSpiral` | `IsAllowedThrough`: ToddlerOrBelow, horse, wild animal; `OnPortalStart`: Toddler (frees the lane, returns false); `Use.Test`: ToddlerOrBelow | script `Route.AddPortal`, human portal flags `HumanAgeMask` (toddler and baby bits set); pet variation cats/dogs adult+elder only | no | **bug, fixed** (§3) |
| `SlidingBookcase` (secret passage) | `OnPortalStart`: from the front side, a Sim that cannot open it (`CanOpenBookcase`: not of the lot's household and has not inspected it) gets `PlayRouteFailure` and false | script portal | no | **bug, fixed** (§3) |
| `TubeElevator` | toddler | script portal, `HumanAgeMask` | no | same bug shape, **lead** (elevator family, PR #914's area) |
| `Stairs` | puppy, kitten, horse, wild, hidden; `OnPortalStart`: Toddler, puppy, kitten | native `AddStairPortals` (helper-slot portals, AGS flags from object data) | no | lead: flags not read yet (Ghidra `0x82D2E0`); toddlers not climbing stairs is EA design and no route-fail evidence |
| `Pool`, `PoolLadder` | toddler; cats, horses, puppies (Pool); `PoolPortalComponent.OnPortalStart`: toddler, carrying a child, holding an object (route failure balloon) | native `AddPoolPortals` | no | lead: carry / held object can't be in AGS flags, but a carrying Sim only crosses a pool portal when its goal is in the pool |
| `Platform` | toddler, deer; `OnPortalStart` toddler (route failure), deer | native `AddPlatformPortals` | no | lead, as Stairs |
| `Trampoline` | everyone (room flood only) | script | no | by design: the portal is used by its own interactions |
| Door types, `FirefighterPole`, `IHorseJump`, `ElevatorDoors` | | | yes | fine |

Why the two fixed rows are real: the crossing runs `PortalAnimateThroughAction.DoPortal`; when `OnPortalStart` returns false
it adds `PortalFailure` and returns `Terminate` [verified]. So the planner's plan walks the toddler to the spiral stair (or
the visitor to the bookcase, which also shows the hidden door), the route ends there, and the interaction replans the same
path on its next try. EA's own room flood (`Sim.RecalculateAllowedRooms`, via `IsAllowedThrough`) already treats both as
closed, so autonomy and the planner disagree.

## 3. Fix: `portalask` / `portalaskhh` (`PortalAsk.cs`, `PortalAskCore.cs`; default off)

A swap of `Sim.OnPortalPathPlan` runs EA's body, then, only when the answer is still "unlocked":

- `StaircaseSpiral`: locked when its own `IsAllowedThrough(from, to, sim)` says `DoorRestriction` (in practice toddlers;
  horses and wild animals are not in the portal's flags anyway).
- `SlidingBookcase`: locked only for the front room -> back room crossing (both room ids known and different:
  `FrontRoomID`, `BackRoomID`) of a Sim `CanOpenBookcase` refuses. Back -> front is never locked: a Sim behind it can always
  leave (EA's `OnPortalStart` lets it through from the back too).

Never unlocks anything. Result: the plan takes another way (normal stairs, another door) or fails at once with
`DestinationPortalLocked` instead of walking to the portal and failing there. Same final outcome as vanilla where no other
way exists, less walking and no repeated replan; no teleport, no clipping, EA's stair rules untouched, player door locks
untouched, a player's order is not redirected (the refused crossing fails in vanilla too). Household, selected and
unknown-scope Sims (`HouseholdExempt`) only with `portalaskhh` (which alone also covers NPCs).

Native mirrors: once the hook is in (either switch state), `DoorMirror` no longer pushes `StaircaseSpiral` as rule b
(`[DoorFast]` would otherwise predict "unlocked" and count a mismatch, docs/269) and `DoorShare` treats both owners as
special (answer depends on the Sim). Both are rare objects, so their asks just go to the managed handler. The switch table
is read on the sim thread only; an ask on a worker thread uses the last value read there.

Counters (either switch state): [6660] spiral asks the stair refuses for this Sim, [6661] locked, [6662] bookcase
front -> back asks by a Sim that cannot open it, [6663] locked, [6664] refused asks left vanilla for a household-scope Sim
(`portalaskhh` off), [6665] errors. Harness: `Fixes.PortalAskCheck`. Swap row in `docs/data/swap-stack-audit.csv` (EA's
body can reach a yield through `DoorSingleGender`; stub remap as for every such swap). Selftest: `node
tools/selftest/portalask/run.ts` (14 cases: refusal rule per owner and direction, lock decision by switch and scope).

Proof status: built from code (decompiled 1.67, Roslyn build of ts3fixes passes), offline selftest passes, **not yet run in
game**. Game check to queue: a lot with a spiral stair only and a toddler upstairs (Go Here downstairs: off walks to the
stair and fails, on fails at once; toddlers do not climb normal stairs either [inferred: `Stairs.OnPortalStart` refuses them], so the check is the
counters 6660/6661 and no walk to the stair), and a secret bookcase with an NPC visitor (6662/6663).

## 4. Other leads (not built)

- `BoxStall.PutHorseIn` / `LetHorseOut` wait (`while (!Actor.HasExitReason() && horse.InteractionQueue.HasInteraction(...))
  Sleep(15)`) has no timeout, and `LetHorseOut` does not null-check `horseToLetOut.InteractionQueue` (a horse reset or
  destroyed mid-wait throws). No log evidence (no horse saves in our runs); Appaloosa Plains repro needed.
- `RouteToWildHorse` plans `RouteToDynamicObjectRadius` (30-60 m) that ends NoDestination in 0-1 ms (40 lines, one run): cost
  nil, EA ignores the result.
- Stairs / Pool / PoolLadder / Platform rows of §2: read the helper-portal AGS flags (`0x82D2E0` -> `0x636130`; the
  per-portal flags word is `+0x78`/`+0x7C`, written by `SetPortalAgeGenderFlags 0x758220` [verified, Ghidra]) before
  adding them to `portalask`; Stairs is common, so moving it out of `[DoorFast]` rule b would cost managed asks.
- `TubeElevator`: same bug as the spiral stair for toddlers; left to the elevator work (PR #914).
