# repairlostsim: refuse once, then save with a safety copy (2026-12-23)

Branch `bugfix/repairlostsim-refuse-once-1223` off 2379876a3e. **No code changed yet**: read and design only (context limit).

## Decision (Rodney, 2026-12-23)
NPC that cannot be repaired: refuse the save once with a warning; the next save attempt writes, with a safety copy of the old save. Copy fails = save stays refused. Broken Sims are never removed or cleared. A dead Sim's record without its urn is left alone. Reason: user actions are refused or blocked as little as possible.

## Today (read in source at 2379876a3e)
- Never-played NPC (`NeedsCopy` false), repair fails: `CnPlan` passes `on=false` to `sCn.Plan`, so plain refusal at every save, no copy ever.
- Household, selected, unknown-scope or played Sim (`NeedsCopy` true): first save is copy-only and refused (`sRpWait`); later saves try the repair; a repair that fails leaves the save refused every time. **Do not change this** (the decision names NPCs); report it. "History unreadable" (travelled towns) counts as played, so those stay refused too.
- Travel save and town move: EA ignores a refusal, written and warned (`UD.SaveRefuses`). Unchanged.
- `ClearNpcCore.Sure`: Save As to a new name needs the name missing at two saves before "no old save" counts.

## Design (reuse sCn, no second copy code)
1. `ClearNpcCore`: `HashSet<ulong> mWarned`; `Warn(ids)` after the refusal dialog **or notice** was shown (a disabled dialog must not trap the player); cleared in `Reset` (quit, load, travel; `DsReset` already calls it). A new broken id is not in the set, so it warns again. A repaired Sim is not lost, so normal save.
2. Eligible to go on: every lost id is an NPC with `NeedsCopy` false (same predicate as `DsRepair`), and no lost household Sim, `sRpWait` empty, `sCn.Broken` null.
3. First refusal (some eligible id not warned): copy-only save as today (`sCnCopy = true` when `CnSureNow()`, `CnCopy`/`CopyRun`). Copy failed (`!sCn.CopyIs(sCnName)`) = plain refusal, do not `Warn`.
4. All warned: go on in **one** save. If `sCn.CopyThere(sCnName, carry)` (op 17) or else strict copy on this write: `carry(12, 1, 0) == 1` arms copy-before-write, a failed copy writes nothing (as `SgKeepWrite` / `Recheck`); read `carry(13,0,0)` after (1 copied, 2 no old file). Needed because `Written()` drops the copy, and copy-only would then refuse every second save. Proven "no old save" (`CopyIs && !HasCopy`) may go on: nothing to lose. Armed != 1 = refused. `SbRunOnce` then treats `noSim` like `copy`: not refused by `DsRefuse`, `SgKeepWrite` must not rearm over it (check: both use op 12).
5. `DvRecheck` / directsave: unchanged.
6. Text (same `SimpleMessageDialog` "Save not written" + `SgNotice` fallback), in Core: "<name> could not be put back in the world, so the game was not saved. A safety copy of your previous save was made next to it, in your Saves folder (<save>.sims3.keep-<date>). Save again and the game will save without fixing <name>; nobody is removed." Unreadable name ("?") = "A neighborhood Sim". Copy failed: "No safety copy could be made, so nothing was changed" plus the intact / load-your-last-save ending (`CnFileThere`). Also a notice after the go-on write saying the copy is kept.
7. Tests: cases + `// mutant:` lines in `ClearNpcTest.cs`; shapes and wiring mutants in `tools/selftest/clearnpc/run.ts` (lines with `sCn.Plan(`, "announced only after the dialog", "copy step after the guards").
8. Records: docs/1024 (rows ~136-139 say a failed repair keeps the save refused), CHANGELOG, `docs/handoff/lostsim-repair-1222.md`, PLAN.md lines 1-2 (grep only), docs/index.md, AGENTS.md (37932 bytes, check the size guard) line: "Do not refuse or block user actions unless save data would be lost; refuse once, then go on with a safety copy (Rodney 2026-12-23)."
9. Smoke queue: copy `tools/harness/queues/repairlostsim-smoke-1223.json`. The test fault `RepairLostSimTest` only skips EA's Instantiate, so `DsRepair` still succeeds: add an op (e.g. `arm-norepair`) that also fails `DsRepair` for that one never-played NPC, and `arm-nocopy` for the failed-copy arm (no way to make the native copy fail was looked for). Repros `repairlostsim-smoke-bp` / `-off-bp`. Set `gateWaived`, new `gateBranch`, dry run, do not arm.

## Unverified
Whether two arms of op 12 in one save are safe; native `SwKeepCopy` answers when `EnableModalDialogs` is false. Nothing built or run.

## State after the implementation pass (2026-12-23, e99d016e01)
Done: steps 1-7 of the design, plus test ops `arm-norepair` / `arm-nocopy` (`RepairLostSimTest`, `DesimSave.cs`). `arm-nocopy` also fails the repair and answers op 12 with 0, so the copy is never armed. `tools/selftest/clearnpc/run.ts`: ok, shapes 59/59, wiring mutants 27/27; the 7 new core mutants were run by hand, 7/7 killed.

Two arms of op 12 in one save are safe (read in `savewrite.cpp` SwKeep / SaveInfoHook): the arm is a flag, the last arm sets the same strict value 1, one copy is made in the info step, and op 13 does not reset its result. So `GoRun` arms inside `ea` and `SgKeepWrite` may arm over it.

While an NPC stays lost, every later save copies the old save again (about one full save per save). Ask Rodney whether to copy only once per lost id.

Open:
- `node tools/selftest-all.ts` not run. Nothing built or registered.
- Repros `repairlostsim-once-bp` (arm-norepair: desim_save saved=false, desim_save again saved=true, copy present, reload, status `picked=1 exists=1`; body=0 is expected) and `repairlostsim-nocopy-bp` (arm-nocopy: saved=false twice). Copy from `repairlostsim-off-bp` in `tools/harness/repros.json`; queue from `repairlostsim-smoke-1223.json` with `gateBranch` `bugfix/repairlostsim-refuse-once-1223` and `gateWaived`. First read `mods/ts3agent/src/plugin/Handlers/DesimSaveHandlers.cs` for what `saved` means on a refused and on a written save (a second desim_save on the same name), and whether a dialog blocks the next step while paused. Status `body` after reload for a lost NPC is unread: do not require it. Log lines to match: `desimsave: save REFUSED, no Sim for `, `desimsave: save goes on without a Sim for .* copy=1 r=0`, `repairtest: repair failed on purpose`, `clearnpc: copy ok`.
- Records: CHANGELOG, docs/1024 (rows ~136-139), `docs/handoff/lostsim-repair-1222.md`, PLAN.md, docs/index.md, AGENTS.md line (design step 8).
- No background runs of this lane are alive.

## Finish pass (2026-12-23)
- Remote = local was confirmed at b7dc2ba51e (needs the personal token helper; plain ls-remote says "not found"). The earlier push preflight warnings were NOT re-read.
- Log line "save goes on" now also via ShortcutLog (3e463c07f2). Build `ts3fixes.package.repairlostonce-1223-steam167` sha256 be12e4148979, lineage repairlost, no repin. refs-resolve-check skipped by the build script (worktree has no game-copy). ts3agent unchanged: secfold1223e.
- Repros `repairlostsim-once-bp` / `-nocopy-bp` (each saves once before arming, else the first save has no known file and is plainly refused). Queue dry-run exit 0; 2 WARN (format-string match on the clearnpc copy lines); test-audit printed nothing. Not armed.
- Owed: `node tools/selftest-all.ts` (second fold was registering/repinning), gate-check, game run.
- No background runs of this lane are alive.

## Any Sim, one copy (2026-12-23, Rodney's two later decisions; replaces "NPC only" above)
Done: code (`CnMayGoOn` removed: every lost Sim goes on after one refusal; `mWarned` value = covered; `GoRun` res 3 = already covered, no new copy; covered Sims skip the copy wait in `DsRepair` / `hhbodiless`; a thrown household pass never goes on), warning text ("even if ... still cannot be put back"), `tools/selftest/clearnpc/run.ts` (ok, shapes 58/58, mutants 30/30), repro `repairlostsim-once-bp` third save, queue logRequire `copy=3`, docs/1024, CHANGELOG, PLAN.md, docs/index.md. AGENTS.md line unchanged (still fits).
`householdexempt/run.ts`: 141/141 mutants, but one FAIL wiring shape `CloudedSecondMark.cs` (file not touched by this pass; not checked whether it already fails at dd4e2eaad2).
Owed: build the package (`tools/setup/build-fixes.ts`, `TS3_BUILD_DIR`, `--tag`; same recipe as `repairlostonce-1223`), register it in builds.json (lineage repairlost), repin `repairlostsim-once-smoke-1223` (both jobs `fixesPackage`), queue dry-run, do not arm. The queue still pins the OLD package: do not run it before the repin. Then selftest-all, gate, game run.
No household arm: `RepairLostSimTest` only ever picks a never-played NPC (`DsTestFails`).
Warned/covered state is per session: after quit and load a still-lost Sim is refused and copied again.
No background runs alive.

## Build and repin (2026-12-23, later)
- pr-preflight vs 2379876a3e: one real warning (queue requires `repairtest: repair failed on purpose`, written only to the 40-line ring). Fixed in DesimSave.cs (also `DiagLine`). Rerun: no problems.
- Build `ts3fixes.package.repairlostonce2-1223-steam167` sha256 ee365162caf0404dff36a7277263356a882079cb0367936a52d508ec184acb12, lineage repairlost (supersedes `repairlost-1223`, `repairlostonce-1223`); refs-resolve-check 0 unresolved. Auto-repin touched no queue; `repairlostsim-once-smoke-1223` repinned by hand, dry run exit 0 (2 WARN, format-string match on clearnpc copy lines). ts3agent unchanged.
- `clearnpc/run.ts` ok (shapes 58/58). `householdexempt/run.ts` ok, mutants 141/141, one FAIL wiring shape `CloudedSecondMark.cs`: not this lane. Same FAIL at base 2379876a3e (cost lines added `CostLinesCore.MsTail` to that line, run.ts not updated there); `merge/second-fold-1223` passes it (141/141, no FAIL), so it goes away at the fold.
- Start the smoke queue (from this worktree, no other game job running): `TS3_PROPAGATE=0 node tools/harness/queue.ts tools/harness/queues/repairlostsim-once-smoke-1223.json`
- Still owed: selftest-all, gate-check, game run. No background runs of this lane are alive.

## Smoke triage (2026-12-23): both arms FAIL, two causes
1. `clearnpc: refuse lost=1 sure=0` in both arms: no safety copy, so no refuse-once warning. Inferred cause: `CnExists` compared the bare file name with `info.ID`, which carries `.sims3`. Fixed in `ClearNpc.cs` (not built, not run live).
2. Open: after the refused save the forced-lost Sim is no longer claimed (second save `held 0 made 0 refused 0`), so it is written as a normal save: arm-norepair never logs `save goes on without a Sim`, arm-nocopy step 14 got `saved: true`. `repairtest: status` showed `body=1` (after reload). Not known who ends the claim (`DsBuilt` from another creation, or fade undo, `UnloadDesim.cs:234`). Find that before changing the repro; if the claim can drop while the Sim has no body, a save could lose a Sim silently (not shown either way). The copy fix alone will NOT make the queue pass.

Next: log `DsBuilt` for the picked test Sim; add an `info.ID` / exists line to `CnSureNow`; run `node tools/selftest-all.ts`; build the package (lineage repairlost), repin `repairlostsim-once-smoke-1223`, write the rerun queue, dry run. No background runs alive.

## Smoke causes settled, code fixed, NOT built (2026-12-23)
- Cause 1 (inferred; fixed 5ebcb1546b, the refuse line now ends `save=<name>`). Master 20b72d2f94 has it: `clearnpc` is ON by default, `repairlostsim` OFF. There a real save is never written or cleared without a copy: the first refusal has none (sure=0), the second attempt passes `ClearNpcCore.Sure` by "missing twice" and native copies the real file. Effect: one extra refused save and "load your last save" text instead of "previous save is intact". `hhbodiless` (ON) takes the same path.
- Cause 2 (from arm-norepair log, verified): `desimreturn: made sim=` after the refused save. The test fault only blocked `DsMake`/`DsRepair`, the return path gave the Sim a real body, so the second save was right. Repro fix: `UdRsInstantiate` returns null for the picked Sim while `arm-norepair`/`arm-nocopy` is armed.
- Separate (b) path, by code reading (inferred, not seen in a run): creation hooks (`DsBuilt`) drop our claim; if EA's `OnStartup` then destroys the new Sim (bad outfit, docs/341), no claim and no body, and the next save writes without a warning. NPCs only (claims never hold household Sims); the Sim record stays in the save. Master has it too. Fix: `DsKeep` after every build of a claimed Sim (DsBuild, DrOne, EcMake, ClwWake, FarSimSearch). Residual: a destroy on a later tick is still treated as EA's removal; FarTake.cs:294 and other `Instantiate` sites not audited.
- Self-tests ok: clearnpc (shapes 62/62, mutants 35/35), unloaddesim, farsimsearch, farsimt4, deadrefs, directsave, farcareer, desimrefs, tpgate. Three of them had stale shapes from the earlier any-Sim commit; updated. householdexempt keeps the known `CloudedSecondMark.cs` FAIL (goes at the fold).
- Next: build `ts3fixes.package` (`tools/setup/build-fixes.ts`, `TS3_BUILD_DIR`, `--tag`, recipe as `repairlostonce2-1223`), register in builds.json (lineage repairlost), repin both jobs of `repairlostsim-once-smoke-1223.json`, dry run (exit 0), check skip-fixed says `run` for both, `pr-preflight`. Then start: `TS3_PROPAGATE=0 node tools/harness/queue.ts tools/harness/queues/repairlostsim-once-smoke-1223.json` (after the running chain; about 35 min by job estimates). Owed: full selftest-all, gate-check, game run, push.
- No background runs of this lane are alive.

## Built, repinned, audited (2026-12-23)
- Build `ts3fixes.package.repairlostonce3-1223-steam167` sha256 7c98c9944a21, from bcbf26cd27, lineage repairlost; refs-resolve-check 0 unresolved. asi, ini, agent unchanged (secfold1223e). Both jobs repinned (no version regex in this queue). Dry run exit 0 (2 WARN, format-string match on the clearnpc copy lines), skip-fixed `run` for both, pr-preflight no problems. Not armed.
- Start (main checkout; chain waits for any running queue): `TS3_PROPAGATE=0 node tools/harness/chain.ts start repairlostsim-once-1223 .claude/worktrees/repairlostsim-refuse-once-1223:tools/harness/queues/repairlostsim-once-smoke-1223.json`
- Owed: full selftest-all, gate-check, game run, push.

### Audit: other Instantiate sites with the dropped-claim fault (read in source, not run, not fixed)
Only the position hook (`UnloadDesim.cs:700`) calls `DsBuilt` (Lot / OffScreen overloads reaching it: inferred). Affected = can build a claimed Sim without `DsKeep` after it.
- Affected, shipped paths (switch defaults not checked): `DesimSave.cs:172` (switched-to frame tick; the save household pass may catch it, not checked); `UnloadDesim.cs:484` as called from `:562`, `:576` and `CloudedPlayPick.cs:80` (load call `:511` normally has no claim); `NpcPop.cs:138` (sendhomenull).
- Affected, narrow: `FarSimT4.cs:102/105` (`Lost` claims only when `CreatedSim` is null; a destroyed, not yet disposed Sim counts as made and the far record goes).
- Affected, test ops only: `UnloadDesim.cs:410`, `FarTake.cs:294`, `CloudedRhGate.cs:794`, `FarInst.cs:148`, `AgeUpDupInst.cs:97/105`, `FarCareer.cs:462`, `VhomeFadeWalk.cs:526`, `PostureCastGuardForce.cs:137`, `ReachMemo.cs:267`, `NpcSpawnProbeForce.cs:72`.
- Not affected (Sim never claimed): `BakeSale.cs:104`, `FollowVeh.cs:112`, `DeadRefs.cs:1534`, `EaVacation.cs:353/552` (household Sims; inferred).
- Covered by `DsKeep` / `DsBuild`: `DesimSave.cs:208/265/357/461/466`, `DesimReturn.cs:166`, `EventCrowd.cs:335`, `FarSimRebuild.cs:238`, `FarSimSearch.cs:166`.

## Audit sites fixed (2026-12-23, bugfix/instantiate-claim-sites-1223; not run in game)
All `Instantiate` overloads end in the 4-arg `Vector3` one (read in decompiled `SimDescription`), so `PosHook` now keeps the claim itself (`DsRecOf` before, `DsKeep` in a `finally`). Covers every audit site above, the test ops and EA's own callers (not in the audit). The per-site `DsKeep` calls stay.
| Site | Real | Default of the switch that leads there |
|---|---|---|
| `DesimSave.cs` switched-to make | yes | claims: `unloaddesim`, `farfirst`/`farsimt4` ON |
| `UdRsInstantiate` via LaterTick, retry, `CloudedPlayPick` | yes | `unloaddesim`, `cloudedborn` ON |
| `NpcPop` sendhomenull | yes, when the Sim is claimed (EA's own branch too) | `sendhomenull`, `sendhomenullhh` ON |
| `FarSimT4` rebuild | yes, separate: no claim yet, a destroyed Sim counted as rebuilt and the record went. `FarSimT4Core.Wake` now sends it to `Lost` | `farfirst` ON |
Household and selected Sims: keeping a claim destroys nothing and teleports nothing, no new exemption site.
Static review: the diff is the hook, one core condition, one log word; no new list or state (nothing to leak). Pre-mortem: (1) a switched-to household member with a bad outfit is now made again each second (made, destroyed, claimed) until the outfit is valid, where it was silently left without a body; (2) a destroy on a later tick is still taken as EA's removal; (3) not fixed: `PosHook` still hands the stashed inventory and car to a Sim that EA destroyed (`UdRestore`, `UdCarBack`; read, effect not checked).
Self-tests ok: clearnpc (63/63, 36/36), farsimt4, unloaddesim, farsimsearch; full package compiles (refs-resolve-check skipped: no game-copy in the worktree). No selftest-all, gate or game run. No background runs alive.

### Review follow-up (2026-12-23; not run in game)
- Switched-to make that leaves no Sim: that claim waits 1, 2, 4 .. 60 s and goes behind other claims (`UD.HhRetryUs`, `UD.HhNext`). The claim is never dropped; the save pass reads neither field. A failed claim can still be made while paused, at most once per 60 s after the sixth try.
- Pre-mortem (3) fixed: a Sim destroyed inside its creation gets no `DvGrant`, `UdRestore` or `UdCarBack`; stash and reserved car stay for the next body. A Sim destroyed on a later tick is not covered.
- clearnpc fail counts: confirmed by reading. `OnCreation` reached `sCn.Good` before `OnStartup` destroyed the Sim, so `Note` restarted the count every save. Now `PosHook` tells `Good`, after the Sim stayed.
- Pins in the clearnpc, directsave, deadrefs, farcareer and unloaddesim self-tests did not match the hook of 9ebef4482 or this change; updated.
- Self-tests ok: unloaddesim, clearnpc, directsave, deadrefs, farcareer, farsimt4, farsimsearch; package compiles (refs-resolve-check skipped). Mutants not run (merger). No selftest-all, gate, build registration or game run.

### Held fix-ledger row
Removed from the main checkout `docs/data/fix-ledger.jsonl` (uncommitted there) so `propagate.ts` cannot carry this unmerged save code into queues. Add back after the base lane `bugfix/repairlostsim-refuse-once-1223` merges:
```json
{"at":"2026-12-23T05:22:42","branch":"bugfix/instantiate-claim-sites-1223","commit":"9ebef44828a9669c00894082b75d698d8fef6f18","kind":"game","scope":"all","base":"310d11fb84ace72980a14bf0181ce5d903cc5fa1","note":"stacked on unmerged bugfix/repairlostsim-refuse-once-1223; not built or run"}
```
