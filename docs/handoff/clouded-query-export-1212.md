# Handoff: clouded lot query exports (feature/clouded-query-export-1212), 2026-12-12

Design: docs/1008 (static review, pre-mortem). Ledger docs/51 §841. Apex PR: loinyx/Sims3-ApexRadiance#215 (untested, no MSBuild / game run).
Done: native + managed code, build set `clouded-query-1212` (asi / ini / ts3fixes in game-copy, registered), mutants 9/0 recorded,
queue `tools/harness/queues/clouded-query-ls-1212.json` (dry-run green, hold; backlog `probe-out/queue/backlog/43-clouded-query.sh.hold`), harness key
`preflightExternal` (preflight.ts / queue.ts, self-check), docs, PLAN.
Left: wait until dev master has bugfix/selftest-scope-1212, merge master in (3-way, rerere off), `node tools/selftest-all.ts --cache`, gate-check --base master, push dev.
Queue prerequisite: an Apex build with the lot_clouded_skip layer (PR #215) as Apex latest.

## Post-scope steps (wait loop stopped; no process alive)
1. After bugfix/selftest-scope-1212 is in dev master: merge master in (real 3-way, rerere off).
2. `node tools/selftest-all.ts --cache` (stamp).
3. `node tools/harness/gate-check.ts --branch feature/clouded-query-export-1212 --base master --json`.
4. Verify the hand-added `ts3native.ini.clouded-query-1212` entry in docs/data/builds.json (sha256 2bc72edd..., kind ini); builds.ts rewrote indentation of a few older lines, check the merge keeps them.
5. Push dev; queue stays `.hold` until an Apex build with PR #215 exists.
