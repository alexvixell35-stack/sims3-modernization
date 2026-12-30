# 1036. Test-only meteor on a chosen lot (design)

2026-12-19. Built 2026-12-19, nothing run in game. Needed for `kCloudedMeteorSkip` (docs/380 S6): `laned-meteor-sv`
was dropped (docs/403 §9.6 on `duet/laned-catchup-1219`) because the forced call could hit the household's lot.
[V] = read in the decompiled Steam 1.67 scripts or in our source at 1990709c5c / 40118c0351. [I] = inferred, docs/51 §869.
EA 1.69 was not compared. MS = `MeteorShower.cs`, MT = `Meteor.cs` (both `Sims3.Gameplay.Objects.Miscellaneous`).

## 1. Result

- Feasible, with one new handler in the test-only `ts3agent` package. Nothing goes into `ts3fixes`.
- **The switch changes which lot is drawn, not the impact.** (2026-12-19: sections 4 to 6 and 8 were rewritten; the 40 m bound of sections 2 and 5 first text is withdrawn, see section 9.) Our hook replaces `MeteorShower.SpawnMeteorShowerOnRandomLot`
  (`CloudedSpawnerSweep.cs:38`, `:146`) [V]. Calling `TriggerMeteorShowerEvent(position)` directly, as the docs/403 TODO
  `meteor-lot` proposes, never enters the hook: such a test is hollow for this switch.
- So the tool narrows the *candidates* of the draw (one safe loaded lot plus born decoy lots) and lets EA's entry point, our
  hook and EA's random pick run.

## 2. Natural meteor shower (EP11)

1. **Schedule** [V]: `CauseEffectService.cs:663` starts the timer only in the dystopia world state; any other state removes it.
   A global repeating alarm (15 sim min) rolls a 1 % chance (MS:640, :654).
2. **Target** [V]: 45 % a random active-household Sim's position (MS:679, not hooked by us); otherwise `LotManager.SelectRandomLot`
   with no filter (MS:669). That pick excludes only the world lot (`LotManager.cs:2738`), so it **can** return the household's
   lot: this settles the inferred half of PR #3 answer B2. Then a random outside spot on the lot.
3. **Placement** [V] (MS:610): needs EP11. A jig looks for a good location near the spot, streets, sidewalks and bridges allowed,
   refusing sea, pond and any spot with an `ICannotBeDestroyedByMeteor` object within the crater radius (MT:703). No spot: no
   meteor, silently. The final spot can be off the drawn lot [I-1036-1].
4. **Warning** [V]: a `MeteorShower` object with a growing shadow is created, game speed is set to normal, and alarms start. The
   broadcaster sends Sims to watch it or run away. Every 3-6 sim min lightning hits a random spot in the blast zone and burns a
   tile (MS:357). At 20 min Sims in the crater radius lose their queue; at 30 min the fall effect plays; at 33 min it hits.
5. **Impact** [V] (MS:410), outdoor things only:
   - 3.5 m: non-alien Sims are moved to a spot nearby.
   - 15 m: child-or-older Sims get the Singed buff and outfit (not aliens, ghosts, dying Sims, the Grim Reaper). **No deaths**: only
     the EP2 `Meteor` kills (MT:469). Repairable objects not in use break; objects that can char are charred. None is deleted.
   - One large rock, a 3x3 burnt patch, leaves and puddles cleared; 1-4 small and 1-4 medium rocks.
   - 5-10 fire attempts, but `FireManager.AddFire` (`FireManager.cs:160`) refuses a lot the active household does not own unless
     a fire emergency already runs there. **On a safe target no fire is expected**; never use fire as evidence.
   - Random spots come from a 15 m half-width square, so up to 21.3 m diagonally, before placement moves them.
6. **Cancel** [V]: no check between creation and impact re-tests the target. Destroying the object removes its alarms (MS:274).
   `TemporaryDisableMeteorShower` stops only future random ones.

## 3. Entry points compared

| Entry | Explicit target | Enters our hook | Verdict |
|---|---|---|---|
| `TriggerMeteorShowerEvent(Vector3)` | yes | **no** | hollow for the switch; fine for testing the impact only |
| `SpawnMeteorShowerOnRandomLot()` | no | yes | unsafe alone |
| `CloudedSpawnerCheck meteor` (existing op) | no | yes | same as above, and its `ok` also covers "no born lots" |
| the same call with a narrowed `SelectRandomLot` | candidate set | yes | **use this** |

Existing commands are not enough. `reflect_call` has no literal for a `Vector3` (only a path that resolves to one,
`ReflectHandlers.cs:401`) [V], and no field holds the target or a filter. Swapping `LotManager.sLots` for a short list is
rejected: every other reader would see it.

## 4. Handler (rewritten 2026-12-19 after the REA check, section 9)

```
meteor_lot { "op": "pick" }                                    read-only: target, or "hollow: <reason>"
meteor_lot { "op": "fire", "lot": "0x<16 hex>", "decoys": 8, "switch": "on|off" }   narrows the draw, fires once, destroys the meteor at once
meteor_lot { "op": "status" }                                  state, verdict, evidence
meteor_lot { "op": "abort" }                                   destroys any MeteorShower left
```

`fire`, in one call on the sim thread (no tick runs inside it):

1. `impact: true` is refused: "blast spread unbounded". There is no impact path.
2. Checks (section 5), counter 6014 read, refuse if any `MeteorShower` exists.
3. Arm the narrowed `LotManager.SelectRandomLot` (agent `SwapMethod`, only inside `fire`, restored in `finally`): EA's pick (no world lot,
   caller's predicate, uniform) restricted to {target} + born decoys. Probe: 50 draws with no predicate, any lot outside the set =
   `hollow: filter not live`. **The probe tests the agent's own call, not the hook's**, so it is not the proof.
4. Call `MeteorShower.SpawnMeteorShowerOnRandomLot()`. Every draw made during this call is recorded (count and last lot): the hook's own
   call (switch on: predicate loaded-only) or EA's body (switch off: `SelectRandomLot(null)`).
5. In `finally`, in the same call: `RemoveFromWorld` + `Destroy` of every `MeteorShower`. First lightning is `StartAlarm` + 3 to 6 sim min
   [V MeteorShower.cs:295, `kMeteorShowerMinLightningTime = 3`]; `StartAlarm` runs inside `TriggerMeteorShowerEvent`, so nothing can
   fire before our destroy. Elapsed sim time is read after; deadline 1 sim min (2 min margin), none left over.

What EA does before our destroy and we do not undo: game speed set to Normal (MS:623), the jig is created and destroyed by EA itself.
`Dispose` stops the broadcaster and alarms (MS:274).

Decoys are born (clouded) lots and pass the same household (`lot.Household`, owned or home, active lot), apartment and Sim-on-lot checks as
the target. A decoy meteor is destroyed by step 5 like any other.

## 5. Safety

Fail closed: an unreadable value counts as unsafe.

- **No impact, no lightning, no rocks, no fire, ever** (section 9): the 40 m bound of the first design is withdrawn; nothing is
  placed after the draw. A household car parked nearby cannot break or char, because nothing lands.
- **Target lot:** loaded (not born, not paged out), not the world lot, no household, not owned by or home of the active household, not
  the active lot, not an apartment or dormitory lot, no Sim of any scope on it. Household, selected and unknown-scope Sims are all
  Sims here, so any Sim refuses it.
- **Never save** in this repro: persisted alarms after a save are inferred (I-1036-3). Throwaway game, quit to the menu.
- **Never call `DisposeMeteorShowerRocks`:** it clears rocks, fires and burnt tiles in the whole world.
- A destroy that does not finish in time or leaves a `MeteorShower` is **FAIL**, not PASS.

## 6. Repro state and verdict

Repro `meteor-lot-sv` (steps 0-9 of the dropped `laned-meteor-sv`, then `meteor_lot pick`, `fire` on, the hook's log line, `fire` off).
Needed: EP11, the switch on, one safe loaded target and at least one born decoy. No pick = HOLLOW, never retried on a looser rule.
**Landing is not tested**: the switch changes which lot is drawn; the repro proves the draw.

| Check | Missing or wrong |
|---|---|
| `pick` gives a target and at least 1 decoy; probe in the set | HOLLOW |
| meteor destroyed in the same call (none left, < 1 sim min) | **FAIL** |
| the narrowed draw was reached during the spawn call (hook draw count >= 1) | HOLLOW |
| switch on: drawn lot (returned at the hook's call) is a decoy | **FAIL** (the bug) |
| switch on: counter 6014 rose by exactly 1 and the drawn lot is the target | else HOLLOW |
| the hook's own log line `meteor draw loaded-only lot=<target>` | missing: HOLLOW (repro log_match) |
| switch off, up to 20 re-fires: a decoy drawn | PASS off arm; none drawn: the test cannot fail, HOLLOW |

PASS on = counter 6014 moved, the safe lot was drawn at the hook's call, no decoy drawn, meteor confirmed destroyed early. The proof
that the narrowed draw is live at the hook's call (item 5 of the REA review) is the recorded draw during the spawn call plus the hook's own
log line naming the target; the 50-draw probe alone is not accepted. The `mHasImpacted` and space-rock requirements are dropped.

## 7. For the builder

Self-check `node tools/harness/meteor-target-core.ts --self-check` (filter, destroy deadline, impact refusal, every verdict row) and
the check that `meteor_lot` is in no release path (ts3fixes, ts3native, release/, release tools). PR #3 was read up to 7865615052
(2026-12-19 10:45 UTC): nobody had claimed or built this tool.

## 8. Build status (2026-12-19, nothing run in game)

Built: `MeteorTargetCore.cs`, `Handlers/MeteorLotHandlers.cs` (registered in `HarnessHandlers.cs`, precondition row), repro
`meteor-lot-sv`, queue `tools/harness/queues/meteor-lot-1219.json` (dry-run green, gateBranch the lane), agent package
`ts3agent.package.meteor-lot-1219b` registered in builds.json (no repin; 1219 is superseded, never overwritten). Run it after the release chains free the slot (about 21:30 PHT);
about 25 game minutes (one load twice). Open: the SelectRandomLot swap may not reach callers compiled before it; the recorded draw
count turns that into HOLLOW, not a false PASS. EA 1.69 is unchecked. Static review and pre-mortem: section 10.

## 9. REA check on the 1.67 DLLs (2026-12-19), corrections applied

1. **The 40 m bound is not proven** [V]: the placement search radius is 10,000,000 (`FindGoodLocationParams` ctor), `TriggerMeteorShowerEvent`
   never lowers it, the native cap was not read. Lightning, rocks and fire spots use the same open search (`GetRandomPositionInBlastZone`)
   with no distance re-check, so one can land on the household's lot; re-checking the meteor's position alone misses that. I-1036-1 is refuted.
2. **No-impact is the only mode**: the meteor is destroyed before minute 3, before any lightning, rock or fire. `impact:true` is refused.
3. A nearby household car can break or char; with no impact this is covered.
4. The switch acts on the random lot draw, so the test proves the draw, not the landing (section 6). Off arm: a decoy can be drawn.
5. Only `RandomMeteorShowerCallback` calls the random draw [V by REA]; the other trigger paths never draw a lot. Persisted alarms after a
   save are inferred: never save here. EA 1.69 is unchecked.

## 10. Static review and pre-mortem

Static review (against this doc): the handler has no guard task and no impact path; the destroy sits in a nested `finally` right after the
spawn call; swap, switch field and set are restored in the outer `finally`. Pre-mortem: (a) the swap does not reach the hook's already
compiled call: no recorded draw, HOLLOW. (b) `Destroy` leaves the meteor: `left` > 0, FAIL. (c) the hook's call is inlined and bypasses the
swap while EA's body is hit: hook draw count 0 on the on arm = HOLLOW. (d) `Sim.LotCurrent` unreadable: unsafe, HOLLOW pick. (e) a shadow
VFX outlives `Destroy`: cosmetic only, no alarm. (f) no EP11: `made` 0, destroy trivially true, counter still moves; the log line stays the proof.

## 11. Survivor and restore safety (review fix, 2026-12-19)

- Destroy runs first in the spawn call's finally; each meteor is isolated (position read, `RemoveFromWorld`, `Destroy` each in their own try),
  3 passes, errors counted (`destroy_errors`), count unreadable = survivor (fail closed).
- A survivor sets `survivor`/`failed`, pauses the game (autopilot speed none), refuses every later fire as FAIL: the job ends on FAIL without a
  save (repro step mustMatch, until `failOn: failed`, final `status` step `"failed":false,"survivor":false,"restore_fail":""`). `abort` does the same.
- The method swap and the switch field are restored independently, one retry each; a failed restore is FAIL (`restore_fail`). A spawn throw is
  caught and read as HOLLOW unless a survivor or restore failure makes it FAIL.
- Core: `MeteorTargetCore.FailReason`, `Verdict(..., failReason)` (FAIL first). Static review: no other path leaves a meteor (the only creator is the one spawn call).
- Pre-mortem: the pause is not a quit; Rodney or the harness must still close the game unsaved (the queue kills it on FAIL, never saves).
