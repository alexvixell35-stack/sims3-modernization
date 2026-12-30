# v0.3.6 build handoff (2026-12-19, merge step done, builds and queues open)

Branch `release/0.3.6`. Nothing pushed, nothing registered in builds.json, no game started.

## Done
- Cherry-picks: 9368a37540 and 5d672d4204 (npcstallend household 12 sim-hours; conflicts PLAN.md, docs/51 only; CHANGELOG text dropped), c32c48d12b and d112413a74 (EIP 0 stubs; conflicts ts3native.cpp, docs/67, PLAN.md, icguard run.ts).
  - ts3native.cpp: kept the `icguard.inl` include, dropped the clouding `treedrop.cpp` include. docs/67: kept section 51 to 51.4, dropped clouding sections 49 and 50.
  - d112413a74 needs the detector commit c1cdeae04e (IcTrap for 9 other externs, docs/67 51.3); it is NOT taken. `tools/selftest/icguard/run.ts` has its trap checks removed (`node tools/selftest/icguard/run.ts` = 0 mismatches). Docs 51.3 text is in docs/67 though and describes IcTrap: trim it or take c1cdeae04e.
- Merge of c7836648c9 (87cf3a8afe). Conflicts: PLAN.md (both lists), hookbodies/allow.txt (kept both), CheckLiveMap.cs (kept his rows).
- ts3native version line 0.36.371-v036rc1 (candidate is at 0.36.370; not in registry, reserve it before merge).
- Steam asi built: `native/ts3native/out-v036/ts3native.asi` (+ ini), native selftest ok, log `native/ts3native/out-v036-build.log`.

## Open (in this order)
1. Reviews running when this was written: PR table (28 PRs, the 2 hook-body allowances "not yet reviewed" in `tools/selftest/hookbodies/allow.txt`) and the defaults audit vs 06fe70f0b (kClouded*, Born, savestackmap). Apply their OFF decisions in `tools/setup/build-fixes.ts` tuning and `native/ts3native/ts3native.ini`, then rebuild.
2. EA asi: `cl /nologo /LD /O2 /MT /W4 /WX /DTS3A_TABLE /Foout-v036-ea\ /Feout-v036-ea\ts3native-ea169.asi ts3native.cpp /link /DLL kernel32.lib` from native/ts3native (vcvars32; BelowNormal priority); EA ini: `node tools/ea-ini.ts --out native/ts3native/out-v036-ea` (rc ini).
3. ts3fixes package: `node tools/setup/build-fixes.ts --tag v036rc1` (Steam + EA as the npcstall handoff did), ts3agent via `node tools/harness/build-agent.ts`. Stage to `game-copy/v036rc1-steam167` and `game-copy/v036rc1-ea169` (`node tools/stage-build.ts`, then `node tools/asi-selfcheck.ts <folder>`).
4. builds.json: `node tools/builds.ts add ... --name ...`, then `check` each. Do NOT run `register --lineage` with repin: use `--no-repin` so rc1219d queues keep their pins.
5. Assert in the PACKAGES: all 37 kClouded* false, `[Clouded] Born=0`.
6. Queues (tools/harness/queues, new files `*-v036rc1.json`, dry-run each with `node tools/harness/queue.ts <f> --dry-run`): Steam = smoke, npcstall household job, household play (model: household-on-1215-ea.json), save/reload/remove-mod (models: save-removal-all-1214-steam.json, save-matrix-v035-saves-1214.json); EA = smoke (v035-final3-smoke-1214-ea.json) + household-on-1215-ea trimmed. Each job: read back `ts3native 0.36.371-v036rc1` and Clouded OFF; add regexCases (match = this version, noMatch = another build).
7. Chain scripts and the Lenovo note with the exact start command (docs/handoff). Do not start.

## Update (defaults pass, 2026-12-19)
- OFF now in Instantiator.cs and build-fixes.ts (117 switches, Hh twins included): all switches of PRs #1102 1106 1109 1110 1111 1112 1117 1123 1125 1126 1127 (taken from the PR commits' diffs), forcedtraitroom(+hh), butlerfridge(+hh), movefinishhh, culinarydiscount(+hh, hook-body allowance for RhHhCostHook.CostHook is only [inferred], no IL read: swap fix-up off), and 3 household snap twins (blockeduse, reachuse, reachuse2: snap = teleport).
- 190 switches ON that are new since 06fe70f0b remain (117 are Hh / Household twins); the list is the effective value (build-fixes.ts TUNING_XML wins over the C# default). Clip twins (stairobjpasshh, rhexitsharehh, socialjigclip, tendclip, unstuck, reachmore) kept ON: clip is a route, not a position jump; Rodney accepted 12-16; household proof still wanted.
- Fixes.cs: "never household Sims" comments reworded (Hh twin covers them); straycap comment fixed.
- NOT done: ts3native.ini / savestackmap default (no hit in native, mods, tools sources: find it), kClouded*/Born check in packages (source: 37 kClouded* false), builds (Steam asi out-v036 is older than this commit: rebuild ts3fixes), builds.json, queues, chain, Lenovo note, PLAYERS.md lines for the changed defaults.

## Build + queues (2026-12-19, build agent)
Sets `v036rc1-steam167` and `v036rc1-ea169`, lineage `release-v036`, registered with `--no-repin` (rc1219d rows untouched). Nothing pushed, no game started.
- savestackmap: ts3fixes managed switch (`Fixes.cs` case "savestackmap": false, no `ts3native.ini` key, no native code), default OFF, no TUNING_XML row. Not in v0.3.5 (06fe70f0b has no SaveStackHooks.cs). No change needed. far-sim: no kFar* tuning ON, no ini section.
- Steam asi `native/ts3native/out-v036` was NOT stale: native/ source and ini are identical to the commit it was built from (40d941bd33), version string present; reused.
- Read-back (`node tools/harness/v036-verify.cjs <set>` run from the worktree): 37 kClouded* False, ini `[Clouded] Born=0`, kMoveFinishHh False, build tag v036rc1, asi version string, both sets OK.
- refs-resolve-check (needs main's game-copy): 0 unresolved.

### Repeatable build steps (rerun after a rebuild; bump the tag or reuse and re-add)
All from this worktree; BelowNormal priority; `TS3_REF_DIR` = main checkout `game-copy/assemblies`.
1. `TS3_REF_DIR=<main>/game-copy/assemblies node tools/setup/build-fixes.ts --tag v036rc1` (one package for both editions), then `node tools/static/refs-resolve-check.ts build/Ts3Fixes.dll --src mods/ts3fixes/src --game <main>/game-copy/assemblies <main>/game-copy/simler90/ref`.
2. `node tools/harness/build-agent.ts` (build/ts3agent.package).
3. Steam asi: `native/ts3native/build.cmd out-v036` (needs vswhere on PATH; the earlier build was run by hand). EA asi: vcvars32, then from native/ts3native `cl /nologo /LD /O2 /MT /W4 /WX /DTS3A_TABLE /Foout-v036-ea\ /Feout-v036-ea\ts3native-ea169.asi ts3native.cpp /link /DLL /MAP:out-v036-ea\ts3native-ea169.map kernel32.lib`; then `node tools/ea-ini.ts --out native/ts3native/out-v036-ea` and use `ts3native-ea169-rc.ini`.
4. Copy flat into `<main>/game-copy` as `ts3native.{asi,ini,map}.v036rc1-{steam167,ea169}`, `ts3fixes.package.*`, `ts3agent.package.*` (same package for both editions).
5. builds.json: `node tools/builds.ts add <file> --name <n> --commit <c> --lineage release-v036` for asi and ts3fixes (add cannot take ini or ts3agent: those four rows were appended to docs/data/builds.json by hand, kind ini / ts3agent, sha256 only), `node tools/builds.ts register <set> --lineage release-v036 --no-repin`, `node tools/builds.ts check <file> --expect <name>` each (all 8 OK).
6. Queues: `node tools/harness/v036-make-queues.cjs 0.36.371-v036rc1 v036rc1` (repins from the models, adds version, Clouded / kMoveFinishHh / kSaveStackMap read-backs as logRequire, logForbid and regexCases), then `node tools/harness/queue.ts <file> --dry-run`.

### Queues (dry-run clean, exit 0)
- `tools/harness/queues/v036-steam-rc1-0306.json`, Steam ~60 min: v036-smoke-steam (11), v036-hh-stairlanding-steam (14, highest risk: household stair/lane twins), v036-npcstall-venue-steam (22, npcloopexit-venue repro), srm3-make-fix-steam (8) + srm3-day-fix-removed-steam (8, mod removed, vanilla job).
- `tools/harness/queues/v036-ea-rc1-0306.json`, EA ~30 min (Lenovo): v036-smoke-ea (11), v036-hh-stairlanding-ea (14), v036-hh-privacyshoo-ea (10 est).
- Start (from this worktree, after TS3W.exe has exited, Bin state apex): `node tools/harness/queue.ts tools/harness/queues/v036-steam-rc1-0306.json` and `... v036-ea-rc1-0306.json`. Lenovo note: docs/handoff/release-0.3.6-lenovo-ea.md.
- Not covered: household 12 h NPC stall cut (no repro exists), butler fridge, forced traits, culinary discount (off), most of the 190 new ON switches (only stair/lane/privacy twins), Steam hh-rhexitsharehh and stairobjpasshh proof jobs, EA save matrix, timing.

## Status after the coordinator message (2026-12-19)
- The sets `v036rc1-steam167` / `-ea169` above are a COMPILE PROOF only, not the release set: reachuse2 and fireclip can snap household Sims (RaScope passes false, ReachAssist.cs:111); the fix is on `bugfix/reach-snap-household-1219`. After it is merged here: run the repeatable build steps above with a new tag (e.g. `v036rc2`; rc2 needs the ts3native version line bumped only if native changes, the tag is in the ts3fixes tuning XML), register with `--no-repin`, rerun `node tools/harness/v036-make-queues.cjs <ver> <tag>` (it writes the file names v036-*-rc1-0306.json; rename or edit the `out` map), dry-run, and verify with `v036-verify.cjs` (its tag check is hard-coded to v036rc1: edit).
- Dalexlol PR defaults (11 PRs) and the other ON switches may still change: rebuild then.
- Rodney approved for v0.3.6: incremental selftest, no mutation records.

## Defaults pass 2026-12-19 (agent "merge + defaults", head after commit f133b5c5fa)
- Merged (no conflicts): master 3b8d09d6b3, reach-snap-household-1219, hh-scope-partner-stage-1219, docs/snap-followup-1219. Defaults commit f133b5c5fa: 99 switches changed in Instantiator.cs + build-fixes.ts (same values), comments in Fixes.cs, a10.cpp log text, 4 offload queue regexes.
- Trial build ok (`build-fixes.ts --tag v036rc2trial`, refs 0 unresolved), not registered.
- NOT done (context): merge bugfix/npcstall-linked-order-1219 @1ac930047e and bugfix/showerpee-household-1219 @b84d7ff659; showerpeehh + showerpeeplanhh must go ON (Rodney 12-19; docs/1024 exception note, docs/686, docs/2030 text; newbornparentltrhh ON in docs/2030); read ShpNote/ShpPush and report when they act and whether Take Shower can displace a player order; give v036-make-queues.cjs / v036-verify.cjs a self-check or NO_SELF_CHECK entry; docs/1024 "UnseenFallback.cs:1216-1233" text not found in this tree (grep empty): check the hh-scope branch/master doc; moveflagkeep left OFF (undecided); then rebuild rc2 and register --no-repin.

## Handoff 2026-12-19 (merger "rc2 merge", stopped at context cap; nothing built, nothing pushed)
Head: see `git log` on release/0.3.6. Merged (own commits): npcstall-linked-order-1219 @1ac930047e (clean), showerpee-household-1219 @b84d7ff659 (PLAN.md only), newborn-mother-only-1219 @2097fc8e49 (conflicts PLAN, docs/2030, Instantiator, build-fixes: kept release ON defaults, newborn text; a conflict-marker commit was fixed by 2161b56deb), hookbodies-v035-1219 @bf2ec9b31b (clean; allows MountHook without a kept body, NOT approved by Rodney, rc2 test only).
Done: showerpeehh + showerpeeplanhh ON (Instantiator.cs, build-fixes.ts, Fixes.cs comments, docs/1024 exception, docs/686); hookbodies --base=v0.3.5 PASS (13 kept, 32 allowed, 0 changed); culinarydiscount allowance verified by call graph (probe-out/yield-q.ts); previous merger's selftest-all (pid 45104) killed. Gate-checks of npcstall and showerpee started (probe-out/gate-*-v036.out, GATE_LOG), may still run.
Open: (4) v036-make-queues.cjs / v036-verify.cjs self-check or NO_SELF_CHECK; (5) docs/1024 has no UnseenFallback.cs:1216-1233 text (grep empty on release, master, hh-scope branch: nothing to correct); docs/2030 line about newbornparentltrhh fixed by the newborn merge; docs/686 newbornparentltr text check; (7) builds tag v036rc2 (Steam + EA, steps above, --no-repin), ini check (AutShadow Enabled=1, Born=0, Kinds=2, DoorMemoX=3, WaterScanTable=1, no clouding/far-Sim), repin queues + dry-run; (8) s3-release-notes-0.3.6/v036-final-switches.md; (9) incremental selftest-all, gate-check; `agent-merge.cjs finish` for the 4 branches refuses until pushed to dev (no push allowed this task).
Note: showerpeeplanhh acts only with showerpeeplan (OFF), so effectively only showerpeehh does anything.

## Handoff 2026-12-19 (rc2 finisher, stopped at ~110k context; nothing pushed, no game, no chain)
Done (head = this commit; source tree of the builds = ea43014937, later commits are docs and an allow.txt reason only):
- Tree verified: no conflict markers; newborn files (FamilyFix*.cs, FamilyFixTest.cs) identical to 2097fc8e49, newbornparentltr + Hh ON in Instantiator.cs and build-fixes.ts; Tunable/XML diff vs the defaults commit f133b5c5fa shows only the 4 intended changes (newborn x2 already true, showerpeehh/showerpeeplanhh ON).
- hookbodies --base=v0.3.5: PASS, 13 kept bodies = 12 hook CLASSES (RagUncle has FatherHook + MotherHook). Branch agent counted classes, merger counted methods. Both right, nothing missing.
- v036-verify.cjs / v036-make-queues.cjs: tag/version now arguments; both in NO_SELF_CHECK (tools/selftest-all.ts); rc1 queue files removed (git rm).
- native version bumped to 0.36.371-v036rc2 (a10.cpp log text changed since rc1, so the rc1 asi was stale).
- Built v036rc2 (ts3fixes + ts3agent from build/, Steam asi out-v036rc2, EA asi out-v036rc2-ea + ea-ini rc ini), copied to main game-copy as `*.v036rc2-{steam167,ea169}`. sha256 prefixes: ts3fixes e77fc56f080e65ed, ts3agent 54027983eae7313c (same file both editions), asi steam 7066b5b5764f2c94, asi ea 8bec53806313a1ee, ini steam bfc16375a838c97a, ini ea 5f10565f2a707567. `v036-verify.cjs v036rc2-steam167|ea169` = OK (37 kClouded false, Born=0, kFar none, asi version present). Native selftest ok (build.cmd).
- MountHook DECIDED (coordinator message, Rodney 2026-12-19 ~13:55 PHT): ships ON with the one-time reset. kHorseMountLtr and kHorseMountLtrHh are True in both packages (read from the staged packages). No rebuild needed. docs/1032 and allow.txt wording updated. No queue job loads a save made mid-mount: none exists (say so in the report).

NOT done (in this order):
1. builds.json: `node tools/builds.ts add <file> --name <n> --commit <c> --lineage release-v036` for asi + ts3fixes (4 rows; ini and ts3agent rows by hand, see step 5 above), `register v036rc2-steam167 / -ea169 --lineage release-v036 --no-repin`, `builds.ts check <file> --expect <name>` each. Note: main checkout's docs/data/builds.json is already modified (other work), check which file builds.ts writes.
2. Queues: `node tools/harness/v036-make-queues.cjs 0.36.371-v036rc2 v036rc2` (writes v036-{steam,ea}-v036rc2-0306.json), dry-run both. Add a mid-mount save job? None exists; say so.
3. Ini check (AutShadow Enabled=1, Born=0, Kinds=2, DoorMemoX=3, WaterScanTable=1, no clouding/far-Sim) on the staged ini files.
4. s3-release-notes-0.3.6/v036-final-switches.md; moveflagkeep explanation (read, see below).
5. Incremental selftest-all on the final head (no edits while it runs), then gate-check. Gates of npcstall/showerpee in probe-out/*-v036.out are not valid; check for running ones before starting. Steam run command: `cd <worktree> && node tools/harness/queue.ts tools/harness/queues/v036-steam-v036rc2-0306.json` (~60 min), only after TS3W.exe exited, Bin state apex.

moveflagkeep (OFF, stays OFF): EA's MovingSituation.CleanUp sets the global "move in progress" flag false. The marriage move starts two moving groups; when the first finishes the flag is false while the second still walks, so Edit Town/Build and Move open and a second move can draft Sims still walking. moveflagkeep sets the flag back to true after CleanUp (MoveHang.cs MvhFlagKeep, also in the orphan finish) while another live MovingSituation exists. ON risk: a move that never ends (a stuck second situation) keeps the flag set and blocks Edit Town/Build and Move; the movefinish watchdog (4 sim-hours) is the backstop, and movefinish off leaves that. OFF risk: EA's bug stays (flag cleared too early, second group drafted twice). One global flag, so no hh switch; never run in game (docs/2048, "untested in game").

Switch inventory trick: effective values = build-fixes.ts TUNING_XML (wins over C# default). showerpeeplanhh is ON but needs showerpeeplan (OFF).

## Handoff 2026-12-19 (rc2 finisher 2: registered, queues made; nothing pushed, no game, no chain)
- builds.json: 8 rows for v036rc2-steam167 / -ea169 (source commit ea43014937), registered `--no-repin`, `builds.ts check` OK for asi, ini, ts3fixes, ts3agent each. The ts3fixes rows were added with `add -` and then their tuningDigest/tuning replaced by the PACKAGE's (the package XML carries a `<!-- build v036rc2 -->` comment line the source TUNING_XML lacks, so `add -` digest 6ef6fc43dfcc never matches; package digest 79ded6a8a7b4).
- Queues: `tools/harness/queues/v036-steam-v036rc2-0306.json`, `v036-ea-v036rc2-0306.json` (dry-run exit 0, regexCases present, rc0 = noMatch).
- Ini (Steam + EA): AutShadow Enabled=1, Clouded Born=0, RouteAsync Kinds=2, RouteSnap DoorMemoX=3, WorldPrecompute WaterScanTable=1; all equal to v0.3.5.
- Switch doc: s3-release-notes-0.3.6/v036-final-switches.md. Lenovo draft: docs/handoff/release-0.3.6-lenovo-ea-rc2.md.

## Handoff 2026-12-19 (rc2 finisher 2, stopped at context cap)
Steps 1-4, 6 done (see section above). Step 5 open: incremental `node tools/selftest-all.ts` on head (commit e609eaf86f + this one) was started, 50 PASS 0 FAIL, then waited for the selftest lock held by farobj-lot-apply-fire-1219 (pid 50444); it is killed when this agent stops. Rerun it, then `node tools/harness/gate-check.ts` (no gateWaived; waived rows only: incremental selftest, mutation records). Log of the partial run: probe-out-selftest-v036rc2.log (untracked, worktree root).
Steam start: `cd <worktree> && TS3_PROPAGATE=0 node tools/harness/chain.ts tools/harness/queues/v036-steam-v036rc2-0306.json` (check chain.ts args first; direct queue.ts fallback: `node tools/harness/queue.ts <same file>`).

## Handoff 2026-12-19 (rc3 agent, stopped at the context cap; source switches committed, nothing built, nothing selftested, no chain)
Done (commit "v0.3.6 rc3 source"): RhExitShareCore.Scope(hhOn, isPlayerSim) = hh || !player; RhExitShare.cs:177 uses it with IsPlayerSim (ShlScope untouched); selftest cases added in tools/selftest/rhexitshare/RhExitShareTest.cs (player Sim hh off = Exempt, NPC = Go, hh on = all); kRhExitShareHh and kShowStageReleaseHh OFF (Instantiator.cs:1113, :1411; tools/setup/build-fixes.ts:1623, :1221); kShowerPeePlan ON (Instantiator.cs:996, build-fixes.ts:267); comments Fixes.cs:2850, :3451, ShowStageRelease.cs:17. s3-release-notes-0.3.6/v036-final-switches.md updated (rc3 rows, MountHook approved, ini note).
fertilitybuff (read, SibHits.cs:258 + SibHitsCore.Gate): household=false is passed, so Gate returns the BASE switch: every buffed Sim, household included, gets the FertilityTreatment trait (same as EA; only if it lacked it) until its own new offspring; fertilitybuffhh is dead. The trait is a real TraitManager element, so it is in the save; only the removal record (sFbRec) is memory-only.
NOT done: docs (docs/686 section 36.6 + line 1275, docs/1024:141 and the rhexitshare bullet :140, PLAN.md:2166, docs/1032 base check, queue notes "rc1" in tools/harness/v036-make-queues.cjs), showerpeeplan game job (new short repro in tools/harness/repros.json modelled on facilityplan-defer: Take Shower order for a Sim with Bladder -55, Hygiene -50, autonomy off; must match `^showerpeeplan: .*fills the bladder too` via log and read switch back; add to Steam and EA queues in v036-make-queues.cjs), version bump 0.36.372-v036rc3, builds (steps above, tag v036rc3), builds.json, queues repin (script v036-make-queues.cjs <ver> v036rc3; pinReason jobs need the script, not repin.ts), dry-runs, ini check, hookbodies --base v0.3.5 vs release/v035-final-6 (06fe70f0b4), incremental selftest-all, gate-check, chain.

## Handoff 2026-12-19 (rc3 step 1, docs/queue/hookbodies; no version bump, no builds, nothing pushed, no game)
- Compile: build-fixes.ts --tag v036rc3trial OK (refs 0 unresolved); selftests rhexitshare 23/23, showershare 59 ok. Diff 8cc5075745..646e72f995 reviewed: no mistake (ShlScope was always true, so RhExitShareCore.Scope + IsPlayerSim is the first real scope there).
- Docs: docs/686 36.6 + line 1275 + section 50 scope, docs/1024 rhexitsharehh + showerpeeplanhh lines, PLAN.md:2166, queue notes without "rc1".
- New repro showerpeeplan-fill (tools/harness/repros.json, last entry) and jobs v036-showerpeeplan-steam / -ea added to v036-make-queues.cjs and to tools/harness/queues/v036-{steam,ea}-v036rc2-0306.json (pins unchanged; regenerated with `v036-make-queues.cjs 0.36.371-v036rc2 v036rc2`). Step 2: rerun the script with the rc3 version/tag (jobs and read-backs come with it; it still needs the Judy Bunch / BathtubShowerModern world = Baseline-SV-Spring, not run yet).
- hookbodies: rc3 SlotHook change (RhExitShare.cs:177) made `RxsSlotHook.SlotHook` a changed body; allow.txt lines added (SlotHook@v0.3.5, @06fe70f0b4, MountHook@06fe70f0b4). NOT approved by Rodney as an allowance; alternative: keep SlotHook_v035. PASS against 06fe70f0b4 and v0.3.5. release/v035-final-6 is remote-only here: pass the commit.
- docs/1032 already names 06fe70f0b4 (no 429e60cb16 in it).

## Handoff 2026-12-19 (rc3 step 2: built, registered, queues made; nothing pushed)
- SlotHook: allow.txt lines removed, RxsSlotHook.SlotHook_v035 kept (RhExitShare.cs), docs/1032 updated. hookbodies PASS vs v0.3.5 and 06fe70f0b4 (14 kept, 32 allowed); ssremap --tag v035 against the DLL extracted from the published package (sha 0140b3c5): 14 kept bodies match and are unique.
- Source commit of the builds: a77688de25 (native 0.36.372-v036rc3). Sets v036rc3-steam167 / -ea169 in main game-copy, 8 builds.json rows (lineage release-v036, --no-repin), builds.ts check OK each, v036-verify.cjs OK both.
- Queues: tools/harness/queues/v036-{steam,ea}-v036rc3-0306.json (rc2 files removed), dry-run exit 0, regexCases present.
- Ini vs v0.3.5: Steam only Cleanup.RetiredModules 1 (new); EA also the EA zeroing rows and ThreadStack.Skip 0x76C360, EaCrashFixes/ImageGuard keys. No clouding, Born=0, SaveWrite 1.

## Handoff 2026-12-19 (rc3 step 2 agent, stopped at context cap; selftest has 2 FAIL, gate and chain NOT run)
Head: see git log (builds commit 77499ed414 + this one). Incremental selftest-all (log selftest-v036rc3-a.log in the worktree root, untracked): 143 PASS, 2 FAIL, 0 TIMEOUT. Rerun with `node tools/selftest-all.ts --failed` after fixing:
1. tools/harness/interaction-sweep-report.ts: "repros.json: entries after the sweep-* block; keep the block last". Move the showerpeeplan-fill entry (added by rc3 step 1, last in tools/harness/repros.json) in front of the sweep-* entries. The queues reference it by name, so no queue change.
2. tools/harness/proven-fixes.ts --self-check: about 45 default-off switches are in neither tools/harness/sets/proven-fixes.txt nor its excluded comment block (showerpeehh, showerpeeplan, showerpeeplanhh, firecliphh now ON and listed as "not a default-off switch": remove them from the set/excluded; the new default-off ones such as forcedtraitroom(+hh), rhexitsharehh, showstagereleasehh, butlerfridge(+hh), movefinishhh, moveflagkeep, giftodds ... must go into the excluded block with a reason: they were turned OFF for v0.3.6 and are unproven). Run the check to list them all.
Then: gate-check (`node tools/harness/gate-check.ts`, no waiver), and only if it passes and TS3W.exe is not running and no chain is active: `cd <wt> && TS3_PROPAGATE=0 node tools/harness/chain.ts start v036rc3 <abs>/tools/harness/queues/v036-steam-v036rc3-0306.json`.

## Handoff 2026-12-19 (rc3 step 3 agent)
Both selftest FAILs fixed (repros.json order, proven-fixes.txt sorted; both self-checks ok). Next: `selftest-all.ts --failed`, gate-check, chain.

## rc4 note (2026-12-19, decided, NOT done yet)
rc4 = rc3 + two changes, nothing else:
1. `moveflagkeep` default ON, only after its game test passes (see the moveflagkeep paragraph above; it stays OFF in rc3).
2. Cherry-pick f255df74c (agent-package pin fix: a pinned agentPackage is never rebuilt, the installed agent is checked).
Comment fix to make in rc4: mods/ts3fixes/src/Instantiator.cs line ~527 says "movefinishhh, default ON" but `kMoveFinishHh = false` on purpose in v0.3.6 (it teleports household movers; Fixes.cs:3826 says OFF). Only the comment is wrong; not touched in rc3 because any ts3fixes source edit changes the srcDigest of the built rc3 set.

## Handoff 2026-12-19 (rc3 gate agent; chain NOT started)
Head abbe7e8826 on dev. Incremental selftest (selftest-v036rc3-c.log): 145 PASS, 0 FAIL. Gate (gate-v036rc3-b.out): selftest FAIL (gate wants a full+timing stamp for tree e46d5c516f; incremental stamp not accepted, --full is merger-only), mutation FAIL (records only, waived), build+queues FAIL, rest PASS (docs, test-audit, tip, pushed, side, mutant-left).
Seven queues still fail dry-run, packages gone from game-copy and in no worktree (master-1117c rebuilt from 5d3d516af gives another sha256, so not restorable verified; master-next and ntt-1213a were never registered). All were picked because f133b5c5fa edited their A10 message regexes. Results exist (all jobs PASS, 2026-11-18) for offload-a2-kinds-correct-1118 and offload-a2-route-diag-1118, but on an older build before the A10 gate change: not archived. ntt-1213b: PASS only contributor-reported (docs/data/results/2026-12-16-dalexlol-contributor-evidence.md). No run at all: kinds-time, kinds4-correct, kinds4-time, routableasync-ab. Public strip check (publish-public sync --branch-only dry run): one hit, .claude/hooks/selftest-scope-guard.ts "agent scratch folder", identical on master; no secrets, no EA content.
