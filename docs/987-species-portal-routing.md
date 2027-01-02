# 987. Routing for non-adult walkers and special portals: planner asks the portal's own rule (2026-12-04)

Scope (rspec brief): pets and horses (stall, gate, jump portals), toddlers and carried children, ladders (pool, bunk,
attic), pools, boats and houseboat docks, spiral and other non-standard stairs. Elevators are PR #914's and left out.
Status: static (decompiled 1.67 + Ghidra) + existing run logs; two fixes built (`portalask` §3, `boxstallwait` §5), default
off and **not installed at all unless the package asks for them**, **built from code, not yet run in game**; offline
selftests pass.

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
| `Stairs` | puppy, kitten, horse, wild, hidden; `OnPortalStart`: Toddler, puppy, kitten | native `AddStairPortals` (helper-slot portals, kind 3: `0x82D2E0` -> `0x637EF0`): 0x7FF (all human ages, toddler and baby bits set), variations 0xDB0780 or 0x180780 and 0xC30780 (cats, dogs and little dogs, adult+elder only) [verified, disassembly] | puppy, kitten, horse, wild: **yes**, no flag; toddler, hidden stairs: no | no bug for animals: `Portal_LockState 0x64F2C0` locks a portal that lacks the Sim's flag; toddlers not climbing stairs is EA design and no route-fail evidence |
| `Pool`, `PoolLadder` | toddler; cats, horses, puppies (Pool); `PoolPortalComponent.OnPortalStart`: toddler, carrying a child, holding an object (route failure balloon) | native `AddPoolPortals` | no | lead: carry / held object can't be in AGS flags, but a carrying Sim only crosses a pool portal when its goal is in the pool |
| `Platform` | toddler, deer; `OnPortalStart` toddler (route failure), deer | native `AddPlatformPortals` | no | lead, as Stairs |
| `Trampoline` | everyone (room flood only) | script | no | by design: the portal is used by its own interactions |
| Door types, `FirefighterPole`, `IHorseJump`, `ElevatorDoors` | | | yes | fine |

Why the two fixed rows are real: the crossing runs `PortalAnimateThroughAction.DoPortal`; when `OnPortalStart` returns false
it adds `PortalFailure` and returns `Terminate` [verified]. So the planner's plan walks the toddler to the spiral stair (or
the visitor to the bookcase, which also shows the hidden door), the route ends there, and the interaction replans the same
path on its next try. EA's own room flood (`Sim.RecalculateAllowedRooms`, via `IsAllowedThrough`) already treats both as
closed, so autonomy and the planner disagree.

## 3. Fix: `portalask` / `portalaskhh` (`PortalAsk.cs`, `PortalAskCore.cs`; default off, not installed unless asked)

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

**Default build = upstream.** `ApplyPortalAsk` returns before any `Patch` unless the package has `kPortalAsk`,
`kPortalAskHousehold` or `kPortalAskLog` True (as `handoffwake` does). With all three off there is no swap and
`DoorMirror` / `DoorShare` run exactly as upstream (their new test goes through `PaOwnRule`, false while the hook is not in).
`portalasklog` is the census switch: it installs the hook and counts, never locks. The selftest
(`tools/selftest/portalask/run.ts`) also checks these gates in the source.

Native mirrors: once the hook is in (the package asked for it; any live switch state), `DoorMirror` no longer pushes `StaircaseSpiral` as rule b
(`[DoorFast]` would otherwise predict "unlocked" and count a mismatch, docs/269) and `DoorShare` treats both owners as
special (answer depends on the Sim). Both are rare objects, so their asks just go to the managed handler. The switch table
is read on the sim thread only; an ask on a worker thread uses the last value read there.

Counters (while the hook is in, any live switch state): [6660] spiral asks the stair refuses for this Sim, [6661] locked, [6662] bookcase
front -> back asks by a Sim that cannot open it, [6663] locked, [6664] refused asks left vanilla for a household-scope Sim
(`portalaskhh` off), [6665] errors. Harness: `Fixes.PortalAskCheck`. Swap row in `docs/data/swap-stack-audit.csv` (EA's
body can reach a yield through `DoorSingleGender`; stub remap as for every such swap). Selftest: `node
tools/selftest/portalask/run.ts` (14 cases: refusal rule per owner and direction, lock decision by switch and scope).

Proof status: built from code (decompiled 1.67, Roslyn build of ts3fixes passes), offline selftest passes, **not yet run in
game**. Game check to queue: a lot with a spiral stair only and a toddler upstairs (Go Here downstairs: off walks to the
stair and fails, on fails at once; toddlers do not climb normal stairs either [inferred: `Stairs.OnPortalStart` refuses them], so the check is the
counters 6660/6661 and no walk to the stair), and a secret bookcase with an NPC visitor (6662/6663).

## 4. Other leads (not built; BoxStall waits moved to §5)

- `RouteToWildHorse` plans `RouteToDynamicObjectRadius` (30-60 m) that ends NoDestination in 0-1 ms (40 lines, one run): cost
  nil, EA ignores the result.
- Pool / PoolLadder / Platform rows of §2 (Stairs: read on 2027-01-02, see its row): read the helper-portal AGS flags (`0x82D2E0` -> `0x636130`; the
  per-portal flags word is `+0x78`/`+0x7C`, written by `SetPortalAgeGenderFlags 0x758220` [verified, Ghidra]) before
  adding them to `portalask`; Stairs is common, so moving it out of `[DoorFast]` rule b would cost managed asks.
- `TubeElevator`: same bug as the spiral stair for toddlers; left to the elevator work (PR #914).

## 5. Box stall waits: `boxstallwait` / `boxstallwaithh` (`BoxStallWait.cs`, `BoxStallWaitCore.cs`; default off)

[verified, decompiled 1.67] `BoxStall+PutHorseIn.Run` and `BoxStall+LetHorseOut.Run` queue the horse's `BoxStall+Enter` /
`+Exit` (with `SimPuttingHorseIn` / `SimLettingHorseOut` = the Sim), call `LoopIdle`, then sleep 15 ticks at a time while
the Sim has no exit reason and the horse's queue still holds that instance. There is no timeout: a horse with a long
interaction ahead of the queued Enter / Exit (or one whose Enter / Exit never starts) keeps the Sim idling by the stall.
`LetHorseOut` also reads `horseToLetOut.InteractionQueue` with no null check, both when adding Exit and in the loop;
`Sim.Dispose` sets the queue to null, so a horse disposed during the wait (sold, moved out, reset away) throws a
NullReferenceException in the Sim's interaction. `PutHorseIn` has the check.

Fix: both `Run` bodies run unchanged inside swaps that register the Sim as a stall waiter. A one sim-minute
`NeverPersisted` alarm, alive only while someone waits and dropped with the world's alarm manager, finds the horse on the
Sim's lot whose queue holds this Sim's Enter / Exit. Once that has been queued for `kBoxStallWaitMinutes` (10) sim-minutes,
the Sim gets EA's own `ExitReason.Finished`, which ends the loop the way the horse finishing does (`Run` returns true). The
horse's Enter / Exit stays queued and runs as after a player cancel. A horse found earlier and now destroyed or with a
disposed queue ends the wait the same way (any scope: a crash guard). A NullReferenceException out of `LetHorseOut.Run`
while its horse is gone is answered as a finished wait instead of a script error; any other exception is rethrown.
Household, selected and unknown-scope Sims get the cap only with `boxstallwaithh` (counted and left waiting otherwise).
Installed only when the package has `kBoxStallWait` or `kBoxStallWaitHousehold` True.

Counters: [6666] waits where the horse's Enter / Exit was seen, [6667] ended by the cap, [6668] ended because the horse is
gone, [6669] NullReferenceExceptions caught with the horse gone, [6670] household waits past the cap left waiting,
[6671] errors. Harness: `Fixes.BoxStallWaitCheck`. Swap rows: two (`?` targets, stub remap; the bodies yield). Selftest:
`node tools/selftest/boxstallwait/run.ts` (9 cases).

Proof status: built from code, Roslyn build passes, selftest passes, **not yet run in game**. No log evidence (no horse
saves in our runs). Game check to queue: Appaloosa Plains, a household horse in a box stall busy with a long interaction,
Let Horse Out by an NPC / household Sim (off: waits; on: ends after 10 sim-minutes), and a horse sold mid-wait.
