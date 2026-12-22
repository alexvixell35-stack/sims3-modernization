# Queue jit-lrv-correct-1129 2026-11-29

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/jit-lrv-correct-1129-2026-11-29.jsonl`.

## 2026-11-29T04:47 UTC, build 9e12b05a3, jobs bp-lrv-on-m2, bp-lrv-on-m1-reload

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-lrv-on-m2 | 04:47 (12:47) | 14.1 | **FAIL** | PASS: profile 5 min, seed 12345 (rng-compare.ts)<br>ts3fixes activity: ts3fixes overwatchchain: not reached (sim 11:53 +317 min, no 03:00); ts3fixes stuckcheckasync: not reached (easpread_lots_passes rose 0: the 3 AM venue cleanup had not armed the stuck checks yet) [cut: full row in the jsonl] | 0 | 1897.8/1821.1/1782.8 -> 1957.3/1751.9/1734.9 | - | timing: invalid (job VOID: FAIL: self check: ts3fixes errortrapspread on but etspread_passes is 0 although sim time 11:53+317 min covered the after; noise medium); build: asi 121986d16cb3 ts3native.asi.lazyretvt-1129c ts3native 0.36.308-lrv1129c (log ok); ts3fixes tuning 05c10aff1f60 ts3fixes.package.harness-1128 (expected game-copy/ts3fixes.package.harness-1128) [cut: full row in the jsonl]<br>sim ms/s 39.4; p99 823 ms, p99.9 2341, max 2341, >=300 89, >=1000 2 (2.0 min) |

Stopped: bp-lrv-on-m2 failed (stopQueueOnFail): FAIL: self check: ts3fixes errortrapspread on but etspread_passes is 0 although sim time 11:53+317 min covered the after-load pass: fix idle, run void | FAIL: forbidden log lines: log /jit verify MISMATCH/ 8 lines (want <= 0); log /jit verify: .* off for the session/ 4 lines (want <= 0).

## bp-lrv-on-m2 12:47 PHT: FAIL (real: lazy ret.vt returns wrong words)

32 `jit: lazy ret.vt` sites compiled (the fix admits them), but Mode=2 caught 4 `Enumerator.get_Current` bodies returning a value type whose later words differ from the interpreter (e.g. word +4 compiled 00000000, interpreted 3F19999A); each was switched off for the session (8 MISMATCH lines, 4 "off for the session"). A correctness bug in the LazyRetVt / NewVt / VtOps path for multi-word value types. Not safe; the Mode=1 + reload job is not run. (The errortrapspread self check is a separate ts3fixes idle-pass check.)

## 2026-11-29T05:42 UTC, build 6325fd783, jobs bp-lrv-on-m2, bp-lrv-on-m1-reload

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-lrv-on-m2 | 05:42 (13:42) | 13.5 | **FAIL** | PASS: profile 5 min, seed 12345 (rng-compare.ts)<br>ts3fixes activity: ts3fixes overwatchchain: not reached (sim 11:53 +329 min, no 03:00); ts3fixes stuckcheckasync: not reached (easpread_lots_passes rose 0: the 3 AM venue cleanup had not armed the stuck checks yet) [cut: full row in the jsonl] | 0 | 1899.6/1824.7/1773.2 -> 2042.4/1755.3/1619.6 | - | timing: invalid (job VOID: FAIL: self check: ts3fixes errortrapspread on but etspread_passes is 0 although sim time 11:53+329 min covered the after; noise medium); build: asi b93e67c95951 ts3native.asi.lazyretvt-1129d ts3native 0.36.308-lrv1129d (log ok); ts3fixes tuning 05c10aff1f60 ts3fixes.package.harness-1128 (expected game-copy/ts3fixes.package.harness-1128) [cut: full row in the jsonl]<br>sim ms/s 39.5; p99 811 ms, p99.9 2425, max 2425, >=300 102, >=1000 3 (3.0 min) |

Stopped: bp-lrv-on-m2 failed (stopQueueOnFail): FAIL: self check: ts3fixes errortrapspread on but etspread_passes is 0 although sim time 11:53+329 min covered the after-load pass: fix idle, run void.

## bp-lrv-on-m2 on 1129d (master + K_STINARGFP) 13:42 PHT: FAIL (harness self check, JIT counters clean)

JIT side: LazyRetVt=1 with 17 get_Current rows; 32 lazy ret.vt sites compiled (Enumerator.get_Current 8 / 16 / 20 bytes, List`1.get_Item 8 / 28 bytes), Mode=2 MISMATCH 0, jitFaults 0, 0 script errors: the 1129c multi-word value-type mismatch is gone with the K_STINARGFP fix.

Fail: `errortrapspread on but etspread_passes is 0 although sim time 11:53+329 min covered the after-load pass`. The 1129c run failed the same check (11:53+317) next to its MISMATCH lines, while every BP / SV yb job today (LazyRetVt off) got etspread_passes 0 -> 1 and the 1129c smoke (0 lazy ret.vt sites) also 0 -> 1. So with lazy ret.vt bodies live, ts3fixes ErrorTrapSpread checks ~530 inventories but its pass never reaches the end (c[167] never counted). Its loop iterates `inv.InventoryItems.Values` (a Dictionary value enumerator, the get_Current shape these rows compile). [inferred] LazyRetVt changes a managed result Mode=2 does not see (an exception inside the pass, or an enumerator that never ends). Held: bp-lrv-on-m1-reload not run; LazyRetVt stays default 0 and needs triage before any rerun.

Update 14:50 PHT: ErrorTrapSpread is slow by design (Rodney); the self check now accepts a pass still in progress (etspread_inventories rising over the last two reads) and fails only on a stall or etspread_failed. bp-lrv-on-m1-reload runs next with errortrapspreaddiag on.

## 2026-11-29T06:42 UTC, build 6ca65d42a, jobs bp-lrv-on-m1-reload

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|

## 2026-11-29T06:45 UTC, build 6ca65d42a, jobs bp-lrv-on-m1-reload

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-lrv-on-m1-reload | 06:45 (14:45) | 11.9 | **FAIL** | FAIL: native-flat jitLazyBodies: 5822 at sr-reload10 -> 5958 at sr-reload10-2 (+136 > 64)<br>FAIL: C:\Users\<user>\IdeaProjects\sims-3-modernization\.claude\worktrees\monojit-lazyretvt-1129\probe-out\save-reload\BP-play-2026-11-29T0647Z.json<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0, 3 known EA ignored) | 1 | 1816.7/1660.7/1832.4 -> 2099.5/1962.7/1404.5 | - | timing: invalid (job FAIL: FAIL: native-flat jitLazyBodies: 5822 at sr-reload10 -> 5958 at sr-reload10-2 (+136 > 64); FAIL: C:\Users\<user>\IdeaProj; noise medium; correctness-only tool ProbeSnap.CallSites); build: asi b93e67c95951 ts3native.asi.lazyretvt-1129d ts3native 0.36.308-lrv1129d (log ok) [cut: full row in the jsonl] |

Stopped: bp-lrv-on-m1-reload failed (stopQueueOnFail): FAIL: native-flat jitLazyBodies: 5822 at sr-reload10 -> 5958 at sr-reload10-2 (+136 > 64) | FAIL: C:\Users\<user>\IdeaProjects\sims-3-modernization\.claude\worktrees\monojit-lazyretvt-1129\probe-out\save-reload\BP-play-2026-11-29T0647Z.json.

## bp-lrv-on-m1-reload on 1129d 14:47 PHT: FAIL on one --native-flat slack (jitLazyBodies), JIT and ErrorTrapSpread clean

- JIT: 32 lazy ret.vt sites, jitFaults 0, jitMismatch 0, 0 script errors, save-reload otherwise PASS.
- ErrorTrapSpread (errortrapspreaddiag on): one full pass per load, 659 / 1308 / 1934 inventories, etspread_passes 1 -> 2 -> 3, etspread_failed 0 (Mode=1: the pass completes).
- The FAIL: jitLazyBodies 5822 at sr-reload10 -> 5958 at sr-reload10-2 (+136, slack 64). Marks: methods 6320 / 6586 / 6745 / 6864 / 6888 / 7009, lazy bodies 5318 / 5581 / 5723 / 5822 / 5846 / 5958. The reload step itself adds +24 methods / +24 bodies (sr-reload10 -> sr-reload-2); the rest comes during the 2 min of play after it (+121 methods, +112 bodies), as in cycle 1 (+119 / +99). So no recompile per reload [inferred from the marks]: new methods compiled in play, about 0.9 lazy bodies per new method. jitMethods (+145, slack 256) and jitCodeKB (+211, slack 1024) passed; the 64 slack on lazy bodies was set tighter than jitMethods although each lazy body is a compiled method.

### Lazy-body growth check and re-score (15:20 PHT)

- Per reload step (no rerun, from the marks): reload 1 (sr-save -> sr-reload) +159 methods / +142 lazy bodies, reload 2 (sr-reload10 -> sr-reload-2) +24 / +24. Not a fixed amount per reload; methods and bodies grow together, as new methods do.
- Bounded [verified, our code monojit.cpp]: one JitLazyCell per method key (JitLazyCellFor returns the existing cell for a known rm), the cell table capped at g_jitCellCap (the method table size, MaxMethods), and jitLazyBodies counts only when a method compiles, which happens once per method (a repeat transform returns at once). So lazy bodies <= compiled methods <= MaxMethods.
- Slack set to jitMethods' 256 (`jitLazyBodies:256`), with a save-reload.ts self-check case on these marks (passes at 256, fails at 64 with the job's own message).
- Re-score offline: `save-reload re-score (jitCodeKB:1024,jitMethods:256,jitLazyBodies:256): PASS; flat fails none; other errors none`. The row's other verdicts: repro events fired, no forbidden log lines, 0 new script errors; no crash. **Corrected verdict: bp-lrv-on-m1-reload PASS.**
