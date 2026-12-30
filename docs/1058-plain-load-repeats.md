# 1058. Do plain resource loads repeat? Callers and a measurement design (2026-12-24)

Static, TS3W.exe 1.67. Nothing built, nothing run. Background: docs/39 (top corrections), docs/364 §1.3.

## 1. The two loads
- [verified, disassembly] Slot `0x18`, `0x4B0810`, pushes 0 as cache flag (`0x4B082E`) and calls `0x4B0480`. That flag guards both the cache lookup (`0x4B049F`) and the insert (`0x4B05A4`), so neither runs.
- [verified] Slot `0x0C`, `0x4B05F0`, always asks slot `0x58` first and inserts through slot `0x5C` after a successful load.
- [verified] The live manager has vtable `0xFFE250`. Its slot `0x18` is `0x736610` (resolves the key with `0x7D80E0`, then `0x4B0810`); its slot `0x0C` is `0x7366B0`, which also asks the cache. The base table is `0xFB2DA0`.
- [verified] All of these hold the manager lock `+0x170` during the load.
- [verified] With an out pointer of 0, slot `0x18` reads nothing: it returns 1 when a package and a factory exist.
- [inferred] A repeated successful plain load costs a full read, plus decompression if the record is compressed, plus the factory.

## 2. Callers of slot 0x18
Method: every call of the getter `0x4AFD20` (487), the manager followed through registers and stack to the slot call.

| Call | In | What | Repeats? |
|---|---|---|---|
| `0x5BC2A3`, `0x5BC33D` | `0x5BC1F0` (via `0x5EC000` from `0x5ADBF0`) | every key of the CAS compositor cache package, tag `CAS/CompositorCache/KeyList`; the package is passed in | one pass per call; how often `0x5ADBF0` runs is unknown (no direct caller) |
| `0x72101E` | `0x720C70` | Swarm effect keys from a key list, during setup of the Swarm renderer | setup, each listed key once per pass [inferred] |
| `0x9851B5` | `0x985120` (from `0x98F854`) | downloaded content effect keys, tag `effectKeyList` | per content pass [inferred] |
| `0xC2EE34` | `0xC2ECA0` | terrain, type `0x033B2B66`, one per list entry | world load (docs/107, docs/94) |
| `0xD4C862`, `0xD51A15` | `0xD4C810`, `0xD519D0` (vtable `0x1088Fxx`) | one fixed key, type `0x32C83095`, instance 1, from a given thumbnail package | both use the same key; frequency unknown |
| `0xD75D3C` | `0xD75970` (from `0xD77600`) | script host start, signed assembly keys | start only [inferred] |
| `0xD7878B` | `0xD78760` (from `0xD79C60`, `0xD7C5A0`) | script assembly image | `0xD79C60` asks its image map first (docs/119) |

The call sites and the fixed keys are [verified]. None of the nine is a mesh, texture or animation load.

Threads are [inferred]: docs/538 puts `0xD78760` on the main thread, docs/94 puts the terrain load on main while the sim waits. The other callers were not traced to a thread.

Own cache: only the image map above is known. The other callers were not read far enough to say.

Limits: 55 of the 487 getter calls were not followed to a slot call, and the manager pointer is stored in fields or passed on in some places (for example `0x4A43FD`, `0xC47BF2`). A second scan over all functions for calls through `+0x18` with six or more pushes found 13 more. One is the manager's cache walk `0x4B009C`; the code before the other 12 shows no manager. That scan misses calls with a branch or another call between the pushes. So the list is a lower bound.

## 3. What exists already
- `[MemDiag] Access=1` (`native/ts3native/memaccess.cpp`, default off) counts cache finds and package reads at `0x4A8380`, with time and main-thread share. It has no key and no caller, and mixes both load slots. It measured 56 and 79 package reads per window of up to 300 s in play (docs/364 §1.3; one lot, no Apex). That count includes the plain loads that read through `0x4A8380`.
- `[Decompress]` (docs/15 phase 6) and S3SS's RefPack patch make one decode faster. They do not avoid a repeat.
- S3SS "WorldCache" raises the size limit of the compositor package file (`0x5BC8B4`), not a memory cache (docs/364 §2). [inferred] A larger package means more keys for `0x5BC1F0`.
- Apex ResourceLookupCache remembers which package has a key and the key lists, not loaded resources (`docs/data/apex-hooks.csv`).
- `[ResCache] OutOfProcess` was rejected in docs/364.
- No repeat count per key was found in our native source or docs.

## 4. Verdict
The mechanism is real. As a cause of regular stutter in play it is unlikely [inferred]: few callers, mostly setup work, and about 0.25 package reads a second in the one measured case. Open: the compositor pass and the two thumbnail calls, and scenes the old run did not cover (CAS, travel, build mode).

## 5. Smallest measurement (design only)
Proposed switch `[MemDiag] PlainLoads=0`, default OFF. With 0 nothing is installed.

- **Site:** the pointer at `0xFFE268` (slot `0x18` of `0xFFE250`, expected value `0x736610`). No code bytes change. `0x736610` has no direct caller and this is its only reference in the file [verified]. No hook on it was found in our native source or in the Apex list; run `node tools/hook-sites.ts --check` again when building.
- **Install:** at the same point as the other `0xFFE250` slot hooks, one aligned 4-byte write after `VirtualProtect`. If the value is not `0x736610`, keep it and chain to it only when it points into a loaded module; otherwise log SKIP.
- **Shape:** thiscall, six stack arguments (key, out, factory argument, package, factory, cache key), `ret 0x18`, result in `al`. Pass everything on unchanged.
- **Per call:** thread id, return address, time before and after (QPC). Copy the 16-byte key before the call. Skip out = 0 (count apart).
- **Table:** 4,096 fixed entries, identity = key + package argument + caller. Fields: good loads, failed loads, main-thread loads, main-thread total and longest time. A full table raises one `lost` counter.
- **Locks:** our own short SRW lock, taken only after the original returns. No allocation, no log write and no game call inside it. The time includes waiting for `+0x170`.
- **Nesting:** a factory may load again. A per-thread depth keeps nested time out of the totals; nested calls still count.
- **Output:** at the existing memaccess moments, totals and the 10 rows with the most repeated main-thread time (all good loads after the first).

**Reading the result.** One run with a world load, 10 minutes of play, CAS in and out, and one travel. The lead is closed if repeated main-thread time in play stays under 1 ms/s and no single repeated load passes 5 ms (proposed limits). Otherwise the rows name the caller to fix. The result is void if `lost` is above 0 or the total is 0: world load must show the terrain calls.

**Before building:** check the EA 1.69 address of the slot, and reserve counters if any are exported.
