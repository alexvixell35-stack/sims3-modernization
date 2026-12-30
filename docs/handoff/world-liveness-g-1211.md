# Handoff: feature/world-liveness-g-1211 (2026-12-11, context cap)

Done (head on dev): main's decisions 1-3 built (docs/1002 §6.1.3): counters on maintainer block 9200-9231 (`fixes-9200`,
kCounterSlots 10000, MAINT_FIXES gains 9200-9999), G6 festival gaps (BornDue + frozen FlRefusal re-check, FestivalRefused
removed; festivalcloud 81/81, coverage 98/98, mutants 48/48), G3 op `LivenessOp npcparty-t4` + repro world-liveness-party-bp +
job lv-g-correct-party. Build ts3fixes.package.liveness-g-1211b registered; three queues repinned, dry-run OK but Baseline-BP.

Left:
1. `node tools/selftest-all.ts --changed`, then the full run (a `--changed` run was started and stopped at the cap).
2. Mutation stamps: LivenessCore.cs blob changed (comment only): rerun its mutants and
   `gate-check.ts --record-mutation mods/ts3fixes/src/LivenessCore.cs --killed 39 --equivalent ...` (was 39 / 3 equivalent);
   CloudedFestivalCore.cs: `--record-mutation mods/ts3fixes/src/CloudedFestivalCore.cs --killed 48`; CloudedCore.cs changed
   (deletion only) if gate-check asks; LiveCensusCore unchanged.
3. `node tools/harness/gate-check.ts --branch feature/world-liveness-g-1211 --json`; fix failing rows; push with the personal token.
4. After backlog 32 restores Baseline-BP: re-run the three dry-runs.
