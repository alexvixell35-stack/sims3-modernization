# 945. Long-session address-space growth: what grows, and `[EaHeap] ReleaseEmptyCores`

2026-12-04. Ghidra (DecompileTo / XrefsTo on the Steam TS3W.exe 1.67 copy) plus run logs that already exist on the Wine
test rig (DXVK, no Apex). No new game run: the 90-minute attribution run (s1650) was queued, then dropped from the queue
before it started when the brief changed to "build now, test later". Tags: [verified] = read in the disassembly or logged
in a run; [measured] = a run's numbers; [inferred] = reasoning.

Builds on docs/902 (Wine address-space audit), docs/201 §12-§13 (EA cores are permanent reservations), docs/364 (what the
ResourceCache holds), docs/198 §4 (the game's ResourceCache trim), docs/193 (native caches), docs/541 (lot message pool),
docs/362 (main-heap reader).

## 0. Short answer

- **The ResourceCache is not what keeps growing.** Its counted size jumps in the first 3-5 minutes of play (camera streaming
  the world in) and then moves up and down with what is in view: 257 -> 410-440 MB by the second sample and flat after that in
  all four 30-minute runs of docs/902; in a 90-minute catalogue + travel run it drops at every world load (465 -> 360,
  590 -> 324, 575 -> 420) [measured]. It holds almost nothing cold: its budget is 200 MB and every unreferenced entry is
  dropped once it is over budget (docs/364 §0, census: 232 cold of 108,851). Everything it holds is pinned by a live holder.
  So a cap or an eviction pass on the cache itself cannot free anything without a visible reload: no fix built there.
- **What keeps growing is EA's heap cores (`eaCom`), and they never shrink.** In the same 90-minute run `eaCom` went
  529 -> 788 MB (+259) and `eaCoreN` 184 -> 278, while `rc` fell back at every load: each new peak adds cores and no core is
  ever given back [measured: auto-20261110-2051, `diag: mem` #1 -> #95]. In the 30-minute storm runs it rose +98 to +139 MB,
  most of it in the first 20 minutes, then flattened (§1).
- **Why:** EA's GeneralAllocator has no code that releases a core while the game runs. Its trim (`0x4E4F90`) only
  decommits a core's free tail (`VirtualFree(MEM_DECOMMIT)`); the reservation stays. Cores are released only at heap
  shutdown (`0x4E4870`) [verified, §3]. So the heaps keep the address space of their highest peak for the whole session,
  and every later peak in another place adds more.
- **Fix built:** `[EaHeap] ReleaseEmptyCores` (`eaheapcore.cpp`, default 0): a wholly free core (not the first, not the one
  holding the top chunk, not an outside block) is taken out of the heap under the heap's own lock and its reservation is
  released. Mode 2 observes only. **Built from code + log evidence, host selftest passes (clang-cl + Wine), not yet run in
  game; the ts3native build is CI's (no local MSVC).** How much it returns depends on how often a core empties completely,
  which no existing log measures: the first run of mode 2 answers that (`eaheap: ... empty= emptyMB= peakEmptyMB=`).

## 1. Existing numbers [measured]

`diag: mem` fields (docs/190): `eaCom` = committed bytes of the EA heap cores, `eaCoreN` = their count, `eaDir` = EA direct
(big-block) allocations, `rc` = ResourceCache counted bytes, `gcHeap` = Boehm.

| Run | Length | `eaCom` first -> last | `eaCoreN` | `eaDir` | `rc` | `gcHeap` |
|---|---|---|---|---|---|---|
| s1220 ddc1 (SV, storm) | 30 min | 556 -> 664 (+108; 648 at 15 min) | 197 -> 250 | 176 -> 216 | 257 -> 325 -> 419 at 6 min, then 413-427 | 353 -> 360 |
| s1220 ddc0 (SV, storm) | 30 min | 562 -> 666 (+104) | 199 -> 250 | 169 -> 225 | 255 -> 412 at 3 min, then 411-441 | 354 -> 360 |
| s1204 bpoff (BP, storm) | 30 min | 601 -> 740 (+139, flat from ~20 min) | 209 -> 269 | 178 -> 228 | 172 -> 447 at 3 min, then 422-449 | 353 -> 360 |
| s1204 svoff (SV, storm) | 30 min | 556 -> 654 (+98) | 197 -> 246 | 177 -> 234 | 257 -> 410 at 3 min, then 395-472 | 353 -> 360 |
| auto-20261110-2051 (IP, catalogue loop + 3 travel round trips) | 90 min | 529 -> 788 (+259) | 184 -> 278 | 175 -> 215 | 126 -> 650, falls at each load | 385 -> 416 |

Reading:
- In a steady session (one world, Sims routing) the cores climb for ~20 minutes and then hold [measured]. The "+90 MB per
  30 min" of docs/902 is that warm-up, not a constant slope.
- Anything that raises the peak again (catalogue browsing, travel, a new load) adds cores, and the space never comes back
  even when `rc` and the live data drop [measured, 90-min run]. That is the late-session exhaustion path.
- `eaDir` (direct blocks, released on free) and `gcHeap` (Boehm, out of scope) are flat or small.

## 2. ResourceCache: eviction, limits, pins [verified, from docs/39, docs/198, docs/364 and this pass]

- Budget `+0x8C` = 200 MB (`GraphicsRules.sgr`); held `+0x94`, idle `+0x98`; the flush list `+0x3C` holds only entries with
  no holder but the cache. `ResourceManager_Update 0x737560` trims to budget every frame; `0x733E70` (shrink both, target 0)
  drops every idle entry (our `[ResourceCache] TrimAfterCleanup`, docs/198, off). Referenced entries are never on the
  flush list.
- What pins entries: textures held by model / material instances of what is loaded and in view (DDS 197.5 MB of 321.9 MB in
  the docs/364 census; the pixels live in the D3D9 layer), string tables (36 MB), CAS blend geometry, catalogue products,
  CAS part compositors (the registry leak, `[CasTrim]` Mode 3, release default), and audio (below).
- **Audio `ResourceCacheMap` (docs/193 L11), confirmed this pass:** the lookup-or-load `0x8B7FD0` gets the resource through
  the resource manager (`0x4AFD20` slot `+0xC`) or slot `+0x1C4` for type `0x02B9F662`, stores the reference at node `+0x10`,
  and only the clear-all `0x8BF250` (audio reset / teardown) drops it [verified decompile]. So every distinct sound the
  session touches stays referenced, and its ResourceCache entry can never be evicted. Growth is bounded by the number of
  distinct sounds, not by time; the weight per entry is still unmeasured. **Not built:** dropping a held sound would make
  its next play re-read the package on the audio path (possible audible delay), and there is no last-use stamp to pick
  cold ones. Lead for the attribution run (`RcCensus` by type: the audio types' count and MB over time).

## 3. EA's heap cores [verified, Ghidra decompile]

| Function | What |
|---|---|
| `0x4E4E30` new core | reserve max(request, `+0x4D8`) rounded to 64 KB (`MEM_RESERVE`), commit max(request, `+0x4DC`); fallback `MEM_RESERVE|MEM_COMMIT` of the request (core `+0xC` = 1). Header: `+0` first chunk `(core + 0x2F) & ~0xF`, `+4` committed, `+8` reserved, `+0xD` / `+0xF` trimmable = "the ring had a core already" (so every core but the first), `+0xE` = 1, `+0x10` / `+0x14` = 0, ring `+0x18` next / `+0x1C` prev, inserted at the head node `heap+0x448` (`[heap+0x460]` first, `[heap+0x464]` last). The new core's span becomes the top `[heap+0x440]`. |
| `0x4E5320` add outside block | same header from the caller's block; `+0xD` / `+0xE` / `+0xF` and `+0x10` / `+0x14` (a release callback and its context) from the caller |
| `0x4E54D0` grow | first commits more of a core's reserved tail; only when none has room, a new core |
| `0x4E51B0` free | direct chunk (size bit 1): `VirtualFree(MEM_RELEASE)`; else coalesce, into the top or the unsorted list (`heap+0x30`, fd `+8` / bk `+0xC`); a free chunk >= 64 KB that ends at its core's fencepost and is >= `[heap+0x4C8]` calls the trim with pad `[heap+0x4CC]` |
| `0x4E4F90` trim | for each trimmable core whose last chunk is free and larger than pad + 0x40: `VirtualFree(core end - n, n, MEM_DECOMMIT)` in steps of half `+0x4DC` rounded to 64 KB. **Decommit only.** |
| `0x4E5E40` malloc | binmap at `heap+0x430`; a bin found empty has its bit cleared and the search goes on, so a chunk taken off a bin by someone else is harmless; last remainder `[heap+0x444]` |
| `0x4E4870` core release | only at heap shutdown (one caller `0x4E5DBF`): the core's `+0x10` callback if set, else `VirtualFree(MEM_RELEASE)` (docs/201 §12.2) |

The core size is a heap option (`+0x4D8` / `+0x4DC`, docs/542 §6: 4 MB / 1 MB on the main and shared heaps with S3PP, 16 / 4 MB
by default). The main heap `[0x11CB864]` and the shared Mono / script heap `[0x11D4BC8]` (= `[0x11EE51C]`) are the two the
`diag: mem` `eaCom` field sums.

## 4. `[EaHeap] ReleaseEmptyCores` (`eaheapcore.cpp`, default 0)

- **Thread:** its own (64 KB stack), every `EverySec` (10) s. Nothing on the sim or render thread.
- **Under the heap's own lock** (the CRITICAL_SECTION at `[heap+0x4E4]` and its depth word `+0x18`, taken as Malloc
  `0x4E69D0` takes it), one walk of the core ring (a few hundred cores: tens of microseconds). A core qualifies when:
  trimmable (`+0xD`), own (`+0xC` = 0, `+0x10` = `+0x14` = 0), its first chunk sits where `0x4E4E30` puts it, the fencepost
  says the chunk before it is free and its `prev_size` spans the whole core, the chunk's size agrees and has no direct /
  fastbin / flag bits, it is not the top `[heap+0x440]` nor the last remainder `[heap+0x444]`, its fd / bk and the ring
  neighbours point back at it, it was empty at the previous scan too (`MinScans` = 2), and `VirtualQuery` shows the
  reservation is exactly the core.
- **Release:** the chunk leaves its bin (EA's own unlink, as in `0x4E4F90`), the core leaves the ring; after the lock,
  `VirtualFree(core, 0, MEM_RELEASE)`, the same call EA's shutdown makes. No binmap write is needed (§3).
- A list that does not hold (committed > reserved, more than 4096 cores) stops the walk before any write; the MSVC build
  also wraps each heap's walk in `__try`.
- **Not touched:** the first core, the top chunk's core, outside blocks (lot pool cores and other callers of `0x4E5320`),
  direct chunks, cores with a fastbin or any in-use chunk.
- **Lines:** `eaheap: on`, then `eaheap: periodic|release mode= scans= heaps= cores= comMB= resMB= empty= emptyMB=
  released= (MB) total released= refused= peakEmptyMB= lockUs=` every `LogEverySec` (300) s and at every scan that
  released a core. Mode 2 logs the same and releases nothing.
- **Stand-down:** Apex Radiance loaded with `[Compat] ApexStandDown=1` (its FastMemory owns the EA heap). Steam 1.67 only
  (`TS3A_TABLE` builds log a SKIP); the code at `0x4E4E30` and `0x4E4F90` is compared with the bytes read here before the
  thread starts.
- **Cost of a release:** if the heap needs a core again it reserves and commits a new one (one `VirtualAlloc` pair and
  first-touch page faults, about 1 ms for 4 MB) [inferred]. `MinScans=2` keeps a core that empties and refills within
  10 s.
- **Works with `[LotPool] Trim`** (release default on): that trim hands completely free pool cores back to the main heap,
  which is what can make a heap core wholly free [inferred].
- **Selftest** (`eaheapcore-test.h`, host, fake heap): first core and top core kept, an empty core released only at its
  second empty scan, the in-use core kept, bins and ring stay linked, observe mode releases nothing, a broken bk link
  refuses, a broken core list stops the walk, the lock and depth word come back. Passed as a standalone clang-cl build
  under Wine (2026-12-04); CI runs it in `selftest.exe`.

## 5. Siblings (rule: same growth shape elsewhere)

Shape: "an EA allocator or pool grows to a peak and has no release path while the game runs".

| Where | Status |
|---|---|
| EA heap cores, main + shared heap | this doc, built |
| Lot message pool `0x11EB590` | `[LotPool] Trim` (docs/541), on by default |
| EA fixed-pool family (add-core `0x4E42F0`: 32 call sites; init `0x4E43D0`: 30, 11 of them static pools at `0x11CD8B4`, `0x11D6718`, `0x11D9D44`, `0x11D9FD0`, `0x11D9FFC`, `0x11DA028`, `0x11DA700`, `0x11DA7D0`, `0x11DA9B0`, `0x11E9118`, `0x11EB590`; free-all `0x4E4250` only at teardown: `0x5C3B40`, `0x5FF460`, `0x72E120`, `0x574170`, exit) | **lead**: same shape as the lot pool. The pool class has no lock of its own (each user wraps pop / push in its own lock, e.g. `0x11CD8D8` for `0x11CD8B4`), so a trim needs each user's lock read first. Largest by item: `0x11CD8B4` (UTFWin, 0x19B30-byte items, 4 per core = ~420 KB cores, own alloc callback `0x574340`; docs/193 L10); `0x11DA028` (audio, 0x388-byte items). Needs a census before any build. |
| Audio `ResourceCacheMap` (`audio+0x3310`) | **lead** (§2): no eviction; holds a ResourceCache reference per distinct sound |
| Audio `BinaryCacheMap` | bounded (100 MiB soft cap, docs/193 L9) |
| Boehm heap sections | same shape (docs/198), out of scope (no Mono GC work) |
| Our own code | `diag: mem` `rp` (routesnap pools) and `sp` stay at 0-6.5 MB in these runs [measured]; no growth seen |

## 6. Proof plan (not run)

- **Attribution + mode 2 (one run, 90 min):** `ts3-runs/s1650-run.sh` (from s1220): Sunset Valley, phases camera 15 / outfit
  10 / sim churn 10 / CAS 8 / story 12 / camera 15 / buy 5 / storm 15, `[MemDiag] AllocSites=1 AllocSitesOwners=1 RcCensus=1
  MainHeap=1`, `vasample.py` every 60 s, `vaquery.exe` at 1 / 30 / 60 / 88 min, and the test asi `memgrow.asi` (this exact
  `eaheapcore.cpp` built with clang-cl, no `__try`; ini `C:\memgrow.ini` `[EaHeap] ReleaseEmptyCores=2`). Answers: owners of
  the `eaCom` growth, main-heap free space inside cores (`diag: mheap freeKB`), how many MB of cores are wholly free
  (`peakEmptyMB`).
- **Off / on (2 x 90 min, same script):** arms with `ReleaseEmptyCores=0` and `=1`; compare VA free and largest free block
  (`vaquery` at 88 min, `vasample` series), `eaCom` / `eaCoreN`, and hitches (`tick_stats` over_250 / over_1000 / p99,
  `hitch_watch`). Kill criteria: any heap-related crash, a hitch count above off, or no MB released.
