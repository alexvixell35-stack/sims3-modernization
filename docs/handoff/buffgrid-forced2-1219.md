# buffgrid-forced2-1219 handoff (stopped at context cap, WIP committed)

Branch bugfix/buffgrid-forced2-1219 (child of bugfix/buffgrid-forced-1219 @3c9d6f10a6), worktree .claude/worktrees/buffgrid-forced-1219 (branch switched in place).

## HOLLOW cause (verified from the job log, repro log of window ui-buffgridtick-othersim-v035)
- Both Sims DID share the frame: log "event selected | queue | event other | fold | run age=34ms". So "the two Sims never shared a frame" is refuted.
- Healed before the read: the same log continues "event selected | queue | run age=4ms | event other | queue | run ..." (natural buff events of the household, 5 queued in ~2 s: counters queued 6 -> 11). The grid was read 1-2 s after ab; a later natural selected-Sim event rebuilt the panel (grid 3 = SimInfo 3 = Sim 3 buffs, ab had reported A 4 buffs). The A/B loss itself (fold overwrites Info with B, Run updates B, EA ignores B) happened, but lasts only until the next A event.
- Fix of the test: change and read in ONE call (no natural event can sit between).

## Built (test-only, agent package only; ts3fixes and product fix unchanged)
- mods/ts3agent/src/plugin/Handlers/BuffGridForcedHandlers.cs: `bgt_forced {mode: probe|ab|ba|last}`: calls BuffGridTickCheck(ab) (toggles A then B, real events), then Core.Run() at once (what the next frame does), then BuffGridTickCheck(grid) (panel cells vs SimInfo vs BuffManager). Registered in SystemHandlers.cs, row in docs/data/gameplay-preconditions.csv (realism self-check ok).
- Agent package game-copy/ts3agent.package.buffgridforced2-1219 (sha b03fed3ceee3...), entry added by hand in docs/data/builds.json (builds.ts add has no agent kind), lineage buffgrid-forced-1219. ts3fixes package unchanged: game-copy/buffgrid-forced-1219-on (buffgridon-1219e).
- tools/harness/repros.json: ui-buffgridtick-forced-smoke, -forced-new (rule0: panel must equal SimInfo and BuffManager), -forced-old (rule2 control: must show matches False + BuffManager False; True = HOLLOW with text). Events step first (HOLLOW if events or run missing), regexCases with a match and a noMatch each (HOLLOW negative included).
- Queue tools/harness/queues/buffgrid-forced2-1219-steam.json: bgf-smoke (~4 min), bgf-forced (~8 min), stopQueueOnFail. Dry-run clean.

## Not done
1. Offline check of the regexes and `node tools/selftest-all.ts` (incremental), gate: `node tools/harness/cleanup.ts gate`/gate-check with --base release/0.3.6 (background, wait for the lock).
2. test-audit: `node tools/harness/test-audit.ts <queue>`.
3. Commit was made as WIP; arm: `chain.ts status` (queue behind the last chain: rerun4-forced-1219, shower-stair-forced-1219, meteor-lot-1219, maybe mfk rerun), then `TS3_PROPAGATE=0 node tools/harness/chain.ts start buffgrid-forced2-1219 --after <last> <abs queue path>` from this worktree.
4. Unverified: the Run-at-once read matches the player view only if EA's UpdateSimInfo(B) leaves the grid alone (REA, inferred); the control arm proves it live (matches False) or reports HOLLOW.
5. Not proven: that this caused the Discord reports ("never changes").
