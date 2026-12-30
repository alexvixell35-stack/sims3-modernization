# Queue archive 2026-12-19 (bugfix/clouding-gap-tests2-1219)

Same rule as docs/data/queue-archive-1212.md: moved to `tools/harness/queues/archive/`.

| queue | why the gate picked it | why it is archived |
|---|---|---|
| clouded-festival-1209 | shares repros clouded-festival-sv and clouded-festival-vanilla-sv, changed on this branch; no rewind key, pinned build lacks ledger fixes | never run; fix arm replaced by gap2-festival (clouding-gap-lenovo-1219: same repro, all festival lines plus the docs/398 kick forbids); vanilla arm is kept in clouded-festival-followups-1209, repinned to rc1219d-fold-1219-steam167 |
| clouded-masterpush-sv-1209 | shares repro clouded-masterpush-sv, changed on this branch; no rewind key, pinned build lacks ledger fixes | never run; replaced by gap2-masterpush (clouding-gap-steam-1219: same repro, all save-load and masterpush lines; the config read-backs of the old pin are dropped) |

Not archived: clouded-festival-followups-1209. Its vanilla arm (`Clouded.Born=0`) is the only reference for the festival-state sequence on a loaded lot.

## Second set (bugfix/combined-old-queues-1219, for the gate of test/clouding-combined-1219)

The branch changes 12 existing repros in `repros.json`, so the gate dry-runs every queue that names one. Eleven older queues failed on their own old pins; the base fails the same way but its gate never picks them. Six have a replacement with the same repro and were compared rule by rule (`logRequire`, `logForbid`, steps).

| queue | why the gate picked it | why it is archived |
|---|---|---|
| clouding-gap-lenovo-rerun2-1219 | festival and claims-tied repros; agentPackage missing (situationclear-1219-ea169) | never run; replaced by clouding-gap-combined-1219: the same three jobs, no rule lost |
| clouded-destroy-gate-1211 | repro clouded-destroy-gate-sv; agentPackage missing (clouded-reentry-cpark-1211) | never run; replaced by gap2-destroy-gate in clouding-gap-combined-1219 (repro clouded-destroy-gate-run-sv). Not carried over: the old version line, six settings read-backs and the forbid `cloudedborn: mark replays world-builder data (unknown or none in world)` |
| far-liveness-f2-1213 | repro far-away-sv; pinned build lacks ledger fix 86c588d27 | never run under this name; replaced by gap2-far-away in clouding-gap-combined-1219 (same repro; only the version line and two settings read-backs differ) |
| far-newrepros-1212 | repro far-claims-tied-sv; agentPackage missing (integration-1212d) | never run; its copy far-newrepros-1212-far-sim-1213-ea169 has the same 8 jobs, steps and rules and stays active (one edition is enough) |
| clouded-native-defer-1210 | repro clouded-native-defer-sv; agentPackage missing (native-defer-repro-1210) | never run; its copy clouded-native-defer-1210-1208w has the same job and rules (only the version line differs) and stays active |
| night-fold-next-1213-ea | far-claims-tied and far-away repros; smoke job without stopQueueOnFail | never run; its copy night-savemark-1214-ea has the same 11 jobs and rules (only the version line differs) and stays active |
| recloud-trigger-c2-1211 | repro recloud-auto-hh-sv got progress guards (needed by night-savemark-1214-ea); agentPackage of 1211 | replaced by sv-rcauto-hh in night-savemark-1214-ea (same repro). Its missing rules were added there first (Born and Recloud read-backs, sliced walk, slice and path forbids) and `start lot=` raised from 1 to 3; only the old version line is dropped |
| recloud-trigger-c3-1211 | same, repro recloud-auto-stale-sv | replaced by sv-rcauto-stale in night-savemark-1214-ea. Its missing rules were added there first, including the required `walk stale` line; only the old version line is dropped |
| cfo-1214a | repro farsim-occult-roundtrip changed (gaps B1 hollow fix); agentPackage game-copy/cfo-1214a/ts3agent.package missing | replaced by clouding-gap-b-1219 (same repro, gapb-occult job, current pins) |
| cfo-1214b | same, game-copy/cfo-1214b/ts3agent.package missing | replaced by clouding-gap-b-1219 |
| clouded-catchup-timed-1210 | repro clouded-timed-lights rewritten by the gaps A2 hollow fix; agentPackage ts3agent.package.clouded-cost-1208v missing | replaced by clouding-gap-a2-1219 (same repro); Duet: do not run the old timed queues on the new repros |
| clouded-catchup-timed-1210-1208w | same, ts3agent.package.clouded-cost-1208w missing | replaced by clouding-gap-a2-1219 |
| clouded-catchup-timed-1210-1208x | same, ts3agent.package.clouded-cost-1208x missing | replaced by clouding-gap-a2-1219 |
| clouded-recskip-1205 | repro clouded-recskip-sv changed (gaps B2); fixesPackage ts3fixes.package.clouded-recskip-1205 missing | replaced by clouding-gap-b2-1219 (its job sv-clouded-recskip ported on rc1219d pins) |
| ea-homes-at-load-1211 | repro homes-at-load-china changed (gaps B2); agentPackage ts3agent.package.clouded-1208w-ea169-fold missing | replaced by clouding-gap-b2-1219 (same repro) |

Not archived: `clouded-savecomplete-1205`. Job by job:

- `bp-clouded-savecomplete` (repro `clouded-savecomplete-bp`): never run, no other queue names the repro.
- `sv-clouded-savecomplete`: the save matrix job `sv-savecomplete-recloud-slot` runs the same repro (`clouded-savecomplete-sv`), but its log rules are not the same. It has 13 `logRequire` lines fewer: the Born, Vacant and DesimStub read-backs, born version, `mark-written`, `born list`, `npcpick`, `roundtrip ... differs 0 pending 0`, `status on=1 out=0`, `pagein why=savecomplete ... census=equal`, the `left=0 reclouded=` summary, `recloud out ... same=1`, and `manifest-read lots=0`. Three `logForbid` lines have no exact counterpart (`save flush threw`, `why=savecomplete ... census=differs`, `savecomplete: pagein ... threw`; the general `threw` and `census=differs` rules overlap with them). It adds its own version and save-report rules and 26 forbids. The job therefore stays.
