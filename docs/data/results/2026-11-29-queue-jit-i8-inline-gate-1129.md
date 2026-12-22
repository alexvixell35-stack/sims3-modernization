# Queue jit-i8-inline-gate-1129 2026-11-29

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/jit-i8-inline-gate-1129-2026-11-29.jsonl`.

## 2026-11-29T06:04 UTC, build b49d30005, jobs bp-i8yb-m2, bp-i8yb-m1-reload

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-i8yb-m2 | 06:04 (14:04) | 0 | **FAIL** | FAIL: UNKNOWN: no ts3native.log copy, log rules not checked<br>FAIL: events not fired: log /^ts3native 0\.36\.308-i8yb1129d / 0 lines (want >= 1); log /^jit: compiled / 0 lines (want >= 1); log /^OK   mono jit i8 templates \(docs/537 .{1,2}39\): I8Tmpl=1, 21 templates/ 0 lines (want >= 1); log /^OK   mono jit yield-body inlining \(docs/537 .{1,2}39\): YbInline=1, 4 keys/ 0 lines (want >= 1) [cut: full row in the jsonl] | - | ? -> ? | - | timing: invalid (job FAIL: FAIL: UNKNOWN: no ts3native.log copy, log rules not checked; FAIL: events not fired: log /^ts3native 0\.36\.308-i8yb1129; noise unknown); [est 15 min] I8Tmpl=1 + YbInline=1 + YieldBodies=1 ON, BP 10 min natural play, Mode=2 (every 16th call re-run interpreted and compared) + Count=1 (jitcount + ybrow lines: the gate). Pass: no crash, 0 script errors [cut: full row in the jsonl] |

Stopped: bp-i8yb-m2 failed (stopQueueOnFail): ENOENT: no such file or directory, copyfile 'C:\Users\<user>\IdeaProjects\sims-3-modernization\.claude\worktrees\jit-i8yb-combo-1129\game-copy\ts3agent.package.harness-1128' -> 'C:\Users\<user>\IdeaProjects\sims-3-modernization\.claude\worktrees\jit-i8yb-combo-1129\build\ts3agent.package'.

## 2026-11-29T06:04 UTC, build b49d30005, jobs bp-i8yb-m2, bp-i8yb-m1-reload

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|

## 2026-11-29T06:08 UTC, build b49d30005, jobs bp-i8yb-m2, bp-i8yb-m1-reload

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-i8yb-m2 | 06:08 (14:08) | 17.4 | **FAIL** | PASS: profile 10 min, seed 12345 (rng-compare.ts)<br>ts3fixes activity: etspread_passes 0->1; ts3fixes overwatchchain: not reached (sim 11:53 +824 min, no 03:00); ts3fixes stuckcheckasync: not reached (easpread_lots_passes rose 0: the 3 AM venue cleanup had not armed the stuck checks yet)<br>FAIL: events not fired: log /^OK   mono jit yield bodies \(docs/537 .{1,2}36\): YieldBodies=1, \d+ rows [cut: full row in the jsonl] | 0 | 1894.8/1820.3/1787.5 -> 2078/1785.7/1627.1 | - | timing: invalid (job FAIL: FAIL: events not fired: log /^OK   mono jit yield bodies \(docs/537 .{1,2}36\): YieldBodies=1, \d+ rows; region code onl; noise medium); build: asi fb174cb8dd28 ts3native.asi.jit-i8yb-1129d ts3native 0.36.308-i8yb1129d (log ok); ts3fixes tuning 05c10aff1f60 ts3fixes.package.harness-1128 (expected game-copy/ts3fixes.package.harness-1128) [cut: full row in the jsonl]<br>sim ms/s 50.2; p99 644 ms, p99.9 1701, max 2004, >=300 113, >=1000 5 (4.5 min) |

Stopped: bp-i8yb-m2 failed (stopQueueOnFail): FAIL: events not fired: log /^OK   mono jit yield bodies \(docs/537 .{1,2}36\): YieldBodies=1, \d+ rows; region code only/ 0 lines (want >= 1).

## bp-i8yb-m2 on i8yb1129d 14:08 PHT: data PASS, harness FAIL on a stale read-back regex

The only failed rule: the YieldBodies read-back line on master now reads "(docs/537 §36, §37)" (clauses ON), the regex expected "§36)". Every other rule held: version, 264 compiled, the I8Tmpl / YbInline / Mode=2 OK lines, 3 ybinline lines, MISMATCH 0, faults 0, 0 script errors. Gate (last jitcount block): Sim.WaitForExitReason 0.160 and Lot.Simulate 0.232 exits per position (<= 0.25; the yb runs without YbInline gave 0.255 / 0.300). Regex fixed (with a regexCases line); not rerun, the log was checked against the fixed rule offline. Next: bp-i8yb-m1-reload.

## 2026-11-29T06:29 UTC, build b49d30005, jobs bp-i8yb-m1-reload

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-i8yb-m1-reload | 06:29 (14:29) | 12.1 | **FAIL** | PASS: C:\Users\<user>\IdeaProjects\sims-3-modernization\.claude\worktrees\jit-i8yb-combo-1129\probe-out\save-reload\BP-play-2026-11-29T0631Z.json<br>FAIL: events not fired: log /^jit: refusals by reason (first tick)/ 0 lines (want >= 1)<br>PASS: no forbidden log lines<br>REPORT: ErrorTrap correction lines (not a FAIL, data loss to review): 0 SimDescription Removed, 1 Destroyed: Sims3 [cut: full row in the jsonl] | 0 | 1778.9/1716.7/1834.4 -> 2119.9/2068.4/1392.9 | - | timing: invalid (job FAIL: FAIL: events not fired: log /^jit: refusals by reason (first tick)/ 0 lines (want >= 1); noise medium; correctness-only tool ProbeSnap.CallSites); build: asi fb174cb8dd28 ts3native.asi.jit-i8yb-1129d ts3native 0.36.308-i8yb1129d (log ok); ts3fixes tuning 05c10aff1f60 ts3fixes.package.harness-1128 (expected game-copy/ts3fixes.package.harness-1128) [cut: full row in the jsonl] |

Stopped: bp-i8yb-m1-reload failed (stopQueueOnFail): FAIL: events not fired: log /^jit: refusals by reason (first tick)/ 0 lines (want >= 1).

## Corrected verdicts (offline re-score, 2026-11-29 15:10 PHT)

Both jobs were re-scored against their kept ts3native.log copies with the fixed queue rules (the same logRequire / logForbid logic as queue.ts, utf8 read), plus the row's other verdict lines, exit code and script errors:

- bp-i8yb-m2 (2026-11-29T06:08:12.548Z): PASS on re-score; logRequire 10/10 met, logForbid clean, other FAIL lines none, exit 0, script errors 0
- bp-i8yb-m1-reload (2026-11-29T06:29:27.004Z): PASS on re-score; logRequire 7/7 met, logForbid clean, other FAIL lines none, exit 0, script errors 0

Fixed rules (regexCases use the real lines from these logs): the YieldBodies read-back `\(docs/537 .{1,2}36(, .{1,2}37)?\)` (master names §37 since YieldBodiesClauses is ON) and `^jit: refusals by reason \(first tick\)` in bp-i8yb-m1-reload (the parentheses were unescaped). **Corrected verdicts: bp-i8yb-m2 PASS, bp-i8yb-m1-reload PASS.**
