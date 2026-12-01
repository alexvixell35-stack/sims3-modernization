# 885. Freeze reports: `[HangStack]`

2026-12-01. A player's game froze: Sims3Performance logged `[SIMSTALL] stage=TaskObjects ... still-running` for 17+ min
(one script task run that never returned) while the game kept drawing. It did not reproduce here, and ts3native.log had no
stack, so nothing said which script was stuck. `[HangStack]` makes the next freeze report name it.

## 1. What already existed [verified: source]

`[StallWatch]` (docs/67 §25, deep keys docs/666 §5, `stallwatch.cpp`) is the freeze sampler this needed:

- `SimLoopAdd` callback at the end of every Simulate iteration (sim thread) stamps `GetTickCount` (one interlocked store).
- A watchdog thread (64 KB stack) wakes every second. When no iteration has finished for `StallS`, it suspends the sim
  thread, reads its context, copies its stack into a preallocated buffer and the script frame chain with
  `ReadProcessMemory` (no lock, heap, log or Mono call while it is suspended), resumes it, then formats and logs.
- Return addresses: a bounded stack scan (call-site check like the crash log's `CrAfterCall`) with the EBP chain marked
  `^`, module+offset, TS3W function names (`stallnames.h`), `[MonoJit]` compiled methods by name (`g_jitMeth`, our JIT's
  own table), and the innermost script methods (interpreter frame records, the `autledger.cpp` walk; names read from the
  `MonoMethod` / `MonoClass` with plain memory reads under SEH, `FbName`). No call into the Mono runtime at all.
- A sample with no `MonoScriptHost_Simulate` return address is not a stuck iteration (world load, travel, quit) and is
  dropped. A save is tagged `save phase <name>` (`g_udPhase`).

What it lacked for players: the defaults (5 s, 8 KB stack, no names) are a hitch profiler's. An 8 KB copy of a deep script
freeze never reaches the Simulate frame, so the sample is dropped as "not in Simulate", which is exactly the player's case.

## 2. `[HangStack]` (built, default off)

A preset of the same watch, not a second watchdog:

| key | default | range | sets |
|---|---|---|---|
| `Enabled` | 0 | 0/1 | the watch, when `[StallWatch] Enabled=0` |
| `AfterSec` | 30 | 10-600 | `StallS` |
| `RepeatSec` | 60 | 10-600 | `EveryS` |
| `MaxDumps` | 5 | 1-30 | `Lines` (per freeze) |

Fixed with it: `StackKB=1024`, `Frames=48`, `Names=1`, `Managed=16`, `MainThread=1`, `KeepNoSim=0`. Lines carry `, hang
stack`; the end line ends in `, recovered`. `[StallWatch] Enabled=1` wins with its own keys (one note line).

Cost: one interlocked store per sim iteration; a thread that sleeps 1 s; nothing else until a freeze. Per sample the sim
thread is suspended for the stack copy only (memcpy of the used stack, at most 1 MB).

Fixes in the shared watch (found while wiring it up):

- The end line gave the age at the last logged line. With `Lines` reached, a 17 min freeze read "at least 55 s". It now
  gives the age at the last check.
- A dropped sample (no Simulate frame: load screen, travel) suspended the sim thread again at every 1 s poll for the whole
  load. It now waits `EveryS` like a logged one.

Signature checks: the iteration hook is `simloop.cpp`'s (SKIP on mismatch); the EA 1.69 build without an address SKIPs.

Last exception per thread (asked after the player's logs showed both freezes right after handled Apex AVs,
`ApexRadiance.asi+0x12E054` / `+0x12D5F4`, a null+0x484 read in the light-colour wrapper called from `0x6BB2B3`): the crash
log's vectored handler (`XcptLog`, `[Crash] Log=1`, the default) now keeps the last first-chance exception of each thread (8
slots, no lock, `XcptNote`). The first `[HangStack]` sample of a freeze adds one line each for the sim and main threads:
code, eip as module+offset, fault address, age, count. It shows whether a thread faulted (and something caught it) just
before the freeze; it cannot show which lock a skipped release left held. Limit: a vectored handler another module adds
in front of ours and that continues execution hides the fault from us.

Selftest: `TestStallWatch` covers the back-off, the end-line age, the preset's values and the per-thread exception record.

## 3. Test triggers (ts3agent, TEST-ONLY)

- `hang_spin {sec?}`: a one-shot script task busy-loops `sec` (default 45) in `Ts3Agent.Handlers.HangStackSpin`.
- `hang_native {sec?}`: back-to-back `GC.Collect` in `Ts3Agent.Handlers.HangStackNative` (mostly native Mono time; the
  game's mscorlib has no `Thread.Sleep`).

## 4. Runs

**s860** (2026-12-01, SteamOS/Wine, Sunset Valley new game, Apex off, upstream main CI asi 0.36.308 `ci-46415907803`):
the capture code is the same as this branch's; arm `hs` set `[StallWatch]` to the keys `[HangStack]` sets (StallS=30
EveryS=60 Lines=5 StackKB=1024 Frames=48 Names=1 Managed=16 MainThread=1), arm `hsoff` the same asi with the watch off.
Per arm: `hang_spin` 45 s, `hang_native` 45 s, then 12 min quiet at normal speed. ts3agent from this branch.

Forced script freeze (`hs`, one sample at 30 s, trimmed):

```
stall watch: sim thread 948: no Simulate iteration finished for 30154 ms (1/5): deep 21 KB, 184 hits, 121 unique, Simulate hit #176: eip TS3W+0xA5507C[ves_exec_method_with_context+0x11CC], stack scan (48): TS3W+0xA5631B[ves_exec_method_with_context+0x246B] TS3W+0xA5A502[interp_mono_invoke_with_state+0x532] ...
stall watch: sim thread 948 more frames (from #40): ... TS3W+0x98194D[MonoScriptHost_Simulate+0x10D] TS3W+0xE2EDE[EAThread_Entry+0xAE] ...
stall watch: sim thread 948 script stack (innermost first): Ts3Agent.Handlers.HangStackSpin < <>c__DisplayClass516_0.<HangSchedule>b__0 < Sims3.Gameplay.Function.Invoke < Sims3.Gameplay.OneShotFunctionTask.Simulate
stall watch: main thread 232 while the sim thread stalls 30154 ms: ... TS3W+0x21172A[Device_Present+0xAA]^ ... TS3W+0xACAB01[MainLoop+0x1A1] ...
stall watch: sim iteration finished after a stall of at least 30 s (1 lines)
```

Forced native freeze: eip in `GC_reclaim_all`, frames `GC_gcollect` < interpreter < ... < `ScriptHost_TaskObjects+0x1A6`
< `MonoScriptHost_Simulate`; script stack `System.GC.InternalCollect < System.GC.Collect < Ts3Agent.Handlers.HangStackNative
< ...`. That is the player's case: stage TaskObjects, a script task's `Simulate`.

| | `hs` | `hsoff` |
|---|---|---|
| forced freezes logged | 2 of 2, script method named both times | 0 lines |
| "finished after" end line | 2 | 0 |
| false lines (load screen, 12 min quiet, quit) | 0 | 0 |

- The end line read "at least 30 s" for 45 s freezes: the old age-at-last-line report this branch fixes (§2).
- Not measured: frame cost (inferred none: one interlocked store per iteration, a 1 s sleep), the preset wiring, the
  back-off and the exception lines (this branch's code; they need its CI asi). No save was made in the run.

## 5. For players

Set `Enabled=1` under `[HangStack]` in `ts3native.ini` (next to `ts3native.asi` in `Game\Bin`). After a freeze, wait about
a minute, then send `ts3native.log` from the same folder (and `Sims3Performance.log` if you use it).
