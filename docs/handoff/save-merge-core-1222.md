# Handoff: save merge core, Rivervue memory fix, Linux build, mutants (docs/1005 §8)

Branch `duet/save-merge-core-1222` from `duet/save-merge-1222` e85e45cee (clouding fold + the 12-12 core). Earlier state:
docs/handoff/save-merge-core-1212.md. Nothing in the game calls this code; no switch, no build registered, no game run.
Design section: docs/1005 §8 (the design lane writes §10; see "For the design lane" below).

## Done
1. **Linux build** (`native/savemerge/build.sh`, new). g++ x64 and x86 (`-m32`) build and run the tests; mingw-w64 compiles and
   links both Windows arches with `-Wall -Wextra -Werror` (not run: wine does not run here). `posix.h` stands in for the Win32 and
   CRT calls of the writer and test.cpp, only when `_WIN32` is not defined; verify.cpp has its own few lines (no shared code).
   `build.cmd` is unchanged and the Windows code path is the same source. `build.sh quick` = x64 only (the mutant check).
2. **Rivervue fix** as agreed on PR #3 (comment 7649812272: stream, do not raise the caps):
   - Writer: the save's record offset table is no longer held. As OBJS streams by it goes to `<work>.merge.offs` and is checked in
     order there (every record after the header, increasing, the last before the table); it comes back through one 64 KB window
     (`Merge::saveOff`) for the task list and group lookups and is copied into the output. The spill is opened with
     delete-on-close (Linux: unlinked at once), so it never stays, also when the writer is killed. The arena keeps only the class
     and key tables of the save.
   - Verifier: lot records of any size are read forward through a window (`Cursor`: unpacked via the package windows, packed via
     its own one-command-at-a-time RefPack decoder into a 256 KB ring; a byte may be read again up to 64 KB back, further is an
     error). A packed lot record must still decode to its full size (`finish`). The job-lot comparison is three passes (objects,
     script parts, bytes with the rewritten fields skipped). A page's script state and key tables keep the 4 MB cap.
   - Caps stay hard: over the 8 MB arena = REFUSED, the `.merge` deleted (tested: 1M records + a 7 MB page lot).
3. **Mutants**: 19 markers in savemerge.cpp, 11 in verify.cpp, run with `gate-check.ts --run-mutants <file> --check "bash
   native/savemerge/build.sh quick"`: **19 of 19 and 11 of 11 killed**. The first run left 6 survivors (and 2 invalid markers); each
   got a test (below). The verifier's 64 KB look-back check has no marker: no reader reads back that far, so it cannot be killed.
4. `save-merge-real.ts` reports a FINDING if the writer left its spill file.

## Measured (g++, synthetic fixtures, x64 / x86)
| Fixture | Writer arena | Verifier heap |
|---|---|---|
| 200,000 records (12-12 fixture) | 1.77 / 1.76 MB (was 2.47 before the spill) | - |
| 1,000,005 records + 2.4 MB lot to merge + 4.4 MB packed lot kept in the save | 4.43 / 4.42 MB | 4.91 / 3.65 MB |
| page lot record over 4 MB (4.23 MB, 120,004 objects) | 6.46 / 6.45 MB | 3.78 / 2.52 MB |
| 1M records + 7 MB page lot | REFUSED "over the 8 MB cap" | - |

Verifier heap is every `new` of the process during one verify (ids of all lot objects, the page's script state, windows); writer
and verifier never run at the same time. Rivervue estimate [inferred from the 12-12 numbers]: 7.78 MB held before a lot minus the
4 MB offset table = about 3.8 MB, plus a 1.3-2.4 MB lot = about 5-6.5 MB, under the cap. Not measured on the real save.

**Checks: 288, 0 FAIL on x64 and x86** (12-12: 268). New: the Rivervue-size runs above, a byte 2 MB into a merged lot record, the
spill never stays (every run, cancel, kill), save record table out of order / inside the header / at the table, a packed save lot
that ends early, a lot not empty in the save, key tables that disagree, a script part in the head only, wrong object counts (save
and page lot), a script part of another class, a task entry not free in the save, a page object that sleeps, two objects of one
class on one script. Verifier misses 0 of 5,686 one-byte changes.

## For the design lane (docs/1005 §8 / §10)
- §8 says the merge "only ever creates `<work>.merge`": it now also creates `<work>.merge.offs` (deleted on close, never left).
- §8's memory table: the record offset table row (1.2 MB) is now a 64 KB window; the 8 MB hard cap is unchanged.

## Not verified here
MSVC build and run (build.cmd), the Windows delete-on-close spill, wine runs, any real save. The C++ was only compiled for Windows
by mingw.

## Next (laptop, one line each; copy the save's `.nhd` out of `game-copy/harness-saves/` first: the tool writes next to it)
1. `native\savemerge\build.cmd` (expect 288 checks, 0 FAIL on x86 and x64)
2. `node tools/save-merge-real.ts native/savemerge/out32/savemerge-test.exe <copy of Baseline-Rivervue .nhd> 12`
3. `node tools/save-merge-real.ts native/savemerge/out32/savemerge-test.exe <copy of Baseline-BP .nhd> 12`
4. `node tools/save-merge-real.ts native/savemerge/out32/savemerge-test.exe <copy of Baseline-SV-Spring .nhd> 12`

Expect: zero lots passes on Rivervue now (12-12: verifier refused "a lot resource over 4 MB"); lots without FailureObject merge
with the writer under 8 MB; BP 11 of 12 and SV-Spring 12 of 12 as on 12-12. Then the live steps of docs/handoff/save-merge-core-1211.md.
