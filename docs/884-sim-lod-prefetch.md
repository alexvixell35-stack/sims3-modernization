# 884. Low-poly Sims: what the LOD build waits on, and `[LodPrefetch]`

2026-12-01. Follow-up to docs/883 (`[LodDrain]`, no gain). Static RE (objdump of Steam 1.67) and an external read-only
sampler (lodprobe v2 / v3, local tool, not committed) on SteamOS/Wine, Sunset Valley, same camera-jump drive as docs/883
§2 (10 populated lots x 3 loops, 8 s dwell, 415 s).

## 1. What job state 11 waits on [verified: disassembly]

- SimService job states (`0x5F12C0` table `0x5F1428`): 9 `0x5EE6D0` (skip to 12 when the builder already holds the
  composited maps, `0x5CEAB0(0x1F, 4 / 8)`), 10 `0x5F12E9`, 11 `0x5EBC50`, 6 / 7 / 12 build and finish.
- State 10 calls `0x5DC800` (thiscall on the job's builder `+0x20`: job `+0x24` vector, map flags 4 or `0xC` from the LOD
  table `0x1155BF4`, group `0x1F`, priority job `+0x10`). It creates the job's texture compositors (ctor `0x5FCA20`, inputs
  added by `0x5FB850`) into the vector `+0x24` / `+0x28`.
- State 11 (`0x5EBC50`, SimService in ecx) works them one at a time: the first one not done (`+0x94`) becomes the
  SimService's current compositor `+0x6C`. Then, per compositor:
  1. `+0x96` (inputs loaded) and `+0x97` (asked) clear: `0x5FB890(1, 1, job +0x10)` asks for its inputs, return (wait).
     Each input's `+0x14` slot (`0x5F8BD0`, `0x5F9380`, `0x5F9A10`, `0x5F9C60`) builds a key of type `0x00B2D882`
     (`_IMG`, `0x5CA4A0`) and asks the resource manager `[0x11D3C84]` `+0x34` for it, async (callback `0xD4B150`).
     Inputs of type `0x034210A5` are nested compositors.
  2. `+0x97` set, `+0x96` clear: `0x5F7D70` polls every input (`+0x1C` loaded?, `+0x18` poll); all in: `+0x96` = 1.
  3. Loaded: with time slicing (`+0x139`) `0x5FD3E0` posts it to the TextureCompositorQueue (`[0x11CEB88]`, `+0x98` = 1)
     and the job waits; the queue's run `0x608270` steps the front entry with `0x5FDEF0` (state `+0x74`: 0 check inputs,
     1 / 2-7 per layer, 8 done) until it returns 2 / 3 or its slice ends, drops it on 4.
  4. Done (`+0x94`): released, the next compositor of the vector becomes current in the same update.
- So a compositor's part textures are asked for only when its turn comes; the next compositor's textures start to load
  after the previous one has loaded **and** been composited. EA's other compositor set-up `0x5E0010` (vector `+0x7C`)
  asks for every compositor's inputs right after `0x5DC800` (`0x5FB890(1, 0, 1)` on each not loaded / not asked).

## 2. Where the time goes [measured]

lodprobe v2 / v3 sample, every 20 ms, the current job's state, its current compositor's flags, the queue front and the
composite state. Upstream defaults (CI asi 46471697649, `[LodDrain]` off), one run each:

| run | LOD 0-1 jobs | p50 / p90 / max ms | > 2 s | ready max | state 11 share of build samples |
|---|---|---|---|---|---|
| s830 | 360 | 125 / 2048 / 12902 | 40 | 10 | 5,561 of 5,691 (98%) |
| s831 | 347 | 105 / 1025 / 5420 | 11 | 6 | 3,874 of 3,967 (98%) |

State 11 samples by what the current compositor is doing:

| run | no compositor (between two) | textures loading (`+0x97`, not `+0x96`) | posted, in the queue | other (loaded and not posted yet, or done) |
|---|---|---|---|---|
| s830 | 6% | 26% | 55% | 13% |
| s831 | 6% | 28% | 52% | 14% |

- Texture loads per job (sum over its compositors of the loading time): p50 141 / 153 ms, p90 245 / 306 ms, max 3.8 /
  10.3 s (s830 / s831, jobs that composited: 206 / 138).
- In the queue (s831): the front entry is always this job's compositor (0 samples with another one ahead). 23% not
  started yet, 77% started and between layers (composite state 2: 284, 3: 619, 4: 402, 6: 101, 7: 149 samples): a
  composite spans many frames even though docs/883 measured the queue using 0.03-0.76 ms of its 5 ms slice per frame.
  Why its run stops early is not known yet (the `Steps` counter below logs the step return values and step ms).
- Time-weighted, most state-11 samples belong to jobs with 7 or more compositors (s831: 3,603 of 3,874 samples; 2: 204,
  3: 67), so the one-by-one loading is paid many times per job.
- Process memory (s831, lodprobe v3, PrivateUsage / working set): max 1,622 / 1,757 MB.

So the lead holds in part: texture loads are a quarter of the wait and are serial per compositor. The larger part (half)
is the queue's per-layer compositing spread over frames, which prefetching cannot shorten.

## 3. `[LodPrefetch]` (ts3native, thumbstall.cpp, default off)

- Call `0x5F130D` (state 10's call of `0x5DC800`, 16 bytes checked from `0x5F1302`, this build's rel32) is re-pointed at
  `LpSetup`: it calls `0x5DC800` with the same arguments, then:
  - Mode 2: for each compositor in the job's vector with `+0x96` and `+0x97` clear, at most `Max` (default 4, 1-8), calls
    `0x5FB890(1, 1, priority)`, the call state 11 would make on its turn. The later compositors' textures load while the
    first one loads and composites. State 11 then finds them asked or loaded and takes its own `+0x97` / `+0x96` branches.
  - Mode 1: measures only.
- `Steps=1` (both modes): the queue run's step call `0x6082F8` (14 bytes checked from `0x6082F2`) is re-pointed at
  `LpStep`, which calls `0x5FDEF0` unchanged and counts its return value and time.
- Log once a minute, `lodprefetch:`: jobs set up, compositors per job (0 / 1 / 2 / 3+), compositors asked early, already
  loaded or asked; composite steps per return value 0 / 1 / 2 / 3 / 4, step ms avg / max, steps of 5 ms or more.
- Unchanged: the same compositors, the same textures (the same keys and priority), the compositing order, the build
  slot `+0x68`, the nearest-camera pick and the job lists. Every Sim gets the same model, its later maps sooner. Memory: the
  same textures the job loads moments later, so no extra resources; the cap bounds how many load at once per job.
- Safe on mismatch: any byte difference at either site logs SKIP and leaves it alone; on detach both rel32 are restored.
  Steam 1.67 only: the five rows (`0x5DC800`, `0x5F1302`, `0x5FB890`, `0x5FDEF0`, `0x6082F2`) are 0 in
  `ts3addr-ea169.h` / `ts3addr-retail167.h` (SKIP there).
- Ini: `[LodPrefetch] Enabled=0 Mode=2 Max=4 Steps=1`. Selftest `TestLodPrefetch` (thumbstall-test.h). No counters.

Not built: asking for the textures of the next ready jobs (the brief's cross-job prefetch). Their compositors do not
exist until their own state 10, and making them early means running states 9 / 10 on a job that is not being built:
`0x5CFBC0` prepares the builder and `0x5DC800` writes the builder's slot tables (`+0x234` / `+0x244`, `0x5DD473`), and a
second state 10 would append to the same vector. Not safe without more RE.

## 4. Results (s832 / s833, CI run 46647389636, PR #813) [measured]

Same drive, 415 s per arm, two runs per arm, `[LodDrain]` Mode 1 for frame ms in every arm.

| arm | LOD 0-1 p50 / p90 / max ms | > 2 s | ready max | loading share of state 11 | load wait / job p50 / p90 ms | frame p50 / p99 ms | working set max |
|---|---|---|---|---|---|---|---|
| Mode 1 | 102 / 1002 / 4874; 102 / 1287 / 6525 | 12; 22 | 6; 7 | 27%; 25% | 164 / 318; 137 / 241 | 8.5 / 9.5-36.0; 8.5 / 9.5-30.5 | 1,831; 1,808 MB |
| Mode 2 | 97 / 1337 / 20505; 131 / 1305 / 5384 | 17; 18 | 7; 7 | 23%; 22% | 112 / 263; 117 / 224 | 8.5 / 9.5-36.0 (both) | 1,809; 1,816 MB |
| Mode 2 + `CacheOverflowBudget` 64 MB | 105 / 1652 / 5746; 121 / 1312 / 4110 | 29; 13 | 9; 5 | 18%; 20% | 87 / 174; 84 / 184 | 8.5 / 9.5-36.0; 8.5 / 9.5-29.5 | 1,909; 1,890 MB |

- Mode 2 asked 3.9 compositors per job early (`Max` 4); jobs have ~8.8 composites (`lodprefetch:` done composites / jobs).
  A job's texture wait fell by about a quarter (with the cache budget by ~45%), but LOD 0-1 job time did not move beyond
  run-to-run noise. Frame ms unchanged. lodprobe's PrivateUsage reads 1,622 MB in every arm (constant under Wine: not used).
- `Steps` (241k+ steps over 6 arms): returns 0 or 1 only, never 2 / 3 / 4; step 0.37-0.44 ms avg, 2-14 steps >= 5 ms per
  arm (max 14.6 ms); 31-34 steps (~13 ms CPU) per composite. The queue's run ends on its 5 ms slice (~3 frames per
  composite), and composites are posted one at a time (the next one at the SimService's next update). A per-tile GPU
  wait that ends the run (2 after the readback `0x5FDCB2`) does not happen in the stock game here: only Apex's
  CompositorReadback returns 2 [measured: 0 of 241k].

## 5. Status

Built, CI green (native jobs of run 46647389636), run in game s832 / s833: no visible gain. Keep default off; Mode 1
and `Steps` stay useful as measurements. The remaining levers are the queue slice while a Sim LOD composite is at the
front (docs/883's `[LodDrain]` boosted only on a backed-up ready list, < 1% of frames) and posting a job's next loaded
compositor in the same queue run; both cost frame time and are not built.
