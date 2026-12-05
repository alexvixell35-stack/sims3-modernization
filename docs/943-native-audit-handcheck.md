# 943. ts3native audit: hand-check of the leads (2026-12-04)

The leads from docs/942, ranked by heat x severity (docs/942 §3). Each one was read at the flagged line, its callers
and threads followed where the verdict depends on them. Rows 1-30 are the top 30 checked in full; the grouped rows
below cover the rest. FP = false positive.

## 1. Top 30

| # | Where | Tool | Heat | What the tool saw | Verdict |
|---|---|---|---|---|---|
| 1 | crashreport.cpp `CrModOf` | CodeQL HookSharedState | warm/cold, any thread | `g_crModN` written from VEH stack lines and hooks | **bug** (docs/944 §2): count passes 32, scan reads row 32; half-written row matched |
| 2 | memdiag.cpp `RcCensus` `g_rgObj[g_rgN++]` | CodeQL HookSharedState | warm, worker + sim | `g_rgN` from `UdMemMain` and the sim's mark | **bug** (docs/944 §3): `UdMemSample` runs on two threads at once |
| 3 | memdiag.cpp `RcRefTypes` `g_rhKeys[g_rhKeyN++]` | same | same | same | same root cause as #2, fixed with it |
| 4 | adaptdiag.cpp:147 `[Escalate]` reader | CodeQL W2aUnchecked | cold | unchecked conversion into `char a[96]` | **bug** (docs/944 §1) |
| 5 | pccheck.cpp:255 power-plan name | same | cold | into `char plan[80]` | **bug** (docs/944 §1) |
| 6 | adaptdiag.cpp:412, 882-884; worldimage.cpp:60-62 | same | cold | process names, `[Session]` values, paths (DBCS) | **bug** (docs/944 §1) |
| 7 | ts3native.cpp `PfPick` / RouteAsync worker `j->handle` (4931) | clang-analyzer NullDereference | hot (route worker) | `j` NULL when `pick.at < 0` | FP: `passed` is only set when `at >= 0` (playerfirst-core.h) |
| 8 | ts3native.cpp `NoteDrop` `arDropped[kind-1]` (5613) | clang-analyzer ArrayBound | hot | index out of range | FP: kind is 0-3, guarded `if (j->kind)`, array of 3 |
| 9 | ts3native.cpp `Proxy` `t_rjp` holds `&t0` (4639) | clang-analyzer StackAddressEscape | hot | stack address in a thread-local | FP: `RjpHostEnd` clears it before return, the pair always runs |
| 10 | discourage.cpp `g_discHead` / `g_discCount` | CodeQL HookSharedState | hot (sim) | written from P5bWorker and hooks | FP: every writer checks `GetCurrentThreadId() == g_async.owner` |
| 11 | lotstream.cpp `g_lsBuf[g_lsBufN++]` | CodeQL HookSharedState | hot (lot stream) | written from three entries | FP: only while `g_lsPumpTid == GetCurrentThreadId()` (the sim's outermost pump pass) |
| 12 | p4.cpp / p4door.h / p4lotdump.h `g_p4Len`, `g_p4DdNIds`, `g_p4LdND`, `g_p4ObLive` | CodeQL HookSharedState | hot | `PlanLockedHook` vs `WorkerMain` | FP: shadow state of the single route worker (`g_p4Job` singleton); `StWorker` is the steerro test worker |
| 13 | lotuse.cpp `g_luNT` | CodeQL HookSharedState | hot (route worker) | two entries | FP: under the `g_luLock` spin lock |
| 14 | plandeadline.cpp `g_kdTab` / `g_kdCap` grow | CodeQL HookSharedState | hot | two entries | FP: callers hold `g_kdLock` exclusive (comment at `KdFind`, verified at all 3 callers) |
| 15 | taskseam.cpp `g_tskInRun` | CodeQL HookBusyFlag | hot (every Sim task) | plain flag around the call | FP: sim thread only (`g_tskSimTid` check), cleared in `__finally` |
| 16 | gcgate.cpp `g_gcgTid` / `g_gcgLastSkipped` | CodeQL HookBusyFlag | hot (GC step) | plain flag | FP: the GC step runs under Boehm's allocation lock |
| 17 | lotstream.cpp `g_lsPumpTid` / `g_lsScoreTid` | CodeQL HookBusyFlag | hot | plain flag | FP: sim / main thread only, outermost pass only (nested passes see it set) |
| 18 | autshadow-run.cpp `g_asFreshOpen`, `g_asInRef`, `g_asNextActor` | CodeQL HookBusyFlag | hot | plain flags | FP: `AsIcIsWorker()` returns early on the worker; sim only |
| 19 | p4clone.cpp `g_pcCutWhy` | CodeQL HookBusyFlag | hot | plain field | FP: sim-side cut decision, read by the same thread |
| 20 | ts3native.cpp `GetOptionHook` `g_arPtSet` | CodeQL HookBusyFlag | hot | plain mask | FP: the managed option channel runs on the sim thread |
| 21 | plancand.cpp `WgcHook` grid descriptors | CodeQL GameDerefNoSeh | hot (water goal check, off by default) | 2-hop reads of `self + 0x7B0` with no `__try` | by design: EA's 0x671930 reads the same object first thing; a stale `self` faults in EA too |
| 22 | routespeed.cpp `NmNbHook` out-vector refcount | CodeQL GameDerefNoSeh | hot | `l[j] + 0x28` | by design: the objects come from our own cache of the game's answer; same write as the game's push |
| 23 | equalsfast.cpp `EqHook` vtable/klass | CodeQL GameDerefNoSeh | hot (JIT equals) | `*vt` | by design: mirrors EA's walk on the same `self`/`that` |
| 24 | lotfd.cpp `PortalReleaseX` | CodeQL GameDerefNoSeh | hot (portals) | vtable slot +8 | by design: the interlocked twin of EA's release, same call |
| 25 | eafix.cpp `CaGuard` | CodeQL GameDerefNoSeh | warm | `[[ctl+1C]]` | by design: `CaDead` checks the vtable under `__try` first |
| 26 | monojit-ybi.h `JybBoundStatic` | CodeQL GameDerefNoSeh | hot (JIT) | `ebp[3] + 8` | by design: the interpreter frame EA's own call builds |
| 27 | satb.cpp `SatbBindCall`, `SatbRt*` | CodeQL GameDerefNoSeh | hot when on (test-only probe) | arguments read before the body | by design: the body reads the same arguments; values `< 0x10000` are refused first |
| 28 | castrim.cpp `CtAddRefEa`, `CtKidsEa`; idlero.cpp `IcClassGame`; snap.cpp `SpRefBegin` | CodeQL GameDerefNoSeh | warm | object walks | by design: the call sites run inside a `__try` one level up through a function pointer the query does not follow, or mirror EA's own read |
| 29 | memdiag.cpp:1323 offset before range check; monojit.cpp:2345, 2420 | CodeQL standard | warm | `a[i]` before `i < n` | FP: the check is the loop condition on the same line, short-circuit order is fine |
| 30 | earlyout.cpp:313 use after free | CodeQL standard | hot (BFS) | `q.bfs` after `HeapFree` | FP: replaced by the new block on the next line |

## 2. The rest, grouped

| Group | Count | Verdict |
|---|---|---|
| cppcheck `negativeIndex` / `arrayIndexOutOfBoundsCond` (castrim 1063, lotuse 137, stallwatch 288, autshadow 1857 / 2013 / 2332, monojit 3344, monojit-norm.h 114) | 11 | FP: loop starts / caps the tool did not follow (castrim scan starts at 0x1B; `best` is found while `nTop < n`; caches return before the full-table index) |
| cppcheck `uninitvar` (boatprobe 132, modtime 468 / 712), `va_start_wrongParameter` (yieldrefuse 42, a variadic lambda), `constStatement` (f5watch 141, a deliberate comma probe in `__try`), `memleak` (autshadow 774) | 7 | FP |
| cppcheck `pointerOutOfBounds` / `nullPointerArithmetic` (satb 1739, p4 536, snap 355 / 809) | 7 | FP: the ternaries guard NULL, the trampoline arrays are written by index |
| clang-analyzer in inline asm (lotsincos 70 / 102, `GetX87`), `Readable` NULL+n (ts3native 199), `Matches` NULL (238), `DetourCore` prev (350) | 7 | FP: the analyzer does not model MS asm blocks or the early returns |
| clang-tidy `misplaced-widening-cast` (monojit 947, slotguard 85 / 107, worldpre 389), `signed-char-misuse` (fsro, idlero, unseenfb, vcall), `suspicious-memory-comparison` on floats (bit-exact compares on purpose) | 17 | FP for stability (values in range; bit compares intended) |
| `played.cpp:138` not-null-terminated `memcpy` | 1 | FP: `key` is zero-filled and `kn < sizeof(key)` |
| CodeQL `HandleLeak`: `RewindParkInit` mapping, `SatbTimerMain` timer, `PcSample` thread handle, `SlimStart` duplicate | 4 | by design: one per session (or per changed sim thread, closed then); SlimStart is save code (not ours to touch) |
| CodeQL `IniUnclamped` (eafix 733, heightcache 235, autshadow 3280, watergrid 480 / 481) | 5 | FP: clamped a few lines later or guarded `> 0` before the `%` |
| CodeQL `HookSharedState` other rows: `g_vcVeh` (ProbeSnap and CallSites are exclusive), `nSeen` (`ServeInvoke`, one host call at a time), `AsModOwner` `n` (under `g_asOutLock`), `g_pfaProbeN`, `g_rp*` (Rewind tool, its own thread hands off by event) | 11 | FP |
| CodeQL standard "local address stored in non-local memory" | 47 | not read one by one: the 6 with a direct stack source (ts3native 5348, satb 1786, syncphases 186, monojit-bound 83, monojit-ybi 231, Proxy) were, all frame-scoped pointers cleared before return; the 41 "via a parameter" rows are lead-only |
| CodeQL standard `%I64u` format rows (imgguard, gcgrow, monojit-time, mintpairs, f5watch) | 10 | FP: MSVC length prefix; -Wformat over the annotated loggers found no size mismatch (docs/942 §2) |
| `concurrency-mt-unsafe` (26), `waterjps-core.h` bitwise on bools (8) | 34 | grouped by function, not every line: the unsafe CRT calls sit in start-up / ini code; the bool bit math is deliberate branch-free code |

Read: the top 30 in full, about 80 more at the flagged line; the two large standard-suite groups above were sampled.
Confirmed: 3 bugs (rows 1-6).
