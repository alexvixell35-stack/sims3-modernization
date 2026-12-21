# 2108. Linux: run the game in a Proton WoW64 prefix (scripted setup, 2026-12-21, measured)

On Linux the usual setup is a 32-bit (`i386`) Wine prefix with DXVK. There, the game's 4 GB address space also holds
everything on Wine's Linux side: `.so` libraries, Linux heaps and thread stacks, GPU maps and audio shared memory
(docs/902 §2). Wine's new WoW64 mode runs the same 32-bit game on a 64-bit Wine, and the Linux side then lives above
4 GB. docs/902 §5 tried this with a Wine 11.23 staging build and it failed: 3 of 3 sessions crashed or froze. This doc
uses **Proton 11.0** in WoW64 mode instead. The largest free block nearly doubles. 3 of 3 Sunset Valley loads ran with
no crash, but 1 of 2 big-save loads crashed in a third-party mod (§1), so long sessions are not proven yet.

`tools/setup/proton-wow64.ts` builds the new prefix from the player's existing install and the Proton that Steam has
already installed. It has a dry-run mode and a rollback.

## 1. Results (Sunset Valley, 10 min live each, 2 loads per arm)

Setup: an AMD handheld APU (RADV) on SteamOS, a test copy of a Wine-package install (The Sims 3 Collection style
`start` script), DXVK 2.7.1, ts3native 0.36.311 with its shipped ini, the ts3fixes and ts3agent packages, and the test
harness's idle phase. The i386 arm uses the package's Wine 11.6 staging. The WoW64 arm uses Proton 11.0's
`files/bin/wine` with `WINEARCH=wow64` and the prefix this script builds.

| Arm | Load | Free VA | Largest free block | Committed | Tick avg / p95 / p99 / max (ms) | Ticks > 250 ms | Crash |
|---|---|---|---|---|---|---|---|
| i386, load 1 | 45 s | 1260 MB | 1079 MB | 1931 MB | 36.2 / 59 / 110 / 605 | 11 | no |
| i386, load 2 | 28 s | 1287 MB | 1099 MB | 1926 MB | 33.6 / 37 / 65 / 281 | 1 | no |
| WoW64, load 1 | 30 s | 2205 MB | 2023 MB | 1856 MB | 33.5 / 35 / 45 / 544 | 2 | no |
| WoW64, load 2 | 28 s | 2176 MB | 2023 MB | 1884 MB | 33.5 / 35 / 53 / 262 | 1 | no |

- **The address-space gain is about +900 MB free and +930 MB in the largest block.**
  - i386 figures come from `/proc/<pid>/maps`, the real figure there: `VirtualQuery` shows Wine's Linux area as one
    fake 2 GB reserved block.
  - WoW64 figures come from a Windows-side `VirtualQueryEx` walk.
  - Linux-side memory below 4 GB is 456-478 MB on i386 and 104 MB under WoW64.
- Ticks and load times are the same or better. One 10-minute idle per load is too short to judge hitches; treat those
  columns as "no regression seen".
- Under WoW64 the same ASI loader (`wininet.dll`), ts3native and the game's own d3d9 path through DXVK load. The ts3native
  log has the same OK lines as on i386.
- These are 10-minute idle sessions. docs/902 §5's failures came at 3-19 min with a different Wine, so a long play
  session is still the real test.

**Isla Paradiso, big save (ts3phase-reload), 10 min live, 2 loads per arm:**

| Arm | Load | Largest free block | Tick avg / p95 / p99 / max (ms) | Ticks > 250 ms | Result |
|---|---|---|---|---|---|
| i386, load 1 | 26 s | (not read from Linux maps) | 34.0 / 37 / 75 / 536 | 14 | ok |
| i386, load 2 | 26 s | (not read) | 34.0 / 38 / 83 / 623 | 14 | ok |
| WoW64, load 1 | 26 s | 2023 MB | 33.9 / 36 / 69 / 465 | 7 | ok |
| WoW64, load 2 | 27 s | 2007 MB at +6 min | - | - | **crash at +5 min** |

- The WoW64 crash was an access violation inside Sims3SettingsSetter.asi, a third-party mod installed in the test Bin.
  It read through a garbage pointer, and address space was not short: the largest block was 2007 MB.
- It happened once, and S3SS did not crash in the two i386 Isla loads. Whether WoW64 plays a part is open, so this setup
  is **not yet a recommendation for long sessions**.
- A third WoW64 Sunset Valley load, on a prefix built by the script itself, ran 10 min live with no crash (largest block
  2023 MB).

**More Isla loads, and the stock Apex 4.0.1 bridge (2026-12-21, one load each, 10 min live):**

| Arm | Free VA | Largest free block | Committed | Tick avg / p95 / p99 / max (ms) | Ticks > 250 ms | Result |
|---|---|---|---|---|---|---|
| WoW64 | 2101 MB | 1991 MB | 1969 MB | 33.7 / 35 / 63 / 392 | 2 | ok |
| WoW64, S3SS removed | 2093 MB | 2013 MB | 1979 MB | 33.8 / 35 / 61 / 428 | 5 | ok |
| WoW64 + stock Apex 4.0.1 + RTX Remix bridge (DXVK x64 in the 64-bit server) | 2051 MB | 1678 MB | 1876 MB | 34.0 / 35 / 69 / 506 | 9 | ok |

- **WoW64 on Isla: 3 of 4 loads clean.** One S3SS-off load cannot settle whether the S3SS crash is WoW64-related.
- **The bridge works under Proton WoW64.**
  - The bridge server starts (`bridge64.log`), Apex Radiance loads, and ts3native and the agent run.
  - Committed memory is 93 MB lower than WoW64 alone, but the largest block is 313 MB smaller (bridge reservations).
  - It needed one prefix change: the Wine package forces `d3dcompiler_47=native` while the native file is missing, so
    `ApexRadiance.asi` (which imports `D3DCOMPILER_47.dll`) did not load and its error dialog blocked start-up. With
    `d3dcompiler_47` set to `builtin` (Proton's own) it loads.
- This bridge run used **stock Apex 4.0.1**, not our fork build.

## 2. The two gotchas (both handled by the script)

1. **Proton's `wine` run directly does not install vkd3d.**
   - The `proton` script normally copies `files/lib/vkd3d/*` into the prefix. Without them, the game's `ddraw.dll`
     cannot load `wined3d.dll`, and TS3W.exe fails at startup (`c0000135`, "An error occurred").
   - The script copies Proton's own `libvkd3d*.dll`: the i386 ones into `syswow64`, the x86_64 ones into `system32`.
   - The script uses Proton's `wine` rather than the `proton` script so that the game keeps its own launch folder and
     the package's `HOME`.
2. **The Documents folder.**
   - A Wine-package prefix often sets the `Personal` shell folder to a folder that does not exist, for example
     `%USERPROFILE%\Documents_Multilocale`. The game then falls back to `users/Public/Documents`, where the saves, Mods
     and settings live.
   - A new Proton prefix points `Personal` at `steamuser\Documents`, so the game makes an empty user folder there and
     loads with no mods.
   - The script copies the old prefix's `Personal` value. It also links the old Documents folder when that folder
     exists, and links `users/Public/Documents/Electronic Arts`.

## 3. How to use it

```
node tools/setup/proton-wow64.ts setup --game "<install folder>" --dry-run   # print every step, change nothing
node tools/setup/proton-wow64.ts setup --game "<install folder>"             # build game/prefix-wow64 and start-wow64
./start-wow64                                                                 # in the install folder: start the game
node tools/setup/proton-wow64.ts rollback --game "<install folder>"          # delete what setup wrote
```

`<install folder>` is the folder that holds `game/prefix`, the old 32-bit prefix. Options:
- `--proton <folder>`: default is the newest `Proton 11+` in the Steam library.
- `--prefix <folder>` and `--launcher <file>`: other places for the new prefix and its start script.
- `--desktop WxH|none`: default is the `start` script's windowed resolution.

What `setup` does:
1. Builds a new 64-bit prefix (`WINEARCH=wow64 wineboot -i`).
2. Links the game folder and every other non-system `drive_c` folder of the old prefix.
3. Brings over the user folder (see §2).
4. Imports the game's registry keys (`Electronic Arts`, `Sims*`, `DirectX`) through the 32-bit `regedit`, so they land
   in `Wow6432Node`. It also imports the Wine DLL overrides, Direct3D, X11 and driver values, and sets `Graphics=x11`
   when the old prefix names no graphics driver, as in the tested setup.
5. Copies every native (non-Wine) 32-bit DLL from the old `system32` into `syswow64`: DXVK, d3dx9 and the like.
   A DLL override that forces `native` (no builtin fallback) for a DLL with no native file (missing, a broken link, or
   only a Wine stub, in both the old `system32` and the game folder) is set to `builtin`, and the script logs which ones.
   The Wine package tested here forces `d3dcompiler_43` and `d3dcompiler_47` this way, and without the fallback
   `ApexRadiance.asi` does not load (§1).
6. Copies Proton's vkd3d DLLs.
7. Writes `start-wow64`.

The old prefix is only read, never changed. The old `start` keeps working, and `rollback` deletes only the new prefix
(it carries a marker file) and the launcher. The links point into the old prefix, and deleting a link never deletes
its target. The script refuses to run while TS3W.exe runs in either prefix.

## 4. Windows

Nothing to do. On 64-bit Windows, TS3W.exe is already Large Address Aware and gets the full 4 GB, and Windows maps
nothing of its own into the game's low 4 GB the way i386 Wine does. The Apex RTX Remix bridge setup (64-bit server with
DXVK x64) is the same on Windows as the one tested here (§1: stock Apex 4.0.1 runs under Proton WoW64).

## 5. Licensing

The script ships no binaries and downloads nothing. Every file it copies or links comes from what the player already
has: the game install, the old prefix (its DXVK and d3dx9 DLLs) and the Proton that Steam installed (its vkd3d DLLs).
No Proton, DXVK, Apex or EA files are in this repository.

## 6. Not tested here

- Long play sessions (1 h+); more big-save loads (§1).
- The Apex bridge under WoW64 with our fork build, and over long sessions (one stock 4.0.1 load ran, §1).
- Proton Experimental and Proton versions other than 11.0.
- Installs whose game sits under `Program Files`: the script links those, but only the `C:\The Sims 3` layout ran.
- Steam-launched installs, where the game runs in Steam's own Proton prefix: this script is for Wine-package installs
  with their own prefix.
- Non-AMD GPUs.
