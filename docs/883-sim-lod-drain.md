# 883. Low-poly Sims: the SimService LOD queue and `[LodDrain]`

2026-11-30. Player report: "a lot of low poly Sims, some take longer than usual to load". Static RE (objdump of Steam
1.67), an external queue sampler, and live A/B runs on SteamOS/Wine (Sunset Valley, new game).

## 1. What decides when a Sim gets its high-LOD model [verified: disassembly]

- `SimService_Update 0x5F0E50` steps the loading jobs (+0x58 list) and moves them to the ready list (+0x60) when their
  resources are in. Then, if no job is being built (+0x68 = 0), `0x5EDB30` (only call site `0x5F12A5`) takes one ready
  job: the one whose scene object is nearest the camera.
- Only that one job is built (+0x68). The update loop steps it (state at job +0x190, states 6-12) until it finishes or the
  SimService deadline passes; a finished job ends the loop, so at most one job completes per update.
- A job whose texture is composited calls `0x5EBC50`: with SimService time slicing on (`+0x139`), `0x5FD3E0` posts the
  job's compositor to the TextureCompositorQueue and the job then waits for it (`0x5EBC50` returns false: the update ends).
- `TextureCompositorQueue_Update 0x608630` runs `0x608270(budget)` once per frame: composites are worked until the queue is
  empty or the budget passes. The budget is the queue owner's `+0x18`, registered under the name "TextureCompositor"
  (`[Timeslices] TextureCompositor = 10,10,25,50`, range 1-100); -1 (unlimited) while thumbnails are generated (`+0x15`).

So a crowd coming into view puts many ready jobs behind one build slot that waits on one per-frame compositor slice.

## 2. Measured [measured]

Probe: `lodprobe.exe` (local tool, not committed: an external read-only sampler of the SimService lists every 20 ms
via ReadProcessMemory). Drive: agent `camera_jumps` over 10 populated lots x 3 loops, 8 s dwell; 415 s per arm. LOD 0-1
jobs, request to build:

| arm | jobs | p50 / p90 / max ms | > 2 s | ready list max |
|---|---|---|---|---|
| off (s742) | 379 | 92 / 1344 / 8615 | 22 | 8 |
| off (s743) | 396 | 66 / 731 / 6028 | 5 | 4 |
| upstream defaults (s742) | 438 | 65 / 1534 / 36208 | 34 | 28 |
| upstream defaults (s743) | 423 | 77 / 1192 / 10173 | 22 | 8 |
| `[OutfitFirst]` off | 357 | 103 / 1584 / 7840 | 27 | 11 |
| `unseenoutfitdefer` + `unseenoutfitnospin` off | 387 | 123 / 1718 / 27865 | 34 | 10 |
| defaults + `CacheOverflowBudget` 64 MB | 446 | 92 / 1233 / 7409 | 16 | 6 |

- Slow jobs come in bursts on the first visit to each lot (cold resources); later loops are fast.
- No arm of ours is a clear regression (one run per arm; off vs defaults overlap).
- ResourceCache: held 330-450 MB against the 200 MB budget within 5 min, cold list capped at EA's ~10 MB overflow, so
  released Sim resources are decoded again on the next visit (15-18.5 GB decompressed per 13-min run). The existing
  optional `cache-overflow-budget` fix (tools/setup, 64 MB) gave 11.7 GB and the fewest slow jobs of the native arms.
  The installer adds the line with the file's own line ending (anchor `(\r?\n)`), uninstall restores the backup.

## 3. `[LodDrain]` (ts3native, thumbstall.cpp, default off)

The call `0x608660` (`push eax; call 0x608270; pop esi; ret 8`, 10 bytes checked with this build's rel32) is re-pointed
at `LdRun`. Mode 2: when the SimService ready list holds at least `Ready` jobs (default 4), the queue gets `Factor` x the
game's budget (default 3), at most `MaxBudget` (default 40, the game's unit); a budget of -1 or one already above the cap
is passed unchanged. Mode 1 passes the game's budget. Both log `loddrain:` once a minute: frames, boosted frames, frame
interval p50/p99 (ms between two queue updates), queue update ms (all / boosted), ready list max, the game's budget.

Why it is safe: the same function runs with the same queue and the same composites in the same order; only its deadline
is later, which is what a higher `[Timeslices] TextureCompositor` value gives. The build slot, the pick order (nearest
the camera) and the job lists are not touched: two builds at once are not attempted, because the one-slot loop
(`+0x68`) is a hard limit of `SimService_Update`. Every Sim gets the same models, sooner.

Ini: `[LodDrain] Enabled=0 Mode=2 Ready=4 Factor=3 MaxBudget=40`. EA 1.69 and retail 1.67: the two rows (`0x608270`,
`0x608660`) are 0 (no exe on hand), the feature logs SKIP there. Selftest `TestLodDrain` (thumbstall-test.h). No counters.

## 4. Results (s760, MSVC CI asi 0.36.308-m395 + `[LodDrain]`, PR #808 CI run 46471697649) [measured]

Same setup as §2, one run per arm. Frame ms = interval between two TextureCompositorQueue updates (`loddrain:` lines,
per-minute p50 / p99, range over the 9 minutes).

| arm | LOD 0-1 jobs | p50 / p90 / max ms | > 2 s | ready list max | frame p50 / p99 ms | boosted frames | decompressed |
|---|---|---|---|---|---|---|---|
| defaults + `[LodDrain]` Mode 1 | 347 | 96 / 1284 / 5181 | 12 | 5 | 8.5 / 9.5-36.0 | 0 of 58,419 | 15.0 GB |
| Mode 2 | 346 | 99 / 1357 / 4976 | 13 | 5 | 8.5 / 9.5-28.5 | 275 of 58,845 | 14.9 GB |
| Mode 2 + `CacheOverflowBudget` 64 MB | 293 | 107 / 1396 / 5539 | 15 | 6 | 8.5 / 9.5-36.0 | 448 of 59,757 | 10.8 GB |

- The game's budget is 5 (`EA budget 5`); the unit is ms [inferred: EAStdC Stopwatch units, `0x4F30E0` mode 4 =
  milliseconds; consistent with single updates of 10-35 ms that overrun a 5 ms slice by one composite].
- The queue does not use its slice: update avg 0.03-0.76 ms per frame against 5 ms, boosted updates 1.8-4.7 ms against
  15. The boost fires rarely (ready list >= 4 on < 1% of frames) and changes nothing measurable; frame p99 is the same.
- Where the build time goes: the probe sampled the current job's state (+0x190) in the m2o arm. State 11 (the compositor
  wait, `0x5EBC50`) holds 3,548 of 3,634 samples (98%), with or without jobs waiting behind it. So the job does wait on
  its composite, but the composite is not short of CPU time: the queue's run `0x608270` leaves its loop when a
  composite's step reports it is waiting (`0x5FDEF0` returns 2 or 3), most likely for its part textures to load
  [inferred, not traced]. The lever is the texture load path (the ResourceCache cold list: `CacheOverflowBudget`
  64 MB cut decompression 15.0 -> 10.8 GB here), not the compositor slice.

## 5. Status

`[LodDrain]`: built (MSVC CI), selftest `TestLodDrain` PASS, run in game s760: no gain. Keep default off (Mode 1 stays useful
as a measurement); not a fix candidate. Next lead: what a waiting composite waits for (`0x5FDEF0` states 2 / 3) and whether
its part texture loads can be requested when the job enters the loading list instead of at composite time.
