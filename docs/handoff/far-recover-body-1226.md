# far-recover-body-1226 (local only, not pushed, not run in game)

Far Sim lost its body: desim-return's recover window refused NRaas Overwatch InstantationCheck, which destroys on false. docs/386 §13.

Done: rule + `recover-allowed-return`; queue `far-recover-body-1226-ea`; docs, PLAN.md, fix ledger; EA 1.69 package
`ts3fixes.package.far-recover-body-1226-ea169` (95143cebdf76, source 9daea0fc4, after the dev/master 955fc05bdd merge, lineage far-recover-body-1226), copied to the
main checkout's game-copy; refs-resolve-check, dry-run, preflight (ok, 3 "not checkable" WARN), test-audit `--at write` pass.

Left: game run of the queue, gate (selftest-all, mutants at fold), push, fold. No Steam 1.67 package.
The worktree now has a `game-copy` junction (made by queue dry-run preflight): unlink before removing the worktree.

## 2026-12-28 rerun2

far-recover-body rerun2 (2026-12-28, `test/far-recover-body-retry-1227`, NOT RUN): frb-claims-tied was hollow (no teen or older on the farnpc lot 3 s after placing). Harness: `farnpc-teen` + `tied-npc` wait (3feb7d9cf); a placed Sim our code removes FAILs. Fix unchanged. EA package `ts3fixes.package.far-recover-body-1227-ea169`. Queue `far-recover-body-rerun2-1228-ea`.
Cause of the loss between placing and tied-arm: not proven (walked off or our take; rerun2 tells which). Not run in game, no gate.

2026-12-28: the pinned 1227 package had farviewcars on without the FvcRoad fix (slow synchronous road searches per frame). Ported (d7e43c7a6 as e08443b92); queue `far-recover-body-rerun2-1228-ea` now pins EA package `ts3fixes.package.far-recover-body-1228-ea169` (same tuning). Not run in game.

## 2026-12-28 join with the clouding release

Branch `bugfix/far-recover-join-1228`: dev tip 194897ac4 merged onto `merge/clouding-release-1228` 26a98e8d4. Not gated, not pushed, not run in game.
Conflicts only in docs/51 and docs/ai-usage.md (both sides kept). Two test pins followed the changed code: householdexempt sites.json, unloaddesim `farnpc: career holders first`.
ts3fixes compiles for 1.67 and 1.69. The selftest `unloaddesim` still fails one shape, `save: the disposal is waited for before the make`: it pins DesimSave.cs, which is the same as on the release head.
Left: mutants (the guard allows them only on fold/merge/master/release branches): UnloadDesimCore.cs, FarReproCore.cs, recloud-free.ts; gate; game run of `far-recover-body-rerun2-1228-ea`, whose package was built on the older lineage, not from this join.

## Join with the release line: two red source pins (2026-12-28)

- `unloaddesim` "disposal is waited for before the make" and `desimrefs` "save S1" were red on the release head 26a98e8d4
  too: 932a38b54 replaced `using (SaveRun.Yield()) Simulator.Sleep(0)` with `SaveSleep(0)` and did not update these two
  pins. [verified] The drain still runs in `DsBeforeSave` before `UD.SaveMake`, and `SaveSleep` still sleeps. Pins updated,
  no shipped code changed; `unloaddesim` now also checks three mutants of its pin.
- Green: unloaddesim, desimrefs, deadrefs, refs-resolve-check, fix-repro-check, `builds.ts --self-check`.
- Open: mutants of `UnloadDesimCore.cs`, `FarReproCore.cs`, `recloud-free.ts` not run (guard refuses run-mutants on a bugfix branch).
