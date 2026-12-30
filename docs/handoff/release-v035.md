# v0.3.5 contributor release assembly (branch `release/v035`, base dev master 58bc891e3)

Written 2026-12-12 on the EA laptop. Offline only: no game run. No tag, no GitHub release, nothing public.

## Done
- `import/v035-a` (1ec5f5239) merged clean (c897081e2); `import/v035-b` (2b16c193e) merged (8f5b2a6df), conflicts resolved by hand,
  both sides kept: Fixes.cs Apply list + counter comments, `kCounterSlots` 9530; CheckLiveMap cases; ForcedReproHandlers
  (social_jig + put_in_front comment); repros.json (lane B's 19 entries added before the sweep-* block, semantic merge);
  PLAN.md, PatchHandlers names (union, 1364), registry rows (agent-merge). Registry: dropped the 1988-1991 / 1994-1999
  reservation rows #1040 copied from the public registry (they collide with UnseenOutfitDefer 1981-1999; no code uses them).
- Decision 1 (5c4645d2e): #1003 FireReach.cs / FireClip.cs reverted to 58bc891e3 (diff empty): fireclip = v0.3.4 path.
  docs/629 restored (the import had dropped master's EA RC paragraph) + cut note; repro `reachprop-fire` removed;
  `reachplay-siblings` expectations updated; #1003 results file updated.
- Same rule for reachuse2 (58bc7107b, rule review finding): ReachAssist `RaDoors` gates the door openings and ring places
  of the near step to reachdoor scope for reachuse2's tasks (fire/food/kitchen/carry); new ring tasks always get them.
- Decision 2 (e2c9fcf88): #1021 own commits (6ac9ba8ac..pr/1021) applied; windowreachmemo moved onto the shared memo,
  WindowReachMemoCore.cs + its selftest removed, repros reachmemo-fire / reachmemo-fire-npc added; reachmemofire(hh) OFF.
  Results: docs/data/results/2026-12-12-import-v035-1021.md.
- Decision 3 (8d2206d3f): CHANGELOG v0.3.5 + PLAYERS lines from both lanes. Version `0.36.350-v035rc1` (highest seen on dev
  refs: 0.36.348-int1212cea1).
- proven-fixes: reachdoor, wishdateroothh, wishpetgatehh in the excluded block (self-check failed after lane B's flip).
- swap-stack-audit.csv: lane A's table + lane B's 24 new rows + 4 row updates (lane B's copy had 122 duplicate rows and the
  stale W86TimerHook.RemoveHook row).
- EA asi (ea-build.bat) + native selftest ok; ts3fixes + ts3agent built against game-copy/assemblies-ea169; EA set
  `earc-v035-1212` in game-copy/earc-v035-1212/ and builds.json (4 rows, `builds.ts check` OK each).
- Mutants: no `// mutant:` marker line changed in the merge (only lane docs), so none run.

## Left / next
- selftest-all on the final tree NOT done: run it when no game job runs:
  `TS3_REF_DIR=<repo>/game-copy/assemblies-ea169 node tools/selftest-all.ts` (expected 3 SKIP without the call-graph index).
  Run of 2026-12-13 at df9b4e0d1: 553 PASS, 4 FAIL, 2 SKIP. The four, fixed in a79e5cfbb, each passes alone since:
  - selftest-lock: test fixture only. TEMP is an 8.3 path here, git answers with the long one.
  - offload-override-scan: needs the call-graph index, which is not on the EA laptop; SKIP like its two neighbours now. With an
    index built in a temp folder (1.67 and EA 1.69 assemblies) it passes, and offload3-closure and uselist-writers pass (1.67).
  - track: the test wanted TS3W.exe, TS3_EXE is Sims3Launcher.exe here.
  - idle-watchdog: two causes. The resume scenario mixed the real clock with a fixed one (fails from 2026-12-12 12:04Z on). Behind
    it the fixtures used TS3W.exe; the deadlock sweep did too, a real harness fault on the EA app (a chain that runs the game
    without queue.ts could count as a waiter). Both use GAME_EXE now. No player file is touched.
- Release gate (`gate-check.ts --branch release/v035 --base dev/master --no-stamp`), run 2026-12-13 11:55 PHT at 44ba337de: only the selftest row fails
  for this branch. A second FAIL (mutant-left) was another lane's mutant run in recloud-grave-desc-1213.
  - selftest: no full stamp for the final tree (above). Open.
  - mutation: PASS. The 15 `*Core.cs` files and the four tools have `// mutant:` markers since 6d517e6f5, all killed (one survivor in
    pet-idle-clips.ts got a test case in 44ba337de). The run writes one record per file into the main checkout's probe-out/mutation/; any later edit of such a file needs a new run. No record of another branch
    could be reused: the file contents differ.
  - queues: the eight older queues are replaced and moved to tools/harness/queues/archive/ (docs/data/queue-archive-1213-v035.md).
- Release queues for EA, both pin set `earc-v035-1212`, dry run ok with `TS3_LAUNCH=ea TS3_EXE=Sims3Launcher.exe`, not started:
  - `release-verify-v035-rc1-ea` (5 jobs, about 84 min): smoke with one save and reload, ten short off/on checks in one load,
    tendskip, pet idle with a reload, then 15 min of play on the release ini. Run this one first.
  - `release-onswitch-v035-rc1-ea` (6 jobs, about 76 min): one forced repro per remaining switch whose repro judges itself.
  - They name gateBranch release/v035, so they start only with a green gate.
- Evidence and recommendation for tendskip, turnrealwalk, petidle*, hudselectkeep: last section of
  docs/data/results/2026-12-12-import-v035-a.md.
- Merging feature/v035-proof-1213 changes fix-repro-check.ts and the tree: run its mutants and selftest-all after that merge.
- The worktree has a game-copy junction (made by the selftests): remove only with `node tools/worktree-clean.ts <path> --yes`.
- Steam 1.67 build of the set (Alienware) and release queues: version read-back `^ts3native 0\.36\.350-v035rc1 ` and its
  regexCases; old v0.3.4 queues still pin 0.36.338-rc1211b (expected).
- README "Latest release" line not touched (release wrap-up step).
- Rodney's calls: the nine `kWish*Hh` ON (lane B: in-game off BROKEN / on FIXED), the five weakly proven lane A ONs (recommendation: keep on if
  `release-verify-v035-rc1-ea` passes), readyowndone ON with a native part not run in game.

## Commands
`git -C .claude/worktrees/release-v035 log --oneline 58bc891e3..HEAD`; push with the PERSONAL_GITHUB_TOKEN credential helper.

## Fold 2026-12-13: gotoworkstale-school (bugfix/gotoworkstale-school-1213, 462e63243)
- Merged into release/v035 on top of 1047adfe2 (no conflicts). Our bug since v0.3.0: `kGoToWorkStale` dropped every go-to-school push (docs/574 §9).
- **The final Steam AND EA packages must be rebuilt with this commit** (done after tonight's imports, 20:00 PHT). The Lenovo compiles EA.
  The set `earc-v035-1212` and any Steam set built before this fold do not contain it.
- CHANGELOG line written in plain words, no hiding. Proof job: see queue `v035-school-1213` (not started).

## State 2026-12-13 afternoon (EA laptop), replaces the older "Left / next" items above where they differ
- `readyowndone` is OFF (docs/664 §8). On and checked: `windowreachmemo` (passed in game), `bunkmakebed(hh)`, the nine `wish*hh`,
  `tendskip`, `turnrealwalk`, `petidlerearm`, `petidleversion`, `hudselectkeep` (table in 2026-12-12-import-v035-a.md).
- EA set is now `earc-v035-1213` (285a53bc0): school fix in, readyowndone off. `earc-v035-1212` is out of date and held the Steam
  ini by mistake. EA ini: `ALLOW="Decompress OptsInit WaterJps HostMapIterFix" ALLOW_ON="FootprintIndex LotSinCos ImageGuard"
  node tools/ea-ini.ts --out <dir>`, file `ts3native-ea169-rc.ini` (the same command gives the v0.3.4 file byte for byte).
- Both release queues pin `earc-v035-1213`; dry run and preflight ok. Neither has been started.
- bugfix/harness-ea-exe-1213: its two code commits are picked, the branch is not merged (it is based on the clouding line).
- The gate needs the four files of `steam-v035-school-1213` in game-copy/ for the dry run of queue `v035-school-1213`. They
  exist only on the Alienware. Until then the gate is red here and both release queues refuse to start.
- The set `steam-v035-school-1213` was built with readyowndone on: the final Steam set needs a rebuild from this branch.
- Start order: `release-verify-v035-rc1-ea` first, then `release-onswitch-v035-rc1-ea`. From this worktree:
  `TS3_LAUNCH=ea TS3_EXE=Sims3Launcher.exe TS3_REF_DIR=<repo>/game-copy/assemblies-ea169 node tools/harness/chain.ts start <name> <queue file>`

## Night of 2026-12-13 (Alienware, branch import/night-v035-1213, pushed to release/v035)
Done: publish guard (51bcf074b without its proc-role.ts part, a1e3c2717, d73357f89; publish-public.ts / public-strip.json taken as in d73357f89;
pinnedTuningOff from b671cf4b5 added; stale strip rule for tools/selftest-all.ts removed; `publish-public.ts --self-check` ok).
Public PRs in (one commit each, author kept): #1053, #1074, #1075, #1082 (test tooling, no switch), #1078 buffgridtick + #1079 buffgridreuse (both ON,
his harness A/B; selected-Sim HUD only; tuning XML + CHANGELOG line). Every other open PR: out for tonight (household scope, conflicts, no harness evidence or needs clouding).
Built on Steam: ts3fixes + ts3agent compile (build/ in the worktree, not registered). Native unchanged, not built. `selftest-all --changed --base 61f7252b4`: 88 PASS 0 FAIL.
Mutation record of BasementSweepCore.cs written on this machine (6 killed, 0 survived; run on an LF copy, a CRLF working copy makes the multi-line
marker "NOT FOUND": run-mutants.ts should normalize CRLF in `from`).
Left, in order (Monday 12:00 to 21:00): 1. merge feature/v035-proof-1213 (changes fix-repro-check.ts) and re-run its mutants; 2. full selftest-all on the final tree
(`TS3_REF_DIR=<repo>/game-copy/assemblies-ea169`, no game job running); 3. the Lenovo MUST compile the EA set from this tip (ts3fixes + ts3agent against assemblies-ea169,
the EA set earc-v035-1213 is from 61f7252b4 and lacks the two buffgrid switches); 4. Steam build of the set + builds.ts register, version read-back
`^ts3native 0\.36\.350-v035rc1 `; 5. gate-check `--branch release/v035 --base dev/master` (stamps); 6. release queues:
EA queue row `release-verify-v035-rc1-ea` needs set earc-v035-1213 rebuilt from this tip (then release-onswitch-v035-rc1-ea); buffgridtick/buffgridreuse have no
repro row in the EA queues (their repros ui-buffgridtick / ui-buffgridreuse exist in repros.json).
Decisions for Rodney: buffgrid pair ON on his evidence only (gain small for tick: 212 folds / 10 min); the nine kWish*Hh and five weak lane A ONs from above stay open.

## State 2026-12-13 late evening (EA laptop), replaces every older item above where they differ
- `readyowndone` is ON (proof PASS on EA 1.69, 17:30 PHT, docs/664 §8). `buffgridtick` and `buffgridreuse` are ON (imports #1078, #1079).
- Fault found in #1078 and fixed (e6069a8c7): its "queued" flag stayed set when a world quit killed the queued task; the moodlet panel
  then never rebuilt from buff changes in the next world. Found by reading the code, not seen in a game. The panel pair is HUD only.
- **Steam: build the final set from e6069a8c7 or later.** Later commits change tools, queues and docs only, no mod or native source.
- EA set: `earc-v035-1213b` (built at e6069a8c7; `earc-v035-1213` is out of date). Same asi bytes and same EA ini bytes as
  `earc-v035-1213`; ts3fixes and ts3agent compiled against assemblies-ea169. Both also compile against the Steam 1.67 assemblies.
- Queue key `"edition": "steam"` or `"ea"`: gate-check.ts leaves such a queue out of the gate on the other edition's machine (TS3_EXE
  decides). `v035-school-1213` is Steam; the proof queue and the two release queues are EA.
- `release-verify-v035-rc1-ea` (5 jobs, about 93 min, has the moodlet panel checks now), then `release-onswitch-v035-rc1-ea` (6 jobs,
  about 76 min). Not started. `fixesReport` names only switches verdict.ts can judge; the other repros judge themselves.
- Gate: `TS3_EXE=Sims3Launcher.exe TS3_LAUNCH=ea TS3_REF_DIR=<repo>/game-copy/assemblies-ea169 node tools/harness/gate-check.ts --branch release/v035
  --base dev/master`. A pass writes the stamp the queues ask for; any new commit needs selftest-all and the gate again.
- Start (from this worktree): `TS3_LAUNCH=ea TS3_EXE=Sims3Launcher.exe TS3_REF_DIR=<repo>/game-copy/assemblies-ea169 node
  tools/harness/chain.ts start v035-release tools/harness/queues/release-verify-v035-rc1-ea.json tools/harness/queues/release-onswitch-v035-rc1-ea.json`
- Not proven in a game: `readyowndone` on Steam, the moodlet pair on EA (first in the verify queue), the world-quit fix of #1078.
