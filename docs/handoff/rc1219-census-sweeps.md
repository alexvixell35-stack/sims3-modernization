# rc1219-census-sweeps handoff (2026-12-17)

Branch `bugfix/rc1219-census-sweeps`. Harness only, no game run, no code build. Source: survey U2/U3 (`docs/handoff/rc1219-census-survey.md`).

## Queues (`tools/harness/queues/rc1219-census-<w>.json`, one job each, `<w>-clouded-sweep-rc1219`, repro `clouded-sweep-<w>`)
sv, bp, tb, rv, mf, su, ap, china, france. ip and ol already have data (lane A queues `rc1219-A-*`). Each is the lane A ip queue (80 logRequire / logForbid / regexCases, `scriptErrorsMax 0`, `Clouded.Born` + recloud + census switches read back, `cloudableLots`-style sweep with rewind) with the repro swapped.
FAIL on: `census=differs`, `differs lot=`, sweep summary `FAIL 0, not-reached 0` / `idsrefs differs 0` / `maptagpos differs 0` (repro expect), `unresolved` refs, a page-in that does not land (`sliced-pagein: requeued`, `not queued`, `pagein-retry-refused`, `census=none`). Lots never back empty is the sweep's own FAIL. 90 min timeout, est. 15-20 min.
The template needs-key `needs` is dropped (master queue.ts does not know it).

## Pin
PLACEHOLDER `clouding-1216-steam167` (asi, ini, fixes, agent). Not registered in master builds.json (lives on the integration branch): each queue carries `auditWaive.unregistered-pin` with that reason. When the RC integration build is registered with `builds.ts register <set> --lineage integration`, repin.ts moves them (docs/1010). If the lineage does not match, run `node tools/harness/repin.ts <set>` by hand. Run only after the rc1219 fix lanes merged. `--dry-run`: 9 of 9 exit 0, 80 ok 0 warn 0 fail each; remaining P lines (wait-progress on `game_state`, reach WARN on `reflect_call` after `picker_play`) are in the shared repro and unchanged since base.

## Split (docs/data/world-coverage-config.json, extended here)
- main (Alienware, Steam): bp ap china mf sv france (ip already)
- ea-laptop (Lenovo, EA): tb rv su (ol already)
Each world is its own queue, so `--only` is not needed; split.ts prints the proposal per queue. Same queue file runs on either machine (TS3_MACHINE).

## U3 (china, france)
`repros.json` `clouded-sweep-china` / `-france` already travel first (`travel_vacation` twice: mark trip, then born trip) and the sweep must run inside the vacation world, so a travel before the sweep cannot be removed. The first trip of `china-clouded-sweep-1215` failed: it is the C1 travel bug (`rc1219-travel-saves` task 1, open, `BoardOrig` / hold, no `TravelToVacationWorld`). [verified: lane C handoff lines 11-28]. Dependency, no workaround: `rc1219-census-china` and `-france` wait for the C1 fix. su (travel_university) and the sv queue after a travel-home share the risk, [inferred]. No harness change for travel; self-test not needed (no repro edits).

## Not done / risks
- No game run. Placeholder build: sweep numbers need the RC build.
- Lane A (A1/A2) fixes change ip/ol/france/mf/su results: sweeps run after they merge.
