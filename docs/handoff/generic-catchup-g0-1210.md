# Handoff: generic catch-up G0 (feature/generic-catchup-g0-1210, 2026-12-10)

Done: docs/403 §4.7 (code, pre-mortem, static review), ledger §793 (design moved 785 -> 792), counters 6232-6241 (fixes-6232),
self-test `tools/selftest/genericcatchup` PASS, package built from this commit's source and staged as
`game-copy/ts3fixes.package.generic-catchup-g0-1210`, queue `tools/harness/queues/clouded-generic-g0-1210.json` dry-run 81/81 ok.

Left (context cap hit):
1. Rebuild from the commit (`TS3_REF_DIR=<main>/game-copy/assemblies node tools/setup/build-fixes.ts --tag generic-catchup-g0-1210`),
   restage, `node tools/builds.ts add game-copy/ts3fixes.package.generic-catchup-g0-1210 --name ts3fixes.package.generic-catchup-g0-1210 --commit <sha>`.
2. `node tools/selftest-all.ts --changed --base 716d13a85`, then one full locked run (a game job was running: vanilla.ts may fail).
3. Dry-run the queue again, commit, push to dev.
