# 284. DxDiag VRAM cache at start-up (`[Startup] DxDiagCache`)

2026-11-17, branch `feature/dxdiag-skip-1117`, ts3native 0.36.270-ddc1. Run in game and on by default since 2026-12-28 (§5, §6). Ledger §504. Counters v207.
Follows docs/270 §39 (who holds the COM proxy that blocks rewind snapshots) and docs/37 C4 (skip DxDiag at start-up).

## 1. Problem

At every launch `DeviceCaps_Probe 0x613CB0` calls `VRAM_DxDiag 0x612640` (one caller, `call` at `0x613EA6`) [verified: a byte
scan of `.text` finds no other call, jmp or pointer to it]. `IDxDiagProvider::Initialize` took 60 s on the test laptop in a probe
with the game's exact calls [measured, docs/270 §39], and its WMI work keeps a combase ping-loop worker busy ~5.3 min after the
release, which makes rewind snapshots wait or refuse. The answer is a number the game stores at DeviceConfigManager +0xC4
(`mov [ebx+0xC4], eax` at `0x613EAE`); `[Verify]` reads it back as `vramMB`.

## 2. What VRAM_DxDiag does [verified, Steam 1.67 disassembly]

cdecl, one argument (the `D3DADAPTER_IDENTIFIER9*` of `DeviceCaps_Probe`, read at `[esp+0x2BC]` after the frame), returns MB:

1. `CoInitialize(NULL)` (IAT `0xF95AAC`); `CoCreateInstance(CLSID_DxDiagProvider {A65B8071-...}, NULL, INPROC, IID_IDxDiagProvider)`
   (IAT `0xF95AA8`); failure: return 0.
2. `Initialize({dwSize 0x10, dwDxDiagHeaderVersion 0x6F, bAllowWHQLChecks FALSE, pReserved NULL})`, `GetRootContainer`,
   `GetChildContainer(L"DxDiag_DisplayDevices")`, `GetNumberOfChildContainers`; any failure: 0.
3. Per child (`EnumChildContainerNames(i, name, 256)`, `GetChildContainer`; a failure skips the child): GUID buffer = GUID_NULL
   (`0xFF6D80`), `GetProp(L"szDeviceIdentifier")`, when it is a BSTR `IIDFromString` (IAT `0xF95AB0`, result not checked); compare
   16 bytes with identifier +0x438 (`0x611770`). On a match: `GetProp(L"szDisplayMemoryEnglish")`, BSTR, narrowed (`0x4F3CC0`),
   non-empty, `_atoflt` (MSVCR80) returns 0, then `0x406800` (round, minus 1 if it rounded up: truncation) and
   `((MB + 4) << 20) & 0xFF800000` (label `0x6128C5`); the loop stops at the first match whether or not the memory string was
   usable (an unusable one leaves 0).
4. Releases, then `CoUninitialize()` (IAT `0xF95AB8`; docs/270 §39 said "never uninitialized": corrected here), return value `>> 20`.

So the result is a pure function of the DxDiag display-device strings and the D3D9 adapter GUID. Under the RTX Remix bridge the
adapter is the bridge's fixed identity (`DeviceConfig.log`: "Geforce GTX 580", device 0x1080, driver 32767.65535.65535.65535,
GUID 019674C3-...), which no DxDiag device has, so the game reads 0 [measured: `vramMB` 0 in 58 `[Verify]` readouts in probe-out (DXVK and bridge runs, none from plain d3d9);
inferred for the cause] and `GraphicsRules.sgr` gives `Texture memory: 1024MB <<OVERRIDE>>`.

## 3. Switch

`[Startup] DxDiagCache` (ts3native.ini, default 1; `dxdiagcache.cpp`, shared code `dxdiagvram.h`). A 5-byte `jmp` over the
function's first instruction (12 prologue bytes checked first) to `DdcHook`, which keeps the `CoInitialize(NULL)` ...
`CoUninitialize()` pair and then:

| Value | Behaviour |
|---|---|
| 0 | not hooked: the game's own query (vanilla) |
| 1 | cache: replay step 3 on the strings in `<Bin>\ts3native-vram.ini`; missing or stale sidecar: one real query (same calls and arguments, `DdcEnum`), written to the sidecar |
| 2 | zero: return 0 without DxDiag (the game's no-match answer; what it reads under the bridge anyway) |
| 3 | refresh: as 1 but always probes and rewrites the sidecar (queue miss arm; troubleshooting) |

`[Rewind] Park=1` (test-only) forces 2 whatever the value: rewind runs never start the ping loop.

**Sidecar** `ts3native-vram.ini` in Bin, next to `ts3native.ini` (never in a save, never in Documents): `[DxDiag] Sig`,
`ProbeMs`, `By` (game | helper), `Devices`, `Dev<i>=<szDeviceIdentifier or ->|<szDisplayMemoryEnglish>`. Sig is written last,
so a cut-short write is a miss next time.

**Another adapter (2026-12-28).** The key below does not change when a laptop runs the game on its other card, or with and
without the RTX Remix bridge, but the adapter GUID the game asks for does (with the bridge `{ED1D0C0B-73FC-...}` on the test laptop, which is not in DxDiag's
list). A replay could then answer "no match" (0) for a card the file
does not hold. The game's own query now writes the GUID it was asked for (`Asked=`); a start that asks for another one, which is
not in the rows either, runs the query again. A file from the helper has no `Asked=` and is trusted as before.

**Cache key** (`DdcSig`, FNV-1a 64): every display-class driver key under
`HKLM\SYSTEM\CurrentControlSet\Control\Class\{4d36e968-...}` (`MatchingDeviceId` = PCI vendor/device/subsys/rev, `DriverVersion`,
`DriverDate`), installed RAM in 256 MB steps (WDDM's `szDisplayMemoryEnglish` is dedicated + shared, and shared follows RAM),
and the Windows build + UBR. No WMI, no D3D. Not `GetAdapterIdentifier` as first proposed: under the bridge the game's adapter
identity is fixed and would never see a real driver update; the GPU GUID itself is not part of the key because the replay
matches it on every start anyway.

**Log** (ts3native.log): `DxDiag cache: DxDiagCache=1 (cache), sidecar ts3native-vram.ini` at install, then one line per start:
`DxDiagCache: hit -> 0 MB (mode 1, 2 device(s), sig ..., sidecar by helper) in 3 ms, ~61234 ms saved` (paths: hit, miss probed
and written, miss failed, zero). Counters v207 at 0x6580: `ddcMode`, `ddcPath` (1 hit, 2 miss written, 3 miss failed, 4 zero),
`ddcMB`, `ddcSavedMs`.

**EA 1.69:** no decrypted EA exe on hand for the address (docs/232); `0x612640` has a 0 row in `ts3addr-ea169.h`, so the EA
build logs `SKIP DxDiag cache ... no EA 1.69 address` and the game runs its own query.

## 4. Harness (Rodney 2026-11-17: the real query once per clone/install, never per test launch)

- `native/ts3native/out/dxdiag-vram.exe <Bin dir> [--force] [--check]` (built by `build.cmd`, 32-bit): the same DxDiag query
  outside the game, writes the sidecar (`By=helper`); a current sidecar returns at once. Prefer this over a game launch: the
  asi replays the same strings, so the answer is the game's.
- `tools/harness/game-exe.ts ensureVramSidecar()` runs it; called by `install-fixes.ts` (native-patches) and by every
  `turbo-compat.ts state` (all Bin states); `node tools/harness/game-exe.ts --vram` by hand. turbo-compat keeps the sidecar on
  restore (`KEEP_CACHE`, a machine cache, not a Bin change).
- `queue.ts` `lightIni`: every harness job gets `Startup.DxDiagCache=1` next to `CrashForensics.Light=1` (release-asi and
  `releaseDefaults` jobs stay as shipped); a job sets it 0 for the vanilla query. Without a sidecar the first launch probes once.

## 5. Queue (correctness, passed 2026-12-28)

Result (Steam 1.67.2, laptop with an RTX 4070 and an AMD iGPU, menu starts, `devcfg-check.ts` against the off arm of the same
queue):

| Setup | Arm | DeviceConfig.log | Query |
|---|---|---|---|
| Apex with the RTX Remix bridge | off | baseline (249 lines) | the game's own, answer 0 MB |
| | refresh (mode 3) | the same 249 lines | 1 query, file written |
| | hit, two starts | the same 249 lines | none, 2-3 ms |
| | the file asked for another adapter (`Asked=` changed by hand) | the same 249 lines | "miss, probed and written" in 5.2 s |
| DXVK, no Apex | off, refresh, hit, hit | the same 249 lines in all four | refresh 4.3 s, hit 2-3 ms |
| Windows' own Direct3D 9, no Apex | off, refresh, hit, hit | the same graphics lines; 8 lines of the sound options differ from the first start, also with the real query (the test tool mutes the game) | refresh 4.7 s, hit 2 ms |

The answer is 0 MB in every setup on this laptop: DxDiag never lists the adapter that the game uses. A start with a real number
was only compared on Wine (§7: 528 MB with the query and with the file).

Launch to menu: off 62.5 and 63.3 s, refresh 61.2 s, hit 59.4 and 54.6 s (the harness looks every few seconds). In 198 earlier
test starts without a usable sidecar the query took 3.7 to 8.3 s, 4.5 s at the median, not the 60 s of §1.

The original plan:

`tools/harness/queues/dxdiag-cache-correct-1117.json` (rewind false except the Park pair, noiseCheck false, menu starts):
off (DxDiagCache 0, `devcfg-check.ts --record`), on miss (3), on hit (1), Park pair (Park=1, two jobs with rewind auto):
DeviceConfig.log stable lines equal to the off arm in every arm (`tools/harness/devcfg-check.ts`), the log line per path,
`row.startMs` per arm (launch to menu). Pass: same DeviceConfig lines; hit arm startMs about 60 s below off; Park arm `zero`
line; the second Park job's rewind settle shows no "settle ping loop" line in the queue log (needs bugfix/rewind-com-roid-1117
merged for the line).

## 6. Default

On since 2026-12-28. The rule was: propose `DxDiagCache=1` in the release ini once the queue shows (a) DeviceConfig.log identical off vs
hit and (b) ~60 s less to the menu. The answer is the game's own by construction (same strings, same decision), so the risk is
a stale sidecar; the key covers driver, GPU, RAM and OS changes. Mode 2 stays test-only (outside the bridge 0 means the sgr
fallback, which can change presets on plain d3d9).

Note (probe `0x6135E0`, docs/51 §508): `Cores:` in DeviceConfig.log depends on the process affinity at launch (EA sets and restores the mask while probing, racing the harness pin), so the menu-ddc jobs run `pin:false` and `devcfg-check.ts` should treat `Cores:` as unstable; nothing EA sizes depends on 6 vs 8.

## 7. Wine / Linux: the hit also keeps the GL stack out of the 32-bit address space (2026-12-03, measured, run s1160)

Under Wine, DxDiag's display node is filled by Wine's `dxdiagn.dll`, which asks DirectDraw for the video memory; DirectDraw
is `wined3d`, which brings up OpenGL: Mesa's `libLLVM` (168 MB), `libgallium` (38 MB), `libicudata` (32 MB), `libEGL_mesa`,
`libgbm` and a render node map. This is the GL stack docs/191 found ("`TS3W.exe` imports `DDRAW.dll`"): the import alone
maps `ddraw.dll` / `wined3d.dll` / `opengl32.dll` but no Mesa library; the load happens inside `VRAM_DxDiag`.
`VRAM_QueryDirectDraw 0x612130` is not involved: its one call (`0x613E97`) is behind the Cider check `0x58E110` and never
runs on Wine (docs/40 §1).

Run s1160 (Steam Deck class AMD APU, Wine 11.6 staging + DXVK, ts3native 0.36.308, Sunset Valley, ~3 min in live mode,
`/proc/<pid>/maps` polled every 50 ms from launch to exit, `tools/harness/linux-address-space.py` in world):

| Arm | DxDiagCache | VRAM answer | GL stack | Free VA (Linux maps) | Largest free block | Unix-side mapped |
|---|---|---|---|---|---|---|
| miss (= vanilla query) | 1, no sidecar | 528 MB | `dxdiagn.dll` at +0.89 s, `libLLVM`/`libgallium`/`libicudata` 53 ms later, mapped until exit | 1247 MB | 1082 MB | 477 MB |
| hit | 1, sidecar | 528 MB | never mapped (launch to exit) | 1632 MB | 1461 MB | 216 MB |

So on Wine the hit gives **+385 MB free and +379 MB largest free block** in world (one sample per arm; the libraries are
~245 MB of it, the rest is the GL driver's own maps), with the same VRAM answer, so the same `GraphicsRules.sgr` result.
Nothing else maps the GL stack later in the hit arm (world load, live mode, quit). The miss arm pays it once, at the launch that
writes the sidecar. A separate VRAM source for Wine (DXGI or `GetAvailableTextureMem` through DXVK) was not built: it would
change the answer (528 MB is wined3d's figure), while the sidecar replays the game's own one.

### 7.1 30-minute confirmation (2026-12-03, run s1220)

Same machine and stack as above, both arms launched through the Steam shortcut as a player does (Steam overlay and the
harness's Frida probe attached in both), ts3native 0.36.308, Sunset Valley, `route_storm` (40 NPC route pushes every 30 s)
for 30 min after the world load. `/proc/<pid>/maps` sampled every 60 s (free and largest free = gaps in the low 4 GB;
Linux-side = `.so` files + `/dev/dri` maps); sim ticks from ts3agent `tick_stats`, hitches from `hitch_watch` (>= 100 ms).

| | DxDiagCache=0 (vanilla query) | DxDiagCache=1, sidecar written beforehand by `dxdiag-vram.exe` |
|---|---|---|
| VRAM answer | 528 MB | 528 MB (`DxDiagCache: hit`, 2 ms) |
| Free VA, world +1 min -> +30 min | 1265 -> 1183 MB | 1646 -> 1553 MB |
| Largest free block, +1 -> +30 min | 1085 -> 1005 MB | 1467 -> 1359 MB |
| Linux-side mapped, +1 -> +30 min | 476 -> 484 MB | 215 -> 220 MB |
| Threads | 156-158 | 146-148 (no Mesa GL / gallium threads) |
| Sim tick avg / p95 / p99 / max | 34.1 / 45.1 / 77.1 / 386 ms | 34.0 / 45.1 / 77.1 / 578 ms |
| Ticks >= 250 ms / >= 1 s | 10 / 0 | 9 / 0 |
| Hitches >= 100 / >= 200 / >= 500 ms | 217 / 22 / 0 | 207 / 19 / 1 |
| Crashes, exit | none, clean quit | none, clean quit |

So the gain holds for the whole session: **+370 to +381 MB free and +354 to +382 MB largest free block** at every sample
from world load to +30 min, the Linux side stays ~264 MB smaller, and both arms lose address space at the same rate
(-82 / -93 MB free over 30 min, mostly EA heap growth on the Windows side: `eaCom` 556 -> 664 MB). Tick times match;
the one 578 ms tick in the hit arm is a single outlier (p99 identical), not a trend. One run per arm.
