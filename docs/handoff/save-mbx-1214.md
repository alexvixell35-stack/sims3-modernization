# Handoff: save-mbx-1214 (2026-12-14), branch test/save-mbx-1214 from merge/fold-mbx-1214 9db52557b

Queue `tools/harness/queues/save-mbx-1214-ea.json`, set fold-mbx-1214b-ea169 (code c7f6a650a), EA, NOT RUN. Estimated 113 min (S 25, A 25, T 35, W 15 + 13).
S (`sv-mbx-smoke`, stops the queue on a FAIL), A (`sv-mbx-guid`), T (`sv-mbx-twogames`), W (`sv-workday-resave-on/off` = jobs B and C of test/workday-repro-ea-1213, repinned; short lots only a note).

## Built
- `lot-check.ts`: `save_lot` with `lot: "pairs"`: per lot the script classes `Sims3.Gameplay.Core.Mailbox*` and `...Miscellaneous.TrashcanOutside` (names read live from EaFinal-SV). More than one of a class on a lot = error; `label` / `same` show a lost one. 4 mutants killed.
- `page-files.ts`: `page_files {op: "defer-guid", world: "Sunset_Valley"}`, main menu only (`repro.ts`), refusals pinned in the self-test.
- Repros `save-mbx-smoke-sv` (clouded-saveload-sv + keep_save + pairs), `save-mbx-guid-sv`, `save-mbx-twogames-sv`; `workday-resave-sv(-off)` and `keep_save` cherry-picked (repros.json conflicts resolved to this base).
- Generator was a one-off in the session scratchpad; edit repros.json and the queue by hand from here.

## Checks done
`lot-check.ts --self-test`, `page-files.ts --self-test`, `fix-repro-check.ts`, `repro-wiring-selftest.ts --self-check`, queue `--dry-run` (0 P lines, 3 WARN: pageone line is joined at run time; "A serious error has occurred" has no format in the build, both inherited).

## Open
1. Mutants of `page-files.ts`: the run was cut at the quiet window; "the guid is not changed" and "a page of an older run counts" have no result, no mutation record. Run `node tools/harness/gate-check.ts --run-mutants tools/harness/page-files.ts` after the timing run.
2. Not run: `selftest-all`, `test-audit.ts`, `queue-wiring-selftest.ts`, `save-written.ts --self-check` (repro scripts that send save_game).
3. No agent command was missing; nothing to compile.
4. Not measured: the second new game after a quit to the menu (T steps), A's risk from born-gaps-1213 ("bound 0 of 0" if EA binds rows itself). Baseline-SV cannot be read by `save_lot` (lot parse error at object 285), so W does not use it.
5. Before starting: `bash`-side backup runs by itself (backup-docs at the queue start); game not started.
