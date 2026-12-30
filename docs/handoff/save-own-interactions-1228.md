# save-own-interactions-1228: our interaction objects never written into a save

Branch `bugfix/save-own-interactions-1228`, base 955fc05bdd. Stopped on context budget.

## Built
`mods/ts3fixes/src/SaveOwn.cs` + `SaveOwnCore.cs`, wrapped around EA's save write `raw` in `CloudedSaveBarrier.cs` (barrier writes, safety copy and redo go through it).
For the write only, a queued `RhHhWaitWork` / `HsHelmHandOff` is swapped for the EA interaction it stands for (left out if
none can be made); put back in a `finally`. No OnReset, other queued actions untouched. No switch (always on).
Household and selected Sims are swapped too: the file holds EA's new instance or nothing in place of our object, so it is not
their exact state (docs/1024 "Own interaction swap"; Rodney has NOT yet confirmed this case).
It is at the write, not in `SbSnapshot`, because `DvRecheck` between the two may wait for frames.
compile: ts3fixes 1.67 and EA 1.69 exit 0 (tools/setup/build-fixes.ts); selftests: see below.

## Sweep
| class | reachable from a save | handled |
|---|---|---|
| RhHhWaitWork (+Definition, RhHhCarDef) CloudedRabbitHoleHousehold.cs:575,1284 | yes, Sim queue [inferred] | SaveOwn.cs |
| HsHelmHandOff (+Definition) CloudedHbSail.cs:377 | queued: yes; hull's interaction list: no, GameObject/Posture mInteractions Persistable(false) [verified, IL] | SaveOwn.cs |
| FsbDrive FarSchoolBus.cs:771 | yes | FsbSaveFlush (existing) |
| *Hook classes | no, method donors, no `new` found | - |
| A87 comparers | no, comparer never serialized (Alloc87Comparers.cs:35, verified there) | - |
| alarms kept in saves | delegates seen are EA methods via Bind (BakeSale, FarCareerL1, Batch591, WeddingCancel, EpBatch4b, CatchUpCoop) | - |
| event listeners | EventTracker starts empty each world (docs/571:130, 576:52) | - |

Not checked: BirthRoute/CompatResolve `reHave` and EaSpread `change` delegate targets; ServiceLeave `cb`; EpBatch6 alarms;
our Task subclasses (CbTask, FlKickTask, AdTask, FarHubTask, LoopTask) being persisted [inferred not]; BsSentinel, FpRec,
RcToken (our sidecar machinery, inferred memory/sidecar only); buffs/components (none instantiated found).

## Running instance
Left alone (entry in `mRunningInteractions` or the transition interaction): the Sim's saved task stack holds `this`, which
cannot be removed without unwinding, and a task resumed with the mod needs the entry in the queue. Logged as
`save-own: out=N running-left=M`. A running RhHhWaitWork should end during the barrier's settle once the job binds [inferred].
This gap is open: docs/1016's "frames hold no object of ours" did not search for `this` of our own types.

## After a load (question 3)
`Occupation::OnStartup`/`OnLoadFixup` and `Career::OnStartup`/`OnLoadFixup` only schedule carpool and re-arm day alarms
[verified, IL call lists; the IsAtWork branch was not read]. No push of a work interaction, so plain removal would lose the
trip: hence the swap. That EA's swapped-in interaction runs after load without its `OnAddedToQueue` having run is [inferred].

## To do
1. Selftest + mutants for SaveOwnCore (mutant records are already in the sources): gone at write, back after, back after a
   throwing write, others in order, two saves in a row, running entry left, stand-in swapped and restored. NOT written.
2. Source anchors in other selftests around `return write();` not checked.
3. Papers: design doc number, PLAN.md row, fix ledger entry, live queue (household Sim with a queued wait at save, load with
   and without the mod).

## Update 2026-12-28 (second pass, stopped on context budget)
Step 1 done (54a8e33f6). From the EA 1.69 IL (`game-copy/il-ea169`, main checkout):
- [verified] `InteractionDefinition`3.CreateInstance` is Activator + `InteractionInstance.Init`: own fields, plus the static `sNextId++`.
  `Init` has no override in work, school or career classes. `Career.CreateWorkInteractionInstance` only reads getters.
  The `WorkInRabbitHole` definition with a car only stores the car (`GoToSchoolInRabbitHole` / `PlayGame` car ctors not read). Our `Then` is always null at both callers.
- [verified] `OnAddedToQueue` adds the Sim to the target's reference list and a debug stack trace (`WasInUse` when in use).
- [inferred] A loaded stand-in runs without it; only the destroyed-target notice is missing for that one entry.
- Change: the helm stand-in is now `d.Ea.CreateInstance(helm, ...)`; the listing ran every helm interaction's Test at the write.
- ts3fixes built exit 0 with EA 1.69 and Steam 1.67 references.

Step 2 (running instance): no verdict yet, no code change.
- docs/318:17 [verified there]: without a mod EA's loader quietly drops moodlets, timers, object parts and situations of
  missing types. Interactions and task locals are not in that list.
- docs/1016:35: saves with our hook frames load without the mod (Sim reset once). Frames, not objects of our types.
- Next: read `PersistReader` (ScriptCore) for how a missing class is read. No ScriptCore IL dump exists; the allowed `ildasm`
  is under an older session scratchpad (`ildasm-h1`), or fetch it again from nuget.org. Dump into scratchpad only.

Left: step 2 verdict; step 3 (alarm delegates, Task subclasses); step 4 (anchors on `return write();`, SaveOwnCore selftest
and mutants, not written); step 5 (design doc, index, PLAN.md, fix ledger, builds.json, live queue, dry run).

## Step 2 verdict (2026-12-28): known limit, no code change
Running or in-transition entry of our type stays in the save; `save-own: ... running-left=M` logs it.
[verified, EA 1.69 IL] Without the mod the unknown object reads as null, the load goes on, only the task holding it is
dropped (Sim flagged for reset), and `OnLoadFixup` removes the null queue entries.
[inferred, not run] The save loads; that Sim loses the running trip and the rest of its queue, and is not left stuck.
Live queue must cover: running wait at the save, loaded without the mod; expect a successful load and a Sim not stuck.

## Selftest (2026-12-28)
`tools/selftest/saveown` passes; directsave and savecomplete anchors on `return write();` updated, both pass.
Its mutants are NOT run: lanes may not (selftest-scope-guard); the merger runs them at the fold.

## Sweep rest: nothing to fix
| item | in a save | evidence |
|---|---|---|
| reHave (BirthRoute, CompatResolve) | alarm yes, EA method | [verified source] method group `HaveTheBaby`, the hook classes declare none; emitted IL not read |
| EaSpread `change` | yes, EA method | [verified source] Bind(lot, Lot.ChangeSeason) |
| EaSpreadNow `run` | no | [verified source] NeverPersisted |
| ServiceLeave `cb` | yes, EA method | [verified source] Bind(state, method of EA's state type) |
| EpBatch6 alarms | yes, EA methods | [verified source] b.DoGiggleFit, b.Faint |
| our Task subclasses | no | [verified IL] ScriptObjectGroup.PreSave saves stacks only of group objects with ShouldSaveStack; our tasks are added globally. `Task` has no [Persistable], so the class itself is not excluded: [inferred] native saves no global task (its use of the SaveObjectStack handle not read) |

Car constructors `GoToSchoolInRabbitHole.Definition` and `ProSports.PlayGame.Definition`: base ctor and store the car only
[verified, EA 1.69 IL]. No state change when the stand-in is made.

Left: design doc, index, PLAN.md, fix ledger, builds.json, live queue (incl. the step 2 case above), saveown mutants.
No runs left alive.

## Review fix (2026-12-28, third pass, stopped on context budget)
Review of 4e93abecc FAILED: SoOut sat before our write(), which waits frames (SgKeepWrite, BuDestroyAtWrite). Fixed: the swap wraps `raw` in CloudedSaveBarrier.cs (barrier writes, safety copy and redo go through it); SoBack leaves a moved, gone or started stand-in alone and logs `save-own: not put back=N`; the log line is now `save-own: out=N lot-out=K running-left=M`; hh-allow and docs/1024 "Own interaction swap". saveown, directsave, savecomplete, savebarrier, saveguard, clearnpc, householdexempt pass; EA 1.69 build checked. Mutants of the new SaveOwnCore markers are for the fold. [inferred] EA's native SaveGame and the lines after it inside the wrapped delegate (SaveNamesLog, PlayedSeal, HmSave, LsWrite) do not give up the frame (LostSim.cs has one such call in it, not read).

Not done: design doc (next free number after 1069), index line, fix ledger row, docs/51 lines, builds.json (new name, never register 4e93abecc), live queue, inicheck. Queue notes: `"ourMods": false` (queue.ts:577) loads without ts3native/ts3fixes and keeps ts3agent, so the without-mod job can be judged by agent commands (`sim_details` queue) and scriptErrorsMax, with no logRequire there. Queue entries show localized names, not class names. No existing command reads a class name out of a save: a small script over tools/save-objs.ts `openObjs().classes` is the missing tool. A queued wait comes from the `clouded-rhhh-bp` repro steps (own_vehicle, do_interaction Work on @vehicle).

## Fourth pass (2026-12-28): papers, packages, check script; queue NOT written
Done: docs/1070, docs/1024 wording, fix-ledger, docs/51 §884, index, PLAN. `tools/save-has-class.ts <save folder or .nhd> <Class>...`
(exit 0 none, 1 found, 2 cannot read; `--self-check` passes; `Baseline-BP` gives 0 for ours, 1 for `GoHome`).
Packages (game-copy, main checkout): `ts3fixes.package.save-own-1228-ea169` (commit 9f2508a44, lineage save-own-ea169) and control
`ts3fixes.package.save-own-base-1228-ea169` (955fc05bd, lineage save-own-base-ea169). refs-resolve-check was skipped at the build.
Natives for the queue: `ts3native.asi.follow-up-fold-1224-ea169` (its commit 55455d714c has `native/` identical to this branch)
with `ts3native.ini.follow-up-fold-1224-ea169-eacrash` (90e21027c4ce; register it if not in this branch's builds.json).

### Queue still to write (repros.json + tools/harness/queues/save-own-1228-ea.json), then dry run and shift61/inicheck.cjs
Prefix for the save jobs: steps 0-19 of repro `clouded-rhhh-bp` (new Bridgeport game, hold, picker_play).
- (a) save: `set_speed pause`, `own_vehicle {kind:car,sim:active}`, `do_interaction {sim:active,target:@vehicle,interaction:Work}`,
  `sim_details`, `save_game {name:SvOwnQ-1228}`, `save_result` until ok. logRequire (hollow guard)
  `save-own: out=[1-9]\d* lot-out=0 running-left=0`. [inferred, unverified] the demand binds the lot while paused and a save
  works paused; `lot-out=1` means the trip was left out, so the load job proves nothing about going on the trip.
- (b) load SvOwnQ-1228 with the mod: `sim_details`, run, `sim_details`; the agent reads that the Sim goes on its trip.
- (c) same save, `"ourMods": false` (only `run.repro` and agentPackage; no asi/ini/fixes, no logRequire), scriptErrorsMax 0, `sim_details`.
- (d) save SvOwnR-1228: as (a) at normal speed, save at once. logRequire `running-left=[1-9]`; a FAIL means not reproduced (the
  wait may end in the barrier's settle). (e) load it with ourMods false.
- control: (a) with the base package, name SvOwnC-1228.
After the run, on each save folder: `node tools/save-has-class.ts <folder> RhHhWaitWork RhHhCarDef HsHelmHandOff`
(expected: SvOwnQ 0, SvOwnC 1, SvOwnR 1). No queue key runs a script after a job: this is a manual step.
Missing: no agent command reads "Sim not stuck"; judge it from `sim_details` twice with sim time between. `HsHelmHandOff` has no job (needs a houseboat).

## Fifth pass (2026-12-28): queue written, not run
`tools/harness/queues/save-own-1228-ea.json` + repros `save-own-make-q|r|c`, `save-own-load`; registered the `-eacrash` ini. Dry run exit 2 (reach 0 errors, preflight ok, P advisories seen in the tail; cause of exit 2 not confirmed). Open: car menu label "Work" [inferred]; paused save may give `lot-out=1` (job a then FAILs); d may not reproduce; whether the active Sim has a job; reach WARN on step 5 (copied from clouded-rhhh-bp); gate not run.

## Sixth pass (2026-12-28): household decision, queue at normal speed
Rodney 2026-12-28: applies to household, selected and unknown-scope Sims, this site only (SaveOwn.cs comment, docs/1070,
docs/1024). The code already had no exemption. saveown (new household cases, source anchors, 3 mutant records), directsave
and householdexempt pass; mutants of SaveOwn.cs are for the fold. Queue: waiting work trip behind a sleep at normal speed,
new repro `save-own-load-trip` for b/c, job `save-own-matrix`. Dry run exit 0. Not run.
[inferred] sleep keeps Work waiting; on_lot bed fits the home; lot binds before the save; queue label "Work".
Packages not rebuilt (9f2508a44; only comments changed in mods since). Left: gate-check, incremental selftest, the game run,
running-trip gap, `HsHelmHandOff` job. No runs left alive.

## Seventh pass (2026-12-28): running trip settled, queue void check
Running wait: not fixable by the swap (our frames and object are in the saved Sim stack); docs/1070 Known limits, docs/51.
No mod code changed, packages unchanged. Queue: Energy -90 sleep, 45 s before the save, N/A unless Work waits behind the sleep
before and after; dry run exit 0. `HsHelmHandOff`: no job (needs household Sim on a born houseboat deck).
For the merger: run the SaveOwnCore.cs / SaveOwn.cs mutant records. Left: gate-check, selftest-all, game run. No runs alive.

## Review fixes after 0a3502ff0 (2026-12-28, context cap reached)
Done: items 1-5 in SaveOwn.cs / SaveOwnCore.cs. Trip dropped only for a clouded lot; lot in but not bound = `RhHhBind` first; no EA interaction possible = ours stays in the queue and file (`kept=N`, `save-own: kept sim= why=`); priority and cancel flag copied; failures use `DiagLine`; switch `saveown` (`kSaveOwnSwap`, ON, logs `save-own: off`). `tools/selftest/saveown` passes, its 12 mutants killed; ts3fixes 1.67 compiles (`build-167`).
Left, in order:
1. Build the EA 1.69 package into `build-ea169`; register both packages under new names (the registered `save-own-1228-ea169` is from 9f2508a44 and lacks these fixes).
2. Repin `tools/harness/queues/save-own-1228-ea.json` to the new EA package; its regexes should end `running-left=0 kept=0` (job a) with matching regexCases; dry-run.
3. Update docs/1070: design bullets (kept case, bind first, switch), log line format.
4. Run `householdexempt` and `savebarrier` selftests again.
Runs still alive: none.

## Close-out (2026-12-28)
Second review PASS; both additions in 339ad2bcd (`save-own: on` once, required by jobs a, d, matrix; [inferred] mark).
Packages from 339ad2bcd: `ts3fixes.package.save-own2-1228-ea169` (queued) and `-steam167`. EA proof: build ref
Sims3GameplaySystems.dll = publicize(EA 1.69) ff63affbc686, Steam's gives 29c79253bc88; refs-resolve-check 0 (it passes
against both editions, so it alone does not tell them apart). `test-audit --at gate` (save-matrix rule) exit 0; queue dry run
exit 0; saveown passes. docs/1070, PLAN.md, ledger, index updated.
Left: gate row (gate-check, selftest-all), mutants at the fold, the game run. householdexempt and savebarrier not rerun. No runs alive.
