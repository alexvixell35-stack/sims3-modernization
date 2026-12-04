# 913. `[FreeDelay]`: delayed free on EA's main heap (production form of `[UafCheck]`)

2026-12-03. Built from the `[UafCheck]` quarantine (docs/539 §17) and the psycho heap replacer's delayed free (Fallout New
Vegas, `analysis/heap_analysis.md` ch. 8-9). Marks: **[verified]** = read in disassembly, code or a log; **[measured]** = a
game run on the Wine test rig (DXVK, no Apex); **[inferred]** = reasoning.

## 1. Why

The "Float-5" crash family (docs/539 §16-21) is use after free on EA's main heap: a stale pointer reads or writes a block
that was freed and handed to a new owner (SACS Walker pointer arrays freed at `0x4E51B0` via `0x4E5920`, Portal vectors,
outfit cells). `[UafCheck]` proved the shape with a poisoned quarantine but is a test tool (poison fill, verify passes,
48 MB, ring search). psycho reports that holding every free for ~30 frames ended its engine's IO-thread UAF crashes
[community-reported]: inside the hold the stale reader still sees the old object, not a new owner's data or free-list links.

## 2. Design (`freedelay.cpp`, default off)

- Hook: the one EA Free detour of `[UafCheck]` / `[Float5Free]` (`0x4E5920`, thiscall(ptr), ret 4; uafcheck.cpp
  `UafHookInstall`). `FdFree` runs when `[UafCheck]` is off; with it on `[FreeDelay]` is refused. Stands down under Apex.
- Held: a plain in-use chunk of the main heap `[0x11CB864]` (alloc.cpp layout: size word at p-0xC, no direct / fastbin /
  debug flag, next chunk's in-use bit), `MinSize`..`MaxSize` user bytes. Nothing is written into the block or its header:
  EA still sees it in use until the real free.
- Per-thread rings: 16384 entries {ptr, chunk size, tick}, one SRW lock each. The owner takes it on every push
  (uncontended); a sweeper only with TryAcquire. Each push first pops its own entries older than `HoldMs` (and the oldest
  while the `MaxMB` cap or a full ring needs room) and frees them after releasing the ring lock; a ring whose thread stopped
  freeing is swept by whichever thread passes a shared 250 ms gate. EA's Free (its heap CRITICAL_SECTION) is never called
  under a ring lock, so the two locks never nest.
- Never across a world load / unload: the `world quit` and `world:` lines (userdiag.cpp) drain every ring; between them
  nothing is held. Low memory: free 32-bit address space under `LowVaMB` (checked once a second) drains every ring and
  pauses holding 10 s.
- Double free by EA while held: before every real free the block must still be a plain in-use chunk of the same size,
  else that release is skipped (`double-free skips`). EA's own double free outside the hold stays as in vanilla.
- Exit: blocks still held at process end are never freed.
- `Mode=0` counts main-heap frees (count, bytes, size histogram) a minute without holding anything.
- Lines: `free delay (mode N): last S s: ...` a minute, `free delay: drained ...` at world events, `free delay session` at
  exit. No counters.

## 3. Heap churn (Mode=0) [measured]

Main-heap frees through `0x4E5920` per minute (route storm / camera / CAS, s1180-s1183; DXVK, no Apex):

| world | frees/s | MB/s freed | user bytes <= 64 | 65-256 | 257-1K | 1K-4K | 4K-64K | > 64K | threads freeing |
|---|---|---|---|---|---|---|---|---|---|
| Sunset Valley | 60,000-170,000 (typ. 100,000) | 25-60 | ~80% | ~11% | ~5% | ~1.5% | ~1% | ~0.1% | 16-64 a session |
| Bridgeport | 96,000-185,000 | up to ~100 | ~83% | ~10% | ~5% | ~2% | ~1% | ~0.1% | 64+ |

That is far above docs/191's ~1.8 MB/s, which is net growth, not churn. psycho holds "everything". Here that would be
100,000 entries a second, and the <= 64-byte blocks (fastbin chunks, reused only at their own size) are the bulk. So the
default holds user sizes 64-65536 (`MinSize=64`, as `[UafCheck]`; every float-5 victim so far is >= 0x40 bytes). That is
~25,000 blocks a second, ~1.35 million a minute, and fits the 16 MB cap at a 500 ms hold.

Threads: many short-lived worker threads free on the main heap. The first build gave each one a ring for the whole session
and ran out of its 64 slots (BP: 47 threads untracked), with 64 x 384 KB of rings. The current build hands a ring back
through an FLS callback when its thread ends: the ring is marked, drained by the normal sweeps, then reused. Rings are
16,384 entries (192 KB). In s1183 16 rings served the whole session.

## 4. Off/on [measured]

Standalone test asi of this exact `freedelay.cpp` (clang-cl, no `__try`), next to the upstream-main CI `ts3native.asi` with
its shipped ini; route storm 30 min per arm (40 Sims, every 30 s); the frame times come from the `[TexPreload] Diag=1` hooks
(docs/914) in both arms; RSS / VSZ of TS3W.exe sampled every 5 s (median of the last two thirds).

| run | world | build | arm | frames | >= 100 ms | >= 300 ms | longest | RSS MB | VSZ MB | crash |
|---|---|---|---|---|---|---|---|---|---|---|
| s1181 | SV | 1 (32 MB, 32K-entry rings) | off | 222,494 | 45 | 3 | 771 ms | 1757 | 2886 | no |
| s1181 | SV | 1 | on | 217,152 | 31 | 3 | 811 ms | 1815 | 2960 | no |
| s1182 | BP | 1 | off | 196,546 | 48 | 2 | 1304 ms | 2074 | 3206 | no |
| s1182 | BP | 1 | on | 12,997 | 5 | 3 | 1471 ms | - | - | yes, 1 min into live: AV `Sims3SettingsSetter.asi+0x4E313` (S3SS reads `0x8BF18B6A`), identical in 23 older logs from before this code existed: not ours |
| s1183 | SV | 2 (16 MB, 16K rings, FLS reuse) | off | 219,077 | 34 | 3 | 703 ms | 1774 | 2923 | no |
| s1183 | SV | 2 | on | 218,706 | 35 | 3 | 789 ms | 1804 | 2933 | no |
| s1204 | SV | 2 | off | 215,611 | 41 | 3 | 689 ms | 1775 | 2956 | no |
| s1204 | SV | 2 | on | 219,247 | 32 | 3 | 785 ms | (1742) | (2680) | no |
| s1204 | BP | 2 | off | 216,484 | 15 | 2 | 1305 ms | 1831 | 2956 | no |
| s1204 | BP | 2 | on | 216,167 | 16 | 2 | 1349 ms | (1811) | (2733) | no |

s1204 was a combined pair run for several agents: 30 min of natural play (idle phase, autopilot) per arm, a pets ts3fixes
package in both arms, and in its on arms also Linux-side address-space levers (thread stack ulimit, PulseAudio shm pool,
DXVK compiler threads), which cut VSZ by ~270 MB. The bracketed memory values are therefore not a FreeDelay cost. Hitch
counts and crash results are still valid for this switch: the other on-arm changes are behaviour fixes and memory levers.

On arms: 1.2-1.5 million blocks held a minute, longest hold 750-1020 ms (500 ms plus the sweep gate), cap passes 0-550 a
minute, **0 double-free skips, 0 low-address-space drains**. docs/539 detectors on by default (`[CasTrim] Detect` /
`CellGuard`): 0 float-5 hits in every arm. Every arm has the same first-chance AVs (EA's directory-watch thread, docs/890,
and its follow-ups).

Cost (build 2): +30 MB RSS and +10 MB VSZ (median), which is the 16 MB cap plus rings and heap slack; frame-time hitches
unchanged (s1183 34 vs 35, s1204 SV 41 vs 32, BP 15 vs 16 frames >= 100 ms). Build 1 cost +58 / +74 MB, which is why the cap and ring sizes were cut.

## 5. Verdict

**Safe, gain not shown.** Four full on arms (s1181, s1183, s1204 SV and BP: 1.5 h of route storm, 1 h of natural
play; s1182's on arm died at 1 min of the known S3SS crash), no crash or detector hit that can be traced to the hold, no
hitch change, ~30 MB of memory. The crash family it targets did not occur in any arm, on or off (no float-5 hit, no EA
Free crash), so these runs cannot show that it prevents one. It stays default off. It needs long natural-play sessions on
saves that have shown float-5 / EA Free crashes, compared off/on by crash count.
