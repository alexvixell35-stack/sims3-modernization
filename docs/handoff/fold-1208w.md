# Handoff: fold merge/clouded-cost-1208w (2026-12-10)

Worktree `.claude/worktrees/merge-clouded-cost-1208w` (game-copy junction made), branch `merge/clouded-cost-1208w` off `merge/clouded-cost-1208v` 9c37a9972, pushed to dev. Clouding all ON (memory clouding-all-on-1210). The 1208v chain runs from the main checkout: do not touch the main checkout, the game or its queues.

## Done
- master merged in (selftest lock, `--changed`, orchestrator guard fix).
- Merged, all worktrees removed by `agent-merge.cjs finish` (exit 0 each):
  native-reentry-gate2 774e0e596, coop-eggs-catchup efcd62a88, mod-guard 3c1161876 (M ON, G1/G2 OFF, checked in Instantiator), catchup-cost 716d13a85, frozen-pageout-gaps 04b902296, quit-cancel-stone-pair c22ed7ee4, native-defer-repro 9ff345575.
- HELD, not merged: feature/far-rh-l1-1210 (late input after its hand-back fix).
- Conflicts resolved by hand:
  - coop eggs ported onto the resumable catch-up run (`CxJob.Coops` / `ProdCalls` kept across slices, `a.Owner` for every alarm, `CeTail` on the end line, producer count in the `s2` loop of `CloudedCore.CatchUpStep`);
  - `CloudedBorn` page-in keeps `MgTombPageIn` and the catch-up delegates; `SaveTravelHook` keeps the quit-cancel flush and `sRcSaving` hold plus `CxDrainAll("travel")`;
  - `FpoReset` keeps the kill lists and `MgReset()`; the re-cloud slice keeps `sMgOwn--` and the O4 snapshot;
  - docs/405: the native-defer repro section is renumbered §6 -> §8 (§6 audit and §7 gate came from gate2), with its index and PLAN refs.
- Selftests updated: the cloudedcensus mutant anchor, the frozenpageout reset pin, two nevforce harness sites in householdexempt/sites.json, the savecomplete travel regex. cloudedcensus (178/178 mutants), householdexempt, frozenpageout and modguard give 0 FAIL. ts3fixes compiles.
- Native version `0.36.337-cc1208w` (ts3native.cpp; earlier lines kept as `// was`).
- Registry: the fixes-6206 row copied from the main checkout. Fix-ledger rows added for catchup-cost, gate2, coop-eggs, frozen-pageout-gaps and quit-cancel.

## Gate (by hand; gate-check.ts is only on dev feature/gate-check-1210)
The scratch run of gate-check.ts `--no-stamp` failed every input on stamps that did not exist yet when the lanes were built: no `probe-out/selftest/<tree>.json`, no `probe-out/mutation` records. By hand:
- The handoffs report selftest and mutant results (catchup-cost 169/169, coop 165/165, quit-cancel and frozen-pageout with mutants).
- Each design doc has a pre-mortem and a static review.
- Builds are registered, and the queues were dry-run green per the handoffs.
- Gaps:
  - frozen-pageout-gaps: its selftest-all showed 1 FAIL, farsimshells; the lane says it existed before. Confirm on the fold's full run.
  - native-defer-repro: harness only. No pre-mortem, no selftest report.
  - coop-eggs and quit-cancel: no build row named after the branch (coop uses `ts3fixes.coop-eggs-1210`).

## Left to do (next agent, Sonnet OK)
1. Build the set from the fold head on a clean tree:
   - `native/ts3native/build.cmd` (runs the native selftest);
   - `node tools/setup/build-fixes.ts --tag clouded-cost-1208w`;
   - `node tools/harness/build-agent.ts`.
   Stage asi, ini, ts3fixes and ts3agent into `game-copy/*.clouded-cost-1208w` as 1208v did (see the 1208v rows in docs/data/builds.json). Register them and run `node tools/builds.ts check` on each.
2. Repin to 1208w as `*-1208w.json`, with `regexCases` for the version read-backs (`^ts3native 0\.36\.337-cc1208w `):
   - the lane queues: clouded-nevgate-1210, clouded-catchup-coopeggs-1210, clouded-modguard-m-1210, clouded-catchup-cost-1210, the frozen-pageout queue(s) x2, quit-cancel-1210, clouded-native-defer-1210 (drop its pinReason; the agent comes from the set);
   - the 1208v world queues (see `probe-out/queue/chain-clouded-1208v.sh`).
   Dry-run every queue.
3. Run one full LOCKED `node tools/selftest-all.ts`, then the native selftest.
4. Write `probe-out/queue/chain-clouded-1208w.sh`, modelled on the 1208v chain: cleanup gate first; lanes nevgate, coopeggs, modguard-m, catchup-cost, frozen-pageout x2, quit-cancel, native-defer; then the world chain. Do not start it.
5. Commit with `Assisted with AI` plus the Claude-Session line, then push to dev with the personal-token helper (memory dev-push-personal-token).

## Session 2 (2026-12-10, set built)
- Set `clouded-cost-1208w` built and registered: asi 0.36.337-cc1208w (f558538e, native selftest ok), ini (source ini, 52f88ee2),
  agent (d70e4514, same bytes as ts3agent.package.native-defer-repro-1210: the agent source did not change after that lane),
  ts3fixes rebuilt after the late merges (b203c32d, tuning 8985a394). `builds.ts check` OK on all four.
- Late merges: bugfix/keep-rabbit-hole-1210 at b5867d486 (rabbit hole no kept kind; ts3fixes only) and
  feature/generic-catchup-g0-1210 at 3fb3e4480 (finish exit 0). keep-rabbit-hole's worktree is still in use (its finisher
  added native work, WIP 9d03311d1): `agent-merge.cjs finish bugfix/keep-rabbit-hole-1210` exits 1 (uncommitted changes).
  Merge its final head (native: rebuild asi, new version line) into 1208w+1, then rerun finish.
- Selftest anchors moved to the fold code (cloudedcensus CeTail / owner; genericcatchup scope exit with CeExempt).
- Queues `*-1208w.json` (lanes, 1208v world queues, generic-g0, krh reruns careers-settle-rerun1 / frozen-pageout-rerun2).
  catchup-cost gained a version read-back. 1209f needs `tools/harness/rewind/build.cmd` in this worktree (rewind-spike.exe).
- Chain `probe-out/queue/chain-clouded-1208w.sh` (main checkout, not started). careers-settle and frozen-pageout reruns are
  OUT until keep-rabbit-hole lands complete; far-rh-l1 not merged (no green report: its selftests were still open).

## Left (main 12-10: no more late input here; a 1208w+1 fold agent takes L1, keep-rabbit-hole final, G0 follow-ups)
- keep-rabbit-hole b5867d486 and G0 3fb3e4480 were merged before main's stop note; they stay in 1208w (ts3fixes only).
- 1208w+1: merge bugfix/keep-rabbit-hole-1210 final head (native too: asi rebuild + version line), rerun its `finish`;
  merge feature/far-rh-l1-1210 once green (rebuild ts3fixes, agent; repin far-rh-l1-1210 and far-career-step-1210).
- Chain the careers-settle-rerun1 and frozen-pageout-rerun2 queues (already pinned `-1208w`) after keep-rabbit-hole lands.
- rewind-spike.exe built in this worktree (selftest PASS); all 21 `-1208w` dry-runs: 0 FAIL, 0 regexCases errors.
- Full locked `node tools/selftest-all.ts` on this fold: NOT run (context stop); run it before starting the chain.
