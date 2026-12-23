# 970: Script-error and reset buckets with auto-repro (docs/901 §4.3)

2026-12-04. Tool: `node tools/harness/known-script-errors.ts --buckets [--runs <ts3-runs>] [--user-dir <The Sims 3 user folder>]
[--md out] [--json out] [--sweep out.json]`. Self-check: `--self-check` (real lines and frames from the runs). Code fix:
`mods/ts3fixes/src/LineSwitch.cs` (lineswitch, no new switch, no new counters).

## 1. What the tool does

- **Sources** (all under the runs folder, read only): `phase-*/scripterrors/ScriptError_*.xml` (NRaas ErrorTrap reports, one
  error per exception line, so a file with several errors counts each), test prefixes' user folders
  (`<dir>/drive_c/users/*/Documents/Electronic Arts/The Sims 3`), ts3fixes catch-site lines (`ts3fixes: <switch>: error[ at
  <site>]: <Type>: <message> [<frame>]`), `(threw XException)` report lines, and stall-watch script stacks that sit in the error
  report path (`ExceptionTrap.Notify` / `.Exception`, an exception constructor; `ExceptionTrap.ProcessObjectGuid` is object
  creation and is left out). Logs: `phase-*/ts3native(-full).log` and `userlogs/*.log`; a userlog of the same session (first
  line) as a phase log is that run, the rest are player logs. `--user-dir` adds player ScriptError files.
- **Signature** = exception type + the first three EA gameplay frames (`Sims3.Gameplay*` / `Sims3.Store*`) after `unhook` (a
  ts3fixes hook pass-through folds into EA's method). Skipped: mod frames (NRaas ErrorTrap and the rest), platform frames
  (mscorlib, ScriptCore, SimIFace, UI) and wrappers (alarm, function tasks, `Simulator`, `ScriptProxy` / `SimUpdate:Simulate`,
  `Sim:DoInteraction`, `InteractionQueue:ProcessOneInteraction`, `RunInteraction*`).
- **Ours**: the innermost frame outside the platform is a `Ts3Fixes` frame, or a ts3fixes catch-site line. Listed apart, first:
  our own bugs. Their state is in `known-script-errors.json` `ours` (switch + exception + site + message).
- **Counts**: hits, and runs per bucket (each run once) split fixes-on (earlyfix turns on >= 5 switches) / default / player.
  Rank: (on + default + 3 x player runs), doubled when the bucket breaks an interaction or resets a Sim (every thrown script
  error, a reset seen by a report; stability ranks with smoothness), stall samples count once.
- **Draft repro**: the outer class of the first interaction-like nested frame (`Bed+Bed_BeReadToSleep:Run` -> `Bed`), else the
  first `Sims3.Gameplay.Objects` class. `--sweep` writes one repros.json-shaped `interaction_sweep` entry over the types of up to
  20 open EA buckets (10 min, 2 objects, pack definitions only). A bucket counts as reproduced when its signature appears in
  that run's ScriptError files (`--buckets` on the run).
- `owreset` lines name no cause, so they are not bucketed here; the Stationary resets are owidlehome's (#860).

## 2. Buckets (all runs to 2026-12-04 11:30)

Runs scanned: 846 fixes-on, 323 default, 26 player. Buckets: 11 (6 ours, 5 EA or other).
ErrorTrap correction reports with no exception (destroyed objects, removed SimDescriptions; not script errors): 4 / 17 / 0 runs.

### Ours (a ts3fixes frame on top, or a ts3fixes catch-site line): fix the switch's own code

| # | bucket (exception @ first three EA frames) | hits | runs on / default / player | known id | sweep type | world | impact | example run |
|---|---|---|---|---|---|---|---|---|
| 1 | `ours nextplan InvalidOperationException: List has changed.` | 26 | 0 / 9 / 0 | ours-nextplan-arraylist (fixed) | switch scene | Sunset Valley | breaks | phase-20261130-1606 |
| 2 | `ours lineswitch InvalidOperationException: Collection was modified;enumeration operation may not execut` | 8 | 0 / 2 / 0 | ours-lineswitch-shared-buffer (fixed) | switch scene | Sims University | breaks | phase-20261202-1354 |
| 3 | `ours reactoverlay InvalidOperationException: out of sync` | 3 | 2 / 0 / 0 | ours-reactoverlay-dict (fixed) | switch scene | Sunset Valley | breaks | phase-20261126-0410 |
| 4 | `ours sharelanes at stairs approach StackOverflowException [IEquatableOfTEqualityComparer`1:GetHashCode]: The maximum stack depth for the interpreter has been exceede` | 3 | 2 / 0 / 0 | ours-sharelanes-stairs-depth (fixed) | switch scene | Sims University | breaks | phase-20261126-0729 |
| 5 | `ours sharelanes at ladder line NullReferenceException [Fixes+LdsQueueHook:WaitForTurn]: A null value was found where an object instance was required` | 3 | 1 / 0 / 0 | ours-sharelanes-ladder-null-line (fixed) | switch scene | IslaParadiso | breaks | phase-20261122-0057 |
| 6 | `ours cleandefer NullReferenceException: A null value was found where an object instance was required` | 1 | 1 / 0 / 0 | ours-cleandefer-destroyed-sim (fixed) | switch scene | Sunset Valley | breaks | phase-20261127-2225 |

### EA and other

| # | bucket (exception @ first three EA frames) | hits | runs on / default / player | known id | sweep type | world | impact | example run |
|---|---|---|---|---|---|---|---|---|
| 1 | `IndexOutOfRangeException @ Motive:UpdateMotiveWithDecay < Motive:Update < Motives:UpdateMotives` | 11 | 0 / 1 / 0 | ea-academic-multiplier-ioor | - | Sims University | breaks | phase-20261202-1308 |
| 2 | `InvalidOperationException @ ActiveTopicData:Get < ActiveTopic:get_CheckRecency < ActiveTopic:CompareTo` | 1 | 1 / 0 / 0 |  | Bicycle | Sims University | breaks | phase-20261202-1454 |
| 3 | `ResetException seen by ts3fixes vehgetinleak` | 1 | 0 / 1 / 0 |  | switch scene | IslaParadiso | breaks | phase-20261111-0516 |
| 4 | `Sims3.SimIFace.SacsTimeoutException @ InteractionInstance:Animate < Bed+Bed_BeReadToSleep:Run` | 1 | 0 / 1 / 0 |  | Bed | Sunset Valley | breaks | phase-20261202-1749 |
| 5 | `stall in ScriptCore.ExceptionTrap:Notify @ (no EA frame)` | 1 | 1 / 0 / 0 |  | - | IslaParadiso | cost | phase-20261121-0518 |

## 3. State per bucket

| bucket | state | evidence |
|---|---|---|
| ours nextplan "List has changed" (ArrayList enumerator, autonomy scorer) | fixed upstream #840 (NpPass skips a Sim whose own search is queued or yielded) | 9 default runs 11-30..12-02, none since |
| ours lineswitch "Collection was modified" | **fixed here, proven by forced repro** (s1421: upstream 28 errors in 4 BROKEN firings, fix 0 in 4 FIXED, §4) | 2 of 4 ts3fixes arms of the s941 SU new game (12-02); not triggered in s1420 (0 of 4 base arms) |
| ours reactoverlay "out of sync" | fixed upstream #840 (RovPass walks a copy) | 2 runs 11-26..11-27 |
| ours sharelanes stairs StackOverflow (interpreter depth) | fixed upstream #840 (stairs plan inlines GetPathToLane) | 2 runs 11-26 |
| ours sharelanes ladder line NRE | fixed in the version imported 11-23 (null line checked) | 1 run 11-22 on a pre-import build |
| ours cleandefer NRE | fixed upstream #840 (destroyed Sim in a toilet line) | 1 run 11-27 |
| EA Motive IndexOutOfRange (academic multipliers) | known `ea-academic-multiplier-ioor`, fixed by termlenguard (ON by default) | only the vanilla arm of s940 (11 errors, 4 students, 15 min); no ts3fixes arm |
| EA ActiveTopic comparer -> StackOverflow (interpreter depth) | **built from code + log evidence, not yet run in game**: `balloondepth` (default off, §6); upstream #840 also took three frames off the path (one LoopIdleHook frame) | 1 fixes-on run |
| EA SacsTimeout Bed_BeReadToSleep (ExitChildSleeping) | open, no fix: the code and the one stack do not show the cause (§7) | 1 default run |
| ResetException seen by vehgetinleak | handled by that switch (report only) | 1 run |
| stall in ExceptionTrap.Notify | cost only (time spent in the report path) | 1 run |

Reproduced by a draft repro: 0 of 2 sweepable EA buckets (Bed, Bicycle). The s1420 sweep arm (Sims University, 104 rows, 3
min) tested every Bed definition and none ran: the sweep's NPC actors fail `Tuning_LotAvailability` on residential beds, so a bed
bucket needs a household actor on its own lot (`household: true`, test saves only) rather than the default NPC sweep.

## 4. lineswitch: shared buffer across a yield

[verified code] `LswFind` (LineSwitch.cs) filled one static `sLswBuf` with the free twin objects and walked it with
`foreach`; inside the loop each candidate gets `sim.CreateRoute()` + `PlanToPointRadialRange`, which is an async plan
(`Plan async` routefail lines right before each error, s941 1400) and yields the Sim's task. Another waiter's per-minute check
(`LswExitHook` -> `LswCheck` -> `LswFind`) then cleared and refilled the same list, and the first enumerator threw
`InvalidOperationException: Collection was modified` (List<T>'s message in the game's mscorlib, ilspycmd). The check runs in
compare mode too (lineswitch's search runs before the on/scope decision), so default installs hit it: the SU dorm's household
students waiting at the toilet stalls.

Fix (no switch: our own bug): the candidate list is local to the call; a candidate taken or destroyed while the plan yielded is
skipped. On and out of scope (household Sim without lineswitchhh) the search is skipped, since the answer is "kept" either way
and it planned up to two async routes per minute of waiting; such a wait now counts as kept with the reason "household
without lineswitchhh".

Proof status: **proven in game (forced repro), s1421**. `LineSwitchCheck race` (repro `lineswitch-search-race`) starts six toilet-line
searches (`LswFind`, three rounds each) in their own tasks on one tick at the Sims University student union (8 toilet stalls),
so their async route plans yield into each other. Sims University new game, base = upstream main LineSwitch.cs + the race check,
new = this fix + the race check, arms rb1 rn1 rb2 rn2, three firings each a minute apart:

| arm | build | firings with overlapping searches | `Collection was modified` errors | verdict |
|---|---|---|---|---|
| rb1 | upstream main | 2 of 3 (17, 15 overlaps) | 7 + 8 | BROKEN, BROKEN |
| rb2 | upstream main | 2 of 3 (15, 16) | 4 + 9 | BROKEN, BROKEN |
| rn1 | fix | 2 of 3 (15, 15) | 0 + 0 | FIXED, FIXED |
| rn2 | fix | 2 of 3 (15, 15) | 0 + 0 | FIXED, FIXED |

The first firing of every arm came 2 min after load with no plans (0 overlaps, N/A). s1420 (natural play, 8 arms, 5 min live
each) had 0 errors in base and fix alike: the natural race needs two checks due on the same tick.

## 5. Runs

| run | what | result |
|---|---|---|
| s1420 b1-b4 / n1-n4 | SU new game, lineswitch base / fix | 0 / 0 errors (not triggered); 1 ErrorTrap correction report per arm (no exception) |
| s1420 sw | interaction_sweep Bed + Bicycle, SU | 104 rows, 0 ran (lot availability), 0 script errors |
| s1421 rb1 rn1 rb2 rn2 | SU new game, forced lineswitch race, upstream / fix | upstream 4 BROKEN firings (28 `Collection was modified`), fix 4 FIXED (0); 1 ErrorTrap correction report per arm (destroyed objects, no exception) |
| s1421 bed | Sunset Valley new game, Bed sweep, household adult then child selected | 84 + 84 rows, 0 ran (beds off the home lot), 0 script errors |
| s1422 (spool run s1504) | forced repro balloondepth-depth-limit off / on, first build | FAIL: off BROKEN (6/12 threw), on caught 0, guard catch threw 4 (no room); reworked |
| s1428 (spool) | the same, second build | queued, not yet run in game |

## 6. balloondepth: thought balloon under a deep idle (EA, ActiveTopic comparer)

[verified decompiled + logged stack] The 2026-12-02 error (phase-20261202-1454, Sims University, ts3fixes on) is
`InvalidOperationException: The comparer threw an exception. ---> StackOverflowException: The maximum stack depth for the
interpreter has been exceeded`. Its frames, top down: `ActiveTopicData.Get` (Dictionary lookup) < `ActiveTopic.get_CheckRecency`
< `ActiveTopic.CompareTo` < `Array.qsort` (recursive) < `List.Sort` < `SimActiveTopics.BuildUpSortedTopics` <
`SocialComponent.GetTopicsForMainMenu` < `Sim.GetGroupTalkSpeechBalloonIcon` < `IdleManager.ChooseBalloon` <
`ChoosePostureIdle` < `ChooseStandingIdle` < `Sim.ChooseStandingIdle` < `StateMachineClient` event handlers <
`StandingPosture.Idle` < `PostureIdle` < `Sim.LoopIdle` (four ts3fixes idle hooks then, one since #840) < `Bicycle.GetOut`.
`ChooseBalloon` only picks the idle's thought balloon (cosmetic; EA returns no balloon half the time). The interpreter's depth
limit is reached inside that pick, the exception ends the Sim's interaction step and the Sim is reset.

Fix `balloondepth` (`BalloonDepth.cs`, default off, every Sim: a crash guard that changes nothing a player can choose):
`IdleManager.ChooseBalloon` is swapped; a depth error (`StackOverflowException`, itself or as an inner exception) inside EA's
body is caught and the idle shows no balloon. Every other exception passes on unchanged. The swap adds one frame on this path
only. Counters 5740 caught / 5741 seen with the switch off / 5742 other exceptions passed on / 5743 check calls where the guard had no room. The catch makes no call but the cached switch read (`SwOn`), since it runs next to the depth limit. Check
`BalloonDepthCheck run` (repro `balloondepth-depth-limit`): recurses to the depth limit and calls `ChooseBalloon` through the swap
at the 24 frames nearest it; off must give BROKEN (the guard saw the depth error and let it pass, 5741), on FIXED (caught > 0).

Proof status: **built from code + log evidence, not yet run in game** (second build). The first build's game check (spool job
`s1422-balloondepth`, run s1504, Sunset Valley) FAILED: off BROKEN as expected (6 of 12 calls threw), but on caught 0 and the
guard itself threw 4 times. Its catch called two helpers and `ShortcutOn`, which did not fit next to the limit. The catch now
makes no call but `SwOn`, and the check uses 24 frames, so most calls sit where the catch fits. Requeued as spool job
`s1428-balloondepth`.

## 7. SacsTimeout in Bed_BeReadToSleep (EA): no fix

[verified decompiled] The child's side of the bedtime story (`Bed_BeReadToSleep.Run`) ends with
`Animate("y", "ExitChildSleeping")` after `TryPushAsContinuation(BedSleep)`, `FinishLinkedInteraction`, `StandardExit` and
`WaitForSyncComplete(30)`. The one error (phase-20261202-1749, Sunset Valley, default arm) is a `SacsTimeoutException` from
`StateMachineClient.RequestState` on that last request: the animation driver did not answer in time. Nothing in the managed
code or the stack shows why (no exception before it, the state machine is the interaction's own, the bed part's machine was
handed to BedSleep). A timeout is decided in the native animation system, so a managed guard would only hide the symptom; per
the policy (build only when the code and the logs show the cause) no fix is built. Next step: the Bed bucket sweep with a
household child actor (s1421 bed arm, §5): 84 Bed rows per actor (adult, then a child of the household selected), 0 ran (every
picked bed was off the home lot, so `Tuning_LotAvailability` refused the NPC actors and the household actor got no test row),
0 exceptions. The bucket stays open, not reproduced.

## 8. Siblings of the lineswitch bug (shared collection walked across a yield)

Rule `tools/static/shared-list-yield.semgrep.yml` (semgrep, `--no-git-ignore` for game-copy):
`shared-collection-walk-across-yield` = a static `List` / `ArrayList` / `Dictionary` / `HashSet` / `Queue` / `Stack` field walked with
`foreach` whose body calls a yielding method (route plan or route, `Simulator.Sleep`, animation / sync waits, interaction runs);
`member-collection-walk-across-yield` (wider net, leads) = any `foreach` over `a.Member` with a strong yield (plan, route, Sleep,
timed loop) in the body. Recall: the upstream LineSwitch.cs (static `sLswBuf`) is found.

Scan 2026-12-04 over Sims3GameplaySystems, Sims3GameplayObjects, Sims3StoreObjects (8133 files) and mods/ (865 files):
rule 1 has 0 hits (the fixed LineSwitch.cs included); rule 2 has 8, hand-checked:

| hit | walked | verdict |
|---|---|---|
| Counter (ShooOff pets) | `Target.ActorsUsingMe` (live list) | safe: `break` right after the wait, no further `MoveNext` |
| Urnstone (load fix-up) | `LotManager.Actors` (live static list) | safe: `break` right after `Destroy` + `Sleep(0)` |
| LifeEventManager task | static `sData` tuning table | safe: filled at parse, only replaced (not changed) at world quit |
| TrafficManager | static `sLotTuning.Keys` tuning table | safe: filled once at startup |
| ScavengerOpportunity, AnimationMovieTool, TravelUtil | opportunity data / debug tool / household description list | safe: not changed by other tasks while the loop yields (TravelUtil runs in the travel load) |
| ts3agent StoveWallHandlers (test handler) | `s.Household.Sims` (a copy) | safe: copy, and `break` after one Sim |

Confirmed siblings: none. Limitation (lead): the rules see only yields called in the loop body itself, not yields inside a
helper the loop calls; such a helper path needs the call graph (`managed-callgraph.ts` YIELD sets), not done here.

balloondepth's shape (a cosmetic call that runs a deep sort or search under an already deep idle stack) is not scanned:
interpreter depth depends on the run-time stack, not on one method, so a static rule cannot tell a hit; the bucket tool
(`--buckets`, StackOverflowException signature) is the net for it.
