# Handoff: duet-timers-1214 (eight review findings on the saved timer fixes)

Base f7ea208e5. State: done and merged into `bugfix/v035-saves-1214`: all cases written, both editions compile, suites pass, all mutants killed. Numbers, builds and what is left: docs/handoff/v035-saves-1214.md. The list "Open, in this order" below is history.

| # | Judged | Proof | Fix in this branch |
|---|---|---|---|
| 1 | true | both WriteHooks wrote all bytes themselves; `ShortcutOn` ran unguarded | `WriteOrig` when no method is ours; `SnForSave` never throws; a mixed list is written by our loop |
| 2 | true | `SocialWorkerWorldLoad` took any child with `mAlarmHandle` and RepeatLength 1 | child must be `WaitToRoute`. The callback is not checked: the game's `Timer.CallBack` field is called `Call` in the fake |
| 3 | true | `SnNamesFind` asked only `SaveNames.Resolve` | `SnGameFinds`: class by `Persist.GetTypeByUnqualifiedName`, method by `GetMethod(name, 0x1007c, types)` or, for a cut name, `GetMethods(62)`. A hook with other parameter types than EA's hides EA's types from reflection, so there only class and name are proven |
| 4 | true | early return with `vacstoreguard` off | the teen check is armed again when only `vacteendelete` is on. Check: `Teens` may still hold a deleted teen at load, then the `Count == 0` condition is too narrow |
| 5 | partly | `SwDefer` was a static method, not a hook class; its alarm held a compiler-made closure, a name that cannot be declared in C# and changes per build | state repair at load: `SwNeverRan` (RouteToLot, worker on the lot, empty interaction queue, child abuse also `OnlyAllowedSocial` null). It checks again after one minute |
| 6 | false | v0.3.4 asked for `Situation.OnReset(Sim)`, whose swap was refused, so no save names it; also `Resolve` refuses it because the parameter count differs (1 and 0) | none; add a case |
| 7 | confirmed | `PersistReader`, `PersistWriter` and both delegate formatters have the same IL in Steam 1.67 and EA 1.69: object tables of 256, offset -1 only after a forced load, codes 24 and 26, one-based class index, all precreates run before the first create | class index 0 (no class) is now handled; before, it ended the whole reread |
| 8 | true | `SaveNamesLog` ran unguarded before `ScAfterSave`, in both save hooks | guard inside `SaveNamesLog` |

## Other names gone since v0.3.4

Text comparison of class and method names, 13583 in v0.3.4: `W86TimerHook.RemoveHook/RemoveOrig` (listed with `SnRetired`), `SlResetHook.ResetHook/ResetOrig(Sim)` (never installed), and changed parameters of the helpers `NseSim`, `PdPlace`, `RaSlotStep`, `SrStand`, `W86TimerRemoveAtLeave`, `W86TimerLeave`. `tools/saved-hook-names.ts`: 1418 names, 0 lost. Open: whether `W86TimerHook.RemoveHook`, `PdPlace` or `RaSlotStep` can be on a sleeping Sim's stack.

## Settled from the game's code (EA 1.69 IL; the flag's name also exists in the Steam assembly)

- Finding 5: all four `RouteToLot.Init` first call `OnServiceStarting`, which sets `ServiceSituation.mbServiceStarted`. Nothing clears it and no earlier state of these visits sets it. `SwNeverRan` now is: RouteToLot and the flag false. The queue, lot and social conditions are gone, so a healthy visit is never restarted.
- Finding 2: every write of `mAlarmHandle` in the four `WaitToRoute` classes uses `TimeToRoute` as callback, and a one-shot alarm has RepeatLength 0. No callback check needed.
- Finding 4: `Teens.Count == 0` is not too narrow, because the hook takes the teen out of the list before it sets our alarm. Left over: a teen deleted while the parents are still leaving also empties the list without any alarm of ours; with `vacteendelete` on and `vacstoreguard` off a load then brings the parents back earlier than EA does. The save cannot tell the two apart.
- New: an error in any entry of a list now gives the whole list to EA's Write (before, the other entries kept our names).

## Open, in this order

1. Finding 4: a case and a mutant in `tools/selftest/vacation` (the teen check is armed at load with only `vacteendelete` on; not with a teen left; not with both switches off).
2. Mutants, none has run on this code: `run-mutants.ts` on SaveNames.cs (10 new lines), SaveNamesCore.cs, SwOnLot.cs (6 new lines), EaVacation.cs, PlantAlarms.cs. The last line of the old SwOnLot list "our own start cannot yield" names text that may no longer exist: check for NOT-FOUND.
3. Compile both editions (`tools/setup/build-fixes.ts`, references as in `<scratchpad>/v35s/b.sh`), then savenames, socialworker, vacation, savedlanding, plantalarms, and `saved-hook-names.ts` with 0 lost.
4. Merge into `bugfix/v035-saves-1214`. Its worktree is free (checked: no job of the old agents holds it) and clean at 07449e7f4, pushed. No build was made there before the merge: the old build line never started. Build once as `v035-saves2-1214-ea169` and `-steam167`, register both, then pin `save-matrix-v035-saves-1214.json` (package name, pinReason with the hash, flat copy) and dry-run it. Expect to repeat its handoff's step 1 checks (CHANGELOG, docs/1016).
5. Update the candidate's handoff for the full selftest, the gate and the four m1203n files: these belong to the next agent.

Heavy jobs: `bash <scratchpad>/dt/line.sh <script>...`, scripts in `<scratchpad>/dt`, log `dt/line.log` (a line at the start and at every exit; it waits for every running capped.ps1). Not yet used for a real job. Do not use `v35s/line2.sh`: it gives `waitfor.ts --image` a value, the flag takes none, so it ends with code 1 at once; `line.sh` there can wait for ever. Push: `bash <scratchpad>/dt/push.sh` (this branch), `bash <scratchpad>/v35s-push.sh` (candidate).

## Second review (2026-12-14), on top of dfcbe1d98

| Point | Verdict | Result |
|---|---|---|
| 1 `mbServiceStarted` not saved | false | saved in 1.67 and 1.69 [verified, IL: `Situation` is `[Persistable]`, base types are walked, the field has no opt-out, all instance fields are taken; the code is the same in both]. All four `RouteToLot.Init` set it first. The repair stays. |
| 1b order in `SwRouteStart.Run` | true | the destroyed/exited check now comes before `EnableSocialsOnSim` |
| 2 plant repair stops on a null manager or table | true | guarded per lot and plant, counted as "lots without alarms=" |
| 3 two methods share a cut name | true, no effect today | two matches = not found, as the game does. None of our swapped methods has a compiler-made name. "written=" no longer counts lists that fell back |
| 4 teen check armed for any empty list | partly | the game never starts a trip without a teen and sets its return alarm after the last one is deleted. Armed now only without that alarm, and not when the alarm cannot be read |
| 5 old frames of v0.3.4 | land | `--old` with the v0.3.4 packages of both editions: same checksum `0xb74c8414`, same class and signature |
| 6 predicate | same | `RunInteractionWithoutCleanup` tests `isinst IImmediateInteraction` before `PushRunningInteraction`, both editions |
| 6b H2 to H9 installed with the switch off | true, all six | `VnQueue`, `VnService`, `VnServiceSit`, `VnSim`, `VnRealEstate`, `VnGig` sit on methods that can yield (upper bound of the call graph). They are installed only with `kCloudedVenues` now. Their IL is unchanged and unique in both new builds, the game methods are in `sStubs`, and the names are in `SnRetired` |

Open: with `kCloudedVenues` on (default off), whether the page-in path `VnDest` > `CbFirst` > `CbPageIn` can yield, and the missing save and travel check there, were not examined. A frame that slept in that page-in, loaded with the switch off, skips one game call [inferred]. The six hooks going in at tuning time instead of at `Apply` has not run in the game.
Packages from before this commit (v035-saves2-1214) do not hold these changes: rebuild and repin before the gate.
Marker mutants of the four changed files: 98 of 98 killed; savedlanding 22 of 22. Still to run: `selftest-all.ts`.
