# Handoff: gap2 rerun6 triage (2026-12-20), branch bugfix/gap2-rerun7-1220 off 7e25b4215

Source run: clouding-gap2-rerun6-1220 (EA 1.69, chain gap2-rerun6-1220b, build 7e25b4215). verdict.ts: 0 PASS, 2 HOLLOW, 2 FAIL.
Logs: C:\ts3wt\gap2-rerun6-1220\probe-out\queue\clouding-gap2-rerun6-1220-2026-12-20-<job>*.
Agent stopped at the context cap before any fix; no code changed, no build, no rerun queue yet. A game job was running (v036-hh-privacyshoo-ea): static work only.

## gap2-destroy-gate: HOLLOW (trigger designed away), needs a forced repro
- Teleport to the far lot worked: `sim_where ... "lot":"Stoney Falls"` (step 19).
- Step 16 recloud_free already clouded the home; step 20 then got `recloud: REFUSED lot 0x6C11001CBF267060 is clouded already` (the agent reports "begun": the op is async). Harmless.
- Step 21 recloud-here: ClearArea faded the visitor before the drop: `clouded-desim: far-fallback sim=Jamie Jolina why=age-career (stub)`, `clouded-desim: fade sim=Jamie Jolina`, `recloud refused lot=0x0908001FDB5CDC40: a household lives here (desim kept: desim in flight 1)`, then `recloud out lot=0x0908001FDB5CDC40 ... destroyed=12` with no Sim left. No `src=ourdestroy` line.
- Cause [verified by source]: since docs/370 §42 (D10) every re-cloud runs ClearArea (CloudedRecloud.cs ~1553) and refuses while any non-kept Sim is on the lot (`desim in flight (retry)`); with unloaddesim off the Sim-on rule refuses instead. So a Sim is never destroyed inside RcSliceTick's drop loop; docs/405 §9.2 already predicted this ("EA's fade de-sims visitors outside our loop: the queue can be HOLLOW"). Six reruns cannot hit it through the visitor path.
- Next: forced repro per docs/TESTING.md ("events not fired: passes if a forced repro shows the counter"). Proposal: test-only harness op in CloudedBornCheck, e.g. `destroygate-probe:0x<clouded lot>`, that does `CloudedReentryCore.DestroyEnter(on, sCbNativeEv)`, asks the clouded home's page-in (same call EA's Sim.Destroy path reaches), then `DestroyLeave` in a finally; expect `native-defer kind=pagein ... src=ourdestroy` and 6271 +1, page-in done at the next CbStep. NPC home only (refuse household / unknown scope). Needs a ts3fixes build. Alternative: mark the job record-only with Rodney's OK.

## gap2-festival: HOLLOW, not finished
- After step 34 (`hour 3`), festival-state showed `season=2 target=5 kick=1 venue=SummerFestival window=0`; step 40 re-cloud out; step 41 `out=1 markers=0 season=5 target=5 kick=0 venue=ConstructionFestival`; step 43 `test_env season winter` then step 44 still `season=5 target=5 kick=0`. The case-2 wait `out=0 markers=1 season=[1-5] target=[1-5] kick=1` was never met in 180 s (`festival-due ... kick` 0 lines, `festival-kick ... kicked=1` 0 lines).
- Open question for the next agent: does `test_env season winter` move the festival target while the lot is out (target stayed 5)? Read steps 45+ of the log and the repro's expected season sequence before changing anything.

## gap2-claims-tied: FAIL (step failed), not finished
- `step reflect_call ... FarReproCheck ["tied-where"]: ERROR InvalidOperationException: far repro check: where: Jared Frio on lot True lot=Ocean Vista Cottage - 2br, 2ba routing False interaction none (tied-where)`: the rerun6 tied-clear-arm put the NPC on its own home lot, and tied-where refuses that. Check which lot tied-where expects (FarReproChecks.cs) vs where tied-clear-arm SetPositions it.
- Never-log: `lot-limit: (?!needed-load )\S+ lot=0x\w+` 1 line: read it; maybe the same correct refusal as festival (neverLogAllow is only on the festival job).

## gap2-far-away: HOLLOW, not finished
- `no visit bring: EA's visit gate refused every candidate, or no hidden footpath spot near the household home`; `liveaway: brought ... for=(venue|visit|host)` 1 line (want >= 3). Read the step log around 11:52-12:03 for the visit-gate refusal names.

## Gate paperwork still owed with the fix
docs/405 §26 (pre-mortem + static review), PLAN.md line, fix-ledger line, rerun queue clouding-gap2-rerun7-1220.json dry run 0, detached waiter (selftest-all, gate-check --base 7e25b4215), PR #3 triage line.

## rerun7 agent 1 (2026-12-20 evening): claims-tied lot-limit classified, no code yet (context cap)
A game job ran (v036-hh-privacyshoo-ea): static work only. No code change, no build, no rerun queue.

### claims-tied lot-limit line = OUR bug (perf), not the repro
- Line: `ts3fixes: lot-limit: load lot=0x6C11001BA7277F80 ms=15135 limit-ms=15000 end=finished` (claims-tied ts3native.log 3428). Load limit `CloudedLimits.kLoadMs` (15 s of live tick time, SpiStep in CloudedSliced.cs ~360).
- Lot: Mosquito Cove (vacant). The §187 born-second-pass feed re-clouded it at world start (log 3062, 11:48-11:50, before any repro step acted), the camera ring asked it back at once (`clouded-preload: start ... why=cam eta-s=14.8`, `frozen cancel step=drop why=pagein preload`).
- Why 15 s: `sliced-pagein: activated ... ticks=69 ... total-ms=15087 path=limit` = 219 ms average tick. In that window (log 3087-3428) 20 `clouded: cost rcwalk-house ... n=~41300` walks sum to 9990 ms [measured, awk over the us= fields]: 10 re-cloud attempts of the feed (Frio 0x...C82372890, Wainwright 0x...CBE301160, 0x...CBF267060, 0x7D6F001A00D62480), each with TWO unsliced household walks (RcPreDecide + the full RcFacts, `walk-house` stage logged twice per attempt), then refused (`a household lives here (desim kept: far in flight 2)`, `a tied Sim routes to the lot (retry)`). Each walk is one 300-750 ms sim-thread call (RcHouseLots, CloudedRecloud.cs 774) = hitch too.
- Root cause [verified by source]: RcOut uses the sliced walk (RcSlicedWalk, kSliceUs slices, shared by both RcFacts calls through sRcOp) only `if (stepped && RtOurs(id))` (CloudedRecloud.cs ~1455). The §187 feed goes through RcHarness("recloud:0x..") (CloudedSecondMark.cs Cb2FeedStep), so it gets no sliced walk and walks twice unsliced per attempt.
- Proposed fix (smallest): let the feed op take the sliced walk too: condition `stepped && (RtOurs(id) || Cb2Feeding(id))` with `Cb2Feeding(id) = id == sCb2FeedLot || (sCb2Feed.Count > 0 && ... )` - check first that sCb2FeedLot is set before RcOut's first step (it is set only after RcHarness returns "begun": maybe pass a flag through RcHarness instead), and that RcStale/swGen are fine for a feed op. Behind the existing §187 feed switch (RecloudOn) - no new switch needed unless review wants one. Household: unchanged (same refusal rules, only slicing). Expect: no lot-limit at world start, 0 `stage=walk-house` lines for feed ops, `walk-sliced-end` instead. Offline test: a CloudedCore predicate for the condition + selftest case.
- Not done: the line is NOT to be allowed via neverLogAllow (it is a real 15 s starvation).

### Still open (unchanged from above)
- claims-tied `tied-where` ERROR: Jared Frio on his own home lot after tied-clear-arm; read FarReproChecks.cs tied-where vs tied-clear-arm.
- festival hollow, far-away hollow, destroy-gate test-only op: as the rerun6 sections above.

## rerun7 agent 2 (2026-12-20 night): claims-tied lot-limit FIXED (code, build, selftest), NOT RUN
- Fix as proposed above, in docs/405 §26: `CloudedCore.RecloudSlicedWalk(stepped, RtOurs(id), Cb2Feeding(id))` in RcOutIter; Cb2FeedStep sets sCb2FeedLot before RcHarness (the first drive runs inside it), clears it when the op does not begin. RtBudget, RtNpcHold, route-cross stay RtOurs-only. No new switch.
- Selftest: tools/selftest/householdexempt/run.ts: HhTest ok, mutations 139/139 killed (new: feed op unsliced = pre-fix, one-call op sliced). Its 3 "unlisted scope site" FAILs in CloudedRecloud.cs (RcHomeRefusal / npcHome) are pre-existing from 3dd3dc9f9, not this change: review + list in sites.json still owed.
- Build: ts3fixes.package.gap2-rerun7-1220-ea169 (TS3_REF_DIR=game-copy/assemblies-ea169), refs-resolve-check 0/0/0/0, row in builds.json.
- Not done here (other lane / next agent): selftest-all, gate-check, rerun queue clouding-gap2-rerun7-1220.json + dry run, PR #3 line; tied-where / festival / far-away / destroy-gate (triage notes in C:\ts3wt\_selftest-logs\gap2-rerun7-triage-notes.md).

## rerun7 agent 3 (2026-12-20 night): tasks 1-2 mostly done (code, no build), destroy-gate probe + build + queue + waiter owed
A game job ran (v036-hh-privacyshoo-ea): static work only. Stopped at the context guard.

Done (in this commit, not built; selftest-all 217 PASS 0 FAIL):
- recloudtrigger source-shape pin moved to agent 2's `CloudedCore.RecloudSlicedWalk(stepped, RtOurs(id), Cb2Feeding(id))` condition (it failed since 7452da07f).
- householdexempt: the 3 unlisted CloudedRecloud.cs sites (recloud-would op, RcHomeRefusal npcHome / active) reviewed: refusal-only pre-filter of the NPC home pick (UnloadDesimCore.HomeRefusal); RcOut still runs RecloudDecide (household, selected, unknown scope refused). Listed in sites.json (harness / lot). run.ts: ok, 139/139 mutations killed. No check weakened.
- tied-where: FarReproChecks.cs success text `as expected: where ...`; repros.json mustMatch + regexCases moved to `^as expected: where `.
- festival (repros.json clouded-festival-sv, case 1): after the step-18 out check: festival-nodue:1 (STRESS), test_env winter hour 0 (jump 1), test_env season keep hour 0 (jump 2), keep hour 1, festival-nodue:0, then the existing kick=1 wait; the hour-4 step now season keep. ts3agent TestEnv: `"season":"keep"` (fixed mode without ForceRequestSeason, so a jump does not restart the season) and `days_elapsed` read-back (ts3agent build needed). Risk [inferred]: the 3:00 crossed in jump 2 is at DaysElapsed < 1 (no kick pending), so case 1 should still show replay=alarms kick=1 missed=0; if it shows replay=kick missed=1, adjust the logRequire counts (case 3 already has one).
- far-away: Liveness.cs LaForce REFUSED text now counts skips per reason (`gone N home-in N household N gate N first-gate=<FsvHhGate text>`; prefix unchanged, diagnostic only). far-away-sv: two labelled `test_env fixed season keep hour 0` jumps before the visit re-cloud (step 34); EA's gate untouched.

Owed (next agent, in order):
1. destroygate-probe op (design in C:\ts3wt\_selftest-logs\gap2-rerun7-triage-notes.md §4): CloudedBornCheck dispatch next to `festival-` (CloudedBorn.cs ~2908); DgProbe: ShortcutOn("dgprobetest") gate (new switch, default 0, register per docs/registry.md + SwDefault table, NOT in the shipped ini), refuse non-clouded (CbIndex<0), lot.Household null, == ActiveHousehold, ActiveHousehold null, a household or selected Sim on the lot; `t = CbDestroyEnter(); try { CbPageIn(id, "dgprobe") } finally { CbDestroyLeave(t); }`. NevDefers() = kCloudedNativeEventDefer && !(sVnTeleArm||sCaArm) && Depth>0 (CloudedVenues.cs 397), so the job needs kCloudedNativeEventDefer + kCloudedDestroyGate on. Counter 6271 exists (kDgDeferred, CloudedVenues.cs 466): no new counter. householdexempt sites.json entries for the new refusals.
2. Repro step in clouded-destroy-gate-run-sv after the far teleport + recloud of an NPC home (FORCED label), mustMatch `^destroygate-probe: asked lot=0x[0-9A-F]{16} in-now=0 depth=[1-9]`, logRequire `native-defer kind=pagein lot=0x[0-9A-F]{16} depth=[1-9][0-9]* src=ourdestroy`, regexCases (noMatch src=sacs).
3. Builds: ts3fixes + ts3agent EA (TS3_REF_DIR=game-copy/assemblies-ea169), builds.json rows; queue clouding-gap2-rerun7-1220.json from rerun6 (4 jobs, new packages, dgprobetest=1 only in the destroy-gate job ini, version/switch read-backs, regexCases incl. the new LaForce text), dry run 0, fix-repro-check, docs/405 §26 extend, PLAN.md, fix-ledger, selftest-all, gate-check --base 7e25b4215, detached waiter, PR #3 line.

## rerun7 agent 4 (2026-12-20 night): destroygate-probe op coded (task 1), NOT BUILT; stopped at the context guard
A game job ran (v036-hh-privacyshoo-ea): static work only.

Done (this commit):
- `mods/ts3fixes/src/CloudedDestroyGateProbe.cs` (new): `DgProbe(hex)` behind test switch `dgprobetest` (no SwDefault entry = off; set only by the repro's `patches` step, never in the shipped ini). Refuses: switch off, bad/no lot, not clouded (CbIndex<0), no active household (unknown scope), lot without a home or the active household's home, any IsPlayerSim on the lot. Then `t = CbDestroyEnter(); try { CbPageIn(id, "dgprobe") } finally { CbDestroyLeave(t); }`, reply `destroygate-probe: asked lot=0x.. in-now=N depth=N src=..`. No new counter (6271 kDgDeferred exists, CloudedVenues.cs NevDeferPageIn).
- Dispatch in `CloudedBornCheck` next to `festival-` (CloudedBorn.cs).
- repros.json `clouded-destroy-gate-run-sv`, before the final status step: `patches {dgprobetest:true}`, `recloud_free recloud:{{homeLot}}` (accepts out or "is clouded already"), `reflect_call destroygate-probe:{{homeLot}}` waitS 10, mustMatch `^destroygate-probe: asked lot=0x[0-9A-F]{16} in-now=0 depth=[1-9][0-9]* src=ourdestroy$`.
- householdexempt sites.json: the 3 probe sites (harness) + the agent-3 Liveness LaForce split line (its old pin was stale: run.ts FAILed on it). run.ts 0 FAIL.

Owed (next agent, in order):
1. Build ts3fixes EA (`TS3_REF_DIR=game-copy/assemblies-ea169`, name `ts3fixes.package.gap2-rerun7b-1220-ea169`, compile not yet checked) + ts3agent EA (agent-3 TestEnv `season: keep` + days_elapsed), builds.json rows.
2. Queue `clouding-gap2-rerun7-1220.json` from rerun6: new packages; destroy-gate logRequire add `test switches \(override the settings\): (.*, )?dgprobetest=on` [check the read-back line shape: UserDiag.cs prints it at world load, the patches step runs after load here, so it may need a `settings`/switch read-back reflect step instead], `cloudedborn: native-defer kind=pagein lot=0x[0-9A-F]{16} depth=[1-9][0-9]* src=ourdestroy` (existing), regexCases (noMatch src=sacs) incl. the new probe mustMatch and the LaForce REFUSED text; other 3 jobs: dgprobetest absent. Dry run 0, fix-repro-check.
3. docs/405 §26 extend (pre-mortem + static review), PLAN.md line, fix-ledger line, selftest-all, gate-check --base 7e25b4215, detached waiter (template C:\ts3wt\_selftest-logs\turn-t4wake6.cjs), PR #3 line for all 4 gap2 jobs + lot-limit fix.
- selftest-all for this commit: see the commit body.

## rerun7 agent 5 (2026-12-20 night): builds + queue done, fix-repro-check FAIL owed; stopped at the context guard
Done (this commit):
- Builds (compile clean, no C# change needed): `ts3fixes.package.gap2-rerun7b-1220-ea169` sha e37c337755c5 (tuning 2127493fac42), `ts3agent.package.gap2-rerun7-1220-ea169` sha 2c2cb181fa78; refs-resolve-check 0/0/0/0 vs assemblies-ea169 (agent plugin: `--game <ea169> --game build-ea`). Built with `TS3_REF_DIR=<main>/game-copy/assemblies-ea169 TS3_BUILD_DIR=<wt>/build-ea`; copies in main game-copy. Worktree has a game-copy junction now (remove with cleanup.ts / worktree-clean.ts only).
- repros.json `clouded-destroy-gate-run-sv`: switch read-back step after `patches` = `reflect_call destroygate-probe:zz` mustMatch `^destroygate-probe: REFUSED bad lot zz$` (DgProbe checks the switch first, so "REFUSED test switch off" fails the step). Fixed the probe step's mustMatch indentation. far-away regexCases: new-form LaForce REFUSED noMatch lines (`gone N home-in N household N gate N first-gate=...`).
- Queue `clouding-gap2-rerun7-1220.json` (4 jobs, rerun6 + new packages, gateBranch, native-defer regex `depth=[1-9][0-9]*` with noMatch src=sacs and depth=0). `--dry-run` exit 0.

Owed (next agent, in order):
1. `node tools/harness/fix-repro-check.ts` FAILs: `dgprobetest: ts3fixes switch missing from the agent's names list (PatchHandlers.cs)`. Add `"dgprobetest"` to `names` in mods/ts3agent/src/plugin/Handlers/PatchHandlers.cs AND to the `n != ...` default-off list on line 158 (else the patches reply reports it on when unset); rebuild agent as `ts3agent.package.gap2-rerun7b-1220-ea169`, builds.ts add, repin the queue's agentPackage, dry run 0, fix-repro-check 0.
2. Tasks (4)-(6) of the brief: docs/405 §26 extend (pre-mortem + static review), fix-ledger line, PLAN.md line, commit; detached waiter (template C:\ts3wt\_selftest-logs\turn-t4wake6.cjs; selftest-all + gate-check --base 7e25b4215 only inside it); PR #3 "From lenovo" line (rerun6 4 jobs + lot-limit perf fix + test switch dgprobetest).
