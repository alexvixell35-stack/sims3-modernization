# v0.3.6 rc4b save matrix: handoff 2 (2026-12-20, ~03:00 PHT)

Branch `test/v036rc4-savematrix-1220`, base d928468ec0. The queue is written and its dry run exits 0. **Not done:** the new reload checks, selftest, gate, push, arming. Do not arm the queue as it is: it would run without reporting resets.

## Done
- `tools/harness/queues/v036rc4-savematrix-1220.json`: three jobs (BP, SV, IP Spring), about 12 min each [estimate from v0.3.5 times], pins v036rc4b-steam167, version read-back 0.36.372-v036rc4. Log rules and regexCases are copied from `bugfix/v036-rc4-smoke-rule-1220` (kBuffGridTick and kBuffGridReuse required, kMoveFlagKeep forbidden).
- `agentArm: sim_gone_load` is set on each job. cycle.ts arms it before each load, so `save_census` can count resets. Not tested on the reload loads.
- `independentJobs` is true and `stopQueueOnFail` false, so one failing world does not hide the others.

## Open problem
The dry run prints `Baseline-IP-Spring.sims3 missing` in the save guard line. Check whether the file is in the Saves folder or elsewhere. Without it the IP job cannot load. BP and SV have hashes.

## Next: reload checks in tools/harness/save-matrix.ts
Households and members, a failed load and a dead game already FAIL. To add, in the `--reload-check` part and in case `reload`:
1. Resets: call agent `save_census` right after the load, before the 60 s play. Fields `resets_armed`, `reset_household`, `reset_other`. Add an info check "Sims reset at load" with both counts. Not armed or no answer = FAIL, otherwise the count would be a false 0. A reset alone is not a FAIL (known limit, Rodney decides).
   `sSlFailedSims` is filled from ObjectStackLoadFailed; check in SimGoneLoad.cs that it covers all Sims and not only the household.
2. Lots: case `reload` stores a list from agent `list_lots` in `expected` (ControlHandlers.cs); the check FAILs on a missing lot id.
3. Objects: agent `list_objects` (ControlHandlers.cs:366). Read its filters and limits first. Compare stable objects only (by id, on the home lot); NPC cars, food and carried items come and go. Missing = FAIL.
4. Optional cause split: `tools/harness/srm3-scan.ts` on `bugfix/srm3-savefail-1220` counts tasks already marked failed in the save file. It tells "failed at save" from "refused at load".
5. Put the comparison in a pure function like `compareReload`, with `--self-check` cases and a mutant line.

## Then, in this worktree
1. `node tools/harness/save-matrix.ts --self-check`, then `node tools/selftest-all.ts` (incremental).
2. Update the queue note ("not gated" text), commit everything, then `node tools/harness/gate-check.ts` at the tip. No commit afterwards. If the lock is held, use a background waiter.
3. `node tools/harness/queue.ts tools/harness/queues/v036rc4-savematrix-1220.json --dry-run`, then push to dev.
4. `TS3_PROPAGATE=0 node tools/harness/chain.ts start v036rc4-savematrix-1220 --after buffgrid-forced-1219 tools/harness/queues/v036rc4-savematrix-1220.json`

## Chains, read 2026-12-20 ~02:55 PHT
| Chain | State | Waits for |
|---|---|---|
| mfk-two-groups-1219 | runs rc4b Steam | not read |
| buffgrid-forced-1219 | waits, 1 queue (srm3-savefail-1220) | mfk-two-groups-1219 |
| cl-night-lp-1219 | waits, 1 queue | cl-night-mv-1219, buffgrid-forced-1219, mfk-two-groups-1219 |

- The command in step 4 makes no cycle: none of the three waits for the new name. It competes with cl-night-lp-1219 for the same slot.
- Reusing the name mfk-two-groups-1219 puts the matrix before clouding, but only if that chain has ended and buffgrid-forced-1219 already runs its queue. Otherwise buffgrid-forced-1219 waits for the new chain too. With `--after buffgrid-forced-1219` that would be a deadlock. Not checked: whether a waiting chain looks at the names again.

## Found on the way
`srm3-savefail-1220.json` at bcb28f1573 (queue of buffgrid-forced-1219) still forbids kBuffGridTick/Reuse in its rc4b job. Those switches are ON in rc4b, so that job is expected to FAIL on the rule, as the smoke job did. Not changed here.

## Done 2026-12-20 night
- Reload census built in save-matrix.ts (censusChecks, takeCensus; self-check: good, lost lot, missing object, lost household Sim, unarmed, no answer). save_census has no lot or object count, so list_lots, list_objects (selected Sim lot, moving types left out) and sims_activity carry them. No agent change.
- Baseline-IP-Spring.sims3 sits in game-copy/harness-saves; queue.ts stages it at its start (player-baseline.ts), the dry-run line says missing before that.
- Pre-mortem: list_objects ids may change across a load (false FAIL on missing objects) or the selected Sim may stand on another lot; read the first result before trusting a FAIL. Moving-type regex may miss a type.
- Static review: pure functions only, no game call added to the load path except save_census, list_lots, list_objects, sims_activity (read-only agent ops).
