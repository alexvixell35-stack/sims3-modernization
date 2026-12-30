# Lot repair follow-up 3, lane 6f: load of a list older than its save

## Prune question: yes, it could delete the only good page [verified by reading]
Save with the list unwritten, load it (older `born.*.txt` taken, `ClOpenImpl`), save again: `ClManifestWrite` ->
`ClPrunePages` -> `ClPruneRun` (`clouded.cpp`, page loop) keeps only pages named by the live set or a `born.*` file, so
the lot clouded after the older list lost `page.<id>.<gen>.pkg` (+ `.hdr`, `.ids`). Same for gen N+1 of a lot the older
list named at gen N (which also loaded the older gen silently).

## Change
- `clouded-stale.inl` (new), called from `ClOpenImpl`: pages no list names, written after the list read and not after the
  loaded save, header good and `simTicks` <= this save's clock: empty lot -> row added / raised to that page; else kept,
  player told. Stale or no list: every unnamed page gets `<page>.keep`; `ClPruneRun` never deletes a marked page.
  Mark not writable: no prune until quit.
- Carry op 30 + `SgStaleTell` (`CloudedSaveManifest.cs`, called after Open in `CloudedBorn.cs`): notices with lot names.
- `TestClPend` block in `clouded-test.h` covers restore, unsaved-session page, earlier list, unproven, non-empty, no list.

## Open
- Native selftest `--clouded` 1.67: PASS (it first failed on the no-list case: a page was restored with no lower bound; fixed).
- ts3fixes C# (1.67 and EA 1.69) not compiled; saveguard and saveaudit / cloudinggates / householdexempt / travelhold /
  savekept not run; native 1.69 compile not run.
- docs/51 not updated. No selftest for `SgStaleTell`.
- A lot holding kept objects (keep row) is only told about, never restored.
- Merge with lot-page-copy-followup-1228 @4bd023788: it factors the row loop of `ClPruneRun` into `ClNamedRows` and adds
  `ClCopyOrphans`; take theirs, then re-add the `seen` callback and the `ClKeepMarked` check in the page loop.
  `ClOpenImpl` and `clouded-test.h` may conflict textually. Stale restore reads `page.*` only, not `copy.*`.
- Left from 6e: build ts3fixes 1.67 and EA 1.69.

## Follow-up (compile, tests, keep marks)

- ts3fixes 1.67 and EA 1.69 and ts3native 1.69 compile; no code fix needed. saveguard needed stubs for `LotManager.AllLots` and
  carry op 30, and now tests `SgStaleTell`.
- `.keep` release (`ClStaleRelease`, called in `ClManifestWrite` before the prune) [verified by selftest]: the mark goes when the
  written list names the lot at the kept page, or at a newer one holding at least as many objects. Limit: a lot never clouded
  again, or since with fewer objects, keeps its pages for good.
- The newest write before the save now wins over the highest generation.
- Refused by the header check: another game, world or game build (kept, told) [verified by selftest]. Not told apart: a Save As
  branch or a quit session of the same game in the same world. Their page can be restored into an empty lot when the list is
  stale and the write time falls between the list and the loaded save [inferred, not run].
- `--clouded` cases in `TestClPend`: each of 12 protections removed in turn fails it.

## Review fixes (bugfix/lot-repair-followup3-1228)

- A kept page's mark now goes only when the written list (the rows really written) names that page, or names a newer one after this
  session restored it. Object counts are no longer proof; a later session knows no restore and keeps the page.
- A stale-page scan that cannot read a list or `bad.txt` prunes nothing until the game quits; a file that stays unreadable
  means no pruning in any session.
- A bad lot's page gets its mark and notice and is never restored; each stale load logs the count of kept pages.
- Inferred Save As risk: docs/51 I-1074-3.
- NOT done, next step: merge the second-copy branch 1e51d0501. Its finding: use `ClPageOrCopy` in `ClStaleSeen`; no
  `ClCopyOrphans` while `g_clKeepAll` or `g_clStaleAll`.
- No selftest-all, gate, game run or push.
- State at the context cap: `selftest --clouded` passes on 5deb24c0e. Full native selftest failed once on the timing assert
  `p5b-test.h:466` (`adm2 < adm1`), not rerun. Steam 1.67 asi compiled. NOT done: full selftest rerun, ts3native EA 1.69
  (`/DTS3A_TABLE`), ts3fixes 1.67 and EA 1.69 (`tools/setup/build-fixes.ts`, `TS3_REF_DIR`), selftests saveguard, saveaudit,
  cloudinggates. Mutants run and killed: restored, restored gen, written rows, scan bail, bad seen, bad not restored.
  Not run: failed save (its anchor `if (!commit) ClPendDrop();` occurs twice), rename.

## Agent e (2026-12-28), stopped at the context cap

- Done: two marker mutants added in `clouded.cpp` (failed save releases kept marks; list not renamed releases kept marks),
  both killed by `selftest --clouded`; "a failed save leaves its .pending" killed too (marker lines are masked, so its
  anchor is unique). Commit 23e1a5c93.
- Step 1 still open: full selftest rerun (p5b timing assert; `git diff` from the merge base with 1e51d0501 touches no p5b
  file [verified], other agents' selftest.exe ran meanwhile), ts3native EA 1.69, ts3fixes 1.67 and EA 1.69, selftests
  saveguard, saveaudit, cloudinggates.
- Step 2 not committed: merge of 1e51d0501 was started and aborted. Conflicts: clouded.cpp (5 hunks), clouded-test.h,
  ts3native.cpp, page-files.ts, repros.json (keyed merge driver refuses the base format, text merge), PLAN.md, docs/index.md.
- clouded.cpp resolution notes: hunk 1 keep ours history + keep block up to the `ClUnnamed` typedef, then theirs
  (`ClStaleTmp`, `ClCopyOrphans`, `ClNamedRows`); the `ClPruneRun` after it auto-merges `seen`/`ClKeepMarked` in its page loop
  but needs our `ClUnnamed seen = NULL` parameter and the `bail` lambda (bad < 0, `ClNamedRows` < 0). Hunk 2 theirs. Hunk 3
  both (ids and copy delete). Hunk 4 `ClPageFile(id, sw.id ? sw.gen : row.gen, sw.id ? 0 : row.seal, page)` plus theirs
  CL_COPY_BUSY line. Hunk 5 keep only `ClHistAdd` (theirs fills the row in `ClPagedRowPut`).
- Check after merge: an older-page switch applies `swapGen`/`swapCount` to the row (near `p.swapGen`); the row's `seal` must
  become that page's header CRC (or 0), else the next page-in refuses it as another write [inferred].
- Stale + copy design: in `ClStaleSeen` gate on the write time of page or `copy.*`; on a failed `ClPageCheck` call
  `ClPageOrCopy` with seal = page header CRC, or the copy's when the page header is gone; take time and header from the file it
  returns; set `row.seal`. `ClPruneRun` with `seen` must also walk `copy.*.pkg` whose page is missing (also when no `page.*`
  exists). `ClCopyOrphans` returns on `g_clKeepAll || g_clStaleAll` (move `g_clStaleAll` next to `g_clKeepAll`) and skips
  `ClKeepMarked(page)`.
- Scratch (untracked, ignored): `probe-out/lot-repair-followup3-cl.cmd <out> [full]` and `...-mut.py <file> <mutant names>`.

## Agent f (2026-12-28), stopped at the context cap

- Merge of 1e51d0501 committed. `selftest --clouded` 1.67 PASS; `page-files.ts --self-test` ok; repros.json 1928 ids, none lost
  or doubled. Version string `0.36.376-lotrepaircopy1228` (not registered in builds.json).
- Seal risk: a switched load changes no row (the row is removed on success, else kept at its own generation and stamp). The real
  trap was passing the row's stamp to the older page: fixed with seal 0 for a switched load, tested in `TestClSource` (row.seal
  0x1234). The stale restore now sets `row.seal` to the page header's CRC (no test of its own yet).
- Done from the merge notes: `ClPruneRun` in 6b's form with `seen`; `.keep` checked before a page, and before its copy in
  `ClCopyOrphans`; no orphan-copy cleanup while `g_clKeepAll` or `g_clStaleAll` (all three tested in `TestClPageCopy`).
- Seen in the test: after a switched load a damaged current page answers busy (-8) while the older page's copy job runs.
- NOT done: stale-scan design for copies ("Stale + copy design" above: `ClStaleSeen` with `ClPageOrCopy` and copy write time,
  `copy.*` walk for missing pages, tests for both); test for the restored `row.seal`; full native selftest; ts3native EA 1.69;
  ts3fixes 1.67 and EA 1.69; selftests saveguard, saveaudit, cloudinggates.

## Agent g (2026-12-28): stale scan reads the second copy

- Done (313fcdc6b, 266b4551e): `ClStaleSeen` reads the page or, on a failed check, `ClPageOrCopy`; `ClPruneRun` with `seen`
  walks `copy.*` for missing pages; a damaged page gives way to an older readable one and deletes nothing. Busy does not.
- Tests in `TestClPend` (the stale block). Without the change the damaged-newest and missing-newest cases each fail.
- The older-good-page case was not run against the old code.
- Proven by undo: switched load with the row's seal fails `TestClSource` (`ClPageInPrep(0x61, p) == -5`); stale restore without
  `row.seal` fails `TestClPend`.
- `selftest --clouded` 1.67 PASS. ts3native EA 1.69 compiles (not registered, sha256 aabc63d3...).
- NOT done (verification agent): full native selftest, ts3fixes 1.67 and EA 1.69, saveguard, saveaudit, cloudinggates.
- Unproven: the stale restore from a copy in the game (no run); mutants for the new branches.

## Follow-up 4 (bugfix/lot-repair-followup4-1228): second review's load-side findings

- Older restore: `ClStaleOf` 3, notice in `CloudedSaveManifest.cs`, `<page>.older` read in `ClPageInPrep` (`behind`).
- Busy/damaged: the scan reads page and copy itself; 250 ms lock budget per scan; `<page>.retry` for a later load.
- Unproven: nothing run in game; the `ClPageInPrep` line that turns the mark into `g_clOlderIn` is unreachable in selftest
  (no lot there, rc -5); no real lock by another process.
- Checks: `selftest --clouded` 1.67 PASS. Undone one at a time, each fails `TestClPend`: result 3, the older mark, the
  pending-job busy rule, the 250 ms lock retry, the retry mark's list time. ts3native and ts3fixes build for 1.67 and EA
  1.69; both asi registered (`ts3native.asi.lot-repair-stale-1228[-ea169]`). Not run: full selftest, saveguard, saveaudit,
  cloudinggates, PLAN.md not updated.
