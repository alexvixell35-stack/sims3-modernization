# Handoff: lane B5 frozen-lot mod guard (docs/402), 2026-12-10

Branch `feature/mod-guard-1210` (worktree `.claude/worktrees/mod-guard-1210`, game-copy junction inside: remove only with
`node tools/harness/cleanup.ts worktrees --apply --branch feature/mod-guard-1210`). Base: dev `merge/clouded-cost-1208v` @de0c4f511
+ design ca1c7b4ba (merge commit, conflicts in docs/51 and docs/index resolved).

## Done (in the WIP commit)
- Code: `mods/ts3fixes/src/ModGuardCore.cs`, `ModGuard.cs`; call sites in CloudedRecloud / CloudedFrozenPageOut / CloudedCreate /
  CloudedBorn / DeadRefsPerLot / Fixes (ApplyModGuard inside ApplyTuned, TunedLog lines). Switches: kCloudedModGuardLog ON,
  kCloudedModGuardG1 OFF, kCloudedModGuardG2 OFF (Instantiator + build-fixes TUNING_XML). Counters 6178-6189 (reserved fixes-6178,
  row in docs/registry.md), ledger §784 written.
- Harness op `recloud-guard:<move|destroy>:<F|D>[:lot]`, repro `clouded-modguard-ops` (repros.json), queues
  `clouded-modguard-m-1210` (M, RUN FIRST) and `clouded-modguard-g-1210` (G1+G2 correctness).
- Selftest `tools/selftest/modguard/run.ts --mutate --coverage`: core 100 % coverage, 51/51 mutants; frozenpageout 223/223 (pins
  updated for the new lines); apply-tuning-gate and swap-stack-audit (csv recomputed, 8 new rows, all with stubs) green.
- docs/402 sec. 9 (build, threshold 9.1, queues 9.2, pre-mortem 9.3), docs/index line, PLAN.md line, fix-ledger entry.
- Default package built and parked: `game-copy/ts3fixes.package.mod-guard-1210` (sha256 prefix db9ed82fb3d1f933).

## Left to do (next agent, in order)
1. Read the finished selftest-all log (scratch, lost with the session: just rerun `node tools/selftest-all.ts`; a game job was running,
   so TIMEOUTs of cloudedidentity / cloudedhouseboats / cleanup / publish-public were load: rerun each alone; earlier runs of
   cloudedidentity, rhhousehold, farsimshells passed alone). Need 0 FAIL.
2. Build the G package: `node tools/setup/build-fixes.ts --on kCloudedModGuardG1,kCloudedModGuardG2 --tag mod-guard-1210-g`, park it as
   `game-copy/ts3fixes.package.mod-guard-1210-g`.
3. Register both in docs/data/builds.json: `node tools/builds.ts add game-copy/ts3fixes.package.mod-guard-1210 --name
   ts3fixes.package.mod-guard-1210 --commit <WIP sha> --note ...` (same for `-g`); rebuild the default package from the commit first
   if the source changed.
4. Dry-run both queues: `node tools/harness/queue.ts tools/harness/queues/clouded-modguard-m-1210.json --dry-run` (and -g). Do NOT start.
5. Amend nothing: new commit with builds.json + any fixes, fill the fix-ledger `commit` field, push to dev (`git push dev
   feature/mod-guard-1210`; "Repository not found" = wrong account, use the personal token helper).
6. Report (<= 10 lines) to the orchestrator.

## Open risks
- D-flush inside an EA call is a new call site of the flush + sync page-in (pre-mortem 9.3 items 2-3).
- No mod-heavy lot set: M runs on SV / Bridgeport only; add an NRaas StoryProgression arm when a mod save exists.
- O3 (alarm attribution) and O4 (Sims via route follow) not built / not checked.
