# gapb-sitkeep / gapb-liveness triage (2026-12-19)

Queue clouding-gap-b-1219 (EA, chain clouding-gaps-lenovo-1219, worktree @75a37317a). Branch bugfix/gapb-sitkeep-liveness-1219 from 75a37317a.

## gapb-sitkeep: hollow repro, fixed
- Evidence (job log, step 17): `FAIL: reflect_call until [...recloud out...] not met in 60 s: "recloud: recloud refused lot=0x6C11001AFEEEF710: a Sim a running situation names routes to the lot: sim=Marty Keaton route=near (retry)"`.
- The path under test was reached: ts3native.log has `ts3fixes: desimrefs: kept sim=Marty Keaton situation=HouseParty lot=0x6C11001B8B52BB30 home=1`.
- Cause: step 17 used a plain `reflect_call recloud:...` with a 60 s until. A party guest routing near the lot refuses it by design.
- Fix: step 17 is now `recloud_free` (maxS 180). For a Party it only asks again every second between routes; it never ends the party, and situation_clear refuses household, selected and unknown-scope Sims. No fix behaviour changed. The recloud_free at 75a37317a already handles this ROUTES refusal; the TIED part (bc0ec238a) is not needed here.
- Rerun: tools/harness/queues/clouding-gap-b-rerun1-1219.json (gapb-sitkeep only, pins as clouding-gap-b-1219), dry run exit 0.

## gapb-liveness: hollow repro, NOT fixed (needs a mod-side force op)
- The regex is fine: the hook fires every hour and the real lines match the format, for example
  `ts3fixes: liveness hour: checks 116 short 17 wakeT4 0 wakeT3 0 push 0 pushNo 0 vDraws 0 vWakes 0 ...` and up to `checks 1512 short 1413 wakeT4 0 wakeT3 0 ... vDraws 0`.
  wakeT3/wakeT4/push/vDraws stay 0 in every line. The forced wake never happened.
- Why (static, Liveness.cs LgFloor/LgVisits): short counts before the venue check, so `short` grows while `venue == null` (no community lot within 250 m of the viewers with EA demand >= 1) returns with no wake. vDraws only counts over `sFt4` T4 records. The farcensus at the end says `held=0 far=0`, so there were no T4 or parked Sims to draw from or wake. farstate at the start had held=21.
- The repro also waits instead of forcing: 4 x 240 s at fast speed is about 40 sim hours (Sun 11:00 to Tue 02:12), not 4.
- Next (mod + repro, an Opus lane): add a `LivenessOp` force op, for example `floor-force` (one LgFloor pass with a named venue near the household, T4 record armed first, as FarReproCheck `away-arm` does for F2) and `visit-force` (plan a T4 draw due now). Then the repro: arm T4 records, call the ops, and gate on wakeT4|wakeT3 >= 1 and vDraws >= 1. Make the venue or T4 precondition a `hollow` step. Household, selected and unknown-scope Sims stay excluded (IsPlayerDesc already does this).
- Until then gapb-liveness is not in the rerun queue: rerunning it as it is now gives the same hollow result.

## Remaining steps (not done here)
1. `node tools/selftest-all.ts` (0 FAIL; vanilla.ts --self-check fails while a game job runs).
2. `node tools/harness/gate-check.ts --base 75a37317a`.
3. Chain the rerun after the running chain: `chain.ts --after clouding-gaps-lenovo-1219` with clouding-gap-b-rerun1-1219.json.
4. autoshare the result.

## Force ops built (WIP commit, agent stopped at the context cap)
- `LivenessOp("floor-force")`: one G1 wake now (first idle, not pending T4 record LgT4 would wake; venue = LgVenue, else the community lot nearest the viewers, never a lot that is out). Counts wakeT4, push/pushNo. `LivenessOp("visit-force")`: the day's G2 draw made now (vDraws) and planned due now; LgVisits wakes it at its next frame (vWakes). Reply lines: `floor-force: ok sim=0x... lot=0x... wakeT4 N ...`, `visit-force: ok armed sim=0x... lot=0x... vDraws N`, else `<op>: REFUSED ...` (t4 and viewer counts named).
- Scope: `LivenessCore.ForceMay(held, hasSim, household, selected, scopeKnown)`; no household or no active household = unknown scope = refused. Selftest cases + 3 mutants in LivenessCore.cs, source pin in tools/selftest/liveness/run.ts. liveness selftest PASS. No ini switch changed; no new switch (test-only ops).
- Build: `game-copy/ts3fixes.package.gapb-rerun-1219-ea169` (sha256 prefix eee6026fcd79), builds.json row added, lineage clouding-gaps-lenovo-1219.

## Done 2026-12-19 night (second agent)
- Repro far-gapb-liveness-sv: demote-arm 8, farcensus until held >= 1, floor-force and visit-force polled to the first ok, LivenessStatus read-back, 20 s fast for the hour line (all waits 60 s, HOLLOW with the refusal in the last reply). Queue clouding-gap-b-rerun1-1219: gapb-liveness back, both jobs on ts3fixes gapb-rerun-1219-ea169, dry run exit 0. docs/405 §11 (static review + pre-mortem), fix-ledger row, PLAN line.

## Still to do (as first planned; items 1-3 done above)
1. Repro far-gapb-liveness-sv (repros.json; never print it whole): after the kFarSimFloorCount step, at normal speed: `reflect_call Ts3Fixes.Fixes.LivenessOp ["floor-force"]` with `until` matches `^floor-force: ok ` (everyS 10, maxS 300, `hollow`: "no T4 record or no community lot to arm the floor wake"), same for `visit-force` (`^visit-force: ok armed `); then poll `LivenessStatus` until `wakeT4 [1-9]` and `vDraws [1-9]`; drop or shorten the 4 x 240 s fast waits (one hour change is enough for the hour line, normal speed). Check the agent's reflect_call path name format against another repro first.
2. Queue clouding-gap-b-rerun1-1219.json: add `gapb-liveness` (copy from clouding-gap-b-1219.json), both jobs `fixesPackage` -> `game-copy/ts3fixes.package.gapb-rerun-1219-ea169`, other pins as before; regexCases for any new regex on real line format (see top of this file); update `note`; dry run exit 0.
3. fix-ledger row; repros.json entries before the sweep-* block (if new ids).
4. selftest-all (`--base 75a37317a`, only when no other selftest-all/gate-check node runs), gate-check, push to dev, chain `gapb-rerun-1219 --after <last chain>`, autoshare, short PR #3 post (see the lane brief).

## Next agent (2026-12-19 night, context cap; branch @941cdcc23 + this note)
- Not done: selftest-all (`--base 75a37317a`), gate-check, push, chain, autoshare, PR #3 post. Native unchanged: no native selftest.
- Another selftest-all (pid 28608, not ours) was running; wait for it (`node tools/harness/waitfor.ts pid-exit <pid>` from this worktree; main checkout has no waitfor.ts). Never kill it.
- Chain target at 23:xx: running chains clouding-gaps-lenovo-1219 (clouding-gap-b-1219 running) and clouding-gap2-rerun-1219 (after it, waiting). Check `track.ts status` and probe-out/queue/chain-*.json for a newer one (e.g. gapa2-rerun-1219) before `chain.ts gapb-rerun-1219 --after <last>`.
- Autoshare: copy C:/ts3wt/_selftest-logs/chain-autoshare-gapa2rerun.ts as chain-autoshare-gapbrerun.ts (CHAIN gapb-rerun-1219, WT this worktree, FOLDER 2026-12-19-gapb-rerun-ea-1219-logs, branch name in body), run detached with the chain pid.
- Dry run of clouding-gap-b-rerun1-1219: exit 0; 4 WARN "matches only through a %s/{n} value" on the liveness hour logRequire lines are the same as in clouding-gap-b-1219.
