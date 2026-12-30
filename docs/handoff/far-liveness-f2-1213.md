# Handoff: far-Sim finding F2, liveness for homes that stay clouded (2026-12-13)

Branch `bugfix/far-liveness-f2-1213`, worktree `.claude/worktrees/far-liveness-f2-1213`, based on dev `feature/far-sim-1212d`
@39813cf39 (it already holds `bugfix/far-mustfix-1212` @1f717e51c). Source of the task: `docs/handoff/far-return-table-1212.md`
(branch `docs/far-return-table-1212`), finding F2, rows 2a, 2e, 2g, 2h.
Markers: [code] = read at the line given; [EA169] = read in the IL of `game-copy/assemblies-ea169`; [inferred].

**State: ts3fixes compiles for EA 1.69 and Steam 1.67; EA set far-liveness-f2-1213-ea169 registered; selftests liveness, eventcrowd, farrepro, faron, householdexempt pass; mutants all killed; queue dry run ok; nothing run in the game; not folded into integration.**

## Cause, confirmed [code]
`mods/ts3fixes/src/Liveness.cs` `LgT4` (line 196-197 at 1f717e51c) refuses an id in `sUhNoPh` (an unload take) and any id without a
live placeholder in `sFt4Ph`. A resident of a home that is out is either an unload take (no placeholder by design, FarTake.cs) or a
claim of the unload stub in `sDs` (no far record at all). `LgT4` is the only source of G1 (`LgFloor`), G2 (`LgVisits`) and G3
(`LgHostsBack`, `LgHost`, op `npcparty-t4`); G1 adds parked Sims only. So nobody from a home that stays out is ever picked.

## Design (switch `farsimaway`, tuning `kFarSimAway`, default off)
- Candidates: the festival crowd's own list, `EcCands(at, EventCrowdCore.SRemoved)` (new optional source filter): takes without a
  placeholder and open returnable claims (claims need `clouddesimreturn`). `EcMay` applies unchanged: household, selected and
  unknown scope refused, teen and up, no role or service, not at work or school, not away, and a home out as a vehicle proxy is
  skipped (4a67cb012), so no make pages a home in.
- Spot: the festival's `EcSpot` (hidden footpath, camera and 80 m household rule) near the venue (G1), the household's home (G2) or
  the Sim's own home (G3). For a lot that is out `EcSpot` starts from the lot centre, not `EntryPoint()`. No fallback at the
  Sim's own place: that is on the lot that is out.
- Make: `EcMake(d, true, spot)` (take: spot written, then `Ft4Wake`; claim: `Instantiate` at the spot under `sDrMaking`). One body:
  both go through EA's Instantiate, `AwayMay` refuses a description that has a Sim.
- G1: kind `CAway` between T4 records and parked Sims; then EA's `VisitCommunityLot` (`FsvPush`). G2: the same draw, plan and EA
  gates (`LgVisitDue`, split out of `LgVisits`, same behaviour), then `VisitLot`. G3: `LgHostsBack` offers at most 2 hosts per EA
  call, each only with a hidden spot found; `LgHost` makes the chosen one at that spot.
- Pace: one candidate list, so one Sim, per real second for G1 + G2 + G3 together (`LivenessCore.AwayDue`), plus the existing
  3-sim-frame budget and FS-11's go-live unit. The festival keeps its own one a second. Never two in one frame.
- Rules with mutants: `LivenessCore.AwayMay`, `AwayMake`, `AwayFree/AwayDue`, `AwayHostMore`.
- Counters 9355-9362 (`fixes-9355`, reserved with registry.ts; 9340 was taken): lists built, venue brings, visit brings, hosts
  made, no hidden spot, make failed, homes paged in by a make (must be 0), spare. Player Sims reached: existing 9215 (must be 0).
- Read-back: `clouded-desim: far switches live: ... farsimaway=1`, `live-state: ... away=1`, `settings on: kFarSimAway`;
  line per bring `liveaway: brought sim=0x.. for=venue|visit|host src=take|claim to=0x.. home=0x.. home-out=1>1 onscreen=0`;
  `LivenessOp("away")` -> `liveaway: state on= lists= venue= visit= host= nospot= failed= paged= player=`.
- On set: `tools/setup/far-on.json` (`kFarSimAway`, `farsimaway`); faron selftest PASS (14 tunings, 28 switches).
- Harness ops (test only): `LivenessOp` `away-venue`, `away-visit` (one bring now, without the floor count or the day's draw; a home
  that is out only), `npcparty-away[:h]`; `FarReproCheck` `away-arm`, `away expect broken`, `away venue|visit|host expect fixed`
  (rules `FarReproCore.AwayOff/AwayOk/AwayHostOk`).

## Party host and "home still clouded" [EA169]
`HostedSituation..ctor` gives the host a role (so it stays live), and `NpcParty+DisplayInvitation.Init` queues
`EnsureHostAtHome`, which force-places the host on its home lot. Clouding's own rule (`CloudedSpawnerSweep.cs` `SwHostHook`,
`kCloudedNpcParty`) pages that home in first. So for a host the home cannot stay out; our make itself pages nothing in (slot 9361
must be 0) and the repro checks that, not the home. Venue and visit: the home must still be out.

## Files touched
LivenessCore.cs, Liveness.cs, EventCrowd.cs (EcCands filter, EcSpot start point), Fixes.cs, Instantiator.cs, FarTake.cs (read-back),
FarReproChecks.cs, FarReproCore.cs, ts3agent PatchHandlers.cs (name list), build-fixes.ts, far-on.json, faron/run.ts, registry.md.

## Done since 8ff839469 (2026-12-13, second agent)
- Household review of the pickers with fresh eyes: no finding. Every path to a make goes through `EcMay` (list) and `AwayMay` (make),
  both on `IsPlayerDesc` (null, no household, no active household, any error = household); `LaPush` refuses `IsPlayerSim`.
  `householdexempt` lists the 6 new Liveness.cs sites (5 new lines and the second `Household.ActiveHousehold` read) and passes.
- Mutants: LivenessCore.cs 23 of 23 killed, FarReproCore.cs 22 of 22 (one new case for the older survivor "switch: member missing").
- `FarReproCheck` `away venue wait` / `away visit wait`: answers "armed:" for the arrival poll (a WRONG answer throws).
- Merged dev `feature/far-sim-1212d` @bff4049bf (EA set far-sim-1213-ea169, EA queue copies).
- Build set `far-liveness-f2-1213-ea169`: ts3fixes and ts3agent for EA 1.69, registered (own lineage `far-liveness-f2-ea169`),
  files in game-copy on the EA laptop only. Runs with ts3native.asi / ini `far-sim-1213-ea169` (no native change).
- Repro `far-away-sv` (27 steps, no save, no travel) and queue `tools/harness/queues/far-liveness-f2-1213.json` (job sv-far-away,
  about 30 min). Dry run with `TS3_LAUNCH=ea TS3_EXE=Sims3Launcher.exe`: preflight ok (1 warn: the off-arm line is joined at run
  time), reach 0 errors. `repro-wiring-selftest`, `check-live-map.ts --check` ok. `fix-repro-check.ts`: 5 FAILs, all on the base
  too (4 stale exemptions, the farsim-search-clouded regex case); farsimaway is covered.
- docs/registry.md row text, docs/51 section 851 (6 entries; 850 on the lane, renumbered at the fold), docs/index.md, PLAN.md.

## Left
1. Game run of the queue (after the game chain, and after gate-check.ts on this branch; not run by an agent today).
2. Not run here: selftest-all and gate-check.ts (a game chain was running). Run both before the fold into integration.
3. Steam 1.67 package: compiles (work copy build/f2-steam167), not registered; the Alienware side builds its own set.
4. Under TS3_LAUNCH=ea the game args are not passed, so `-disablestoryprogression` does not apply (as in the other EA far queues).
5. Walkers (row 2h): NOT built, not a must-fix (no crash, lost Sim or save damage: only fewer Sims walking through view).
   Design note: G1 with the spot 60-120 m from the camera target instead of near the venue (`EcSpot` with a camera-centred
   ring), then the venue push so the Sim walks through view; 2-3 h. Slot 9362 is kept for it.

## Risks [inferred]
- A brought Sim later goes home: an eligible one is taken far at the trip start, another walks and EA's go-home pages the home in
  (return-table F8, not this lane).
- A G2 plan is lost when no hidden spot exists at its minute. A host with no spot is not offered (fewer parties, never a cancel).
- Cost per bring: one EA Sim build (same as a festival bring), up to 6 footpath asks, one candidate list (all far records + claims).

## Next commands
```
cd .claude/worktrees/far-liveness-f2-1213
TS3_REF_DIR=<repo>/game-copy/assemblies-ea169 TS3_BUILD_DIR=<repo>/build/f2-ea169 node tools/setup/build-fixes.ts
TS3_REF_DIR=<repo>/game-copy/assemblies TS3_BUILD_DIR=<repo>/build/f2-steam167 node tools/setup/build-fixes.ts
node tools/selftest/liveness/run.ts && node tools/selftest/eventcrowd/run.ts && node tools/selftest/farrepro/run.ts && node tools/selftest/faron/run.ts
TS3_LAUNCH=ea TS3_EXE=Sims3Launcher.exe node tools/harness/queue.ts tools/harness/queues/far-liveness-f2-1213.json --dry-run
```
