# Queue archive 2026-12-15 (release/v035-final-7)

Eight queues that the v0.3.5 gate picked and whose dry run failed under the gate rules promoted at 2026-12-15 12:00 PHT (lane-gate, wait-progress, superseded, input-exists, rewind). All are finished or replaced; none is needed for v0.3.5. Same rule as docs/data/queue-archive-1213-v035.md: moved to `tools/harness/queues/archive/` (git mv, nothing deleted); an archived queue must pass `queue.ts --dry-run` and `test-audit.ts` again before it moves back.

| queue | why the gate picked it | why it is archived |
|---|---|---|
| final-reverify-1203 | names the repro bp-socialworker-onlot, changed in v0.3.5 | v0.3.3 re-verify on set m1203n, ran 2026-12-03 (docs/data/results/2026-12-03-queue-final-reverify-1203.md); v0.3.3 is published |
| next-release-on-1203 | same | v0.3.3-era suite on set m1203n, ran 2026-12-03 (docs/data/results/2026-12-03-queue-next-release-on-1203.md), folded into final-reverify-1203 |
| save-removal-1-1214-ea | changed in v0.3.5 | replaced by save-removal-all-1214-ea (its note: "one queue in place of save-removal-1, -2 and -3"; docs/handoff/save-removal-1214.md, seventh agent) |
| save-removal-1-1214-steam | same | replaced by save-removal-all-1214-steam |
| save-removal-2-1214-ea | same | replaced by save-removal-all-1214-ea; its input save SaveRm-v034 comes only from queue 1 |
| save-removal-2-1214-steam | same | replaced by save-removal-all-1214-steam |
| save-removal-3-1214-ea | same | every job is in save-removal-all-1214-ea, whose fixed arms run the v0.3.5 asi |
| save-removal-3-1214-steam | same | replaced by save-removal-all-1214-steam |

Fixed in place instead (still needed for v0.3.5):
- save-removal-all-1214-ea and -steam: agent pin moved from `removal-plant-1214` to `plant-alarm-2-1214` of the same lineage (built from edcd83de7, a descendant of the removal-plant source 9730cce4b; only change: plant_alarm also reads the healthy plant beside each lost one). repin.ts skips the queue because a partial run of 2026-12-14 exists; that run stopped in job 2 and the queue was changed after it, so the rerun gets the newest agent.
- release-onswitch-v035-rc1-ea: repro vhomefadewalk-force step 15 (wait for the fade, maxS 300) has a progress guard: the whole poll answer unchanged for 90 s fails the wait.
