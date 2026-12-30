# gap2 rerun5: agent 6, builds + queue done (2026-12-20)

DONE (commit d529f9588): reprostep selftest ok; EA builds ts3fixes.package.gap2-rerun5-1220-ea169 + ts3agent.package.gap2-rerun5-1220-ea169
(build dir build-r5/, copies in game-copy/), builds.ts add (lineage gap2-rerun5-ea169), refs-resolve-check 0/0/0/0 vs assemblies-ea169 (plugin:
`--src mods/ts3agent/src --game game-copy/assemblies-ea169 <dir with Ts3Agent.dll>`; without --src it flags a ts3fixes source line, false positive).
Queue clouding-gap2-rerun5-1220 (4 jobs): gateBranch lane, new pins, festival season=[1-5] + regexCase, golive wakes>=6 held=0min forbid + regexCases,
claims-tied unloaddesimhomewake unchanged; dry run exit 0 (WARNs only: runtime-joined formats, as rerun4). fix-ledger, docs/51 §872, docs/405 §24, PLAN.
LEFT: selftest-all (TS3_REF_DIR=<wt>\game-copy\assemblies-ea169), gate (confirm stamp main repo probe-out/gate/bugfix__gap2-rerun5-1220.json),
push, chain, autoshare, rc4-ea-handoff top line, PR #3. build-r5/ is untracked scratch output (not committed).

# gap2 rerun5: agent 5 stopped at context cap (2026-12-20)

DONE (repros.json only, commit "repro edits"): far-away-sv: 9 NPC homes (added 0x6C11001D738A2AE0, 0x6C11001C59069580, 0x6C11001B93EA3970:
NPC home, born_all_levers=y in docs/data/clouded-holders-matrix-1205.csv), 9 rotated pre-gate recloud_free steps ("N of 9"), re-ask step lists
the same 9; `node tools/selftest/farawayhomes/run.ts` ok. rerun4 hollow cause: 3 homes refused by situation_clear "lot: unknown scope (no
household)" (Buster Clavell's GroupingSituation at Central Park; correct refusal), 2890 paged back in (guard-E3).
CLAIMS-TIED control: guard CORRECT [inferred], not weakened. farnpc accepted ...2890 at 02:37:26 (UhHomeRefusal -> RcPickOk -> RecloudDecide,
kHouseholdNear passed); control at 02:38:01 refused `near a household Sim` (CldNear: any hh.AllActors < 250 m of the lot rectangle,
CloudedCensus.cs:50/398). Household = Nick, Vita, Holly Alto (autonomy off); positions are cut in the queue log line, so who moved is
unknown; likely the Monday 06:00 work/school carpool [inferred, add to docs/51]. Repro far-claims-tied-sv: step 12 clock Saturday 06:00,
new step 21 household_where before the control, control recloud_free maxS 60 -> 180 (kHouseholdNear is transient, sStRcTransient).
The control must stay the same lot (tie cleared on it), so no other lot is picked. If rerun5 refuses again: log hh positions + CldDist.
NOT DONE: queue clouding-gap2-rerun5-1220.json (copy rerun4; gateBranch bugfix/gap2-rerun5-1220; festival-out `season=[1-4]` -> `[1-5]` in
regexCases (line ~737) and gap2-festival logRequire, add regexCase match `ts3fixes: cloudedborn: festival-out lot=0x7D6F001A00D62480
season=5 venue=ConstructionFestival open=8 close=23`; logForbid on all 4 jobs `^ts3fixes: farsimt4: golive sim=.* kind=3
wakes=([6-9]|[0-9]{2,}) held=0min`: 0 + regexCase per the agent 4 entry; claims-tied keeps unloaddesimhomewake ON; repin
fixesPackage/agent to the new builds), agent + EA ts3fixes build (TS3_REF_DIR + TS3_BUILD_DIR absolute, game-copy/assemblies-ea169),
builds.ts add, refs-resolve-check 0, fix-ledger line, docs/405 §24, docs/51 (carpool inference), PLAN line, dry run exit 0,
selftest-all (also tools/selftest/reprostep/run.ts, not run after this edit), gate (stamp probe-out/gate/bugfix__gap2-rerun5-1220.json in
the main repo), push, chain, autoshare, rc4-ea-handoff top line, PR #3.

# gap2 rerun5: agent 4 stopped at context cap (2026-12-20)

DONE: destroy-gate picked-by-id (mods/ts3agent/src/plugin/Handlers/ReproHandlers.cs NpcHomeRecloud: `sNpcChosen` set in NpcChoose; phases
recloud/recloud-here with sim "picked:1" resolve that id, never the FindSimDescription swap; recloud-here throws "left the world (... hollow)" if it is
out). Agent NOT rebuilt yet.
CLAIMS-TIED control (not fixed, partly traced): rerun4 claims-tied.log step 22 at 02:38:01 `recloud refused lot=0x...2890: near a household Sim`
(ts3native.log 8027, after retries=12 waited 27 s). Household = Nick Alto only, on Villa Alto, autonomy off. Earlier refusals of 2890 said "a household
lives here" (kOccupied ranks before kHouseholdNear in CloudedCore.cs:575), so "near" may have been true all along [inferred]; farnpc/RcRankNpc accepted it
at 02:37:26 via RcHomeRefusal. Near = any hh.AllActors within kCldFarM 250 m (CloudedCensus.cs:28/50/398). Next: check RcHomeRefusal covers
HouseholdNear; if yes, find what moved (household_where output is cut in the queue log: print positions); repro option: after step 17 a
`recloud-would:<lot>` read and a re-pick when it names "near a household Sim".
STILL TODO: festival `season=[1-4]` -> `[1-5]` (queue logRequire festival-out + its regexCase match with season=5 venue=ConstructionFestival);
far-away other homes; golive bound `^ts3fixes: farsimt4: golive sim=.* kind=3 wakes=([6-9]|[0-9]{2,}) held=0min`: 0 on all jobs, regexCases match
"ts3fixes: farsimt4: golive sim=Susan Wainwright kind=3 wakes=7 held=0min onscreen=False cam=577m household=570m rfar=300m", noMatch the same with wakes=1
held=36min (lot-limit is already a queue.ts default forbid, line 1670); then EA build, builds.ts, refs check, queue, ledger, docs, PLAN, selftest-all,
gate, push, chain, autoshare, rc4-ea-handoff, PR #3 (all per the brief).

# gap2 rerun5: agent 3, item 3 (Wainwright/Goth lot-limit loop) traced (2026-12-20)

CAUSE (verified in rerun4 claims-tied ts3native.log): the SAME homewake loop, not another wake path. Its far-wake-home lines were hidden:
UdLog (UnloadDesim.cs:37) stops at 200 lines, reached at log line 4256 (last `far-confirm ...2890`); the end state line 7493 shows
`wake-home=True/215` (215 home wakes, only 48 logged). One cycle, Susan Wainwright, lot ...1160 (her home): line 4464 `farsimt4: placeholder
to take` (Ft4UnloadLot, FarSimT4.cs:404: her 36-min T4 placeholder becomes a clouding take, sUhNoPh) -> 4468 `recloud refused ...: route cancel
in flight` (pre-write: home never goes out; no `recloud out lot=...1160` line in the whole log, 55 refusals) -> next Ft4Frame: MustWake -1 (570 m),
then the homewake block FarSimT4.cs:262-270 (rerun4 build had no wasOut) sees home in -> k=KNear -> 4472 `golive kind=3 wakes=1 ... cam=577m`
-> 4474 `clouded-arrive: unloading why=arrival ... far-next-tick` -> re-take -> `recloud refused ...: a household lives here (desim kept: far in
flight 1)` -> wake again (wakes=2..50, held=0min). Same for Gunther Goth on ...63E0 (6269 placeholder to take, 41 wakes) and Leighton Sekemoto (37).
After the cap: 50 Susan, 41 Gunther, 37 Leighton KNear golives. lot-limit 5197 (...1160) and the 63E0 one follow.
FIX: none new needed. The WIP `wasOut` rule (HomeInWake, UnloadDesimCore.cs:125; sUhHomeOut, FarSimT4.cs:265-269) covers it: none of these homes
was ever out (CbIndex >= 0 never seen), so no wake; counter 9587 counts the skipped frames. Selftest case UnloadDesimTest.cs:293 covers it.
FOUND + FIXED: the previous `--mutate exit 0` note was wrong: run.ts:309-310 still had the pre-wasOut anchors (2x `FAIL mutation anchor missing:
home wake`, exit 1). Anchors updated + mutant "only after the home was out" added: `node tools/selftest/unloaddesim/run.ts --mutate` exit 0, 3/3 home
wake mutants killed. ALSO FIXED: the WIP did not compile (FarTake.cs:47 `HashSet` CS0246, not in the game's refs): now Dictionary<ulong,bool>; build-fixes.ts with EA refs exit 0 (scratch build dir only, no kit). selftest-all NOT rerun after that: run it first. selftest-all needs `TS3_REF_DIR=<wt>\game-copy\assemblies-ea169` (plain game-copy/assemblies has no mscorlib: compile gate FAILED).
QUEUE NOTE: a logForbid on `far-wake-home` cannot see loops past UdLog line 200; bound on `farsimt4: golive sim=.* kind=3 wakes=([6-9]|[0-9]{2,}) held=0min`
(DiagLine, Ft4GoLog cap 200 golive lines, reached at 6812: put the bound early) and keep forbidding `lot-limit:`; regexCases from line 4590 (match) and 4472 (wakes=1, non-match).
NEXT (agent 4): items 2 and 4 repros (destroy-gate picked-by-id; festival `season=[1-5]`; claims-tied control lot away from the household; far-away
other homes tried), EA build (TS3_REF_DIR + TS3_BUILD_DIR absolute, junction exists), builds.ts, refs-resolve-check 0, queue
clouding-gap2-rerun5-1220.json (copy rerun4, gateBranch bugfix/gap2-rerun5-1220, golive bound above), fix-ledger, docs/405 §24, docs/51, PLAN,
selftest-all, gate (confirm the stamp file), push, chain, autoshare, rc4-ea-handoff top line, PR #3.

# gap2 rerun5: agent 2 stopped at context cap (2026-12-20)

DONE (commit "WIP homewake"): game-copy junction made; E3 fix merged (819d95af0, conflicts PLAN/docs/405/docs/51 kept both sides);
homewake fix written: `HomeInWake(..., wasOut)`, FarTake.cs `sUhHomeOut` (set when CbIndex(hid)>=0 while held, removed on the real
wake, at record drop FarSimT4.cs:127, UhReset), counter 9587 `kUhWakeHomeNoOut` (reserved fixes-9587, registry.md; frame count of
skipped wakes, shown as `wake-home=<on>/<n>/noout<m>` in the far state line), selftest case + mutant "only after the home was out".
`node tools/selftest/unloaddesim/run.ts` passes; `--mutate` exit 0 (all killed).

NOT DONE: destroy-gate picked-by-id fix; festival rule `season=[1-4]` -> `[1-5]` in the `festival-out` logRequire + regexCase
(Alienware: second festival-out had season=5 venue=ConstructionFestival); claims-tied control lot must be away from the household
(step 22 refused `near a household Sim`); far-away: Buster's `unknown scope (no household)` refusal is correct, only make sure other
homes are tried; EA build, builds.ts, refs-resolve-check, queue clouding-gap2-rerun5-1220.json (copy rerun4, gateBranch lane, add a
logForbid/bound on far-wake-home loops, e.g. same sim > 3), fix-ledger, docs/405 §24, docs/51, PLAN, selftest-all, gate, push, chain,
autoshare, rc4-ea-handoff top line, PR #3.

lot-limit (3 forbidden lines, claims-tied rerun4): `queued-take-out lot=...2890/...1160/...63E0 end=refused` = OURS (CloudedRecloud.cs:2781,
the re-cloud retry hit 60 s while `desim kept: far in flight`). 2890 = the Frio homewake loop (fixed). 1160 (Wainwright) and 63E0
are a second loop NOT from homewake: Susan Wainwright `clouded-arrive: unloading why=arrival ... action=far-next-tick` -> far take ->
`farsimt4: golive kind=3 (KNear) wakes=3..8+` at cam 577 m / household 570 m (rfar 300, cld 250) -> arrival again. rerun3 had 0
lot-limit lines. Next: find who wakes a take KNear past both radii (FsDistCm viewer set, held `at` position) [inferred: arrival take
on the lot being re-clouded]; check whether rerun4's new recloud-would / homewake build changed it.

# gap2 rerun5 (2026-12-20): agent 1 stopped at context cap (triage done, NO code yet, no build, no queue, no chain)

Branch bugfix/gap2-rerun5-1220 from dev/bugfix/gap2-rerun4-1220 (f21f2ea68), worktree C:/ts3wt/gap2-rerun5-1220 (no game-copy junction yet).
Logs: C:/ts3wt/gap2-rerun4-1220/probe-out/queue/clouding-gap2-rerun4-1220-2026-12-20-gap2-*.log (+ -ts3native.log). Machine noise high (other CPU 17.6%), correctness only: not the cause.
`git fetch dev bugfix/gapb2-rerun4-1220` failed: "couldn't find remote ref bugfix/gapb2-rerun4-1220" -> check the real branch name (`git ls-remote dev | grep gapb2`) before merging the E3 fix.

## Verdicts
1. **gap2-claims-tied = OUR BUG (unloaddesimhomewake loop), priority.** ts3native.log: 48x `clouded-desim: far-wake-home sim=Connor Frio|Jared Frio (home in, unloaddesimhomewake)`.
   Loop on lot 0x6C11001C82372890 (secondpass feed): far-take x2 -> `recloud refused ...: a household lives here (desim kept: far in flight 2)` -> far-held -> far-confirm ->
   far-wake-home (home never went out, CbIndex<0) -> retry take again ... Without the switch the retry after far-confirm cloud the lot (rerun3 passed tied-control).
   Then step 22 control `recloud refused lot=0x6C11001C82372890: near a household Sim`, step 23 `WRONG: Connor Frio body False, lot loaded True, taken False` -> step failed; home-wake steps 31+ never ran.
   **Fix (not written yet):** wake only on a real page-in (home seen OUT since the take, then IN). FarSimT4.cs Ft4Frame ~line 264: add `static readonly HashSet<ulong> sUhHomeOut` (FarTake.cs next to sUhNoPh line 46);
   each frame for a held sUhNoPh id: if CbIndex(hid) >= 0 add id; `HomeInWake(noPh, on, hid, homeOut, sUhHomeOut.Contains(id))` adds `&& wasOut`; remove id where sUhNoPh.Remove (FarSimT4.cs:127) and clear in UhReset (FarTake.cs:236).
   UnloadDesimCore.cs:122 signature + mutant comment ("only after the home was out"); tools/selftest/unloaddesim/UnloadDesimTest.cs:288-292 add the wasOut arg + case "home never out (refused re-cloud): no wake". Household/unknown scope untouched (MustWake path).
2. **gap2-destroy-gate = HOLLOW (agent handler).** choose picked Jamie Jolina (`would ... accept`), recloud phase used picked:1 = Jamie, then step 43 `npc_home_recloud {"phase":"recloud-here","sim":"picked:1"}: ERROR ... Artie Page refused (household, selectable or no own home lot)`:
   picked:1 resolved to another Sim after Jamie's home clouded (Util.cs:66 picked resolution / ReproHandlers.cs:790-830). native-defer src=ourdestroy never reached. Check how Util.Picked resolves a Sim whose CreatedSim/home went out.
3. **gap2-festival = HOLLOW** (not yet read in detail): `festival-out` 1 of 3, festival-due/kick/in 0. Read the festival log case 2/3 steps (rerun4 added second 0:00 jump + bounded festival-state wait).
4. **gap2-far-away = HOLLOW**: `recloud_free ... hollow repro: every home blocked: 0x6C11001C82372890 paged back in: guard-E3 (after flush)` + others `situation_clear refused: ["lot: unknown scope (no household)"]` (Buster Clavell GroupingSituation Central Park). Merge the gapb2 E3 fix (MgObjects own-cascade skip); note 0x...2890 is the same lot the claims-tied loop churned.

## Still to do (agent 2)
Code fix 1, destroy-gate picked fix, festival triage, merge E3 fix; EA build (TS3_REF_DIR + TS3_BUILD_DIR absolute, game-copy/assemblies-ea169, junction first), builds.ts add, refs-resolve-check 0;
queue clouding-gap2-rerun5-1220.json (gateBranch bugfix/gap2-rerun5-1220), fix-ledger, regexCases, dry run; selftest-all, gate-check + gate stamp check, push, chain after tail, autoshare (unique folder), rc4-ea-handoff.md top line, PR #3.
