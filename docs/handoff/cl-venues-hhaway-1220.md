# cl-venues-hhaway-1220 (branch bugfix/cl-venues-hhaway-1220, base bugfix/rc1219d-fpidle-1219 @c6adc71702)

Cause [verified]: RecloudDecide refuses any lot within kCldFarM (250 m, rect distance, CloudedCensus.cs:28) of a household Sim; the venue sweeps left the household home, so most lots were refused ("near a household Sim", precheck cloudableLots=6 of 20).

## Done (harness only, no mod change)
- tools/harness/sweep-hhaway.ts (new, self-test): planGroups (greedy cover, lot centres as candidate spots, up to 3 groups), farEnough, centreOf/membersOf (read by key name), needCheck (required = max(floor, listed - refused by design); fewer PASS rows = `hollow: ...` with refusal counts per reason; a FAIL row never turns hollow).
- tools/harness/clouded-sweep.ts: sweep args `hhAway` (lot_info per lot, household_where, setup_sims {sims, x, z, autonomy:false}, read-back > hhAwayM, default 334 m = 250 + 64 half lot + 20), `minEqual` (floor; prints `sweep need: census=equal required R (floor F, listed L, refused by design D), got G; refused other: <reason x n>; failed N; not reached N`). A failed move or no spot returns error `hollow: hhAway ...`. Self-test case added. Both off by default.
- Household move is test-only (setup_sims on the harness test world, never a save path).

## Not done (next agent)
1. repros.json: copy the 7 sweep repros (clouded-sweep-as-venues2, -hs-gap, -mh-gap, -rh-gap, -st-gap, -mv-gap, -lp-gap) as `<id>-hh`, adding `"hhAway": true, "minEqual": 3` to their clouded_sweep step args (do not edit the originals: the Lenovo's ll job uses them). regexCases for NEED_RE-style `^sweep need: census=equal required ` lines if used in logRequire.
2. Queue `tools/harness/queues/clouded-sweep-venues-hhaway-1220.json` (v3, package set rc1219d2-fpidle-1219, gateBranch bugfix/cl-venues-hhaway-1220): jobs as, hs, mh, rh, st, mv, lp (order by value; check hs and finished ones with `TS3_REPO=C:\ts3wt\preview-clouding-1219 node tools/harness/verdict.ts`; a world that already passed properly goes last); job 1 short proof (maxLots 4 of as, `stopQueueOnFail`). Copy jobs from clouded-sweep-venues-rc1219d-v2-1219.json / clouding-world-sweeps-1/2-rc1219d-1219.json; replace the `census=equal ... ": 10` logRequire count with the floor (3); keep the venue lines.
3. selftest-all (incremental), gate-check at the tip with the queue in the commit, queue.ts --dry-run, then arm: `TS3_PROPAGATE=0 node <worktree>/tools/harness/chain.ts cl-venues-hhaway-1220 --after rc1219d2-fpidle-1219` and prove no cycle. Gates fail on `mutant-left` while mutants run in the rc4 worktree: wait with a background waiter.
## Risks
- The camera (kCameraNear, LOD distance) is not moved by hhAway: a refusal "near the camera" would show as `refused other` in the need line and end HOLLOW.
- autonomy is left off for the household after the sweep (job ends the game).

## Done 2026-12-20 night (follow-up)
- repros -hh x7 + as-venues2-hh-proof (maxLots 4, minEqual 2) added; clouded-sweep.ts moves the camera to the household spot after each move (soft, logged `sweep hhAway: camera to lot`; self-test asserts it).
- queue tools/harness/queues/clouded-sweep-venues-hhaway-1220.json (8 jobs, dry-run clean); armed after rc1219d2-fpidle-1219 by the finishing agent.

## Handoff 2026-12-20 (late): gate not yet PASS, chain not armed
- First gate (no --base, tip 5d005eea00) FAILED only on build+queues: it diffed against master. Always pass `--base bugfix/rc1219d-fpidle-1219`.
- rh-hh requires kHangout only; mv-hh requires no venue but keeps minEqual 3 (step HOLLOW below 3 census=equal) and logRequire census=equal >= 3.
- Next, in this order, after the v036 gates (bugfix/v036-rc4-ea-unblock-1220 two runs, test/v036rc4-savematrix-1220) have results:
  1. `node tools/selftest-all.ts` in the worktree (incremental; expect 0 FAIL), 2. nothing else to commit, 3. `node <main>/tools/harness/gate-check.ts --branch bugfix/cl-venues-hhaway-1220 --base bugfix/rc1219d-fpidle-1219` (background, exit 4 = another holder), needs GATE PASS at the exact tip, 4. queue dry-run, 5. `TS3_PROPAGATE=0 node <worktree>/tools/harness/chain.ts cl-venues-hhaway-1220 --after <last clouding chain>` after reading live states (no cycle).
