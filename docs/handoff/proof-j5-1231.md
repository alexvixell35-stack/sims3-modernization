# proof-j5-1231: faulty-mod guards on clouded lots (J5)

Branch `feature/proof-j5-1231`. Queue `tools/harness/queues/proof-j5-1231-ea.json` (EA, pinned to clfinal1231d-ea169, about 32 min, three jobs). NOT RUN. All lines below come from a code read.

## Switch, trigger, line
| Switch | Trigger | Line |
|---|---|---|
| kCloudedModGuardG1 | `recloud-guard:move:F` / `:D` (repro clouded-modguard-ops) | `guard act=cancel entry=E2 phase=F` + `frozen cancel ... why=guard-E2`, `act=flush entry=E2 phase=D` |
| kCloudedModGuardG2 | `recloud-guard:destroy:F` / `:D` | `guard act=cancel entry=E5 phase=F` + `why=guard-E5`, `act=tombstone entry=E5 phase=D`, `guard tombstone ... destroyed=1` |
| kCloudedModGuardLog | `recloud-dirty:*` then `recloud:*` (arm 5) | `recloud: frozen dirty-why lot=0x... why=mark` or `why=both` |
| kCloudedMasterPush | repro clouded-masterpush-sv | `clouded-masterpush: ... list-fx=1`, `check ... dependents=N equal` |
| kCloudedRecordSkip | repro clouded-recskip-sv-fixed-proof (copy without the `reflect_set`) | `recskip: pick ... skips=N`, `census ... differs=0`; `pagein ... fail=N` forbidden |

Each guard arm is followed by a `log_match` of its `guard-test kind=` line: no trigger reads HOLLOW.

## kCloudedErrorTrap: no job
The task asked for a test op that puts a plain object of a loaded lot into `sEtcSilent` so ErrorTrap's `ProcessToBeDeleted` reaches our hook after that lot is out. The code does not fix that timing: the lot would have to be re-clouded between the insert and the end of ErrorTrap's load scan, re-cloud needs sim steps and agent ops, and nothing holds the scan open or says when it ends relative to them. No op was written, no product file changed, and the job was not added. The switch is not proven by this queue.

Possible smaller proof (needs a decision, not built): a test flag set at the main menu makes `EtcDeleteHook.ProcessHook` add the object to the list it was called with (`log == false`). Born lots are then out, so the expected lines are `kept ... reason=lot-out` and `load scan done, kept=1`. It shows that the hook keeps a queued delete while any lot is out, not that the object's own lot is out. Unverified: that ErrorTrap always makes the silent call. The mod set `game-copy/mod-sets/proof-j5-1231-errortrap/` (local) is ready for it.

## Not proven by this queue
- kCloudedErrorTrap (above).
- A script mod that throws in a handler: no fixture exists. The faults are the harness ops standing in for a mod's outside write. Own mod package not built.
- A refused guard-test op reads HOLLOW at its `log_match` step.
- queue.ts:1291-1292 and 5547 plus verdict.ts:181-182 return HOLLOW for missing logRequire lines (read in source, not run).

## Next step
Run the queue.
