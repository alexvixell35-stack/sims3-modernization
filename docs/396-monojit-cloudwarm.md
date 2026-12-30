# 396. [MonoJit] CloudWarm: compiled bodies for the clouding paths (2026-12-09)

Lane `feature/clouded-jit-warm-1209` (base 99bfbf5cf, set 1208o). Built and selftested, **not run**. Steam 1.67 only: `ApplyMonoJit` gates on the Steam PE stamp, so on EA 1.69 the whole JIT, CloudWarm included, stays off (no EA mapping needed; parity gap noted, not a release blocker because the JIT itself is Steam-only).

Goal (Rodney 12-09): the managed code that clouds and un-clouds lots runs compiled instead of interpreted, without a longer loading screen (orchestrator rule: compile time on the load screen = 0). Judged statically: no timing runs.

## 1. Switches (ts3native.ini `[MonoJit]`, all default off / inert)

| Key | Default | Meaning |
|---|---|---|
| `CloudWarm` | 0 | 1 = the warm rows (`monojit-cloudwarm.h`) are admitted like list rows |
| `CloudWarmKB` | 2048 | code region KB kept for warm bodies (capped at CodeKB/4); general bodies leave the unused part free; warm bodies stop at it |
| `CloudWarmSlots` | 1536 | method-table slots kept the same way (capped at MaxMethods/4) |
| `CloudWarmUs` | 500 | drain budget per tick (50-5000), at least one body a tick |
| `CloudWarmDelayMs` | 3000 | the drain starts this long after the world is up |

Read-back: `OK   mono jit cloud warm (docs/396): CloudWarm=1, N rows (N normalized), CloudWarmKB=... of the ... KB region, CloudWarmSlots=..., CloudWarmUs=..., CloudWarmDelayMs=...; no compile on the load screen`. Summary line `jitwarm: <first tick|save|queue drained>: compiled C (D drained after the load screen, F at first call), refused R, queued Q, pending P, queue full X; code U of K KB (CloudWarmKB), M of S slots; compile us: load screen L, drain T (max m a tick), first call f`. Refusals use the shared `jit: <name> refused: <why>` log with three new reasons: `CloudWarm queue full`, `CloudWarm KB used up`, `code region full (CloudWarm)` / `method table full (CloudWarm)` (general bodies only).

No Sim behaviour changes: the switch changes only whether a managed body runs compiled or interpreted, and compiled bodies are the same IL (Mode=2 verifies them against EA's interpreter). No household / selected-Sim / unknown-scope exemption is needed; none of the warm code decides about Sims.

## 2. How the JIT admits a body today [verified, monojit.cpp]

- `IlpHook` (0xE643B0, the mint transform) -> `JitPostPass` -> `JitOne` on the method's **first transform = first call**. There is no hit counter: "compiled after N calls" does not exist (V-741-1).
- Admission: name suffix in the built-in tables (`JitListed`) **and** EA's exact IL SHA-256 (`JitHashKnown`), or the token-normalized hash (`JitNormKnown`, CoreModMatch).
- Refusals: FaultRecover ban, another thread (after the first JitTick only the sim thread compiles), ForceJIT, clauses without Wide, EA native body (+0x24), unknown hash, size limits, table / region full, HotReserve.

## 3. Design: no compile on the load screen

A warm body transformed while no world is up (world manager `[0x011ECBC4]` byte +0x41, the flag clouded.cpp already reads), before the first JitTick, or on another thread is **queued** (`JitCwQueue`, 2048 entries, dedupe, compaction), not compiled and not refused. `JitTick` drains it on the sim thread (`JitCwDrain`): only with a world up, only `CloudWarmDelayMs` after it came up (the clock resets when the world goes away), within `CloudWarmUs` per tick, at least one body a tick, under `g_jitCs` with JitPostPass's fault handling. The drained body compiles through `JitCwOne`, which keeps JitOne's guards (FaultRecover ban, dup, ForceJIT, +0x24) and skips `JitPreTransform` (no transform context; a callee not transformed yet stays a non-lazy site, V-741-2). In play on the sim thread a warm body compiles at its first call like a list row.

Load-screen compile time is 0 by construction and measured: `compile us: load screen L` adds every warm compile that ran with no world up; the queue forbids L > 0.

Why not a worker thread: JitCompile writes the method table, the code region and patches the body's words under `g_jitCs` while the sim thread may run the interpreter on them; the existing design patches only at tick boundaries (I-741-5). The drain keeps that rule.

## 4. Census (tools/jit-cloudwarm.ts)

`node tools/managed-callgraph.ts build --mods <dir with Ts3Fixes.dll>` then `node tools/jit-cloudwarm.ts census --index <cg>/index.json --mods <dir> --emit native/ts3native/monojit-cloudwarm.h --norm-tool native/ts3native/out/selftest.exe --csv docs/data/jit-cloudwarm.csv` (`--csv-all` for every path method; the committed CSV keeps warm + listed rows, names only). Rules read the ship `[MonoJit]` settings from ts3native.ini (Wide=1, LazyRetVt=1) and the tables in force.

Roots: every method of our clouding files (`Clouded*`, `Recloud*`, `UnloadDesim*`, `SliceQueue*`, `RabbitHole*`, `ComboRabbitHole*`: CloudedCore, CloudedRecloud, CloudedCensus, CloudedCatchUp, UnloadDesim, the rabbit-hole and careers gates, the PageInSliced callers) = 2364; EA roots (LotManager, Lot load / footprint / routing / portal methods, every OnStartup / OnCreation / OnLoad / PostLoad / OnWorldLoadFinished) = 1810. Closure: all our callees, EA to depth 2. **7473 path methods with IL** (2691 ours, 4782 EA), 557 without IL.

Today (CloudWarm=0): 26 EA bodies compile at first call (listed); every other path method runs interpreted.

| CloudWarm=1 verdict | Ours | EA |
|---|---|---|
| **warm (compiled: queued on the load screen, else first call)** | **778** | **450** |
| listed already (first call, unchanged) | 0 | 26 |
| interpreted: call-bound (longest run < 8 IL ops, < 4 ops per call split; I-741-3) | 1108 | 2362 |
| never: may yield (class Y; the YB tables decide) | 495 | 1341 |
| never: delegate Invoke (class D) | 295 | 167 |
| never: BCL body (the general list decides, docs/537) | 0 | 402 |
| never: EA native body (+0x24) | 0 | 33 |
| never: .cctor (runs once) | 14 | 1 |
| never: too many positions | 1 | 0 |

Ours by area (name match, approximate: most of ours live in the `Fixes` partial class): clouded core and helpers 149 warm of 400, re-cloud 25 / 78, rabbit hole + careers 79 / 413, sliced page-in 11 / 41, UnloadDesim 8 / 20, census 4 / 19, catch-up 3 / 9, other partial-class methods 499 / 1711.

**1228 warm rows**, 66316 IL instructions, 3308 call edges on the paths into them (today: 26 bodies, 2696 edges). Compile size bound 50675 KB (IL upper bound, largest body 671 KB); expected real size ~1.7 KB a body, ~2.1 MB (I-741-4).

## 5. Region budget

12288 KB region; the 2026-11-15 pass used 8926 KB for 5741 general bodies, ~3.3 MB free. CloudWarmKB=2048 / CloudWarmSlots=1536 are held for warm bodies; if the estimate is right the last ~5% of warm bodies are refused `CloudWarm KB used up` (counted, logged, stay interpreted). Decision for Rodney: CodeKB 14336 with CloudWarmKB 3072 if the first run shows that refusal.

**Decision (Rodney 12-09): budget raised for the CloudWarm arms**: `CodeKB=14336`, `CloudWarmKB=3072`, `CloudWarmSlots=1352` (1228 rows + 10%); arms without CloudWarm keep the 1208o `CodeKB=12288`. The switch defaults (CloudWarmKB 2048, CloudWarmSlots 1536) are unchanged; turning CloudWarm on means setting these three keys too. General bodies keep 14336 - 3072 = 11264 KB (was 12288) and 8192 - 1352 = 6840 slots: the 2026-11-15 pass needed 8926 KB / 5741 methods, so the default load fits; a heavy core-mod setup (kit k2: 8059 methods) would see `method table full (CloudWarm)` until warm bodies use their slots, a known limit (raise MaxMethods for such setups). Address space: **+2048 KB contiguous, reserved and committed** (one `VirtualAlloc(MEM_COMMIT | MEM_RESERVE)` in `JitAlloc`; the data part depends on MaxMethods only, unchanged); physical RAM only for pages written. Budget row in docs/66 §8. The queue reads both back: the docs/527 OK line `code region 14336 KB (CodeKB), 8192 methods (MaxMethods)` (12288 in the off arm) and the CloudWarm OK line `CloudWarmKB=3072 of the 14336 KB region, CloudWarmSlots=1352`.

Refresh after a managed change (Ts3Fixes rebuilt): `node tools/jit-cloudwarm.ts census --refresh --index <cg>/index.json --mods <dir> --emit native/ts3native/monojit-cloudwarm.h` gives the existing rows their new IL hashes and never adds one, so the slot budget above holds. Rows it cannot settle (method or signature gone, no longer admitted) are listed and keep the old hash, so they stay interpreted.

**Fold 1208p (12-09):** the CloudWarm arms also set `MaxMethods=9544` (decided; `CloudWarmSlots` stays under MaxMethods/4); queue `clouded-jit-warm-1209` reads it back on the `OK   mono jit (docs/527)` line (`9544 methods (MaxMethods)`), the no-CloudWarm arm keeps 8192.

## 6. Parked

- Forced pre-transform of every warm body at world load (compile before the first call): needs a transform context outside a transform; RE (P-741-6).
- Widening admission of call-bound bodies: only after a Mode=2 run shows the warm set clean.

## 7. Coverage and mutation (no game)

Selftest block in `native/ts3native/monojit-test.h` (CloudWarm), run alone with `selftest.exe --monojit`. Mutation runner `node tools/selftest/cloudwarm/covmut.ts [--only id,..] [--baseline]` builds a mutated selftest per decision side and runs `--monojit`.

**Mutation: 31 / 31 killed, 0 survived** (2026-12-09; one mutant per decision side; build output `build/selftest/cwcovmut/result.txt`):

| Area | Mutants (all killed) |
|---|---|
| JitOne | defer-off, defer-always (queue vs compile now), thread-refuse (a warm body from another thread is queued, not refused) |
| JitCwQueue | queue-dedupe, queue-compact, queue-full |
| JitCwDone | done-used, done-refused, done-split (drained vs first call), done-loadus (load-screen clock only with no world) |
| JitCompile | hold-kb, hold-kb-warm (a warm body is not held by its own reserve), hold-slots, warm-kb |
| JitCwKey / JitListed | key-dot, key-switch, listed |
| JitHashKnown / JitCwNormHit | hash-rows, norm-rows |
| JitCwDrain | drain-world, drain-reset, drain-delay, drain-empty |
| JitCwOne | one-ban, one-force, one-native, one-dup |
| JitCwInit | init-kbcap, init-slotcap, init-us, init-on |

Survivors met on the way and closed: hold-kb-warm (test added: free = the unused warm KB, a warm body still compiles), norm-rows (the loop moved into `JitCwNormHit` with a row pointer the selftest sets; size / sha / dot / off checks).

**Branch coverage (decision sides of the new code, counted by hand against the selftest): 49 of 54 sides run.** Not run, with reason:
- `JitNormKnown` gate `(!g_jitCoreMod && !g_jitCw)`: needs a loaded MonoImage (`JnImageBytes`); the row match behind it is covered through `JitCwNormHit`. Exact-hash rows (`JitHashKnown`) admit every warm body of the shipped Ts3Fixes build; the normalized path only matters after a Ts3Fixes rebuild.
- `JitCwDrain` with `g_jitDead`: the dead flag stops every JIT path; driving it in the selftest would compile fake queue entries.
- `JitCwOne` with a cleared method pointer (the method was freed): same guard as JitOne.
- `JitCwSetBuild` duplicate key: the generated table has none (census dedupes keys, asserted `2 * rows <= JIT_CW_SET`).
- `JitCwInit` "no rows built in": the build always has rows (static_assert on the table).

Load-screen compile: 0 by construction (queued when no world is up) and checked by the selftest (`g_jitCwLoadUs` after a queued body, done-loadus mutant) and in the queue (forbid `load screen [1-9]`).

## 8. Queue and first-run readiness

`tools/harness/queues/clouded-jit-warm-1209.json` (NOT RUN, not chained, `rewind: auto`, stopQueueOnFail). Base job = `p2gc-hhvisit-sv-1207` (Sunset Valley sliced page-in with a household visit; PASS on 1208o 12-09) with the 1208o ini and `ts3fixes.package.clouded-cost-1208o-sliced`, asi `ts3native.asi.clouded-jit-warm-1209`. Arms: `sv-cwarm-off-1209` (CloudWarm=0, no warm line may appear), `sv-cwarm-m1-1209` (CloudWarm=1, Mode=1), `sv-cwarm-m2-1209` (CloudWarm=1, Mode=2 VerifyEvery=4). Every base logRequire (settings lines, sliced page-in done / activated, hhvisit) and logForbid (household-touched, census differs) stays; plus the version, the CloudWarm OK line, `jitwarm: first tick`, `jitwarm: queue drained ... pending 0`, and forbids on load-screen compile > 0, queue full, general starvation (Mode=1), jit verify MISMATCH / fault / session kill, `FAIL mono jit`. scriptErrorsMax 0. regexCases on lines in the format the code prints. Dry-run + preflight ok (the forbidden-switch preflight from bugfix/arrive-hhdest-1209 is taken into tools/harness/queue.ts on this branch: harness change, merge between runs).

### 8.1 Static checks

- Default off: `CloudWarm=0` in ts3native.ini and in `JitCwInit` (absent key = 0); with 0 every new path returns at `g_jitCw` (key-switch mutant). Arm `sv-cwarm-off-1209` forbids the OK and `jitwarm:` lines.
- Household / selected-Sim / unknown scope: not applicable (no Sim decision; compiled = same IL, Mode=2 arm verifies).
- Read-backs: version `^ts3native 0\.36\.325-cwarm1209 `, the CloudWarm OK line with the exact defaults, the Mode line per arm; regexCases cover each with a real-format line and a near miss.
- Hook sites: **no new hook**. Reused: the JitTick call (existing Simulate hook), `IlpHook` 0xE643B0 (existing), world manager `[0x011ECBC4]` +0x41 (read only, same read as clouded.cpp `ClWhy` / `ClNhdSeen`). EA: `ApplyMonoJit` stays off on 1.69 by its PE-stamp gate, so no EA address is used.
- Preflight: `node tools/harness/queue.ts tools/harness/queues/clouded-jit-warm-1209.json --dry-run` = `preflight: ok`, 3 jobs ok (103 / 107 / 106 checks), with the forbidden-switch preflight of `bugfix/arrive-hhdest-1209` (eeb9abdc1, `tuningPinMiss`) taken into tools/harness/queue.ts.

### 8.2 Pre-mortem: how the first run could fail, and what closes it

| Way to fail | Closed by |
|---|---|
| Hollow: no warm body is ever transformed in the repro, so nothing is queued or compiled | `jitwarm: queue drained: compiled [1-9]... queued [1-9]` required; the warm set includes LotManager / Lot load and OnStartup bodies a world load transforms [inferred: census roots, not traced live]; with nothing queued no `queue drained` line prints and the job FAILs (no silent pass) |
| Drain never runs (world flag never set, delay never reached) | `queue drained ... pending 0` required; the repro runs many minutes past the 3 s delay; the flag is the one clouded.cpp reads in live runs |
| Load screen longer | compile only with a world up (code + selftest), `load screen [1-9]` forbidden |
| Region / table starvation of general bodies | reserve is the warm part only; `code region full (CloudWarm)` / `method table full (CloudWarm)` forbidden in the Mode=1 arm |
| Warm KB too small | budget raised to 3072 KB (§5); remaining refusals counted, logged, bodies stay interpreted: not a FAIL |
| Wrong budget applied (ini key ignored, base ini wins) | the region size and CloudWarm KB / slots are read back per arm from the two OK lines |
| Wrong compile (bad code) | Mode=2 VerifyEvery=4 arm: MISMATCH / fault / session kill forbidden; FaultRecover still bans a faulting body |
| Census changes (clouding result differs) | the base job's census / sliced / household-touched lines stay required / forbidden |
| Version / pin drift | version regex required, asi pinned by name and registered with sha256 in builds.json; ini + fixes are the 1208o pins of a job that passed on 1208o |
| Switch combo: CloudWarm with Mode=0 or JIT off | `JitCwInit` runs only inside `ApplyMonoJit` (JIT on); the OK line is required in both on arms |
| Queue full on a big save | 2048 entries; `CloudWarm queue full` forbidden |
| Script errors | scriptErrorsMax 0 |
