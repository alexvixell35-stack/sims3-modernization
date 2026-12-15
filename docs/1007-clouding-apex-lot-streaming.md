# 1007: Clouding under Apex Radiance's lot streaming

Status: built 2026-12-12 (branch `feature/clouding-apex-streaming-1212`), tests paused: queue `clouding-apex-ls-1212` written and on hold.
Scope: make clouded (born-paged / re-clouded) lots stay correct under every current Apex lot streaming setting; fix our stale
Apex detection. Source read: Apex main `df11618b8` (2026-12-10), `patches/performance.h`, `patches/performance_patches.cpp`,
`features/lot_*.cpp`, `features/frame_profiler.cpp` (GitHub content, read as data).

## 1. Apex's current lot switches and sites [verified Apex source]

| Apex switch (`[patches.<Name>]`) | Default | What it touches | Hooks one of our sites? |
|---|---|---|---|
| `LotDetailRange` (experimental) | off | writes WorldManager `[0x11ECBC4]+0xDC` (Lot LOD distance, 70.0 from ctor 0xC672A4) up to 300; `+0xE4` Max Active Lots untouched | no (data) |
| `LotVisibilityOverride` (experimental) | off | 8 bytes at 0xC6301D in the lot metric 0xC62D80: a detailed lot's metric x0.5 instead of `-= +0xE0` | no |
| `MapViewStreamingBlocker` (experimental) | off | sets `+0x258` (skip lot scoring) while map view is open + 1000 ms, restores it; no WorldManager::Update detour | no (data) |
| `LotLightingMotion` (+ `sharedSolveTime`, the shared lot build time) | on | budget call 0xADB95D, lot load stages CALL 0xAEB306 / 0xAEA6D8 (6 ms slice while the camera moves), lot pass CALL 0xC7CEDF | no |
| `DeadlineSlicing` | on | JobManager update vtable 0xFD9810+0x1C, scene drain / build share deadline 12 ms | no |
| Frame profiler (developer mode only) | off | times 0xC6C290, 0xAC20E0, 0xAEB2E0, 0xABFAC0 (opt-in); checks bytes, skips a target already hooked | 0xC6C290 / 0xAC20E0 / 0xABFAC0 = [LotStream] measurement sites |

`LotLodStreaming`, `LotObjectThrottle`, `LotActiveThreshold` (what native/ts3native/apex.cpp keyed on) are gone since Apex 2.7.
The frame profiler deliberately does not hook `AddLotObjectsToScene` 0xAC1130 (its header: S3SS's object throttle owns that
entry), so our clouded page-in's direct call `CL_SCENE` 0xAC1130 never runs through Apex; with S3SS's object throttle on it runs
through S3SS's detour, as before.

Fix (apex.cpp, lotstream.cpp): the lot group bit `AXF_LOT` now reads the three current names (detection only: `apOn` counter,
log line); `[LotStream]` no longer stands down for it and `[Verify]` no longer gives its five lot probe sites to Apex, because no
current Apex lot switch owns them. With the developer profiler on, whichever installs second sees foreign bytes and skips (ours:
the all-or-nothing prologue check).

## 2. Behaviour conflicts (static)

**Detail range 300 + visibility override, clouded lot.** EA ranks lots in 0xC6C290 by the metric 0xC62D80: the squared
largest-axis distance from the camera target to the lot rectangle in lot space (centre distance when `[0x11843F8]` is clear),
compared against `+0xDC` squared [verified disassembly in the Apex notes; cutoff ~90,000 at 300 measured by Apex]. The first
`+0xE4` eligible lots get `Lot::SetActive(1)` 0xAC20E0, which posts `AddLotObjectsToScene` for the lot's object layer.
A born-paged lot has an empty object layer until our page-in. Our page-in trigger (ts3fixes CloudedCore.Decide, fact
`CameraNear`) used a fixed 250 m rectangle-distance ring, scanned once a second. Vanilla 70 m is far inside it, so EA never
detailed a clouded lot. At 300 m a clouded lot 250..424 m away (Euclidean rectangle distance; the largest-axis metric is up to
sqrt 2 smaller) can be detailed by EA before the scan pages it in [inferred, docs/51].

What EA then does: it shows the lot in full detail with no objects (imposter dropped, empty lot visible) until the page-in.
Our page-in stays correct either way: it calls 0xAC1130 with `lot+0xC1 == 0` as its second argument (clouded.cpp page-in
"scene add"), so a lot EA already detailed gets its objects added in detail [verified our code]. No data loss, no save change:
a visual pop of up to ~1 s. The visibility override only keeps already detailed lots detailed longer (x0.5 metric = sqrt 2
farther); a clouded lot is never detailed with objects, so it adds nothing beyond the case above.

Fix: the camera-near ring follows the live distance: `CameraNearM(lod) = max(250, 1.415 * lod + 32)` (sqrt 2 for the metric,
32 m for camera travel between two scans). Vanilla 70 gives 131, so the ring stays exactly 250: no switch needed, exact-equal
with Apex off. Apex 300 gives 456. The distance comes from the new internal call `CloudedNative.LodDist()` (whole metres, 0 =
no WorldManager or a value outside 1..10000; an older ts3native or no registered CloudedNative keeps 250). Household and
selected-Sim rings are untouched (they never depend on EA's LOD). Cost: more lots paged in near the camera with Apex 300,
which is what that setting asks for.

**Shared lot build time (0xAEA6D8) vs our deadlines.** Apex's build share slices EA's per-lot renderer build stages
(0xAEA680, render thread) to 6 ms while moving, at most 6 frames' wait. Our page-in is synchronous inside one script call on
the sim thread (object layer read + scene add); it finishes before EA's render build stages start, so its timing and the
household edge wait (memory: 5 s accepted delay) are not affected; only the visual build after it may take a few more frames
[inferred from Apex source text + our page-in design, docs/51]. No change.

**MapViewStreamingBlocker vs re-cloud in map view.** The blocker only skips EA's scoring (+0x258) while the map is open:
no lot gets detailed or dropped by EA then. Our re-cloud and page-in never read +0x258 and decide on their own facts; a
page-in in map view adds objects in the lot's current detail state (above). On exit EA rescores and catches up. No conflict;
no change. We never write +0x258 or +0xDC.

## 3. What Apex would need from us (design note, no PR)

- An exported query `int ts3native_lot_clouded(unsigned __int64 lotId)` (1 = clouded, page-in pending; 0 = loaded or unknown)
  next to the existing `ts3native_clouded` export, so Apex's ranking-side features (LotDetailRange, a future predictive warm)
  can skip clouded lots or ask us to page in first instead of detailing an empty lot.
- Optional: `ts3native_lot_pagein_request(lotId)` so Apex could request a page-in ahead of a camera move (sliced in the travel
  window, our side decides; household never refused).
- Apex reads WorldManager+0xDC as ours does; no coordination needed for the ring.
Effort on our side: ~30 min (both exports over the existing clouded set) once Apex wants it.

## 4. Queue (on hold)

`tools/harness/queues/clouding-apex-ls-1212.json` (`.hold`): correctness, collect-all, Bin state apex, clouding all on. Smoke
(Apex lot group off, ring line `lod=70 ring=250`), arm alone (lot group off) and arm with (`LotDetailRange` on, distance 300,
`LotVisibilityOverride` on; ring line `lod=300 ring=456`), each `scriptErrorsMax: 0`, roundtrip / fault forbids from the sweep
queue, household untouched by the clouded sweep checks.

Builds (builds.json): `ts3native.asi.clouding-apex-1212` (0.36.338-ca1212), `ts3native.ini.clouding-apex-1212`, `ts3fixes.package.clouding-apex-1212` (35 kClouded* on); agent pair rc-v034-1211c. Backlog `probe-out/queue/backlog/42-clouding-apex.sh.hold`.

## Tests

Native `ClLodDistAt` mutants (clouded-test.h): ceil->floor, ref >0 -> >=0 (EQUIVALENT: 0 returns 0 either way), upper bound 10000 -> 20000, read offset +0xDC -> +0xD8: 3 killed, 1 equivalent. Managed `tools/selftest/cloudedcensus`: 69/69 mutants killed (incl. the 3 ring ones).

## Static review

- Diff vs this doc: ring formula, vanilla exact-equal (70 -> 250), fallback 250 on missing call, icall registered next to the
  others, no write to game memory, apex.cpp names = performance.h names. Household / selected / unknown-scope: the change only
  widens the camera page-in ring (more lots loaded, never fewer); household rules untouched (`HouseholdNear` keeps 250 m).
- `CldCamNearM` logs one line per distance change (read-back), not per lot.

## Pre-mortem

- EA's metric uses a centre fallback we did not model: covered, RectDist <= centre distance.
- A third party writes +0xDC mid-session: read live each scan, logged on change.
- Camera faster than 32 m/s with Apex 300 (map-view exit, teleport-camera): a pop of up to one scan; page-in still correct.
- Old ts3native + new ts3fixes: `sCldNoLod` keeps 250 m after the first failed call.
- Apex renames switches again: detection only, nothing stands down; worst case `apOn` misses the bit.
