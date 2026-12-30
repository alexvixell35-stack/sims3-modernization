# Handoff: release evidence gate (2026-12-20)

Built: `tools/release/evidence.ts` (--list, --check, --write-notes, --collect, --self-test), data in `docs/data/release-evidence/`, publish-public.ts release refusal (--yes), docs/RELEASE.md "Test evidence", ts3-release-wrapup skill.

## Open
- `v0.3.6-contributor.json` comes from branch docs/release-evidence-data-1220 (not on this branch yet; --check fails clearly without it).
- `v0.3.6-ours.json` is a collect of known queue names; the rc4b release queue name was not found (probe-out reads are blocked). Re-run `--collect` with the right names (`name=<tested build sha>` fills the stale check; without a sha the build is "unknown", shown not blocking).
- Verdict names are families ("fireclip"), switches are exact ids (kFireClipHh): map by hand in `<tag>-ours-map.json`; otherwise our PASS rows prove nothing for a switch.
- Unmapped-commit check is noisy (~2900 commits for v0.3.5..c3b4b3e957: code edited without naming a switch). Rodney decides how to bulk-ignore (`ignorePatterns`).
- Open proofs in `v0.3.6-open-proofs.json`: fire-save-half, privacyshoo-ea-rerun (rerun4 queue v036-ea-privacyshoo-rerun4-1220) stay open; savematrix-armwait-1220b recorded done from PR #3 comment 7884756750 (no build sha stated).
- `ranges.json` pins rel c3b4b3e957: move it when rc folds.
- acceptances.json is empty on purpose.

## Session 2 (2026-12-20), stopped at the context cap: items 1-3 are designed, NOT implemented
Verified: tag v0.3.5 is not an ancestor of c3b4b3e957. Real base = b817d1aa21 (ranges.json "base" and "baseReason"). evidence.ts does not read "base" yet: gather() must use it for the net diff and for `git log base..rel` (author and PR lookup).
Design to build in evidence.ts:
- Net diff `git diff -w -U0 base rel -- tools/setup/build-fixes.ts native/ts3native mods/ts3fixes/src ':(exclude)native/ts3native/out*'`. Drop and count (by lines): test files (`*-test.h`, `*-test.cpp`, `selftest*`, `*.cmd`), comment-only lines, whitespace.
- Attribute each hunk to switches by identifier tokens in the changed code and the hunk header function (exact norm match; containment only for names of 8+ chars). Fallback: file-level when the file at rel references at most 3 switches (marked "file-level"). Hunks that only hit switches shipping OFF at rel: dropped and counted. Hunks hitting ON switches make that switch an item (PR #1178: BuffGridTick.cs and BuffGridReuse.cs, default True at both ends). Unattributed hunks: report grouped by file. Then delete the pr1178 entry from manual-items.json and add a self-test (synthetic diff, plus a live check when the refs exist).
- Stale = a hunk attributed to the switch in the net diff from the evidence build commit (builds.json `commit` of the job's fixesPackage/asi pin) to rel.
- New status "ran-on" (ours PASS on a release-defaults pin where builds.json `tuning` has the switch True, effect not asserted), ranked after decision-step, never passing.
- v0.3.6-ours-map.json per job (`queue/job` -> asserts[], ranOn[], why), derived from the queue job `run.repro`, logRequire, fixesRequire, nativeRequire. Empty so far.
- Queue definitions are in git, not in this worktree: c3b4b3e957 and bugfix/privacyshoo-rc5d-pin-1220 hold 32 v036/rc5 queue files; rc1-rc3 (v036-steam-rc1-0306, v036-steam-v036rc2-0306, v036-ea-*-0306) sit in other worktrees. verdict.ts finds definitions and results across worktrees itself. A directory listing of the results folder was refused by the log-guard hook; no workaround tried.
Coordinator facts to apply: rc4b rerun = v036-steam-v036rc4b-rerun1-1220, pin v036rc4b-steam167 (asi commit 06be150f13, branch merge/v036rc4-1219); verdict gives VOID because two worktrees hold same-date results, try verdict.ts from each checkout, leave VOID if refused. v036-fireclip-rounds-1220 ran on v036rc5d-steam167 (asi commit 0e0ae8587e). Contributor join: lowercase, drop leading k, household -> hh; a household twin with no entry of its own shows "covered by base entry only", not tested.

## Session 3 (2026-12-20): items 1-6 built in tools/release/evidence.ts (self-test ok)
- Base from ranges.json (`base`); net diff `base..rel` attributed to switches (`classify`), off-only hunks dropped and counted, unattributed hunks listed by file; pr1178 manual entry removed (caught by the self-test + live diff).
- Stale = hunks of the fix changed between the evidence build commit and rel (`changedSince`); non-sha build = "build unknown".
- Status `ran-on`; `applyMap` reads `<tag>-ours-map.json` (array of {queue, job, switches, level, buildSha, source, note}); household twin without own entry = "covered by base entry only".
- v0.3.6 trial (contributor data from docs/release-evidence-data-1220, ours-map absent): 513 fixes: 1 ours, 30 contributor in game, 86 decision-step, 0 ran-on, 1 offline, 395 none; 81 twins base-only; 136 unattributed hunks in 54 files (top: PetFixCore, SocialRelCore, UnseenFallback, MoveHangCore, LtwFixCore).
- Not done: ours-map file itself (other branch), mapping verdict rows to switches, tuning from builds.json, per-switch bulk ignore for unattributed groups, 395 "none" list review (many may be containment over-attribution; check ON-hit noise).

## Session 4 (2026-12-20), stopped at context cap: steps 1 and 2 partly done
- Step 1 done (commit a09bce070e): contributor, ours-map, ours data + data handoff from the two branches. CHANGELOG/notes not taken.
- Step 2 in evidence.ts (self-test ok): (a) containment keeps only the longest contained name (twin token no longer credits its base); (b) file basename counts only if the file names <=3 switches (Instantiator.cs wired all switches: kInstantiator got 106 hunks); (c) ini keys join only if 8+ chars and unique across sections (Enabled, Mode, Log, Skip, List, Every were fake switches, 36 of 222 extras). Result: 513 -> 470 fixes (291 from --list + 179 extra = long-shipped fixes whose code changed under unchanged defaults). 306 unattributed hunks in 104 files now (was 136; UnseenFallback 30, Fixes 23, ReachAssist 22, BlockedUse 18, FireClip 10, PenWait 10, SyncWaitLog 10).
- NOT done: Row kind new/changed with separate counts in report and notes (extra = net.on not in --list; split evaluate() rows by listed set); steps 3, 4, 5; ours-map rows still empty-switches (many say "kX not in --list": with the net-diff items the real switch can be linked: kNpcLoopExit, kStairWaitEndHh, kPrivacyShoo/Hh; save-path rows are code fixes without a switch, name them as non-switch items).
- rc4b rerun1: coordinator triage d928468ec0 says venue PASS, smoke PASS. tools/harness/verdict.ts by results path was refused by log-guard (probe-out/queue); rows recorded in ours.json with that source; venue mapped to kNpcLoopExit + kNpcStallEnd asserted at build 06be150f13; smoke stays ran-on.
- Note: fixing step 2 moved hunks from "attributed to kInstantiator" to unattributed: step 3 must attribute them by reading callers (manual-items.json with reason, no ignore patterns).

## Session 5 (2026-12-20), stopped at context cap: items 1-3 done, item 4 not started
- New fixes (default changed, or manual item) and older fixes (same default, changed code) have their own counts in --list, --check and --write-notes. Both block --check. Whether older fixes need evidence is Rodney's decision.
- Linked after reading the queue job: `stairlanding` jobs to kStairWaitEndHhMinutes/PassMinutes (the switch kStairWaitEndHh itself ships False), `srm3-sf-rc5-steam` and `sfg-bu-snap-save-steam-rc5d` to the new manual item `save-stack-savehold`. The notes of two stair landing queues (rc3 rerun7sh, rc4b) were read; the other landing rows were matched by job name.
- Taken back: off arms (`showerpeeplan-off`), expectFail before arms (kind EXPECTED-FAIL, also in --collect), kNpcStallEnd in the venue job (only read back as on), kFireClipHh (the job PASS only says the rounds ran; the fire-round-report.ts result was not found: if one exists, set level back to `asserted` with its source). A mapped row no longer credits its family name (kFireClip lost "ours" that way).
- Equal evidence: the fresh row wins over the stale one.
- `v0.3.6-lenovo.json`: verdicts from PR #3 comments 7884756750 and 7882715265, build null, no fix linked. Comments were filtered by "lenovo" + v036 + chain table lines since 2026-12-17, not all read. Its `srm3-sf-rc5-ea` and `v036-showerpeeplan-ea` PASS rows could be linked once their queue definitions are read (the shower queue is not in rel). Not used: `npcstallend-household-12h-1219-ea` PASS (comments 7857425395, 7862563533), run on rc1219 builds, not a v0.3.6 candidate.
- Still unlinked: stairhold (artificial wait, only the alarm path), save matrices and smokes (soak), `srm3-day-fix-removed-steam` (saved-timer fix; needs its own manual item after checking that the save came from `srm3-make-fix-steam`).
- `bgf-forced` is a forced A/B in one call with a control arm: kept as asserted, could be argued to be decision-step. It is stale anyway.
- Counts: 471 fixes. New 292: 5 ours, 19 in game, 85 decision-step, 1 ran-on, 1 offline, 181 none; 268 block. Older 179: 2 ours (1 stale), 10 in game, 8 decision-step, 1 ran-on, 158 none; 168 block.
- Next: the 306 unattributed hunks (no sample read). Parameters of a switch that ships off (kStairWaitEndHhMinutes) count as new fixes; a rule could drop them.

## Session 6 (2026-12-20), stopped at context cap: step 1 done for four classes, step 2 only for SaveHold, step 3 listed but incomplete
Line numbers are lines at the candidate c3b4b3e957 (not this branch), under `mods/ts3fixes/src` or `native/ts3native`. `--check v0.3.6 --full` prints every unattributed hunk as `hunk <file>:<line>`.

- Rules added in evidence.ts (after the switch match, so they only see hunks no switch claims), each with negative self-test cases: `mechanical` (17 hunks: using lines, new delegate declarations, a hook renamed to `_v035`, live-map rows) and `saveHoldHunk` (41 hunks: the added code calls `SaveHold.Put/Get/Drop`, and no scope token in the hunk; they belong to the manual item `save-stack-savehold`).
- 306 hunks became 248 (2348 lines, 97 files). Classes of the 248, by a text match, not by reading each one: 75 change who a fix applies to (docs/1024), 32 are in `*Core.cs` / `*Logic.cs` files, 141 other.
- The SaveHold rule looks at tokens only. A logic change in the same hunk without a scope token would be counted as SaveHold. The 41 hunks were not checked one by one.
- Read: all small files, Fixes.cs, UnseenFallback.cs, FireClip.cs, most of ReachAssist.cs. NOT read: PenWait.cs, BlockedUse.cs, SaveStackDump.cs, SaveHold.cs and the whole-file `*Core.cs` hunks. The list below can therefore miss changes.

### Behaviour changes without a switch of their own
"Feature switch" = turning the whole feature off also removes the change. There is no way to get only the v0.3.5 scope back (`HouseholdToo` no longer does anything). Feature switches were not traced unless named here.

No switch found at all:
- ts3native.cpp:7323 (icguard.inl:27): `ApplyIcGuard` registers inert icall stubs at the first Simulate iteration, in every game. No ini read in `ApplyIcGuard` or the start of `IcGuardRegister`. A refused site leaves the game as it was.

Check first:
- UnseenBoatLand.cs:98: household and selected Sims are no longer exempt from the unseen boat landing. If the landing moves the Sim at once, it is a teleport, and the household rule keeps the exemption there. Not checked.
- UnseenFallback.cs:1245-1301: household Sims now enter the unseen route fallback; the two teleport branches (1269, 1301) keep the exemption through `why == 0`.
- FireClip.cs:341, 370: the react plan step now also changes a plan that succeeded in EA's code, for a Sim who does not put the fire out (before: failed plans only). Gated by `fireclip` / `firecliphh`.
- FireClip.cs:246: the snap flag `SnapUnseenOnly` was "household only when unseen" and is now false for every Sim. The line "snap refused, the household Sim can be seen" still exists, so check where the household test moved.
- VehicleLeaks.cs:208: dead vehicle reservations on the household's own lot are cleared too. VehicleLeaks.cs:452-485: seat repair now runs for a destroyed household Sim; only the release of the car keeps the exemption.

Household and selected Sims now included (docs/1024), feature switch only:
- Unseen: UnseenFallback.cs:527 (held-unseen ignores household Sims aboard), 1106 (deferral); UnseenThrottle.cs:74, 191, 199, 215; WakePark.cs:114, 117 (parking); UnseenSkip.cs:134, 170; UnseenTraffic.cs:192, 227 (cars with household aboard); UnseenViewers.cs:207, 251, 412 (household no longer held as viewers first).
- Route memos and relaxed routing: ObjFailMemo.cs:50, PoolFailMemo.cs:42, ReachCache.cs:216, ReachDoor.cs:219, ReachMemo.cs:193, ReachMemoDish.cs:79, RouteBackoff.cs:629, 903, PetRelax.cs:115, ShareLanes.cs:155, PetArrivePoint.cs:68, ReplanDefer.cs:83, RouteSources.cs:284.
- Caps, deadlines, throttles: OutfitWait.cs:180, 266, PaparazziCooldown.cs:55, ShuffleboardNpcCap.cs:63, BoatRoamCap.cs:71, 123, WildLotSkip.cs:56, ServiceFix.cs:221, SimResetAlarms.cs:150.
- EA bug fixes: CelebrityFans.cs:63 (its household switch is now dead), SibHits.cs:157, 198, ShowStageRelease.cs:107, ShowtimeLogic.cs:219, VhomeFadeWalk.cs:86, 242, 305.
- Worker answers: AutShadow.cs:1027, AutLive.cs:469, 534, 542, 1332, 1400, 1541, AutOffload.cs:335, 1582, 1586, 1600, 1602, 1605; native worldpre.cpp:167, 179, hostcalls.cpp:349, doorshare.cpp:164, ts3native.cpp:6290 (`ArOwnGateOk` is always true).
- Support code of the same change: UnseenFallback.cs:239, 253, UnseenFallbackCore.cs:27, 103, Fixes.cs:4880, 4894, AutLive.cs:1310, ts3native.cpp:6238.

Have a switch after all (attribute next):
- ts3native.cpp:7166: `[Cleanup] RetiredModules` (default 1) moves our retired module files out of Mods\Packages. The call line does not name the key.
- CloudedBorn.cs:784: `WalkHandSave` returns at once unless `savestackmap` is on, and that ships off. WalkStyleLeak77.cs:144 depends on it only in part: `VhLeftToCleanup` has no switch check of its own.

### Next
1. Attribute by enclosing method and callers: git's hunk head is only `namespace Ts3Fixes` for C#, so the method is never seen. Find the method by brace matching in the candidate file, take the switches its body names (at most 3), else those of every caller (depth 2-3, all callers must resolve). For a `*Core.cs` hunk do it per method through `XCore.Method(` calls. An off switch named in a body is no proof that it gates the line: never drop on that. Check the result by eye.
2. Read PenWait.cs, BlockedUse.cs and the Core files, and complete the list above.
3. Decide whether docs/1024 becomes a manual item (one change, about 75 hunks, no switch). That decision and its evidence are Rodney's.
- `--check` counts are unchanged: new 292 (5 ours, 268 block), older 179 (2 ours, 168 block).

## Session 7 (2026-12-20), stopped at the context cap: A and B done, C not started
- A done on docs/release-evidence-data-1220 @455ab2c383: Tested text in docs/release-notes/v0.3.6.md and CHANGELOG.md. Fire/stall: the notes never claimed them tested; an explicit "not tested" bullet was added. fire-round-report.ts finds no round data (no `<pre>-repro.jsonl` kept for queue v036-fireclip-rounds-1220; run on the two `Repro-*.json` summaries it says INSUFFICIENT, 0 rounds). Savematrix PASS: queue srm3-rc5d-1220, job bp-savematrix-v036rc5-steam, pin v036rc5d-steam167, repo c3b4b3e957; only the reload-off case is in the result line. Unfinished saves on rc5d: 30 saves, detector 0 ours, 0 game, 3 unknown (via log-lines.ts); `srm3-scan.ts` result not found, saves gone: PENDING.
- Still PENDING/TO-FILL, no evidence: EA app 1.69.47 result for the final build (TO-FILL), fire half of the save fix (PENDING), privacyshoo on EA app (PENDING), release date in CHANGELOG (TO-FILL), rerun verdict (a) v036-steam-v036rc4b-rerun1-1220 (unknown), the rc5d `v036-steam-v036rc5d-1220` verdict is VOID (no rows).
- B done here @196eb619d4: movesharegiver entry (PR #1109) changed from unclear to decision-step. The PR body probe flips all four money switches together, so it is a combined arm, build not stated; no PR comment names the switch.
- C TODO: the 248 hunks (97 files) are unchanged; `--check v0.3.6 --full` counts unchanged: new 292 (5 ours, 268 block), older 179 (2 ours, 168 block). Follow Session 6 "Next" steps 1-3 (brace-match enclosing method, callers). Not run: the evidence.ts self-test after this session (no code change).

## Session 8 (2026-12-20), stopped at the context budget: 113 of 248 hunks attributed
- New: `docs/data/release-evidence/v0.3.6-hunk-map.json` (entries `{file, at, item|switches, reason}`, `at` = line at rel c3b4b3e957, so re-derive when rel moves) and `HunkMap` support in `classify`/`netDiff`/`gather` (`dropped.mapped`, shown in the net note). Attribution only; no evidence status changed. Self-test ok. Unattributed hunks 248 -> 135 (1851 lines, 82 files). `--check` counts unchanged (new 292: 268 block; older 179: 168 block).
- Method: `git blame -w` of the added lines gives the commit; the commit subject decides. 95 hunks -> manual item save-stack-savehold (commits "Save stack group A..G4", "savestackmap", "Unsavable hook frames", NpPass, TcRoute/CcPlan, SaveHold.cs, SyncWaitLog). 18 -> switches: kFlagWait (FlagWait.cs 108-141), kFireClip/kFireClipHh (FireClip.cs 341, 370, 465, FireClipCore.cs:75), kNpcStallEnd, kBlockedUse (1208), kStairWaitEndHh (CompatResolve:227), kShowerPeePlan (3), kFridgeLine (FridgeBusy:175), RetiredModules (ts3native.cpp:7166, retired-modules.inc).
- Left on purpose: 75 hunks whose blame commits are the docs/1024 household audit (UfWhyCut, hh-audit): the manual-item decision is Rodney's. CloudedBorn.cs:784 and WalkStyleLeak77.cs:144 (depend on `savestackmap`, off) and the savestackmap files SaveStackDump.cs, SavedStacks.cs, SeatClash.cs:268, Fixes.cs:4880: mixed commits, not mapped.
- Next (about 60 hunks): Import-PR Core files and hooks need the PR's switches from v0.3.6-contributor.json (add a `pr` field to the map, or list the switches): AutonomyFix #1122, Batch582h/TravelFix1214 #1127, DatingFix #1126, DeadTuning #1088, FamilyFix #1109, LifeStageFix #1111, LtwFix #1106, MoveFix #1117, MoveHang #1123, OccultFix #1110, PetFix #1113, Reactions #1104, SimbotWater #1089, SocialAvail #1105, SocialRel #1101, SpawnPop #1118, TraitScan #1102; also AlarmSib1205Core (alarmsib), Batch589Logic:416 (#485), BoatRoamCap (#585, check household text), CrowdPort:372 (#658), plandeadline.cpp (#405), worldpre.cpp:179 (#681), UnseenTraffic (#499), UnseenFallbackCore:103 (#589), ServiceFix:221 (#1115), CallCensus:199, DeadRefsDescRev:698, EpBatch1bLogic:567, WildLotSkip:190/193, ReplanDefer:83, UnseenThrottle:74/215, UnseenViewers:251, VehicleLeaks:452, KdExemptSeen (ts3native.cpp:4906), autshadow-run.cpp:51/1045 + unseen.cpp:422/424 (inert AutShadowNative stubs).
- Risk, unproven: autshadow-run.cpp:51, 1045 and unseen.cpp:422, 424 (commit db0ba91e37 "inert AutShadowNative icall stubs when its real registration will not run") look like always-on native code with no own switch (kAutShadow ships off): same class as ApplyIcGuard. Not read in detail.

## Session 9 (2026-12-20), stopped at the context budget: 17 of 135 hunks attributed
- Done: 17 hunk-map entries for the whole-file `at 1` hunks of the import-PR Core files (AutonomyFix, DatingFix, DeadTuning, FamilyFix, LifeStageFix, LtwFix, MoveFix, MoveHang, OccultFix, PetFix, Reactions, SimbotWater, SocialAvail, SocialRel, SpawnPop, TraitScan, TravelFix1214), each with the PR's switches from v0.3.6-contributor.json (fix ids, lower case; the matcher accepted them). Unattributed hunks 135 -> 118 (509 lines, 65 files). `--check` counts unchanged: new 292, older 179, no status raised. Self-test ok.
- Left: 118 hunks, list with `node tools/release/evidence.ts --check v0.3.6 --full | grep "  hunk "`. The 75 docs/1024 audit hunks stay untouched (Rodney decides). Next: the non-Core PR hooks (AlarmSib1205 + Core, Batch582hLogic:90, Batch589Logic:416, BoatRoamCap, CrowdPort:372, plandeadline.cpp:125, worldpre.cpp:167/179, UnseenTraffic, UnseenFallbackCore:103, ServiceFix:221, CallCensus:199, DeadRefsDescRev:698, EpBatch1bLogic:567, WildLotSkip, ReplanDefer:83, UnseenThrottle, UnseenViewers:251, VehicleLeaks:452, KdExemptSeen ts3native.cpp:4906). Method: `git blame -w` of the added lines at c3b4b3e957, the commit subject names the PR; read the PR's switches in the contributor json; attribute only with clear support.
- autshadow-run.cpp:51/1045 and unseen.cpp:422/424 (inert AutShadowNative stubs, db0ba91e37): read in Session 9 review (task A), verdict OK: native icguard.inl registers 0-returning stubs once (g_icGuardDone), only when AutShadow's real registration will not run; no game state, no lock, no allocation per tick (stack buffer, early return); household Sims not touched. Attribution to switch: none (infrastructure, same class as ApplyIcGuard); not mapped yet, needs a manual item decision.

## Session 10 (2026-12-21): hunks all attributed, final proofs added
- ranges.json rel moved c3b4b3e957 -> b0033df2ee (final candidate). Hunk-map `at` is a line at rel: 3 entries shifted and were moved, 5 hunks are new since c3 (celebwaitreact, fertilitybuff) and sit in hh-audit-1024 "by code read".
- 118 unattributed hunks -> 0: manual item hh-audit-1024 (97: 76 by blame of the audit commits, 21 by code read; Rodney said 75), save-stack-savehold +13 (125 hunk-map rows), icall-stub-infra (5, no evidence row, blocks --check), 8 to switches. acceptances.json holds one entry for hh-audit-1024 (Rodney's 12-21 decision, relayed).
- 17 whole-file Core mappings (at 1) carry `broad: true` and a FLAGGED reason; not narrowed (needs reading each Core file).
- Added rows: Steam final2 (5 jobs) and final3 (smoke, bgf-forced) in ours.json + ours-map; EA final3 (smoke-ea, showerpeeplan-ea) in lenovo.json + ours-map.
- Release notes Tested text: docs/release-notes/v0.3.6.md on docs/release-evidence-data-1220. Lines 24 and 28 still say PENDING for the general Steam jobs and the fire save half (older text, superseded in part by the final runs); not reworded.
- --check still fails: 146 new + 173 older fixes without an accepted status, open proofs fire-save-half and privacyshoo-ea-rerun, icall-stub-infra no evidence.
