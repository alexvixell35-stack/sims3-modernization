# repairlostsim ON (2026-12-23, branch `bugfix/repairlostsim-on-1223` off 310d11fb84)

Decision (Rodney, 2026-12-23): asked "may it go ON once that smoke passes?", answered "Turn it on." ON on this branch; merge to master only after the smoke passes. A failed smoke is fixed, not switched off.

Done: switch ON (code, tunable XML, selftest, docs, CHANGELOG, PLAN, docs/1024); test-only fault `Fixes.RepairLostSimTest` (DesimSave.cs, inert until reflect_call arms it, never-played NPCs only); repros `repairlostsim-smoke-bp` / `repairlostsim-off-bp`; queue `tools/harness/queues/repairlostsim-smoke-1223.json` (j-on, j-off control).
Checks: clearnpc selftest, fix-repro-check, hh-lint pass. NOT compiled, not run in game, no static review, no mutants, no gate.

## Left
1. After the second fold's selftest-all ended: build ts3fixes (Steam), register `repairlost-1223-steam167`, repin the queue's `set` (it still pins secfold1223e, which lacks the test hook, so j-on would fail), dry run, `node tools/harness/test-audit.ts --at start`.
2. test-audit: its `pins.ts` plugin throws (`fix.scope` undefined, audit/pins.ts:66), so pin rules did not run.
3. Start needs a gate stamp of this branch; test-audit may ask for a saveMatrix job (save-path diff). No waiver set.

Start (after 1-3): `node tools/harness/queue.ts tools/harness/queues/repairlostsim-smoke-1223.json`

## Update 2026-12-23 (smoke armed)
Left 1 and 2 done: `ts3fixes.package.repairlost-1223-steam167` built, registered, pinned; pins.ts crash (ledger row without scope) fixed. Gate waived for this smoke only (Rodney 2026-12-23); gate, static review, mutants and selftest-all still required before merge. Armed as chain `repairlost-smoke-1223` after `pet-recreate-r2-1223`.
