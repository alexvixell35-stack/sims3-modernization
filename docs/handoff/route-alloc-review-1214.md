# Route workers and EA's allocator lock: review for issue #1093 (2026-12-14, AW23, read only)

Base `test/clouded-save-fix-steam-1214` 8974e549c. Static review of `native/ts3native` only; no game run, no binary at hand
(no `game-copy/`), so every EA-side address below comes from the docs named next to it, not from a new disassembly.
Marks: [verified in code] = read in this repo at the file:line given; [verified in docs] = a `[verified]` row of the cited doc;
[inferred] = not checked here.

## 1. The capture, read against what the repo knows

- The 18 waiters return to `0x4E69E5`, inside `GeneralAllocator_Malloc 0x4E69D0`'s `EnterCriticalSection` stretch
  (`0x4E69D4`-`0x4E6A05`, docs/130 §4 row I-130-7) [verified in docs]. They wait for **an** allocator critical section;
  which heap object (the main heap `[0x11CB864]`, the script heap `[0x11D4BC8]`, the audio heap) is not in the capture.
- The worker's frames: `0x4E69FA` is the return address of Malloc's call to `MallocCore 0x4E5E40` (docs/15 §Alloc:
  "lock, core, unlock"), so the worker is past `EnterCriticalSection` and holds that heap's lock [inferred: same heap as the
  waiters' not shown]. `0x4E5F3A` lies in `MallocCore` right before the large-bin / unsorted scan loop `LAB_004e5f41`
  (docs/20 row 2) and `0x4E59F4` lies in `malloc_consolidate 0x4E5960` (docs/15: "any request >= 512 bytes while fastbins hold
  chunks runs malloc_consolidate"). So the worker is inside a fastbin consolidation called from a >= 512-byte Malloc
  [inferred from the addresses only; the call at `0x4E5F35` and what `0x4E59EF` calls are not disassembled here].
- A fastbin walk that never ends is what a fastbin cycle leaves: the same chunk freed twice with no free in between
  (`A->fd = A`), or a write into a freed fastbin chunk's first word (its `fd`) [inferred: dlmalloc behaviour, EA's
  allocator is dlmalloc-style per docs/20]. The corrupting free or write can have happened on **any** thread, any time
  before; the worker is only the thread whose >= 512-byte request found the bin.
- Not a lock-order deadlock on what the capture shows: the worker has no wait frame, so it waits for nothing and there is
  no cycle. `tools/model/p5-lock-model.ts` (docs/154) models `+0x918`, the lend windows, drains and RefcountGuard; it has
  no allocator lock, and adding one would only reproduce "worker holds A and runs" (no deadlock). The model is left as is.
  Section 4 names the one lock-order shape that would need a new actor.

## 2. Worker-side code of ours that allocates or frees through EA's allocator

Method: grep of every EA allocator entry (`0x4E69D0` Malloc, `0x4E6A20` Memalign, `0x4E6A70` Realloc, `0x4E5920` Free,
`0x4E3F90` EA_AllocTagged, `0x4E3F70` EA_Free, `0x4E5E40`, `0x4E51B0`, eglib `0xD70A10` / `0xD70A60`) and of the EA vector /
refcount helpers (`0x572400`, `0xAAC090`, `0xEC4FC0`, `0x9158AB`, `0x662DF0`) in `native/ts3native`, then the thread of
each call site. Our own heap is the static CRT (`build.cmd` builds `/MT`), not EA's [verified in code].

| Site | Thread | In the release ini (`native/ts3native/ts3native.ini`) |
|---|---|---|
| `ts3native.cpp:5138` `CallIc` -> the whole EA route IC (`ts3native.cpp:4523`, `4511`) | worker, under the job's `+0x918` | on (`[RouteAsync] Enabled=1 Mode=1`). All of EA's planner allocations and frees run here, each under EA's own allocator lock: the worker's only EA heap traffic in the release set |
| `replay.cpp:302`, `309`, `518`, `536-537`, `551`, `560`, `575-576`, `711` (`g_rpNew` / `g_rpDel`) | replay consumer thread / sim at cut | off: `[RouteSnap] Lots=none`, `Mode=0` (capture: "replay consumer 0") |
| `p4clone.cpp:533`, `743-745` (`g_rpNew`, `g_pcGameFree`) | worker clone run | off: `[RouteSnap] Mode=0` |
| `connro.cpp:176` (`g_cnNew`) | sim, read-only clone | off: `[ConnRoomsRO] Enabled=0` |
| `steerro.cpp:809-810` (`0xAAC090` + `EA_Free` of a shadow query vector) | sim, shadow only | off: `[SteerRO] Shadow=0` |
| `rtoro.cpp:576` (`EA_Free` of a range-query vector) | sim (owner), its own local vector | on; same thread allocates and frees: no cross-thread block |
| `gvhits.cpp` (`0x572400` / `0xAAC090`) | sim | off: `[GoalValidRO] Hits=0` |
| `routephases.cpp:69-70` (stubs on EA_AllocTagged / EA_Free) | worker, count only | off: `[RouteJobPhases] Enabled=0` |
| `alloc.cpp:21`, `allocsites.cpp:40`, `uafcheck.cpp:359` (detours on the entries) | any | off: `[Alloc] Enabled=0`, `[MemDiag] Enabled=0`, `[UafCheck] Enabled=0` |

Result [verified in code]: in the release set no code of ours calls EA's allocator on the route worker; the worker's EA heap
use is EA's own route IC. A double free or write-after-free that RouteAsync adds therefore comes from EA code running on
the worker **beside** EA code on another thread (shared blocks, plain refcounts), not from an allocation of ours.

## 3. Double-free and write-after-free candidates, by likelihood

1. **Footprint refcount lost update (`[fp+4]`, plain read-modify-write on both threads)** [verified in docs: docs/177 §4,
   §7.1, every site listed there]. A lost +1 deletes a footprint early (its chunk goes back to a bin while still referenced);
   the second release then frees it again or writes into it: exactly the fastbin cycle above. Closed by
   `[RouteAsync] RefcountGuard=1` for the 12 listed sim callers (`rcguard.cpp:1-25`, on in release) and H2 / H2Ic for the
   locomotion pass and the 7 script ICs (on). Open edges [verified in code unless marked]:
   - callers outside the table pass through (`rcguard.cpp:22-23`, counter `rcPass[1]`);
   - frames an exception unwound release their level at the next `RcStale` (`rcguard.cpp:56-60`, `rcDropped[1]`);
   - the H2 watchdog lets a held start go after 250 ms (`ts3native.cpp:4807`, `g0wWatchdog`), reopening the IC window
     (docs/177 §6 "Limits");
   - quadtree insert / remove / flush `[r+4]` sites (20+) are classified only as "always under `+0x918`" [inferred, docs/177
     §7.1 last row].
   Most likely cause class; needs the counters below to say which edge.
2. **Worker quadtree reads outside `g_qtCs` while another thread mutates the tree** [verified in code: `rtsites.cpp:196-204`
   fallback "its consumer's later reads do not" run under the lock; mutators take `g_qtCs` only when a job runs at their
   entry, `rtsites.cpp:205-214`]. A worker that takes a footprint pointer from a leaf after the lock and bumps `[fp+4]` on an
   entry a mutator just freed writes into a freed chunk [inferred]. Counters `vfRtQtBare` (must be 0) and
   `vfRtQtWriteInJob` (`ts3native.cpp:1033-1034`) tell whether this window was ever open in the run.
3. **TailUnlock window (passes 16-19 run on the worker with `+0x918` lent to the sim)** [verified in code:
   `tailunlock.cpp:1-18`, on in release]. The proof that the passes touch no guarded state is "166 functions to 8 hops,
   direct calls" (docs/150 §11.1); virtual calls inside the portal passes `0x64D5B0` / `0x64A690` are not in that closure,
   and the file itself says the tripwire covers acquires and framed sites only [verified in code, `tailunlock.cpp:16-17`].
   A refcount or vector write reached through a virtual call there would race the sim's steering under the lent lock
   [inferred]. Counters `tuTrip[]` (`ts3native.cpp:1940`) and the window count.
4. **Sliced page-in leaves a half-loaded lot while jobs run** (reporter's build is a clouding preview;
   `[Clouded] SlicedPageIn=1` here). EA's lot load `0xC70320` runs on a fiber and yields between slices
   (`clouded-sliced.inl:1-16`); no clouded file reads `rtBusy`, `g_rgOffSimOpen` or `g_async` [verified in code, grep of
   `clouded*`], so a job can start between two slices of one lot's load and read its routing state half built. Also the
   routing frame stacks `t_rg` / `t_rc` are thread-local and keyed by stack address (`rcguard.cpp:58-59`), and a fiber has
   another stack: a kept refcount level taken on one stack can look stale on the other and be released early [inferred;
   only if a guarded caller runs on the fiber]. This is AW21's open question (page-in against a route worker), not proven.
5. **Destroy inside a job callback runs without waiting** (`rtsites.cpp:80`, `227-229`, counter `vfRtDestroyInInvoke`)
   [verified in code]. The object goes while the worker sits in Proxy; in vanilla the same destroy is nested in the planner
   on one thread, so the order is the same [inferred]. Low, listed for completeness.
6. **Allocator lock owned by a suspended worker** (a sampler that never resumed). Every `SuspendThread` of ours
   (`f5watch.cpp:254`, `stallwatch.cpp:52`, `252`, `modtime.cpp:326`, `monojit.cpp:2947`, `clouded-qtdiag.inl:67`,
   `watchpt.cpp:49`) resumes with no lock or allocation in between [verified in code]. Ruled out for our code; an outside
   tool is not.

Not candidates in the release set [verified in code]: our direct EA allocator calls (section 2: all off or same-thread),
ReplanDedupe (copies result bytes, no allocation, `replandedupe.cpp:1-40`), the deadline exits (each is an exact no-write
exit, docs/164 via `plandeadline.cpp:20-30`).

## 4. Lock-order shape that would need the model

Only if capture 2 shows the worker **waiting** (kernel frame) under `0x4E5960`: then the allocator called out while holding
its lock. Apex Radiance routes the allocator's VirtualAlloc calls through a retry after queued releases (docs/190
"With Apex Radiance") [verified in docs]; a retry that waits for a thread that needs the same allocator lock is a cycle
(worker: `+0x918` -> A -> Apex wait; releaser: -> A). That would get an allocator actor in `p5-lock-model.ts`. On the
present capture it is not shown.

## 5. Data from the reporter's capture that settles it

| Data | Settles |
|---|---|
| Worker thread CPU time (kernel + user) and EIP in two captures a few seconds apart, plus its suspend count | loop (CPU grows ~1 s/s, EIP moves inside `0x4E5960`) vs suspended or waiting (no CPU) |
| The worker's two or three top frames and EIP module in both captures; loop count = how often EIP returns to the same `0x4E59xx` range | fastbin walk (candidates 1-4) vs Apex / kernel wait (section 4) |
| Per-thread stacks of all 18 waiters with `ecx` / `edi` at the Malloc frame (the heap object) | same heap as the worker or another one |
| Allocator CS `+0x4E8` of that heap: `OwningThread`, `RecursionCount`, `LockCount` | the worker is the owner (expected 9848) |
| The worker's route job state: `g_runJob` fields (route, kind, scope, `fb`), `g_async.state`, job slot states | which job allocated; whether it was in a TailUnlock window (`g_p5bWin`) |
| Counters `rcPass[0..4]`, `rcDropped[0..1]`, `rcOffSim`, `g0wWatchdog`, `hxHeld`, `vfRtQtBare`, `vfRtQtWriteInJob`, `vfRtDestroyInInvoke`, `vfRtDestroyOffSim`, `vfRtPendingInJob`, `tuTrip[0..2]` | which candidate window opened in that run (1, 2, 3, 5) |
| Last 60 s of `ts3native.log`: `route async:` job lines (long job, post-cut tail, PlayerFirst), `lot-limit:`, `sliced-pagein` / `clouded:` page-in lines, `routegate` notes ("quadtree read outside a reader", "destroy inside a job callback") | a page-in or take-out right before 22:16 (candidate 4) and any noted gate breach |
| Apex log and the process's free address space at the hang | section 4 |

Best single next step for the reporter (no forced repro): rerun the same test with `[UafCheck] Enabled=1` (EA Free detour,
off in release) and the capture's two-sample stacks; the first double free is caught at the free, with its thread.

## 6. Verdict

No proven cause. The capture fits a corrupted fastbin (double free or write into a freed small chunk) with the worker as
the thread that found it [inferred]. No code of ours on the worker allocates or frees through EA's allocator in the
release set [verified in code]; the RouteAsync-made risks are EA's own plain refcounts and quadtree reads running on two
threads, closed by guards with the open edges listed in section 3. No fix proposed until the data in section 5 names one.
