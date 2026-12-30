# 974: Sweep 2 (2026-12-04): script errors, ErrorTrap reports and resets, plus ten lead-queue leads

Sources: every run under the run archive (1,249 phase runs, 286 player logs, 44 ErrorTrap reports in run folders, 11 in the
player's user folder, read only), `tools/harness/known-script-errors.ts --buckets` (docs/970, PR #897), `log-issues.ts` /
`lead-queue.ts` (docs/901, docs/955), the decompiled game code (grep / semgrep), NRaas source for ErrorTrap's messages.
Outcomes are rows of `docs/data/lead-outcomes.jsonl`. Owners checked first: docs/, `mods/ts3fixes/src` and open PRs #896-#914.

## 1. Buckets: managed exceptions, ErrorTrap reports and resets

Runs: 846 fixes-on / 345 default / 26 player (known-script-errors' split); counts are hits and runs (on / default / player).

| # | bucket (exception @ first EA frame, or report line) | hits | runs | verdict |
|---|---|---|---|---|
| 1 | ours nextplan `InvalidOperationException: List has changed` | 26 | 0 / 9 / 0 | fixed upstream #840 |
| 2 | ours lineswitch `Collection was modified` | 20 | 0 / 4 / 0 | fixed, PR #897 (proven by forced repro) |
| 3 | ours reactoverlay `out of sync` | 3 | 2 / 0 / 0 | fixed upstream #840 |
| 4 | ours sharelanes stairs `StackOverflowException` (interpreter depth) | 3 | 2 / 0 / 0 | fixed upstream #840 |
| 5 | ours sharelanes ladder `NullReferenceException` | 3 | 1 / 0 / 0 | fixed (11-23 import) |
| 6 | ours cleandefer `NullReferenceException` | 1 | 1 / 0 / 0 | fixed upstream #840 |
| 7 | EA `IndexOutOfRangeException @ Motive:UpdateMotiveWithDecay` | 11 | 0 / 1 / 0 | known, termlenguard (ON) |
| 8 | EA `InvalidOperationException @ ActiveTopicData:Get` (comparer -> depth) | 1 | 1 / 0 / 0 | balloondepth, PR #897 |
| 9 | EA `SacsTimeoutException @ InteractionInstance:Animate < Bed_BeReadToSleep:Run` | 1 | 0 / 1 / 0 | open in docs/970 §7 (PR #897 owns it) |
| 10 | `ResetException` seen by vehgetinleak | 1 | 0 / 1 / 0 | handled by that switch (report only) |
| 11 | stall in `ExceptionTrap:Notify` | 1 | 1 / 0 / 0 | cost only |
| 12 | **EA `NullReferenceException @ Boat:RouteBoatToLandOnWayToPosition`** (via GetOutOfBoat.Run) | 2 | 1 / 0 / 1 | **new, built: boatgone (§2)** |
| 13 | ErrorTrap correction `Destroyed Object Found: Door.*` (9 door types) | 97 + 78 + 43 lines | 25 phase runs, 10 player-game loads, 11 test-prefix reports | save state, not a script error (§3) |
| 14 | ErrorTrap correction `Destroyed Object Found: ClothingPileDry` | 176 | test prefix, 11 reports | save state of one test save (§3) |
| 15 | ErrorTrap correction `SimDescription Removed` | 21 phase + 7 player lines | correction reports of 4 / 22 / 0 runs (all kinds) | ErrorTrap's own cleanup of unlinked descriptions; save state |
| 16 | `owreset: Perform` / `owreset: InstantiateAtHome` (NRaas Overwatch resets, timing lines) | 662+286+4 / 623+253+4 | 30 / 11 / 1 | owned: owidlehome PR #860, owresethidden (docs/552 §13) |
| 17 | `unstuck:` decisions (kept / walked out) | 1,239 | 121 runs | the unstuck switch's own decisions, not resets |
| 18 | native `il transform guard` lines (NRE instead of AV for a method without IL header) | 70 | 2 | native guard message (owner: native audit #904) |
| 19 | harness `savecleanup: stove-wall: layout report` `KeyNotFoundException` / `ArgumentOutOfRangeException` | 14 lines | 1 run (11-28) | harness build_layout tool; lead (§5) |

No ts3fixes catch-site line (`<switch>: error ...`, `pass threw ...`) outside buckets 1-6 and 10 in any log.

## 2. boatgone / boatgonehh (default on since 2026-12-30, counters 6500-6504)

Default on after the forced test passed (2026-12-25) and a natural run showed what happens without it. Icopolis, 26 minutes at ultra
speed, with `boatroutenull` switched on and `boatgone` off: one townie sat in a water scooter that was gone. EA's way out failed 199 times
in about two minutes, and all 11 script errors of the run came from that Sim (`SittingInBoat.GetAutonomyScoreMultiplierForInteraction`).

[verified, ErrorTrap + logs] Two natural hits, both NPC drivers of an NPC-generated `BoatSpeedBoat`:
- 2026-12-04 player game (Isla Paradiso, Lora La Rosa, GoHome queued): ErrorTrap `NullReferenceException` at
  `Boat:RouteOrig+0x1f` (the body of `RouteBoatToLandOnWayToPosition` behind boatroutenull's hook) from
  `Boat+GetOutOfBoat:RunOrig` (boatlandstuck's hook).
- 2026-12-02 phase run (Bella Bachelor): boatroutenull's detector only.

The player's logs from 2026-12-04 to 12-12 hold seven such lines in seven logs (NPC drivers of EA's `BoatSpeedBoat` or
`BoatSailBoat`), so a destroyed boat can keep its Sim.

Both detector lines: `seated in BoatSpeedBoat 0000000000000000 with no RoutingComponent: destroyed True, inWorld True,
driver self`. So the boat was destroyed with its driver still seated, not just missing a component.

[verified, decompiled] Every way out of a boat goes through the boat. `GetOutOfBoat.Run` plans with `boat.CreateRoute()`
(null once the RoutingComponent is gone). `Boat.GetOut(Sim)` reads the boat's shoreline spots and calls `ReleaseSim` /
`Release` on it. A reset runs `SittingInBoat.OnReset` -> `Vehicle.GetOut(sim, bOnReset: true)` on the same dead boat, inside
`Sim`'s reset loop, which has no catch. So the Sim stays in the dead seat. EA throws each time an interaction needs the Sim on
land. boatroutenull (off) only turns the throw into a failure, and boatlandstuck (ON) then calls `GetOut` on the dead boat.

The destroyer is not in the logs. One candidate in EA's code: `GetInBoatRouteAction.PerformAction`'s `catch` destroys a
`DestroyOnRelease` boat for any exception, also after `PutInDriver` (the `FadeIn(yield: true)` that follows can throw a reset
or cancel). This is a lead, not proven.

Fix (in BoatRouteNullHook, the first EA reader; no new swap): when the seated Sim's boat `HasBeenDestroyed`, three steps run:
1. The Sim is unparented from the dead seat.
2. Its posture is set to `Standing`, which is what `Boat.GetOut` ends with (UnParent + PopPosture).
3. The Sim is reset with `SetObjectToReset`, EA's own last resort in `Boat.GetOut` when a Sim cannot get out anywhere.

The reset's `AttemptToPutInSafeLocation` then puts the Sim on land. The call returns false, EA's "no way to land". A live boat
is never touched, and a boat that only lost its RoutingComponent keeps boatroutenull's answer.

- Switches: `boatgone` covers NPCs. `boatgonehh` also covers household, selected and unknown-scope Sims.
- Off = compare mode: a `boatgone: ... would free and reset` line is written.
- Counters: 6500 freed, 6501 would, 6502 exempt, 6503 errors, 6504 seen. Check: `BoatGoneCheck run|result`.
- Self-check: `node tools/selftest/boatgone/run.ts` (7/7).
- Proof status: **built from code + log evidence (2 natural hits), not yet run in game.**
- Forced repro `boatgone-force` (queue `tools/harness/queues/force-pr919-1221.json`, Baseline-IP-Spring). The agent step
  `boatgone_force` seats a Sim in a new EA boat, makes that boat look destroyed for one call (SIMULATED: no script proxy, no
  RoutingComponent; a real `Destroy` takes effect only after the command) and runs EA's `RouteBoatToLandOnWayToPosition`.
  Four arms: NPC off, NPC on, household with boatgonehh off, household with boatgonehh on. Counters `boatgone_would`,
  `boatgone_fixed`, `boatgone_exempt`, `boatgone_errors`; `BoatGoneCheck result` logs them. Built from code, not yet run in game.

Siblings: rule `sweep2-seated-vehicle-route-unchecked` (`tools/static/sweep2-siblings.semgrep.yml`) checks for a seat vehicle
read from `<x>.Container as Boat|Vehicle|Car...` and then used for `CreateRoute()` with no alive check. Run over the
decompiled gameplay code and our mods, it finds 1 hit: the seed. Two siblings take the boat from another place, where the
rule's `...` cannot follow, and were found by hand. They are leads, with no hits in any log:
- `Terrain` turn-in-place for a seated Sim (`sittingInBoat.Container as Boat`, then `boat.CreateRoute()` in another block).
- `BoatSpeedBoat.WaterskiDrive.Run` / the boat roam (`Target.CreateRoute()` on the interaction's boat).

Both would hit the same dead-seat state only after the Sim is past GetOutOfBoat, and boatgone frees it there first.

## 3. ErrorTrap correction reports (no exception)

`Destroyed Object Found: <type>` is ErrorTrap's dereference scan (NRaas `DereferenceGameObject.Perform`): a destroyed object
still referenced. It nulls the reference and logs one line per object, mostly at load. etderefdiag (docs/552 §11) names the
holders:
- `WelcomeWagonSituation+Prepare.mFrontDoor`: 897 lines, the same three doors at every load of one player save.
- `Door+DoorPortalComponent.OwnerDoor`: 4,102 lines. A destroyed door's own component, held from elsewhere.

These are save-state references, cleaned at each load. They are not a script error or a reset. Save/load is the maintainer's
area, so no fix here. The same holds for `ClothingPileDry` (one test save, 176 lines) and `SimDescription Removed`.

## 4. Tool fixes (log-issues.ts)

- `loadRuns` read only `ts3native.log`. 277 of 1,249 phase runs (most runs since 2026-11-27) keep only `ts3native-full.log`,
  so the census and the lead queue skipped them silently. Such a run now reads the full log. Re-run: 1,199 -> 1,477 logs; the
  top leads are unchanged.
- `scanErrorTrap` made one issue per line of a script-error report: `Name: ...`, `Age: Elder`, `Trait ...`, each frame (about 20 junk
  leads from the one 12-04 report). Now a script error is one issue, `exception <Type> @ <Class>:<Method>`, keyed on the first
  EA gameplay frame. A ts3fixes `<x>Orig` frame takes EA's name from the hook frame below it, and an inner `---> ...` exception
  line no longer ends the section.
- Self-check: `node tools/harness/log-issues.ts --self-check` (new case: the 12-04 boat report gives one issue).

## 5. Lead-queue leads (the ten after the 19 in docs/955)

These are the open leads ranked next in `lead-queue.ts`. Leads in other agents' areas are left out: dead-ref growth,
engine-lock, DestinationPortalLocked / NoPath (reach), `blocked by <object>` (placement), save lines. Route-job costs come from
the `routefail job` lines of all logs.

| lead | events (on / default / player) | verdict | why |
|---|---|---|---|
| `etderef\|Fish held by FishBowl.mFishInBowl` | 492 / 108 / 1,194 | no-gain | both the bowl and its fish are destroyed (`(destroyed 0x0)` on the holder). `FishBowlBase.Dispose` nulls the field, so this is a dead bowl reachable only through ErrorTrap's scan; nothing in play reads it. Load-time correction only |
| `routejob\|GoInsideAtStart target Lot: result 16` | 599 / 0 / 260 | no-repro | new-game NPC "go inside" (`Sim.MakeWorldNpcSimsGoInHouse`, one `RouteToFrontDoor`). 279 of 281 runs of the 11-20..11-26 on-set bundle (the native NoPathMemo / RouteAsync set + npmfuzzy, npmhousehold, stucktaskflag, watchdogbusydefer) against 0 of 12 fixes-on runs without it on the same day (11-20) and 0 of 25 default runs. Since 11-29: 1 of 22 runs with the interaction. Regression of that bundle, gone in current builds; avg 6 ms |
| `routejob\|GetHomeworkForDoWith target Homework: result 16` | 132 / 18 / 29 | no-gain | 179 jobs, avg 1 ms |
| `routejob\|GetHomeworkForDoWith target Homework: result 18` | 46 / 7 / 30 | no-gain | 83 jobs, avg 13 ms |
| `routejob\|Book_PutAway target BookSkill: result 16` | 31 / 29 / 55 | no-gain | 115 jobs, 0 ms (answered without a plan) |
| `routejob\|Vomit target AllInOneBathroom: result 16` | 119 / 1 / 6 | no-gain | 126 jobs, avg 19 ms; the Sim vomits where it stands |
| `routejob\|Haunt target Sim: result 16` | 63 / 0 / 1 | no-gain | 64 jobs, avg 6 ms |
| `routejob\|Heckle target Sim: result 16` | 81 / 12 / 4 | by-design | `Sim.Heckle.Run`: one `RouteToPointRadialRange` to the performer (min/max heckle distance), false ends it. 97 jobs, avg 81 ms (worker job time), 15 over 100 ms; repeats are autonomy re-picks (autonomy owner) |
| `routejob\|Tend target BarProfessionalLounge: result 16` (+ `BarProfessionalPub`) | 169 / 0 / 25 (+ 134 / 0 / 28) | no-gain | `BarAdvanced.Tend.Run`: one `RouteToSlot(RoutingSlot_0)` behind the bar (or the waiting spot), false ends it; the bartender role pushes it again. ~5 jobs a run, avg 11-25 ms; the blocked slot is layout-specific (placement) |
| `routejob\|WatchPerformForTips target Sim: result 16` | 122 / 11 / 9 | no-gain | 144 jobs, avg 2 ms |

Also closed as script-exception leads: `reset|ts3fixes: owreset: Perform` and `reset|ts3fixes: owreset: InstantiateAtHome`
(claimed, owidlehome #860); the `errortrap|Destroyed Object Found: Door.*` keys (not-ours, save state, §3).

Leads handed on:
- The destroyer of a boat with its driver aboard (§2; candidate `GetInBoatRouteAction`'s catch).
- The two boat siblings (§2).
- `WelcomeWagonSituation+Prepare.mFrontDoor`: the welcome wagon keeps the front door it chose after its Prepare state ended.
  Its holder is the situation's interaction callbacks; save state.
- The harness layout report's `KeyNotFoundException` / `ArgumentOutOfRangeException` (one run, 11-28; the stack is cut
  by the log line limit).
