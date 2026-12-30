# Handoff: direct-sim-save-1211 (docs/1004 stages 1-2)

Done: compiled, pushed, package `ts3fixes.package.direct-sim-save-1211` (09b0d155f160, kDirectSimSave off) in builds.json and game-copy; the worktree's game-copy is a junction (remove only with the cleanup tool). desimsave-repro-1211 @5599ae426 merged. `tools/selftest/directsave` 25/25 mutants killed and recorded; unloaddesim, savebarrier and npc-ledger self-checks pass. Not run in the game.
- Load with clouding on (`DvLoad`, `DvTick`): claim, remove the alarm, far record with no Sim (`sFt4`, as FarTake.cs UhTick); waits up to 30 s for the far model; what far-Sim cannot hold (child, elder, police, medical) waits in UdReinstateLater for its home. One whose home is already in is made there at once.
- The load census counts only NPCs this process removed; the others print as `not-by-us=`.
- npc_ledger: `timed-save` returns `mem` (free / largest MB before, lowest, after); `check` with `skip: ["sim"]` accepts an NPC the clouding still holds.

## Next: the queue only (read nothing else first)
Take `desimsave-fix-1211.json` job `bp-desim-fix-cost` and repro `desimsave-cost-bp` (28 steps) as the base, with the new fixesPackage; agent package stays `desimsave-fix-1211`. No gateBranch. Save names Repro-DirectSim1211 / Repro-DirectSimFb1211, ledger direct-sim-save-1211.
1. make: base steps 0-26 (ledger `save` with minHeld 20 = the zero-held FAIL), then `{"cmd":"patches","args":{"directsimsave":true}}`, timed-save Repro-DirectSim1211, wait for save end, `patches {directsimsave:false}`, timed-save Repro-DirectSimFb1211 (the fallback, same Sims). Drop the base's line `desimsave: held 20+ made 20+` only if the fallback no longer gives it. logRequire `directsave: held (2\d|...) direct [1-9][0-9]* fallback [0-9]+ refused 0 ms `, `directsave: why `, `directsave: alarms removed [1-9][0-9]* left 0 built 0`.
2. nomod: `"ourMods": false` with `"asi": "none"` (queue.ts line 20-28; refuses iniBase, ts3fixes keys), repro: load Repro-DirectSim1211, normal speed 60 s (alarms fire 2 to 32 sim-minutes after the save), pause, npc_ledger check.
3. clouding off: as `bp-desim-fix-nocloud` (Clouded.Born 0), same repro as 2; logForbid `directsave: load`.
4. clouding on: load, normal speed 60 s, check with `skip: ["sim"]`; logRequire `directsave: load alarms [1-9]`, `directsave: load held [1-9].* built 0`, `desimsave: load census simless-by-us 0`. No homes-in step.
5. fallback load: Repro-DirectSimFb1211, as 3.
regexCases for each regex, dry-run, then `probe-out/queue/backlog/28-direct-sim-save.sh` with sidecar `28-direct-sim-save.json` `{"after": "chain desimsave-fix-1211 END"}` (Write tool; check the chain name in the existing 26 pair), only if the dry-run is clean.
Risk: `sort` sends every NPC with stashed items to the fallback (`why items=`). UdKeepState stashes the whole inventory and most NPCs carry at least a phone, so `direct` may be near 0 [inferred]. If so, next: which items EA grants again (Sim.AddInitialObjects, Sim.cs:52912).
Accepted: without our mod, an NPC who joins the household before the alarm fires is sent home once.
Stage 3: the check at 0xAB1363 (docs/1004 §4). Stage 4: that item list, the car, NRaas, CC, EA 1.69.
PLAN.md not updated yet.
