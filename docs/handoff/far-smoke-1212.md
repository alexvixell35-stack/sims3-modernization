# far-smoke-1212

First far-Sim smoke, two jobs in far-smoke-1212.queue-draft.json. Not armed. Review fixes S1-S7: docs/handoff/far-testfix-1212.md. Pins are PIN-TBD for 1212d, gateBranch merge/integration-1212d (the branch must exist).

- bp-far-smoke-cloud (repro far-smoke-cloud-bp, est. 25 min): clouding and far-Sim. Two NPC homes re-cloud, so the held count comes from two homes, not the whole town; the far and why counts cover the town.
- bp-far-smoke-only (repro far-smoke-only-bp, est. 20 min): no clouding, Baseline-BP. The share is read before anything is forced.
- Estimates are not measured. If a job passes 25 min, split it after the first farcensus step.

## What it reads
- Share: new read-only op CloudedBornCheck "farcensus". npc = held + nobody + the why counts. far = held + far with a body. why = first reason an NPC keeps its body (age, career, tie, service, situation, timedBuff, pet, homeNear, seen, near, eligible). far=0 fails the job (hollow). The far rules have no occult rule except plumbots (counted as age), pets and ghosts.
- Go-live: new log line "farsimt4: golive sim= kind= onscreen= cam= household= rfar=". The job wants kind 0 (the forced promotion), off screen, camera and household past the wake radius: 250 m or more in the cloud job (a clouding take wakes on the clouding radius), 450 m or more in the far-only job (far-testfix-1212 S1).
- Save and reload: npc_ledger save / check (every resident, with and without a body). twice = two bodies for one description; it must be 0 before the save. No census runs after the reload (the far driver is off there), so a second body after the load is not checked; records are.
- Script errors: scriptErrorsMax 0. Frame time is only in the normal job row.

## Open
- The promotion changes an NPC's career in the test save only.
- The save makes the bodies of held NPCs first (desimsave-1211), so the old "kept held through the save" and "why=load" lines were removed from the draft. Check the remaining required lines against 1212d.
- force-arm runs at ultra with "parked expect fixed" after it, as in farsim-fs16-level (far-testfix-1212 S6) [not measured]. If nobody parks, the job fails at that step.
- TODO: compile ts3fixes, unloaddesim selftest with --mutate, tpgate and householdexempt selftests, dry run, then pins.
