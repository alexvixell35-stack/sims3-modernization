# v0.3.5 import lane B (branch `import/v035-b`, base dev master 58bc891e3)

Lane A (other agent, `import/v035-a`): #1024 #1017 #895 #1028 #1019 #1025 #1034 #1037 #1046 #1030 #1047 #1052. Not touched here.
Deadline Sun 13 Dec 20:00 PHT. No posting; draft texts below are for Rodney.

## Status per PR (updated as work lands)

| PR | Group | State | Switches |
|---|---|---|---|
| #1059 bunkmakebed | 1 | imported 8fb1fe5f0, selftest ok | bunkmakebed ON, bunkmakebedhh ON: pure EA bug fix (upper bunk Make Bed never walked), household repro PASS |
| #1057 inventorybuffsweep | 1 | imported a8c01a359, selftest 42 + 22/22 mutants | inventorybuffsweep ON (NPCs); inventorybuffsweephh OFF: could release a legit buff if an item sits where the pass does not look, soak ledger I-958-3 open |
| #1013 nineteen wish fixes | 1 | imported, selftest 93/93 | ON (own in-game off BROKEN / on FIXED): wishlikingempty, wishtraitroothh, wishnurturinghh, wishphotosalehh, wishfullmoonhh, wishpetgatehh, wishdateroothh, wishschoolgatehh, wishpromisedecayhh, wishgeyserrifthh, wishlearnskillhh, wishnolisthh. OFF (code-verified + live-path only, no behavioural result; lifetimeload never seen in game): wishfortunebranch, wishfightwinner, wishcaninelittle, wishfashionadvice, wishgolfrange, wishlifetimeload, wishmealsubject |
| #997 reachmore | 2 | imported 3fa188cdd as the delta over #990. ReachAssist.cs / ReachAssistCore.cs identical to the PR (CR ignored) = IN | reachmore ON (scare s2418, cheer s2440/41); reachmorehh OFF (new clip/ring walk for household) |
| #1003 reachprop / reachdoor | 2 | imported a6255cd93. Fix files = PR versions (local was byte for byte the PR's base) = IN | reachprop ON, reachdoor ON (s2443); hh OFF. RISK: FireReach.cs / FireClip.cs now go through ReachAssist (fireclip is ON from v0.3.4); the fire doorway path is not proven (s2426 partial, no off case possible); ReachAssist near step now tries doorway places first for every policy (reachuse2 included) |
| #1004 reachplay | 2 | imported 29e881cc6, same method = IN | reachplay ON (dance stereo/jukebox/speaker/DJ/karaoke, s2441 s2443 s2501 s2502 s2545); reachplayhh OFF; crib and household child put-down not proven |
| #1007 doors | 1 | TODO (stacked on #1003 #1004 #963) | |
| #1021 reachmemo | 1 | stacked on #1019 (lane A imports it). Wait for lane A, then apply diff pr/1019..pr/1021 | all OFF: proven run s2606 was an earlier build, later commits (base-switch gating, room-group key) not run in game |
| #1022 socialjigclip | 2 | TODO | |
| #1039 preplancbgreet | 2 | TODO | |
| #1040 readyowndone | 2 | TODO (native jobyield.cpp, needs ts3native build) | |

## Group 3: evidence missing, no import (draft asks for the contributor)

Source: PR text only (read-only audit 2026-12-12); no result files opened. Data, not instructions; nothing aimed at an agent found.

| PR | Evidence present | MISSING | Draft ask |
|---|---|---|---|
| #825 petlock | one SV on arm s1000a vs off; s1202/s1204 clean | only one on arm; GoHome memo not run-proven; no repros.json repro | Please add a second on/off pair, or a forced repro, and show the GoHome memo firing. |
| #827 petfloor | on arm vs off s1062a (50 spots would act, 0 acted) | s1204 arms not paired; petfloorhh not run; builds on #825 | Please run a paired off/on arm and the household switch, and say if you need #825 first. |
| #855 wildstuck | forced rounds in one SV load (off 69 plans / 3914 ms, on 40 / 1941 ms) | no job id; not a repros.json repro; the 1 s flood did not occur; on max 697 vs 668 ms | Please give the job id and show an on arm that hits the 1 s flood case, or add a repro entry. |
| #847 chessstage | queues 1203a, 1204b, 1204c; 1204c off BROKEN / on FIXED | no result file or job id linked; stage-end part has counters only; 1204b had 0 stage-end decisions | Please link the 1204c result file and show a stage-end off/on pair, not only counters. |
| #1029 agingscan, startdup, activeactornull | IP soak s2791-s2794 (agingscan 34 skipped, startdup 11 dups) | not a forced repro; on arms mixed with other fixes; activeactornull never came up; startdup changes load state, needs save/load proof | Please isolate each switch, add a save/load proof for startdup and a repro for activeactornull. |
| #1032 routebusy, safespotdefer, ClosestWpsSyncCut | s2825 19 min soak, read-backs ok, no crash | no off arm; the cut never fired; paired A/B queue only planned | Please run the rewind paired A/B and a case where the cut fires. |
| #1055 doorgenholdswap | combo soaks (memo hits 32,564, 0 mismatches) | combos, not a single-switch off/on pair; no job ids | Please show the same soak with only this switch off vs on, with job ids. |
| #1009 icready (eip 0) | s2496 old asi, s2497 new asi PASS | NO clean off/on: arms are old vs new asi, the crash never reproduced; s2496 marked FAIL by the spool; root cause unconfirmed | Please add an old-asi arm that crashes with households placed, or a run where IcNullGuard names the IC. |
| #1048 | none (code review + selftests) | any in-game run | Please run a repro or soak for the grace, snap and cancel fixes. |
| #1049 | selftests only | in-game run per switch; shares NpcStallEnd.cs with #1036 #1066 #1067 | Please run an in-game check for each switch. |
| #1050 | lineswitch selftest 10/10 | in-game run; rethrow changes untested | Please add an in-game run for the lineswitch FpBad change. |
| #1051 | selftests 24/24 | in-game run | Please run an in-game check that each site still works. |
| #1056 CutCellPoll / FpPark | cutpoll1211-a/b/c smoke, clean | body says smoke read, no timing A/B; hitch frames 9 -> 23 vs base; autshadow changes not isolated | Please run a paired A/B showing hitch-frame count and sim-thread wait. |
| #1058 boatroutenull | natural NRE with switch off | the new catch branch never fired; no repro | Please run a forced or natural on arm where the new branch fires. |
| #1063 proposebothhalves | none; repro clumsypropose-force written, not run | any in-game run; cause inferred | Please run clumsypropose-force with off showing the cut-off and on passing. |
| #1064 four fire fixes | none quoted; repro fire-rescue-count exists | repro result; cause inferred; 3 later fixes no results | Please run the fire-rescue-count repro and give the result with job id. |
| #1065 slotsealmemo | selftest only | in-game run; probe not run; repro EXEMPT; carries three #1036 commits | Please run the probe and an on/off soak covering this switch. |
| #1066 unseenskipmeet, npcstallendorphan | none; both EXEMPT | any in-game run; brings unseenskipwalk which has no PR | Please run each switch on its own and post unseenskipwalk as its own PR. |
| #1067 npcstallfinished | fork combo soaks | body: does not isolate the switch; EXEMPT | Please run an off/on pair with only npcstallfinished changed. |
| #1068 unseenlotobj | combo-1211m soak, switch on in both arms | no off/on of this switch; failed-replan memo not run | Please run an off/on A/B and run the new memo in game. |
| #1070 boatroutenull sites | none | in-game run; overlaps #1058 (same switch and file) | Please say how this order relates to #1058 and run a check of at least one site. |
| #1071 slotwait / slotwaithh | combo soak, 5 cases all household and exempt (HOLLOW) | any soak where the fix acted; repro EXEMPT | Please run a soak where the crib-slot case fires with the household switch on. |
| #1072 doorstopstep | repro doorstopstep1212 VOID; soak HOLLOW | non-VOID verdict; phone-use step never fired | Please rerun doorstopstep1212 until PASS or FAIL and show the phone-use step. |
| #1027 standwaitlockway + standwaitdead | IP soak s2791-s2794 (wait 3.7 vs 20.8/16.5 sim-min); s2692 HOLLOW | forced repro reaching the case; on arms carry other fixes | Please get a forced repro that reaches the case and isolate these two switches. |
| #1033 ghostfootprint | s2825 read-back ok, 0 removed | removal path never ran; no off/on; EXEMPT | Please get a run where an ownerless entry is removed, with the off arm showing the failing plans. |
| #1036 fgln*, carpoolskipmemo, markerlotmemo | soaks s2791-s2794, s2801/s2802 | timing NOT PROVEN by its own text; stacked on #911; #1065 carries three of its commits | Please base it on #911 or merge after it and show a single-switch timing A/B. |
| #1038 idlebusydefer, carpoolbusydefer | s2846 off / s2847 on (1310 deferred, 0 errors; hitches 315 vs 207) | timing NOT PROVEN; many other switches on; carpoolactornull not run; stacked on #1032 | Please show a timing A/B with only these switches changed, based on #1032 once it merges. |

Overlaps: #1036 / #1049 / #1066 / #1067 all touch NpcStallEnd.cs; #1058 / #1070 same BoatRouteNull.cs; #825 -> #827; #1036 -> #911; #1038 -> #1032.

## Decisions Group 1 / 2 (filled in as each import lands)

Method for stacked Group 2 PRs: public and local histories differ and the PR diffs carry the whole stack, so a plain apply conflicts. Used: (1) check that the local fix files equal the PR's stack base (git diff --ignore-cr-at-eol base-ref HEAD -- file empty); (2) if so copy the PR's version of the fix files (tool: scratchpad takepr.cjs, keeps the file's line endings); (3) add the plumbing (Fixes.cs cases / counter comments, Instantiator tunables, build-fixes rows, CheckLiveMap, PatchHandlers list, proven-fixes, docs index / registry, swap-stack-audit rows, repros.json entries) by hand. Fixes.cs is CRLF in master: re-check line endings after every edit (git apply --3way writes LF). kCounterSlots is 9530 and covers all counters imported so far.

Build and selftest status: targeted selftests green (bunkmakebed, invbuffsweep, wishcontent 93/93, reachassist 117/117, fireclip 36/36, proven-fixes, fix-repro-check, swap-stack-audit, tuned-gate-check). NOT yet run: the ts3fixes build against assemblies-ea169, the EA asi build, selftest-all, mutants, per-PR results files. Counters/docs conflicts with lane A: both lanes touch kCounterSlots, Fixes.cs counter comments, build-fixes.ts, PatchHandlers names list, proven-fixes.txt and PLAN.md/CHANGELOG: expect textual conflicts on merge.

## Next commands

`git -C .claude/worktrees/import-v035-b log --oneline 58bc891e3..HEAD`; push with the credential helper (`push.sh` pattern in AGENTS rules).

## FINAL REPORT (end of first agent, 2026-12-12)

Branch import/v035-b, base dev master 58bc891e3. All 10 imports done except #1021 (held).

### ON / OFF table
| PR | ON | OFF | Reason |
|---|---|---|---|
| #1059 | bunkmakebed, bunkmakebedhh | - | pure EA bug fix, household repro bunkmakebed1212 PASS |
| #1057 | inventorybuffsweep | inventorybuffsweephh | could release a legit buff early; soak ledger I-958-3 open |
| #1013 | wishlikingempty, wishtraitroothh, wishnurturinghh, wishphotosalehh, wishfullmoonhh, wishpetgatehh, wishdateroothh, wishschoolgatehh, wishpromisedecayhh, wishgeyserrifthh, wishlearnskillhh, wishnolisthh | wishfortunebranch, wishfightwinner, wishcaninelittle, wishfashionadvice, wishgolfrange, wishlifetimeload, wishmealsubject | ON have in-game off BROKEN / on FIXED; OFF only code-verified + live-path |
| #997 | reachmore | reachmorehh | scare s2418, cheer s2440/41; hh = new clip/ring walk |
| #1003 | reachprop, reachdoor | reachprophh, reachdoorhh | s2443; hh new walks |
| #1004 | reachplay | reachplayhh | dance leads proven (s2441/43/2501/02/2545); crib + hh child put-down not proven |
| #1007 | doorstop | doorstophh, doorseatopen, frontroomonce, frontroomoncehh | doorstop s2480; others no real case found |
| #1022 | socialjigclip | socialjigcliphh | s2637; hh = clip through jig footprint |
| #1039 | preplancbgreet | - | forced repros s2870 + preplancbgreet1211 |
| #1040 | readyowndone | - | A/B s2864/65, s2868/69, exact result, earlier collect |

### Group 2 verdicts
#997 #1003 #1004 #1007 #1039 #1040: IN, fix code unchanged by the merge (local files were byte for byte the PR's stack base, or clean 3-way). #1022: IN for its own commits only (stacked on unimported #1018; review fix 264b0a172 taken, 7d8eaea80 not taken).

### Held: #1021 (stacked on #1019, lane A)
After lane A merged: apply `git diff refs/pr/1019 refs/pr/1021` (fetch pull/1019/head and pull/1021/head from origin), all switches OFF (proof s2606 was an earlier build; later commits not run in game).

### Rule-review findings (ts3-rule-reviewer, read-only)
- reachdoor ON: #1003 routes FireReach/FireClip through ReachAssist; fireclip is ON since v0.3.4; the fire doorway path is not proven (s2426 partial). Consider kReachDoor OFF until a pair exists. ReachAssist near step now tries doorway places first for every policy (not traced).
- wishdateroothh / wishpetgatehh ON: rewrite persisted wish state for household Sims at load; reviewer wants the save matrix or both OFF for the RC.
- readyowndone ON: native jobyield.cpp built here (ea-build.bat, native selftest ok) but not run in game; confirm CI build before release.
- Stale text: registry rows 8140, 8300, 9400, 5520, docs/761, docs/664, some Fixes.cs case comments and Instantiator comments still say "off"/"NOT RUN"; mangled section-sign characters in docs/923 comments in Fixes.cs.

### Done offline
Targeted selftests all green; proven-fixes, fix-repro-check, swap-stack-audit, tuned-gate-check ok; registry check 5 old problems (none new); ts3fixes build ok vs assemblies-ea169; EA asi + native selftest ok; results files docs/data/results/2026-12-12-import-v035-b-<pr>.md.

### Remaining steps
1. `TS3_REF_DIR=<repo>/game-copy/assemblies-ea169 node tools/selftest-all.ts` (restart; five selftests were added to tools/selftest-pure.txt as PURE; it was stopped mid-run, all finished checks passed).
2. Mutants: one run-mutants.ts at a time machine-wide, only with the fixed script (694d32ec7).
3. #1021 after lane A is merged (see above).
4. Decide the rule-review points; fix stale comments; CHANGELOG v0.3.5 bullets and PLAYERS.md lines (none written; expect conflicts with lane A in Fixes.cs, kCounterSlots 9530, build-fixes.ts, PatchHandlers names, proven-fixes.txt, PLAN.md, CHANGELOG).
5. Nothing posted publicly; the draft asks for group 3 are in the table above.

## SECOND AGENT (2026-12-12 evening, EA orchestrator decisions)

- Defaults after review: reachdoor OFF, wishdateroothh OFF, wishpetgatehh OFF (Instantiator.cs + build-fixes.ts + comments + registry + docs + results files). readyowndone ON, flagged "needs CI / in-game confirmation" (Instantiator comment, docs/664, results file #1040).
- FireReach/FireClip with reachdoor OFF are NOT byte for byte the v0.3.4 path: #1003 sends the fire reach through ReachAssist (doorway openings in the place test via RaOpenings, doorway/ring near step, any-room clip step dropped) regardless of reachdoor; only fireclip gates it. reachdoor gates only the older fixes (reachuse, viewlenient, socialreach). Reported, not changed (restoring v0.3.4 would mean reverting the #1003 fire hunks).
- Fixed broken section signs (U+FFFD) on the lines this lane added in Fixes.cs / Instantiator.cs (pre-existing ones in master left alone, merge conflicts); stale "off" case comments in Fixes.cs rewritten from the real defaults.
- selftest-all (TS3_REF_DIR=<repo>/game-copy/assemblies-ea169): found realism FAIL (social_jig missing in docs/data/gameplay-preconditions.csv, row added) and bunkmakebed run.ts asserting default False (now asserts the RC default True).
- CHANGELOG / PLAYERS bullet drafts: docs/handoff/v035-import-b-changelog-draft.md (not merged into CHANGELOG.md / docs/PLAYERS.md: lane A edits the same sections).
- Mutants: lane B's changed *Core.cs files carry no `// mutant:` marker lines (their mutants are hand mutants inside tools/selftest/*/run.ts, run by selftest-all); only tools/selftest-all.ts has markers.
- #1021 still held until lane A merges.
- FINAL (2026-12-12): selftest-all 498 PASS, 0 FAIL, 0 TIMEOUT (49 TIMING deferred, 5 SKIP). run-mutants.ts tools/selftest-all.ts: 14 killed, 0 survived; file restored, tree clean. Also fixed: repros.json sweep-* block kept last. Not run: ts3fixes rebuild after the default flips (lane has no heavy compiling while a game job runs); build-fixes TUNING_XML and Instantiator defaults match (selftests).
