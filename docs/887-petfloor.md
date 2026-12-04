# 887. petfloor: new and reset puppies and kittens placed at home where only stairs lead away

Status: built 2026-12-02, default off (`petfloor`, `petfloorhh`, `petfloorlog`). Counters 5260-5269 (`kCounterSlots` 5270).
Proof: Sunset Valley route-storm runs s1060a / s1061a (probe), s1062a (off) and s1062b (on); one on arm.

## 1. Question (docs/694 §5)

docs/694 found NPC puppies and kittens standing on level 1-2 of their home and failing every trip off the lot with
`FailedBecauseDestinationPortalLocked` (`Stairs.IsAllowedThrough` refuses puppies, kittens, horses and wild animals). The
stranded pets differed from run to run. How do they get there?

## 2. Cause [measured s1060a / s1061a, decompiled 1.67]

`petfloorlog` logs every level change of a puppy or kitten, each time one is put into the world off level 0 (with the
managed callers), and a census at world load.

- **They are created there.** The stranded pets are new pets made at world start by EA's story progression:
  `StoryProgressionService.DoOneDayOfActions` -> `AddPet.Execute` -> `SimDescription.SendSimHome` ->
  `Instantiate(lot.EntryPoint())` + `Sim.MoveToRoutablePointInsideNearFrontDoor`. On lots whose front door sits above
  ground level (a porch on a foundation, a hill house: Greener & Greener, Cottage Cheese, the Wolff home in s1061a; Villa
  Alto has its front door on level 1 too), the spot inside the front door is on level 1-2 and the only way down is stairs.
  AddPet picks random households, so which pets are stranded changes from run to run.
- **EA's spot check plans as an adult.** `FindRoutablePointInsideNearFrontDoor` (through `IsPointSafelyRoutable.Test`)
  and the reset placement (`AttemptToFindSafeLocation`: `IsInSafeLocation`, then FindGoodLocation +
  `IsPointInLotSafelyRoutable`) accept a spot when `IsPointInLotSafelyRoutable` can plan to the lot's corners. That plan
  uses `SimRoutingComponent.CreateRouteAsAdult`, so a spot an adult cat or dog can leave by the stairs passes for a kitten
  or puppy too. Measured: `PetFloorCheck` on the stranded pet of s1062a (Rudy Clavell, level 1 room 10): "EA safe yes, own
  route out no".
- **Resets keep them there.** EA's `Sim.DoReset` and NRaas Overwatch's reset / re-instantiation (`ResetTask`,
  `Instantiation.Perform` -> `Sim.AttemptToPutInSafeLocation`) re-create the pet at the front door and keep it upstairs by
  the same check (s1061a: 30+ such placements for 6 pets; s1062a: 39 for Rudy Clavell alone).
- **Ours too:** `petlonghome` (PetLongHome.cs, default ON in the tuning) places a pet near `lot.EntryPoint()` after the
  same adult-route verdict (s1061a: Skyler Wolff on level 2, Felix Bachelor on level 1).
- **EA design, not changed:** a family member who carries a puppy or kitten home (`PutDownPet`, the GoHereWith carry)
  puts it down where they stand, upstairs too; the family carries it down again on the next outing (s1060a, s1062b).
- Not seen: a pet aging up into the problem (none in 30 sim-hours), the world file (no puppy or kitten at load).

## 3. Fix (PetFloor.cs)

At the placement only; ordinary walks are not touched and nothing is moved later.
- A spot is **stranded** for a puppy or kitten when it is off level 0, the pet's own route (`Sim.CreateRoute`) cannot plan
  from it to EA's lot corners and edge midpoints (the destinations of `IsPointInLotSafelyRoutable`), and no door around the
  pet's room refuses the pet (`PfDoorNear`: a flood through the room's portals with stairs, elevators and ladders open; a
  door the pet may not pass, such as a player's lock, leaves the spot to EA, counted).
- `AttemptToFindSafeLocation` (resets, EA's and Overwatch's): a stranded answer is replaced by a spot near the lot's
  mailbox (FindGoodLocation with the pet, on the lot, not in a pool, own route out). No such spot: EA's answer stays.
- `MoveToRoutablePointInsideNearFrontDoor` (new pets from SendSimHome): the same replacement right after EA's placement.
- `petlonghome`: a stranded spot is refused; EA's walk home runs.
- Not touched: stairs, doors, locks, routes, carries, players' orders (none of these hooks is an order), adult pets,
  horses (docs/656 §3.4 stays open).
- Scope: `petfloor` = NPC puppies and kittens, `petfloorhh` = household and selected ones (`HouseholdExempt` /
  `IsPlayerSim`). `petfloorlog` = lines and census; with the fix off it counts what it would do (5269).
- Check: `PetFloorCheck("result")` lists every puppy and kitten with EA's verdict and its own route's.

## 4. Measurement (Sunset Valley, s960 setup: native ci-46647389636, heap 512, 30 min route storm seed 156, camsafe on)

| run | build | stranded spots at placements | acted | stranded at the end | pet locked plans (ufplan) | plans/min | fails/min | petfloor errors |
|---|---|---:|---:|---|---:|---:|---:|---:|
| s1062a | off (`petfloorlog`) | 50 (Rudy Clavell 41, Viola Langerak 11) | 0 (50 would) | Rudy Clavell (EA safe yes, own no) | 85 (Rudy 69, Viola 16) | 2407 | 18.7 | 0 |
| s1062b | **on** (`petfloor`, `petfloorlog`) | 20 (Pooka Steel, Ilia Hart) | 16 resets + 3 new pets moved, 1 petlonghome spot refused | Ilia Hart (put down upstairs by a carrier, §2) | 12 (Pooka 8, Ilia 4) | 2372 | 18.5 | 0 |

No ScriptError files in either arm; "Bin pair restored" after each. The pets AddPet makes differ per run, so the off/on
gap is per stranded pet, not a paired A/B.

## 5. Open

- Carried put-downs: closed by §6 (built, see §6 for proof status).
- Only one on arm; household pets (`petfloorhh`) not run.

## 6. Carried put-downs (Sim.PutDownPet.Run) [measured s1201 / s1203, decompiled 1.67]

Cause: a Sim carrying a puppy or kitten drops it with `Sim.PutDownPet`. The jig goes to `Destination` when the
interaction has one, otherwise at the carrier's feet. Both can be a spot the pet cannot leave on its own:
- s1201 (off): 14 `level 0 -> 1 ... doing PutDownPet, held by Sim` lines; NPC pets were left on home porches and in a
  Central Park corner ringed by outdoor stairs. From there every GoHome failed in a few ms (results 16/18; s1121 had 87,
  with the three pets sharing the first locked portal, the stairs at the start pocket).
- s1203 (diag line on every put-down): all 12 level-ups came from put-downs where EA had already set `Destination`
  (the same upstairs spot at Goth Manor, Mojo Goth); put-downs at the carrier's feet were never stranded.

Fix (`PfPutDownHook` on `Sim.PutDownPet.Run`, same `petfloor` / `petfloorhh` scopes):
- The drop spot (EA's `Destination`, else the carrier's position) is checked with the §3 stranded test, extended to level 0
  (own route out fails while EA's adult check passes: a pocket behind stairs).
- Stranded: `Destination` becomes the mailbox spot (§3), else the nearest of 8 random outdoor lot points the pet's own
  route can leave. The carrier walks there; nothing pops or teleports. No such spot: EA's spot stays (5267).
- Players' orders (priority UserDirected and up) are never changed.
- `petlonghome`: a refused stranded spot falls back to the mailbox spot when the pet is unseen (5270).
- Counters: 5271 put-downs moved, 5263 stranded put-downs seen, 5269 would-move with the fix off.
- `petfloorlog`: one line per put-down (spot, room, lot, priority, stranded and why, or "player's order").

Measurement (s1204, ci-47036744316 asi, 30 min idle per arm, the same package in both arms; off = `petfloorlog`
only, on = `petfloor` `petfloorhh` with `petlock` and the combo set):

| world | arm | put-downs on stranded spots | moved | carried level-ups | GoHome route fails |
|---|---|---:|---:|---:|---:|
| Sunset Valley | off | 0 | 0 | 0 | 1 |
| Sunset Valley | on | 4 | 4 (mailbox, J.J Hart) | 0 | 2 |
| Bridgeport | off | 7 | 0 | 4 | 68 (two pets 38 / 23) |
| Bridgeport | on | 1 | 1 | 0 | 15 (one pet 10) |

No ScriptError files; "Bin pair restored" after each arm. The NPC pets differ between arms, so this is not a paired A/B.
The Central Park loop (s1121) did not show up again in s1201-s1204.
