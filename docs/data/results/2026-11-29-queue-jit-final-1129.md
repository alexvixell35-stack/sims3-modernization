# Queue jit-final-1129 2026-11-29

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/jit-final-1129-2026-11-29.jsonl`.

## 2026-11-29T08:01 UTC, build 430428419, jobs bp-jit-final-m1-reload

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-jit-final-m1-reload | 08:01 (16:01) | 12.4 | **FAIL** | PASS: probe-out\save-reload\BP-play-2026-11-29T0803Z.json<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>FAIL: 2 new script errors (max 0, 2 known EA ignored): ScriptError_<host>__11-29-2026__16-08-20__1628A539.xml, ScriptError_<host>__11-29-2026__16-08-42__9B499257.xml | 0 | 1862.8/1704.2/1813.3 -> 2161.3/2115.4/1390.9 | - | timing: invalid (job FAIL: FAIL: 2 new script errors (max 0, 2 known EA ignored): ScriptError_<host>__11-29-2026__16-08-20__1628A539.xml, Scrip; noise high; correctness-only tool ProbeSnap.CallSites); build: asi 06eb5696b413 ts3native.asi.jit-1129 ts3native 0.36.308-jit1129 (log ok) [cut: full row in the jsonl] |

Stopped: bp-jit-final-m1-reload failed (stopQueueOnFail): FAIL: 2 new script errors (max 0, 2 known EA ignored): ScriptError_<host>__11-29-2026__16-08-20__1628A539.xml, ScriptError_<host>__11-29-2026__16-08-42__9B499257.xml.

## Triage (2026-11-29, static)

- One exception, not two: the 16-08-42 file is ErrorTrap's summary of the 16-08-20 one ("Counter: 1"). `System.NotSupportedException: Attempting to yield in a non-yielding context!`, `#0: 0x00037 sim_sleep in Sims3.Gameplay.Services.Services:Simulate ()`, `#1: 0x00027 leave.s in ScriptCore.ScriptProxy:Simulate ()`, at the first quit to the main menu; not at the second.
- JIT clean: jitFaults 0, jitMismatch 0, save/reload PASS, counters flat. Neither method on the stack is compiled.
- Pre-existing: the same signature was logged 2026-11-26 in `loadprof-switch-1126` `sv-switch-warm-2` on master's older JIT set with none of today's switches, at a world switch. Not from the jit1129 set; cause unknown, `[YieldRefuseDiag]` (docs/537 §40) added to name it.
- Verdict for the ON decision: JIT PASS; the ScriptError is a known pre-existing issue (Rodney 11-29: release with the diagnostic).
