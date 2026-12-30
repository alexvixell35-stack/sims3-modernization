# Handoff: bugfix/far-household-1212 (household-effect findings of the far-Sim return table)

Base: dev `merge/integration-1212d` @a51a05941 (the table, `docs/handoff/far-return-table-1212.md` on dev `docs/far-return-table-1212`, was read at
f300e40bf). No game run, no native change. Markers: **[V]** read in our source, **[V-IL]** read in the IL of both EA 1.69
(`game-copy/assemblies-ea169`) and Steam 1.67 (`game-copy/assemblies`); the two listings are byte-equal for every EA member named here.

## Done

### F5 household funds: the stub keeps the reserved car
- EA: `Sim.Dispose` calls `Vehicle.OnReservingSimDisposed` for the reserved vehicle. `CarOwnable.OnReservingSimDisposed`: a Sim that is not
  selectable and has no home loses the car (fade or destroy); else `TryParkCarInSpace(sim.LotHome, car)` and, when that fails,
  `SellBase`, which calls `ModifyFamilyFunds` on the household of `Sim.ActiveActor` [V-IL].
- Fix: `UdFade` takes the reservation off a Sim that has a home before the reset and fade (`UdCarOff`, rule `UnloadDesimCore.CarOff`);
  `PosHook` hands it to the next Sim of the description (`UdCarBack`, rule `FarSimT4Core.CarBack`), never to the Sim that still fades.
  A Sim with no home is left to EA (car destroyed, nobody paid). A far take that times out puts the car back on the Sim first
  (FarTake.cs, unchanged) and the stub then takes it off again.
- Log `clouded-desim: car-off sim= car=` / `car-back sim=`; the `desimstate` line ends with `cars-off= cars-back=`.
- Limit (same as the far take): a car whose Sim never comes back in this session stays in the world or the family inventory with
  no reservation. A save makes every claim, so the car is back on its Sim in the file.

### F9 household: a switch to the family of a Sim that still fades
- EA: `Household.PrepareToBecomeActiveHousehold` makes only members that are not in the household's actor list; a Sim that still fades
  is in it, so EA makes no new one and the fade alarm then destroys a household Sim [V-IL].
- Fix: `DsHouseholdTick` (DesimSave.cs, called each frame from `UdTick` before the far takes), rule `UnloadDesimCore.HouseholdClaim`.
  A claim whose description is in the active household (or whose Sim is selected): the fading Sim is destroyed as before a save, and
  once EA's Dispose has run the member is made at the home's entry point and reset, in live state only, one a second. No active
  household (unknown scope): nothing destroyed, nothing made. Away, dead, deleted, no home: left to EA. NPC claims are not touched.
- FarTake.cs: a take whose Sim is destroyed and not yet disposed waits one more frame (else the car went back onto the dying Sim).
- Log `desimsave: switched-to sim= fade ended` / `made at home` / `make FAILED, again in 1 s` (60 lines at most). No counter.
- Selftest `unloaddesim`: 10 rule cases, 7 mutants, 6 shape pins. Not covered by a game run (F10: no repro).

### F7 household opportunities: the search also finds a Sim the stub removed
- `FqClaim` (FarSimSearch.cs), second entry of `sFqSources`: the claims in `sDs` that are no far take, have no Sim (a Sim that still
  fades is left alone) and pass the claim-wake rule `UnloadDesimCore.ClaimWakes` (a home, not dead, no role, not away; `DrReturnable`
  holds the scope test, and `FqCand.May` asks `IsPlayerDesc` again). Needs `farsimsearch` and the unload stub; not `clouddesimreturn`.
- Place: an off-screen footpath near the home by `FarSimSearchCore.Place`; a vehicle-proxy home or a footpath on a lot that is out
  keeps EA's answer (counter 9289). Make: synchronous `Instantiate`, marked as the return's (`sDrMaking`), as `EcMake`; the
  Instantiate hook ends the claim and gives the stash and car back. Unseen test, one per call and per 10 sim minutes: unchanged.
- No new counter (9256-9265 count both sources). Selftest `farsimsearch`: 6 source pins; the rules used are the existing ones.
- Limit: the harness check `FarSimSearchCheck("find")` still asks the far source only; `"control"` now also needs no open claim.
- [inferred] the Sim made on the footpath then acts as any live NPC beside a clouded home (row 3 of the table, F8).

### F4 hitch: approach wakes of far records, one per real second
- `Ft4Frame` (FarSimT4.cs) had a budget of 2 builds per far frame for `KNear` (inside the wake radius or on screen). Now rule
  `FarSimT4Core.NearMay`: one per real second (`CbNowUs`), the first at once, a clock that went back does not block. Scope, age and
  invalid wakes stay at once; the `farrebuildunseen` wait is asked as before. `kFt4PerFrame` is gone.
- Effect to expect [inferred]: after a camera jump onto N held far Sims the last one is back after about N seconds; an on-screen
  EA placeholder stays a placeholder until its turn.
- Selftest `farsimt4`: 5 cases, 3 mutants (3 killed), 3 source pins; the `unloaddesim` pin of the wait line follows.

### Selftest repair
- `directsave` pin "items: notes go with the world" failed since F5 (`sUdCar.Clear()` stands between the two resets it matched as
  neighbours); the pin now allows statements between them.

## Left
- Nothing of F4, F5, F7, F9. Open: no game run of any of the four; F10 (repro for the household switch) is not written; the
  `"find"` harness check covers the far source only.
- `farcareer` pin "go-live post-hook after EA Instantiate" also failed since F5 (two more lines in `PosHook`): its window is 600
  characters now.
- Other `selftest-all` FAILs on this branch whose inputs the branch does not touch (not looked into): `tools/hook-sites.ts --check`,
  `cloudedsliced` (CbPageIn `SpiCancel` pin), `swap-stack-audit`, `builds.ts`, `interaction-sweep-report` self-checks.
- `node tools/selftest-all.ts` stops on this base with "UNCLASSIFIED tools/selftest/burnttilefloor/run.ts" (older than this branch,
  not changed here: the line `tools/selftest/burnttilefloor/run.ts PURE` is missing in tools/selftest-pure.txt).

## Checks
- `node tools/selftest/unloaddesim/run.ts`, `farsim*`, `householdexempt`, `desimsave`; ts3fixes build for Steam and EA with an absolute
  `TS3_REF_DIR` under `game-copy` and a separate `TS3_BUILD_DIR` each.
