# Handoff: merge/fold-mbx-1214 (2026-12-14)

Base 2b236f1e2 (`merge/fold-next-1213`). **Code sha: d668eb9f2**, native `0.36.365-mbx1214`, `CL_IC_VERSION` 19. NOT RUN in the game.

## In
fold-int1212e-1213 76c0f69f4, born-gaps-1213 8eeefe80a (contains born-double-mailbox-1213), save-step-1213 69af94aa2. Conflicts only in docs/370 (sections 233 and 234 both kept) and docs/51 (both kept). Not in: dive lots, save-rescue.

## Proven (00:33 PHT)
- ts3fixes (far-on switches) and ts3agent compile for EA 1.69 and Steam 1.67; refs-resolve-check 0 / 0 / 0 on both DLLs, both editions.
- EA native compiles (built with `noselftest`). Steam `ts3native.asi` is linked; its `selftest.exe` was still compiling or running when this was written: the result is UNKNOWN. Read the line `NATIVE steam167 exit=` in `mbx-build.log` (scratchpad; then `BUILDSDONE`).

## Not done
1. **Self-tests, none run**: cslreader, bornensure, saveguard, rhcloud, recloudtrigger, householdexempt, modguard, cloudedalarmcarry (`tools/selftest/<name>/run.ts`), `tools/harness/save-written.ts --self-check`, `tools/harness/repro-wiring-selftest.ts --self-check`, `tools/harness/fix-repro-check.ts --self-check`. Copy `fn-tests.sh` of the scratchpad, change the worktree, run through `capped.ps1`.
2. **Set `fold-mbx-1214-ea169`: not parked, not registered.** Copy to game-copy under the set name: `build/foldmbx-ea169/ts3fixes-on.package`, `build/foldmbx-ea169/ts3agent.package`, `native/ts3native/out-ea169/ts3native-ea169.asi`. Ini: `node tools/ea-ini.ts --out native/ts3native/out-ea169`, take `ts3native-ea169-rc.ini` and set [Far] Surface=1 (the only change against the rc ini in fold-next-1213-ea169). Then `node tools/builds.ts add` and `check`; commit d668eb9f2.
3. **Queue `tools/harness/queues/save-mbx-1214-ea.json`: not written**, no harness step added. `probe-out/queue/ai-pause-pct` is 101 already.

## Queue design (read from the code, nothing built)
- Two small harness steps are missing:
  - `lot-check.ts`: `save_lot` with `lot: "pairs"` = per lot the count of script classes `Sims3.Gameplay.Core.Mailbox*` and `Sims3.Gameplay.Objects.Miscellaneous.TrashcanOutside` (names checked in two saves). Key `<lot> <class>`, so `label` / `same` work as they are; judge with `mustMatch` `same=yes .* more=0$`. A mailbox without its script counts as missing.
  - `page-files.ts`: op `defer-guid` `{world: "Sunset_Valley"}`: change only the guid in the first line of `<user>/ts3native/lw/clouded/defer/<world>.txt`, keep `ticks` and `nhd`. Refuse a list without a nonzero `nhd`, without a lot row, older than this run, or behind a link. Main menu only: extend the `away` check in `repro.ts` and its pin in the self-test of `page-files.ts`.
- Base repro: `clouded-saveload-sv` (its new-game steps 1 to 12, with `vacate_home` so that the list is not empty). Every repro makes its own new game and saves under its own names.
- **A** (job 1, `stopQueueOnFail` true on this job): save, pairs label, main menu, `defer-guid`, load, pause, save under a new name, pairs `same`. logRequire `cloudedsaveload: load-now lots [1-9]\d* failed 0` and `clouded: saveload in lot=0x[0-9A-F]{16} bound ([1-9]\d*) of \1 save indexes`. logForbid `bound 0 of `, `bound (\d+) of (?!\1 )\d+ save indexes`, `cloudedsaveload: ERROR `, `ERROR saveload load-now`, `ensure-held .* state=unbound`.
- **B**: `clouded-saveload-sv` itself plus the pairs steps; logRequire `defer list .* lots=[1-9]`, logForbid `defer list dropped`. `save_lot` and `page_files` steps need the pin in `reach-check.ts` only when a new command name is added.
- **Two games**: game 1 save g1, new game 2 of the same world save g2, load g1 (want `defer list dropped .* written for another save of this world`), then load g2 without a save in between (its list still matches: deferred, not dropped); pairs per save.
- **E**: home save, travel (steps 25 and 26 of `clouded-carrysave-d-bp`), main menu abroad, load the home save: `defer list dropped .* list of an older build, names no save file` (a travel save writes no mark). The line appears only when the list has rows.
- Smoke of the save matrix: the job of `save-matrix-integration-1212e.json` (60 min), repinned.
- `noscript=` in `cloudedborn: parts` also counts effects, so `noscript=[1-9]` is not a safe forbid rule [inferred].
