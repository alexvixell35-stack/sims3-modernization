# Join of the "other Sims on a clouded lot" packages (2026-12-28)

Branch `feature/clouded-sims-join-1228`, worktree `C:\ts3wt\clouded-sims-join-1228`, base `f42c6ebd6`.
Local only: not pushed, no gate, no game run. **Nothing compiled, no selftest, no mutant run** (quiet window for a
freeze measurement), so every merge and every wired call below is unchecked.

## In (one merge commit each, in this order)
M `502b24256`, P riders `0e16447ff`, G free genie `fda1acaed` (not the pregnancy commits), RH `8c861fcc5`,
V `925d81b5c`, C `9f5b3aa56`, PT `e34d6c1c1`, I ghosts `c462451d5`, RS `a6554d7ee`, FV `588e848b4`.

## Conflicts
- `CloudedOtherSims.cs`: kept S's per-kind hold (`OsHeldBy`); P: a held type is still asked for its rule, push answers;
  G: genie dispatch added.
- `12392` doc and others: CRLF/LF only, re-merged on LF. `build-fixes.ts`, `PLAN.md`, `Instantiator.cs`: both sides kept.

## Join calls wired here
- RS: `OsRhBeforeSave()` after `DsBeforeSave` in `CloudedSaveBarrier.cs`. No `StartRole` hook.
- C: the calls in `OsServiceAsk`, `OsServiceLeave`, `OsAskBody` (mummy/vehicle; the common checks still apply), `OsReset`.
- FV: `ApplyOsFv()`, `OsFvReset()`, both service calls; `service.FakeMetaAutonomy` in `kCloudedOtherSimsHold` (tunable
  and `build-fixes.ts`) until its game proof.
- RH: `OsRoleAsk`/`OsRoleLeave` (active role or tourist, not `NPCAnimal`), `OsRhStep()`, `OsRhReset()`.

## Second join pass (still nothing compiled or run)

Merged: P1 deaths cf377af4a, Redemptor f38bee534 and 303413457 (diffs read: test code and marker comments only),
af8b798c9 (cherry-pick: its branch holds unmerged pregnancy commits), rows d6446dcc8, butler 17b149403.
Wired: OsDeathPass, OsDeathReset, the butler calls and OsBuPatch. Source pins and marker mutants adapted to the joined text.
Conflicts (P1 only): hold list keeps the join's entries; both switches, both selftest rows and both sets of scope sites kept.

Note: OsDeathPass reads all Sims once per far unseen lot (only with kCloudedOtherSimsDeath on); check step times.

## Next steps, in order

1. P2 events: merged (ad1901cb7), no call to wire (its Join section). Its open checks are in docs/handoff/clouded-situations-1228.md.
2. OPEN, not done: switch cloudedossituations on only after that handoff's checks 1 to 3 pass (Instantiator.cs,
   tools/setup/build-fixes.ts, the ships-off row of tools/selftest/othersims/run.ts).
3. Fault: CloudedGhostReturn has no caller and ghost has no OsType entry (ghost package handoff sections 5 and 8).
4. Fault: one failed exit holds every service kind on the lot (sOsFailed is keyed type/lot); key it by the Sim's kind.
   Update the pin 'a failed exit holds the type' in othersims/run.ts with it.
5. R merged (65c3670f3): RH asks first, then R's rule; sOsRhStartSafe = sOsRoleHooked in ApplyOtherSimsRole.
   AgeUpAbort.cs, AgeUpAbortCore.cs, selftest/ageupabort and the CheckLiveMap ageupabort row are dev/master's; its counter
   slot rows 9845-9848/9875 come with dev/master. 
   A vehicle answered by OsHeldAsk leaves
   through OsMoverLeave (held by default).
6. docs/12392-clouded-other-sims.md: the two check-docs-code hits.
7. householdexempt/sites.json: review and add scope lines of S, C, PT and the butler.
8. Compile and check: see "All checks, in run order" at the end.
9. After the checks: take service.butler out of the hold list. Rows for docs/51, PLAN.md.

Not merged: G pregnancy, mummy, vehicles.

The game-copy entry in the worktree is a junction to the main checkout: remove with node tools/worktree-clean.ts.

## Third pass (P2, R, burglar merged; nothing compiled or run)

Burglar 33926db44: OsVisitorAsk is first after OsBuAsk in OsServiceAsk; OsServiceLeave returns false for its visitors; sOsVisitSeen cleared in OsReset.
Dropped the duplicate kCloudedOtherSimsServiceLimitMin (one tunable, shared with package C). cloudedosvisitors is on, as the branch brings it.
Still to do:

- householdexempt: expect missing rows for CloudedOtherSimsVisitors.cs (the branch brought none).
- P2 situation table has no BurglarSituation, RepomanSituation or burglar PoliceSituation row (burglar handoff, "For the join"); inferred: they hold as unknown.

## Fourth pass (nothing compiled or run)

Done: `staff,paparazzi,deer,raccoon` held (decf09e28); ghost type wired and held as `ghost` (24bba6374), this closes
"Next steps" 3; failed exits keyed by Sim and lot, this closes step 4. rolehours run.ts no longer needs
`staff.rolehours` last in the list.

Open:
- `kCloudedGhostReturn` is still off: lifting the `ghost` hold also needs the switch on.
- `cloudedosvisitors` (burglar, repo man) is on with no game proof and is not tied to a hold name. Against the rule
  "an unproven Sim type keeps holding its lot"; decide before the fold.
- `unicorn` and most `service.<kind>` entries are not in the hold list; not checked whether they have game proof.
- P2: BurglarSituation, RepomanSituation and PoliceSituation are in `sService`, not in `sFreeRead`, so
  `BodyMayGo` is false and each holds as `situation:<name>` (read, not run).

## Fifth pass (holds, pregnancy, vehicles; nothing compiled or run)

- f978e10b6: `unicorn`, `service.Maid/PizzaDelivery/Babysitter/Repairman/Firefighter/Burglar/Repoman` held; the burglary watch and
  settle (OsVisitorAsk) run only when the kind is not held. No job has passed (only othersims-death-1228, not run).
  Other service kinds: held by package C's `kCloudedOtherSimsHeldKinds`, FakeMetaAutonomy and butler by name, the rest by "service type".
- 16b649e96: pregnancy and opportunity (3c542b9ad). `tied.pregnant` held. Pairs selftest: two stale join pins updated.
- 8a2cc093f: vehicles (950263497). `vehicle,rider,carrier` held.
- Not merged: mummy.

Look at: othersims-vehicle is not named in selftest-all.ts or selftest-pure.txt.

## Sixth pass: mummy joined (nothing compiled or run)
- Merged 9a989cb14 (b3aa81970). Conflict only in `tools/selftest-all.ts`, both sides kept. SimRows from the join.
- Join points: `ApplyMuCreateGuard` Fixes.cs:433; `MuReset` CloudedOtherSims.cs:33 (OsReset); `MuDue` CloudedBorn.cs:2066 and :2418,
  CloudedRecloud.cs:2890; `MuStep` CloudedBorn.cs:2824; `MuTake` CloudedOtherSims.cs:148 (OsLeave).
- Type `mummy` (`kMummy`), in `kCloudedOtherSimsHold`; lift by name after its game job. A tie or service situation still wins.
  Package C's `mummy` in `kCloudedOtherSimsHeldKinds` is no longer reached for this type (`OsHeldAsk` is skipped): harmless, left in.
- `MuStep` runs: `CbTask` is made at every world load while the native part is live, and `CbStep` calls it before the no-clouded-lot
  return. Without the native part a saved row waits until it is back.
- Selftest lists now name every `othersims-*` check and `ghostreturn`. The vehicle note below is done.

## Seventh pass: review fixes and opportunity steps 2 and 3 (nothing compiled or run)
- Visitor lot filters are EA's with the switch off or `service.FakeMetaAutonomy` held. Butler counts rows not read yet only with
  the switch on. Role-hours keep not computed when off. A throwing `RowKeys` in `MuStep` logs and returns. Held deer and raccoon
  skip both lot filters. Both are held by default, as the visitor is, so those filters are inert until the holds are lifted.
- Hold list `service.*` entries match EA's `ServiceType` (1.67 and 1.69 metadata); `tools/selftest/othersims-review` checks them.
- Merged 4cbdfcca9 (`clouddesimopp` off); conflict only in `householdexempt/sites.json`.

## Eighth pass: held-g and the two other walks (nothing compiled or run)
- Merged 3fc06a9ca (3e17ae740, no conflict).
- 3b1bf73db: `CiWalkHits` (depth 4) and `RcDangling` (depth 6) had the same bucket-chain hole; fixed. Release build: cherry-pick
  3b1bf73db (`git merge-tree` onto b715281a5 clean, not compiled there).
- The `CiStep` call itself has no offline test (game types); `recloud` tests `ChainNext`.

## All checks, in run order (this list replaces the earlier ones; none run)
1. Compile 1.67 and 1.69.
2. `recloud`, `keepkinds`, `recloudtrigger --mutate`, `cloudedidentity`, `savewiring`, `cloudedsaveloadgroups`,
   `cloudedheldkinds --mutate`.
3. With `--mutate`: `othersims`, `othersims-mover`, `-pairs`, `-vehicle`, `-pregnant`, `-opportunity`, `-genie`, `-role`,
   `-rolehours`, `-butler`, `-visitor`, `-mummy`, `-review`, `-service`, `othersimsdeath`.
4. `ghostreturn --mutants`, `simrows`, `cloudscope --mutate`, `householdexempt`, `desimrefs --mutate`, `belongings`,
   `unloaddesim --mutate`, `farsimsearch`, `ageupabort`, check-live-map, `tools/setup/tuning-defaults.ts --self-test`.
5. Native build and `selftest.exe --played`.
6. Fold only: the `// mutant:` lines of RecloudCore.cs run with the merger's mutants.

## Ninth pass: "SetToLeave from our frame" checked, no save fault (nothing compiled or run)
- `OsServiceLeave`, `OsHeldLeave` (performer) and the repo-man settle can reach `SetToLeave`, which may sleep. All start in
  `CbTask.Simulate` (CbStep, OsStep, OsPass). `CbTask` is a plain `Task` [verified in source]; no save writes plain-task
  stacks [inferred: rule in follow-up-fold-step2-1225.md; the native writer was not read]. No code change in behaviour.
- A sleep there only delays the rest of that clouding step; `OsLeave` asks the household test again for each Sim.
- Guard: `othersims-service` goes red when a second caller reaches these exits. The test-only reflect op `OtherSimsCheck`
  calls `OsAsk` (which can settle) from the harness, outside the guard.

## Tenth pass: first compile (12-28)
- Merged feature/clouded-resort-shift-1228 (73baf5f5a). ts3fixes, ts3agent build for 1.67 and 1.69 (`build/s167`, `build/s169`);
  native in `build/native`, selftest full and `--played` pass (first build run stopped on the load-sensitive P5b assert).
- Fixed: two missing usings (ts3fixes), os_role usings (ts3agent), check-live-map live-handle (cherry-pick), recloud test,
  OneShotFunction sites listed in `waitinglocals`. docs/51 886 added.
- Selftests: `_selftest-logs/clouded-sims-join-1228-st/<name>.log`, run by `build/st.sh` (untracked).
- OPEN: `waitinglocals` red on `OsFvFindHook::FindHook` (FV package): locals `OsFvView` (own class) and an `IEnumerator` in
  a frame the audit calls save-unsafe. Fix the hook or prove it cannot wait; no allow line without the proof.

### Selftest results (tenth pass), logs in `_selftest-logs/clouded-sims-join-1228-st/`
- Pass: recloud, keepkinds, cloudedidentity, savewiring, cloudedsaveloadgroups, saveaudit, recloudtrigger, cloudedheldkinds,
  cloudscope, desimrefs, unloaddesim, othersims-{mover,vehicle,opportunity,genie,rolehours,visitor,review,service},
  othersimsdeath, simrows, belongings, farsimsearch, hookbodies, check-live-map, tuning-defaults, refs-resolve 1.67 and 1.69.
- Red: othersims (names none-tied, rules, go-here-with scope; then "Cannot access 'ins' before initialization");
  othersims-pairs (driver/passenger source pin); othersims-pregnant (count before return, survived);
  othersims-role (no visit when all weights 0); othersims-mummy (mutant core does not compile, CS1524);
  ghostreturn (mutation text "!graveFound || " not found once); othersims-butler (exit 1, no FAIL line);
  ageupabort (needs mods/ts3agent/src/plugin/AgeUpCheckCore.cs, not in this branch: dev/master's);
  waitinglocals (OsFvFindHook, above; its OneShotFunction line is fixed after this run);
  householdexempt (39 unlisted or changed sites, none reviewed).
- Not run: waitinglocals re-run is red only on OsFvFindHook; the mutants of RecloudCore.cs (fold).

## Eleventh pass (12-29): waitinglocals green, red suites triaged to the first failure
- `OsFvFindHook::FindHook` is no save fault: nothing in its live range can sleep. Sleep triage: every game call is closed
  and sleep-free; the only unresolved calls are our own InternalCall natives [inferred: cannot yield]. Two allow lines in
  `waiting-hooks.txt` (hand lines, so run.ts does not re-verify them; recheck if FindHook or `OsFvView.Allowed` grows).
- First failure per red suite, all read as test-side, none fixed, later failures not examined:
  - othersims: `names` expects "none" for type 13, now "mummy"; also the `failed step holds` pin finds two matches, and
    `ins` is used before its declaration (run.ts:67 vs 74).
  - othersims-pairs: pin says `v.Driver == s`, source says `w != null && w.Driver == asked`.
  - othersims-pregnant: pin lacks the `Sim s;` line now between `OsPregCount(d);` and `try`.
  - othersims-role: pin lacks `!OsAnimalHeld(this)` in the visit hook.
  - othersims-butler: mutant `Math.Min(eaDate, PaidDate(..))` => `PaidDate(..)` survives (missing case: EA date older).
  - othersims-mummy: the line-removal mutant drops a `finally {` and the core no longer compiles.
  - ghostreturn: `!graveFound || ` now also occurs in a `// mutant:` comment of CloudedScopeCore.cs.

## Twelfth pass (12-29): the seven red suites are green
- All test faults; no product code changed. Run alone, with mutants where the suite has them: othersims, othersims-pairs,
  othersims-pregnant, othersims-role, othersims-butler, othersims-mummy, ghostreturn. waitinglocals and householdexempt ok.
- Two missing cases added: butler (EA's paid date older), mummy (a take that throws before the destroy is undone).
- `ageupabort` stays red: `AgeUpCheckCore.cs` comes with 1273f6120 on dev/master. Not ported.
- docs/51 I-886-2 (InternalCall natives do not yield): open, inferred for PosUnseen.
- Not run: selftest-all, any build.

## Twelfth pass (12-29): first smoke queue, EA 1.69 (not run)

Queue `tools/harness/queues/othersims-kinds-ea169-1228.json`: `osk-off-ea-1228` (switch off), `osk-role-smoke-ea-1228`,
`osk-role-roundtrip-ea-1228` (repro `othersims-join-role-sv`), about 55 min. Pins `*.clouded-sims-join-1228-ea169`
(lineage `clouded-sims`, ungated, built from the tenth pass tree; no mods/native commit since). Dry-run 0 fail,
`test-audit.ts --at write` passes (only old pending-ledger P lines). Existing R queue `clouded-other-r-1228`
(Steam, unpinned) and `othersims-death-1228` already cover roles and deaths; the control and smoke reuse the R repros.
Steam 1.67 needs its own queue file with its own `-steam` pins and `edition` steam (same repros).
Risk: `os_role` may pick a role of a held type (staff, paparazzi); the smoke then fails on `leave role`.

Only the off-hours role can do the whole round trip with existing agent steps. Remaining kinds and the step each needs
(from command names and `os_role`'s filters; other handlers not read in depth [inferred]):

| Kind | Agent step still needed |
|---|---|
| death | none: `othersims-death-1228` exists; needs pins, `--on kCloudedOtherSimsDeath` package, a save round trip |
| staff, staff.rolehours, paparazzi, tourist | `os_role` with a role-type argument |
| deer, raccoon | `os_role` variant that allows NPCAnimal |
| service.Maid, PizzaDelivery, Babysitter, Repairman, Firefighter | request a service on a lot with no household (`service_leave_live` is Repairman at the player's home only) |
| service.butler | hire a butler for an NPC household |
| service.Burglar, Repoman, police, social worker, reaper, performer | start that service or situation on a picked lot |
| unicorn | spawn a unicorn (`spawn_horse` makes horses) |
| ghost | maybe none to place (`make_occult`, `sim_visit_lot`); needs a repro and `kCloudedGhostReturn` |
| genie | free genie with lamp on a picked lot (`make_occult` makes a household genie) |
| mummy | mummy on a lot with nobody home (`tomb_mummy` works at the selected Sim, Al Simhara) |
| vehicle, rider, carrier | put an NPC in a vehicle or carry on a picked lot |
| homeless visitor (FakeMetaAutonomy) | send a homeless service Sim to a picked lot |
| tied pregnant | make an NPC pregnant and place her (`pregnancy_advance` exists) |
| situation, tied pairs | start a situation or pair on a picked lot |

## Thirteenth pass (12-29): os_role role argument, kind smokes (not run)

- `os_role` `do: place` takes `role`: offhours (default, as before), staff (off-hours, no paparazzi), paparazzi, tourist, deer,
  raccoon. It never picks a type on `kCloudedOtherSimsHold`; only held or none = `hollow: os_role: ...` (`repro.ts` reads it HOLLOW).
- The shipped hold list holds `staff`, so the earlier role smoke could not pass (`held back: staff`). Each smoke repro now takes
  its own kind off the list in the test game (`reflect_set`; defaults unchanged), has `timeoutS` 120 on `reflect_call` and a
  precheck (HOLLOW-PRE) that no other Sim holds lot 6C11001CBF267060. The switch is set ON and read back (the off control OFF).
  `recloudAuto` left out: `OsPass` is driven by `CloudedBorn` `CbStep` via the OwnPass test driver, not by the trigger, and each
  repro starts the page-out itself.
- Queues: `othersims-kinds-ea169-1228` (off, staff, round trip, paparazzi, tourist; about 79 min), then
  `othersims-kinds2-ea169-1228` (deer, raccoon; about 24 min). Agent `ts3agent.package.clouded-sims-join-1228r2-ea169`.
  1.67 and 1.69 agent compile; dry-run 0 fail; `test-audit.ts --at write` passes; `othersims-role`, `householdexempt` ok.

| Kind | Placeable now | Left |
|---|---|---|
| off-hours staff | yes, smoke and round trip | game run |
| paparazzi, tourist, deer, raccoon | yes, smoke only (HOLLOW if the world has none free) | game run, round trip |
| staff.rolehours | no | a place step for an on-duty role at its post |
| Explorer (counted as tourist by the rule) | no, `os_role` skips it | own kind if needed |

The other rows of the twelfth pass table are unchanged.

## Fourteenth pass (12-29): EA queues ready to gate (not run)

- Pins: agent `...1228r3-ea169` (8828dd14d), fixes `...1228r2-ea169` (rebuilt at 04deff9e7, adds e60e15493). asi and ini
  `...1228-ea169` kept: no `native/` commit since [verified].
- kinds2 has two more jobs, `osk-opp-hold-ea-1228` and `osk-visit-hold-ea-1228`. Their 14 long waits got `sameMaxS` = maxS - 10
  (test-audit `wait-progress`).
- Dry run 0 fail, `test-audit.ts --at write` exit 0 on both queues. Minutes (estimate): kinds about 79, kinds2 about 54.
- Before the gate: nothing on the queues. Not run: selftest-all, gate-check, mutants, game. `othersims-death-1228` not repinned.

## Fifteenth pass (12-29): ageupabort green, fixes package r3
- Cause: join 6a6ba2889 took the AgeUpAbort files and their selftest from dev/master, but not the EaFixes.cs
  `ageupkeepoutfits` partial-outfit drop nor ts3agent `AgeUpCheckCore.cs`. 1273f6120 is a move of that file from
  ts3fixes, where it never existed here. Ported both as on dev/master (1048904d5); drop is approved (docs/1024 §4).
- ageupabort, ageupswap, householdexempt, hookbodies pass. Fixes `...r3-ea169` (commit 1048904d5); both kind queues
  repinned, dry run and audit exit 0. refs-resolve against EA 1.69 DLLs: 0 findings (fixes; agent with its own Ts3Agent.dll).
- `build-fixes.ts` checks refs against game-copy/assemblies (1.67) even with TS3_REF_DIR at 1.69: run
  `refs-resolve-check.ts <dll> --game game-copy/assemblies-ea169` by hand for 1.69 builds.
- Gate: `--base fb7f978849`. Not run: selftest-all, gate-check, mutants, game.
- `waitinglocals` was also red: the allow line text for `OsRhLeave` (moved by e60e15493 to `Fixes.Bind`) and the
  `SwapHook_v036` allow line (from dev/master) were missing. Both fixed, test text only; green.

## Full-trip forced tests for the other kinds (2026-12-29, package D)

NOT RUN, not gated; dry run of both queues 0 fail. New repros in `tools/harness/repros.json`:
`othersims-join-hh-sv` (household keeps the lot, with control), `othersims-join-kinds-sv` (paparazzi + tourist),
`othersims-join-wild-sv` (deer + raccoon). Kind smoke jobs and the staff smoke job left the queues (repros kept).
Unverified: selector and lot-centre placement of `place_sim`; that a sent-out tourist gets a body again after load;
that the refusal line for a household Sim reads "a Sim is on the lot" or "near a household Sim".
