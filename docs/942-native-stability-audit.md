# 942. Stability audit of ts3native: tools, ranking, verdicts (2026-12-04)

Static audit of our own native code (`native/ts3native`, the x86 asi plus its selftest) for crash and corruption
risks: undefined behaviour, buffer overruns, unguarded reads of game memory, data races between hooks on the render,
sim and worker threads, detours that re-enter, ini parsing edge cases, and handle or memory leaks over a long session.
No game run: none of the fixes touches a hot hook (§4). The hand-check of every lead is in docs/943, the fixes and
their self-checks in docs/944.

Tags: **[verified]** = read in our source; **[inferred]** = reasoning about which threads reach the code.

## 1. Tools and how to rerun

Everything is in `tools/static/nataudit/` and runs on the Linux dev box (no MSVC needed):

    tools/static/nataudit/run-nataudit.sh OUTDIR [tidy|cppcheck|codeql|fmt|all]

| Tool | Setup | Notes |
|---|---|---|
| clang-tidy (LLVM 23) | `.clang-tidy` in that folder: `bugprone-*`, `cert-*`, `concurrency-*`, `clang-analyzer-*` minus the noise list | compile database for `ts3native.cpp` (Steam and `/DTS3A_TABLE`), `selftest.cpp` and the host tests; clang-cl flags from `compile_flags.sh` (xwin CRT/SDK headers, `/EHsc` for the TS3A table build) |
| cppcheck 2.22 | per file, `--library=windows --platform=win32A` | not on the unity TU: cppcheck stops a TU at the first naked `__asm` stub (routegate.cpp `RG_STUB`), which lost everything after it |
| CodeQL 2.27 | traced build with the `clang++` driver, MSVC target, MS extensions | `build-mode none` was tried first and rejected: it extracts each feature `.cpp` alone, and those only compile inside the unity `ts3native.cpp` (166 of 179 files partial). The tracer does not know `clang-cl` on Linux; the `clang++` driver with `--target=i686-pc-windows-msvc -fms-extensions -fms-compatibility -fasm-blocks` parses the same code |
| CodeQL queries | standard `cpp-security-and-quality` plus our pack `tools/static/nataudit/codeql` | see §2 |
| -Wformat | `fmt` mode: a scratch copy gets `format(printf)` attributes on every `const char* fmt, ...)` function (`fmt-annotate.py`), then clang `-Wformat` | checks `Log`, `SFmt`, `CrPut`, `P4Put`, `VfLogLine` and the rest, which the compiler does not check today |

Our CodeQL queries (`tools/static/nataudit/codeql`, shared definitions in `NatCommon.qll`):

- `GameDerefNoSeh.ql`: a pointer read out of game memory (two hops from a fixed address, a global set from one, or a
  hook's own argument) dereferenced in code a hook or our own thread reaches with no `__try` in the function or on any
  call path from the entry.
- `HookSharedState.ql`: a plain (not volatile, not atomic, not thread-local) global or function static that is a
  pointer or is used as an array index, written without a lock in code reached from two entries, one of them our own
  thread. Functions that test the thread id are left out (thread-confined by design), plain counters too.
- `HookBusyFlag.ql`: a hook that brackets its call with a plain global flag (a re-entry guard that is not per thread).
- `IniUnclamped.ql`: an ini value reaching an index, allocation size, divisor, shift or wait without a clamp or range
  check.
- `HandleLeak.ql`: a kernel handle opened into a local that is neither closed nor handed on.
- `W2aUnchecked.ql`: `WideCharToMultiByte` into a fixed buffer with its result ignored and no terminator after it (the
  bug shape of docs/944 §1; 9 sites before the fix, 0 after).

Hook entries are functions whose address goes to `InstallDetour` / `DetourCore` / a `Patch*` / `Hook*` / `Install*` /
`*Swap*` call, into a global hook table or aggregate, or into an integer slot; our threads are `CreateThread` /
`_beginthreadex` / timer and wait callback routines.

## 2. Raw counts and noise (2026-12-04, upstream/main c72e8c629)

| Source | Raw | Kept for hand-check | Why the rest is noise |
|---|---|---|---|
| clang-tidy, ts3native.cpp both builds + selftest.cpp | 5765 unique | 31 | 4241 `bugprone-signed-bitwise` (flag masks), 891 `throwing-static-initialization` / `cert-err58-cpp` (static tables), 316 `suspicious-include` (the unity build includes `.cpp` files on purpose), 36 `FixedAddressDereference` (game addresses are fixed by design), the rest style or test-only; these checks are now off in the profile |
| clang-analyzer (in clang-tidy) | 39 | 18 | test files, MSVC inline asm the analyzer cannot see (lotsincos, GetX87) |
| cppcheck | 3299 lines | 38 | 1899 `dangerousTypeCast` and 694 `uninitMemberVarNoCtor` (POD tables zeroed as statics), 28 `syntaxError` (MS asm / `__declspec(naked)`), `#error` guards of feature files that need their counters struct first |
| CodeQL standard suite | 466 | 30 | unused statics, header-only files, `%I64u` read as `%u` (MSVC length prefix CodeQL does not know), "stack address stored" for stack-scoped state cleared before return |
| CodeQL `GameDerefNoSeh` | 33 | 33 | (all read) |
| CodeQL `HookSharedState` (refined) | 49 rows / 22 variables | 22 | |
| CodeQL `HookBusyFlag` | 14 | 14 | |
| CodeQL `IniUnclamped` | 5 | 5 | |
| CodeQL `HandleLeak` | 4 | 4 | |
| -Wformat (annotated loggers) | 158 | 0 | every one is `%X` / `%u` / `%d` with a `DWORD` (unsigned long): same size on Win32, no misread argument |

## 3. Ranking

Rank = how hot the code is x how bad the failure would be.

- Hot: a hook on the route worker, the sim loop or the render thread that runs every frame or every plan (RouteAsync
  workers, `PlanLockedHook`, task seams, lot stream, portals, steering, JIT); warm: per load, per save, per minute
  diag lines; cold: start-up, exit, crash path, test-only switches.
- Bad: a write past a table or a freed object (corruption, crash) > a read past a table or an unterminated string (a
  crash on an unmapped page, garbage in a log) > a lost update to a counter (wrong statistics only).

Hand-checked (docs/943): the top 30 by this rank in full with callers and threads, about 80 more at the flagged
line, and the two large standard-suite groups by sample. Confirmed: 3 bugs, all
in warm or cold code (docs/944). Nothing confirmed in a hot hook: the hot hooks are confined to one thread by design
(tid checks, the single route worker, the owner thread of the discourage queue, Boehm's GC lock), wrap their game
reads in `__try`, or mirror reads the hooked EA function makes itself.

## 4. Results in short

| # | Finding | Heat | Severity | Verdict |
|---|---|---|---|---|
| 1 | `CrModOf` (crashreport.cpp) module-name cache: `g_crMods[g_crModN < 32 ? g_crModN++ : 31]` from any thread ([F5Watch] VEH stack lines, [Float5Free], [ArenaTail], crash report); two threads at 31 push the count to 33 and the scan reads row 32 past the table; a reader can match a row whose name is half written | warm (diag stack lines), cold (crash) | read past a table | **bug, fixed** (docs/944 §2) |
| 2 | `UdMemSample` (userdiag.cpp) runs on the memory worker and inline on the sim thread for a [MemDiag] mark; the [MemDiag] lines after it share static tables, and `g_rgObj[g_rgN++]` under `g_rgN < RG_CAP` can write one past `g_rgObj` when both run | warm (5-min diag line), test-only switches | write past a heap block | **bug, fixed** (docs/944 §3) |
| 3 | `WideCharToMultiByte` into fixed buffers with the result ignored: adaptdiag `[Escalate]` lines over 95 bytes, process names, `[Session]` values, pccheck's power-plan name over 79 bytes, worldimage paths in a DBCS code page; the buffer is left unterminated and the next `strcmp` / `%s` reads past it | cold (start-up, PC check) | read past a buffer | **bug, fixed** (docs/944 §1) |
| - | everything else in docs/943 | | | false positive or by design |

Leads outside ts3native (not changed here): `native/monohost/monohost.cpp` `wmain` converts its command-line paths with
the same unchecked `WideCharToMultiByte` (a dev tool, paths under MAX_PATH in practice); `native/exitdiag` already
checks. Managed siblings (rule from 2026-12-04): none of the three shapes exists in managed code. The mods start no
threads (`new Thread`, `ThreadPool`, `Task.Run`, `System.Threading.Timer`: 0 hits in `mods/`), EA's script code runs
on the sim thread's fibers, and the text conversion is a Win32 call with no managed counterpart.
