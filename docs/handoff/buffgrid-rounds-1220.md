# Handoff: buffgrid-rounds-1220 (lane stopped at the context cap, 2026-12-20)

Branch `bugfix/buffgrid-rounds-1220` from `test/ea-v036rc4b-1219` @f9dbb491f, worktree `C:\ts3wt\buffgrid-rounds-1220`
(game-copy is a junction). Brief: `C:\ts3wt\_selftest-logs\buffgrid-250ms-rootcause-1220.md`, PR #3 comment 7876620663.
The rc4 kit and its branch are untouched; this is an option for the Alienware's v0.3.6 rc decision.

## Done (in the WIP commit)
- `BuffGridTickCore.cs`: rule 0 bounds lateness by watchdog steps, not real time. `StaleSteps = 3`, `WatchSteps` reset
  when a rebuild is queued; `WatchStep(gen)` trips on the 3rd step; `Changed` joins while `WatchSteps < StaleSteps`
  (rule 1 keeps the 250 ms check, rule 2 unchanged). New `Gen`: each watchdog watches only its own rebuild, so an old
  watchdog still looping when a newer rebuild is queued does not add a second step per round (would trip after ~1.5
  rounds). Texts: "queued rebuild did not run in 3 task rounds; run by the watchdog" / "...; rebuilt at once".
- `BuffGridTick.cs`: `QueueWatch` captures `c.Gen` into the `Watch(gen)` task; comments updated. Switch unchanged.
- `BuffGridTickTest.cs`: cases (a) late Run after 2 rounds + 12 s real time -> fold, failed 0 (fails on the old code),
  (b) held Run -> watchdog on the 3rd round, failed 1, (c) change after 3 rounds -> rebuilt at once, (d) watchdog
  before Run in the round, (e) second change before Run joins, (f) late Run after the watchdog skipped, (g) old
  watchdog stops without counting, (h) count restarts. `node tools/selftest/buffgridtick/run.ts`: 68 checks, 0 FAIL.
- Mutants: `TS3_SELFTEST_FULL=1 node tools/harness/run-mutants.ts mods/ts3fixes/src/BuffGridTickCore.cs --check "node tools/selftest/buffgridtick/run.ts"`:
  8 killed, 0 survived. The run.ts mutant ("dummy hook object") is NOT FOUND when run on run.ts (its text lives in
  BuffGridTick.cs; pre-existing, not from this lane).
- EA build: `TS3_REF_DIR=C:/ts3wt/buffgrid-rounds-1220/game-copy/assemblies-ea169 TS3_BUILD_DIR=C:/ts3wt/_builds/buffgrid-rounds-1220 node tools/setup/build-fixes.ts --tag buffgrid-rounds-1220-ea169`
  (kBuffGridTick/kBuffGridReuse are already True in TUNING_XML on this base, so `--on` is not needed).
  refs-resolve-check 0 (its line names `game-copy\assemblies`: check whether it read the EA refs). Registered
  `ts3fixes.package.buffgrid-rounds-1220-ea169` sha256 449741d0e86d31c13feceb17b90febc6700c29d7e97a802ac459d7a455e4908c
  (tuning digest 4be527683447 differs from rc4b f51e0169 because of the --tag comment; compare the tuning values),
  copied to `game-copy/ts3fixes.package.buffgrid-rounds-1220-ea169`, lineage buffgrid-rounds-1220.

## Evidence for "one watchdog step per task-loop round" (to write into docs/51 as [inferred])
- [verified bytes, docs/341 §9.1] `Simulator.Sleep(0)`: no sleep entry, the task yields and stays in its run map.
- [verified bytes, docs/341 §9.7] the walk stops when it reaches its start id again, or at the real-time budget,
  storing a cursor the next walk resumes from. So between two steps of the watchdog the cursor passes every other
  bucket once.
- [inferred] `Simulator.AddObject` puts the new Run task into the Task run map at once, and a rehash on bucket growth
  does not skip a node for more than one rotation (hence 3, not 2). The lost-arm of the forced repro
  `ui-buffgridtick-othersim` (hold -> watchdog text after 3 rounds) checks it live.

## Session 2 (2026-12-20, stopped at the context cap)
- Refs risk closed: the build's publicized ref copy (`C:/ts3wt/_builds/buffgrid-rounds-1220/ref/Sims3GameplaySystems.dll`) differs from
  game-copy/assemblies-ea169 by 1 byte (the publicize bit) and from game-copy/assemblies by 12 M bytes, so csc used the EA refs
  [verified]. refs-resolve-check rerun with `--game C:/ts3wt/buffgrid-rounds-1220/game-copy/assemblies-ea169`: 0/0/0/0, exit 0.
- Done (uncommitted in the WIP commit 2): docs/51 §998 (I-998-1; was §872, renumbered at the fold merge), docs/1040 "Rounds rule", fix-ledger line,
  PLAN line 2167 updated; repros.json v036-smoke back to `failed 0[;,]` with regexCases (tonight's two 250 ms watchdog lines and
  the "3 task rounds" line now noMatch); ui-buffgridtick-othersim lost arm now demands "did not run in 3 task rounds;
  (run by the watchdog|rebuilt at once)" with regexCases (all checked by node: match/noMatch true).
- NEW test-only mode `BuffGridTickCheck late` (BuffGridTick.cs): toggle Inspired on the selected Sim, busy-wait 400 ms in the same
  frame, toggle again; returns "failed +N" (rounds rule: +0; old 250 ms rule: +1). NOT compiled yet: the registered package
  449741d0 does NOT contain it. Next: rebuild (same command as above, TS3_REF_DIR/TS3_BUILD_DIR absolute), offline
  `node tools/selftest/buffgridtick/run.ts`, builds.ts add (update sha), then a repro `ui-buffgridtick-late` (set_aging off, trace
  read-back "switch True, ready True", set_speed ultra 30 s, late x3 with mustMatch "failed \+0", grid mustMatch failed 0 + BuffManager
  True, cleanup) with regexCases.

## Session 3 (2026-12-20)
- Rebuilt with the late mode: `ts3fixes.package.buffgrid-rounds-1220-ea169-late` sha256 4bf2a81c13d8166ede1c2f66c846f1a75fc1d3462e1471d63ab81410407f5b88
  (builds.json row, tuning f51e0169 = rc4b), copied to game-copy. refs-resolve-check vs assemblies-ea169: 0/0/0/0. Offline 68/0;
  mutants BuffGridTickCore.cs 8 killed 0 survived (BuffGridTick.cs has no markers; its late mode is game-only).
- Repro `ui-buffgridtick-late` (repros.json, regexCases checked) and queue `v036-ea-buffgrid-rounds-1220.json` (job 1
  v036-smoke-ea, job 2 buffgridtick-late-ea; ts3fixes = -late build, rest rc4b): dry run exit 0, both jobs 9 ok. WIP squashed.

- Chained (session 3, ~07:45 PHT): chain buffgrid-rounds-1220 pid 29508 --after rc4b-rest2-1220; recskip-fix-1220 moved
  behind it (old autoshare 36632 stopped, chain stopped while waiting, restarted pid 31988 --after buffgrid-rounds-1220, autoshare
  relaunched pid 10752, .out3/.err3; no .posted existed). Own autoshare C:/ts3wt/_selftest-logs/chain-autoshare-buffgridrounds1220.ts
  pid 39124 (self-check ok, folder 2026-12-20-buffgrid-rounds-ea-1220-logs). Line: protest-lights4 (running) > rc4b-rest2 > buffgrid >
  recskip > gapb2-rerun3 > gapb-rerun4 > worldquit > timestatue2, all pids alive, no forks. rc4-ea-handoff.md top line; PR #3 7876875416.

## Left to do
4. NOT DONE: selftest-all --base f9dbb491f was blocked (another selftest-all --base 75a37317a ran 3+ min). Run it when no
   selftest-all/gate-check/run-mutants node process runs (check twice 10 s apart), then gate-check same base, then push
   (`git -c credential.helper= -c 'credential.helper=!f() { echo username=x-access-token; echo "password=$PERSONAL_GITHUB_TOKEN"; }; f' push dev HEAD:bugfix/buffgrid-rounds-1220`, verify ls-remote) BEFORE the chain reaches this queue.
