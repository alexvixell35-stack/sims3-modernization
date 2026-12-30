# 382. Clouded lot visuals: EA lot imposters, the uncharted-island fog, and what to draw (2026-12-06)

Static only on our Steam 1.67 copy (`game-copy/Bin/TS3W.exe`, capstone reads) and the decompiled scripts. No game
run. Built behind `[Clouded] ImposterVeto=0` (§8, Steam 1.67 only). EA 1.69 not checked. Builds on Boundless Atlas `docs/021-s1-imposter-fog-camera.md` (cited as
"Atlas 021"; its claims marked [verified Atlas 021] were not all re-read here) and s3 docs/44 §6, docs/370.
Ledger: docs/51 §688.

## 0. Answer

- **A clouded lot can draw its EA imposter at no extra memory.** The imposter is a baked resource set in the world
  file (or the save, after a rebuild), loaded by lot id; every lot with a renderer already holds it for the whole
  session. Born-paged lots keep their renderer, so they already show it while inactive.
- **"Bare" happens only when the camera scores the clouded lot active.** Activation raises the detailed view, which
  hides the imposter and draws the (empty) lot. Fix: keep a clouded lot's renderer mask at 0. Smallest hook: one
  render-only veto on `0xAE6080` (bit 1 only).
- **Recommended:** (c) imposter for every clouded lot that has one, plus one shared EA-style fog VisualEffect only for
  lots without a stored imposter and as the page-in fade. ~0 MB extra; ~1 h + ~2 h agent time, 1 visual smoke.

## 1. Source: baked, rebuilt only on demand

- **Baked and loaded by lot id** [verified Atlas 021 §2]: the show path `0xAD9F80` builds keys from the lot id only
  (lot model type `0x01661233`, plus pond and holiday-light models, five images type `0x00B2D882`) and asks the
  resource manager. It never reads the lot's object list.
- **Built from live objects only on a rebuild** [verified docs/44 §6, Atlas 021 §3]: `LotImposter_Build 0xADAF60`
  -> job `LotImposterJob_Step 0xADAE50` -> `LotLODCreator_Render 0xADA460` renders the lot's objects into a render
  target and packs textures. The gate `0xAD9730` rebuilds only in Edit Town / a different target lot and with
  `lot+0xBA` dirty or the debug force flag; otherwise the stored resources are copied.
- **Clouded / born-paged lot:** keeps the stored imposter (the world file's). It would only get an *empty* one from a
  rebuild. Our code already blocks that: `ClSavePre` clears `lot+0xBA` on clouded lots around every save and
  `ClImposterImpl` holds it across page-out (`native/ts3native/clouded.cpp:1274`, `:1288`) [verified]. The other
  trigger, `World.RegenImposter` (EA callers `SeasonalLotMarker.SetSeason`, `EventLotMarker.SetLayout`, docs/44 §6),
  goes through ts3fixes `seasonimposter` (on by default), which has no clouded or paged check
  (`mods/ts3fixes/src/SeasonImposter.cs`) [verified]. Whether that rebuild would bake an empty imposter for a
  clouded lot is not traced; a clouded-lot skip there is owed [inferred gap].
- A lot with **no** stored imposter (new lot, generated world) shows nothing and retries the lookup every frame
  [verified Atlas 021 §2].

## 2. Lifecycle: who picks imposter or full lot

1. `WorldManager_ScoreAndStreamLots 0xC6C290` scores lots by camera distance and keeps the best `Max Active Lots`
   inside `Lot LOD dist.`; it calls `Lot_SetActive 0xAC20E0` (sets `lot+0xC1`) [verified docs/65, Atlas 021 §1].
2. The lot message handler `0xAE97C0` calls `0xAE6080(mask 1, on)` on the renderer (`lot+0x364`) [verified Atlas
   021]. `0xAE6080` reads and writes the request mask `renderer+0x2C` (`0xAE608A`, `0xAE60AA`) and on clear tears down
   (`0xAE4980`) / hides the imposter (`0xAD9CA0`) [verified here].
3. `LotRenderer_Update 0xAEB2E0` tests `renderer+0x2C == 0` at `0xAEB2F2` [verified here]: not 0 -> 21 load stages
   `0xAEA680` (the last hides the imposter); 0 -> wait for the imposter model (`0xAD9D20`), tear down the detailed
   view (`0xAE4980`), show the imposter (`0xAD9F80`).

**Decision field: `renderer+0x2C` bit 1, set from `lot+0xC1` by distance score and the active-lot cap.** Our page-out
keeps the renderer and its imposter objects (they belong to the renderer, not the object list) [inferred: destroy
path not re-read; Atlas 021 §3], so the imposter stays valid; only the trees and large objects EA leaves in the scene
for inactive lots are gone [verified Atlas 021 §3].

## 3. Memory

- **Per imposter: 0.33-0.41 MB mean, median 0.25-0.31, largest 1.36 MB** (main image <= 512 KB, two half images
  128 KB, lot model ~110-126 KB, textures packed per lot) [measured Atlas 021 §4]. Up to three scene objects of
  `0x2D0` bytes each [verified Atlas 021].
- **No pool, no atlas, no LRU, no cap.** One resource set per lot, D3D MANAGED (in-process copy under native D3D9;
  on the Apex bridge the D3D side lives in the 64-bit renderer, in-process share not measured) [inferred from
  docs/40 pool flags]. EA loads it on the first mask-0 update and frees it only on replace, rebuild or renderer
  teardown (`0xAD9C00`, four call sites) [verified Atlas 021 §4]. **All lots with a renderer hold one at once:
  82-119 per EA town, 30.6-38.4 MB** [measured Atlas 021].
- The render target pool row of docs/190 #13 is only the builder's temporary RTT (`0xADDEA0`, `0xADE030`), one
  build at a time [verified docs/44 §6].
- **Cost of forcing the imposter on clouded lots: about 0 MB extra** (already resident); it saves the detailed
  view of those lots [inferred].

## 4. Forcing it

- **Smallest hook:** detour `0xAE6080` (thiscall, args mask, on). When the renderer's lot (`renderer+0x2C` of the
  embedded imposter at `+0x370`, i.e. Atlas 021's `imposter+0x2C`) is clouded or born-paged and mask is 1 and on is
  set: drop bit 1 (call through with on = 0 or return). Bits 2 (imposter build) and 4 pass. Prologue `push ebx;
  mov bl,[esp+0xC]` is 5 clean bytes; no S3SS, S3PP or own hook at this address (docs/68, grep) [verified]. Main
  thread [verified Atlas 021 §1].
- **Alternative:** veto `on` in our existing `LsSetActiveHook` (`0xAC20E0`, `native/ts3native/lotstream.cpp:297`).
  Smaller diff, but `lot+0xC1` also feeds sim code (clouded.cpp's own born test reads it) and S3SS's lot-streaming
  group hooks the same address (docs/68) [verified]; readers of `+0xC1` not traced. Prefer the render-only veto.
- **Page-in:** drop the veto and re-post EA's activation message when the lot is scored active (built that way, §8:
  `Lot_SetActive` returns early when `+0xC1` already matches, so the score pass alone would never re-send it [verified]).
- **Exemptions:** never veto the household lot, the active lot (id `WM+0x170`), a household Sim's destination, Edit Town /
  build (`WM+0x1B4`) [design].
- **What is missing:** nothing in EA's code; only lots without stored imposter keys have nothing to draw (§1).
  Caveat: a lot changed this session and then clouded shows its last saved look [inferred].

## 5. EA's hidden islands (Isla Paradiso uncharted islands)

- **How EA hides them:** not a render path and not a lot flag on the renderer. The island lot loads and renders
  normally; a world-builder marker object `UnchartedIslandMarker` covers it with a **VisualEffect** whose name is
  picked from the tunable list `kEffectNames` (radius list `kEffectRadiuses`), started in `OnStartup -> CreateEffect`
  (`UnchartedIslandMarker.cs:528`, `:579`) [verified]. The marker model itself is shown only in Build/Buy
  (`SetModelVisibility`, `:811`) [verified]. The player sees the fog effect over the sea, not the island [inferred:
  effect names live in EP10 tuning, not read].
- **Camera repulsion (native, per lot):** `World.SetUnchartedLot(lotId, radius)` -> `IC_World_SetUnchartedLot
  0x788140` -> `0xAB1CA0`, which stores the radius at `lot+0x4B8` and raises a world maximum at `0x11EB4A8`
  [verified]. Readers: `0xC68ED0` (lot lookup by position that skips lots with radius 0, `0xC691BA`), used by the main
  camera update `0x976FC0` (`0x978B39`) and `0x66E400` (`0x66E5C4`) [verified reads; that it pushes the camera away
  is inferred from the name and use].
- **Reuse for clouded lots:** the *pattern* is reusable: one shared effect definition, one instance per clouded
  lot, placed at the lot centre. `lot+0x4B8` is reusable too, to keep the camera off clouded lots, but it is a
  gameplay change (camera) and needs its own switch [inferred].
- **Memory:** one VisualEffect instance per lot (Swarm instance plus particles; definition shared) [inferred: a
  few KB to tens of KB per instance, not measured]. Repulsion: one float per lot (field already exists).
- **Reveal:** on discovery `FadeDestroy` steps the effect's float param 5 by `kFadeIncrement` 0.1 every
  `kFadeDuration`/10 sim-minutes (defaults 5 min -> ten 0.5-minute steps) through `SetEffectFade ->
  VisualEffect.SetFloatParams(5, x)`, then destroys it; it also pulls the camera to the marker (`:606`, `:621`,
  `:647`, `:672`) [verified code; param 5 = opacity inferred]. Reusable as the page-in fade: same call, driven from
  page-in done.

### 5.1 Which effect (shipped tuning and effect table)

- **Shipped tuning** [verified]: class tuning `Sims3.Gameplay.Objects.Island.UnchartedIslandMarker` (XML 0x0333406C,
  instance `0x249F6F437ED0E9F6`, in `Game/Bin/Gameplay/GameplayData.package`; EP10's own package has none).
  `kEffectNames` = `ep10HiddenIsland0..7`, `ep10HiddenIslandFiller0..2`; `kEffectRadiuses` = 75, 75, 125, 200, 125,
  200, 100, 75, then 0, 0, 0 for the fillers; `kCameraLerpTime` 2; **`kFadeIncrement` 0.01** (not the code default 0.1)
  and `kFadeDuration` 5, so the fade is 100 steps of 0.05 sim-minutes (5 minutes total), not ten steps as §5 says.
  The tuning comment calls the list "fog effect names"; the tooltip key is `Gameplay/FOGFX`.
- **Effect data** [verified]: all eleven names are in the combined Swarm effect resource (type 0xEA5118B0, group
  0x51185B, instance `0xAE1859FA...`, in `GameData/Shared/Packages/DeltaBuild0.package`, 19.7 MB, same resource in
  `FullBuild0`), name-table ids `0x4A23..0x4A2D`, plus `ep10hiddenislandfog_pick` (`0x4A22`), the pick-proxy effect the
  marker sets with `SetPickOverriderId`. The 8 `IslaParadiso.world` marker objects (type 0x04F7BDA7) carry the names.
- **Fog, cloud or mist** [inferred, not decoded]: fog by the tunable comment, the `FOGFX` key and the `..._fog_pick`
  name. The descriptors are bit-packed; I did not decode components, texture names or particle caps, so emitter count,
  max particles and distortion or decal use are **open**. Size: the radii above (75 to 200 world units) are what the
  game assumes the island needs covered [verified tuning, meaning inferred]; emitter extents unread.
- **Reuse verdict** [inferred]: as is, only for lots whose radius matches one of the 75/100/125/200 variants; the
  radius is tuning, not an effect parameter, so a per-lot size would need a new effect or scaling the instance
  (`VisualEffect` has `SetFloatParams`; which index scales is unknown). Param 5 fades it. Cost unknown until the
  particle caps are read: fog fields are normally a few large soft sprites (cheap GPU, low CPU), but 11 variants over
  hundreds of lots is untested. Next: decode one descriptor (or read it in the Swarm loader in TS3W.exe) for
  emitters, caps and texture names.

## 6. Options (Rodney's rule: reuse clouds if imposters cost memory)

| Option | What | Extra memory | Effort |
|---|---|---|---|
| (a) EA imposters | `0xAE6080` veto for clouded lots | ~0 MB (EA already holds every lot's imposter; no EA pool or LRU exists) | ~1 h build + 1 visual smoke |
| (b) shared cloud | one EA-style fog VisualEffect per clouded lot (P8) | few KB-tens of KB per lot [inferred] | ~2 h + 1 visual smoke (docs/370 P8) |
| (c) mix | (a) everywhere a stored imposter exists; (b) for lots without one and while paging in, faded out with the island fade | ~0 MB + (b) for the few lots without keys | ~3 h + 1 visual smoke |
| (d) island method | (b) plus `lot+0x4B8` camera repulsion | as (b) + 4 B per lot | (b) + ~0.5 h; camera change, separate switch |

**Recommendation: (c).** Imposters cost nothing extra here, so the rule's "reuse clouds" applies only to lots
without stored imposters and to the page-in transition. An imposter pager (Atlas D0, Atlas 021 §9) is a separate
memory feature, not needed for this.

## 7. Open

1. Which EP10 effect names `kEffectNames` holds (read the tuning XML), and whether one suits a 2048-world lot cloud.
2. Readers of `lot+0xC1` (decides if the `0xAC20E0` alternative is safe).
3. Re-read the renderer destroy path to confirm page-out never frees the imposter.
4. ~~Does `World.RegenImposter` on a clouded lot bake an empty imposter?~~ Could not be ruled out: skipped for clouded lots (§8).
5. In-process imposter bytes on the Apex bridge (MemDiag).

## 8. Built: `[Clouded] ImposterVeto=0` (2026-12-06, feature/clouded-imposter-veto-1206; Rodney: imposters, no cloud or fog for now)

Option (a) only. Native `0.36.312-imp1206` + ts3fixes; not run in game yet (queue below).

- **Hook** (`native/ts3native/clouded.cpp`, next to `ClImposterImpl`): detour `LotRenderer_SetRequest 0xAE6080`
  (thiscall on the renderer, args mask / on, `ret 8`; prologue `53 8A 5C 24 0C`, checked by `DetourCore`). The renderer's
  lot is `renderer+0x18`, written by the renderer init (`0xAE5A36`) [verified], cross-checked against `lot+0x364`. A raise
  (`on` set) that holds bit 1 for a lot still in the clouded set (`g_clSet`: clouded or born-paged, not paged in) loses
  bit 1; bits 2 and 4 and every clear pass. Seven callers [verified]: `0xADA52E` / `0xADACCF` / `0xADAD03` (bit 2, imposter
  build), `0xAE9934` / `0xAE994C` (reset with mask -1, re-raise with `old | 1`), `0xAE9968` (the activation message,
  mask 1), `0xAEA5F1` (mask 1).
- **Exemptions** (`ClImpWhy`, reason codes 1-8): no veto without a fresh ts3fixes push (older than 3 s, or none: unknown
  scope counts as household), when the push says not live (CAS, Build/Buy, Edit Town, travel), in an edit mode
  (`WM+0x1B4`), for the household's home lot (ts3fixes' push) and the active lot (64-bit id `WM+0x170/+0x174`), for any lot a household-scope Sim
  (`IsPlayerSim`: household, selected, selectable, unknown) is on or heads to (current and queued interaction targets,
  current route end; a route end that cannot be read makes the push "not live"), while that lot pages in, and when the
  renderer, lot or world manager cannot be read. ts3fixes pushes once a second from `CbScan` (`CloudedNative.ImposterGate`,
  IC version 3); a seqlock keeps the reader from using a half-written push.
- **Page-in:** `ClPageInBody` lifts the veto (`g_clImpPass`) before the object layer loads and, when the lot is scored
  active (`lot+0xC1`), re-posts EA's own activation message as `Lot_SetActive` builds it (`0xAE00A0` pool alloc, vtable
  `0x0107E790`, byte +8 = 1, send `0xAB4BC0` with id `0x421FEFD`), so the detailed view loads with the objects. A failed
  page-in that leaves the lot in the set posts the clear (back to the imposter). Replaces the "next score pass" idea of
  §4: `Lot_SetActive` returns early when `+0xC1` already matches (`0xAC20EE`) [verified], so no pass would re-send it.
- **Counters and logs:** `clouded: imposter live vetoes=N clears=N exempt=N` at most once a minute while vetoes grow,
  `clouded: imposter summary ...` at world quit; all state dropped at quit (`ClImpQuit`). No per-lot state, so lot destroy
  leaves nothing behind. Startup line `OK   clouded: imposter veto ImposterVeto=1 (...)`.
- **Regen gap (§7 item 4), verdict: could bake an empty imposter, so skipped.** `Lot_MarkImposterDirty 0xAC3680` sets
  `lot+0xBA` and kicks the renderer (`0xAE7550` tears the detailed view down and re-shows the imposter) [verified]; the
  rebuild that follows renders the lot's live objects (§1) and the next save writes it through `Lot_BuildImposter`
  [inferred, docs/51 §688]. ts3fixes `RegenHook` now returns early for a lot that is still in the clouded set
  (`CloudedNative.PagedState >= 0`), for EA's calls and for `seasonimposter`'s own queued ones; counter [6019]. The lot
  keeps its stored imposter until the next season change after it pages in.
- **Compat:** S3SS `LotStreamingOptimizations` and Apex `LotLodStreaming` / `LotObjectThrottle` hook
  `0xC6C290` / `0xAC1130` / `0xABFAC0` / `0xAC20E0` upstream; nobody names `0xAE6080` (`docs/68`, `docs/data/apex-sites.csv`,
  `tools/hook-sites.ts --check`) [verified]. docs/148 row 16.
- **Not done:** lots re-clouded while active keep bit 1 until their next deactivation (re-cloud picks far lots, so rare);
  lots without a stored imposter still show nothing (option (c) cloud, parked by Rodney's decision); visual check needs a
  game run (the queue only proves the counters and the round trip).
- **Queue:** `tools/harness/queues/clouded-imposter-veto-1206.json` (correctness, Bridgeport + Sunset Valley, not run).

## Lot guard fix (2026-12-24, `bugfix/cl-lotguard-ids-1224`, built, NOT RUN)

The native guards compared a lot pointer with `WM+0xB0` (the world lot object `0xC88FD0` returns, not a lot switch target)
and `WM+0x170` (the active lot's 64-bit id, written by `0xC63040`), so they never matched [verified disassembly]. Now:
`ClIsActiveLot` compares both id halves (ImposterVeto, HouseboatVisual); ts3fixes' push adds the active household's home
lot, and an unknown household makes the push "not live". Static review: render-only paths, no save data, no new switch.
Pre-mortem: home lot fills one of the `CL_IMP_EX` slots (overflow already means no veto); HouseboatVisual still has no
home-lot check of its own (household units are exempt at the mark).
