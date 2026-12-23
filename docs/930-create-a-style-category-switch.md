# 930: Create-a-Style category switch and colour pick, `castquick`, `castcolornow`

2026-12-03/04 (UTC). EA code read with ilspycmd (UI.dll `CASCompositorController`, `ColorPicker`; Sims3Metadata.dll
`Pattern`, `Complate`). Follows docs/875 (`castfill`). Measured in game with ts3agent `cast_bench` (runs s1240-s1243,
one new Sunset Valley game each, Buy-mode design tool on a dining chair, switches flipped at run time with `patches`;
native ci-46837677584 = 0.36.308-m395 with its ini, ts3fixes upstream main defaults otherwise).

## 1. Report

A player: "whenever you switch between pattern category the patterns load their sweet time" (Create-a-Style). The
player has the third-party Faster CASt script mod installed; its effect counts as the baseline here.

## 2. Is castfill in the player's build?

No release has it. `castfill` (docs/875) reached upstream main on 2026-12-03 (commit f3da02ed, #840), after the v0.3.3
tag and after every v0.3.3-exp pre-release; none of those trees has `CastFill.cs`. On v0.3.3 or older a player runs EA's
fill: one tile per 33 ms sim frame with the tool locked (Fabric 123 tiles = 4.1 s). On main the switch does reach its
call site: the first open, every category switch and every refill run `PopulateMaterialsBinGridTimeslicedTask`
(`OnMaterialsComboBoxChanged` -> `PopulateMaterialsBinGrid(bool)`, one overload, one task), in CAS and in Buy/Build
design mode alike [verified IL; measured: counters 5120-5123 move on every switch].

## 3. Faster CASt (third-party, black box)

What it does, from its description and docs/875 §5 (its code was not read for this work): at game start it creates the
CASt thumbnail of every pattern, so the first visit to a category per session needs no thumbnail render. It does not
change the fill itself. Installed as a package in Mods for s1241-s1243 only, removed after each run (Bin pair and Mods
restored and checked).

## 4. Measured (ms until the tool is enabled again; Buy design tool; sim frames in brackets)

| Step | EA, no Faster CASt (s1240) | EA + Faster CASt (s1241, s1243) | castfill + Faster CASt (s1241, s1243) | castfill + castquick + Faster CASt (s1243) | castquick, no Faster CASt (s1240, v1 = budget only) |
|---|---|---|---|---|---|
| Fabric, 123 tiles | 4,132-4,246 (126) | 4,134-4,260 (126) | 463-532 (16-18) | 249-300 (9-11) | 330-368 (12-13) |
| Geometric, 144 | 4,833-4,868 (148) | 4,834-4,868 (148) | 533-600 (18-20) | 287-368 (10-13), once 514 | 367-400 (13-14) |
| Theme, 159 | 5,337-5,367 (163) | 5,335-5,367 (163) | 600-665 (20-22) | 368-403 (13-14) | 403-468 (14-16) |
| Abstract, 42 | 1,432-1,434 (45) | 1,467 (46) | 199-233 (8-9) | 112-134 (5-6) | 135-167 (6-7) |
| Wood revisit, 91 | 3,070-3,100 (95) | 3,099-3,101 (95) | 337-372 (12-13) | 208-234 (8-9) | 266-272 (10) |
| colour pick, applied / done | 187-201 / 345-400 | 187-202 / 376-424 | 190-201 / 366-401 | with castcolornow: 23-34 / 200-235 | - |
| pattern click, done | 156-253 | 150-264 | 151-264 | 176-265 | 178-265 |
| sim frame during fills (avg) | 33.3 | 33.3 | 33.3 | 33.3 | 33.3 |

- Faster CASt alone changes no category switch in these runs (EA's fill waits one frame per tile anyway; the
  thumbnails it makes are also made by the first EA pass, so later passes are warm in every arm).
- With Faster CASt on, castfill takes a switch from 4-5 s to 0.5-0.7 s; castquick on top takes it to 0.25-0.4 s
  (another 35-45 %), with the average sim frame unchanged at 33.3 ms. Tile work per fill is 128-141 ms in both
  (counter 5362), so the rest is frames, which castquick cuts.
- castcolornow: a finished colour pick shows in 2-34 ms instead of 187-202 ms, done 200-257 ms instead of 361-424 ms;
  longest frame during colour steps 34-35 ms (same as off).
- No script errors, no exception lines in ts3native.log in s1243 (both third-party mod and our switches on).
  Compatibility: Faster CASt has no method swaps (docs/875 §5); ours swap `PopulateMaterialsBinGridTimeslicedTask`
  (castfill, existing) and `OnColorFinalized` (new). No double hook.

## 5. Fix: `castquick` (ts3fixes `CastFill.cs`, tuning `kCastQuick`, default off)

Runs castfill's hook (castfill on or off) with:
1. a 25 ms per-frame tile budget instead of 15 ms while the locked bin fills (the CAS / Buy sim frame is a fixed
   33.3 ms with slack; measured average stays 33.3 ms);
2. no yield after the last pattern tile when there are no saved colours at all (EA's yield there only starts the
   saved-colour part on a new frame);
3. in the saved-colour part, the per-preset yield taken by the same budget instead of after every preset; EA's wait for
   ObjectDesigner per preset stays. Not measured: the test install has no saved colours (counter 5361 stayed 0).

Same tiles, order, data, thumbnails and end steps. Considered and dropped: keeping parsed patterns across fills (EA
flushes `Pattern`'s complate cache after each fill; keeping it saved under 10 % of the tile work, s1242). Not done on
purpose: a thumbnail preload (what Faster CASt does) and enabling the tool before the last tile. Counters 5360 fills,
5361 saved-colour yields skipped, 5362 tile work of the last fill (ms), 5363 its yields, 5364 post-tile yields skipped.

## 6. Fix: `castcolornow` (ts3fixes `CastFill.cs`, tuning `kCastColorNow`, default off)

[verified IL] The colour picker's `ColorChanged` / `ColorFinalized` handlers start `mPatternUpdateTimer`;
`CASCompositorController.OnTick` applies the colour (`ApplyColor`) only once that timer passed 150 ms and the design
object is not processing. That throttles live updates while the player drags on the wheel, but the release
(`OnColorFinalized`) waits for the same timer, so every finished pick shows 150-200 ms late. The hook (swap of
`OnColorFinalized`) runs EA's body, then, when EA accepted the pick (`mColorFinalized` set), the tool is active, the
design object is not processing and the timer runs, does what `OnTick` does at the timer's end: `ApplyColor()` and
`mPatternUpdateTimer.Reset()`. Drag updates keep EA's throttle; a busy design object leaves it to `OnTick`. Counters
5366 picks applied at once, 5367 left to OnTick (busy).

Note: reflection `Invoke` on a swapped method throws `TargetException` (docs/312). The bench first called
`OnColorFinalized` by reflection and got exactly that (s1242); it now calls it through the picker's own delegate type,
as `ColorPicker` does. The game's caller is that delegate, so players are not affected; a third-party mod that calls
`OnColorFinalized` by reflection would be (none known).

## 7. Proof status

Measured in game (s1240-s1243), not player-proven. castquick's saved-colour change ran zero times (no saved colours in
the test install). Repro `cast-quick` (both switches). Self-checks: fix-repro-check, proven-fixes, swap-stack-audit,
interaction-sweep-report.
