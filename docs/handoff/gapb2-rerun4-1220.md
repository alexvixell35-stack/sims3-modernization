# Handoff: gapb2 rerun4 lane (2026-12-20), branch bugfix/gapb2-rerun4-1220, worktree C:\ts3wt\gapb2-rerun4-1220

Agent 2 stopped at the context cap. Logs: C:\ts3wt\gapb2-rerun3-1220\probe-out\queue\clouding-gap-b2-rerun3-1220-2026-12-20-gapb2-*.

## Done (committed, NOT built, NOT selftested)
- generic-decay HOLLOW = OUR BUG (ModGuard E3 lacks the E5 own-cascade skip). Native log: 9/9 `recloud: guard act=flush entry=E3 by=ea phase=D lot=0x0908001D21C2C960`,
  each in the tick after the first `class=SoilAutoPlantApple ... by DrPlDestroyHook.Destroy`; then `frozen cancel step=drop ms=1462-2197 max-slice-ms 5.4-7.2 why=guard-E3`.
  ms = wall time start->cancel over 4 ticks, not a hitch. Fix: mods/ts3fixes/src/ModGuard.cs MgObjects skips noted kids (sFpoOwn) with an owner's Dispose on stack
  (ModGuardCore.OwnCascade), counter 9579 (registry line updated); remaining hits log `recloud: guard obj entry=E<n> a= b= noted= caller=`. docs/402 sec. 11, index line.
  Cascade cause is [inferred] (deterministic order); next run's `guard obj` line proves it (noted=00 = wrong guess).

## Done by agent 3 (2026-12-20)
- EA build `ts3fixes.package.gapb2-rerun4-1220-ea169` (source 6e376033a, sha256 prefix fb24e4bc0f8d, row in builds.json, file in the main checkout game-copy). TS3_BUILD_DIR=C:/ts3wt/gapb2-rerun4-1220/build/r4-ea169. refs-resolve-check vs assemblies-ea169: 0/0/0/0.
- tools/selftest/modguard/run.ts: pin for the MgObjects own-cascade skip (9579) + 2 wiring mutants; the old E5 mutant anchor made unique (it matched MgOwnCascade first); dying-object pin allows the new line breaks. `run.ts --mutate`: core ok, 69/69 mutants caught, wiring ok. selftest-all NOT run yet.
- Counter 9579 read-back: the agent exports NO raw slot near 95xx (PatchHandlers.cs raw ranges: 1345-1376, 1500-1507, 2700-2799, 3052-3054, 3982-3997, 4017-4035). Options: (a) add `for (int i = 9578; i < 9580 ...) r["slot" + i]` in mods/ts3agent/src/plugin/Handlers/PatchHandlers.cs + rebuild the EA agent package (rerun3 agent is gapb2-rerun3-1220-ea169), or (b) read-back by log only (`recloud: guard obj` line absence + no `why=guard-E3`). (a) preferred; brief asks for 9579 read-back.

## Done by agent 4 (2026-12-20, WIP commit, context cap)
- Decision (orchestrator): no agent 9579 export; skip proven by log lines. Queue tools/harness/queues/clouding-gap-b2-rerun4-1220.json (copy of rerun3, ts3fixes gapb2-rerun4-1220-ea169, agent stays gapb2-rerun3-1220-ea169, gateBranch = lane). generic-decay logForbid + regexCases: `^ts3fixes: recloud: frozen cancel lot=0x[0-9A-F]{16} step=\S+ .*why=guard-E3$` (any lot: the decay pick varies C960/F2B0) and `^ts3fixes: recloud: guard obj entry=E3 .* noted=(1.|.1) caller=`. Dry run exit 0 (49/45 ok).
- homeskeep repro (repros.json clouded-desim-return-homeskeep-sv): steps 17-19 and 34-35 became one step each (17, 32) with until.retryOn on `(retry)` refusals (60 s, ~6 tries, everyS 5, maxS 180); the first `recloud out` or a final refusal ends the step. Placeholder check now step 29, paused save step 44. Refusal rules untouched.
- lot-limit 15029/15000: NOT loosened. machine.jsonl: other-CPU 18-23% all job (two python processes ~7% each), clock 1.9-3.0 GHz; the same lot activated 15 more times that job in 6.7-14.7 s; 4 other jobs on 12-19 hit 15001-15256. Machine noise: rerun on a quiet machine; a repeat there is a real FAIL.
- fix-ledger 2 rows, PLAN line. G1 (kCloudedModGuardG1) is ON by default in source (Instantiator.cs, from fold 1208z): rc5 carries it if it takes this fix; release ini override NOT checked.

## To do (in order)
1. selftest-all (base 75a37317a) only when no other selftest-all/gate-check/run-mutants runs (check twice 10 s apart); modguard run.ts --mutate already 69/69. Then gate-check.
2. Push with the PERSONAL_GITHUB_TOKEN credential helper (see brief) to dev HEAD:bugfix/gapb2-rerun4-1220, verify ls-remote.
3. Chain after the current tail (read ALL probe-out/queue/chain-*.json in the main checkout, ignore dead pids), from this worktree: TS3_PROPAGATE=0 node tools/harness/chain.ts start gapb2-rerun4-1220 --after <tail> <full queue path>. Autoshare: copy C:/ts3wt/_selftest-logs/chain-autoshare-gap2r4.ts to a UNIQUE folder, self-check, detached.
4. rc4-ea-handoff.md top line; PR #3 post (rerun3 result; triage: homeskeep hollow, generic-decay = our E3 guard on our own plant-drop cascade fixed under G1, Simis Bachelor conflict -> lane farsimt4-nosim-1220; G1 ON by default -> rc5 has it, Alienware decides; position).
