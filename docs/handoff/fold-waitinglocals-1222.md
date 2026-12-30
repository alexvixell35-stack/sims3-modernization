# Save-unsafe hook frames in the clouding fold: handoff (2026-12-22), branch bugfix/fold-waitinglocals-1222

Base: bugfix/dalexlol-proven-1222 @00ba27ac4b. Static only, no game run. SaveHold and the career hooks are done (see "State after the third agent"); 42 other findings and the two extra fixes are open.

## State after the fourth agent (2026-12-22): read this first
Done, static only (no game run):
- **Wrong id in the save:** `RhHhSaveIds` writes the Sim's own workplace id back while the career is still lent. It runs in `SbSnapshot`, right before EA's write, not at the start of `CbSaveFlush` as designed below, because the settle passes after that point sleep. `RhHhIdBack` restores only an invalid id; another valid id is kept and logged, now also in `RhHhUnlend` (it used to overwrite it).
- **Rebound while lent:** `RhHhUnlend` runs `RhHhBind` for a Sim that is no longer in `sRhHhParked`. Building not found: the id stays, the field stays null, one log line.
- Selftest: `tools/selftest/rhhousehold/RhLentTest.cs` runs the real method bodies on fake game types; run.ts also runs it with each fix removed and expects the failure.
- Checker: a stub named exactly `O` counts in waiting-hook-locals.ts, waiting-hook-sleep.ts and waiting-hook-callees.ts. Planted.cs has the old and new text shape of a Prom, Ljn and Lj slot: old found, new passes. The 128 real slots give no finding.

waitinglocals still exits 1: the same 42 findings and 10 stale allow lines.

Open, in this order:
1. **Not proven:** a null list saved in a v0.3.5 frame and restored into the new `long` local reads as 0, or the Sim resets safely. RhLentTest only shows that 0 and an unknown number do nothing. Read `TaskStateCollection` (decompiled ScriptCore), SavedStacks.cs and SaveStackHooks.cs.
2. savedlanding and ssremap selftests (not run); selftest-all names waitinglocals when it is deferred.
3. The 42 findings and the 10 stale allow lines.
4. Not covered: `RhHhBind` never binds `GraduatedSchool`, but the lend does cover it, so it stays unbound until the next load (as before) [read from code].

## State after the third agent (2026-12-22): its items 1 and 2 are done
Done: every rabbit hole career hook and all 128 of 128 slots hold a SaveHold number (`long`, 0 = nothing lent). One commit, because the shared helpers changed their return type and the slots do not compile without it. A number without a record does nothing: no unlend, no change of `sLjDepth`. `RhHhJoin` merges two lends; ActiveHook's loop is in `RhGateActive`. The 12 REAL findings are gone, with 11 lines in known-offenders.txt and 5 `RhHhLent` allow lines. hookbodies: 11 released bodies allowed with reasons (8 keep their opcodes, 3 reset a Sim asleep in an old frame once).

Open, in this order:
1. Checker: `isOrigName` and the regex in `callersOfOrig` (tools/waiting-hook-locals.ts lines 64 and 72) see only `*Orig`. Let both accept a stub named exactly `O` (all slot classes, RhSLjn and RhSLj too, name it so). Add slot shapes with a list and with a number to Planted.cs: the first must fail, the second pass. Until then the slots are proven by the rhhousehold pins only, not by waitinglocals.
2. The two holes under "Design for the hooks": the workplace id written back before the save, and the bind after the restore. **Not written.**
3. The other 42 lines waitinglocals prints for hooks (none is a career hook), the 10 stale allow lines, the selftest-all notice.

Not checked: how the game restores a saved null list into a `long` local of a v0.3.5 frame (read as 0) [inferred]. A frame saved with 0 inside a leave hook still lowers `sLjDepth` after a load if another leave runs at that moment (as before this work).

## What goes wrong
When the game saves, it writes the script stack of every sleeping Sim, with each frame's locals, arguments and stack values; a value of our own class, a closure or an enumerator cannot be written, so that Sim's whole task fails to save. At the next load the Sim is reset once and loses the running and queued interactions (docs/1016, docs/51 section 873).

## Run
`TS3_REF_DIR=<main checkout>/game-copy/assemblies node tools/selftest/waitinglocals/run.ts`: exit 1, 54 findings plus 10 stale allow lines. The sleep triage also needs the `game-copy` junction (added in this worktree; remove the worktree only with tools/worktree-clean.ts). Triage: `node tools/waiting-hook-sleep.ts build/selftest-waitinglocals/real/Ts3Fixes.dll --report build/sl.json --emit-allow`.

## Groups (54 findings)
| Group | n | Verdict | Reason |
|---|---|---|---|
| Rabbit hole career hooks, `List<RhHhLent>` over the EA call: RhHhSchoolHook.AssignHook, RhGateManagerHook.AcqHook, RhGateCareerHook.LeaveHook/PromHook/DemHook, RhGateXpHook.XpHook, RhGateHouseholdHook.AddHook, RhGateStaticHooks.ActiveHook (2), RhHhPsHook.CarpoolHook/StartHook/EndHook | 12 | REAL | EA's body can sleep (career selection dialog, job creation) [static witness path]. Callers inside Sim interactions were found for AcqHook (ShowStage.StageJoinPerformanceCareer.Run), PromHook (WorkInRabbitHole.AfterExitingRabbitHole), XpHook (PerformanceTrick.Run), StartHook (ProSports.PlayGame.InRabbitHole); AssignHook through AgeUp.Run. The other six have a sleep witness but no Sim-task caller was confirmed: treated as REAL until disproved. It only bites while a career is lent (list not null) [inferred: a null local is saveable] |
| MtShellHooks / MtHooks, except the next row | 10 | NOT REAL | sleep triage: every call in the live range is closed and sleep-free. v0.3.6 already had the proofs; the fold changed the hook signatures (static to instance), so the 10 allow lines went stale |
| FlLotHook (2), IpCsHook (2), EtcDeleteHook, FslHudHook, CbEnsureLate `CbCheck`, RcSavePageInAll `RcLot` | 8 | NOT REAL | same sleep triage proof |
| MtHooks.AlwaysHook, AddrHook | 2 | UNDECIDED | open in v0.3.6 too (known-offenders.txt, old signature). Triage: unresolved call / a long witness path through Lot.get_Address |
| RouteBackoffHook.UfPre_v035, UfArrive_v035, UfGhostCut_v035 | 3 | probably NOT REAL | no caller or delegate to them in the DLL [read from IL]. Reflection by name, and frames resumed from v0.3.5 saves, were not checked. They do hold `UfGhostLine` over a sleep, so they are REAL if anything reaches them |
| PwGuarded (2) and its closure body (1) | 3 | probably NOT REAL | closure body runs in a LoopTask (plain task, never saved, docs/1043 G5). All EA callers of World.WaitForLot found are load-screen, CAS and blueprint UI code; their task type was not read |
| CbHomesHooks.DeedsHook, UniHook | 2 | probably NOT REAL | only caller chain: LiveModeState.Startup, OnArrivalAtVacationWorld, LocateHomeAndPlaceSimsAtVacationWorld; task type not read |
| CbRunChecks, CbJudgeLateRun, RcSaveFinish (3), CbEnsureLate enumerator, RcSavePageInAll (4), CbSaveFlush (2), SgRetry, SmLateRun | 14 | probably NOT REAL | reached only from CbTask.Simulate, the SbRunOnce delegate and the save hooks [read from IL]; the save hooks finish this work before they call EA's save. Still to read: base type of CbTask, the task that runs SbRunOnce, whether a Sim's own task can call the save (travel) |

"Probably" rows are not proofs: no allow line was added for them.

## Blind spot in the checker
CloudedRhGateSlots.cs has 48 more hook bodies with the same local over the EA call (RhSProm00-15, RhSDem00-15, RhSLvl00-15). Their stub is named `O`, not `*Orig`, so the checker does not find them. Fix them with the REAL group and teach `isOrigName` about them.
known-offenders.txt also still lists other RhHh hooks with the same local.

## Done: SaveHold never drops a held record (second agent, 2026-12-22)
The old `Put` cleared the whole table at 4096 records, so a held record could be lost [read]. Now nothing is dropped: the table grows and logs `savehold: LEAK?` at 4096 and at every doubling. The only `Clear` is at world quit; the old comment also named world load, which was wrong [read, Instantiator.cs]. New `SaveHold.All<T>()` lists the held records of one type. Selftest `savehold` passes, including `LimitTests`; Ts3Fixes compiles.

## Design for the hooks (shape written; the two holes are not)
What a save holds [read in decompiled Career.cs]: `mCareerLoc` is `Persistable(false)`, so the stand-in in that field is never saved; only `mCareerLocOwnerGuid` is. At load, `Career.OnLoadFixup` finds the location again from that id. So a frame resumed after a load has nothing to take back: an unknown number must do nothing.

Two holes to close with it:
- **Wrong id in the save.** EA's `CareerLoc` setter writes an invalid id when the stand-in has no building (`Owner` null); `School.LeaveJobNow` sets it that way, and `RhHhUnlend` repairs it only afterwards. Before the write (start of `CbSaveFlush`, next to `WalkHandSave`), go through `SaveHold.All<List<RhHhLent>>()` and, where the field is still the stand-in, write the owner id `G` back. No sleep between the setter and the unlend was seen in School.LeaveJobNow, so this is a guard [inferred].
- **Rebound while lent.** The save pages lots in. `RhHhBind` skips a career whose field is not null (the stand-in), yet reports success, and the Sim leaves `sRhHhParked`. `RhHhUnlend` then sets null: no work location until the next load [read from code, not seen in a game]. In `RhHhUnlend`, after the undo, call `RhHhBind(owner)` for an owner no longer in `sRhHhParked`.

Shape:
- `RhHhLend`, `RhGate`, `RhHhLendPeers`, `RhHhPsLend`, `RhLjEnter` return `long`; `RhHhLendCore` keeps the list and `RhHhLend` does the `Put`.
- `RhHhUnlend(long)`: Get, Drop, undo, rebind. `RhLjExit(long)`: `RhLjOrphanLeave` gets the list by Get, before the unlend. For a number that is not 0 and has no record, do not lower `sLjDepth` (the depth belongs to the old session).
- `RhHhJoin(long a, long b)` merges two records (RhLjEnter, ActiveHook). `kLjSkip` becomes `const long -1`. ActiveHook's loop goes to a helper.
- CloudedRhGateSlots.cs has **128** slots with this local, not 48: also 64 `RhSLjn` and 16 `RhSLj`. Change all.
- `tools/selftest/rhhousehold/run.ts` pins the text `List<RhHhLent> l = ...` at lines 239-311 and in the mutant rows at 371-442: update both.
- Run the `hookbodies` selftest: bodies released in v0.3.5 may need a frozen `_v035` copy (LeaveHook has an allow line).
- Checker first: make `isOrigName` (tools/waiting-hook-locals.ts line 64) also accept `O`, and record that the slots fail before the slot change and pass after it.

Not checked: whether a Sim task that is destroyed while asleep runs its `finally`. If it does not, the stand-in stays for that session (same as before this work); the id written at the save stays right with the guard above.

## Next steps
Step 1's "check first" is settled above. After step 1, the 24 other findings, the allow lines and the selftest-all notice (steps 2 to 4) are still open.
1. One shared fix for all RhHhLent hooks: `RhHhLend`, `RhGate`, `RhHhLendPeers`, `RhHhPsLend`, `RhLjEnter` return a SaveHold number (`long`, 0 = nothing lent), `RhHhUnlend` / `RhLjExit` take it, Get then Drop. Callers change only `List<RhHhLent> l` to `long l`. Special cases: `kLjSkip` needs its own number (such as -1); `RhLjEnter` and `ActiveHook` merge two lists; move ActiveHook's loop to a helper so its enumerator leaves the frame.
   Check first: SaveHold clears everything at 4096 records and at world quit/load. A lost record here means the stand-in location is not taken back, which is more than the "EA fallback" SaveHold.cs assumes.
2. Remove the fixed RhHh lines from known-offenders.txt; regenerate the 18 sleep-free allow lines with `--emit-allow` and drop the 10 stale ones.
3. Settle the "probably" and UNDECIDED rows by reading the task types, then fix or allow with that proof.
4. selftest-all: a deferred run prints only a count (`timing: deferred N TIMING checks`, line 1073). Print waitinglocals by name there, and make run.ts say clearly when the reference assemblies are missing.
5. Run waitinglocals and the rabbit hole selftests. Mutation rows are waived to 12-25.
