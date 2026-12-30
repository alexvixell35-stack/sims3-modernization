# Follow-up fold, step 2 (2026-12-25): partial, stopped at the context cap

Branch `merge/follow-up-fold-1224`, worktree `.claude/worktrees/merge-follow-up-fold-1224`. Not built, selftested, gated or pushed.

## Done
- Fast-forward to fc738f4284, merge of master 0a2614b4f0 (clean).
- Lenovo picks: 12 cherry-picked. f73c4de05 skipped: its 331 lines are already in the doc through the later picks.
- Merged: save-pagein-first d48d047195 (last commit reviewed: PASS), bodiless-sim-keep da62da74f8, lot-retry-refs 0ed2120ab7,
  household-leftovers 484b6535fb, recskip-player-path d70f9e4d78, recloud-homes 87b8f3adcc. short-lot-repair dcfb530d12 was
  already in through save-pagein-first.
- Fixes: ResortConvertHook Blocked check; UdDescHook catches log.
- Native version string is now 0.36.376-followfold1224 (version read-backs need the repin).

## Conflict choices to re-check
- CloudedSaveBarrier.cs: da62 catch (DsCheckThrew, DsThrowCleanup) + HEAD `there &&`, `SaveRun.Saves`, `SaveGate.Shared`.
- DesimSave.cs: every save-path Sleep sits in `using (SaveRun.Yield())`, the travel build rounds too; lost-Sim WrittenNotice
  kept ahead of the GoneSims / HbWarnText branch.
- clearnpc/run.ts: assertions combined by hand (3 sleeps, `!sLsFault.Fault && sLsRefused == null` in the ask pattern).
- sites.json: CloudedIdentityUrn row takes the household-leftovers test text.

## Open (code)
- LostSim.cs per-save statics (sLsTravel, sLsMoving, sLsRefused, sLsWarn, sLsGo, sLsFault) came in from bodiless-sim-keep,
  which predates SaveRun. SaveRun's rule: per-save values live there (saves can overlap). Move them, or show no overlap.

## Not merged, in order
c2485662a (age-up, 2 commits already in by patch id), 879e513e7c (fsbempty), 8d3e82d19d (boats), 7ba427339a (cancel-npc),
8e804cb512 (petregex), 9e80545571 (scripttask), 8041bcfa23 (lotguard-ids), aecfb30c1b (urn, branch save-trip-hold-1222).
ClImpKick: no branch of that name (only the old seasonimposter-season-kick-1125); check docs before assuming.
Duet's six farsim-live items: not searched yet (step 1 merged dev/merge/farsim-live-duet-1223 26cd645c99).
`agent-merge.cjs finish` not run for any merged branch (needs push and removes worktrees).

## Merge helpers (machine temp, may be gone)
repros.json: keyed-json driver refuses the file's format, so merge by id keeping raw row text.

## Next
1. Merge the rest, keeping Rodney's decisions (bus option B, broken NPC urns destroyed, household urn kept, no-safety-copy
   trip goes on with a warning and no repair: add to docs/370 s241, refuse-once on failed lot repair, all clouding ON).
2. After the v0.3.7 gate frees the machine: build ts3fixes, ts3agent, native; selftests (savebarrier, saveguard, saveaudit,
   travelhold, clearnpc, unloaddesim, householdexempt, recskipensure, far*, hookbodies, cloudinggates); then full + gate.

## Step 3 (2026-12-25, later): stopped at the context cap

Done, static checks only (nothing compiled or run):
- LostSim.cs: fixed. `sLsRefused`, `sLsWarn`, `sLsGo`, `sLsFault` are in `SaveRun`; "told once" is a shared `bool[]`. The savebarrier selftest's plain-static scan now covers LostSim.cs. `sLsNames`, `sLsWarned`, `sLsTravel`, `sLsMoving`, `sLsEpoch`, `sLsTest` are per load and stay static.
- Merged: 8041bcfa23, 879e513e7c, 8d3e82d19d (homes stay default ON; switch-off pre-check is the boats form), 7ba427339a.
- docs/370 §244: the trip-without-copy decision.
- Duet's six = `dev/duet/farsim-live-{act-packs,lease-group,schoolbus,view-scene,walk-cars,yard}` (docs/handoff/clouding-fold-1221.md). All six are ancestors of HEAD: already in.
- ClImpKick: no branch, commit message or PLAN/handoff text on local or dev refs matches. Ask the main session what it is.

Not merged (none contained; unmerged commits by `git cherry`, then files `git merge-tree` conflicts on, counted against ddc5f40886):
- 9e80545571 scripttask (18): CloudedRecloud.cs, CloudedSaveAll.cs, RecloudCore.cs, two selftests, repros, docs, registry. Tip has a WIP commit (1fb3a080bb): check it.
- aecfb30c1b urn (40): CloudedBornUrn.cs, CloudedSaveGuard.cs, CloudedTravelHold.cs, native clouded-carry.inl / clouded.cpp / ts3native.cpp, 5 selftests. Keep: broken NPC urns destroyed, household urn kept, trip goes on.
- 8e804cb512 petregex (60): CloudedSaveBarrier.cs, DesimSave.cs, FarTake.cs, Fixes.cs, Instantiator.cs, build-fixes.ts, 4 selftests.
- c2485662a age-up (62): 13 sources (DesimSave, DirectSave, FarSim*, Fixes, Instantiator, LifeStageFix*, ...), repro.ts, repro-loop.ts, selftest-all.ts.

Merge helper used: union for .md/.jsonl, repros.json three-way by id with `JSONDecoder.raw_decode` (rows can be one line).

## Step 4 (2026-12-25): scripttask merged, stopped at the context cap

Not compiled, no selftest run.
- 4c78a73080 merges 9e80545571 (scripttask). Its WIP commit 1fb3a080bb (repro control re-cloud, cage id check, walk count and time on recloud-status) says "not rebuilt or repinned"; the tip 9e80545571 pins recloudtask-1222c.
- Resolutions: kept SaveRun / NPC-cancel / native-fault lines; `CbWarpRefusal ?? RcTaskPre(id)` before the NPC cancel; save-complete final line is `ScCostLine() + ScWalkTail()` (costlines selftest regex updated); repros.json merged by id (+1 row).
- Counters moved: script-task 9618-9621 to 9657-9660 (master had reserved them); save-complete cost 9614-9617 to 9661-9664 (9614-9617 belong to FarTakeAge / FarChildBeeper). recloudtask-1222c and recloudslice pins still carry the old numbers: repin with a new build.
- `tools/registry.ts reserve fixes --at` runs out of heap with 382 worktrees; 9661-9664 was added to the reservations JSON by hand. The fold's JSON is not in the main checkout's copy.
- The prompt excludes "re-cloud refusal" but names scripttask to merge, which is a re-cloud refusal: merged as named; confirm with Rodney that the exclusion means something else.

urn aecfb30c1b: tried and aborted (tree clean). Conflicts in 17 files. The hard ones are semantic, not textual:
- CloudedSaveGuard.cs SgKeepWrite: ours tracks copies per save name (`sBuKept` is `Dictionary<ulong,string>`, sSgKeepUrn filtered by name); urn keeps the old bool dictionaries and adds `BuDestroyAtWrite()` when `sh+ns+us == 0 || Written(travel, kind)`. Port that call onto ours; keep ours' bookkeeping; test stub in SaveGuardTest.cs needs `BuDestroyAtWrite` plus the string dictionary.
- CloudedTravelHold.cs: 6 hunks (SaveRun.MoveReset/Yield vs sThMoveCancel/sThOut/sThBack/fare). Per-save values go to SaveRun.
- CloudedBornUrn.cs: keep `sSgAskUrn = 0` and add urn's BuUnmark / BuTripRefuse / BuLastTry block.
- Native: CL_IC_VERSION is 20 (ours) vs 21 (urn): take 21 or higher. Op 18 is taken by ours (g_clCarryBroken); urn's full-copy op is 19: keep both, and check urn's C# calls 19, not 18. Version string: keep a new followfold string.
- docs/370: urn's section 241 goes to the next free number after 244; fix references; add Rodney's rule (broken NPC urns destroyed even with no relatives or died after the last save; household urn kept, trip goes on; no copy: trip goes on with a warning, no repair).
- selftests with hunks: saveaudit 7, pageincollections 2 (take the stricter regex form), travelhold, clearnpc (combine), saveguard; householdexempt/sites.json union.

Then: petregex 8e804cb512, age-up c2485662a11ae7039061bfd9e674514d415f1b10 (exact sha). Age-up carries early far-wake commits that change save paths: **the fold needs a save matrix run before release.**

ClImpKick: the native function that sends EA's imposter rebuild message (native/ts3native/clouded.cpp). Finding in branch feature/fn-names-chain-lots-1224 (cc1afa4b20, fd0b96decd; its docs/handoff/fn-names-chain-lots-1224.md and docs/51): it returns true even when 0xAB4BC0 sends nothing (lot +0xC9 set, +0x364 0, or no server), so the lot can keep its imposter until it goes inactive and active again (visual only, [inferred]). Fix suggested there, not made. PR #3 comments: no mention.

## Step 5 (2026-12-25): urn aecfb30c1b merged as WIP, stopped at the context cap

Nothing compiled or run. Not pushed, not gated.
- Resolved: SgKeepWrite keeps the per-name copy bookkeeping + BuDestroyAtWrite (condition also counts ouNew) + trip keep-failed notice; BuSaveRefuse sends a hold to BuTripRefuse (the wrapper returned false before); TravelHold joins SaveRun/SgOutCount with sThOut/fare/BuUnmark (BuUnmark then ThLotNotice); BuDestroyAtWrite sleeps in `using (SaveRun.Yield())`; native keeps op 18 (carry broke) and 19 (full copy, unused by managed), IC 21, version 0.36.376-followfold1224; urn doc section is now §245 with Rodney's rule.
- urn's new statics in CloudedTravelHold (sThOut, sThBack, sThFare, sThDays, sThHeld, sThWhy) stay static (one hold's state): check the savebarrier scan.
- **NOT MERGED: `tools/selftest/saveaudit/run.ts` is HEAD's version. The urn tests are missing although git counts the branch as merged.** Redo with `git merge-file -p --diff3` of that file at 1df350394a (ours), dad363edfb (base), aecfb30c1b (theirs), 6 hunks: `bu` list = theirs + BuSaveRefuseRun; stubs = theirs buStubs + ours sSgAskUrn/sSgRefused/kSgUrnThrew/SgChecked, sBuKept is `Dictionary<ulong,string>`; keep ours bu-told and bu-write (SB_RUN_ONCE, once) and add theirs bu-attach mutants, bu-lasttry, th-board; keep-travel = ours string marks + theirs destroy-order asserts and mutants (stubs need UrnGoneNotice, kKeepFailedTrip, BuDestroyAtWrite); keep ours bu-copy + savewrite block and add theirs visa-days and travel-fare.
- Resolved but unrun: clearnpc (ours), pageincollections (theirs regex anchors, ours mutant line), travelhold (5 hooks + ours town-move checks), saveguard stub, householdexempt/sites.json union.
- A travelhold mutant line `if (!ThWaitTry(\"travel\")) {` in CloudedTravelHold.cs may no longer match the merged BoardHook: check, drop if stale.
- Then: compile ts3fixes, ts3agent, native; petregex 8e804cb512 and age-up c2485662a still unmerged.
- Re-cloud: different work. Lenovo-style rerun3 "recloud-refused-hold" is on dev/bugfix/recloud-refused-ledger-1224 (f2a3e49b48, 658342a1f9), not in HEAD, does not contain 9e80545571 (script-task refusal, merged 4c78a73080). Inferred that it is the one Lenovo meant.

## Step 6 (2026-12-25): urn saveaudit tests ported, stopped at the context cap

Nothing compiled (chain v037-smoke-1225 was running). Not pushed, not gated.
- `tools/selftest/saveaudit/run.ts`: the lost urn hunks ported. Also: added a `SwKeepNow` order rule (the urn's native marker had none), `refusable-destroys` / `urns-not-copied` mutants follow the `ouNew` condition, `wr` takes `SB_RUN_ONCE`.
- Static check only: run.ts with `behaviour()` removed passes (mutant anchors, wiring rules). The C# behaviour blocks (bu-attach, bu-lasttry, th-board, keep-travel, visa-days, travel-fare) are NOT compiled or run.
- Urn branch vs merge base dad363edfb, all files, added lines missing from HEAD: only intended adaptations (version string, SaveRun moves, ouNew, string copy marks, section number 245). Nothing else lost.
- Decided rules, read in source: hold. Bus FarSchoolBus.cs:536-572 (FsbEmpty, FsbHeld, FsbHouseholdSim). Lot repair CloudedRetryRefs.cs:44-50, CloudedSaveGuard.cs:423-430, CloudedSaveGuardCore.cs:328. Urns CloudedBornUrn.cs:375-399, 443-453, 475-481.

Next: merge petregex 8e804cb512 (step 1 is clean; not started), then compile ts3fixes, ts3agent, native once no chain/gate/selftest runs, run saveaudit and the list under "Next", then age-up only when allowed.

## Step 7 (2026-12-25 11:2x): petregex 8e804cb512 merged (5110069ae0)

Not compiled, no behaviour selftest run (chain v037-smoke-1225 running at 11:09). Not pushed, not gated.

Merge choices:
- Fixes.cs conflicted as a whole file only in the worktree; LF merge of the three blobs is clean.
- DsBuild keeps `using (SaveRun.Yield())` around theirs' `build()`.
- `sDsInSave`, `sDsShortBusy/Left/Named` moved into `SaveRun`; `sRpOldTold` added to PROCESS_WIDE (savebarrier/run.ts).
- New rule, review it: a short body still refused (`sDsShortNamed > 0`) blocks "warned before, go on" (`sCnGo`, `sLsGo`, `NpcGoesOn`), else it would be written short. No test covers it.
- kRecreateLostSim stays default OFF as the branch set it; counters 9680-9687 as reserved.

Lost-hunk check over all 59 files (added lines against merge base 340319293a): the only missing lines are the adaptations above, the combined test lines and one builds.json row that differs by an empty field.

Static selftest run (compilers and exes stubbed, preload script; compare against HEAD 66f0f182d5): directsave, savecomplete, savebarrier, saveaudit, householdexempt give the same FAIL lines before and after; farcareer, farrhl1, petstock, petbreak, saveguard, travelhold rc 0.

**Open, check first after compile:**
- clearnpc, 5 source-shape FAILs: CC part / pet preset, queued pet, pet far record, stock clothes (all 4 also fail on an archive of 8e804cb512 itself, inferred CRLF or environment), and "watched link put back right before the write" (NOT checked against theirs' behaviour: DsResumeTick merge).
- unloaddesim "G2: the save asks SaveScope" (also fails on the 8e804cb512 archive). "save refuses" fails on HEAD before this merge too.
- savebarrier: `sThOut sThBack sThFare sThWhy` scan and "every wait in SaveRun.Yield()" fail on HEAD already (urn merge, step 5). Fix before the gate.
- savecomplete: mutation anchor "snapshot (staging) moved before the settle" missing, also on HEAD.
- householdexempt: unlisted urn scope sites in CloudedBorn*.cs, also on HEAD.

Next: compile ts3fixes, ts3agent, native; run saveaudit and the list under "Next"; fix the items above; age-up c2485662a only when allowed. Repin version read-backs with the new build.

## Step 8 (2026-12-25 11:2x): short-body rule fixed, stopped at the context cap

Nothing compiled (chain v037-smoke-1225 running, TS3W up). Static runs only (compilers stubbed, so `mutant lives/survived/killed` lines mean nothing there).
- Short body: the merge guard contradicted "refuse once, then write with a copy". Fixed: `sDsShortRefused` ids join `lost` in DsBeforeSave. Pinned in clearnpc (source shape + mutant, mutant not run).
- The `sDsShortRefused.Count == 0` guards on `sLsGo` and `NpcGoesOn` (no native, no copy possible) stay. A short NPC there that needs no copy and is busy/kept/failed would refuse each save: inferred unreachable without the native, not checked.
- clearnpc "watched link": test formatting only; `DsWatchTick(false)` still runs right before the snapshot and write.

Still open (static FAILs):
- clearnpc 4: `IsCustomContent(p.Key) ||`, `sDsPetWait.RemoveAt(0);`, `!DsRepair(d, Vector3.Zero, false) || !sFt4Desc.ContainsKey(`, `IsCustomContent(((CASPart)p.Item).Key)` not in PetStock.cs. Inferred stale tests from the last petregex commits (8e804cb512, f1ac3791fc: CC test without outfit layer, three pet tries). Read those commits, confirm, update checks and their mutants.
- savebarrier 2: `sThOut sThBack sThFare sThWhy` plain statics, one wait outside SaveRun.Yield() (urn merge; CloudedTravelHold.cs).
- lostsim 2 (new in this list): run.ts:26,29 expect the `sLsGo` / `NpcGoesOn` lines without the short-body condition.
- savecomplete 1: mutation anchor "snapshot (staging) moved before the settle".
- householdexempt: 23 unlisted urn / re-cloud scope sites (CloudedBorn*.cs, CloudedRecloud{Trigger,NpcCancel}.cs) and 2 pinned sites "gone or changed" (CloudedRecloudTrigger.cs `Household hh = Household.ActiveHousehold;`, CloudedBornUrn.cs `IsPlayerDesc(d) || ...`): review each, do not just list.
- unloaddesim 2: "G2: the save asks SaveScope", "save refuses".
- directsave, saveaudit: no non-mutant FAIL in the stubbed run; need the real run.

## Step 9 (2026-12-25 11:25): step 8's static FAILs fixed, except householdexempt

Nothing of ts3fixes, ts3agent or native compiled (chain v037-smoke-1225 still running at 11:25). Not pushed, not gated.
Static runs with compilers stubbed: clearnpc rc 0 (96/96 shape, 70/70 mutants); unloaddesim rc 0; lostsim 30 checks 0 FAIL; savebarrier and savecomplete have no shape FAIL (their compiled mutants need the real run). One savebarrier run before the stub was in place did call csc while the chain ran.
- savebarrier: ThWatch's wait is in `SaveRun.Yield()`. `sThOut/Back/Fare/Why` were NOT moved into SaveRun: the trip hook sets them and the hold reads them in its own task, where `SaveRun.Cur` can be another save's, so a lost `sThOut` would skip the parked-urn check. Listed in PROCESS_WIDE. Residual [inferred, unreachable in play]: a second `BoardHook` that cannot wait would clear `sThOut` in its finally while the first hold sleeps.
- unloaddesim, savecomplete, lostsim, clearnpc: tests were stale; code unchanged. clearnpc's four behaviours are all still in PetStock.cs (DsCc, three-try queue + DsPetReset).
- Short body without the ASI (read only, DesimSave.cs:643-662, 1174-1218): a repair that waits for a copy that can never come is written as it is. A result of busy or any other non-done, non-wait is added to `sDsShortRefused`, which blocks `sLsGo` / `NpcGoesOn` and has no copy: **the save can be refused each time while that result lasts.** Whether those results occur without the ASI was not checked. Not changed.
- householdexempt untouched.

Next: householdexempt (other agent); once no chain, gate or selftest runs, compile ts3fixes, ts3agent, native, run saveaudit and the list under "Next", repin version read-backs; then full selftest + gate.

## Step 10 (2026-12-25 11:30): householdexempt inventory done, sThOut second look, stopped at the context cap

Nothing compiled (chain v037-smoke-1225 running at 11:28). Not pushed, not gated.
- householdexempt: 3937ed440c lists the 24 swept sites after source review; no code change needed. The 2 pins: `Household hh = Household.ActiveHousehold;` is now twice in CloudedRecloudTrigger.cs (commit re-check added); the BuOwnerless line went with its method, replaced by BuOwnUrn / BuMayDestroy, exemption kept. `--quick` with the HhTest compile stripped: ok (inventory 647, shape 72). Behaviour cases and core mutants not run.
- Minor, not changed: test op `urnbreak` (CloudedBornUrn.cs:546, off without kCloudedUrnTestOps) can pick a dead household member's urn (Household is null for the dead) although its comment says it refuses them. Destroy gate still keeps that urn; the test save is written without it.
- sThOut (CloudedTravelHold.cs): the process-wide reasoning holds. One gap: a second BoardHook that cannot yield runs one try and its `finally` sets `sThOut = false` while the first hold sleeps; that hold's next try then skips the parked-urn check (BuTripRefuse) and can answer go. FinalBoardingCall in a non-yielding context during a running boarding is inferred unreachable. Fix, not applied: in BoardHook `bool was = sThOut;` and both clears become `if (!was) sThOut = false;` (only the first setter clears; restoring `was` would leave it stuck true). Update the anchors: travelhold/run.ts:19, saveaudit th-board mutant `flag-left-on`.
- Short body without the ASI: not looked at further; step 9's open question stands (do busy / other non-done results occur without the ASI).

Next: apply the sThOut fix if wanted; answer the short-body question; once no chain, gate or selftest runs, compile ts3fixes, ts3agent, native, run saveaudit, savebarrier, savecomplete, directsave, householdexempt and the list under "Next"; repin version read-backs; then full selftest + gate.

## Step 11 (2026-12-25): sThOut and urnbreak fixed, short body traced

Nothing compiled, no selftest, gate or game run. Not pushed. Static check only: the travelhold / saveaudit source anchors and the householdexempt pin match the new source.
- sThOut: BoardHook clears only if it set it (CloudedTravelHold.cs). New saveaudit case (return 7) and mutant `second-board-clears`. Residual [inferred]: if a first hold's task died without its `finally`, the flag now stays set until ThReset (next load) instead of clearing at the next board.
- urnbreak: picks only a dead, homeless Sim whose urn is not the player's own (CloudedBornUrn.cs BuTestOp).

### Short body without the ASI: yes, a save can be refused every time. Not changed, needs Rodney
Source trace [verified by reading; reachability in play inferred]:
- `CbLive()` false, `CloudedIc.Carry` = -1; played store never ready, so `NeedsCopy` is true for every Sim.
- `ShortRepair` can then return only done or wait (or throw). Busy, kept, failed: unreachable without the ASI.
- A body still incomplete after its rebuild goes into `sDsShort` (DesimSave.cs, `!strict`); `repairlostsim` is default ON.
- Wait + an old save file of that name: `ShortWrites` is false (`CannotConfirm` is false because nothing was ever copied), so the Sim is named and refused. The copy path returns 11 at `!CbLive()` and never copies, so it is never "warned"; `sDsShortRefused` also blocks `sLsGo` and `NpcGoesOn`. Every later save is refused. Save As under a new name is written (no old file).
- A persistent throw in the short-body check locks the same way.

Rodney's rule "refuse once, then save after a copy (no copy = refused)" cannot give "refuse once" here: without the ASI no copy can exist. Decide:
- A: keep it (no copy = refused, every time; the player can Save As a new name or install the ASI).
- B: as LostSim already does without the native (warn once, later saves are written): drop the two `sDsShortRefused.Count == 0` guards when there is no native, and warn once for short bodies. Saves with no safety copy.

Separate, ASI loaded but clouded Born off (not traced further): busy/kept can occur for a never-played NPC and `CnCopy` cannot run either.

### Next agent
1. Compile ts3fixes, ts3agent, native (no chain, gate or selftest running).
2. Selftests: householdexempt, saveaudit, savebarrier, savecomplete, directsave, travelhold.
3. Repin queue version read-backs to native `0.36.376-followfold1224` (match and noMatch regexCases, dry-run).
4. Full selftest-all (TIMING) and gate-check.
5. Still to fold: age-up exactly c2485662a11ae7039061bfd9e674514d415f1b10, then cherry-pick 75ff0f2ee. Age-up changes save paths: save matrix run before release.

## Step 12 (2026-12-25 11:34): stopped before any build, smoke queue process still running

- 75ff0f2ee is already in by patch id (`git cherry`): no cherry-pick. Age-up not folded (Lenovo holds it).
- Still alive at 11:34 PHT, not killed: chain.ts run v037-smoke-1225 (pid 17204), queue.ts (pid 9916), its child `cleanup.ts worktrees --apply` (pid 40168, started 11:26). No TS3W.exe. Queue results were written at 11:26.
- Not done: compile, selftests, repin to 0.36.376-followfold1224, the clouded-Born-off save question. Start from "Next agent" under step 11 once pid 40168 has ended.

## Step 13 (2026-12-25): compiled; stopped at the context cap

- eb7281701a: two compile errors fixed in DesimSave.cs (duplicate local `had`; `ref sHhbNames` on a property). ts3fixes, ts3agent and native (`build.cmd`, native selftest ok) build. build-retail.cmd not run.
- sha256: ts3fixes.package f0dfa7953ad27928ea520411061f4f0fe5643031d160b44fdb60977e78849299, ts3agent.package daf64551f7be99b0ec5bddc675c86a3fd131dee998d3bbcd6d18c8749473e361, ts3native.asi 0d21ef414a7228ccc1ffeb312a415bce1f052d1323e1fd0f84be9a30bd853842 (worktree build/ and native/ts3native/out; not registered in builds.json).
- Selftests: householdexempt, savecomplete, directsave, travelhold PASS. saveaudit FAIL: extracted `bu-attach.cs(306)` has no `SaveRun` stub. savebarrier FAIL: `saveoverlap.cs` lacks stubs for BuSaveAttach, BuDestroyDoomed, Simulator.CheckYieldingContext, ScnTravelShow, ScnSaveFlush, FsbSaveFlush, FpSaveFlush, sDsInSave and possibly more. Both look like test harness gaps from the urn and other merges [inferred], not fixed. Logs: build/st-<name>.log.
- Not done: the two fixes, version read-back repin to 0.36.376-followfold1224, full selftest, gate.
- Question "ASI loaded, clouded Born off": yes, a save can be refused every time [verified by reading; reachability inferred]. ClReadyMsg returns 0 when Born is off, so CbLive() is false, CloudedIc.Carry is -1, CnCopy returns 11 and no copy can exist. Busy/kept need copy() true, so only a verifiably never-played NPC (!NeedsCopy). "kept" repeats while the same items or reserved car stay on the body; "busy" while the Sim stays carried or riding. The id is in sDsShortRefused, which blocks sLsGo and NpcGoesOn, and the warn path needs a copy that always returns 11. Household Sims take the wait path of step 11 (same as without the ASI).

## Step 14 (2026-12-25 12:04): two stale tests fixed, stopped at the context cap

- adc25b369e: savebarrier PASS (mutants 8/8, 33/33). f1a3373eac: saveaudit PASS. Both were stale test stubs; product code unchanged, step 13 hashes still valid.
- recloud: NOT finished, stopped by me in the mutants. Before the stop: selftest PASS 358/0, random PASS 63/0, 226 mutants "FAIL as expected", none survived so far.
- recloudtrigger: 3 source-shape FAILs in build/st-recloudtrigger.log (log from the 11:50 run of the previous agent; not rerun by me). Probably stale regexes in tools/selftest/recloudtrigger/run.ts [inferred by reading]:
  - line 53 "skips": source is now `if (homes && RtSkipAdd(...)) gated = true;` (CloudedRecloudTrigger.cs:268).
  - line 86 "CbStep": `ScStep`/`ScCost` added around RcStep/RtStep (CloudedBorn.cs:2808-2811: `if (rt0 != 0) RtJobCost(...); ScCost(sc0);`).
  - line 107 "pre-check": warp is now `CbWarpRefusal(lot, false) ?? RcTaskPre(id)` (CloudedRecloudTrigger.cs:395).
  Keep what each check and its mutants assert.
- Not run: clearnpc, cloudedalarmcarry, cloudedsliced, pageincollections, saveguard, farcareer, farrhl1, petbreak, petstock, unloaddesim.
- Version read-back repin NOT done. No ts3native set for 0.36.376-followfold1224 is registered in builds.json, which tools/harness/repin.ts needs. Suggested: register followfold-1224 with its own lineage and `--no-repin` (the fold is not gated, so the integration queues must not move), then `repin.ts <set> --queues <this fold's not-started queues>`.
- Then: selftest-all and the gate. No process of this agent is left running.

## Step 15 (2026-12-25): selftests done, set registered, stopped (v0.3.7 needs the machine)

Stale selftests only; no product fault found, no product code changed since eb7281701a.
- 5d625acaab recloudtrigger (homes skip tally, ScCost line, script-task pre-check, sliced-walk and job-check mutant anchors): shape 100, mutants 230/0.
- 44bda28e1d clearnpc (`had` renamed `fails` by eb7281701a; 96/96, 70/70) and farcareer (holiday pay line of b58cfffa40; 32/32, 151/0, mutants 58/58).
- PASS: savebarrier, saveaudit, householdexempt, savecomplete, directsave, travelhold, recloudtrigger, clearnpc, cloudedalarmcarry, cloudedsliced, pageincollections, saveguard, farcareer, farrhl1, petbreak, petstock, unloaddesim, recloud (358/0, random 63/0, 226/226, wiring 48/48). Nothing listed is left unrun. Logs: build/st-<name>.log.
- 83bd1a65b4: followfold1224 (asi, ini, ts3fixes, ts3agent) in game-copy and builds.json, lineage followfold, `--no-repin`. asi and ts3fixes `builds.ts check` OK.

Repin: DRY RUN ONLY, no queue written (build/repin-dry.log; queue list build/fold-queues.txt, 31 queues changed by the fold).
- 16 OK: farsim-live-{act-packs-1218-bp-steam167, bus-1218-sv-ea169, cars-1218-bp-steam167, walk-1218-sv-ea169, yard-1218-bp-steam167, yard-1218-sv-ea169}, fsbempty-riders-1224, household-leftovers-1224, lostsim-census-smoke-1224, pet-recreate-1223, recloud-{boats,cancel-npc,homes}-1224, recloud-scripttask-1222, recloud-slice-savecomplete-1222, save-pagein-first-1224.
- Note: some are `-ea169` queues; check the dry-run output picks a fitting build before writing those (no EA 1.69 port of followfold1224 is built).
- 3 skip (`repin: false`): clouding-recskip-count-1224, clouding-recskip-gates-1224, lot-retry-refs-1224. 6 skip started: pet-recreate-rerun1..6-1223.
- 6 fail the queue.ts dry run on the repinned copy: clouding-recskip-copyfail-1220 (logRequire "0" not a positive integer), farsim-live-{act-packs-1218-sv-ea169, lease-group-1218, view-scene-1218} (exit 1; one is a regexCases path case), pet-recreate-rerun7-1224, save-trip-hold-1222 (exit 2). Not checked whether they also fail without the repin.

Next commands (only when the main session says so), from this worktree:
1. `while read f; do n=${f##*/}; node tools/harness/repin.ts followfold1224 --queues "${n%.json}"; done < build/fold-queues.txt` (failed ones are not written); look at the 6 fails; commit the queue files.
2. `TS3_SELFTEST_FULL=1 node tools/selftest-all.ts --full`, then `node tools/harness/gate-check.ts --branch merge/follow-up-fold-1224 --base <master> --full-timing` (retrace harness changes first: `node tools/selftest-trace.ts --stale`).
Still open from before: build-retail.cmd not run; age-up c2485662a not folded (Lenovo holds it). No push.

## Step 16 (2026-12-25): queue repin applied (queues and this note only)

Repinned to followfold1224, `queue.ts --dry-run` exit 0 (13): farsim-live-{act-packs,cars,yard}-1218-bp-steam167, household-leftovers-1224, lostsim-census-smoke-1224, pet-recreate-1223, recloud-{boats,cancel-npc,homes}-1224, recloud-scripttask-1222, recloud-slice-savecomplete-1222, save-pagein-first-1224, save-trip-hold-1222.

Queue errors fixed (all present without the repin):
- clouding-recskip-copyfail-1220 (stays pinned): `logRequire` was a list, now pattern to 1; regexCases added for every pattern (copied from sibling queues; `save keep: REFUSED` from savewrite.cpp). Dry run 0.
- farsim-live-{act-packs-1218-sv-ea169,lease-group-1218,view-scene-1218}: regexCases match line `D:/somedir/` did not match `[/]Users[/]`, now `C:/Users/user/`.
- save-trip-hold-1222: version read-back named `saveaudit1222b`, registered for no build; now the followfold1224 version. Its old pinned asi / fixes files were also gone.

Waiting for an EA 1.69 build of the set (not repinned): farsim-live-{act-packs-1218-sv,bus-1218-sv,walk-1218-sv,yard-1218-sv}-ea169, farsim-live-lease-group-1218, farsim-live-view-scene-1218, fsbempty-riders-1224 (EA asi under rc1219-fold2-1218-ea169/). Their pinned ea169 files are not in this worktree (the three checked in dry run). On a Steam repin, lease-group and view-scene also failed `require /^ts3fixes: farview: view settled=1 close=1 /` ("matches no format in the pinned build"); check that on the EA build.

Left as is: 3 `repin: false`, 6 started, and pet-recreate-rerun7-1224 (deliberate pin; `ts3fixes.package.lostsim-petregex-1224a` is in neither the main checkout nor any worktree, so the queue cannot run until rebuilt or repinned on purpose).

Left before the gate: `node tools/selftest-trace.ts --stale`, `TS3_SELFTEST_FULL=1 node tools/selftest-all.ts --full`, then gate-check `--full-timing`.

## Step 17 (2026-12-25): ASI gate merged and built; stopped at the context cap

- Merged feature/asi-missing-mod-off-1225 (132c676206), no conflicts, no compile errors. Added tools/selftest/nativegate, README note, classes for lostsim/nativegate/recskipensure.
- Set followfold1224b (+ `-ea169`) registered, lineage followfold. asi steam 9cec4f94b926, ea169 9ac10ea63de5, retail167 57fa1c2c6d60 (built, not registered), ts3fixes b2a24bb0d4d0, ts3agent daf64551f7be.
- EA asi selftest exe crashes C0000005 after "mono thread M5"; same at 5225427845. Cause not looked at; master not checked.
- 17 queues repinned (dry run OK). Not: farsim-live-{lease-group,view-scene}-1218, act-packs-1218-sv-ea169 (kCloudedRecordSkip on in the EA package = logForbid; farview/farscene require "matches no format").
- kDirectSimSave with the mod off: cannot act [verified by reading]. Only call chain DvBeforeSave < DsBeforeSave < SbRunOnce, whose hooks come from Fixes.Apply, skipped by the gate. Alarms already in a save are EA's SendSimHome.
- Wrong pair number turns the package off only; the ASI's own hooks stay on (not traced).
- PASS: nativegate (4/4 mutants), savecomplete, directsave, savebarrier, saveguard, householdexempt; compile gate; Steam native selftest. FAIL: lostsim (build/st-lostsim.log, not analysed; check whether it also fails at 5225427845).
- `selftest-all --changed` ran nothing (unclassified checks, now listed): 114 checks still to run.
- Left: nativegate smoke queue with no ASI, ledger/PLAN row, static review + pre-mortem doc.

Next, from this worktree:
1. `node tools/selftest/lostsim/run.ts` and fix.
2. `node tools/selftest-trace.ts --stale`
3. `TS3_SELFTEST_FULL=1 node tools/selftest-all.ts --full`
4. `node tools/harness/gate-check.ts --branch merge/follow-up-fold-1224 --base master --full-timing`

## Step 18 (2026-12-25): lostsim fixed, EA selftest C0000005 fixed; EA selftest still not green

- lostsim: the 2 "live" mutants were stale anchors (the source gained `sDsShortRefused.Count == 0 &&`; 47972de008 updated the shape checks only), so nothing was mutated. Re-anchored, 2 mutants added for that condition: PASS, 67 + 30 checks, 63/63 killed. No product code changed.
- EA C0000005: test bug. `TestMonoThreadM5` copied the Steam bytes of the P4 blocks into fake code; with `TS3A_TABLE` `MtBuildP4` looks for EA addresses, rewrote nothing, and the block wrote to Steam global 0x011F4170 (unmapped). Fix: copy `ExpectedAt(...)` bytes (monothread-test.h). The product reads the live EA block and was not affected. Steam selftest (selftest-only.cmd) exit 0.
- EA selftest next fails: `arenatail-test.h:100` assert (raw Steam address 0x00D718CC in the test). More may follow: the test headers (140, about 39k lines) use Steam literals with about 30 `TS3A(` uses, and no doc or script builds the EA selftest [inferred: it never passed]. Wrapping 151/152 in `TS3A()` gave C2975 (cause not looked at), so lines 99-101 first.
- Build EA selftest: `native/ts3native/out-eadbg/dbg-ea.cmd` (untracked: `set CL=/DTS3A_TABLE`, `call ..\build.cmd out-eadbg`), log build/st-ea-selftest.log.
- No package or asi source changed: set followfold1224b hashes stay valid, no repin.

Next, from this worktree:
1. Decide whether the EA selftest is required; if yes, port the test literals (one assert per ~2 min build).
2. `node tools/selftest-trace.ts --stale`
3. `TS3_SELFTEST_FULL=1 node tools/selftest-all.ts --full`
4. `node tools/harness/gate-check.ts --branch merge/follow-up-fold-1224 --base master --full-timing`

## Step 19 (2026-12-25): selftest triage, stopped at the context cap

From build/st-incr-1225e.log (242 PASS, 18 FAIL, 1 TIMEOUT). Nothing fixed. No result checked on master 0a2614b4f0 (only: SaveRun, ResortOwnerHook, DaysHook do not exist there, so those frames are new; BoardHook there has no own-class local).
The test-only fix in tools/harness/save-lock.ts + tools/selftest-pure.txt stays uncommitted.

First signature per check [read in the log, causes not confirmed]:
- cloudedretryrefs: build/selftest/rr-guard.cs compile, `IsThrowKey`, `sSgAskThrew` missing (inferred stale test extraction)
- sibhits: Extracted.cs compile, `DsActive` missing (same kind)
- farview: assert run.ts:99 "direct save: both flushes right before DsBeforeSave"
- playpick: "wait must run in a yielding task"
- interaction-sweep-report: repros.json rows after the sweep-* block (move the block last; merge artefact)
- fix-repro-check + fixes-require: regexCases missing mustMatch (recloud-scripttask-sv, clouded-retry-refs-sv, recloud-boats-auto); fix-repro-check also: lostsimkeep has no repro, cloudedleftovers / cloudedrecloudnpccancel / recreatelostsim missing from PatchHandlers.cs names list
- proven-fixes: farview, farscene, farwalk, farviewcars "not a default-off ts3fixes switch" (check against the clouding-ON rule)
- selftest-all --self-check: cloudedleftovers/run.ts not in LOCAL_ONLY
- bornensure: two "wiring:" lines; cloudedcarry: "native answer must be read before CarryReset"; cloudedcensus: "open runs drained before the write"; desimrefs: shape S1 (DsBeforeSave pass order); namedwarphold: RtPreRefusal wiring line (step 4 put CbWarpRefusal ?? RcTaskPre)
- deadrefs: "held refs: mutant survived: save scan gone"; realism, swap-stack-audit: not read
- saveaudit: TIMEOUT 60 s, also alone (it was still passing cases when cut; no FAIL seen)

### waitinglocals (possible real save bug, look first)
9 new frames. Callers [verified, callgraph index]: FinalBoardingCall and ReturnFromVacationWorld are reached from Sim interaction Run() (saved stacks).
- BoardHook: locals `CloudedTravelFare fare`, `ThWatch w` (from the urn merge) live in a frame that sleeps in ThWaitTry. A save during the hold would write our types into the save [inferred: saves not blocked during the hold, not checked]. Master's BoardHook has no such local. Fix: keep the fare in statics behind a helper with an int token (a second board may overlap).
- HomeHook: `List<ThDay> days` across ThWork() (sleeps). Same fix.
- ResortOwnerHook: List<ulong> foreach enumerator; use index loops.
- ArriveHook, BoardHook, HomeHook, CbTask.Simulate, CbSaveFlush, SgRetry: `SaveRun.Resume` local (holds SaveRun). CbTask/CbSaveFlush/SgRetry are plain tasks: same allow reason as waiting-hooks.txt lines 153-171. ArriveHook (LiveModeState.Startup) probably the same, check. Sim-stack hooks need Resume out of the frame.
- DaysHook: `ThDay` local, tool says `# no-sleep da39a3ee5e: no call in the live range` (add that allow line).

## Step 20 (2026-12-25): waitinglocals fixed, neighbour tests not yet; stopped at the context cap
Base 3af381ca60. Code is in the worktree, UNCOMMITTED. No game run, nothing pushed.

Can a save happen during the hold [verified in decompiled scripts]: not through EA's own save paths, normally. Both
OptionsModel save paths (AutoSave goes through them) ask Gameflow.IsSaveDisabled. The five FinalBoardingCall sites: moves
skip the hold; time portal holds a DisableSave lock; car and university van only have TravelUtil.PlayerMadeTravelRequest,
a global static that any of those interactions' finally/Cleanup clears. Not a guarantee: that shared flag [inferred], and
a mod calling LoadSaveManager.SaveGame directly (not checked).

Done (waitinglocals exit 0, travelhold ok):
- SaveRun.Resume holds an int slot, not the SaveRun (fixes every yield site, also helpers the tool does not see, e.g. ThWait)
- BoardHook: fare and watcher behind ThFareStart/ThFareEnd (int number); HomeHook: field sThNow instead of the list local
- ResortOwnerHook: index loops; DaysHook allow line with its no-sleep proof
- tools/selftest/recskipensure/run.ts: one mutant string moved to the index loop

Left:
1. recskipensure: wiring anchors (line 118 and the two FAILs) still name the old foreach; move them to `all[i]`.
2. saveaudit: its extracted th-board.cs needs ThFareStart, ThFareEnd and their fields (CS0103); then see if it still times out.
3. savebarrier: "no new plain static per-save field: sThNow sThFareNo". Both are process-wide, not per save (same reason as
   sThFare in its comment). Adding them to PROCESS_WIDE is a list entry with that reason; needs the orchestrator's ok, not done.
4. Run the other checks that read the four touched sources, then commit code and tests together.
build/fix-wl.ts (scratch, gitignored) may be left. No processes running.

## Step 21 (2026-12-25): hook-frame fix finished and committed (local, not pushed)
Green: waitinglocals, travelhold, recskipensure, savebarrier, saveaudit, saveguard, savekept, cslreader. No game run, no rebuild/repin.
- saveaudit takes ~80 s: over selftest-all's 60 s default, needs a TIMEOUT_S entry in tools/selftest-all.ts (not added).
- sThNow, sThFareNo are in savebarrier PROCESS_WIDE (reason there). SaveRun.MoveReset now also clears sParked.
- Travel flag: car/van holds rest on TravelUtil.PlayerMadeTravelRequest only; which interactions clear it mid-hold was not traced.

Step 19 still open: cloudedretryrefs (IsThrowKey, sSgAskThrew missing), bornensure (2 wiring lines), sibhits (DsActive), farview,
playpick, interaction-sweep-report (repros.json order), fix-repro-check + fixes-require (regexCases, names list, lostsimkeep repro),
proven-fixes (farview*), selftest-all --self-check (cloudedleftovers not in LOCAL_ONLY), cloudedcarry, cloudedcensus, desimrefs,
namedwarphold, deadrefs, realism, swap-stack-audit.

## Step 22 (2026-12-25): step 19 checks sorted and being fixed
Each check run once alone on 59a72e7dc1 and on a `git archive` export of master 0a2614b4f0 (build/s22/master, scratch).
All of them fail because of a fold change: they pass on master or the check is new with the fold (cloudedretryrefs,
farview). None waits for the package rebuild/repin, none is flaky.

| check | cause | result |
|---|---|---|
| cloudedretryrefs | extracted guard lacked IsThrowKey / sSgAskThrew | test fixed |
| bornensure | LrPageInEnd and target-gone notice between pinned lines | test fixed |
| cloudedcarry | CarryReset now behind SaveGate.Shared() | test fixed |
| sibhits | IsPlayerDesc now calls DsActive | test fixed |
| playpick | sleep inside SaveRun.Yield() | test fixed |
| farview | sDsInSave = true before DsBeforeSave | test fixed |
| desimrefs | second DhTick(true) in DsThrowCleanup, yield scope | test fixed |
| namedwarphold | RcTaskPre joined to the warp pre-refusal | test fixed |
| cloudedcensus | write follows if (!DvRecheck) instead of a ternary | test fixed |
| deadrefs | DsThrowCleanup scans first, mutant hit the wrong call | test fixed |
| saveaudit | 80-100 s against 60 s | TIMEOUT_S 240 |
| selftest-all --self-check | cloudedleftovers not in LOCAL_ONLY | listed |
| interaction-sweep-report | repros.json rows after the sweep-* block (merge) | open |
| fix-repro-check, fixes-require | missing regexCases mustMatch (recloud-scripttask-sv, clouded-retry-refs-sv, recloud-boats-auto); cloudedleftovers, cloudedrecloudnpccancel, recreatelostsim not in PatchHandlers.cs names list; lostsimkeep has no repro | open |
| proven-fixes | farview* not default-off ts3fixes switches: check against the clouding-ON rule | open, may need a decision |
| realism | a registered agent command has no CSV row | open |
| swap-stack-audit | new swaps (RsGateHooks, CloudedRecSkipPlayer.cs and more) not in the table: --recompute and review (docs/242) | open |

No product code changed in this step. No push, build or game run. Scratch: build/s22.

selfcheck after step 22: cloudedretryrefs added to LOCAL_ONLY as well; --self-check NOT rerun since, it may name a further file.

## Step 23 (2026-12-25): trip hold keeps EA's travel flag (local, not pushed)
Fix in CloudedTravelHold.cs, under kCloudedTravelHold, no new switch or counter, all Sims.
- ThWait sets PlayerMadeTravelRequest before each sleep of a "travel" hold, not while the world or game shuts down.
- ThWatch now runs for every held trip (cost 0 too). Waiter gone (100 yields without a beat): flag cleared, fare paid once. It stops
  without paying when its fare number is not in sThFares. A BoardHook caller that came with the flag off gets it back off.
Exits [verified in decompiled scripts]: car Run finally (not its Cleanup), van Run finally + Cleanup, both time portal Run finally;
ClearTravelStatics on return to the main menu and on a base world with travel data. Not verified: whether EA's finally runs when the
held Sim is reset, hence the watcher.
Known limits: a clear by another task stays until our next step (one frame). A clear during the last sleep is not set again (no yield
follows). Two trips held at once share sThFare beats (older behaviour): the first may be refunded and charged again, and the watcher
then clears the flag, which the live waiter sets again.
Green: travelhold, waitinglocals, recskipensure, savebarrier, saveguard, saveaudit (new travel-flag block, 6 mutants killed).
No game run, rebuild or repin. selftest-all and gate-check not run.
Part B not started (context cap): every row marked open in step 22 is still open, including the farview answer for proven-fixes, and
selftest-all --self-check has not been rerun.

## Step 24 (2026-12-25): part B started, stopped at the context cap (local, not pushed)
Done, committed: interaction-sweep-report --self-check green. It was stale data (merge appended 13 rows after the sweep-* block).
In the same commit: dead regexCases removed (recloud-scripttask-sv, clouded-retry-refs-sv, recloud-boats-auto: no step uses them)
and `switches: ["lostsimkeep"]` on lostsim-nonative-bp / lostsim-nolist-bp. fix-repro-check / fixes-require NOT rerun since.

Left, causes found:
- fix-repro-check: add cloudedleftovers, cloudedrecloudnpccancel, recreatelostsim to `names` in PatchHandlers.cs:153 (code gap;
  needs an agent rebuild). Rerun after: each may then need a repro (no exemption).
- proven-fixes (stale data): farview farscene farwalk farviewcars farscenelease farscenegroup farsceneact farscenepacks
  farsceneyard farschoolbus are default ON by 10aa36bc4f ("Rodney 12-24: all clouding and far-Sim switches are ON for the
  preview", Instantiator.cs ~1209-1223). Remove them from the excluded block of tools/harness/sets/proven-fixes.txt
  (~lines 390-403; their comment lines too). recreatelostsim (ours, default off, never run): add to that excluded block.
- realism (stale data): docs/data/gameplay-preconditions.csv lacks rows sim_census (ContentHandlers.cs:41) and recskip_gate
  (RecSkipGateHandlers.cs:22). Columns: command,handler,states,player_action,realism,preconditions,source,gate.
- swap-stack-audit: RsGateHooks swaps (CloudedRecSkipPlayer.cs) not in the table: `--recompute`, then review each (docs/242).
  Not looked at.
- selftest-all --self-check: not rerun.
Scratch: build/s24.

## Step 25 (2026-12-25): open checks, stopped at the context cap (local, not pushed)
Done and committed: fix-repro-check PASS + fixes-require PASS (89b80916d2); realism --self-check PASS (acb30818b5).

Left:
- swap-stack-audit (still FAIL, table untouched, no hook reviewed for stack shape yet). Found:
  1. `--recompute` crashes: tools/swap-stack-audit.ts parsePatches takes `typeof(GameStates).Assembly.GetType("...BulldozeThisLot")`
     as the target name and byKey builds an invalid regex. Parser needs that form (plus a fixture).
  2. CloudedRecSkipPlayer.cs targets `editTown` / `binCommon` are variables: add TARGET_VARS entries
     (Sims3.Gameplay.EditTownModel, Sims3.Gameplay.BinCommon), else the rows are "not found in the index".
  3. Every gate hook except ResortTypeHook yields in its OWN body (RsGateId > RecSkipEnsureCore.Run > Simulator.Sleep(0)):
     needs kHookYields entries, else the call graph may say "no".
  4. Review: compare each hook with EA's declaration (static/instance, args, return; ilspycmd is installed). PlaceHook,
     NewPlaceHook, MoveRotateHook (`out int rot`) and BinPlaceHook (`ref Sim`) hold a byref across that Sleep: check
     whether such a frame can be in a save [open].
- proven-fixes: not done. Cause and plan in step 24; read proven-fixes.txt's excluded-block meaning first.
- selftest-all --self-check and the final six-check rerun: not run (interaction-sweep-report last green in step 24).
- Rebuild (after the CloudedTravelHold merge): ts3agent package (PatchHandlers.cs names), then repin queues that use it.

## Step 26 (2026-12-25): swap-stack-audit green, RsGateHooks reviewed (local, not pushed)
By-ref across the gate's `Simulator.Sleep`: no code change.
- [verified, decompiled] `TaskStateCollection.WriteTask` saves a by-ref field as a `TaskFieldReference` (`TaskControl.ResolveFieldReference`);
  an unresolved one fails that task's stack only (`SaveFailure`, dropped on load), no bad pointer is written.
- [verified, decompiled] every caller of the four by-ref targets passes a local of its own frame (`rotationCount`, `newActiveSim`).
- [verified, decompiled] the Edit Town / import placement callers run in UI `OneShotFunctionTask`s, which do not implement
  `ISaveScriptObjectStack` (only Gameplay `OneShotFunction` was found to).
- [inferred] so these stacks are not saved at all; native resolve of a by-ref into a caller frame not read in disassembly.
Audit: parser handles `Assembly.GetType("X")` targets (fixture added); `TARGET_VARS` and `kHookYields` entries; 22 rows added
(static/instance, args, return compared with EA's declarations: all match; refusal values are EA failure values). Gate and `--self-check` PASS.
Not checked: saved `RsGateId` helper frames (closures) on a task whose stack IS saved (move-in, `Lot.Bulldoze`, resort callers);
whether EA's own bodies yield; whether each persisted caller remaps after a load (helper frames are not on `sSmHelpers`).

## Step 27 (2026-12-25): the six open checks and selftest-all --self-check green (local, not pushed)
- proven-fixes: the excluded block means "default off, not in the set". The ten far-Sim view/scene/walk/school bus switches
  are default ON (10aa36bc4f), so they left the block; NOT added to the set, NOT proven (never run in game).
  recreatelostsim (default off, never run) added to the block.
- selftest-all --self-check: lostsim, nativegate, petstock, recskipensure run.ts compile with csc and were not in
  LOCAL_ONLY (the runner requires it; only `--ci` skips them). Added; all four pass.
- PASS: interaction-sweep-report, fix-repro-check, fixes-require, realism, swap-stack-audit, proven-fixes, self-check.
- Still to do: merge bugfix/travelhold-minors-1225, then rebuild the ts3agent package (PatchHandlers.cs names) and repin
  queues that use it. Not run: incremental selftest-all, --full, gate-check, game.

## Step: RsGateId save risk fixed (2026-12-25)
- See docs/handoff/rsgate-sleep-1225.md. Still red: `waitinglocals` (other helpers, triage elsewhere), `householdexempt`
  (CloudedTravelHold.cs sites, not touched here). Rebuild and repin still to do.

## Step: sleepers save hazards fixed (2026-12-25)
- travelhold-minors (c9b35f6a31) merged; householdexempt green. Four sleeping-frame hazards fixed (docs/handoff/sleepers-triage-1225.md).
- Still red: `waitinglocals` (harmless/legacy helpers; next: make the audit rule precise, no allowlisting), `hookbodies`
  (UdDescHook.InstHook and OffHook differ from v0.3.5 with no kept body; UnloadDesim.cs, changed by the fold before this step: keep the released
  bodies or list them with a proof). FhsDue still open. Rebuild, repin, incremental selftest-all, gate and game run still to do.

## Step 5 (2026-12-25): sleeper fixes, stopped at the context cap

Nothing compiled or run in game.

Done:
- `UdDescHook.InstHook_v035` / `OffHook_v035` keep the released bodies (3471db9e33). hookbodies vs v0.3.5 PASS. Checksum landing not checked with built DLLs (`ssremap --dll --old`).
- FhsDue: path confirmed in code (Ft4DueWake > Ft4Wake > sFt4.Wake > Ft4Ops.Rebuild > Instantiate > FiEnter). The walk and wake loops are helpers with no FhsHeap local; a description another path is building counts as `Going`, so a T4 rebuild never reaches FiEnter's wait (52dc61e044 and the next commit).

Not done: the waitinglocals audit rule (tool unchanged, test FAIL, 84 findings).

Findings for the next agent:
- hookbodies vs v0.3.6 (`--base=v0.3.6`) FAILS: 113 changed methods (PosHook, GoHomeHook, BtWho, BtStart, AsyncEligible, MtHooks, RhHh* and more) plus `RouteBackoffHook.UbwPreSim#locals`. v0.3.6 has no clouding; which of these can sleep is not judged. The default base is v0.3.5 only.
- Audit rule: only type rules are sound with the current tool. (a) struct `List/Dictionary+Enumerator` whose type args pass; (b) closure type that is the only one in its declaring type and whose fields pass. "Local assigned after the sleep" is NOT sound on known sites only: the existing rule also covers EA calls that sleep, which the tool cannot see (a dead local keeps its value in the frame).
- Possible hazard, triage called it harmless: `FpSleep`, `FpInline`, `FpRestore` hold an `FpOps` local over `Fp.Unpark` / `FpRestore`, and a restore "can yield (the line-8 fallback)" (FarHoldSims.cs comment at FhsDue). Not confirmed.
- Remaining: if EA's own Instantiate sleeps (deferred age-up) inside a T4 rebuild, FarSimT4Core and Ft4Ops frames are on the stack. Whether a held description can have a pending age-up: not checked.
- `FhsWakeDue` shows as a new waitinglocals finding (struct `List<ulong>` enumerator); rule (a) clears it.
- `venuepickfast` has no tools/selftest/venuepickfast/run.ts; find its test.

Next: rules (a) and (b) in tools/waiting-hook-locals.ts with a planted bad case (FarSimModel+Rec local, old FpIdle shape) kept failing; judge the remaining findings; v0.3.6 bodies; then build and selftests (item 2 under Next above).

## Step: FpOps and waitinglocals rules (2026-12-25), stopped at the context cap

No build, game run or push.
- FpSleep, FpInline, FpRestore, FpAbandon no longer hold an FpOps across the restore; FpDone no longer holds the FM.Rec across the visit push. Whether those calls wait was not proven either way (EA safe-spot test, interaction push).
- FpOps locals left in FpFrame (FsTask, a plain Task, not saved) and FarSimParkCheck (test code).
- waiting-hook-locals: accepts struct List/Dictionary enumerators with safe arguments and a lone closure class with safe fields; planted bad cases kept failing. waitinglocals findings 84 -> 63, still FAIL.
- PASS: farsimshells (100 s), farsimt4, farsimpark, householdexempt, travelhold, savestacka, savestackb, hookbodies (default base v0.3.5).

Not judged (no proof written, no allow line added): all findings below. Start with FpChecks (FM.Rec and the Motive IEnumerator live over FarSimBuild; triage: Decide returns only kLive/kRefuse there), then DsBeforeSave/DsShort*/SbRunOnce/ThHold/ThWait/DsRepair (save path, own task?), then legacy _v035 bodies and no-sleep lambdas (triage line 19).

```
Fixes+<>c__DisplayClass1f3::<SbRunOnce>b__1e8: this Fixes+<>c__DisplayClass1f3 (closure)
Fixes+<>c__DisplayClass32b::<DsShortRepair>b__323: this Fixes+<>c__DisplayClass32b (closure)
Fixes+<>c__DisplayClass3d1::<ErrorTrapSpreadNow>b__3d0: this Fixes+<>c__DisplayClass3d1 (closure)
Fixes+<>c__DisplayClass5ac::<PwStart>b__5ab: this Fixes+<>c__DisplayClass5ac (closure)
Fixes+B12CnHook+<>c__DisplayClass764::<SingHook>b__763: this Fixes+B12CnHook+<>c__DisplayClass764 (closure)
Fixes+B12CnHook+<>c__DisplayClass767::<BandHook>b__766: this Fixes+B12CnHook+<>c__DisplayClass767 (closure)
Fixes+ErrorTrapSpreadHook+<>c__DisplayClass7a5::<CheckHook_v035>b__7a4: this Fixes+ErrorTrapSpreadHook+<>c__DisplayClass7a5 (closure)
Fixes+ErrorTrapSpreadHook+<>c__DisplayClass7a8::<EtStart>b__7a7: this Fixes+ErrorTrapSpreadHook+<>c__DisplayClass7a8 (closure)
Fixes+ReachAssist::TryResolve: local Fixes+ReachResult (own class); arg ReachPolicy (own class)
Fixes::BuApproach: arg Fixes+BuCase (own class)
Fixes::CompactGo: local Fixes+CpRecord (own class)
Fixes::CpRhIn: arg Fixes+OjsRhWait (own class)
Fixes::DsBeforeSave: local KeyValuePair`2<ulong,Fixes+DsRec> (own class); local UnloadDesimCore+SaveRule (own class); local UnloadDesimCore+SaveTry (own class); local UnloadDesimCore+SaveCount (own cl
Fixes::DsPetTick: local Fixes+DsRec (own class)
Fixes::DsRepair: local ClearNpcCore+ThrewFn (own class); local Fixes+<>c__DisplayClass35b (closure)
Fixes::DsResumeTick: local List`1<KeyValuePair`2<ulong,Fixes+DsRec>> (own class); local KeyValuePair`2<ulong,Fixes+DsRec> (own class); local Fixes+DsRec (own class); local Fixes+UhTake (own class); lo
Fixes::DsShortRepair: local ClearNpcCore+BodyFn (own class); local ClearNpcCore+UndoFn (own class); local Fixes+<>c__DisplayClass32b (closure)
Fixes::DsShortSave: local ClearNpcCore+BodyFn (own class); local Fixes+<>c__DisplayClass312 (closure); local Fixes+<>c__DisplayClass30e (closure)
Fixes::EtSleep: arg Gate (own class)
Fixes::FpChecks: local FarSimModel+Rec (own class); local IEnumerator`1<Motive> (enumerator)
Fixes::LfsWait: arg Fixes+LfsCase (own class)
Fixes::OjsRhWaitLoop: arg Fixes+OjsRhWait (own class)
Fixes::OwInventoryPass: local Fixes+<>c__DisplayClass544 (closure)
Fixes::PenWait: arg Fixes+PenPred (own class)
Fixes::RcSaveWait: local Fixes+RcSaveIn (own class); local List`1+Enumerator<Fixes+RcSaveIn> (own class); arg List`1<Fixes+RcSaveIn> (own class)
Fixes::RcSliceStep: local Fixes+RcSlice (own class)
Fixes::SbRunOnce: arg SaveBarrierCore+Write (own class); local SaveBarrierCore+Act (own class); local SaveBarrierCore+Pass (own class); local SaveBarrierCore+Write (own class); local Fixes+<>c__Displa
Fixes::SjcBegin: arg Fixes+SjcCase (own class)
Fixes::SrGrace: local Fixes+BuCase (own class)
Fixes::StageNear: arg Fixes+StageLeadIn (own class)
Fixes::ThHold: local CloudedTravelHoldCore (own class); local SaveRun (own class)
Fixes::ThWait: local SaveRun (own class)
Fixes::UdTick: local Fixes+UdWalk (own class)
Fixes::UfHold: arg Fixes+UfGhostLine (own class)
Fixes::WaitWhileFrozen: arg Gate (own class)
```

## Step: judging the 63 waitinglocals findings (2026-12-25), stopped at the context cap

No finding judged safe or fixed yet (all 63 open). `waitinglocals` still FAIL, 63 lines, same count after the tool fix below.
No product code, build, game run or push. hookbodies, savestacka, savestackb, householdexempt not rerun (their inputs did not change).

Save rule, read in the decompiled ScriptCore [verified]:
- Only `ScriptObjectGroup.PreSave` calls `SaveObjectStack`, for keys that are `ISaveScriptObjectStack`; no ScriptProxy = -1.
- `PersistedClass.Init`: a type named `<...` is refused when its declaring type has more than one nested CLASS named `<...`
  (iterator classes count too, not only DisplayClass). The reader picks the only one. So the lone-closure rule holds;
  the tool counted DisplayClass only. Fixed (stricter). A planted case with one closure plus one iterator is not written yet.
- `PersistWriter` writes a method named `<X>b__n` as `<X>`; `PersistReader` gives up when two methods match. So a sleeping
  lambda frame with a sibling lambda in the same method fails to restore even with a lone closure [verified read; no finding judged on it].

Callers (our side only, direct calls and ldftn; scratch `build/wl/who.ts`, `ROOTS=1 node build/wl/who.ts x`; build first with
`TS3_REF_DIR=<main>/game-copy/assemblies TS3_BUILD_DIR=build/wl node tools/setup/build-fixes.ts`):
- Only from `CbTask.Simulate` (our plain Task, not saved by the rule above): RcSliceStep, UdTick, DsResumeTick, DsPetTick.
  Likely safe; allow lines not written. DsRepair is ALSO reached from the save path, so not this group.
- FpChecks: roots include `LoopIdleHook.IdleHook` (FpIdle > FpSleep > FpInline), `FhAlarmHook.SimHook`, `FhsLevelHook.*`,
  `FsnPark.Wake`, so it can be on a saved stack if anything in it waits. Triage's "kLive/kRefuse only" covers Decide, not the
  rest of FarSimBuild. Fix is cheap: move the FM.Rec and Motive loop work into helpers that do not call FarSimBuild.
- Save path (SbRunOnce, its lambda, DsBeforeSave, DsShortSave, DsShortRepair + b__323, DsRepair, RcSaveWait, ThHold, ThWait):
  roots are `CbSaveHook.SaveGameHook/SaveTravelHook`, `ShuffleboardCheck` AND `ThHooks.BoardHook/EditHook/HomeHook`.
  `ThWait` starts `ThTask` and `HomeHook` starts `ThHomeTask` (OneShotFunctionTask, plain, not saved). Not yet read: which of
  the hook paths call ThTry/SbRun inline on the Sim's stack (`ThWaitTry`, lines ~146-175: when the caller cannot yield it may
  run ThAttempt itself, and then it does not sleep). If every sleeping run is on ThTask/ThHomeTask or a plain SaveGameTask,
  the whole group is safe apart from ThWait itself (SaveRun.Resume is an int, so check its two locals only).
- CompactGo: root `CompactSaveTaskHook.TaskHook` = OptionsModel.SaveGameTask (triage: plain task).

Next: ThWait/HomeHook read, then FpChecks, then the CbTask-only allow lines (each proof naming the single root).

## Step: waitinglocals judging, part 2 (2026-12-25), stopped at the context cap

Counts of the 63: 0 safe, 0 fixed, 0 confirmed risk, 63 open. No product code changed.
- Planted test for the lone-closure count added (f64a26f2fe); it fails with the old DisplayClass-only count. `waitinglocals` still FAIL.

ThWait / HomeHook [verified, our source]: all hold work that waits runs on `ThTask` / `ThHomeTask` (plain OneShotFunctionTask). `ThWait` runs
`ThAttempt` inline only when `CheckYieldingContext(false)` is false (that context cannot sleep, [inferred]). ThWait's own `SaveRun outer`
is assigned only in that branch; easiest fix: move the branch into a `ThOnce(why)` helper, then run hookbodies (frame layout changes).

Who calls EA SaveGame / SaveTravel (callgraph index, call/cv/cons edges; dlg edges listed):
- [verified, decompiled] launched as plain tasks: SwitchWorlds, EditOtherTownSwitchWorlds, SaveGameTask, TriggerSaveAndTravel (Phone and Computer),
  ExitToMainMenu(NoCancelLogout), TransitionToGameStateQuitTask.
- AutoSave is a plain ITask. CASLogic is an IScriptLogic (has a proxy) but does not list ISaveScriptObjectStack [check the interface chain].
- Not read yet: game-state `Startup` roots (Live/InWorld/Build/Buy/Blueprint/PlayFlow/EditTown, run by StateMachine : ITask [inferred]),
  `ShowStage+SetupStage::Cleanup` > TransitionToLiveMode (may be a Sim's stack: read this first), `*[ifaceN]` UI entry points.
- Note: the frozen `SaveGameHook_v034/_v035` bodies say a Sim can be saved asleep in them, so do not allow the save group without those reads.
  Also every frame between SaveGameHook and SaveGameOrig is on the stack during the write itself, not only while asleep.
- Other callers: `DsRepair` also from CbTask; `ShuffleboardCheck` (test) reaches SbRun.

Scratch: build/wl/ea.cjs (callers), up.cjs (roots). `build-fixes.ts` into build/wl exited 1 (see build/wl/build.log, not read); the who.ts
caller tree ran on the DLL already there. Read that log before trusting a new DLL.

Next: SetupStage::Cleanup read, then close or fix the save group; FpChecks (not started); CbTask-only four (RcSliceStep, UdTick,
DsResumeTick, DsPetTick; single root CbTask::Simulate, allow lines not written); rest of the 63.

## Step: waitinglocals, CbTask four and FpChecks (2026-12-25)

- a1c7d812e0: 9 findings in RcSliceStep, UdTick, DsResumeTick, DsPetTick allowed (one caller each down to `CbTask::Simulate`).
- 2f5f8cb3e2: 2 findings in FpChecks fixed (FpRecWhy, FpMotivesInRange). Not in v0.3.4 to v0.3.6, so no old body.
- Real run now: 100 lines = 52 findings + 48 stale allow lines ("matches nothing"); before these commits 111. The "63" in the
  sections above does not match this count.
- PASS: hookbodies, savestacka, savestackb, householdexempt. `waitinglocals` still FAIL.
- Next: judge the 52 (save-path group separately), then remove the stale allow lines.

### Save rule correction and parallel read-only trace of the save group (2026-12-25)

- Correction: `ScriptObjectGroup.PreSave` is not the only writer of saved stacks. The native per-lot-object walk also calls
  `SaveObjectStack` (docs/handoff save-stack-g5-1220.md:11, not re-read natively), and Sims are saved that way, since Sim does
  not implement `ISaveScriptObjectStack` (Sim.cs:85, verified). A stack rooted in any Sim or lot object may be saved.
  "Not ISaveScriptObjectStack" is no reason for an allow line; "every caller roots in a plain task (CbTask etc.)" still is.
  The 9 lines of a1c7d812e0 root in CbTask, so they stand.
- `SetupStage::Cleanup` safe: it transitions only in Build/Buy/Blueprint (ShowStage.cs:513), and PromptedSave never saves there
  (InWorldState.cs:736); that it runs on the Sim's stack is [inferred].
- `Startup` roots safe: `StateMachine::Simulate` is a plain ITask; the SetState step to Startup is [inferred].
- HomeHook safe: only starts ThHomeTask. `_v034`/`_v035` comments: precaution, no path found.
- ThWait can be saved asleep: BoardHook > ThWaitTry > ThWait > Sleep (that the caller is a Sim rests on our comment,
  CloudedTravelHold.cs:295). The frame should save, since `outer` is null and `Resume` holds one int [inferred]. Hardening for
  a later agent: move the inline branch into a helper, then hookbodies.
- ThAttempt inline "cannot sleep" stays [inferred]: with YieldingDisabled it still reaches native SleepImpl (Simulator.cs:292,454).
- Not checked: `Passport::Notify` (Passport.cs:378, native callback that saves without a yield check, stack undetermined); UI
  roots VerifyHost, PuckCommon.cs:452,465, OptionsModel.cs:566; CASLogic > ReturnFromCAS; callers of FinalBoardingCall and EditWorld.

## Step: waitinglocals stale lines and travel hold (2026-12-25), stopped at the context cap

- Count: the last run before the CbTask/FpChecks commits was 111 = 63 findings + 48 stale lines, so "63" was right for findings.
- 830aef339c: the 48 "matches nothing" lines removed. Every method is still in the DLL and checked, with the same local: the type now
  passes the tool's two type rules (42 struct List/Dictionary enumerators, 6 lone closure classes). The tool is not blind.
- 11c27221a3: ThWait's one-try branch is `ThOnce`; `SaveRun.Hold()` replaces the `SaveRun outer` local in ThOnce and ThHold;
  `CloudedTravelHoldCore` is a struct. 3 findings closed (52 -> 49). Not in any released body (hookbodies PASS).
- PASS: hookbodies, savestacka, savestackb, householdexempt, travelhold, saveaudit. `waitinglocals` FAIL: 49 findings, 0 stale.
- No allow line added. Nothing run in game.

Open 49, by root (call and ldftn edges inside our DLL only; `build/wl/roots.ts`, `ROOTS=1` after writing build/wl/run.log).
EA callers of the hooked methods were not read, so whose stack it is is not proven for any of them.
- Save path (SaveGameHook / SaveTravelHook / ThHooks): SbRunOnce and its lambda, RcSaveWait, DsBeforeSave, DsShortSave,
  DsShortRepair and b__323, DsRepair (also CbTask). Needs the untraced EA callers listed above.
- Interaction-looking hooks, likely a Sim's stack [inferred], so likely real risks to fix in code: PenWait (arg PenPred),
  StageNear (arg StageLeadIn), CpRhIn / OjsRhWaitLoop (arg OjsRhWait), UfHold (arg UfGhostLine), LfsWait (arg LfsCase),
  BuApproach / SrGrace / SjcBegin / TryResolve (BuRouteHook), SingHook / BandHook lambdas, PwStart lambda.
- WaitWhileFrozen and EtSleep (arg Gate), OwInventoryPass, the ErrorTrapSpread lambdas, CompactGo: several hook and task roots.
- Not tried: `tools/waiting-hook-sleep.ts --emit-allow` printed no allow lines (build/wl/ns.txt); read its output before relying on it.

Next: PenWait, StageNear, OjsRh and UfHold arguments to plain values (check hookbodies for `_v035` callers), then the save group.

## Step: StageNear and SrGrace plain values (2026-12-25), stopped at the context cap

- Fixed 2 (49 -> 47, 0 stale): `StageNear` takes `bool leaving` in place of a delegate; `SrGrace` reads its BuCase in `SrGraceEnd`.
  `GoHomeHook.Stage` changed, so the v0.3.5 body is kept as `Stage_v035` with a `StageLeadIn` overload for it alone.
- PASS: hookbodies (0 changed), savestacka, savestackb, householdexempt, tripstage, doorseat. `waitinglocals` FAIL, 47. No allow line.
  Nothing run in game, no gate.
- Frozen-only (8; `build/wl/roots.ts`: the only callers are `_v034`/`_v035` bodies; the signature cannot change without changing a
  released body): BuApproach(BuCase), SjcBegin(SjcCase), LfsWait(LfsCase), UfHold(UfGhostLine), PenWait, CpRhIn, OjsRhWaitLoop,
  ReachAssist.TryResolve. Live code already uses the token overloads.
- Allow candidates (4): lambdas of PwStart, ErrorTrapSpreadNow, CheckHook_v035, EtStart are LoopTask bodies (plain task). Check each
  has no other ldftn, then one allow line each naming LoopTask.
- Fix next (4): SingHook / BandHook (inline CnImport, no lambda); OwInventoryPass (closure into a helper that never waits);
  CompactGo (CpRecord local into a helper).
- WaitWhileFrozen(Gate) / EtSleep(Gate) (2): add int stop-kind versions for live callers; keep the Gate ones, CheckHook_v035 calls EtSleep.
- Save group (29, untouched): RcSaveWait, SbRunOnce + lambda, DsBeforeSave, DsShortSave, DsShortRepair + b__323, DsRepair.

## Step: waitinglocals six, partial (2026-12-25), stopped at the context cap

- Fixed: `OwInventoryPass` (delegates built in `OwCollect` / `OwUnits`), `CompactGo` (`CpArm`). 47 -> 45 findings.
- PASS: hookbodies, savestacka, savestackb, householdexempt, travelhold, saveaudit. `waitinglocals` FAIL, 45. Nothing run in game.
- Not committed as code, full diff in `follow-up-fold-waitfrozen-wip-1225.diff` (it also holds the two fixes above; apply by file).
  It compiles and clears Sing, Band, Ow, Compact (43), but `hookbodies` FAILs 6 (v0.3.5 and v0.3.6):
  - `SingHook` / `BandHook`: no path to a yield (docs/data/swap-stack-audit.csv:222-223, not re-proven), so add hookbodies
    allow.txt entries; a kept copy would bring the lambda back.
  - `PetSleepHook.SleepHook`, `OwAlarmHook.PerformHook`, `OverwatchStuckHook.RoutableHook`, `OverwatchSelectHook.SelectHook`:
    need released bodies kept as `_v035` (they call `WaitWhileFrozen(slot, Gate)`).
  - `WaitWhileFrozen(Gate)` / `EtSleep(Gate)` stay as findings either way (frozen bodies land there). The diff only takes the
    delegate off live stacks. `CheckHook_v036` is already in it. Non-hook helpers whose body changes (RunSliced, RunUnits,
    LotCleanupTask, DecayTask, ...) got no kept copy (said to be plain tasks, not proven). `oldframes` not run.
- 4 lambdas (PwStart, ErrorTrapSpreadNow, CheckHook_v035, EtStart): callers proven (only ldftn is the creator, passed to
  `new LoopTask`, which is a plain `Task`, PlayTrace.cs:28). No allow line: `check()` matches `m.id.startsWith(x.id)` and the
  lambda id holds the compiler's closure number, which shifted in the very next build. Needs `stableType` applied to ids too
  in tools/waiting-hook-locals.ts (with a self-test case), then four lines.
- hookbodies `--base=v0.3.6` FAILs on many methods untouched by this step (e.g. MopFloorHook.MoppableHook, UdHooks.GoHomeHook,
  CbLotHook.MoveInHook). The default base is v0.3.5; if v0.3.6 is published, someone must decide which base applies.

## Step: parked waitfrozen diff applied, WIP (2026-12-25), stopped at the context cap

Nothing built or run in game. `hookbodies` FAILs 2 on this commit (default base v0.3.5). `waitinglocals` and the other checks not run.
- Parked diff applied (its Compaction / OwInventoryPass parts were already in) and removed.
- `SleepHook_v035`, `PerformHook_v035`, `SelectHook_v035`, `RoutableHook_v035` added. Source of the four hooks (and of `SingHook` / `BandHook`)
  is equal at v0.3.5, v0.3.6 and e64203296d, so one copy serves both releases. hookbodies reports all four as kept.
- Open: `SingHook` / `BandHook` FAIL. No-yield not re-proven (only swap-stack-audit.csv:222-223). Either prove it from EA's
  `ImportCompositions`, `IPropertyStreamReader.ReadString` and `CnDrop` and add allow.txt lines, or restore the released bodies as
  `_v035` with `CnImport` (their lambdas then return as waitinglocals findings).
- Open: plain-task proof for `RunSliced` / `RunUnits` (callers EaSpread.cs:371,381, OverwatchSpread.cs:442,450), `LotCleanupTask`
  (:436), `PetTask` (EaSpread.cs:529,787, SpreadGate.cs:91), `DecayTask` (:764), `EtPass` (ErrorTrapSpread.cs:236), `OwChainTheirs`
  (OverwatchSpread.cs:527), `OwStartTask` (:292,294,511, SpreadGate.cs:94), DeadRefs.cs:333 and SaveCleanupSpread.cs:91 methods.
  Callers only listed, not classified.
- Open: part 1 (stableType on allow ids in tools/waiting-hook-locals.ts, self-test case, 4 LoopTask allow lines) not started.

## Step: build, hookbodies, helper triage (2026-12-25), stopped at the context cap

- ts3fixes builds clean (tools/setup/build-fixes.ts, 0 `error CS`).
- 905e2817df: hookbodies allow lines for B12CnHook SingHook / BandHook (no sleep, IL call graph). PASS vs v0.3.5.
- Released helper frames with no landing (compareFrames dropped, both bases): DrWaitWhileFrozen, DeadRefSweepRun, RunSliced, RunUnits,
  LotCleanupTask, DecayTask, EtPass, OwChainTheirs, OwInventoryPass, ScWaitWhileFrozen, plus lambdas.
  - Plain LoopTask only (LoopTask never saved per docs/1043 G5, not re-read): DrWaitWhileFrozen, DeadRefSweepRun, ScWaitWhileFrozen,
    LotCleanupTask, DecayTask, OwChainTheirs, EtPass (EtRun runs inline only when mode != Ours, v0.3.5 / v0.3.6 / head).
  - NOT closed: RunSliced, RunUnits, OwInventoryPass. LoopTask paths are safe, but OverwatchSpreadHook.PerformHook enters them whenever
    the global sOwChaining is set, so another caller of Overwatch PerformAlarm during a chain's sleep would sleep on its own stack
    [inferred; such a caller was not looked for].
    Next: add `RunSliced_v035`, `RunUnits_v035`, `OwInventoryPass_v035` (released source equal at v0.3.5 and v0.3.6, one copy each;
    text via `git show v0.3.5:mods/ts3fixes/src/{EaSpread,OverwatchSpread}.cs`), or prove no such caller.
  - Other dropped lambdas (56 at v0.3.5, 63 at v0.3.6) not classified one by one.
- Checks on 905e2817df: waitinglocals FAIL (43 finding lines, 0 stale; includes kept Gate overloads EtSleep / WaitWhileFrozen);
  oldframes FAIL 1 per base (GoHomeHook `<Stage>` lambda resumes in Stage_v035's lambda, can sleep yes; file not touched by the WIP);
  hookbodies, savestacka, savestackb, householdexempt, travelhold, saveaudit, compaction, overwatchnotice, overwatchspread PASS.
- Not done: part 1 (stableType on allow ids), save-path group, 8 released bodies, `--base=v0.3.6`. No game run, push, gate.

## Step: stable allow ids, 4 LoopTask lines (2026-12-25)

`check()` now normalizes `DisplayClass` and `>b__` numbers on allow ids; a line with such numbers that covers two methods or two closure types FAILs and allows nothing. Self-test cases in waitinglocals/run.ts (`PlantedLambdas`). Allow lines added: lambdas of PwStart, ErrorTrapSpreadNow, CheckHook_v035, EtStart. None for LoopTask itself (no finding names it).

waitinglocals: 43 finding lines, 0 stale before; now 41 finding lines + 1 ambiguous allow line, 0 stale. hookbodies and savestacka PASS. Nothing built for release, gated or run in game.

Remaining by cause:
- Ambiguous line (1 + 2 findings): `SwePortalHook::StartHook_v035` allow line covers two closure classes (the old match allowed both silently). Decide: a way to write "all closure classes of this method" (for example a literal `DisplayClass*` in the line), or a narrower tool rule.
- Save path group (28): RcSaveWait, SbRunOnce + lambda, DsBeforeSave, DsShortSave, DsShortRepair + lambda, DsRepair.
- Frozen-only callers, signature fixed by released bodies (9): BuApproach, SjcBegin, LfsWait, UfHold, PenWait, CpRhIn, OjsRhWaitLoop, ReachAssist.TryResolve.
- `Gate` overloads that frozen bodies land in (2): EtSleep, WaitWhileFrozen.

## Step 14 (2026-12-25): oldframes naming, StageNear restore, x2 allow line

Built ts3fixes (not registered); oldframes, hookbodies, savestacka, savestackb PASS; waitinglocals FAIL with 41 - 2 = 39 findings. No selftest-all, gate, game run or push.
- old-frames.ts `plain()` also strips `_v<digits>` before `>`. Same type and signature are still required; locals, stack and callees are still compared.
- TripStage.cs: the released `StageNear(..., StageLeadIn)` body is back (v0.3.5 = v0.3.6 text). Released rabbit-hole and lot trips passed a null delegate and sleep in StageHold, so that frame is saveable. A non-null delegate's saveability is unproven. Only `GoHomeHook.Stage_v035` calls it in the source. As released, it has no clouded teleport gate (`TgRefuse`): a resumed frame places the Sim without it (StageFind picks street points, inferred never on a clouded lot). waitinglocals reports no StageNear finding (not checked whether it discovers the method).
- waiting-hooks.txt: `x2` for SwePortalHook::StartHook_v035. Both closure classes belong to that method only. Released builds also had two closure classes in SwePortalHook, so (inferred, docs/51 I-873-4) the game could not write them into a save.
- RunSliced, RunUnits, OwInventoryPass: no _v035 copies needed; drop from open items. Reported by a static agent from the IL of NRaasOverwatch.dll, not verified here: RestartAlarm hands OnTimer to NRaas Common/AlarmTask, whose OnTimer only calls FunctionTask.Perform, so TimerHook starts on a fresh FunctionTask (not ISaveScriptObjectStack, stack never saved); chain, spread and LotCleanupTask run in LoopTask : Task, also unsaved; Overwatch.OnTimer holds the only PerformAlarm call; OverwatchSpread.cs and OverwatchSpreadCore.cs are identical in v0.3.5 and v0.3.6. Not checked: other Overwatch builds, third-party mods calling OnTimer from a saved task.

## Step: save-path waitinglocals group traced, no allow line yet (2026-12-25), stopped at the context cap

No code or allow-list change. waitinglocals still 39. Scratch `build/wl/callers.ts <dll>` prints the reverse call graph of the group.

Rule that decides it [verified, decompiled]: `ScriptCore/LoadSaveManager.cs:416-421` `SaveObjectStack` returns -1 without a proxy;
`OneShotFunctionTask : Task` and `UI/OneShotFunctionWithParams : OneShotFunctionTask` are plain tasks (only `OneShotFunction` is
`ISaveScriptObjectStack`). So if every task that reaches a frame is plain, no save writes it, and overlapping saves do not matter.

Task roots of all six (IL call graph, delegates included):
- `SaveGameHook` <- `OptionsModel.SaveGameSynchronous`: async `SaveGameTask` on OneShotFunctionWithParams (plain); synchronous
  callers LiveModeState.cs:210 (`Startup`) / :229, Passport.cs:378 (`Notify`) / :935, PassportModel.cs:313 (`AcceptHostSimYesNoPopup`)
  / :293, PuckCommon.cs:452, 465.
- `SaveTravelHook` <- GameStates.SwitchWorlds / EditOtherTownSwitchWorlds, all `new OneShotFunctionTask` (:1309, :1363, :1483).
- `ThTask`, `ThHomeTask` (hold, SbRunOnce): delegates of ThWait / HomeHook; `ThHomeHold` <- ThHomeTask.
- `CbTask : Task` (CloudedBorn.cs:2922) -> UdTick -> DsPetTick -> DsRepair.

Open before allow lines:
1. Host task of the direct synchronous callers (:210 Startup, Notify, AcceptHostSimYesNoPopup, PuckCommon): UI, native or game
   state callbacks, plain by docs leg 3 [inferred], not proven. A mod calling `SaveGame(true)` from a Sim interaction is not excluded.
2. Check `new OneShotFunctionTask(ThHomeTask)` / `(ThTask)` at the AddObject sites (grep found CloudedTravelHold.cs:469 `sThHome = Simulator...`, not read).
3. Then add one allow line per finding (RcSaveWait, SbRunOnce + lambda, DsBeforeSave, DsShortSave, DsShortRepair + lambda, DsRepair).
   `%TEMP%/waitinglocals-triage-1224.md` leg 3 judged the save path SAFE on the same rule.
Frames live across EA's write (SbRunOnce, SbRun lambda) are on the saving task itself, covered by the same rule, not by sleep order.

## Step: save-path waitinglocals group allow-listed (2026-12-25)

28 findings (26 allow lines, two `x2`) cleared; `waitinglocals` 39 -> 11. Proof block "SAVE ROOTS" in `tools/selftest/waitinglocals/waiting-hooks.txt`.
- Hooks are on `LoadSaveManager.SaveGame` / `SaveTravel` (CloudedBorn.cs:412-413), so NRaas Traveler `GameStatesEx.cs:1599,1716` also reaches `SaveTravelHook` (FunctionTask, plain). The older root list missed this.
- [verified] roots: reverse IL graph `build/wl/callers.ts build/Ts3Fixes.dll` plus decompiled callers. No host is a `OneShotFunction`.
- [inferred] UI, dialog and social-features callback hosts (not a `OneShotFunction`); NRaas Traveler's own callers of `SwitchWorlds` read by grep only.
- Limit: a third-party mod saving synchronously from a `OneShotFunction` or alarm would write these frames.
- Results: `waitinglocals` FAIL with the other 11; `hookbodies` PASS (v0.3.5, 0 changed); `oldframes` 0 FAIL. `waitinglocals` builds its own dll from this tree. Not run: selftest-all, gate, `hookbodies --base=v0.3.6`, game.

## Step: the last 11 waitinglocals findings (2026-12-25): 3 recorded, 8 left red

`waitinglocals` FAIL with 8, no stale line. `hookbodies` PASS (v0.3.5), `oldframes` 0 FAIL. No code change. Not run: selftest-all, gate, game.

Recorded (block "RELEASED CALLER NEVER SAVED" in waiting-hooks.txt): `SjcBegin(SjcCase)`, `TryResolve` local `ReachResult`, `TryResolve` arg `ReachPolicy`.
Premise: docs/51 I-873-1 (the game refuses a class of ours).

Method used: released DLLs built from `git archive v0.3.5|v0.3.6 mods tools native/ts3native` into `build/wl/rel-<tag>` (absolute `TS3_BUILD_DIR`,
`ref/` and `refs/` copied into its `out/`); scratch `build/wl/zz_tmp_pre.ts` + `zz_tmp_sleep.ts` (copy into `tools/` to run) lists each released
caller's call sites, sleep class and own-class stores in IL order.

Left red, each with what blocks a proof (all helpers are reached only from released bodies, verified by IL call graph, except the Gate pair's live
namesakes which use int stop kinds):
- `BuApproach`: `RouteUse_v035`/`_v034` call `WhsBegin` and `BuBegin` with the case still null; both are sleep class "yes".
- `LfsWait`: `LfsAfterPlan` calls `LfsFailed` (yes) before the case is stored.
- `CpRhIn`, `OjsRhWaitLoop`: `WaitHook` calls `OjsRhBegin` (yes) before `w` is stored.
- `UfHold`: `UfPre`/`UfArrive`/`UfGhostCut` call may-sleep helpers (`UfGhostHandOff`, `UfHandOff`, `UfVerdict`, ...); order around a null line not judged per path.
- `PenWait`: the argument is a delegate (`PenPred`). I-873-4 says the game persists delegates, so an old save may well hold this frame; the finding
  may be tool strictness, not proven either way.
- `EtSleep(Gate)`, `WaitWhileFrozen(int, Gate)`: same delegate question (`Gate`); frozen bodies land in these frames.

Possible next step: every "yes" above has a witness ending `Sim::get_FullName > SimDescriptionCore::get_FullName > ..9 >
CauseEffectService::CreateTimeTravelerSim > Simulator::Sleep` (BuBegin, WhsBegin, OjsRhBegin, LfsFailed; `--no-dlg` not tried). That is probably the
call graph over-approximating (inferred). Reading that chain in EA's code could close `BuApproach`, `CpRhIn`, `OjsRhWaitLoop` and `LfsWait`; each caller's
other calls then need the same look. The delegate four need a runtime or decompiled check of delegate persistence with an own-class target.


## Step: six allow lines (2026-12-25), stopped at the context cap

- waitinglocals: 8 -> 2 findings (`LfsWait`, `UfHold`), 0 stale. Allow lines for PenWait, EtSleep(Gate), WaitWhileFrozen(int,Gate),
  BuApproach, CpRhIn, OjsRhWaitLoop (docs/51 section 878, and I-873-1 of the docs/1016 table: the id is used twice, also by the docs/1056 row; not renumbered).
- Still inferred: the refusal chain was not re-traced to the frame writer (rests on ledger I-873-1); IL equality of the Gate bodies was
  judged from source, not by IL hash; docs/51 I-878-1, I-878-2 not run in game.
- Source pass later (mods/ not touched): the SpreadGate.cs comment "reached only through EtSleep(Gate)" is wrong
  (released lambdas and static callers reach `WaitWhileFrozen(int,Gate)` too).
- `UfHold` stays red: a v0.3.5 stack there is dropped, not misread (825-byte and 10-byte released bodies missing); `UfPre`, `UfArrive`,
  `UfGhostCut` changed since v0.3.6 without `_v036` copies, so v0.3.6 stacks sleeping there are dropped. Fix with the hookbodies pass
  (as reported by the main agent; not re-verified here).
- NOT done (next): (a) `buildGraph` edge cut: drop only edges to `LocalizeString(string,object[])` from `SimDescriptionCore::get_FirstName`,
  `get_LastName`, `SimDescription::GetLocalizedFullName` (proof and working version: build/wl-fullname/sleep2.ts, one line), plus a test
  that fails if those bodies pass non-strings; rerun users (managed-callgraph.ts, old-frames*.ts, waiting-hook-callees/locals.ts).
  (b) DONE: `LfsWait` allow-listed (docs/51 I-878-3). mCallbackId0/1 are EA `Sim.PillowFight` fields and the wait does not touch them.
      `waitinglocals` now reports only `UfHold`.

## Step: source pass 1 for saved frames (2026-12-25)

Added: `RevertHook_v036`, `AddHook_v036` (PfLazyHook), `UfPre_v036`, `UfArrive_v036`, `UfGhostCut_v036`, `UfHold_v035`
(the 825-byte ghost-line body, with `UfGhostStep` / `UfGhostSnap` line overloads that call the token versions).
`ssremap --tag v036` against a local build of tag v0.3.6: 6 of 6 kept bodies match and are unique (includes CheckHook_v036).
`UfHold_v035` passes `--tag v035`. Compared with source builds of the tags, not with the published DLLs.
Allow: `LsfFruitHook.ExtendHook@v0.3.6` added; the three stale `UfPre/UfArrive/UfGhostCut@v0.3.6` lines removed.
SpreadGate.cs comment fixed: the `Gate` overload is also called directly by `SleepHook_v035`, `PerformHook_v035`,
`SelectHook_v035` and `RoutableHook_v035`, not only through `EtSleep(Gate)`.

Results: hookbodies v0.3.6 FAIL (rows 114 to 111), v0.3.5 PASS; oldframes PASS (0 FAIL, both bases); waitinglocals FAIL 1
(`UfHold(.., UfGhostLine)`, the same row as before).

Not added, needs a decision:
- `GhostHook_v036`: its checksum equals the released v0.3.5 / v0.3.6 `BfxSingedHook.AddHook`. With the copy in, oldframes
  FAILs: a singed-buff frame resumes in the ghost hook (can sleep: yes). Row stays red, no allow line.
- `UfHold` 10-byte body (3-arg): checksum shared with `CbState`, `VnDestOf` and others, so SsRemap refuses it. Stacks
  through the 3-arg overload (lot trip, far hold, unseen boat) stay lost.

Found, not fixed:
- `UdDescHook.InstHook_v035` / `OffHook_v035` do not have the released checksum (0x3dd3dfd, released 0x38a80b1):
  `BeforeEnter` now returns bool, so the copies gain a `pop`. `ssremap --tag v035` FAILs on these two, also before this pass.
  A void `BeforeEnter` wrapper fixes the checksum, but the two released bodies share one checksum, so SsRemap would still refuse.

## Step: source pass 2 for saved frames (2026-12-25)

`_v036` copies added: GoHomeHook, PosHook, WbCompleteHook, RequiredHook, PassHook, CreHook, StartHook, AddSupHook, AlwaysHook,
FixHook, SetLotHook, PlayExistingHook, PlayBinHook. All 13 match the released checksum and are unique in both DLLs
(`ssremap --tag v036`: 19 of 19; local build of tag v0.3.6, not the published DLL).
Helpers: `UdReleasedCalls.BeforeEnter` (void, so no `pop`), `MtReleasedStubs` (static call forms of the two MtHooks stubs, on a
base class so `Patch` still finds one stub per name). GoHomeHook now names `Fixes.BeforeEnter` (same opcodes).
`UdDescHook.PosHook` stays red in hookbodies: its copy calls `UdReleasedCalls.BeforeEnter` by class name (an unqualified name
there would also rebind `InstHook_v035`, left alone). Checksum and oldframes are right; no allow line.
Allow: the five proven no-sleep hooks in hookbodies; five frozen-copy lines in waitinglocals `waiting-hooks.txt`
(AlwaysHook_v036, FixHook_v036 x2 types, CreHook_v036, StartHook_v036).

Results: hookbodies v0.3.6 FAIL rows 111 to 94 (93 changed bodies, 1 local-types), v0.3.5 PASS; oldframes 0 FAIL both bases;
waitinglocals 1 (UfHold). Not run: full selftest-all, other selftests, game.

## Step: groups A and B of the v0.3.6 old-save check (2026-12-25)

- waitinglocals: the five frozen-copy lines from 8ec3f51d93 did not hold (a copy that receives a resumed frame is a live stack). Four replaced by the I-873-1 argument (value assigned before the first sleepable call, never reassigned; relies on that inferred rule). FixHook_v036 RhHeld removed: assigned after FixOrig and d.FullName may sleep. waitinglocals now reds FixHook_v036 RhHeld and UfHold.
- The same own-class reasoning is used by the older `_v035` frozen-copy lines in waiting-hooks.txt: not re-checked.
- Allowed: 25 Orig stubs, 16 cannot-sleep hooks (+6 #locals), 3 FtaHook, UbwPreSim#locals.
- WildflowerTaskHook.GrowHook not allowed (can sleep). A _v036 copy was tried and reverted: its closure locals red waitinglocals.
- hookbodies v0.3.6: 49 changed rows red, 0 local types; v0.3.5 PASS; oldframes 0 FAIL both bases. No selftest-all, no game run.

Still red:
- DROP-accepted (44): BDlHook.RemoveHook, BSpAcquireHook.AcquireHook, BDvHook.DisposeHook, CbLotHook.MoveInHook, CbLotHook.MoveOutHook, MtHooks.ResetHook, MtHooks.TargetHook, MtHooks.AddrHook, MtHooks.IconHook, MtHooks.IconsHook, MtHooks.WinHook, MtShellHooks.HoursHook, RhHhSchoolHook.AssignHook, RhHhOfficeHook.OfficeHook, RhHhSimHook.LocHook, RhHhSimHook.WorklotHook, RhHhSimHook.GradHook, RhHhStaticHooks.GradHook, RhHhOppHook.ReqHook, RhHhOppMgrHook.SetupHook, RhHhOppMgrHook.TargetHook, RhHhOppMgrHook.DoneHook, RhHhCareerHook.HolidayHook, RhHhCareerHook.LeaveHook, RhHhSchoolLeaveHook.LeaveHook, RhHhManagerHook.JobHook, RhHhManagerHook.SchoolHook, RhHhCarMenuHook.AddHook, RhLiveQueryHook.GetObjectsHook, RhLiveLocHook.LocHook, RhqHelperHook.OfTypeHook, VnQueue.InsertHook, VnService.CreateHook, CbStoneHook.SpawnHook, DrPlDestroyHook.DestroyHook, DoorGenHouseholdHook.AddHook, LeaveJobDisposeHook.LeaveHook, EtdHook.PerformHook, FoLotHook.ReactHook, FoLotHook.DoorHook, SpawnFixHook.TrySpawnHook, QwAddHook.AddedHook, SeasonImposterHook.RegenHook, RouteBackoffHook.BtStart
- E (3): MtShellHooks.NameHook, MtShellHooks.AddrHook, UdDescHook.PosHook
- C (1): LsfGhostHook.GhostHook
- B (1): WildflowerTaskHook.GrowHook

## Step: frozen-copy waitinglocals lines audited (2026-12-25)

No source change. Argument used (inferred, I-873-1/-3): a released save cannot hold a non-null own object in a frame, so a resumed local is one that
really was null; null handling is the released path. The only new risk would be a resumed copy assigning the local later and sleeping (that save is
then refused for the Sim, same as the release). If the writer instead wrote Null for a refused value (not re-traced), this whole argument falls.
- _v036 (AlwaysHook, FixHook masked, CreHook, StartHook): null branch is complete in all four (read in source). masked wording corrected.
- FixHook_v036 RhHeld stays red. In source h is null at FixOrig (assigned after), and the only later sleepable call, d.FullName, holds h non-null.
  A v0.3.6 save resumed at FixOrig runs the same body as released v0.3.6 (ssremap match): no regression. Proposed line, not added:
  `allow Ts3Fixes.Fixes+RhHook::FixHook_v036( Ts3Fixes.Fixes+RhHeld # docs/51 I-873-1 (inferred): h is null at FixOrig; d.FullName holds it non-null, so no save keeps that frame`
- Reworded with a proof: PushHook, FwShower, FwDj, PeBreak x2, VehicleLeg, SpkPlace, RouteJig, RouteReach2 x2, FdkJob, SwCheck, Scl (_v035).
- Left as they were, proof missing. A call before the assignment was not shown sleep-free; a frame resumed inside it assigns the local and sleeps
  holding it, and a save made then is refused for that Sim (it is reset on load): RouteUse WhsCase/BuCase (WhsBegin, BuBegin), RouteReach RuCase
  (RuBegin), RouteView VlCase, RouteSocial SrCase, RouteStuck UnCase (their Begin), RunHook VwfTrip (PlhBefore, ShortcutToLot), WaitFixes SwStat
  (Rf/Sue/Nbp/PpwCallback), OjsRh OjsRhWait (OjsRhBegin), BkRoute BkCase (BkBegin), LdsQueue LswWait (ShsLine, OjsServeLine, CpLineHook),
  LfsAfterPlan LfsCase (LfsFailed). Wording says "never a live stack", which is false for all of them.
- Also left: PenPick, PenSocial (PenPred delegate), SwePortal and ErrorTrapSpread CheckHook (closures): I-873-1 does not cover delegates or closures.
- Not checked: IL, sleep classes of the calls named above, the save writer, lines 125-129 and 141 (other wording), game.

## Step: UdDescHook.PosHook row settled (2026-12-25)

Test limit. hookbodies compares source; `PosHook_v036` differs from released only by the `UdReleasedCalls.` qualifier.
Built DLLs (local tag v0.3.6 and head, `old-frames.ts` `methodsOf`) [verified]: released `PosHook` and `PosHook_v036` have
checksum 6f25fd2a and equal locals, evaluation stack and callee returns; `ssremap --tag v036` 19 of 19 unique.
The helper forwards to `Fixes.BeforeEnter`, the released body plus a bool return. Allow lines: `UdDescHook.PosHook@v0.3.6`
and `#locals@v0.3.6`. No source change.
Results: hookbodies v0.3.6 48 changed (was 49), v0.3.5 PASS; oldframes 0 FAIL both bases; waitinglocals 2 (as before).

Found, not fixed: a frame saved inside `Fixes.BeforeEnter` itself does not land. Released checksum 90afde5a, head c45e0b3a
(bool return), `UdReleasedCalls.BeforeEnter` c5358663. Call graph says it can sleep (over-approximate; whether a save ever
holds it is not checked). Applies to every released caller of `BeforeEnter` (PosHook, InstHook, OffHook, GoHomeHook).

## Step: waitinglocals lines rechecked against the save writer (2026-12-25; static only)

- The writer is read (docs/51 section 879): a non-null direct frame value of a class without a persistable base is refused. Verified, Steam 1.67.
- All 21 lines citing I-873-1/-3 stand (classes checked at HEAD, v0.3.5, v0.3.6: no attribute, no base). Cited as I-881-1/-2; old rows keep their ids.
- Added the FixHook_v036 `RhHeld` line. Same behaviour as released v0.3.6.
- SwePortal StartHook_v035: proof stands (two closure classes; allocation at entry inferred).
- ErrorTrapSpread CheckHook_v035: old wording was wrong (a v0.3.5 save can hold the frame: only closure class then). Harmless, reads nothing after EtSleep.
- Still unproven: PenPick, PenSocial (need the compiler class count of their types and the delegate load path), and the `_v035` lines listed under "Left as they were".
- No defect found, no line removed. waitinglocals: 1 red (UfHold, expected). selftest-all not run.

## Step (2026-12-26): old-save restarts approved, allow lines NOT added yet (stopped at the context cap)

Decisions (Rodney 2026-12-26): the interrupted script may restart once after loading for the 44 v0.3.6 rows, and also for
v0.3.6 NameHook, AddrHook, GhostHook, GrowHook and v0.3.5 second UfHold body, InstHook, OffHook. One exception rule: if the
source shows a restart would lose saved data or harm a household or selected Sim, do not allow that one; list it.

Checked on 99701b2c45:
- `hookbodies --base=v0.3.6`: 48 red rows = the "DROP-accepted (44)" list above + MtShellHooks.NameHook, MtShellHooks.AddrHook,
  LsfGhostHook.GhostHook, WildflowerTaskHook.GrowHook. Count matches.
- `waitinglocals`: 1 red, `UfHold(.., UfGhostLine)`. **Not the old-save question; do not allow.** It is the new build's 4-arg helper
  (UnseenFallback.cs:1085), called only by the kept UfPre_v035, UfArrive_v035, UfGhostCut_v035. When one of those resumes and holds
  a ghost line, this new frame keeps an own-class value while asleep, which the save writer refuses [inferred, read in source].
- v0.3.5 InstHook / OffHook pass hookbodies as "kept" (checksum mismatch shows only in ssremap), so their allow lines are record only.

Next:
1. Harm review of the 48 + 3 released bodies (`git show v0.3.6:mods/ts3fixes/src/...`). Look first at CbLotHook.MoveIn/MoveOutHook,
   RhHh* (career, grade, opportunity state), QwAddHook, DrPlDestroyHook, LeaveJobDisposeHook, DoorGenHouseholdHook, BDvHook.
   Extracted v0.3.6 bodies: build/bodies.txt (scratch, build/bodies.cjs; slow, finished late, not read; check for MISSING rows).
2. Add one line per passing body to tools/selftest/hookbodies/allow.txt, `Class.Method@v0.3.6  restart once accepted, Rodney 2026-12-26`
   (`@v0.3.5` for UdDescHook.InstHook, OffHook, RouteBackoffHook.UfHold); rerun hookbodies (both bases), waitinglocals.
3. Queue pins not started: save-audit-1222 (marked EA, pins Steam), rc1219d2-fpidle-rerun1-1220 and recloud-cancel-npc-1224 (no
   edition). bf3b58a30d was the wrong edition change, 5929c72b4 is right.

## Step (2026-12-26): allow lines added, v0.3.5 UfHold(.., UfGhostLine) path dropped (stopped at the context cap)

- 37e8e5a1e7: 48 bodies + 27 `#locals` lines `@v0.3.6`. Harm review refused none. All 48 IL checksums differ from a local
  v0.3.6 source build [verified], so no old frame resumes with other locals. hookbodies v0.3.6 PASS.
- Dropped from UnseenFallback.cs: `UfHold(.., UfGhostLine)`, `UfHold_v035`, `UfGhostStep(.., UfGhostLine, ..)`,
  `UfGhostSnap(.., UfGhostLine, ..)`, `UfPre_v035`, `UfArrive_v035`, `UfGhostCut_v035`; their 3 waiting-hooks lines removed;
  6 allow lines `@v0.3.5`. Compiles. Note: those three v0.3.5 frames did land before (checksums matched), so a v0.3.5 save
  asleep in an unseen-Sim route hold now restarts once. Report to Rodney. v0.3.6 has no such bodies.
- oldframes PASS (both bases), savebarrier PASS.

Open:
1. waitinglocals: "stale no-sleep proof(s)" (rerun `node tools/waiting-hook-sleep.ts build/_cur/Ts3Fixes.dll --emit-allow`,
   update waiting-hooks.txt, rerun).
2. Queue pins not started: save-audit-1222, rc1219d2-fpidle-rerun1-1220, recloud-cancel-npc-1224.
3. ssremap `--tag v035` FAILs on InstHook_v035 / OffHook_v035 (known, restart accepted).
4. selftests of changed files beyond the ones above not run.

## Step (2026-12-26): waitinglocals, ssremap, two queue repins green; save-audit-1222 left

- waitinglocals PASS (two proof hashes refreshed). ssremap v035/v036 PASS (InstHook/OffHook restart-once listed with checksums).
- hookbodies v0.3.5/v0.3.6, oldframes, savebarrier PASS; repin self-test PASS.
- builds.json: followfold*-ea169 lineage now followfold-ea169 (tools/builds.ts:165).
- rc1219d2-fpidle-rerun1-1220 and recloud-cancel-npc-1224 repinned to followfold1224b, no edition mark (as before).
  recloud-cancel-npc-1224 dry run still exit 2: `V wait-progress` on repro recloud-auto-out-sv (waits #1, #7).
- save-audit-1222 unchanged (edition ea, Steam second-fold pins). ea169 repin fails: package has kCloudedRecordSkip on.
  After the rebuild: make `<set>-ea169-arrive` (kCloudedRecordSkip off), then
  `node tools/harness/repin.ts <set>-ea169 --queues save-audit-1222 --include-pinned`. Steam gate skips this queue.
- Pending with Rodney: f47e44bfd6 (v0.3.5 UfHold_v035 path dropped), not approved.
- No runs left alive.
- recloud-cancel-npc-1224: repro recloud-auto-out-sv waits #1 (progress game_state.sub_state 150 s) and #7 (sameMaxS 150 on the status line) guarded;
  dry run exit 0 (one pin WARN: fixes package older than last source change), test-audit write/start 0. Not run live.

## Decision 2026-12-26: dropped v0.3.5 UfHold resume path approved
Rodney, own words: "Accept the restart: a Sim saved in the middle of such a wait restarts that action once after loading."
Covers UfHold_v035 / UfPre_v035 / UfArrive_v035 (f47e44bfd6); closes "Pending with Rodney" above. Also recorded next to the 6 v0.3.5 allow lines in `tools/selftest/hookbodies/allow.txt`.

## Step (2026-12-26): approval recorded, dev/master merged; stopped at the context cap
- f3b3adb68c: restart approval recorded (above). 3d17aebc4c: merge of dev/master bfdb19e1af (docs kept from both sides, `tools/selftest-inputs.json` merged by check name; no duplicate ledger ids added; dev side changed nothing under native/ or mods/). Nothing built, no selftest run, not gated, not pushed.
- `git remote` fetch needs the token helper (plain fetch answers "repository not found").
- Build scope: ts3fixes and ts3agent (PatchHandlers.cs) changed since followfold1224b (2954cffc34); native changed only in `monothread-test.h`, so the 1224b asi / ini bytes can be registered again under the new set (version read-back stays `0.36.376-followfold1224b`, or rebuild to rename it).
- Rows to mirror in `docs/data/builds.json`: 4 `followfold1224b` + 4 `-ea169` (lineages followfold, followfold-ea169; EA ts3fixes / ts3agent are the Steam bytes). Register followfold lineage with `--no-repin`.

Next: 1) `node tools/setup/build-fixes.ts` (`TS3_REF_DIR=<main>/game-copy/assemblies`), agent build, register `followfold1226` + `-ea169`, and `-ea169-arrive` with kCloudedRecordSkip off (see the `--on`/`--name` variant path near build-fixes.ts:1900); 2) repin rc1219d2-fpidle-rerun1-1220, recloud-cancel-npc-1224 (Steam) and save-audit-1222 (`repin.ts <set>-ea169 --queues save-audit-1222 --include-pinned` with the arrive variant), dry runs exit 0; 3) hookbodies (v0.3.5, v0.3.6), oldframes, savebarrier, waitinglocals, ssremap v035/v036; 4) ts3-rule-reviewer since the last review PASS; 5) selftest-trace --stale, selftest-all --full, mutants, gate-check (another agent's gate-check for bugfix/yumi-vanish-log-1226 and its chain come first); 6) PASS: ff push to dev/master, local master untouched.

## Step (2026-12-26): followfold1226 built, registered, queues repinned
- Built at 836952e0c2: ts3fixes (`--tag followfold1226`, sha 951a561efc17), arrive variant kCloudedRecordSkip off (ed5410cee5c7), ts3agent (11b8fb2b7043). asi / ini = followfold1224b bytes per edition (only `monothread-test.h` changed), so the version read-back stays `0.36.376-followfold1224b`.
- Registered `followfold1226`, `followfold1226-ea169`, `ts3fixes.package.followfold1226-ea169-arrive` (lineages followfold, followfold-ea169); `builds.ts check` OK for all 9.
- Repinned: fpidle-rerun1-1220 and cancel-npc-1224 to followfold1226, save-audit-1222 to followfold1226-ea169 (arrive fixes). `queue.ts --dry-run` exit 0 for all three (cancel-npc: 1 WARN, require regex not checkable). `repin.ts --queues` takes one glob, not a comma list.
- Against the new dll: hookbodies v0.3.5 / v0.3.6, oldframes, savebarrier, waitinglocals, ssremap v035 (70 kept, 2 accepted restarts) / v036 (19 kept) PASS. No new refused row.
- Not run: selftest-all, mutants, gate, game chain, push. No runs left alive.

Next: ts3-rule-reviewer since the last review PASS; selftest-trace --stale; selftest-all --full; mutants; gate-check (after other agents' gate and chain); PASS: ff push to dev/master, local master untouched.

## Step (2026-12-26): review, full selftest; stopped at the context cap, NOT landed
- Rule review of 0c0f324de4..c305435c55: PASS (merge 3d17aebc4c has no `Assisted with AI` line; left).
- selftest-trace --stale done; first --full: 821 PASS / 4 FAIL, all source-shape checks. Fixed in 7529f8d293 and ecae512da6. Second --full started on ecae512da6 (`probe-out/selftest-full2-1226.log`).
- OPEN, blocks landing: ecae512da6 exempts `CloudedWorldTypes.cs:PassHook_v036` in cloudednativeguard. Orchestrator: prove the body cannot reach the unguarded `CloudedNative.Count/Id` after a v0.3.6 load, else fix and drop the exemption.
  Known: (1) its only caller is EA `GameStates.OnArrivalAtVacationWorld`, from `LiveModeState.Startup` (travel arrival, a task that can Sleep, loading screen still up); a saved frame needs a save taken in that window: not proven impossible (allow.txt: sleep path PassHook > CbPageIn > .. RequestState is over-approximate).
  (2) Icalls (live ClRegisterIcs and Born=0 stubs) are registered only at the first viewer code 38 ask (`ClReadyMsg`, clouded.cpp). CbWorldLoaded asks CbLive (CloudedBorn.cs:490, :563); not checked that this runs before a saved frame resumes in every configuration (switch off, cloudedborn off).
  (3) Changing the body to CloudedIc changes its IL: the released frame would be refused (new old-save row, needs Rodney).
  Options: prove the save writer never stores the GameStates task stack; or call CbLive() unconditionally at hook install (safe call, exemption stays, asi-missing case same as released v0.3.6); or Rodney approves dropping/changing the body.
- Then: ts3-rule-reviewer on c305435c55..HEAD, selftest-all --full, mutants (`gate-check.ts --run-mutants <file>` per changed core file), gate-check, ff push to dev/master; local master untouched.

## Step (2026-12-26): PassHook_v036 settled, review PASS
- Exemption is safe, no code change to ts3fixes (no rebuild, followfold1226 builds and pins still hold).
  - Frame resumes: kept body = released v0.3.6 `PassHook` (hookbodies v0.3.6 PASS, ssremap v036 19 kept). Not refused, so it needs no accepted-restart entry (it is on no such list).
  - Which saves: only one taken while `OnArrivalAtVacationWorld` sleeps inside this hook (travel arrival, loading screen up); not proven impossible. Asleep in `PassOrig`: after resume only `sCwtPass` and a log line, no native call. Asleep in `CbPageIn` (needed clouding live at save): the raw `Count/Id` loops run.
  - Those calls: clouding live now = `ClRegisterIcs` at the first lot load (`ClThunk`), as in v0.3.6; off now = stubs at `CbWorldLoaded` > `CbLive` (Apply subscribes it unconditionally, Fixes.cs:629). v0.3.6 has no stubs (`git grep CL_STUB v0.3.6`: none), so never worse than the release. [inferred: world-load handler runs before saved tasks resume]
  - Skipped clouded check: stubs answer Count 0, so no replay and no page-in of born lots; EA's `PassOrig` still runs. No Sim, action or save data lost. No household-specific path in the body. ts3native.asi absent: same as v0.3.6 (the asi-missing follow-up covers it).
- Guard reason written at tools/selftest/cloudednativeguard/run.ts:65.
- Rule review c305435c55..14b6c53f1a: PASS. The commit after it is comment, doc and row-id text only.
- Our I-879-1..4 are now I-881-1..4 (## 881, reservation ledger-881; I-879 and I-880 are used on other branches). The reservation is in this worktree's registry-reservations.json.

### Next: fresh ts3-merger, after v0.3.7's full selftest ends
1. `node tools/selftest-trace.ts --stale` if asked, then `node tools/selftest-all.ts --full` (0 FAIL).
2. Mutants: `node tools/harness/gate-check.ts --run-mutants <file>` per changed core file.
3. `node tools/harness/gate-check.ts --branch merge/follow-up-fold-1224`.
4. PASS: fast-forward push to dev/master with the token helper; local master untouched. Then `agent-merge.cjs finish` for merged branches.
