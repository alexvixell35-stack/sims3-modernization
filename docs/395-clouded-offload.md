# 395. Clouded offload: clouding file work off the sim thread

Status: built 2026-12-09 (`feature/clouded-offload-1209`, ts3native 0.36.324-coff1209, ic version 10; folded in 1208p as ic version 11, ts3native 0.36.326-cc1208p), not run. Default OFF
(`[Clouded] Offload=0`). Ledger docs/51 §738-740. Correctness queue `tools/harness/queues/clouded-offload-1209.json` (not chained).

Goal (Rodney 12-09, PLAN Goal, docs/23 #17): move every piece of clouding work that can safely leave the sim thread to another
core. Judged by counts (calls / bytes per page-in that the sim thread no longer does), never by timing runs (12-08 rule).

## 1. Safety map

Rule for every candidate: nothing off the sim thread may call EA engine code or touch a managed game object. EA's Boehm GC has no
allocation lock and scans only the collecting thread's stack [verified docs/120 §1.1], so any managed work off thread is unsafe.

| # | Candidate | Off thread? | Inputs that need a snapshot | Thread risks | Basis |
|---|---|---|---|---|---|
| 1 | Census / id compares (ClassCensus, IdDiff, ObjDiff, IdentityDiff, CiCompare) | NO | - | managed objects, managed allocation; they feed synchronous page-in / re-cloud decisions | [verified] docs/120 §1.1; source read |
| 2a | Manifest / ledger / defer list / census dump / RecSkip index / pick writes: the disk flush | YES (built) | the bytes are already in the file; verify copies them | a rewrite of the same path while the flush holds it (MoveFileEx REPLACE fails): `CoBeforeRewrite` drains first | [verified] pure Win32 in ClWriteAll |
| 2b | Same writes: formatting the rows | NO | - | reads EA memory (`ClLotObjects`) | [verified] clouded.cpp |
| 2c | Save-load `.nhd` snapshot copy (`ClSnapTake`) | YES (built) | source size + mtime pin (taken on the sim thread) | the save rewrites the .nhd: `ClSavePre` drains; deferred page-in reads the copy: drains while a copy runs | [verified] file-only |
| 2d | Manifest check at page-in (`ClPageCheck`: header, CRC of the page) | YES (built) | gen, guid, world hash, link stamp; both files' size + mtime before and after the read | page rewritten after the check: stat mismatch = miss, the sim thread checks as before; same lot posted twice: one pending per lot | [verified] pages are written once per generation (new gen = new name) |
| 2e | Page prune (`ClPrunePages`) | YES (built) | the live rows (copied into the job) | a page-out's next generation picks names from the folder: `ClOutBeginImpl` drains a pending prune first | [verified] ClPruneRun reads only the folder + rows |
| 2f | Page-out rename + header | flush only | - | the rename / header result decides the page-out (failure = data loss), so they stay synchronous with unchanged error semantics | [verified] |
| 3 | Prefetch of the next lot's package resources (travel window) | OS file cache only (built) | the paged row (id, gen) | EA's `GetResource` (0x4B0480) holds the global lock 0xFB2CD0 over ReadFile, decompress and factory, no mmap [verified docs/08 §2.2]: calling EA streaming off thread is out. Reading our page file on the worker (the check, 2d) warms the OS cache for EA's own later read. | [verified] docs/08; gain [inferred] I-740-1 |
| 4 | Catch-up prep (CxRun, CxRecloud, alarm carry, season replay) | NO | - | managed (alarms, Sims, seasons) | [verified] docs/120 |
| 5a | Holder checks, preload ring scans, far-Sim distance scans | NO | - | managed objects | [verified] |
| 5b | `ClNextGenIn` folder scan (page-out) | stays | - | runs once per page-out, its answer is needed right away; a drained prune keeps it exact | decision |
| 5c | CRC32 bit loop | stays, now table driven | - | exact same values (selftest: table = bit loop, 0xCBF43926) | [verified] selftest |

## 2. Design (native/ts3native/clouded-offload.inl)

- One FIFO worker thread (`CoMain`, 256 KB reserved stack), the SaveWrite FlushMain pattern. Jobs: `CO_FLUSH`, `CO_SNAP`, `CO_PRUNE`,
  `CO_CHECK`. The worker touches only Win32 file APIs, its own job struct and the CRC table. Every job is run under `__try`; a fault
  marks the job (ok = -99), counts it, and the sim-thread path runs for it.
- Hand-off: the queue and the done list are under one critical section; everything else (verdict cache, pending lists, stats,
  `g_clSnap`) is changed only on the sim thread when `CoPoll` / `CoDrain` applies done jobs. `g_coSnapLeft` / `g_coPruneLeft` are
  interlocked counters the drain points read.
- Drain points (sim thread waits for the worker, logs only waits > 50 ms, 120 s ceiling then `cloudoff: drain timeout`): world open,
  world quit (`CoQuit` then clears the verdict cache), native save, page-out with a prune pending, deferred page-in with a snapshot
  copy pending, paged page-in whose page has a flush or a check pending (EA's share mode for the page open is not known
  [inferred I-738-1], so no worker handle meets it), a rewrite of a path whose flush is pending, a snapshot drop with a copy pending,
  flush lists full (CL_MAX).
- Share modes: worker opens share read, write and delete; with the worker running `ClReadAll` shares write + delete too.
- Exit: a job cut by ExitProcess loses nothing (a flush is in the OS cache, prune orphans go at the next save, a check is a cache,
  the snapshot is removed at quit). The ledger write stays synchronous.
- Durability: without `MOVEFILE_WRITE_THROUGH` and with the flush later, only a power loss in that window can lose a write
  [inferred I-739-1].
- Check reuse (`CoCheckTake`): the page-in uses the worker's verdict only for the exact inputs (gen, guid, world, stamp) and when
  both files' size and mtime equal the ones the worker read before and after; anything else is a miss and the sim thread reads
  and checks as before. Verify runs both and compares the verdict strings.
- Prefetch: icall `CloudedNative.Prefetch(lo, hi)` (ic version 11 since the 1208p fold, 10 = careers CallerFrames; stub -1): posts a check of a paged, not save-load-deferred
  row. ts3fixes' preload scan (`PlScan`) calls it for every candidate lot before its capped loop; -1 latches it off for the session.

## 3. Switches (ts3native.ini [Clouded], all default 0 / off)

| Key | Default | Meaning |
|---|---|---|
| `Offload` | 0 | worker on |
| `OffloadFlush` / `OffloadSnap` / `OffloadPrune` / `OffloadCheck` / `OffloadPrefetch` | 1 under Offload=1 | single parts |
| `OffloadVerify` | 0 | diagnostic: compute every result the sim-thread way too, log `cloudoff verify ok|diff` |
| `OffloadReadPool` | 0 | 1-4 read threads for the page checks (§8), started with the worker |
| `OffloadReadPage` | 0 | the part that sends page checks to the read pool |
| `OffloadReadEa` | 0 | not built: logs SKIP (no EA resource range source, §8.2) |

Read-back: `OK   clouded: offload Offload=1 flush=1 snap=1 prune=1 check=1 prefetch=1 verify=1: one worker thread (docs/395)`
(`SKIP ...: worker thread not created` when CreateThread fails; then everything runs on the sim thread).

Household rule: not applicable (file I/O of the clouding store, no Sim state). Results equal the sim-thread path by construction
(same functions) and by verify.

## 4. Counts (the metric)

`cloudoff summary <when> flushes= fail= snaps= fail= snap-bytes= prunes= pruned= checks= stale= check-bytes= hits= misses= prefetch=
worker-us= waits= wait-us= verify ok= diff= skip= faults=` at the first 8 page-ins then every 16th, at each save and at world quit.
Off the sim thread per page-out: 1 FlushFileBuffers per written file (page, header, manifest, defer list) and the prune scan; per
page-in with a hit: the header + page read and CRC (`check-bytes`); per save load: the whole .nhd copy (`snap-bytes`).

## 5. Tests

- `native/ts3native/clouded-offload-test.h` (`selftest.exe --clouded`): CRC table = bit loop; each job kind off thread = on thread
  (flush verify equal / differs / skipped, empty write, missing file; snapshot pin cases, copy failure, CRC verify; check verdict
  per input, huge page > 16 MB, empty page; prune run = dry run, live rows kept, broken manifest keeps all); real worker FIFO order,
  40 rewrites of one path in flight, check dedupe, prefetch counter, concurrent page-in right after its prefetch (held, then a hit),
  new generation never served an old verdict, flush of a file removed before the worker ran (page-out abort), snapshot take /
  drop while copying, world quit and save with work in flight (all drained, caches empty), list limits (CL_MAX), worker fault
  caught, ini read-back of every key, the Prefetch icall's answers, log cadence.
- Coverage (clang `-fprofile-instr-generate`, `selftest --clouded`, 2026-12-09): see §6. Mutation: `tools/mutate-clouding-native.ts
  --only clouded-offload` (§6).

## 6. Quality before the first live run

Coverage, mutation and the first-run readiness list. Queue preflight (`queue.ts --dry-run`): ok; one WARN (the check verify regex matches the word `good` through a %s value, intended); forbidden-switch check (logForbid `settings on: kX` vs the pinned tuning): 0 on.

### 6.1 Coverage

clang-cl `-fprofile-instr-generate -fcoverage-mapping` build of `selftest.cpp`, `selftest-cov.exe --clouded`, llvm-cov export
(VS 2022 bundled LLVM; no install needed). Mutation (§6.2) ran on the code before the §6.5 per-kind cadence change:

| Unit | Lines | Branch sides | Functions |
|---|---|---|---|
| `clouded-offload.inl` (with §7 counters and the §8 read pool) | 451/457 (98.7%) | 405/490 (82.7%) | 42/42 |
| changed `clouded.cpp` functions (ClWriteAll, ClPruneRun, ClPrunePages, ClSnapTake, ClSnapApply, ClSnapDrop, ClIcPrefetch, ClCrc32, CoNameHash) | - | 94/128 (73%, most of the misses are pre-existing ClSnapTake / ClWriteAll I/O failure branches) | 8/9 (ClPrunePages: the 2-line sync/offload switch, both callees covered) |

Lines not covered: the out-of-memory flush fallback in `CoPostFlush` (4 lines, `calloc` failure) and `CoRunGuarded`'s `__except` body (2 lines): clang's counters do not count SEH handler entry; the MSVC selftest
asserts the path (`CoRunGuarded == 1`, `ok == -99`, `faults == 1`). The 57 branch sides not taken, by class (counts approximate, read off the llvm-cov branch list): allocation failure
(`CoNew` / `malloc` NULL: 9), Win32 failure that cannot be made on demand (`CreateEvent` / `CreateThread` / `ReadFile` /
`FlushFileBuffers` mid-call: 10), a file changed by another process between the worker's before and after stat (the stale
verdict path, 12: the stale result is a miss, the sync path runs), log caps past 8 / 16 / 64 lines (6), the 120 s drain timeout and
a drain wait over 50 ms (2), and `&&`-chain short-circuit sides whose earlier condition always decides (18).

### 6.2 Mutation

`node tools/mutate-clouding-native.ts --tree <worktree> --only clouded-offload --n 24` (seed 777, `selftest.exe --clouded`):
first pass 16/24 killed; the 5 log-only survivors (drain timeout test, page-in summary cadence, flush-fail cap, verify line
cadence) and the check-off short circuit were then killed by a log tap in the selftest (`TcoTap` counts the lines) and a
check-off test: second pass **21/24 killed**. The 3 survivors are equivalent or unreachable in a test:

| Line | Mutant | Why it survives |
|---|---|---|
| `CoRunCheck`: `DWORD hn = 0, pn = 0;` | off-by-one initial value | out parameters, always written by `ClReadAll` before use (equivalent) |
| `CoPostCheckAt`: `if (!j) return false;` | return value | `CoNew` returns NULL only when `calloc` fails (not forced in a test) |
| `CoStart`: `g_coWake && g_coIdle ? CreateThread(...)` | `&&` to `\|\|` | both events are created together; only a `CreateEventW` failure tells them apart |

### 6.3 First-run readiness (pre-mortem)

| Way the first run could fail | Closed by |
|---|---|
| Rename over a file the worker flushes (MoveFileEx REPLACE fails, a write lost) | `CoBeforeRewrite` drains for that path; selftest 40 rewrites in flight |
| EA opens a page while the worker holds it (share conflict, page-in fails) | paged page-in drains a pending flush / check of that lot (`CoPageReady`); worker opens share all |
| Deadlock with PkgLock or EA locks | the worker takes no EA lock and calls no EA code; its only lock is its own CS, never held across I/O or a wait; drains wait on the idle event with no lock held |
| Drain hang | 120 s ceiling, `cloudoff: drain timeout` in logForbid; a page-in or page-out is then refused (-8) and tried again, without another wait until the worker was idle |
| Stale verdict served | exact inputs + before/after stat of both files; new gen = new file name; selftest |
| Snapshot of a .nhd the save rewrites | `ClSavePre` drains; pin by size + mtime |
| Prune racing a page-out's new generation | `ClOutBeginImpl` drains a pending prune |
| Worker fault | `__try`, sim-thread path runs, `cloudoff: worker fault` in logForbid |
| Missing read-back / wrong build | queue logRequire: version `0.36.324-coff1209`, the `OK   clouded: offload ...` line, `cloudoff verify ok kind=write`, summary with flushes > 0 |
| Hollow repro (offload never exercised) | logRequire per job: check hits + prefetch > 0 (preload ring), snapshot `(worker)` + snaps > 0 (save load) |
| Wrong package pin | fixes packages built with the 1208o variant tunings (0 tuning keys differ), registered; queue.ts preflight incl. the forbidden-switch check |
| Regex mismatch on real lines | regexCases built from the exact format strings (selftest `CoSummary` / `CoVerLine` lines) |
| Save change | none: no mod data in saves; the store files are the same bytes as before |

### 6.4 Thread-safety audit (every function the worker reaches) [verified, source read 2026-12-09]

| Function | Touches | Verdict |
|---|---|---|
| `CoMain`, `CoRunGuarded`, `CoRun` | queue / done list under `g_coCs` (never held across I/O), `g_coWake` / `g_coIdle`, interlocked `g_coSnapLeft` / `g_coPruneLeft`, `g_coVerify` (set before `CoStart`, read only) | safe |
| `CoRunFlush`, `CoRunSnap`, `CoRunCheck`, `CoCrcFile`, `CoCrcStep` | the job struct (owned by the worker until it is on the done list), Win32 file calls, const CRC table | safe |
| `ClReadAll`, `ClStat`, `ClPageCheck`, `ClCrc32`, `ClPruneRun`, `ClParse`, `ClParseList`, `ClNameTicks`, `ClPageName` | locals and arguments only (`ClPruneRun`'s `src` buffer made local for this); `ClReadAll` reads `g_coThread` (set once) | safe |
| `ClUs` | lazy static frequency: first read forced on the sim thread in `CoStart` (and idempotent anyway) | safe |
| `Log` | one `WriteFile` per line; `g_logTap` (AdaptDiag) takes its own critical section; other ts3native worker threads log the same way | safe |
| `malloc` / `free` | static CRT heap (/MT, thread safe); never the Mono / Boehm heap | safe |
| EA engine, Mono, managed objects | none reached (no `Readable` / `CL_RD` / mono_* in any worker function) | - |

### 6.5 Rule review findings (ts3-rule-reviewer, 2026-12-09) and what was done

| Finding | Done |
|---|---|
| MAJOR: the verify-line cadence was shared by all kinds, so many `kind=write` lines could hide the first `kind=snap` / `kind=check` line the queue requires | cadence now per kind (`g_coVerK`); selftest: a snap line is logged while write is past its first 8 |
| version regex unescaped dots, regexCase not the real line format | `^ts3native 0\.36\.324-coff1209 `, cases from the real `ts3native <ver> <date> <time>` line, the 1208o version case dropped |
| no memory for a flush job: the flush was dropped | flushes on the sim thread then (as before the offload) |
| a second snapshot request while a copy runs returns silently | intended: one copy at a time, the running copy sets the snapshot |
| after the 120 s drain ceiling the step goes on while the worker may still hold a file | kept: a hang is worse; the timeout line is in logForbid, so such a run FAILs and is triaged |

## 7. Real saving or moved waits (Rodney 12-09, moved-waits rule)

### 7.1 Counters (built)

- `cloudoff saved <when> kind=flush|snap|prune|check n= ms= sim-n= sim-ms=`: the worker's own time for the calls the sim thread made
  before (verify work excluded: the flush's `CreateFile` + `FlushFileBuffers`, the snapshot's stat + copy, the prune run, the
  check's read + CRC). A check counts only when its verdict served a page-in that did not wait for it. `sim-ms` (verify mode only):
  the sim thread's own time for the same calls, where verify runs both (check: the page-in's read + check; prune: the dry run, i.e.
  the scan without the deletes). Flush and snapshot have no sim-thread twin in verify (running the flush twice would be the cost
  removed), so their `ms` is the worker's time for the identical calls.
- `cloudoff waits <when> kind=pagein|rewrite|pageout|open|quit|save|snapdrop|other n= ms= max=`: every drain that found the worker
  busy (= a result needed now: moved, not saved), with total and max wait.
- `cloudoff net saved_ms=X waited_ms=Y net_ms=max(X-Y,0) when=.. verdict=saving|moved-waits`: `saving` when Y < X/4. With
  `OffloadVerify=1` the worker also does the read-backs, so Y is an upper bound (the line says so).
- Lines at every summary (first 8 page-ins, then every 16th; each save; world quit).
- Queue: the net line and a flush `saved` line are required (hard); the verdict word is the soft check (queue.ts has no soft key:
  read it in the log or the verdict, never failed on).

### 7.2 Static estimate: how often the next sim-thread step needs the result at once [inferred, I-740-2]

| Moved item | Posted | Next step that needs it | Forced drain (moved) when | Estimate |
|---|---|---|---|---|
| flush (manifest, defer list, census, ledger tail, page + header) | every clouded write | a rewrite of the same path; a paged page-in of a lot whose page flush is pending; save / quit | the same file is rewritten within one flush (~1-30 ms on SSD) or a lot is paged in right after its page-out | saved: writes come per page-out / page-in / save, seconds apart; the only sync-needed case is a burst of rewrites of one manifest |
| snapshot (.nhd copy) | defer match during a save load | the first deferred page-in | that page-in comes before the copy ends (~50-200 ms for a 50 MB .nhd) | at risk: the job's `waits kind=pagein` shows it; the copy runs while the world finishes loading, so most of it is saved |
| prune | each save | the next page-out (`ClNextGenIn`) or save | a page-out within the prune time right after a save | saved (minutes apart in play) |
| check, world open | every paged row at world open | that lot's page-in | must-load page-ins in the first seconds after load | mostly saved; the first must-load lots are late |
| check, page-out | after each page-out | the next page-in of that lot | an immediate re-page-in (camera back) | saved |
| check, prefetch (preload ring) | at the ring's scan, now before its page-in requests | the requested page-in (a later frame) | the page read + CRC takes longer than the gap to the page-in | mostly saved for ring lots (the request is served frames later; a page is 0.1-5 MB, ms to read); lots that only wait on the cap are saved fully; a repeated scan never re-reads a cached generation |

Verdict of the estimate: a real saving for flush, prune and checks (their results are not needed for seconds), a possible moved
wait only for the snapshot at the first deferred page-in and for must-load lots right after a load. The counters above decide it on
the run; no timing A/B (12-08 rule).

## 8. Read pool: several reads in flight (`[Clouded] OffloadReadPool=N`, Rodney 12-09)

### 8.1 Built

- `OffloadReadPool=N` (default 0; 1-4 threads, started with the worker) and the part `OffloadReadPage=1` (default 0): page check jobs
  (world open, page-out, every prefetch) go to N pool threads instead of the FIFO worker, so the SSD sees a queue depth up to N.
  Flush, snapshot and prune stay FIFO (their order matters). Each pool thread runs at `THREAD_MODE_BACKGROUND_BEGIN` (background I/O
  priority), so EA's own reads at normal priority go first.
- Memory (32-bit): a job reads into memory only up to 8 MB (header + page) and all pool jobs together up to 24 MB (interlocked
  budget); over either cap it streams the page through a 64 KB buffer (cache warm only, no verdict; the page-in then checks it
  itself from a warm cache). No buffer is kept for the page-in: the verdict is what it consumes (cache-only mode for the bytes).
- Prediction storm / miss: one pending check per lot, a cached verdict per generation is never re-read, a prefetch older than 60 s
  when a thread takes it is dropped (the prediction missed), a world quit drops every job not yet running.
- Counters: `cloudoff readpool <when> threads= issued= bytes= warm= dropped= hit= late= miss= saved_ms=`. A hit is a verdict that
  finished before the page-in asked; a check still running when the page-in asks makes it wait (`late`, under `waits kind=pagein`,
  no saving); `miss` = no verdict (not predicted, over the cap, or stale).
- Read-back: `OK   clouded: offload read pool OffloadReadPool=N page=1: N thread(s), background I/O priority, job cap 8 MB, in
  flight cap 24 MB, prediction ttl 60 s`.
- Predictions that feed it: the preload ring scan (travel-window ETA `why=dest`, near the household `why=hh`, camera), every paged row
  at world open, every page-out. Not fed: far-Sim go-live (no page-in of its own on this branch) and save-load deferred lots (they
  read the .nhd snapshot, not a page file).

### 8.2 EA package ranges: not built (no range source)

`OffloadReadEa=1` logs `SKIP ... no EA resource range source` and does nothing. Warming the EA `.package` byte ranges a lot's
resources come from needs the list of those resources per lot, and we record none: the page holds the lot's script objects, not
the meshes / textures / catalog resources EA streams for them, and the package index lane is parked. Guessing whole files is ruled
out. A source would be: record the (package, offset, size) of every `GetResource` 0x4B0480 hit while a lot is being paged in
(read-only detour, sim thread) into the lot's page header, then the pool reads those ranges at background priority before the next
page-in. Decision for Rodney: build that recorder (it is a new detour on EA's resource path) or keep the pool to our page files.

### 8.3 Static estimate of the hit rate [inferred, I-740-3]

The ring requests a lot when the household or camera is ~250 m or more away and moving (job `clouded-preload-ring-sv` requires
`hh-m >= 250`); a Sim walks ~1-3 m/s and a car is faster, so a prediction is known seconds to tens of seconds before the page-in.
A page is 0.1-5 MB: a read + CRC is a few ms on an SSD, even at background priority, unless EA streams heavily at that moment.
So for predicted lots nearly every check finishes first (hit); misses are the unpredicted page-ins (must-load right after load,
teleports, camera jumps) and pages over 8 MB. Cache-only is enough for our page file: the page-in consumes the verdict and does
not read the page at all on a hit. For EA's resources cache-only is the only safe mode anyway (EA reads them itself under its lock),
which is why §8.2 needs a range list, not a buffer.

### 8.4 Pre-mortem (read pool)

| Risk | Closed by |
|---|---|
| 32-bit address space | 8 MB per job, 24 MB in flight, 64 KB streaming buffer, 256 KB stack reservation per thread |
| disk contention with EA streaming | background I/O priority on every pool thread; reads only of predicted pages |
| prediction storm (camera sweeps) | one pending check per lot, verdict cache per generation, 60 s staleness drop, CL_MAX pending cap |
| a pool check still running at the page-in | the page-in waits for it (`late`): same result, never a stale verdict |
| world quit with reads queued | the quit drain drops every job not yet running (epoch) |
| pool threads not started (ReadPage off at the first start) | `CoPoolOn` needs running threads; checks stay on the FIFO worker |
| thread safety | pool threads run `CoRunCheck` / `CoStream` (locals, Win32 file calls, const CRC table), queue and done list under `g_coCs`, the byte budget interlocked; no EA, Mono or managed call |

### 8.5 Mutation after §7 / §8 (2026-12-09)

`--only clouded-offload --n 30`: 21/30 killed (1 invalid). Survivors: initial values of out parameters (`s0..ct`, `na/nb`, `n`:
equivalent); `c.max` `>` vs `>=` (equivalent); the drain-timeout `||` (timeout not forceable in a test); open for the next agent:
the exact cap boundaries (`hs + ps <= CO_POOL_JOB`, the in-flight `<= CO_POOL_BYTES`, `CoPostFlush`'s `>= CL_MAX` drain: a test
must stop exactly at N == CL_MAX and assert no write past the list) and `CoVerHas` starting at index 1 (a test with the cached
verdict in slot 0).

## 9. A failed read is no verdict (2026-12-28, branch `bugfix/offload-read-error-1228`)

Bug [verified, read in code, not reproduced]: `CoRunCheck` dropped `ClReadAll`'s error. A locked file or short read gave "header
missing" or "length or crc differ", the stat still worked, so the verdict was cached and the page-in refused (-4) until the files
changed or the world was quit. Fix: on a read error `r[5]=0`, so `CoApply` caches nothing (counted in `checkStale`) and the page-in
reads on the sim thread. Files over `ClReadAll`'s 16 MB keep their verdict (never read, same answer on every try). `OffloadReadPool`
runs the same `CoRunCheck`; its over-cap warm-up path already gives no verdict.

Static review: `r[5]` has one reader (`CoApply`); `CoCheckTake` and `CoVerHas` see only the cache. A sim-thread read that fails
too refuses that one page-in and caches nothing. `j->why` of a check reaches nothing else (checks set no `apply`).

Pre-mortem: (1) a file locked for long: the preload scan posts the check again, at most once per scan (1 s) and lot, on the worker,
one in flight per lot; not per frame. (2) malloc failure reports `ERROR_READ_FAULT`: also no verdict, wanted. (3) a damaged page is
read whole, so it is still refused and cached (tested).

Tests (`selftest.exe --clouded`): header locked and page locked give no verdict, the next check accepts; wrong checksum refused and
kept. Without the fix the locked-header assert fails. NOT RUN in game.
