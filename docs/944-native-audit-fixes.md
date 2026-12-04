# 944. ts3native audit: fixes and self-checks (2026-12-04)

The three bugs confirmed by the audit (docs/942, docs/943). All are plain bug fixes with no switch: when the old code
did not fail, the new code gives the same result. None touches a hot hook, so no game run was needed (docs/942 §3).

Proof status for all three: **built from code + static evidence, not run in game.** clang-cl `/Zs /W4` of
`ts3native.cpp` (Steam and `/DTS3A_TABLE`) and `selftest.cpp`: 0 errors, no new warnings. The asi and the selftest
are built and run by CI with MSVC (no local MSVC; a clang-built asi must not run in the game, because clang-cl x86 SEH
does not catch direct faults inside `__try`). New self-checks: `nataudit-test.h` (`TestNatAudit`, run from selftest
`main` after `TestUserDiag`).

## 1. Unterminated text after a failed `WideCharToMultiByte` (docs/942 §4 #3)

`WideCharToMultiByte(cp, 0, w, -1, buf, sizeof(buf), ...)` fails with `ERROR_INSUFFICIENT_BUFFER` on a text that does
not fit and can leave `buf` written to its end with no terminator. Sites that ignored the result:

| Site | Buffer | When it overflows |
|---|---|---|
| adaptdiag.cpp `[Escalate]` section reader | `char a[96]` | a hand-edited state line over 95 bytes; then `_strnicmp` and `SCpy(ent[...], a)` read past `a` |
| adaptdiag.cpp process scan | `char a[MAX_PATH]` | an exe name past MAX_PATH bytes in a DBCS code page |
| adaptdiag.cpp `[Session]` Arm / BenchmarkName / BenchmarkRun | `g_adArm[20]`, `g_adBench*[44]` | non-ASCII values in a DBCS code page |
| pccheck.cpp power-plan name | `char plan[80]` | a localized plan name over 79 UTF-8 bytes (the stored name is 258 bytes for "High Performance" on one PC) |
| worldimage.cpp OutDir / Helper | `g_wiDir`, `g_wiHelper` | paths in a DBCS code page |

Fix: `WToA(cp, w, buf)` in ts3native.cpp (next to `SFmt` / `SCpy`): the CRT call; on failure `""`. The `[Escalate]`
reader skips a line that does not convert; pccheck falls back to `"?"` (then the stock-scheme name by GUID, as for a
failed read). `CrUtf8` now calls it too (same behaviour as before). Two sites that already terminated after the call
(modtime.cpp package names, pccheck.cpp process names) keep their truncating form.

Self-check `TestNatWToA`: fits, exactly full, one byte over, UTF-8 over, NULL input, zero and one-byte buffers, a
199-char `[Escalate]` line.

Sibling rule: `tools/static/nataudit/codeql/W2aUnchecked.ql`, 9 hits before, 0 after. Lead outside ts3native:
`native/monohost/monohost.cpp` `wmain` (command-line paths, dev tool).

## 2. `CrModOf` module cache from several threads (docs/942 §4 #1)

`CrModOf` (crashreport.cpp) names the module of a code address for every stack line: the crash report, and from
hooks and the vectored handler for [F5Watch], [Float5Free] and [ArenaTail]. Its cache claimed a row with
`g_crMods[g_crModN < 32 ? g_crModN++ : 31]` and set `base` before the name:

- two threads at 31 both increment: the count reaches 33 and the next scan reads `g_crMods[32]`, past the table, and
  can return a pointer into whatever follows it;
- a reader matching `base` gets the row while its name is still being written;
- past 32 modules every new module overwrites row 31 while another thread may be printing it.

Fix: the count is claimed with `InterlockedIncrement` and the scan stops at 32; the name is written first and `base`
published last after a barrier; past 32 modules each thread names into its own thread-local row (looked up again on the next call instead of
from the shared row 31). Same names on one thread.

Self-check `TestNatCrModOf`: 8 threads x 4,000 lookups over three modules, every name non-empty and terminated, the
count at most one duplicate row per thread; a full table answers from the thread's row without writing `g_crMods`;
cache hit on the second lookup.

## 3. Two memory samples at once (docs/942 §4 #2)

`UdMemSample` (userdiag.cpp) runs on the memory worker (asked samples, the 5/10-min line) and inline on the sim thread
for a [MemDiag] mark (`MdMark`, the ts3agent `mem_mark` text). Everything after the walk runs in both: `MdAfterSample`
-> `RcCensus` (static type table, `g_rgObj[g_rgN++]` under `g_rgN < RG_CAP`, which two threads can both pass and write
one past the heap block), `RcRefTypesLine` (`g_rhKeys[g_rhKeyN++]`), `g_udLowBigMB`. Only some of those callees have
their own lock ([MemDiag] Access, AllocSites).

Fix: `UdMemSample` takes `g_udSampleLock` (SRW, exclusive) around the sample, released in `__finally`. The exit
sample (`UdExit`, DLL_PROCESS_DETACH) uses `UdMemSampleAtExit`: `ExitProcess` ends the worker first, possibly inside a
sample with the lock held, so it only tries the lock and runs either way (as before). A mark now waits for a worker
sample in progress (a few ms; both are test-only diag lines). No callee of the sample waits on the sim thread
(`LuAsk` only sets an event; the cache walks take the cache lock with a timeout), so the wait cannot deadlock.

Self-check `TestNatMemSampleLock`: with the lock held a second thread's sample waits (still blocked after 200 ms),
the exit sample does not, the waiting sample completes after the release, and the lock is free after each sample.

## 4. Rerun

    tools/static/nataudit/run-nataudit.sh OUTDIR all     # clang-tidy, cppcheck, CodeQL (traced), -Wformat
