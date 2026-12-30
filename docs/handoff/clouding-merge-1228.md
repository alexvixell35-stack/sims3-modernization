# clouding-merge-1228 handoff (2026-12-28)

Worktree C:\ts3wt\clouding-merge-1228, branch merge/clouding-release-1228, base fcc0bc3a8 (step 4).
game-copy is a junction: remove only with tools/worktree-clean.ts. Not pushed. No builds, registrations, pins, game run, gate or full selftest.

## Done
1. 6b2fe43b9 Save As keeps the old save (c6cb63bdf). Clean merge. saveguard, savebarrier, saveaudit, compaction: exit 0.
2. 69efa2210 A, no lot saved empty (289364a25). Conflict: docs/index.md only (both lines kept; a leftover diff3 marker
   is removed in the handoff commit). saveguard, savebarrier, savecomplete, rhcloud, recloud: exit 0.
- Save As and A share CloudedSaveBarrier.cs, clouded-test.h and saveguard/run.ts: hunks are disjoint, no function changed by both.
- Selftests must run with the worktree as cwd (`env -C <wt> node tools/selftest/<x>/run.ts`); savebarrier reads cwd.

## Step 3 done: B (7e84f4c08) merged
- CloudedSaveGuard.cs `SgShortReset`: HEAD's line plus `sFsAccepted.Clear()`. `SgOutForget`: HEAD's `SgKeepsOld` plus B's `sFsAccepted.Remove`.
  `SgSaveCheck` notice: B's `SgCopyLoaded` call plus HEAD's `SgSay`.
- savewrite.cpp `SwKeepCopy`: B's size-mismatch log lines plus HEAD's once-per-session size line. ts3native.cpp version: HEAD's string, famswitch1227 note added.
- saveaudit/run.ts: HEAD stubs plus `TargetGone`, `SgCopyLoaded`; savewrite pattern takes B's size-check lines and HEAD's SwLost.
- repros.json, docs/index.md: both sides kept. fix-ledger.jsonl: HEAD's bytes plus B's new lines (its copy is all CRLF).
- Added: `SgMarkBad(id, true)` in `CmiLetGo` and `FsNote` (only SgJudge clears it, on a whole loaded lot). `sFsAccepted` moved to
  CloudedSaveGuard.cs (the saveguard harness does not compile CloudedFamilySwitch.cs).
- Doubled placeholder (CloudedBorn.cs `any` path, `SgLastTry`): unchanged. An in-use placeholder stays and the page loads beside it: a double,
  no loss. Older than both lanes.
- Kept stricter: with `Separate` on, `SgOutRefuse`'s `sep` branch still ignores `sFsAccepted`, so an accepted lot's save goes to a new name
  (player not stopped, old save untouched). B wants a write into the same name after the copy: main session / Rodney decides.
- Open from B: the older-page retry (ClSourceAsk, separate-save-load-1227, needs a new op number); queues not pinned.

## Step 4 done: C, short trip wait (a6983bcaf) merged in a3c7600f7
- Conflicts: SbSweep keeps both the replaced-save notice reset and `TripWait = false`; directsave recheck shape takes C's
  longer pattern (contains SbLate); index.md and repros.json keep both (keyed merge refused the old format, text merge;
  1932 repro ids, no duplicate). Only function changed by both sides: `SbSweep` (C also changes SbRunOnce and SgRetry).

## Open point "Separate on, an accepted lot still saves under a new name": not true in this tree (static reading)
- The write's checks refuse nothing: `SgWriteJudge` sets `sSgWrite` (CloudedSaveBarrier.cs:689) and `SgOutRefuse` forces
  false (CloudedSaveGuard.cs:380). `SgKeepsOld` (:389) has no caller. The `sep` branch ignoring `sFsAccepted` has no effect.
- A save goes to "<name> - separate" only when the old save cannot be copied or the name is kept, accepted lot or not.

## Left, in this order
5. v0.3.7 master 332866d2c8 (fetched). Merge base 955fc05bd, 443 commits, 36 files on both sides. Conflicts (merge-tree):
   PLAN.md, docs/370, docs/51, docs/index.md, handoff/fvcroad-stall-1228.md (add/add), CheckLiveMap.cs, ts3native.cpp,
   ts3native.ini, repros.json, waitinglocals/waiting-hooks.txt. FvcRoad: d7e43c7a6 is not an ancestor of this branch, but the
   handoff add/add says a copy came in: keep master's version, do not double it.
SwRenew later.

- Selftests must run with the worktree as cwd. Native build + native `--clouded` selftest: see Checks below.
- registry-reservations.json: the main checkout has uncommitted lines (docs/1072 and others): take only these lanes' lines.

## Checks after step 3 (d2b63143a)
- saveguard, savebarrier, saveaudit, savecomplete, directsave, travelhold, rhcloud, recloud, cloudedmovein, playpick, movefix, switchdialog: exit 0.
- `tools/setup/build-fixes.ts`: 1.67 and EA 1.69 (`TS3_REF_DIR` as an absolute path) exit 0.
- Native `build.cmd` (converted to CRLF, then restored; run as `.\build.cmd`): output in `C:\ts3wt\cm-native.log`. Result and the
  `--clouded` selftest: see the merger's report; rerun after step 4 either way.

## Before master / before the gate (coordinator note, not done)
- `propagate.ts status` crashes on this branch's `docs/data/fix-ledger.jsonl`: about 120 older rows have no `scope` (main
  checkout's ledger is fine). Take those rows from the main checkout where they are the same rows, or make propagate.ts report
  a row without scope instead of crashing (with a self-check case).
- Merge `bugfix/night-plan-bash-limit-1228` @7a6ca4078 (local, not pushed; raises night-plan.ts's 30 s limits) before the gate.

## Checks after step 4 (06542e47d)
- exit 0: saveguard, savebarrier, saveaudit, savecomplete, directsave, travelhold (rerun after the shape fix), rhcloud, recloud,
  cloudedmovein, playpick, movefix, switchdialog. Fixes build 1.67 and EA 1.69 (refs-resolve 0 unresolved for ea169),
  native asi + selftest.exe built (C:\ts3wt\cm-nout), `selftest.exe --clouded` PASS.
- OPEN, gate will fail: householdexempt has 5 unlisted scope sites in `CloudedFamilySwitch.cs` (B's file, untouched by C).
  Review them and list them in `tools/selftest/householdexempt/sites.json`.

## Part 4 done (2026-12-28)
- e66969fb7 householdexempt: the 5 CloudedFamilySwitch.cs sites listed as `read`, no exemption; exit 0 (136/136 mutants).
  FsPlaceOne gives a body only to a member who has none (player's own switch); an exemption would block the switch.
  The file header "No Sim or save data is touched here" predates that placement.
- 8a8a052b6 merged bugfix/night-plan-bash-limit-1228 @7a6ca4078.
- propagate.ts: 124 scopeless rows are clouding-line triage rows (already in merge base 955fc05bd), never had a scope.
  9 of them carry a commit and are never propagated; add a scope by hand if one should be. `status` rc 0, self-test ok
  (takes over 3 min here, `status` longer).
- playpick, switchdialog, cloudedhousehold, saveguard, movefix, skip-fixed self-test: exit 0.
- Left at the end of part 4: step 5 (master, done in part 5 below), then gate.

## Part 5 done (2026-12-28): master 332866d2c8 merged
- 6f5d03253 merge. PLAN.md, docs/index.md, docs/370, waiting-hooks.txt: both sides. docs/51: both, identical ## 883 not doubled.
  fvcroad handoff: master's copy; FarWalk and the other FvcRoad files equal master. repros.json: master's bytes plus this
  line's 12 jobs. CheckLiveMap: this line's cloudedborn row plus cleanupwasher. Version 0.36.378-clrel1228. Ini: one comment
  on [Clouded], key values unchanged.
- Op 20: no renumber. separate-save-load-1227 (ClSourceAsk) is not in this line or master, and its op 20 is in the Mark
  dispatch (ClMarkImpl); the lost-save ops 20 and 21 here are in the Carry dispatch (ClCarryImpl). Different spaces.
- 44c915d96 CloudedFamilySwitch.cs header corrected.
- Checks: fixes build 1.67 and EA 1.69 rc 0, refs-resolve 0 unresolved for both (build-fixes.ts always checks against the
  1.67 assemblies; EA was rechecked with `refs-resolve-check.ts --game game-copy/assemblies-ea169 game-copy/simler90/ref`).
  Native asi and selftest.exe (C:\ts3wt\cm-nb.cmd, /W4 /WX), `--clouded` PASS. Exit 0: saveguard, savebarrier,
  saveaudit, savecomplete, directsave, travelhold, rhcloud, recloud, cloudedmovein, playpick, movefix, switchdialog,
  householdexempt, cloudedhousehold, skip-fixed --self-test, propagate status.
- `registry.ts check`: 37 problems (old range overlaps, triple 9688-9696, unreserved 9232/12200/14530/27290); none names a
  reservation added only by this line. fix-ledger.jsonl: 11 duplicate lines (same count before the merge).

## Still to merge
6b, the trip hold port (part 6) and the freeze parts, each after its gate or review (part 8).

For the Alienware's Steam queues (ancestry checked at 44c915d96):
| Commits | State | Where / conflicts |
|---|---|---|
| ed89169b53 (saveguard-keepout) | in | |
| fd47ffc544, fa52682e3c, 4583ce7a01 (move into a clouded home) | in | |
| trip hold c1e236c1a4..8b70368b62 (22 commits, none here under another sha by `git cherry`) | NOT in | bugfix/clouding-traveler-hold-1227, dev/bugfix/trip-return-hold-1228. Conflicts: PLAN.md, CloudedBorn.cs, CloudedSaveGuard.cs, CloudedSaveGuardCore.cs, CloudedTravelHold.cs, selftest saveaudit, savebarrier, saveguard (SaveGuardTest.cs), travelhold |
| a9636bed9 (queue.ts fail-fast on harness close) | NOT in | bugfix/fp-save-flush-1227; no conflict alone. Comes with the next master (Alienware lands it) |
| quitsimreset | NOT in | after its gate; no branch or commit of that name in this clone |

bugfix/trip-return-hold-1228 (tip 1ccb825d2) has 26 commits after 8b70368b62 (trip return hold); not asked for, not checked.

## Part 6 (2026-12-28): a9636bed9 taken, trip hold NOT merged
- 12f2f5408 cherry-pick of a9636bed9 (queue.ts only), no conflict.
- Trip hold: merge tried and aborted. Candidate is bd60cac91 (contains c1e236c1a4..8b70368b62, passed gate row triphold73,
  local `dev/bugfix/trip-return-hold-1228`). Local bugfix/trip-return-hold-1228 is at 1ccb825d2, 26 commits after 8b70368b62;
  past bd60cac91 the only mod code is 0d5fe2263 (saveguard-fail test aid), so the hold needs none of them.
- Why aborted: the incoming side holds a trip or move (stuck lot, proven loss, throwing check, lot without scripts) with up
  to several rounds of waiting. This line's 6d16d83d3 (later, "never stop the player") warns and lets it go; only the parked
  urn check had held, and no longer does. The standing rule keeps this line's behaviour, so the hold cannot be merged as is.
- Left as a lane, not a merge: port onto this line's go-ahead code the Traveler coverage (CloudedTravelHoldTraveler.cs,
  kCloudedTravelHoldTraveler), sThHomeHolding quit flag clear, c9c838037 (task carries whose trip), 98a22ce50 (second hold),
  the Written mark and the loss and no-script texts reworded as warnings. Drop the refusals and their mutants.
- Conflicts seen: PLAN.md, docs/index.md, CloudedBorn/SaveGuard/SaveGuardCore/TravelHold.cs, saveaudit, savebarrier,
  saveguard, travelhold. FvcRoad files (d7e43c7a6) merged with no change to this line.
- Checks at 12f2f5408: fixes build 1.67 and EA 1.69 rc 0; refs-resolve 1.67 all 0, EA 0 unresolved and 1 by-name lookup of a
  missing member (mods/ts3agent ForceWitchWandsHandlers.cs:151, JellyBeanBush.Singleton, agent source, not from this step).
  Native build and `selftest.exe --clouded` PASS. Exit 0: saveaudit, savebarrier, saveguard, travelhold, savecomplete,
  directsave, rhcloud, recloud, cloudedmovein, playpick, movefix, switchdialog. No selftest-all, gate, game run or push.

## Part 7 (2026-12-28): step 6a merged (not pushed; its gate was still in line)

- 1666134c9 0756ea8e0 (lot repair), then f20284ea9 (retry counting). Conflicts: PLAN.md, docs/index.md, docs/registry.md (9998;
  next free 9999), SgShortReset (all clears kept), SaveGuardTest.cs, ts3native version note; repros.json = this line's bytes plus
  the lane's two jobs. registry-reservations.json: fixes-9998, doc-1074. householdexempt: SgRepairGate listed as `exempt`.
- Checks: fixes build 1.67 (build/steam167) and EA 1.69 (build/ea169) rc 0; unresolved 0 on both (EA: the known agent by-name
  lookup, ForceWitchWandsHandlers.cs:151, makes the check exit 1). Native and `selftest.exe --clouded` PASS. saveguard, savebarrier,
  saveaudit, directsave, recloud, rhcloud, travelhold, savecomplete, cloudedmovein, playpick, movefix, switchdialog,
  cloudedhousehold, householdexempt exit 0.
- Not done: selftest-all, gate, mutants (lane lists in lot-repair-page-1228.md), game run, push, builds of this head (builds.json
  rows are the lane's, from 53a4a456, without the retry fix).
- To merge after part 7: see part 8.

## Part 8 (2026-12-28): SwRenew, read error, own interactions merged (not pushed)
- SwRenew c93455b9e (contains d5f89c8d6; gate note on c93455b9e). PLAN.md, docs/index.md, repros.json: both sides.
- Read error 23c259dcf (offloadread1228). PLAN.md: both sides. ts3native version string stays this line's, note added.
- Own interactions df16db9f1. PLAN.md, docs/index.md, docs/51: both sides. save-own jobs moved above the sweep block.
  Every save write path in CloudedSaveBarrier.cs (normal and CnCopy) goes through `ea`, so through SoOut/SoBack.
- Checks: fixes build 1.67 (build/steam167) and EA 1.69 (build/ea169) rc 0; refs-resolve on both: 0 unresolved, exit 1 for the
  one known agent lookup (ForceWitchWandsHandlers.cs:151, mods/ts3agent unchanged here). Native asi + selftest.exe (/W4 /WX),
  `--clouded` PASS (C:\ts3wt\cm-nout). Selftests exit 0: saveown, clearnpc, nativegate, savebarrier, saveaudit, saveguard,
  householdexempt; builds.ts and hold.ts --self-check and dry runs of queues save-own-1228-ea, swrenew-boot-1228-master-ea exit 0.
- Not done: selftest-all, gate, mutants, game run, push, builds.json rows for this head (the lanes' rows are from their own
  heads), agent build.
- To merge: 6b, trip hold port, freeze parts.

## Part 9 (2026-12-28): SaveRun frames and SafeSpot save fix merged (not pushed)
- 7eef8581d SaveRun frames 64374c362 (docs/index.md: both sides).
- 464f7afa5 SafeSpot save 98b2edfac. PLAN.md, waiting-hooks.txt: both sides. known-offenders.txt: 3-way line set. repros.json:
  merge driver refused the keyed merge (reformatted base), text merge checked by job id equal to the keyed result; the new
  job moved above the `sweep-*` block.
- 93f02764d fixes that the text merge broke (464f7afa5 alone does not compile): RoutableHook releases sRoutableDepth;
  RoutableHook_v036 keeps the released body (sInRoutableCheck has a setter again, calls RoutableOrig; the live hook calls
  EaCheck). New, not in either lane: BEp4DsHook.RouteHook_v036 (released body kept, the lane changed the live one) and its
  waitinglocals allow line. The proof in that line reuses docs/51 I-881-1 and is not separately reviewed.
- Test fixes (commit after this text): saveguard model got a SaveSleep stub, travelhold shape regex follows SaveRun.Hold/Back.
- Both write paths (normal SgKeepWrite chain and CnCopy) take `ea`, so `raw` (SoOut/SoBack); the SafeSpot fix sits in the
  stack write inside EA's save and in SpotEdgeMemo frames, so both pass through it (checked by reading).
- Checks: fixes build 1.67 (build/steam167) and EA 1.69 (build/ea169) rc 0; refs-resolve 0 unresolved, EA exit 1 for the known
  ForceWitchWandsHandlers.cs:151 lookup. No native change, so no asi/selftest.exe build. Exit 0: bornensure, saveown,
  savebarrier, saveaudit, saveguard, householdexempt, travelhold, waitinglocals, hookbodies, unseenfb,
  houseboatgangwayrescue, clearnpc, directsave.
- Not done: selftest-all, gate, mutants, game run, push, builds.json rows for this head.
- To merge: 6a change (14ff6b8c9), 6b, trip hold port, kept bodies, freeze parts.

## Part 10 (2026-12-28): kept v0.3.7 bodies merged (not pushed)
- 90c8cf43d keep-v037-bodies-1228 4f97e8191 (PLAN.md, docs/index.md: both sides).
- 7d65f3255: hookbodies found two more changed bodies, both kept as released instead of accepted: RoutableHook_v037 (v0.3.7),
  WriteHook_v037 (v0.3.6 and v0.3.7). No new hookbodies acceptance line. oldframes: CbTask.Simulate lines for all three
  releases (SaveRun Sleep to SaveSleep; plain Task, never written); unused AsyncKindStart@v0.3.5 line removed.
- Commit after this text: WriteHook_v037 listed in waitinglocals known-offenders.txt beside WriteHook (same frame);
  householdexempt sites.json has a second MoveOutOrig site (kept MoveOutHook_v037).
- Review of BEp4DsHook.RouteHook_v036: body equal to v0.3.6 and v0.3.7 (their class is identical), so it covers both. Allow line
  matches the code (rd is assigned only after the loop; the live hook builds it in DsPoolRoute). Its "refused at save" part
  rests on docs/51 I-881-1 (read in code, not run).
- hookbodies and oldframes PASS for v0.3.5, v0.3.6, v0.3.7. saveaudit, waitinglocals, lifestagefix, householdexempt exit 0.
  ts3fixes built: build/steam167, build/ea169 rc 0. build-fixes checks refs against 1.67 also for the EA build; run by hand
  with --game game-copy/assemblies-ea169: 0 unresolved, exit 1 for the known ForceWitchWandsHandlers.cs:151 lookup.
- Not done: selftest-all, gate, mutants, game run, push, builds.json rows, native build (no native change).
- To merge: 6a change (14ff6b8c9), 6b, trip hold port, replay fix, route-frames, freeze parts.

## Part 11 (2026-12-28): replay fix merged (not pushed)
- 48c4d894f merges 4194e84b3 (refslost-after-replay-1228). No conflict. Changed-line sets equal those of each parent in all 9
  files, so SaveRun frames, own interactions, SafeSpot and `_v037` bodies are unchanged. PLAN.md 6121 lines, docs/index.md 1317,
  ledger 664 (ours + the source's one line each). Registry not touched by the source.
- ae6e360ee (pedestal View put back, `RcPedestalView`, kCloudedPedestalView) is not in HEAD or in 4194e84b3 and none of its code
  is present. It stays on bugfix/recloud-pedestal-view-1226 and bugfix/pedestal-repro-1227: do not merge those as they are.
- ts3fixes built from 48c4d894f: build/steam167/ts3fixes.package sha256 08c01d8f0049ba51, build/ea169 2eff9ae74aa5d3f7.
  TS3_BUILD_DIR must be an absolute path (relative: CS0006). refs-resolve 1.67: 0 unresolved; 1.69: 0 unresolved, exit 1 for the
  known agent lookup ForceWitchWandsHandlers.cs:151.
- Exit 0, one at a time: saveaudit, saveguard, hookbodies, oldframes, waitinglocals, householdexempt, cloudinggates.
- 6b (1e51d0501) `git merge-tree` conflicts, nothing merged: PLAN.md, docs/index.md, native/ts3native/{clouded-offload.inl,
  clouded-test.h, clouded.cpp, ts3native.cpp}, tools/harness/page-files.ts, tools/harness/repros.json (keyed merge driver
  refuses the reformatted base).
- Not done: selftest-all, gate, mutants, game run, push, builds.json rows, native build (no native change).
- To merge: 6a change (14ff6b8c9), 6b, trip hold port, route-frames, freeze parts.

## Part 12 (2026-12-28): route plan groups A, B, C merged (not pushed)
- **Release condition:** the rule review of group C is PASS only if the D3 fix 7f9c0f705 (SwfPlan holds SwfState over a
  wait, `StandWait.cs`) ships in the same release. D3 is under review and is the next route merge.
- 47545ad46 merges 57a3e0c25 (groups A, C), c8da9938b the review doc fixes, 5a8be2711 merges 5b295e701 (group B and the
  restart-once lines; 57a3e0c25 branched before them). 4ecb8de3d and the d*/e branches are not merged.
- Conflicts: docs and allow lists keep both sides; `known-offenders.txt` keeps ours without `SafeSpot`/`BplSpot` (fixed by
  group B); `FewerPlans.cs` keeps ours (`RoutableHook_v037` stays); `waitinglocals/run.ts` strict list covers A and B, one
  EaCheck block.
- ts3fixes at 5a8be2711: build/steam167 sha256 e6a03afc56ade6b7, build/ea169 c1e4342d75f7a5de.
- Exit 0: saveaudit, saveguard, hookbodies, waitinglocals, householdexempt, cloudinggates, standwait, standwaitlocked,
  standwaitnodest, standwaitsocial, dancefloorlistdiag, rabbitholedirect, rabbitholedoor, rhhousehold.
- **OPEN, oldframes rc 1:** 3 rows (v0.3.5, v0.3.6, v0.3.7): the released lambda inside `FarthestHook` now resumes in the
  lambda of `FarthestSorted` (group B moved the sorted path there, 76437a375). Only the method name differs (no locals,
  stack or callee difference); the path runs only with `farthestsorted` ON (default off). No allow line added: needs review.
- Not done: selftest-all, gate, mutants, game run, push, builds.json rows.
- To merge: D3 (7f9c0f705), 6a change (14ff6b8c9), 6b, trip hold port, freeze parts.

## Part 13 (2026-12-28): route plan groups D3, D4, D1, E merged (not pushed)
- Merges: b5b7afa68 (D3 7630b6f42), 3122f0eb1 (D4 94b036363), 2f11cfeab (D1 3e7e32a07), 171e8bd7a (E 4045474b7).
- Conflicts: PLAN.md and hookbodies allow lines keep both sides; `waitinglocals/run.ts` strict list is the union (nested types
  with `+`, filter `'Ts3Fixes.Fixes' + n`). `FarthestHook_v036` equals the released body of v0.3.5 to v0.3.7; `FarthestSorted`
  is gone. `MbRunHook::RunHook` off known-offenders. `FewerPlans.cs` did not conflict.
- PLAN, docs/51 and ledger rows for D3 added. E's unused `Fixes.LiveMeta@v0.3.5` oldframes line deleted (not rerun after);
  `AsyncKindStart` was not reported unused.
- ts3fixes from 171e8bd7a: build/steam167 sha256 6fabfa1f92f3cd8f, build/ea169 f7da09d5a9d57c43. refs-resolve 0 unresolved
  for both, EA checked against assemblies-ea169 (exit 0 this run).
- Exit 0: waitinglocals, saveaudit, saveguard, householdexempt, cloudinggates, blockeduse, unstuck, lineswitch, linestale,
  standwait, standwaitlocked, facilityplan, makebedboth, fireclip, autlive, autqueue, savehold.
- **OPEN, hookbodies rc 1:** 6 methods differ from v0.3.6 and v0.3.7 with no kept body and no allow line for those tags:
  `LswExitHook.ExitHook`, `MbRunHook.RunHook`, `PeBreakHook.RunHook` (allow lines are `@v0.3.5` only),
  `BuRouteHook.UseStart`, `UnStart`, `UnEnd` (no lines). Next: add `@v0.3.6`/`@v0.3.7` lines if the accepted
  one-restart-at-load covers them (check the three BuRouteHook ones first), or keep the released bodies.
- **OPEN, oldframes rc 1:** `Fixes.LswFind` on v0.3.5, v0.3.6, v0.3.7: the released frame calls `LswFind` where the new body
  calls `SituWatchCore.Decide` (D3 changed the LswFind parameters; can sleep: yes). Needs review: keep the released
  overloads or show the frame cannot be saved.
- D2 (59b1a50e8) passed review but is NOT merged (context limit). When merging: its bare strict names are methods of Fixes
  (prefix `::`), `RouteBackoffHook::*` gets `+`, add `'::RdNearPlaces'`; also run reachassist, reachuse, socialreach,
  viewlenient, travelhold.
- Not done: selftest-all, gate, mutants, game run, push, builds.json rows, native build (no native change).
- To merge: D2, 6a change (14ff6b8c9), 6b, trip hold port, freeze parts.

## Part 14 (2026-12-28): the two OPEN failures of part 13 settled (allow lines only, no code change)
- hookbodies (`LswExitHook.ExitHook`, `MbRunHook.RunHook`, `PeBreakHook.RunHook`, `BuRouteHook.UseStart` / `UnStart` / `UnEnd`):
  lines for v0.3.6 and v0.3.7. A released frame is either never saved (it holds a non-null class of ours, docs/51 I-881-1) or
  its checksum matches no method on this build (oldframes compare: "dropped" for every released version), so the task restarts
  once. The new bodies save normally, so the restart does not repeat [inferred, not run].
- oldframes (`Fixes.LswFind`, the overload with a `Type kind` and no `otherRoomOnly`): its checksum equals
  `SituWatchCore.Decide`, so a saved frame WOULD resume in the wrong method. It cannot be saved: its `LswWait` parameter is
  non-null at every released call site and the writer refuses such a task [verified in code (I-881-1), not run].
  If I-881-1 is ever disproven, this line must go.
- The other two `LswFind` overloads are dropped by checksum. No overload with the released signature was kept.
- The `LiveMeta@v0.3.5` line removed in part 13 is now covered by a rerun: oldframes 0 FAIL, 0 unused on v0.3.5 to v0.3.7.
- Passed: hookbodies, oldframes, waitinglocals, cloudinggates. No rebuild (part 13 packages stand). D2 still not merged.

## Part 15 (2026-12-28): D2, trip port, marker fix merged (not pushed)
- Merges: 2efdaa354 (D2 59b1a50e8), 34fec9166 (trip port ecc80b451), then the marker merge (b6375212d).
- Trip port: `saveaudit` and `savebarrier` run.ts also conflicted; their stubs and the travelhold stub follow the int
  `SaveRun.Hold`/`Yield`/`Back` form. savebarrier accepts the `no save run to yield` wait.
- Recloud commit slice doc is 12391 (was 12387).
- **OPEN, oldframes rc 1 since D2 (9 rows, v0.3.5 to v0.3.7, no allow line added, needs review):**
  `Fixes.RuNearPlan` (delegate `RuStandAt test` became `long test`); the released `RaNear` lambda (checksum now equals the
  `FcTick` lambda); the released `SrNearPlan` lambda (equals the `SrTestHold` lambda).
  What an old saved frame would do if it existed: resume inside that other method. [inferred from source] It cannot exist:
  both lambdas have a display class of ours as `this`; every released caller of `RuNearPlan` (RaNear, SrNearPlan, RuPlace,
  VlPlace, the view diag) holds a class of ours or a closure of ours in its frame, so the writer refuses the whole task
  (docs/51 I-881-1). Not run. If accepted: allow lines in `tools/selftest/oldframes/allow.txt` as in part 14.
- `fix-repro-check.ts` prints (tail only read; not checked whether older than this merge): `clouded-lot-repair-older-sv`
  and `clouded-lot-repair-trip-sv` regexCases not a mustMatch; `saveown` missing from PatchHandlers `names`.
- Not done: final ts3fixes/ts3agent build and refs-resolve (context limit); oldframes and hookbodies rerun on the final
  head; sweep self-check; repin of queues `recloud-marker-last-1228-ea` and `trip-hold-port-1228`; selftest-all, gate,
  push. Not merged on purpose: 6a write side, 6a load side, save-keep-old.

## Part 16 (2026-12-28): savedstacks refuses reused checksums (not pushed)
- Done: 0278b2a05 (`SsSumTable.Refused`, docs/242), 801620e78 (oldframes reads it; LswFind allow lines removed), dry-run
  speed-up (e96bdadad, d2f4f38dd, f7817eedc), cd0ba672a (lot-repair regexCases, saveown names and coverage).
- Passed: ssremap; oldframes 0 FAIL, 0 unused on v0.3.5 to v0.3.7 (both at 801620e78).
- Open: step 5 (ts3native/ts3fixes/ts3agent builds 1.67 and EA 1.69, refs-resolve, hookbodies, waitinglocals, sweep
  self-check); nothing built since the change. `fix-repro-check` still FAILs 6 rows outside the brief:
  `family-switch-picker-{loads,yes}-sv` (`{{objs}}` regexCases, 4 rows), `clouded-movein-go{,-out}-sv` (2 rows).

## Part 17 (2026-12-28): fix-repro-check green, compile checks of the merged source (not pushed)
- 68e94893f, repros.json only, fix-repro-check.ts untouched, no allow line:
  `clouded-movein-go{,-out}-sv` had a play-pick regexCases key that no step of the row checks (so since 9d0a7fd92; removed,
  no step changed); `family-switch-picker-{loads,yes}-sv` had `\b` after the unsubstituted `{{objs}}`, which its own cases
  cannot satisfy (now `(?!\d)`, same result after substitution).
- Compile checks at 68e94893f, no builds.json rows, nothing published. ts3fixes and ts3agent: rc 0 for Steam 1.67
  (`build/steam167`, sha256 c40a11dba4a23191 / 22b472eb25dbdbf8) and EA 1.69 (`build/ea169`, a54f36cb44024929 /
  afadfc21d2a7ab42). ts3native (one binary for both): build.cmd rc 0, selftest ok, 2ea505f8a25770b7 (`build/um1228/native`).
- refs-resolve on both versions: 0 unresolved, exit 1 for one by-name lookup, `ForceWitchWandsHandlers.cs:151` (`Singleton`
  read by reflection from `sWwdEat`, reported against JellyBeanBush; test-only agent code, same line in v0.3.7).
- Passed: refs-resolve self-check, hookbodies (v0.3.7: 0 changed), waitinglocals (120 known, 179 allowed), ssremap,
  oldframes (v0.3.5 to v0.3.7: 0 FAIL, 0 unused), fix-repro-check (2147 switches, 374 exempt), self-checks of the five
  `tools/harness/*sweep*.ts`.
- Open: the two movein-go and two family-switch repros never ran in game; selftest-all, gate, push; the three save lanes;
  repin of queues `recloud-marker-last-1228-ea` and `trip-hold-port-1228`; release build.

## Part 18 (2026-12-28): lot visitors merged, checks green (not pushed)
- 9f6cd9a14 merges 65a8bec6a (contains 860a9669f0 and the EA build row and queue). `cloudedvisitorcount` stays at its
  shipped default. Far events / NPC party lane not merged. Doc 12387 is now only the visitor counter; recloud commit slice
  stays 12391 (part 15), one stale PLAN link repointed. Ledger 882 placed before 883.
- Fix commit (both faults were already in 714dbb0b0): `sWwdEat` split so refs-resolve sees the nested type
  (`EatJellyBeanAutonomously.Singleton`; the member is not missing); three `CloudedIdentity.cs` pins in householdexempt
  updated for the sliced walk (615edf7ca). Household exemption unchanged: `Recheck(player, hasBody)` keeps player Sims.
- Agent plugin refs check needs the loader DLL and only the agent source, from a folder holding just Ts3Agent.dll:
  `refs-resolve-check.ts <dir>/Ts3AgentPlugin.dll --src mods/ts3agent/src --game <assemblies> <folder>`.
- Pass, 1.67 and 1.69: compile mod and agent; refs-resolve (0 findings, mod and plugin). Pass: householdexempt,
  recloudtrigger, namedwarphold, visitorcount, waitinglocals, hookbodies, ssremap, oldframes.
- Not done: push, gate, selftest-all, game run, builds.json rows. No `game-copy/simler90/ref` in this worktree, so
  refs-resolve ran against the game assemblies only.

## Part 19 (2026-12-28): oldframes release bases merged (not pushed)
- b93ee18eb merges bugfix/oldframes-bases-1228 @ecbfdeb15 (no conflicts). 9ebfdb2f2: oldframes also reports a refused
  method with no matched Patch call when its name ends in `Hook` or appears as a string or `nameof` in the fixes source.
  Plain methods (CallCensusWorldLoad, ApplyEpBatch5b, RuNearPlan, SituWatchCore.Decide) keep their own saved name.
- Pass on the merged head: oldframes (v0.3.5 to v0.3.7 and the older landings, 0 FAIL, 0 unused lines), ssremap,
  savedlanding, hookbodies, waitinglocals; ts3fixes builds 1.67 (`build/steam167`, a53dca84349463d5) and EA 1.69
  (`build/ea169`, b0d3d0bcdaf4f25a). The six `// mutant:` strings in oldframes/run.ts are present in the code.
- Not run: mutants (the scope guard reads the session cwd's branch, `test/ea-verify-v033-m1203`, and refused); agent and
  native builds (untouched by this lane); refs-resolve; push, gate, selftest-all, game.

## Part 20 (2026-12-28): four lanes merged, checks OPEN (not pushed)
- e864c592c merges 2c46926e0 (asi edition guard). 021dfaeb3 merges 5a76cb76a (EA selftest per-build addresses; one
  conflict, PLAN.md, both sides kept). dded810cd merges e763df52e (far recover body). a26c49a08 merges 9e9013947
  (resort staff; only this sha, its branch gets more commits later). builds.json and fix-ledger.jsonl parse.
- Open, not run (quiet window for a freeze measurement), run one after another: selftests unloaddesim and desimrefs
  (both red on 26a98e8d4, must be green now), resortstaff, householdexempt (limit up to 300 s), refs-resolve-check,
  fix-repro-check, one compile for 1.67 and 1.69.
- Known gaps, not to fix here: resort staff has no householdexempt result on its lane (timeout at 80 s), no proof job,
  no game run (docs/handoff/resort-staff-1228.md).
- Not run: push, gate, selftest-all, mutants, builds.ts, game run, native selftest.

## Part 21 (2026-12-28): lot repair + lot copy (d46c610b3) and resort staff (f7a9ddb73) merged (not pushed, NOT compiled)

- Fallback head if the joined build goes red: `376c6fdfe` (before both merges).
- d46c610b3: union in PLAN.md, docs/index.md, docs/51 (I-1074-3/4 rows before the release sections); `SgShortReset` clears both sides' sets;
  Save As copy of the loaded save and the restored-whole notice both kept; worker page read keeps the full-read rule and the locked-file rule;
  `ClPruneRun` is the lot repair form (`ClNamedRows`) plus the release's kept-marked log; repros.json = release + 4 new ids.
- `TS3NATIVE_VERSION` stays `0.36.378-clrel1228` (queue read-backs): the source differs from the 376c6fdfe build under the same string.
- The save join is merged later: its `CloudedSaveGuard.cs` lines 1183-1218 (`SgNewNameFollows(kind)` over `RefuseAllowed(kind)`, native
  set-aside after the write) win over the lines here (docs/handoff/lot-repair-followup4-merge-1228.md).
- After r3: build ts3native + selftest.exe, `selftest.exe --clouded` then full native (p5b-test.h:455 is a timing assert), build ts3fixes,
  saveaudit + saveguard selftests, `selftest-all --full` with TIMING, mutants (3 orphan sweep ones never run), gate-check.
- f7a9ddb73 (resort staff proof repros + queue `resort-staff-1228-ea.json`, not compiled, not run): merged; only conflict repros.json (4 new ids added).
- Read-only check (inferred, context limit): auto re-cloud (`cloudedrecloudauto`) holds a lot for any instantiated Sim on it (`RtNpcHold`,
  CloudedRecloudTrigger.cs:436-469); born / second-mark / save-all paths go through `UdAction` + `UnloadDesimCore.Classify`
  (UnloadDesimCore.cs:91-98), where a non-household, not "odd" Sim is faded (unseen) or walked off (seen) and does not keep the lot.

## Game-started ops hold for Sims (2026-12-28, after b430e19bb, NOT compiled or run)

Fault [verified, read]: only the auto trigger asked `RtNpcHold`; second mark and save-all (both default on) faded or walked off
non-household Sims, and a Sim without a home is not returned (`DrReturnable`). Now `RecloudCore.GameOp` (shell `RtGameOp`, also behind
`KoOurs`) covers trigger, second mark and save-all. A lot the two queues find held answers `(stays)`: save-all counts it refused and goes
on, the second mark drops it from its feed, the auto trigger takes it later. A check that ran out of time still says `(retry)`.

Player actions: none found that reaches these two ops to force a lot out. Harness steps (`recloud:`) are told apart by the three ids
and keep their behaviour.

Not covered, same `ClearArea` path, not in the predicate (decide): `UnloadDesim.cs:470` (home re-cloud for a gone Sim going home),
`CloudedStoneRecloud.cs:218` (grave lots), `CloudedHouseboatsLive.cs:132` (houseboat unit feed), `CloudedTeleportGate.cs:285`.
`RtNpcHold`'s `StaysInside` stays trigger-only, so a hidden rabbit-hole Sim holds a second-mark or save-all lot (conservative).

Checks, in this order, after the freeze timing window: build ts3fixes; `tools/selftest/recloud`, `recloudtrigger`, `unloaddesim`,
`namedwarphold`, `householdexempt`; then `selftest-all` (mutants at the fold).

Game job (to write as a queue, correctness, Apex + bridge, harness save): one NPC home for the second mark and one for save-all. Put on
each, in turn, (a) a non-household NPC visitor, (b) a homeless Sim (service Sim or stray), (c) a Sim sent routing to the lot.
Run the second mark (world load, born-clouded) and save-all (save the game).
- Fixed arm expects: Sim body still there; no `clouded-desim: fade sim=<it>` and no `recloud route-fade` line; `clouded-savecomplete:
  stays in lot=0x..: ...(stays)` or `born-second-pass recloud lot=0x.. answer ...(stays)`; one such line per lot, no rerun; the save
  completes; after the Sim is moved away the auto trigger logs `recloud out lot=`.
- Control arm (build of b430e19bb): for (a), (b), (c) the fade or route-fade line appears. Without it the job is HOLLOW.

Born-scan arm (no code change, proves the line above; default switches): on a born-clouded NPC home put (b) and a visitor who
lives elsewhere, then load the world. Expect both bodies still there, the lot paged in, and no `clouded-desim: fade sim=` or
`walkoff sim=` line for them. No control build: this is unchanged behaviour.

### Stone and houseboat feeds added to the Sim hold (2026-12-28, NOT compiled or run)

All `ClearArea` callers [verified, read]:
- `CloudedRecloud.cs` `RcOut` (the re-cloud op): auto trigger, second mark, save-all held before; now also the stone feed
  (`StRcTry`, `cloudedrecloud` + keep-stone + pin, on) and the docked-houseboat feed (`HlStep`, `cloudedrecloudunits` +
  houseboats), through `RtFeedOp` inside `RtGameOp`. A held stone lot gets no retry and, as the auto trigger never picks the
  stone lot, stays whole for that load [inferred]. A held unit port pages the houseboat lot back in (`UnitKeepsHalf` sees no
  retry), so nothing is left half done.
- `UnloadDesim.cs` `UdHomeCheck` (`cloudedborn desimhome`) and `CloudedTeleportGate.cs` `tpgate: unloading`: harness steps only,
  no change. No player travel or teleport goes through them.
- `UnloadDesim.cs` `UdLive` (born scan, `CloudedBorn.cs` line 2782, and `HbLive`/`HbMember` for houseboat units): needs no hold
  [verified, read; replaces the earlier "no hold, NOT fixed" line, which was wrong]. It calls `ClearArea(clouded=true)`, and
  with `clouddesimreturn` on (default) `if (clouded && touch.Count > 0 && DrOn())` returns false before the hand-off loop. No
  Sim is faded or walked off, whatever its home; the lot pages in with the Sim. At world load the mark
  (`HbMember(live=false)`, `DesimClear`) calls no `ClearArea`. Only with `clouddesimreturn` switched off can this path take a
  body, including one of a Sim without a home that nothing returns.
- Other fades that do not start a lot clouding, unchanged: `CloudedFrozenPageOut.cs` user fade (inside `RcOut`, after the hold),
  `CloudedHousehold.cs` `npccar` (NPC of an already clouded home), `CloudedIdentityUrn.cs` urn ghost, `UnloadDesim.cs` walk end.

Checks: as listed above (build, then `recloudtrigger` has 2 new shape rows and 3 new mutants). Add to the game job: a stone lot and
a docked NPC houseboat, each with (a), (b), (c); expect `stonercl:` / `live feed port=` answers ending `(stays)`, no fade line,
boat still docked and both unit lots in. Control arm as above.

## Part 22 (2026-12-28): first compile and first tests of the release head (not pushed)
- Commits: 553ae4618 (ts3native 0.36.379-clrel1228), b715281a5 (cherry-pick 17601684e), 856b203a5 (cherry-pick 3b1bf73db),
  8b4e7dfab (recloud test compile clash and off-by-one depth check), d6971cf89 (householdexempt pins).
- PASS: ts3native + selftest.exe (`native/ts3native/out-r379`, full selftest), `--clouded`; ts3fixes 1.67 (`build/steam167`,
  sha256 0d56852a6165e037) and EA 1.69 (`build/ea169`, bb9377184a5d3023); selftests saveaudit, saveguard, recloudtrigger,
  unloaddesim, namedwarphold, resortstaff, keepkinds, desimrefs, cloudedindex, cloudedini, rhcloud, resortworkermotive,
  householdexempt (mutations 136/136).
- recloud: full run rc 0 (383 checks, mutations none survived, 6 min).
- Not run: refs-resolve (`tools/static/refs-resolve-check.ts`, both versions), selftest-all, mutants of the other suites, gate,
  push, builds.json rows, game run. 17601684e's lane: its recloud test had the same depth-1 assert, fix it there too.
- Next agent: refs-resolve both, builds.json rows `<kind>.clouding-release-1228`, selftest-all --full (merger), gate-check, push.

## Part 23 (2026-12-28): slicing and commit-step timer picks (not pushed)
- Cherry-picked clean: 96e857212 (9312eec0a, slices every stepped re-cloud walk) and 73211c90f..faaa635c2
  (f4193dfca, 2519c13ae, 4b10e1bd8, ce171ce12, commit-step timers). Not taken: byte stamp, write probe.
- No change under native/, version stays 0.36.379-clrel1228.
- Built: native (rc 0); ts3fixes.package 1.67 sha256 03db5d39480335307ba2, EA 1.69 0f735c7f0482ba33ad0e, asi 05216b3a2683f7c6d249.
- PASS: native full selftest, --clouded; saveaudit, recloud (236/236 mutants, wiring 50/50), recloudtrigger,
  householdexempt, unloaddesim, resortstaff, cloudedindex, modguard, frozenpageout, saveguard, hookbodies, oldframes;
  refs-resolve 1.67 and EA 1.69 all 0. recloudtrigger and modguard failed first on stale source pins (re-pinned, no
  exemption touched).
- Next: builds.json rows `<kind>.clouding-release-1228`, gate papers (PLAN.md, fix-ledger, design doc with pre-mortem and
  static review), selftest-all (merger), gate-check, push.

## Part 24 (2026-12-28/29): papers committed, gate slot NOT started
- Done, one commit each: builds.json rows `ts3fixes.package.clouding-release-1228` (1.67, 03db5d39...),
  `...-ea169` (0f735c7f...), `ts3native.asi.clouding-release-1228` (05216b3a...), lineage clouding-release, commit ce171ce12;
  copies are in game-copy. PLAN.md, fix-ledger row, pre-mortem and static review (docs/242), resort-staff-1228-ea.json
  repinned (asi + fix package, gateBranch = this branch; agent and ini stay follow-up-fold-1224; the agent source changed
  since c93455b9e, so check that pin is new enough for the resortstaff repros).
- The preflight speed-up (aa097cf9a, d40f7f04b, 36188eee2) was already in; audit notes 214e1bde6 picked.
- Next: start the slot (LOGS slot-run.cjs, custom `steps`, base and gbase c93455b9e). `merge/*` forces a FULL TIMING gate:
  1) selftest-all.ts --full with TS3_SELFTEST_FULL=1 (set it in a wrapper: detach.ts children do not get the shell env;
     slot-run passes process.env to steps); 2) gate-check.ts --run-mutants-missing --branch merge/clouding-release-1228
     --base c93455b9e (about 67 core files, hours); 3) push dev before the gate (check 6 FAILs unpushed); 4) dry-runs;
  5) ts3-rule-reviewer on the final head (check 7 needs its PASS stamp; 355 files since c93455b9e); 6) gate, notes, pins.
  Chain resort-staff only after gate exit 0, `--after` the last free chain (at 23:00 log time: chain-farwalk-made0-1228
  was running), TS3_PROPAGATE=0, dry-run first.
- Not game-proven: sliced re-cloud walks, commit-step timers, the whole release set (nothing ran in game).

## Part 25 (2026-12-29): review fixes merged, not pushed, nothing run in game
- Merged, one commit each, no conflict: waitinglocals-stale-1228 @8c888bb1b (9972f866d), resort-staff-dispose-1228
  @a0188e345 (f287e5dde), save-queue-ceiling-1228 @3b1359b27 (22db31293).
- ts3fixes compile: 1.67 `build/steam167` sha256 215589f37a78ad37, EA 1.69 `build/ea169` 94b198b176d3d3d7; refs-resolve
  0 unresolved (1.69 also against assemblies-ea169). NOT registered, game-copy and resort-staff-1228-ea.json still hold
  the Part 24 set (fixes 03db5d39 / 0f735c7f).
- Suites on 22db31293, all rc 0: waitinglocals, resortstaff, savebarrier (86/86 mutants), householdexempt, saveaudit,
  recloud. No new waitinglocals entry needed.
- OPEN, NOT merged (context limit), in this order, one merge commit each, then native build once:
  4) family-switch-goes-1228 @411ac06c1: compile both, native build, playpick + switchdialog; write its PLAN.md and fix-ledger rows.
  5) lot-copy-minors-1228 @c939c5adc (contains 10c93e94f, OK since c939c5adc per the orchestrator): clouded selftest; run or
     list as open its `// mutant:` lines in native/ts3native/clouded-test.h etc. (never run).
  6) unproven-lot-copy-1228 @dc350f458 (managed): saveguard, saveaudit, householdexempt; `// mutant:` lines never run.
  Then one more from family-switch-goes-1228 (commits after 411ac06c1, in work). save-queue-frames-1228 needs no merge.
- After the last merge, once: compile, builds.json rows (lineage clouding-release) + copies, repin resort-staff-1228-ea.json
  and check its agent pin, then the Part 24 "Next" steps (gate slot etc.).
- Open: PLAN.md and fix-ledger rows for these three lanes (the merges brought none).
- Open from save-queue-ceiling: its finding 2 (our save frames can sleep on a saveable stack while another save writes) is
  real and not fixed (docs/handoff/save-queue-ceiling-1228.md).
