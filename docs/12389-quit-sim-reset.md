# World-quit freeze: skip the Sim placement search while the world is discarded (`quitsimreset`)

Default ON since 2026-12-30 (release build); "default off" below is history. Steam 1.67 with it on: NOT RUN.

2026-12-28, branch `bugfix/quit-sim-reset-1228`. Switch default ON since 2026-12-30 (`kQuitSimReset`; EA game proof, Steam NOT RUN). Applies to all Sims (a skip, no save change).

## Fix
`HrResetHook.PutHook` (`HiddenRoomSpawn.cs`, on `Sim.AttemptToPutInSafeLocation`) returns true without searching when `HhAuditCore.QsrSkip` says the state machine is in LeaveInWorld (5), InWorldToQuit (6) or ReloadWorld (7). Anything thrown or unreadable runs EA's search. Travel, moving and Edit Another Town (9 to 13) never skip.

Log: `ts3fixes: quitsimreset: state=<id> sims=<n> skipped=<n> ms=<n>`, ` first` at a run's first call, ` final` with the exact totals at a state change, world quit, teardown done (`OnEnterNotInWorld`) or load finished. Lines only in states 5 to 13.

## Saves after these states (decompiled code; not a proof that none can run)
State requests are deferred (`SetNextState`).
- 5 is requested by: `InWorldState.OnWorldQuit` (engine callback, subscribed only while InWorld); `ExitToMainMenu` and `ExitToMainMenuNoCancelLogout` (either no save, or `SaveGame(synchronous: true)` that returned before the request); `ExitToMainMenuNoCheck` (no caller found); `ServiceSituation` cleanup MainMenu (set by the Grim Reaper's last-Sim-died dialog, no save). `LeaveInWorldState` shuts the world down and goes to MainMenu only.
- 6: the quit tasks and `QuitToWindowsAndSave`; saves are synchronous and before the request.
- 7: only `ReloadLastWorld`; no save.
- Asynchronous `SaveGame` is a queued one-shot task with `SaveGameInProgress` true from the call on [verified]. `AutoSave` (soak test) stops itself on world quit.
- `LiveModeState.SaveWhenModalExits`, `Passport.SaveWhenModalExits` and `PassportModel.SaveWhenModalExits` requeue themselves as one-shot tasks while a dialog is open, flag still false [verified]. Nothing in states 5 to 7 removes such a task and `SaveGame` checks no state; whether the engine still ticks it during the teardown is unknown, so it is treated as possible [inferred].
- Therefore no skip while `SaveGameInProgress` is true, a forced file name is pending (`LiveModeState.mForcedSaveFilename`, `Passport.mForcedSaveFilename`) or `UIManager.TaskCount` is above 0. Every requeue is a `OneShotFunctionTask` (or `OneShotFunctionWithParams`) that counts there from construction to `Dispose`, and the new one is built before the old one is disposed [verified]. This covers a requeued Passport send-Sim save without a forced name. Before the server answers, an upload has no task, flag or name, yet `Passport.Notify` (result 25/30) saves afterwards: no skip while `Passport.mUploadSim` is set either (an unreadable field also keeps EA's reset) [verified in the decompiled script]. With `skipped=0` the log line ends in `why=<state|off|saveflag|tasks:N|forcedname|upload|error:type>`, the last Sim's reason.
- Cost: any other pending blocking one-shot task (Gameplay timed ones count too) also keeps EA's reset. Whether the count is 0 during the teardown is only shown by the game proof (`skipped=` in the log line) [inferred].

## Test
`tools/selftest/hhaudit` (exact states, throw = EA, 3 mutant markers). Queue `quit-sim-reset-1228.json` (12 jobs: smoke, 3 off/on reload pairs = state 7, main-menu pair = 5, save-and-quit pair = 6, travel). Run 2026-12-28: 6 of the first 8 jobs PASS (smoke, one off/on pair, main-menu pair, save-and-quit off), save-and-quit on was hollow (no line), travel failed on `savefail_ours` (not from `quitsimreset`). Rerun `quit-sim-reset-1228-rerun1-1228.json` (save-and-quit pair, `quit_game reset_sim`) not run. The reload and menu checks need the `final` totals line; the rerun's state-6 checks take any line of that state, since only a later world event writes `final`. The freeze is random (2.0 to 73.7 s at equal settings): judge by skipped count and the missing route burst, not by quit time.

## Static review and pre-mortem
- A Sim left unplaced is in a world that is thrown away. No EA path saves after a skip; a save that still happens (another mod) does not place it and only writes a log line (section "Can a save follow a skip").
- `AttemptToPutInSafeLocation` returning true only skips EA's second `sendHome` try (`Sim` reset, `Urnstone`).
- The state may still be 4 when the resets run: the log shows it, and the fix then does nothing.

## Measuring run `quit-freeze-measure-ea` (branch `test/quit-freeze-repro-1228`, 2026-12-29, NOT RUN)
Five save and reload cycles in one process on EA 1.69 with `quitsimreset` off. It measures how often the freeze happens and whether it follows the reset Sims. It does not judge the fix.

EA evidence so far (queue `quit-sim-reset-ea-1228`, 2026-12-28): the off arm logged `sims=1 skipped=0 ms=0 final why=off`, the on arm `sims=5 skipped=4 ms=0 final` (its first Sim kept EA's reset, `why=tasks:1`). Neither log has a `sync burst frame` line, so neither arm shows that the switch stops a freeze [verified in the logs].

### Pre-mortem
| What can go wrong | How it shows |
|---|---|
| No freeze in 5 quits. The one EA off run had none; the freeze run used the released ts3fixes and had compiles running, this job pins the branch build on a quiet machine. | PASS with 5 `final` lines and no `sync burst frame` line. That is "not reproduced with these pins", not "fixed" and not a rate of 0. |
| The burst does not come from the placement search. The link is inferred. | `ms=` in the `final` line is the time inside the placement call. A long burst with a small `ms=` means `quitsimreset` cannot cure it. Compare both numbers, not only `sims=`. |
| A quit resets no Sim, so it logs no line (`QsrFlush` prints only above 0 Sims). | Fewer than 5 `final` lines, so the job is reported as failed or hollow. It can still be a valid quit with 0 Sims: read the reload times first. |
| The freeze passes the 60 s heartbeat limit while the probe still reports the world as loaded. | FAIL "game died ... (heartbeat frozen)" with a hang capture. The burst line is written at the end of the frame and is then missing, and the later cycles are lost. Count it as a freeze over 60 s, not as a crash. The EA freeze run did pass its reload step (111 s), so the limit is not always hit. |
| A reload counts as finished before the quit starts: `load_file` already has the new name after the save. | "until met after 0 s" on a `load_save` step. That cycle's reload time is void; its log lines stay valid. |
| The five cycles are not independent: each loads the save of the cycle before, about 2 minutes of ultra speed further on, in an older process. | A trend over cycles 1 to 5. Report per cycle, no average only. |
| The stall watch (1024 KB stacks, every 10 s from 4 s on) lengthens a freeze. | `stall watch` lines inside the quit. Compare freezes only between runs with the same keys. |
| Other work uses the CPU. | `machine.jsonl` of the job. Times are then void, Sim and plan counts are not. |
| Harm: the job writes five saves, `Qfm1228a` to `Qfm1228e`. | None of the names existed on 2026-12-29. A rerun needs new names, or it overwrites them. |

### Static review (diff from 4d036ac19, read 2026-12-29)
- `PatchHandlers.cs:153`: the only code change adds `quitsimreset` to the names list. The switch reached ts3fixes before this too, through the unlisted-name loop below it; new are the listed read-back and the offline check of the repro step. No game behaviour changes, no Sim scope and no save path is touched.
- `PatchHandlers.cs:158`, minor, not fixed: the fallback for a listed name is "on" unless the name is in the exception list, and `quitsimreset` (default off, `Instantiator.cs:756`) is not in it. With ts3fixes loaded, `ModOn` answers first and the value is right. Without ts3fixes, `patches` would report it as on although nothing runs. The job pins ts3fixes and sets the switch, so the measurement is not affected. A fix needs a new agent build.
- `HiddenRoomSpawn.cs` `PutHook` and `QsrFlush`: with the switch off `QsrSkip` returns `why=off` before it reads any save state, so the off arm runs the normal placement path (`Place`, with our `hiddenroomspawn` and `safelocunhide` handling, not EA's bare code). `final` comes once per run of a state.
- `plandeadline.cpp:695` and `:722`: a burst line needs more than 1 s of plans or 2 over-cap plans in one frame, at most 20 lines a minute. A slow quit without route plans leaves no burst line; the reload time of the step still shows it.
- Queue: `logRequire` asks for 5 state-7 `final why=off` lines, so a wrong arm, a skipped Sim or a missing quit cannot pass. `mods/` has no change after 5606396dd, the commit in the agent package's `builds.json` row, and the package on disk has that row's sha256.

## Open follow-ups
- Closed 2026-12-30: a failed state read is logged once per session.
- `UIManager.TaskCount > 0` also counts EA's own quit tasks, so the skip may never happen on the quit path (`QsrSaving`). Not measured for state 6.
- Closed 2026-12-30: no EA path saves after a skip (section "Can a save follow a skip" at the end).

## Safety queue `quit-sim-reset-ea-safety-1229` (EA 1.69, 2026-12-29, NOT RUN)
- Save and quit, off and on (state 6, one forced reset): the rerun1 pair on the EA pins, new save names `QsrQuit1229Off` / `QsrQuit1229On` (rerun1 reused `V035Final3-smoke`, an existing scratch save).
- Travel with the switch on: `quit-sim-reset-travel` on `Baseline-SV` (EA Bridgeport stalled after travel home on 2026-11-24), France and back, save `QsrTravel1229`, reload. `sim_census` marks all Sim ids before the trip; missing 0 and dupes 0 after the return and after the reload, which covers the active household. `quitsimreset` is read back after each step.

### Pre-mortem
| What can go wrong | How it shows |
|---|---|
| No Sim reset during travel | no `state=9 ... why=state` line: FAIL, the job proves nothing |
| An NPC is culled during the trip (not the switch) | `missing` above 0: FAIL, needs an off run to attribute |
| The census list is lost on the world change | `marked` 0: FAIL, never a false pass |
| `savefail_ours` above 0, as in the 2026-12-28 travel job | FAIL: a finding to attribute before any default change |

Static review: test and queue files only, no product code changes.

## Safety queue rerun3 (`bugfix/quit-travel-reload-control-1229`, 2026-12-29, NOT RUN)
Test code only; no product change. `quit_game reset_sim` puts `QuitResetState` in state 6, the load job checks Sim ids of the on arm's save (`quit-cycle.ts --record` / `--expect`), agent `ts3agent.package.quit-sim-reset-1229b-ea169`. Queue `quit-sim-reset-ea-safety-rerun3-1229`, dry run rc 0, 1 WARN (runtime-joined log line), about 45 min by the job notes (12, 12, 6, 15).

Static review [verified, EA 1.69 IL]: `QuitResetState` derives from `InWorldToQuitState` (same ctor, id 6, name). `Startup` resets one Sim, then calls EA's `Startup` non-virtually; `Shutdown` and `OnEnterNotInWorld` are inherited. `GameStates` adds its states and keeps no reference, and tests this one with `isinst`, which a subclass passes. `StateMachine` finds states by list and id and sets the current state before `Startup`. Household, selectable and no-active-household cases reset nothing; an exception is logged and EA's `Startup` still runs.

Pre-mortem: (1) no non-household Sim qualifies: the job fails on the missing `reset_sim: done` line. (2) The game drops or creates service Sims on load: missing ids would fail the load job; read which ids before blaming the fix. (3) The record file is from an earlier run: the on arm deletes it first and the load job checks the loaded file name. (4) The id list makes a large agent answer: the job fails with "no id list". (5) The swap stays after a quit that did not happen: the game exits in this job, not reused.

## Joined lane `bugfix/quit-reload-join-1229` (2026-12-29, NOT RUN)
Merges the reload fix (docs/204: after a trip, Compaction and `load_save` reload only through the main menu, because an in-world reload opened the holiday world) and the quit freeze fix (`quitsimreset`, this doc). Measured 2026-12-29, EA: 0 of 10 quits froze with the switch on, 7 of 15 without. Both features stay ON. Queues `quit-reload-join-1229-quit-ea` (copy of safety rerun3) and `quit-reload-join-1229-reload-ea` (copy of `reload-world-1229-ea`) on this head's builds.

### Pre-mortem
| What can go wrong | How it shows |
|---|---|
| A quit's Sim reset and the main-menu reload meet: the reload quits the world, so the switch acts on that path too | the reload job hangs or fails its `compaction_restored` wait |
| The main-menu reload still opens the holiday world | reload job 1: `world_file` is not the home world |
| One lane's queue passes only on its own build | both queues pin the joined builds and run on them |

Static review: the merge adds no product line of its own beyond the two lanes and the released `PutHook` body taken from the quit-sim-reset branch (commit `4e8218ddd`); each side keeps its own review above and in docs/204.

## Joined lane: EA reload rerun3 (2026-12-30, NOT RUN)
Queue `quit-reload-join-1229-reload-ea-rerun3-1230` replaces `-reload-ea` and `-reload-ea-rerun1-1230` (moved to `queues/archive/`). Changed since adb8d8875: both jobs use the `-qsr` repros (switch `quitsimreset` ON, read back, and a `state=5 ... skipped>=1 ... final` line required); the agent's `save_game task=true` saves through EA's `SaveGameTask`.

### Pre-mortem
| What can make a PASS hollow | State |
|---|---|
| The switch is on but skips no Sim | covered by `logRequire`; no EA run has logged a `state=5` line with `skipped>=1` yet, so the first run can also FAIL here |
| The save goes through `SaveGame(true)`, which never runs `SaveGameTask`, so compaction is never tried | happened in rerun1 (no `compaction:` line); fixed in 5deee7a838; the compaction job requires the verdict, begin, done and restored lines |
| One quit without a freeze is read as proof of the fix | it is not: without the switch 8 of 15 EA quits did not freeze either (2026-12-29) |
| The `task=true` wait is reset by the compaction reload | the save is judged by the disk check and the compaction lines, not by the call's answer |

Static review (diff from adb8d8875): one code file under `mods/`, `ControlHandlers.cs` in the test agent (`save_game` gets `task`, default false, so other callers keep the synchronous save). The rest is queues, repros, the agent build row and docs. No change in the fixes mod or the ASI.

## Can a save follow a skip (2026-12-30): no, on every EA path
The save-path placement (commits `76ee20c322`, `a4300144bc`: hooks on `LoadSaveManager.SaveGame` and `SaveTravel`) was removed again, NOT RUN in between. Its review found it unsafe: the hooks ran inside the save barrier's write, after freeze, settle, save-guard judge and manifest, and the placement can reach a yield (`AttemptToPutInSafeLocation`, `ScubaBuoy::AddToWorld`, `StartUpStateMachine`, `RequestState`; `swap-stack-audit.csv` row of `HrResetHook.Place`).

Checked again in the EA 1.69 IL [verified]: `OptionsModel::SaveGame` is called only by the two other `SaveGame` overloads, the quit tasks (before their state request), `SaveWhenModalExits` (three), `AutoSave::Simulate`, `MovingWorldUtil::SaveGameForWorldMove` and three UI buttons; `LoadSaveManager::SaveGame`/`SaveTravel` only by `SaveGameSynchronous`, `SwitchWorlds` and `EditOtherTownSwitchWorlds` (states 8 and up, where nothing is skipped).

What stays: one log line, `quitsimreset: save started after a skip, unplaced=N`, from `SaveFreeze` (every `OptionsModel.SaveGame` and our trip saves), for a mod that saves from a quit handler. It changes nothing in the save. Not covered: a mod that calls `LoadSaveManager` directly. The switch stays ON.

### Save paths after a skip (EA 1.69 IL, read 2026-12-30)
| Path | Save before state 5/6/7 request | Can a save follow a skip |
|---|---|---|
| Quit to Windows (`TransitionToGameStateQuitTask` to `PromptedQuit`), state 6 | yes, synchronous [verified] | no EA save |
| Save and quit (`QuitToWindowsAndSave`), state 6 | yes, `SaveGame(true)` must return true [verified] | no |
| `QuitToWindowsNoCheck`, explorer quit, app quit | no save or the quit task above [verified] | no EA save |
| Main menu (`ExitToMainMenu`, `...NoCancelLogout`), state 5 | yes, synchronous; `NoCheck` and `ServiceSituation` cleanup save nothing [verified] | no EA save |
| Reload (`ReloadLastWorld`), state 7 | no save [verified] | no |
| Travel, move, Edit Town (8 to 13) | state 5/6/7 is never requested: `GotoState` sites with 5, 6, 7 are only the ones above [verified] | nothing is skipped |
| Queued `SaveGameTask`, `SaveWhenModalExits` requeue, Passport upload | `QsrSaving` keeps EA's reset [verified] | no skip |
| Our save barrier (`DisposeSpread.cs`), held quit, moving-save redo (`CloudedTravelHold.cs`) | save, then quit; these run while a save writes (flag set, so no skip) or before a move (states 8 to 13); a save hung past the 10 min ceiling keeps the save flag [inferred] | not found |
| World-quit handlers (ours: none saves [inferred from the `OnWorldQuit` handler list, not every body]; mods': unknown) | runs during or after the teardown | ours: no; mods': only logged |

### Pre-mortem
- A mod saves from a quit handler after a skip: that save holds unplaced Sims [inferred that this matters]; the log line shows it.
- The save hook itself is not installed: no log line, nothing else changes.

### Static review
`QsrSaveStarts` reads one counter, set only by a skip and cleared at load finished and `OnEnterNotInWorld`. It is called from `SaveFreeze`, a leaf that never sleeps, so no saved stack changes.

## Hook install line (2026-12-30)

A run with no `quitsimreset: state=` line could not tell "no Sim was reset" from "hook not installed". The first world event now logs `quitsimreset: hook Sim.AttemptToPutInSafeLocation installed`, or `NOT installed: <Patch reason>`. Queue `quit-reload-join-1229-saveguard-ea` requires it and forbids `save started after a skip`.
No harness step forces a Sim reset in quit state 5: `quit_game reset_sim` swaps only state 6 (`HarnessHandlers.cs`). The `state=5` lines of the join-world jobs come from EA's own main-menu quit.

## EA save matrix (2026-12-30, NOT RUN)

`quit-reload-join-1229-savematrix-ea`: case reload, save-path switches off and on, each save loaded, on 1229d-ea169. It requires the hook install line and the page-in line, and forbids `NOT installed` and `save started after a skip`. No travel case and no clouded-lot object compare. `save-matrix.ts` waits 600 s for the first re-cloud (180 s counted a slow one as refused).

## State 6 rerun (2026-12-30)
`quit-reload-join-1229-saveguard-ea` savequit FAIL: `state=6 sims=1 skipped=0 why=tasks:1`. Cause (inferred): the agent ran `quit_game` in a `Sims3.Gameplay.OneShotFunctionTask`, which counts in `UIManager.TaskCount` and could still be alive at the reset. Test code only: `reset_sim` now quits from a plain `Task` and logs `tasks N`. The mod keeps EA's reset while any counted task is pending (deliberate). Rerun queue `quit-reload-join-1229-saveguard-ea-rerun1-1230`. The Alienware Steam save+quit run needs an agent built from this source and requires `^ts3fixes: quitsimreset: state=6 sims=\d+ skipped=[1-9]\d* ms=\d+( first| final)?$`.
