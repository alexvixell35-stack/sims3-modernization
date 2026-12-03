# 875: Create-a-Style pattern bin fill, `castfill`

2026-11-29 (UTC). EA code read with ilspycmd (UI.dll `CASCompositorController`, Sims3Metadata.dll `Pattern`), Roslyn
hot-logic-walker (0 hits on the compositor classes), Ghidra headless on TS3W.exe 1.67 for the native thumbnail path.
Measured in game (Sunset Valley new games, ts3agent `cast_bench`, runs s717/s718). Fix built, default ON since the 2026-12-03 import.

## 1. Question

Players report that Create-a-Style (CASt: the colour, pattern and material tool opened from Create-a-Sim and from
Buy/Build design mode) is slow. Is it EA or us, and can we fix it?

## 2. Where the time goes

[verified IL] Every pattern-category switch, the tool's first open and every refill run
`CASCompositorController.PopulateMaterialsBinGridTimeslicedTask` as a sim task. For each pattern of the category it
calls `UIUtils.GetCustomContentType`, `CompositorUtil.GetPatternThumbnail(category, id, null)` (and, on a miss,
`Pattern.GetCompositor` plus a second call that creates the thumbnail), `Pattern.GetComplate` (XML parse; the complate
cache is flushed at the end of every fill), `Pattern.GetComplateName`, `UIManager.LoadLayout("MaterialsGridItem")`,
`ItemGrid.AddItem`, then **`Simulator.Sleep(0)` after every tile**. The tool sets `Enabled = false` before the fill and
`true` only after the last tile, so it is locked for the whole fill.

[measured, s717] The sim frame in CAS and Buy is 33.3 ms (30 Hz). Warm per-tile work is about 1.5-2.5 ms (layout
0.6-1.1 ms, complate 0.3-1.1 ms, thumbnail lookup 3-14 µs). So EA's fill is bound by the frame pacing, not by the work:
a category of N patterns locks the tool for about N x 33 ms (Fabric 123 tiles = 4.1 s, Geometric 144 = 4.8 s, Theme 159
= 5.3 s). 1,032 patterns in 15 shown categories (plus 174 in "Old", never shown) on this all-packs install.

[verified IL] Two smaller EA flaws on the same path:
- `Pattern.GetComplateName(key)` (for the tile tooltip) runs `GetCompositorDataLazyInit`: it builds the pattern's whole
  `TextureCompositor` and `ExportData` just to read the name. The tooltip is used only when `mDebugTooltips` is set,
  and nothing sets it. The compositor cache it fills (`sBuiltCompositors`) is cleared by
  `CASCompositorController.Dispose` (`Pattern.FlushPatternCache`) on every CAS / Buy / Build exit, so every new visit
  rebuilds a compositor per tile shown.
- First visit to a category in a game session: the pattern thumbnails do not exist yet. [verified Ghidra, 0x7879B0 ->
  0xB38050] `ObjectDesigner.GetPatternThumbnail` keeps the thumbnails in a map in the ObjectDesignerService; a lookup
  without data returns 0 on a miss, a call with compositor data creates a 64 x 64 texture (size set to 0x40 at service
  +0x210 in 0xB38A90) and queues its render for the main thread. No erase path was found; [measured] after a CAS exit the
  thumbnails are still there (Buy fill: 0 misses), so they last the session. Cold cost [measured, castfill on]: about
  8 ms per tile (Fabric 1,962 ms first visit vs 992 ms warm; Theme 2,754 vs about 1,500).

Pattern clicks and colour changes are not slow [measured]: a pattern click is applied in about 30 ms in CAS and
150-260 ms on a Buy object; a colour change is applied on the next OnTick and rebuilt within a few frames.

## 3. EA or us

EA. Same actions in every arm, new Sunset Valley game each (s718, s717; ms until the tool is enabled again after the
fill, sim frames in brackets):

| CASt step | off: no ts3native, no ts3fixes | upstream defaults (native ci-46094846892 + ts3fixes, castfill off) | defaults + Faster CASt | defaults + `castfill` on | `castfill` + Faster CASt (s719) |
|---|---|---|---|---|---|
| CAS, Fabric 123 tiles, first visit | 4,173 (126) | 4,164 (127) | 4,165 (127) | **767 (25)** | 465 (16) |
| CAS, Fabric, second visit | 4,128 (126) | 4,163 (127) | 4,164 (127) | **499 (17)** | 467 (16) |
| CAS, Abstract 42 tiles | 1,475 (45) | 1,467 (46) | 1,466 (46) | **366 / 202 (13 / 8)** | 233 / 205 (9 / 8) |
| Buy, open on Wood 91 tiles | 3,324 (100) | 3,237 (99) | 3,234 (99) | **900 (29)** | 664 (21) |
| Buy, Fabric | 4,221 (127) | 4,133 (126) | 4,133 (126) | **501 (17)** | 563 (19) |
| pattern click, done (CAS / Buy) | 70-400 / 200-760 | 70-400 / 200-760 | same | same | same |
| colour change, done (CAS / Buy) | about 230 / 370 | about 230 / 370 | same | same | same |
| longest sim frame during clicks / colours | 41-48 | 41-48 | same | 34-48 | same |
| close | 120-170 | 90-170 | 120-190 | 120-170 | 105-160 |

- Off and upstream defaults are the same within 2 %: ts3native (resource cache, decompress, allocator) and the default
  ts3fixes switches do not make CASt slower. Every fill is exactly one tile per 33.3 ms frame plus 3-4 frames.
- The first and the second visit to a category cost the same in EA's fill: the cold work (about 8 ms a tile, §2) hides
  inside the 33 ms frame it waits for anyway.
- Pattern clicks and colour changes are fast in every arm; the slowness players see is the locked bin after every
  category switch and on the first open in Buy/Build (3.2 s on a 91-pattern category).
- Load time (start to main menu / to live mode): off 3 min 9 s (the harness waits 180 s for a ts3native log that the
  off arm does not write), defaults 33-36 s / 67-69 s, Faster CASt 36 s / 70 s, castfill 40-43 s / 73-77 s (one run each;
  castfill acts only in CASt, so the spread is noise).

## 4. Fix: `castfill` (ts3fixes `CastFill.cs`, tuning `kCastFill`, default ON since the 2026-12-03 import)

The hook (swap of `PopulateMaterialsBinGridTimeslicedTask`) runs the same loop with the same tiles, order, data and
thumbnails and the same end steps (select the current material, "no content" text, `Enabled = true`, complate flush),
but (1) yields only once 15 ms of tile work ran in the current frame (under half of the 33 ms frame), and (2) asks for
the name only when `mDebugTooltips` is set (identical result: `AddMaterialBinGridItem` ignores the tooltip otherwise; a
pattern whose thumbnail is missing still builds its compositor through `Pattern.GetCompositor`, as before). The saved
colour / favourite part (ColorInfo presets) is EA's loop unchanged, one per frame with its wait for ObjectDesigner.
Off: the original runs. Counters 5120 fills, 5121 tiles, 5122 yields, 5123 name builds skipped. Repro `cast-fill`,
agent step `cast_bench {where: cas|buy}`.

## 5. Faster CASt (third-party, zoe22, ModTheSims)

What it does [verified, decompiled for review only, nothing of it is in this repo]: one script class. On
`World.OnStartupApp` it walks every pattern category, including the hidden "Old" one (174 patterns), and for each pattern
asks for the native CASt thumbnail; on a miss it builds the pattern's compositor (`Pattern.GetCompositor`) and creates
the thumbnail. No method swaps, no overridden resources, no tuning (its `kPreLoadPatterns` tunable is never read). On an
exception it shows a message box.

(a) Conflicts: none found. It touches nothing ts3fixes hooks (`castfill` replaces only the fill task body and asks for
the same thumbnails), no NRaas class (ErrorTrap / Overwatch do not touch CASt), and no ts3native hook site: the
thumbnails are created by the game's own ObjectDesigner code path that the fill would run anyway.

(b) Measured (s718 and s719, one new Sunset Valley game per arm, same actions; an agent probe `cast_thumbprobe` read
back 858 of 858 shown-category thumbnails present at live mode with the mod, 0 of 858 without): every fill time with Faster CASt equals upstream
defaults within 1 % (Fabric 4,165 vs 4,164 ms, Buy Wood open 3,234 vs 3,237 ms). Load to main menu 36-37 s vs 33-36 s, to
live mode 70-71 s vs 67-69 s (two runs each): the preload costs about 1-2 s of loading screen. Address space after 5 min in live mode: committed 1,977 vs 1,972 MB, largest free block 3 vs
2 MB (both arms already under the Error 12 warning line on this heavy test setup, so neither changes the #40 budget
measurably).

Why it does not help: in EA's fill every tile waits one 33 ms sim frame anyway, and the cold per-tile cost it removes
(thumbnail + compositor, about 8 ms) hides inside that wait. The work it moves to startup runs on the script side at
`OnStartupApp` (the 1-2 s above). It also builds the 174 hidden "Old" patterns that no bin shows.

(c) Our switches and native: none help or hurt its preload. `castfill` is what makes the thumbnails matter: with the
frame wait gone, the cold first visit is the remaining cost (CAS Fabric 767 ms cold vs 499 ms warm), which a preload
would remove: with both, CAS Fabric first visit 465 ms (castfill alone 767), Buy open on Wood 664 ms (900).

(d) Recommendation: our approach is better. `castfill` removes the 33 ms-per-tile lock (4.2 s to 0.5-0.8 s on 123
patterns) with no startup cost; Faster CASt alone saves nothing measurable. It is safe to keep alongside, and with `castfill` on it
saves another 0.2-0.3 s on the first visit to each category per session for 1-2 s more loading screen and about
1,000 resident 64x64 thumbnails. Next lead if wanted: our own lazy warm-up of the shown categories after live mode
starts, inside `castfill`'s frame budget (no startup cost, no "Old" patterns); not built.

## 6. Proof status

- Built and checked: swap-stack-audit, fix-repro-check, check-live-map, `pr-preflight --base upstream/main` clean.
- Measured on, one game each (s717 with an 8 ms budget, s718 with the shipped 15 ms): same tiles in the same order,
  tool enabled at the end, pattern clicks and colour changes unchanged, longest sim frame during the fill 34-48 ms
  (as off). Counters 5120-5123 count fills, tiles, yields and skipped name builds.
- Not yet: a player check of the tooltips and favourites/saved colours (no saved colours exist in the test game, so
  the ColorInfo part ran zero times; it is EA's code unchanged). Status: **measured, not player-proven**.
