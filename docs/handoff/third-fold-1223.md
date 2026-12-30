# Third clouding fold handoff (merge/third-fold-1223)

Rodney 2026-12-23: 'We fold everything for it before releasing' (0.4.0-experimental, clouding and far-sim). No cuts: far-take with child and beeper goes in.

Base merge/second-fold-1223 @ 466ddb78bd (another agent lands it; do not touch it). Worktree .claude/worktrees/merge-third-fold-1223.

## Done
1. bugfix/claims-tied-fix-1223, head e1cac88129 (b6ce69256 + gate doc, save matrix queue, csc-shim retry). Merged with `-X renormalize` (without it, false whole-file conflicts). Its game rerun at Lenovo is still owed. Far-take must not ship without it.

Judgement in conflicts:
- RcRouteClear: kept the second fold's rules (RtFeedScan, keepnear tied/situation lines), as docs/handoff/clouding-fold-1221.md already decided. RtCrossesOp kept beside RtFeedScan, used only by the route wait.
- FarSimT4 wake loop: claims-tied body inside the fold's per-id try/catch.
- recloud-free.ts: community-lot NPC cancel first, then the single-lot "ask again".
- registry.md: agent-merge printed COLLISION 9590 (two rows for the same reservation); recheck with registry.ts and drop one.
- docs/416: the branch's 8b is kept as 8b-alt.

## Still to merge, in order (`git merge --no-ff -X renormalize`, one commit each)
2. dev/bugfix/fte-routewait-1222 @ f1dfced203
3. dev/feature/far-take-child-beeper-build-1222 @ a9de7c9329 (contains teen/elder c736968bc; PR #3 7971871373: check tools/harness/repros.json by hand)
4. Save fix fhalarm 153a6b8f7: already in the base, nothing to do.
5. dev/bugfix/farcost-names-1223 @ e90c63b73d; dev/bugfix/savematrix-slot4-r12-1222 @ 8d6ff5f946; bugfix/log-guard-false-refusals-1223 @ 35c68cc28b; bugfix/edittown-save-prompt-1222 @ 69be029a46
6. bugfix/dalexlol-proven-1222 @ 00ba27ac4b (contains merge/v036-into-fold-1222 f0175da676; 453 commits, 463 files: give it a fresh agent). KEEP OR RETURN in STATUS.md: unproven Dalexlol and save-data switches OFF, kBasementGreetHh OFF.
7. duet/second-fold-mutants-1223: not on dev, skipped.
Not to merge: lostsim-recreate-1222, lostsim-petregex-1223, repairlostsim-on-1223, save-trip-hold-1222, project-logo-1223, clear-npc-gametest-1222.

## Checks owed (second fold's full selftest ran meanwhile)
No compile, selftest-all, gate-check, mutants, game run. Only brace counts and `node --check`.
`node tools/harness/recloud-free.ts --self-check` FAILS on the merged asserts (test lines at about 274): fix first.
Then recloud, recloudtrigger, householdexempt selftests, ts3fixes build.

## Also open
List of clouding/far-sim switches still OFF at the final head (for the all-ON build): not started.

## Leg 2 (2026-12-23), stopped at the token limit
Done: recloud-free self-check OK (the two red asserts expected the pre-merge order; the code was right); 8 queues' noMatch lines restored to `<user>/Documents` (queue.ts refused them); 9590 rows deduped. Merged and pushed: 2 fte-routewait, 3 far-take child/beeper, 4 farcost-names (commit "Third fold 4").
Judgement: route wait keeps RtCrossesOp; repros.json keeps the fold's newer festival/statue steps; docs/405 census section is now sec. 34.
Left, same rules: 5 savematrix-slot4-r12 @ 8d6ff5f946, log guard @ 35c68cc28b, paint harness fix @ 69be029a46; then dalexlol-proven (own agent).
Open: `registry.ts check` fails: 9618 (recloud-scripttask, not merged) overlaps far take 9617-9656; the scripttask lane needs new slots (decision: move its reservation). docs/51 duplicate numbers predate this leg. Lane worktrees not removed (`agent-merge.cjs finish` not run).

## Leg 3
registry: recloud-scripttask moved off far take's range. Branch bugfix/recloud-scripttask-refuse-1222 (lane worktree recloud-scripttask-1222, unmerged, not edited) still uses the old numbers in mods/ts3fixes/src/CloudedRecloud.cs:89-90, its handoff and queues; renumber before its merge: 9618 to 9657 (kRcTask), 9619 to 9658 (kRcTaskWalks), 9620 to 9659 (kRcTaskUsMax), 9621 to 9660 (kRcTaskUs). Its registry rows then resolve to ours.
Also inside far take's range and moved the same way (both branches unmerged, not edited, renumber before their merge): bugfix/lostsim-recreate-1222 9622-9629 to 9680-9687 (DesimSave.cs kDsRe = 9622, to 9680); bugfix/save-trip-hold-1222 9630-9632 to 9688-9690, 9633-9635 to 9691-9693, 9636-9638 to 9694-9696 (CloudedBornUrn.cs 9636/9637 literals and the branch's other constants in that range).
Merged in leg 3: 5 savematrix-slot4-r12 (d627e006a4; its docs/405 section is now sec. 35; queue match lines someone to user), 6 log guard (e9cd6245c0), 7 edittown-save-prompt / paint harness (d324af41ae).
Four far-take-teen-elder queues (someone to user): only the two `match` lines changed, rule and `noMatch` unchanged, no regexCases error in `queue.ts --dry-run`. The dry-runs still FAIL preflight because the pinned packages are not reachable from this worktree (game-copy); rerun3 has 6 fails against 4, the extra two not looked at.
Left: bugfix/dalexlol-proven-1222 @ 00ba27ac4b only (fresh agent). `git merge-tree` against d324af41ae shows 10 conflicted files: docs/1024, docs/51, docs/ai-usage.md, docs/data/registry-reservations.json, docs/index.md, docs/registry.md, ts3agent PatchHandlers.cs, ts3native.cpp, tools/harness/repros.json (keyed merge driver refuses: "ours" not in writer's format, 397574 lines vs 398599 expected; reformat before merging or check the text merge by key), hookbodies/allow.txt. Also review switch defaults that merge without conflict (KEEP OR RETURN in repo-root STATUS.md).

## Leg 4 (2026-12-23): merges finished
- "Third fold 8" d5b5ff4e16: bugfix/dalexlol-proven-1222 (with merge/v036-into-fold-1222), pushed. "Third fold 9" 06c537e6d9: duet/second-fold-mutants-1223 @ 69954a52d. merge/second-fold-1223 still 466ddb78bd: nothing to merge. No lane left to merge.
- Switch defaults that only the v0.3.6 side changed (no text conflict), v0.3.6 value taken. Fold value, then chosen: kSeasonsDeadSim true/false; kBasementGreetHh true/false; kBlockedUseHousehold true/false; kReachUseHousehold true/false; kReachUse2Household true/false; kSinkFreeHh true/false; kRhExitShareHh true/false; kShowStageReleaseHh true/false; kShowerPeeHousehold false/true; kShowerPeePlan false/true; kShowerPeePlanHh false/true. No switch was changed by both sides. The ten proven contributor switches are ON; all other rows of docs/handoff/v036-off-and-returned-1221.md are OFF; horsesleepspot, ltwretest, ltwcareerhighest (and hh) OFF; repairlostsim OFF.
- Conflicts: repros.json 3-way by id (1880 rows, 0 field conflicts, no duplicate ids); registry-reservations by row (0 conflicts); registry check 0 problems; docs/51 v0.3.6 entry 873 renumbered 1041.
- Checks run: recloud-free self-check OK, ts3a-raw-addr ok, saveaudit selftest rc 0, JSON parses, brace counts of merged code files, node --check of merged ts. NOT run: any build, selftest-all, gate-check, mutants, game.
- Mutation records from 69954a52d are under probe-out/mutation in this worktree, untracked. Which are stale at this head: NOT determined (log-guard wrongly refused the git ls-tree comparison). Records are named by source blob hash: stale = name matches no blob at HEAD.

## Clouding / far-sim switches still OFF at this head (input for the all-ON build; none changed)
Managed (mods/ts3agent/src/loader/) and ini [Clouded]/[Far] (native/ts3native/ts3native.ini). Selected by name; reason = the comment at the line, cut at 160 chars.

| Switch | file:line | documented reason |
|---|---|---|
| kFarHold | mods/ts3fixes/src/Instantiator.cs:323 | off (docs/346, docs/358): a lot parked in FarHold does not simulate its alarm manager; nothing parks a lot yet (test entry FarHoldDiag only) |
| kFarHoldShadow | mods/ts3fixes/src/Instantiator.cs:324 | diagnostic, off (docs/358): the farhold decision is only counted (1842), the manager is simulated |
| kFarObj | mods/ts3fixes/src/Instantiator.cs:325 | off (docs/350, docs/358): far-object master switch; alone it changes nothing |
| kFarObjLight | mods/ts3fixes/src/Instantiator.cs:326 | off (docs/350 FarLight, needs kFarObj): a lot past 200 m for 30 sim minutes with no Sim on or near it and no household row skips its reaction pulses, zombie cou |
| kFarObjShadow | mods/ts3fixes/src/Instantiator.cs:327 | diagnostic, off (needs kFarObj): the FarLight pass runs and pulses are counted as would-skip (1871-1873), nothing is skipped |
| kFarObjLot | mods/ts3fixes/src/Instantiator.cs:328 | off (docs/350 FarParked, docs/358 §9; needs kFarObj, kFarObjLight, kFarHold): a FarLight lot with no timer due for 30 sim minutes parks with far-object state; i |
| kFarObjLotShadow | mods/ts3fixes/src/Instantiator.cs:329 | diagnostic, off (docs/358 §10; needs kFarObj, kFarObjLight): lots that would park get a record and a timer snapshot, nothing is parked; wins over kFarObjLot |
| kFarObjApply | mods/ts3fixes/src/Instantiator.cs:330 | off (docs/358 §12, FO-7; needs kFarObjLot): a parked lot skips the due timers of food spoilage, dish dirt and trash age, and applies their FO-6 model at promote |
| kFarFo6Oracle | mods/ts3fixes/src/Instantiator.cs:331 | fo6oracle, diagnostics only, off (on per test job): at a clouded page-in, FO-6 predicts food / dish / trash state and `fo6-oracle:` logs where our catch-up diff |
| kFarObjFire | mods/ts3fixes/src/Instantiator.cs:332 | off (docs/358 §18, FO-11; needs kFarObjApply): a parked lot skips a lit fireplace's catch-fire check when EA's AddFire gate is false there and no household Sim  |
| kFarObjPulseProbe | mods/ts3fixes/src/Instantiator.cs:333 | diagnostic, off (needs kFarObj): every 16th lot pulse is timed by docs/322 distance band (1885-1895) |
| kCloudedHomesKeepOccupied | mods/ts3fixes/src/Instantiator.cs:1057 | clouddesimkeep (DesimReturn.cs): second mark pass, save-complete, docked houseboats and the in-play trigger leave a home loaded while a resident is on it or wai |
| kUnloadDesimHomeWake | mods/ts3fixes/src/Instantiator.cs:1062 | unloaddesimhomewake (FarSimT4.cs Ft4Frame, gap2-rerun4, docs/405 §23): a clouding far take (no placeholder) held while its home is in (not clouded) wakes as an  |
| kUnloadDesimFarBlock | mods/ts3fixes/src/Instantiator.cs:1063 | unloaddesimfarblock (FarTake.cs UhTick, docs/410 S4): a taken visitor is held at its home (next far block), not at its spot on the clouded lot; OFF until it pas |
| kFarSimOccult | mods/ts3fixes/src/Instantiator.cs:1066 | farsimoccult (FarSimWho.cs): ON lets occults and aliens go far; OFF until a round-trip repro passes |
| kFarSimRing | mods/ts3fixes/src/Instantiator.cs:1069 | farsimring (FarSimRing.cs, FS-11 of docs/340): near scan, ring go-lives and the per-frame go-live / go-far budget of the live far driver; the T3 picks of farsim |
| kRepairLostSim | mods/ts3fixes/src/Instantiator.cs:1073 | repairlostsim (DesimSave.cs DsRepair, docs/handoff/lostsim-repair-1222.md): a Sim the save cannot rebuild is repaired, not removed |
| kDirectSimItems | mods/ts3fixes/src/Instantiator.cs:1075 | directsimitems (DirectSave.cs, docs/1004 §8): with kDirectSimSave, an NPC with items in the family inventory needs no Sim in the save either |
| kDirectSimSave | mods/ts3fixes/src/Instantiator.cs:1076 | directsimsave (DirectSave.cs, docs/1004): a game save keeps far-held NPCs as one EA alarm each (EA makes the Sim after the load) instead of making their Sims fi |
| kCloudedRecordSkip | mods/ts3fixes/src/Instantiator.cs:1093 | recskip (CloudedRecSkip.cs, docs/370 §57): harness half of the native per-record skip ([Clouded] RecordSkip); needs kCloudedBorn |
| kCloudedSaveRefuseShort | mods/ts3fixes/src/Instantiator.cs:1098 | cloudedborn, test builds (CloudedSaveGuard.cs): true = every normal save is refused while a paged-in lot misses objects; false = only the first, later saves wri |
| kCloudedGenericProducers | mods/ts3fixes/src/Instantiator.cs:1130 | cloudedcatchup (docs/403 §4.8 G1, ledger 846): a non-household junk pile, PvZ sunflower or small tiberium gets min(cap, missed periods) calls of EA's own produc |
| kCloudedGenericDecay | mods/ts3fixes/src/Instantiator.cs:1131 | cloudedcatchup (docs/403 §4.8 G2, ledger 846): a non-household terrarium gets damped dirt steps (cap 4), a chocolate fountain / ice cream maker / vomit pile / c |
| kCloudedGenericProcesses | mods/ts3fixes/src/Instantiator.cs:1132 | cloudedcatchup (docs/403 §4.8 G3, ledger 846): on a non-household lot a clothesline, dishwasher, dirty clothes pile age step or coop chicks' leave whose one-sho |
| kCloudedPinUnderRe | mods/ts3fixes/src/Instantiator.cs:1145 | cloudedborn (docs/370 sec. 103): test-only exact per-lot pin, four ids in CloudedCensus.CldPinned (two Bridgeport tree lots, two Oasis Landing lots under RE); a |
| kCloudedSaveMergeMeasure | mods/ts3fixes/src/Instantiator.cs:1146 | cloudedborn (docs/1005 §6 stage 0b, CloudedSaveMergeMeasure.cs): test queues only, report-only "savemerge" lines at page-outs and saves |
| kCloudedPageInCost | mods/ts3fixes/src/Instantiator.cs:1147 | cloudedborn (docs/384 sec. 7 M0, CloudedPageInCost.cs): diagnostics only, one "pagein-cost" line per page-in (native timers from [Clouded] PageInCost=1, init fr |
| kCloudedHomesAtLoad | mods/ts3fixes/src/Instantiator.cs:1152 | cloudedborn (docs/370 sec. 216): an empty home-capable lot (no household lives there) may be born at the mark while the household is unknown, travel worlds and  |
| kCloudedVenueRunGate | mods/ts3fixes/src/Instantiator.cs:1174 | cloudedborn (R12, docs/370 sec. 237 PROPOSED, CloudedVenueGate.cs): fallback, default off: the base's venue run gate VnRunGate on InteractionInstance.RunInterac |
| kCloudedRecloudHomes | mods/ts3fixes/src/Instantiator.cs:1192 | cloudedrecloudhomes (docs/416 sec. 6): the trigger may take an NPC home with no Sim on it and none heading there; nobody is de-simmed; needs kCloudedRecloudAuto |
| kCloudedTokenPrune | mods/ts3fixes/src/Instantiator.cs:1195 | cloudedtokenprune (docs/370 §242, docs/1056 H15, TokenPrune.cs): drop re-cloud tokens of destroyed outside objects no out page can name (a pass a minute, capped |
| [Far] Sidecar | native/ts3native/ts3native.ini:3193 | docs/343 §9 (FO-5) far sidecar file (farsidecar.cpp, ts3fixes FarSidecar.cs). 1 = ts3native keeps the far state that ts3fixes sends after each save in Documents |
| [Clouded] Verbose | native/ts3native/ts3native.ini:3234 | no reason written there |
| [Clouded] RecordSkip | native/ts3native/ts3native.ini:3241 | RecordSkip=1 (docs/370 sec. 57, needs Born=1, test only): per-object load / unload. The first new game from a .world file measures every lot object record (lw/c |
| [Clouded] RabbitHoleCloud | native/ts3native/ts3native.ini:3261 | RabbitHoleCloud=1 (docs/1003, needs KeepObjects=1 and the ts3fixes re-cloud): a re-cloud of a rabbit-hole lot keeps the rabbit holes and their door jigs live an |
| [Clouded] CarrySaveArmed | native/ts3native/ts3native.ini:3275 | CarrySaveArmed=1 (docs/1001 §6): installs the 0xAB4A06 carry thunk and lets the ready check answer 1. Test queues only, until the post-pick abort is verified an |
| [Clouded] TreeDropDiag | native/ts3native/ts3native.ini:3286 | TreeDropDiag=1 (docs/370 §107/§108, Steam 1.67 and EA 1.69): logs which EA path drops a world-file tree twin across save and reload: writer fails at 0xC6F9B4 (r |
| [Clouded] PageInCost | native/ts3native/ts3native.ini:3290 | PageInCost=1 (docs/384 §7 M0, needs Born=1, diagnostics only): per page-in the native timers (page check + open, the lot vtable +0x24 call 0xC70320, script begi |
| [Clouded] QtDiag | native/ts3native/ts3native.ini:3299 | QtDiag=1 (diagnostic, docs/67 §49, default 0): counts quadtree inserts per page-in and names a stall there, log only |
| [Clouded] SlicedGcStress | native/ts3native/ts3native.ini:3302 | SlicedGcStress=1 (diagnostic, needs SlicedPageIn=1): a full GC after each create of a sliced page-in and once per slice with the sim thread on the fiber. Slow;  |
| [Clouded] PreloadCap | native/ts3native/ts3native.ini:3307 | no reason written there |
| [Clouded] OffloadVerify | native/ts3native/ts3native.ini:3335 | no reason written there |
| [Clouded] OffloadReadPool | native/ts3native/ts3native.ini:3339 | OffloadReadPool=N (docs/395 s8, needs Offload=1, 1-4) with OffloadReadPage=1: the page check reads run on N threads at background I/O priority (queue depth > 1; |
| [Clouded] OffloadReadPage | native/ts3native/ts3native.ini:3340 | no reason written there |
| [Clouded] PageInRequests | native/ts3native/ts3native.ini:3344 | PageInRequests=1 (docs/1008, needs Born=1): another module (Apex Radiance lot streaming) may ask for a clouded lot's page-in through ts3native_lot_pagein_reques |

## Leg 5 (2026-12-23): first compile, stopped at the token limit
- Fixed: claims-tied merge had dropped the body of RtFeedScan (ts3fixes did not compile); retail asi failed C4505 on SaveNotReplaced (now inline, already so in the base 466ddb78bd); recloud and saveaudit wiring checks updated.
- Built (not registered, not installed): Steam ts3fixes and ts3agent in build/thirdfold, ts3native in native/ts3native/out-thirdfold (selftest ok), retail asi in out-thirdfold-retail.
- EA 1.69 packages NOT built: no `game-copy/assemblies-ea169` on this machine and no EA script packages found to extract it from. The asi takes EA addresses at run time (ts3addr-ea169.h).
- Selftests PASS: recloud (205/205 mutations), recloudtrigger, householdexempt, saveaudit, cloudinggates, cloudedidentity, cloudedcarry, recloud-free --self-check.
- NOT run: selftest-all (next: `node tools/selftest-all.ts --defer-timing`), gate-check, mutants, game.
- merge/second-fold-1223 @ 2a2fe006e4 is already in HEAD.
- Switches: 10 ON = 5 fixes with Hh twins (lazyracing, zombieflagswap, werewolfvoice, resurrectmarryable, lifefruitextend; docs/handoff/dalexlol-proven-1222.md). All other 128 rows of v036-off-and-returned-1221.md are OFF. `tools/pr-evidence.ts 1110` says MISSING for zombieflagswap (format: would/result slot not in both Off and On line); kept ON on Rodney's 12-22 decision, needs his confirm.
- Open: which mutation records under probe-out/mutation are stale at this head (not determined).

## Owed: mutation runs (second fold, waived)

Duet's merged runs (`69954a52d`) are in the fold. These 29 files still have no current mutation record [verified: gate-check on ab80bc2c47]. Run them, record them, then merge.

- `mods/ts3fixes/src/`: `ClearNpcCore.cs`, `CloudedCarryCore.cs`, `CloudedCore.cs`, `CloudedSaveGuardCore.cs` (stale record), `CostLinesCore.cs`, `TokenPruneCore.cs`, `UnloadDesimCore.cs`
- `tools/`: `counter-slots.ts`, `default-branch.ts`, `export-plugins.ts`, `git-env.ts`, `hh-lint.ts`, `pr-evidence.ts`, `pr-preflight.ts`, `publish-public.ts`, `save-merge-real.ts` (no selftest touches it), `selftest-all.ts`, `selftest-cache.ts`, `selftest-lock.ts`, `selftest-trace.ts`, `switch-evidence.ts`, `turbo-compat.ts`, `worktree-clean.ts`
- other: `tools/claude-clear-probe/driver/drive.ts`, `tools/harness/fix-repro-check.ts`, `tools/harness/gate-check.ts`, `tools/harness/skip-fixed.ts`, `tools/release/pre-gate.ts`, `tools/setup/build-fixes.ts`

## Leg 6 (2026-12-23)
- In: master 20b72d2f94; farcost b6706cfd5 and e90c63b73 (already from leg 2); "Third fold 10" bugfix/autoclear-size-port-1222 @ 876ca11d35 (rule review FAIL on 4c30319e2, fixed on the branch, re-review PASS, `claude plugin test` 81/81).
- ts3agent rebuilt (Steam): build/thirdfold/ts3agent.package, sha256 42e7346bc133a987060c2b347c81d2ca6e2c96209b67a2c5ad7e5ff852244236, not registered. No mods/ change since.
- NOT in: the bridge listener exception in orchestrator-guard.ts (the merge agent had only an agent's relay of Rodney's approval for a guard loosening; Rodney or a session he instructs directly applies it). refuse-once and pet recreate (game results pending).
- claims-tied: merged at e1cac88129. Its branch head is now 854c33ee1 (two selftest tooling lines: SLOW 180 s for contribfix1210), not merged. Lenovo's claims-tied game rerun is still owed.
- Lenovo: do not fold the narrow child/beeper lane before that rerun passes. It is ALREADY in this branch (leg 2, "Third fold 3", feature/far-take-child-beeper-build-1222 @ a9de7c9329), with farsimchild / farsimbeeper / farwakenosim default OFF. Nothing merged in leg 6 touches it. Decide before landing whether the OFF code may stay.
- EA 1.69 build of the final head: Lenovo makes it (no game-copy/assemblies-ea169 here). Build name wanted: third-fold-1223-ea169, of the final sha of this branch after the full selftest and gate.
- Dry-runs (the gate's selection against master): 73 picked, 28 EA-edition skipped, 45 run: 36 ok, 9 FAIL, all on pins or log formats this machine's builds do not hold. 6 (offload-a2-kinds*, offload-a2-route-diag-1118, routableasync-ab-1119) differ from master only by the v0.3.6 log text: restore to master as the second fold did. ntt-1213b is new on this branch (pins game-copy/rewind-clouded-1207). atlas-hs1-terrain-1126 and atlas-tile-pager-1126 equal master.
- Owed: the full selftest with TIMING, gate-check, mutation runs (29 files below), EA build, Lenovo rerun.
- Selftests at 074941cfff (`selftest-all --defer-timing`, log not kept): 512 PASS, 6 FAIL, 0 TIMEOUT, 90 TIMING deferred. Stamp VOID (this handoff was edited mid-run). FAIL, none fixed or diagnosed: selftest/costlines (shape: Hook A body unchanged), farcareer (shape: settle), sibhits (extracted code does not compile: PlayerDescRead missing), switchcache, crowdport (CpRhTeleport source pin), tools/builds.ts --self-check. Leg 5 never ran selftest-all, so whether they predate leg 6 is not known. Fix these first.

## Leg 7 (2026-12-23): selftest and dry-run FAILs
- Six selftests fixed and passing one by one (commit 5a59c75e47). Real bug: CpRhInT (token-wait path) teleported household Sims; exemption added. Hook A body restored (farcost timer moved into FhsDue). SwitchCache 8192. Duplicate tuning key removed. farcareer / sibhits / crowdport pins updated. Steam ts3fixes compiles (build/thirdfold, not registered; the earlier ts3agent build there is unaffected).
- Six A10 queues restored to master (1686a6d0eb): they leave the gate's selection. Rerun repin.ts --auto after landing.
- Three queues will still FAIL the gate dry-run, no second-fold route applies (restoring to master does not help): ntt-1213b (new, pins game-copy/rewind-clouded-1207, in neither checkout); atlas-hs1-terrain-1126 and atlas-tile-pager-1126 (equal master, picked because they name a changed build or repro; pinned build lacks "edittown" log format). Needs: the pinned files for ntt, a set with that format or a repin for the atlas two, or Rodney's waiver.
- The three offload kinds/route-diag preflights also reported a stale rewind-spike.exe (tools/harness/rewind/build.cmd) before the restore.
- orchestrator-guard bridge listener line: NOT applied. The merge agent only had a relayed approval. Patch with selftest (789 cases ok on a copy, applies clean): build/guardpatch/orchestrator-guard-bridge.patch (untracked, in this worktree). Rodney applies it himself.
- Not rerun: selftest-all, TIMING, gate-check, mutants. New mutant line in CrowdPort.cs adds to the mutation debt.

## Leg 8 (2026-12-23): Rodney's decision, ntt out, waiver not possible yet
- Rodney, in the main session: "yes, waive both atlas queues and leave ntt-1213b out".
- Bridge listener line: applied and committed by Rodney (19ea89e10d). Self-check on the real file: ok (789 cases).
- ntt-1213b queue removed (df901054ba). It came with PR #1085 (9f4b4a636a, notraittips); its pinned game-copy/rewind-clouded-1207 is missing on this machine. Code, repro notraittips-check, docs/2013 and its index line stay (they belong to the fix). Source branch untouched.
- Dry-run selection against master (20b72d2f94) at df901054ba: 66 picked, 28 other edition, 38 run: 36 ok, 2 FAIL (atlas-hs1-terrain-1126, atlas-tile-pager-1126; preflight: no build string holds "edittown", also "bulldozed", "squeezed"). Picked by repro ids atlas-hs1-t1a-strip-8192, atlas-hs1-t1b-squeeze-8192, atlas-tp-strip-8192, which this fold changes. Script: build/dryrun/sel.ts (untracked).
- Atlas waiver: NOT recorded, gate has no supported way. `applyWaiver` (tools/harness/gate-check.ts) turns only the `mutation` row, only for branch merge/second-fold-1223; a `build+queues` FAIL cannot be waived. A note on refs/notes/waivers would be ignored. Gate code and atlas queues not changed.
- Options, Rodney picks: (a) he OKs a gate change: waiver for `build+queues` limited to these two queue paths, this branch and the exact final head, then rule review, then `git notes --ref=waivers add` on that head; (b) build and register a set that logs those marks and repin the two queues (no waiver needed); (c) he lands with that one row FAIL by hand (no gate pass note).
- Same limit hits the mutation debt: the mutation waiver is hard-coded to the second fold, so this fold must run the mutants (or (a) covers that too).

## Leg 9 (2026-12-23): refuse-once and claim-keeping hook in
- "Third fold 10" 87982f7f0e: bugfix/instantiate-claim-sites-1223 @ 3e8af4e8bb (beb70d4e18 plus the review text fixes and the 2/2 smoke result; contains bugfix/repairlostsim-refuse-once-1223). Conflicts: PLAN.md, docs/ai-usage.md, both sides kept.
- `kRepairLostSim` is now True (was False here, line in Leg 4): the lane set it after the revert 9c938f710d, on Rodney's "Turn it on". Smoke PASS 2/2 on build a922215269, never-played NPC only; the claim-keeping hook has not run in game.
- 58ce4a6ea5: unloaddesim shape check was already red at e0812ddb75 (far child/beeper made the take call `FbpCareerOk`); regex updated, rerun passes.
- Open, not changed (inferred from code): the teleport gate's `TgFarRule` (CloudedTeleportGate.cs:359) still calls `Ft4CareerOk`, the take calls `FbpCareerOk`. With the child/beeper switch on, a queued trip of a Medical or LawEnforcement Sim would not wait for the far take. Check before the all-ON build.
- Ran: ts3fixes build (tools/setup/build-fixes.ts, rc 0), selftests clearnpc, unloaddesim, directsave, deadrefs, farcareer, farsimt4, farsimsearch, builds.ts --self-check, check-docs-code, registry check: all pass.
- Owed after the fold lands: the follow-up's fix-ledger row (text in docs/handoff/repairlostsim-refuse-once-1223.md). propagate.ts not run.
- Still owed: full selftest, gate, final build, atlas waiver (Rodney), pet recreate (triage). WT/repairlostsim-refuse-once-1223 still has its uncommitted result docs (committed on the follow-up branch).

## Leg 10 (2026-12-23): Atlas work out of the fold
- Rodney, 2026-12-23: "we pause atlas game runs or caw runs now. we only do atlas work if it doesn't stop the tests for clouding".
- "Third fold 7" (d324af41ae, bugfix/edittown-save-prompt-1222) is reverted. It served Atlas only: the Edit Town changes to repros atlas-hs1-t1a-strip-8192, atlas-hs1-t1b-squeeze-8192 and atlas-tp-strip-8192, the repro.ts AtlasStrip guard, the queue.ts atlas-oop.dll refusal, five atlas-paint-proof queues and their results and handoffs. No clouding or far-sim queue used them.
- The work is kept on feature/atlas-repro-edittown-1223 (69be029a46, on dev). Bringing it back: revert this revert commit; a plain re-merge brings nothing in.
- atlas-hs1-terrain-1126 and atlas-tile-pager-1126 STILL FAIL a dry run on their current pinned build (no "edittown" log format). They are not fixed, only no longer selected by this fold, and are owed when Atlas work resumes. The Atlas paint pager proof is owed too.
- No Atlas waiver is needed now (Leg 8 options are moot for these two rows). The mutation debt is unchanged.
- No other Atlas or CAW queue is changed against master, so the gate's selection asks for no Atlas or CAW game run.
- Dry run after the revert: 8 v0.3.6 candidate queues (srm3-rc5c/d, v036final 1-3, v036rc3 rerun4-6) failed fix-missing: master moved to 20b72d2f94 and now holds the lostsim repair their pinned builds predate. Each job got a `pinReason` (superseded record; repin before a rerun).

## Mutation waiver (2026-12-24, decision only, NOT recorded in the gate)
- Superseded in scope and gate state by Leg 9 and Leg 15: three files only, runs owed only.
- Rodney, in chat, as relayed to the merge agent by the main session: "Waive them here, give them to Redemptor agent and we can check them later as necessary".
- Scope: the `mutation` gate row of this fold only, for the 29 files under "Owed: mutation runs". No other row or check. Redemptor runs them after landing.
- The gate does not accept it yet: `applyWaiver` (tools/harness/gate-check.ts) is hard-coded to `WAIVER_BRANCH = 'merge/second-fold-1223'`, and the note is tied to the exact head. The gate was not changed.
- To record, after the last commit (full selftest included): (1) change the gate as dddd7d5c28 did, for `merge/third-fold-1223` (Rodney or a session he instructs directly), rule review; (2) on the final head: `git notes --ref=waivers add -m '{"check":"mutation","branch":"merge/third-fold-1223","sha":"<final sha>","who":"Rodney","date":"2026-12-24","reason":"runs owed, Redemptor after landing"}' <final sha>`, then push refs/notes/waivers to dev. `applyWaiver` waives the whole row: check that the failing files are still within the 29 (later commits touched tools/pr-preflight.ts, already on the list).

## Preflight findings cleared (2026-12-24, head 7676c465f3)
- `pr-preflight --maintainer --no-checks`: only the 757 regexCases findings left (queue-level cases no job's rule uses, all queues new in this fold; not part of gate-check).
- Not re-run to the end with checks: the full preflight hit a 590 s timeout on 7676c465f3. Run without `timeout`, in the background. Its last complete run (53c49e081e) also showed the unclassified self-check (classed since) and a log-sinks FAIL: far-claims-tied-rerun13-1222.json requires `clouded-desim: far-wake-home`, written only through ShortcutLog (FarSimT4.cs:307), never to ts3native.log. Not fixed.
- Unmerged lanes still use slots this branch gives to far take; move their code before folding: recloud-scripttask 9618-9621, lostsim-recreate 9622-9629, save-trip-hold 9630-9638, recloud-slice-savecomplete 9614-9617, clear-npc-gametest 9610-9613.

## Leg 9 (2026-12-24): waiver constant, log-sinks, full selftest red; no builds
- 49aebb4748 (pushed to dev): gate-check waiver is now for merge/third-fold-1223 only (second fold is on master). Self-check ok.
- log-sinks: the far-wake-home FAIL was a false positive (rerun13 to rerun17). UdLog also calls CbDiag, whose foreach piece
  goes to DiagLine. Fixed in log-sinks.ts (self-check case added); no queue removed or edited. All changed queues: 0 PROBLEM.
  rerun17 dry-run FAIL = its own claims-tied-fix-1223b-ea169 pins are not in this worktree. EA queue, leg 8's selection skipped
  EA ones, so inferred not to matter for the gate.
- Full `selftest-all --full` on 49aebb4748 (with TIMING): 799 PASS, 2 FAIL, 0 TIMEOUT, 0 SKIP, 1685 s. Log
  probe-out/selftest-third-fold-leg9.log. waitinglocals ran, as TIMING (SLOW claim not verified, run.ts:56 and :94 sleep).
  selftest-trace --stale was NOT run first (48 of 83 stale or untraced).
  1. tools/harness/interaction-sweep-report.ts --self-check: line 158, repros.json has entries after the sweep-* block; the
     block must be last (likely leg 4's by-id repros.json merge; not checked). Fix: move the sweep-* block to the end.
  2. tools/harness/hide-spawns.ts --self-check: assertion at line 77 (actual/expected differ, `[]`). Cause not looked at.
  Also reported, not counted as FAIL: tools/old-frames.ts is UNLISTED (no self-check, no NO_SELF_CHECK entry).
- Next, in order:
  1. Fix the two FAILs and old-frames, commit, full selftest again.
  2. Version bump to 0.36.376-thirdfold1223t (native/ts3native/ts3native.cpp:21; mods/ and native/ changed since the
     5868bf3a3e builds), commit, build sets thirdfold1223t-steam167 / -ea169 (model build/thirdfold1223r/build.cmd),
     builds.ts add + check + register.
  3. Repin repairlostsim-smoke-1223 (its pins are secfold1223e / repairlost-1223, not REPIN) and oldsave-third-1224
     (REPIN-third-fold-steam167, load and reload jobs; 035 make pins stay), dry-run both. Start:
     `node tools/harness/queue.ts tools/harness/queues/repairlostsim-smoke-1223.json`, then
     `node tools/harness/queue.ts tools/harness/queues/oldsave-third-1224.json`, verdict `node tools/harness/oldsave-verdict.ts`.
- Save-matrix audit rule: `test-audit.ts --at gate --base master` with this branch's saveMatrix queues printed no V line, so
  the fold's gate row passes on the existence of save-matrix-claims-tied-1223 (EA, pins the old rc1219d asi; no result checked).
  The V line in old-save-load-1224.md is from auditing that queue alone. A real matrix on the final build is still owed by
  project rule: smallest is one Steam saveMatrix job, one world, cases plus load and reload, about 15 min [inferred].
- Waiver note, only after the game smoke pins the final sha (run in this worktree, then push):
  `git notes --ref=waivers add -m '{"check":"mutation","branch":"merge/third-fold-1223","sha":"<full final sha>","who":"Rodney","date":"2026-12-24","reason":"Waive them here, give them to Redemptor agent and we can check them later as necessary (PR #3 comment 8014323748)"}' <full final sha>`
  then `git push dev refs/notes/waivers`.
- Atlas build+queues FAILs (leg 8) still have no waiver path.

## Leg 10 (2026-12-24): the two selftest FAILs and four review findings fixed; no builds
- 5417bf9712 repros.json: six oldsave-{make,load,reload}-{035,036} entries sat after the sweep-* block. Order change only (1890
  entries, each deep-equal); --gen-repros then changes 0 bytes.
- 8f7dbfc52e hide-spawns: code, not the machine. oldsave-verdict.ts:33 (new in this fold) lacked `windowsHide`. Master
  20b72d2f94 passes; the file is not there.
- 8f067c8109 old-frames.ts: NO_SELF_CHECK entry, tools/selftest/oldframes/run.ts exercises it.
- Review: 805d3a2077 oldsave-verdict FAILs when any refused household Sim stays idle; 6eebe7486d pr-preflight counts a
  reservation as moved only with a new id, same text and same size (findings on this branch unchanged); 06885eadc4 log-sinks:
  confirmed by a failing case, then fixed (foreach step skipped in a body that calls ShortcutLog; changed queues 0 problems).
- 84788ccd18 oldsave-third-1224: load and reload require kRepairLostSim in "settings on:". **Owed at the repin:** add the
  version read-back `^ts3native 0[.]36[.]NNN-<tag> ` (logRequire + regexCases) to both jobs; the build name is not known yet.
- Atlas: atlas-hs1-terrain-1126 (6 rules) and atlas-tile-pager-1126 (2 rules) still FAIL a dry run: "diag: mem ... mark
  ev=<tag>" "no build string holds edittown / bulldozed / squeezed". Both queue files and preflight.ts equal master. False FAIL:
  memdiag.cpp prints the tag through %s, and the repro's own mem_mark step supplies it. A repin cannot fix it. The gate's
  selection against master picks no atlas queue now, so they do not block this fold. Not changed. Options: leave until Atlas
  resumes; or teach preflight.ts that mem_mark tags of the job's repro are run-time values (gate code, own lane and review).
  `preflightExternal` would silence it but is meant for other modules' lines.
- Changed files are all under tools/ and docs/: nothing in native/ or mods/.
- Next: full selftest on the new head, then Leg 9's "Next" from step 2.

## Leg 11 (2026-12-24): thirdfold1223t built and registered, three queues ready; nothing run in game
- 562e187ba3 version 0.36.376-thirdfold1223t; sets thirdfold1223t-steam167 (`integration`) and -ea169 (`integration-ea`)
  registered `--no-repin`, builds.ts check 8/8, version read back from both asi files. Build: `build/thirdfold1223t/all.sh`.
- EA: asi + ini compiled here (/DTS3A_TABLE, rc ini). ts3fixes and ts3agent are the Steam bytes: not compiled against EA
  DLLs, no EA refs check, not run (owed to Lenovo). Steam refs-resolve 0 unresolved.
- Dry runs rc 0, no V line: repairlostsim-smoke-1223 (notes 35 min, history 11 min), oldsave-third-1224 (15 min),
  save-matrix-third-fold-1224 (new, one Steam job, 12 min; gate rule 25 satisfied with it).
- The matrix runs shipped defaults only (no `--script-on unloaddesimhomewake`, no `--travel`).
- Full selftest started after this commit, log probe-out/selftest-third-fold-leg11.log (--max-hours 5); result not read.
- Next: read that log; smoke, oldsave, matrix game runs; gate; waiver note on the final sha (Leg 9).

## Leg 12 (2026-12-24): gate run on 710c00c560, only the mutation row FAILs; no waiver, no chain
- Selftest `--full` on 710c00c560: 752 PASS, 1 FAIL (`tools/harness/rewind-smoke.ts`), rerun `--failed`: 625 PASS, 0 FAIL. Gate reads 801 PASS. Rule review PASS on 710c00c560.
- `gate-check.ts --branch merge/third-fold-1223 --base master`: GATE FAIL, the only FAIL row is `mutation` (log probe-out/gate-third-fold-710c.log). household, also-changed, side, lenovo are WARN.
- `mutation` lists 38 files. Only `UnloadDesimCore.cs` and `gate-check.ts` are on the 29-file "Owed" list that the recorded waiver is scoped to. The other 36 are not. No waiver note written.
- Needed from Rodney: does the mutation waiver cover every file in the gate's `mutation` row for this fold? Or check first whether the records store holds them (merger handoff, "The store needs the personal login": set GIT_CONFIG_* before the gate).
- Then, on the final head (this commit moved it): rule review, the gate, and if Rodney says yes the Leg 9 waiver note plus `git push dev refs/notes/waivers`, gate again.
- After GATE PASS, from this worktree:
  `node tools/harness/attention.ts ack third-fold-1224`
  `TS3_PROPAGATE=0 node tools/harness/chain.ts start third-fold-1224b "$PWD/tools/harness/queues/oldsave-third-1224.json" "$PWD/tools/harness/queues/save-matrix-third-fold-1224.json"`
  About 27 min of game time (15 + 12, dry-run estimate).

## Leg 13 (2026-12-24): markers for the last 4 owed files; no mutant run yet
- Rodney, 2026-12-24 (relayed): run the 11 owed files outside the waiver, do not waive them. Still waived: `gate-check.ts`, `pr-preflight.ts`, `selftest-all.ts`. Never widen. Of the 56 files in the 29+ lists discussed, 11 are on the waiver list, not 2 (Leg 12's "Only UnloadDesimCore.cs and gate-check.ts" is wrong; count as given by the main session, not rechecked here).
- NOT run: `.claude/hooks/selftest-scope-guard.ts` denies `run-mutants` to agent ts3-lane-builder. A `ts3-merger` agent in this worktree must run them.
- Markers added (all apply, none run): sim-gone-diff.ts 7, oldsave-verdict.ts 10, old-frames.ts 9, log-sinks.ts 10, plus asserts meant to kill them. Their `--self-check` passes unmutated.
- Already had markers: FarChildBeeperCore.cs 21, FarSimT4Core.cs 14, RecloudCore.cs 22, recloud-free.ts 18, waiting-hook-callees/locals/sleep.ts 4/5/4. All of Duet's markers (bd49f823f) are in HEAD.
- Records on dev `records/mutation`: RecloudCore and recloud-free have one for the current blob (22/0, 17/0 + 1 invalid) but the gate calls it stale (selftest inputs changed). FarChildBeeper and FarSimT4 records are for older content (21/0, 14/0). waiting-hook x3: none.
- Run, from this worktree, one file at a time:
  `TS3_SELFTEST_FULL=1 node tools/harness/run-mutants.ts <file>` for the 7 above, `tools/harness/sim-gone-diff.ts`, `tools/harness/oldsave-verdict.ts`, `tools/harness/log-sinks.ts`, and
  `TS3_SELFTEST_FULL=1 node tools/harness/run-mutants.ts tools/old-frames.ts --check "node tools/selftest/oldframes/run.ts --self-check"` (old-frames has no own self-check; whether the gate accepts that record is not checked).
- A survivor: strengthen the test, do not drop the mutant; report a real game-code bug, do not change game code.
- Store records need the token helper for the gate's fetch, else they look missing:
  `GIT_CONFIG_COUNT=2 GIT_CONFIG_KEY_0=credential.helper GIT_CONFIG_VALUE_0= GIT_CONFIG_KEY_1=credential.helper GIT_CONFIG_VALUE_1='!f(){ echo username=x-access-token; echo "password=$PERSONAL_GITHUB_TOKEN"; }; f' node <main>/tools/harness/gate-check.ts --branch merge/third-fold-1223 --base master`
- After that: incremental selftest (not run for this commit), a fresh rule-review stamp on the final sha, then the gate.

## Leg 14 (2026-12-24): the 11 owed files have mutant records
- On 9e328e6f25, records local to this PC (not published): RecloudCore.cs 22/0, FarChildBeeperCore.cs 21/0, FarSimT4Core.cs 14/0, recloud-free.ts 17/0 + 1 invalid, sim-gone-diff.ts 7/0, oldsave-verdict.ts 10/0, log-sinks.ts 10/0, old-frames.ts 9/0, waiting-hook-callees.ts 4/0, -locals.ts 5/0, -sleep.ts 4/0 (killed/survived).
- A `.cs` file or a waiting-hook tool needs `--check`, or the default check selects nothing and reports a failure or survivors: `node tools/selftest/{recloud,farchildbeeper,farsimt4,waitinglocals}/run.ts`.
- Next: trace --stale, selftest --full, rule review, gate on the final sha. No chain started.

## Leg 15 (2026-12-24): waiver narrowed to the three gate tools
- `applyWaiver` now waives the `mutation` row only when every finding is on `tools/harness/gate-check.ts`, `tools/pr-preflight.ts` or `tools/selftest-all.ts`. Any other file keeps the row FAIL. Go relayed by the main session; Rodney's words are under "Mutation waiver" above.
- The waiting-hook-callees and -sleep records on this PC are from the rerun (4 killed, 0 survived each), not the first run.
- Open, reported as a tool bug: `run-mutants` writes a record even when mutants survive. `checkMutation` FAILs such a record (`surviving mutant(s)`), so no false pass was seen.
- Open: Redemptor handover of the three files (PR #3 comment 8014323748 is cited as the reason text): delivery not verified here.

## Leg 16 (2026-12-24): stopped on the context limit before selftest, review stamp and gate
- 8bdd9bcec8: the waiver covers only "no mutation record" / "record is stale" on the three gate tools; a survivor keeps the row FAIL. `gate-check --self-check` ok. Rule review PASS on 4f3dfada1c with two minors, both fixed in 8bdd9bcec8; the re-review of that delta was stopped, no verdict.
- No full selftest finished after 9e328e6f25 (last full: 710c00c560). Runs of legs 14 and 15 were stopped. `selftest-trace --stale` (48 of 83 stale at the start) may be partly done: probe-out/trace-third-fold-15.log.
- Next, in this worktree, on the final head (this commit):
  1. `node tools/selftest-trace.ts --stale`, then `TS3_SELFTEST_FULL=1 node tools/selftest-all.ts --full` (background, no edits while it runs).
  2. `ts3-rule-reviewer` on the head (delta 710c00c560..head; name the gate change).
  3. `git notes --ref=waivers add -m '{"check":"mutation","branch":"merge/third-fold-1223","sha":"<full final sha>","who":"Rodney","date":"2026-12-24","reason":"Rodney, relayed by the main session: Waive them here, give them to Redemptor agent and we can check them later as necessary (PR #3 comment 8014323748)"}' <full final sha>`, push refs/notes/waivers to dev.
  4. Gate from this worktree with the store token helper (Leg 13), `--base master`. Push refs/notes/gates. Stop before the chain.
- docs/handoff/fn-names-lane-E.md (untracked) belongs to the function-names lane E agent; not added, not removed.

## Leg 17 (2026-12-24): selftest and review done, gate stops at mutation; stopped on the context limit
- On ba49fea9b1 plus retraced inputs (ad9c30ffc2): trace --stale ok; `selftest-all --full` 801 PASS, 0 FAIL, 0 TIMEOUT (probe-out/selftest-third-fold-16.log). Rule review PASS sha=ad9c30ffc2.
- Open minor from that review: `gate-check.ts` reports a stale record before looking at its survivors, so the waiver could cover a stale record that had survivors. Not changed.
- Waiver note added on ad9c30ffc2 and pushed (void now, the head moved).
- Gate on ad9c30ffc2 (probe-out/gate-third-fold-16.log): every row PASS except `mutation` (WARN rows: also-changed, side, lenovo). Findings: gate-check.ts no record, log-sinks.ts record stale, pr-preflight.ts 1 survivor.
- Done since: log-sinks.ts 10 killed, 0 survived. 9d610a1599 fixes the weak pr-preflight self-check case; pr-preflight.ts 16/0, gate-check.ts 43/0 (records local to this PC). Only selftest-all.ts of the three waived files may still lack a record (gate will say).
- `pre-push: pr-preflight skipped` cause: tools/githooks/hook.ts:125 gives it 20 s; `--no-prs --no-checks` took 144 s here (6571 findings to review, 4751 of the printed lines `check: regexCases`). Warn only.
- Next, on the final head: trace --stale (commit tools/selftest-inputs.json if changed, before the full run), `TS3_SELFTEST_FULL=1 node tools/selftest-all.ts --full`, rule review (delta ad9c30ffc2..head), push, gate (Leg 13 token helper, `--base master --max-hours 3`). If the mutation row FAILs only on selftest-all.ts "no record"/"stale": same waiver note as Leg 16 step 3 on the new sha. A stale record on another file after retrace: rerun its mutants (`run-mutants.ts <file>`), no new commit needed. Then push refs/notes/gates. No chain.

## Leg 18 (2026-12-24): frame-drop and save-matrix branches folded
- Merged: bugfix/hookbodies-oldframes-1224 (0c1423498d, then 48dbc1fa6a) and bugfix/savematrix-identical-evidence-1224 (b2c46b35da). Conflicts: run records only, both sides kept.
- Shipped source now equals c0ee3285f2, so no rebuild: queue oldsave-third-rerun2-1224 pins ts3fixes.package.vpickv035-steam167 with the thirdfold1223t asi, ini and agent.
- Against master 20b72d2f94: the four OPEN hooks (MtShellHooks.NameHook/AddrHook, PoolNoLaneHook.TestHook/DTestHook) keep master's frames. RhHhCareerHook.LeaveHook and RhHhSchoolLeaveHook.LeaveHook changed again in this fold (list local to long): a frame saved by a master build drops.
- The gate runs hookbodies against v0.3.5 only (no --base); oldframes covers v0.3.5 and v0.3.6 and passes.
- tools/old-frames-table.ts listed under NO_SELF_CHECK.

## Leg 21 (2026-12-24 ~23:15 PHT): pushed; gate FAIL; chain refused; stopped on the context limit
- VpYield without `!IsPlayerSim`: not a regression. Removed on purpose in b2c8c06c49 (docs/1024), already on master; a yield is no teleport, fake or save change.
- fn-names-lane-E.md (version in aa2332ea14): naming notes only. 8c8b2709db pushed to dev. Full selftest on it: 801 PASS, 0 FAIL.
- Gate on 8c8b2709db (probe-out/gate-third-fold-21.log): FAIL `mutation` and `build+queues`; review, pushed, selftest, docs PASS; also-changed, side, lenovo, household WARN.
- `build+queues` cause: `V superseded` on the two finished queues (oldsave-third-1224, -rerun1). The `pending-ledger` lines are proposals only; no fix-pending run. Fixed here with a per-job `pinReason`; both dry-runs exit 0.
- Chain oldsave-third-rerun2-1224 started 22:53, no job ran: queue.ts refused ("no gate pass for the sha the pinned set ... was built from", stamp 8f12100049 lacks vpickv035 in builds.json). It needs a gate PASS first. STALE-PIN = TS3_PROPAGATE=0 only. Attention acked. Still needed: rerun1 (3/3 PASS) ran thirdfold1223t, not the shipped vpickv035 fixes package.
- Left for the next agent:
  1. `old-frames-table.ts` has no selftest (coverage gap): add a small `--self-check` with one mutant marker, run its mutants, drop its NO_SELF_CHECK row in selftest-all.ts.
  2. `mutation`: the waiver in this branch covers only gate-check.ts, pr-preflight.ts, selftest-all.ts. log-sinks.ts (stale), oldsave-verdict.ts and save-matrix.ts (no record) are outside it, so either run their mutants (`TS3_SELFTEST_FULL=1 node tools/harness/run-mutants.ts <file>`) or get Rodney's word to widen it. Not widened. An interrupted run leaves a mutant in the file: check `git status`.
  3. Then trace --stale, selftest --full, rule review, push, waiver note for selftest-all.ts (Leg 16 step 3), gate from this worktree with `--base master`, push notes, start the chain.
- Missing mutant runs, to do later: selftest-all.ts (waived once the note is written).

## Leg 22 (2026-12-25 PHT): owed mutants done; stopped on the context limit before selftest, review, gate, chain
- 86d7376b4e: old-frames-table has `--self-check` (1 mutant killed), listed PURE, NO_SELF_CHECK row removed.
- 331466de0d: the oldsave-verdict marker "no dropped frame is not hollow" no longer matched the guard; repaired. 10 killed, 0 survived.
- log-sinks.ts 10 killed, 0 survived; save-matrix.ts 4 killed, 0 survived. Records local to this PC. No mutant left in any file.
- VenuePickTime VpYield without `!IsPlayerSim`: right per docs/1024 (a yield is no teleport, fake or save change; removed in b2c8c06c49). Not restored.
- A full selftest run was started and stopped at once (trace --stale unfinished, nothing changed). No run of this agent is alive.
- Next, on the final head: `node tools/selftest-trace.ts --stale` (commit tools/selftest-inputs.json if changed), `TS3_SELFTEST_FULL=1 node tools/selftest-all.ts --full`, ts3-rule-reviewer (delta 8c8b2709db..head), push, waiver note for selftest-all.ts (Leg 16 step 3, new sha), gate `--base master`, push notes, then start chain oldsave-third-rerun2-1224 from this worktree (TS3_PROPAGATE=0). Do not land.

## Leg 23 (2026-12-25 PHT): gate PASS on b229ce0964; old-save chain not started (game slot busy)
- trace --stale done (b229ce0964). Full selftest: 801 PASS, 1 FAIL (rewind-smoke.ts, `case files: FAIL gone != nullptr`); `--failed` rerun 626 PASS, 0 FAIL. Flake also seen in leg 12; cause not looked at. Rule review PASS on b229ce0964.
- Gate: first run FAIL only on `selftest-all.ts` "no mutation record"; waiver note on b229ce0964 (one of the three waived files), pushed; second run GATE PASS (probe-out/gate-third-fold-23b.log).
- Chain oldsave-third-rerun2-1224 NOT started: chain-simnotexture-rerun3-1225 (worktree simnotexture-steam-1224) held the game slot.
- Next: when `track.ts status` shows no chain and no game, from this worktree: `TS3_PROPAGATE=0 node tools/harness/chain.ts start oldsave-third-rerun2-1224 "$PWD/tools/harness/queues/oldsave-third-rerun2-1224.json"`, then check that a game job really starts. This docs commit moved the head; the gate pass and waiver are on b229ce0964. If queue.ts refuses for no gate pass, rerun the gate (waiver note on the new head, same single file).
- Still blocks landing: that old-save run on the vpickv035 fixes package; mutant run of selftest-all.ts owed.

## Leg 24 (2026-12-25 PHT): refusal fix folded; full selftest 741 PASS, 1 FAIL fixed; gate and chain NOT done (context limit)
- Fix gate PASS (deb955bccd), folded at d62adf32f4; rerun3 queue gated on `merge/third-fold-1223`, fixes package `ts3fixes.package.recover-refused-desimreturn-1225` sha256 2f1975f39131a58ad75296fd14b9603c4115fb44d1b35bfd07357e8e5770c1ee (same source as the fold, no rebuild needed). Inputs retraced.
- Full selftest on the retrace commit: 741 PASS, 1 FAIL (householdexempt: new scope site unlisted). Listed in sites.json in the commit after. No full rerun since.
- Next, from this worktree: (1) selftest-all --failed, or full again if the gate wants a full stamp on this head; (2) `TS3_SELFTEST_FULL=1 node tools/harness/gate-check.ts --run-mutants tools/selftest-all.ts` (owed; same for any other core file the gate names); (3) ts3-rule-reviewer on the head (fold gate FAILs without its review stamp); (4) gate-check the fold, same base as leg 23; if the only FAIL is the selftest-all.ts mutation row, stop (no new waiver); (5) track.ts status, then `TS3_PROPAGATE=0 node tools/harness/chain.ts start oldsave-third-rerun3-1225 "$PWD/tools/harness/queues/oldsave-third-rerun3-1225.json"` (v0.3.7 smoke first if armed), check a game job starts.
- Untracked `docs/handoff/fn-names-lane-E.md` here belongs to the function-names lane E, not this fold; it may fail the gate's clean-worktree row (move it, do not delete).
