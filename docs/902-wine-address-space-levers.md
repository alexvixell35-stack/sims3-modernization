# 902. Wine / Linux: what fills the game's 4 GB, and the levers that free it (2026-12-04, measured)

The Sims 3 runs as a 32-bit process. On SteamOS and other Linux handhelds the usual setup is a 32-bit (`i386`) Wine with
DXVK. There the game's 4 GB address space holds the game's Windows memory and also everything Wine's Linux side maps:
`.so` libraries, GPU buffer maps, audio shared memory and Linux thread stacks. When the largest free block runs out, the
game crashes or stalls in long sessions. This doc measures every owner (§2), ranks the levers that keep the same game
behaviour (§3), says how a player applies them (§4), and records the WoW64 Wine A/B (§5). No code change; all levers
are launch settings. docs/284 §7 covers `[Startup] DxDiagCache`, the biggest single lever. docs/66 is the Windows-side
budget and docs/191 has the first Linux numbers.

Setup: Steam Deck class AMD APU (Z1 Extreme, RADV), the Wine package's Wine 11.6 staging (i386), DXVK 2.7.1,
ts3native 0.36.308 with its shipped ini, Sunset Valley and Bridgeport, ts3agent `route_storm` or idle for 30 min.

## 1. Tools (local harness, not shipped)

- `/proc/<pid>/maps` copied every 60 s from launch to exit. Free VA and the largest free block are the gaps in the low
  4 GB. This is the real figure on i386 Wine: `VirtualQuery` reports Wine's Unix area as one fake 2 GB reserved block
  (docs/191).
- A small 32-bit helper run in the same prefix: `VirtualQueryEx` over the game, mapped file names, and every thread's
  stack range from its TEB (`DeallocationStack`..`StackBase`) with its start module. It is read-only.
- A classifier joins the two. File maps are grouped by path. Anonymous Linux maps inside a Windows region are classed as
  Windows memory (image copy, thread stack by start module, committed private, reserved only); the rest are Unix-side
  anonymous memory.
- The Windows-side owners come from ts3native `diag: mem` lines (`eaCom` EA heaps, `gcHeap` Boehm, `rc` ResourceCache,
  `stkRes`).

## 2. What fills the 4 GB (DxDiagCache=1 with sidecar, Steam launch, world +1 min -> +29 min, run s1220)

| Owner | MB at +1 min | MB at +29 min | Growth |
|---|---|---|---|
| Windows private committed: EA heaps (`eaCom` 556 -> 664), Boehm GC heap (353 -> 360), mimalloc, DXVK/driver private | 1618 | 1708 | **+90** |
| GPU buffer maps (`/dev/dri/renderD128`: Vulkan host-visible memory DXVK maps, chunks of 4-16 MB) | 159 | 164 | +5 |
| Unix-side anonymous rw: Linux pthread stacks (8 MB each, from `ulimit -s`), glibc malloc, driver | 125 | 133 | +8 |
| Thread stacks, Windows side: exe threads (`_beginthreadex`, 100 x 1 MB) | 99 | 100 | +1 |
| PulseAudio client shm pool (`/memfd:pulseaudio`, libpulse default `shm-size-bytes` 64 MiB) | 64 | 64 | 0 |
| Unix-side PROT_NONE (glibc guards, reserves) | 69 | 48 | -21 |
| PE images: Wine DLLs (file maps 40 + copied 27), game Bin (exe, asi, DXVK `d3d9.dll`: 16 + 24) | 107 | 107 | 0 |
| Wine pagefile sections (`tmpmap`: DXVK's managed-texture file pool, `d3d9.textureMemory` = 64) | 52 | 39 | -13 |
| Steam overlay (`gameoverlayrenderer.so` + its shm) | 26 | 26 | 0 |
| Thread stacks, Windows side: DXVK (20 x 1 MB: cs, submit, queue, frame, 16 shader compilers) | 20 | 20 | 0 |
| Vulkan driver libs (radv, loader, libdrm) 21, other Linux `.so` (libc, libstdc++, X11, systemd) 21 | 42 | 42 | 0 |
| Thread stacks, Windows side: other DLL and asi threads (ts3native 5, audio, xinput, harness probe 6) | ~20 | ~20 | 0 |
| Other prefix file maps 13, `[heap]` 9, audio libs 7, Wine Unix `.so` 5, shader cache index 4, locale 3 | 41 | 41 | 0 |
| **Free / largest free block** | **1642 / 1467** | **1562 / 1359** | **-80 / -108** |

With the shipped default `DxDiagCache=0` the Mesa GL stack adds 243 MB (`libLLVM` 168, `libgallium` 38, `libicudata` 32),
plus about 100 MB more Unix-side anonymous memory (GL driver heaps and about 15 more 8 MB Linux thread stacks).

Findings:
- **Only the Windows side grows.** Over 30 min the EA heaps gain +108 MB; ResourceCache use (257 -> 427 MB) sits
  inside them. The Linux side is flat (+5 GPU maps, +8 anonymous). Every Linux-side lever below is a fixed saving and
  does not slow the growth.
- **`[ThreadStack] ReserveKB=512` has no effect under Wine.** Every thread's stack is 1024 KB, including the 100 exe
  threads that ts3native's cap hooks (`thread stack: cap ReserveKB=512 ... hooked` is in the log). Wine rounds a thread
  stack reservation up to 1 MB. The cap only saves address space on Windows (docs/66 §6.3). This was measured on i386
  and on WoW64 Wine.
- The Mono GC heap is 353-360 MB and flat. It is measured only: GC settings belong to Rodney's agents.

## 3. Levers, measured (combined pair s1204: off vs on, 30 min idle, Sunset Valley and Bridgeport, direct launch)

The on arms had all three env levers below. They also had other arms' native and script fixes, which move Windows-side
memory by about -45 MB. So the per-lever MB comes from each lever's own maps, and the totals include that noise.

| # | Lever | How | MB gained (measured) | Side effects measured |
|---|---|---|---|---|
| 1 | `[Startup] DxDiagCache=1` (existing ts3native switch, docs/284 §7) | ts3native.ini; the first start writes the sidecar | **+370-381 free, +354-382 largest** over 30 min (s1220) | same VRAM answer; ticks and hitches equal |
| 2 | Linux thread stacks 8 -> 2 MB | `ulimit -s 2048` before Wine starts | **-117 MB** with the GL stack loaded (19 Linux threads x 8 MB -> 17 x 2 MB); about -24 MB with lever 1 (4 Linux threads left) | none seen in 2 x 30 min (LLVM, radv, pulse threads run on the smaller stacks) |
| 3 | PulseAudio shm pool 64 -> 2 MiB | client.conf `shm-size-bytes = 2097152` | **-62 MB** | game audio stream running, pw-top ERR (xruns) 0 at +1 and +29 min in all arms, same as off |
| 4 | DXVK shader compiler threads | `dxvk.numCompilerThreads = 4` | **-12 MB** (20 -> 8 DXVK threads) | hitches >= 200 ms SV 5 -> 4, BP 4 -> 4; tick p99 68 -> 70 / 78 -> 74 ms (noise) |
| 5 | Steam overlay off for this game (Steam game properties) | per-game Steam setting | 26 MB (from the maps, not A/B tested) | no overlay or Steam screenshots in game; on Steam Deck Gaming Mode check that the Steam / QAM buttons still work before you recommend it |

Pair totals (levers 2-4, with DxDiagCache=0 in both arms):
- Sunset Valley: +253 MB free / +197 MB largest free block at world +1 min, +290 / +274 MB after 30 min.
- Bridgeport: +214 / +178 MB at world +1 min, +221 / +230 MB after 30 min.

Sim ticks: avg 33.7 -> 33.8 ms (SV) and 34.4 -> 34.1 ms (BP), no tick >= 1 s, no crash, all arms quit cleanly.

Not worth it or no lever found:
- GPU buffer maps (160-190 MB): DXVK 2.7 no longer has a chunk-size option, and `maxMemoryBudget` limits device
  memory, not mapped memory.
- Shader cache index maps (4-10 MB): set by Steam's environment.
- Wine pagefile sections: already capped by `d3d9.textureMemory = 64` (docs/66 #4).
- Windows-side thread stacks: Wine's 1 MB floor, above.

## 4. Player how-to (i386 Wine package, The Sims 3 Collection style `start` script)

1. ts3native.ini: `[Startup]` `DxDiagCache=1`. This is the biggest gain (about +370 MB).
2. `Game/Bin/dxvk.conf` (next to `TS3W.exe`): add the line `dxvk.numCompilerThreads = 4`.
3. Create `game/home/.config/pulse/client.conf` in the package folder with the line `shm-size-bytes = 2097152`. The
   `start` script sets `HOME` to `game/home`, so this affects only the game. Players who launch another way can set
   `PULSE_CLIENTCONFIG=/path/to/client.conf` instead.
4. In the `start` script, under `ulimit -n 1048576`, add `ulimit -s 2048`. With a Steam launch option it is
   `bash -c 'ulimit -s 2048; exec "$@"' -- %command%`.

Undo: remove the lines and the file, and set `DxDiagCache=0`. Steps 2-4 together give about +190 MB with the default
ini, or about +100 MB on top of step 1.

## 5. WoW64 Wine (Wine 11.23 staging-tkg, new WoW64 mode; runs s1222-s1226 on a test copy)

- **A 32-bit (`#arch=win32`) prefix cannot run under a WoW64 Wine.** Wine refuses with "is a 32-bit installation, it
  cannot support 64-bit applications". The test needed a new 64-bit prefix with these brought over:
  - the game's registry keys (`Sims(Steam)`, `Electronic Arts`), imported with `/reg:32`;
  - the Wine DLL overrides;
  - DXVK's 32-bit DLLs in `syswow64`;
  - the game folder;
  - the Documents folder. Wine links `users/<name>/Documents` to the Linux `~/Documents`, so without this the game
    makes a fresh user folder there.
- With that in place the game starts, shows the menu and loads a world. DXVK 2.7.1 (`syswow64\d3d9.dll`) and audio work,
  and ts3native installs the same as on i386: the same single SKIP line.
- **Address space, world +1 min**, the same test copy and harness:

  | | Free VA | Largest free block |
  |---|---|---|
  | i386, DxDiagCache=1, direct launch | 1594 MB | 1429 MB |
  | WoW64, three runs | 2095-2414 MB | 2028-2048 MB |

  That is **+500 to +820 MB free and about +600 MB largest block** (Windows-side `VirtualQueryEx`; under WoW64 nothing
  Linux-side is below 4 GB). Under WoW64 no Linux library, Linux heap or Linux thread stack lives below 4 GB, so
  levers 2-4 do nothing there. `[ThreadStack]` still gives 1 MB stacks.
- **Stability: failed, 3 of 3 sessions ended early.**

  | Run | Setup | Result |
  |---|---|---|
  | s1225 | ts3native on, Wine picked its Wayland driver | crash 3 min into the world: a call to address 0 inside ntdll's exception dispatch, on an exe thread started through `_beginthreadex` |
  | s1226 | no ts3native | the game froze 13 min into the world (RSS flat, agent silent) |
  | s1227 | ts3native on, `Graphics=x11` as the i386 package uses | the game froze 3 min into the world |

  With i386 Wine, every arm of runs s1160, s1204 (4 arms), s1220 and s1222 ran 30 min without a crash. So ts3native is
  not the cause. The cause may be Wine 11.23's WoW64 mode, or the test harness: its Frida probe is injected into the
  game in every run, and a Frida agent inside a WoW64 process is untested here. Telling these apart needs a manual
  session without the harness.
- **Update 2026-12-21:** Proton 11.0 in WoW64 mode ran 2 of 2 Sunset Valley loads with no crash and a 2023 MB largest block; one of 2 Isla big-save loads crashed in S3SS (open); scripted setup and numbers in docs/2108.
- **Verdict: do not recommend WoW64 Wine to players yet.** The address-space gain is the largest of all levers, but the
  measured stability is not there. A player test without the harness (same new prefix, 1 h of play) is the next step.
  It needs a new 64-bit prefix: a 32-bit prefix cannot be converted in place.
