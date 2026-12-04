# 370. Clouded progressive world load (Modernization core, Atlas extends)

2026-12-04, branch `feature/clouded-load-1204`. Design for all packages; package P1 (must-load census) built, NOT RUN.
Rodney 2026-12-04: load-time gains may rest on static evidence (no timing run); correctness tests still apply; the
feature lives in Modernization and Boundless Atlas only extends it. Same rule for every other Atlas speedup that
helps ordinary worlds (§5): one implementation in Modernization, Atlas calls it, nothing copied.

Goal: on an ordinary 2048 m world (Sunset Valley), the loading screen loads only the must-load lots. Every other lot is
born paged under a cloud and loads per tick after the loading screen, inside the clouded budget, with page decode on a
worker. Fog stages, the crossing gate and route-around (non-destination clouded lots unroutable for all Sims, household
Sims included; Rodney's one approved household change) apply.

## 1. Static load-time evidence (the accepted justification)

All numbers come from one profiling run (s3 docs/39 §10.1, 2026-10-19, i7-11800H, NVMe, warm cache) as broken down in
Atlas docs/033 §3 (table at lines 64-69) and Atlas docs/023.

| Sunset Valley load | Measured [verified, docs/39 §10.1, Atlas docs/033] |
|---|---|
| Harness load (close to loading-screen time) | 24 / 25 s |
| `LoadWorld` | 11.39 / 11.61 s |
| `LoadLots` (all lots: shell, renderer, objects created, bound, scene-added) | 9.85 / 10.08 s (85-88 % of `LoadWorld`) |
| Terrain init + `World_PostLoadInit` | ~0.36 s |
| Routing (water grid; lot quadtrees only 11-14 ms) | 0.99 s |
| Script side (`PostLoad` per object, `OnWorldLoadFinished` handlers) | 4.36 / 5.58 s |
| Managed setup before `LoadWorld` | 7.3-8.5 s |
| Lots / objects | 92 lots, 11,948 objects (95-136 per lot) [verified, Atlas docs/023] |

- Per-lot work: object instantiation ~0.85 ms per object, 85-120 ms per lot [verified as a division of measured totals].
- Per-object script cost on top: every object's `PostLoad` (`OnLoad`, `PlaceObjectOnLot`, `OnStartup`) and EA's
  `InteractionObjectPair.AddTuning` -> `Object.GetType` for each object (Dalexlol PR #854: 17 `GetType` hitches, 113.9 s,
  all inside world loads) [verified in his data; share per object not split].
- World-level work (terrain, routing, managed setup, save open) does not depend on lot count: ~35-40 % of the load.
- Per-lot share of a Sunset Valley load: ~40 % is `LoadLots` alone; with most of the script side ~50-60 % [inferred].
- A born-paged lot keeps its shell and renderer (Atlas born.inl BP-1 returns at the object layer), so it skips its
  objects' instantiation and their script post-load, not the 85-120 ms shell cost entirely [verified in born.inl header].

**Inferred gain (docs/51 §659):** skipped seconds ~= cloudable objects x 0.85 ms + their share of the script side.
- Pins as today (community lots only, Atlas `Born.Pin` classes, purchasable venues excluded): Atlas docs/036 expects
  0-10 % of lots skippable; for Sunset Valley ~1-2.5 s of 24 s (4-10 %).
- Pins lifted (P7) plus vacant residential lots: ~3-6 s (12-25 %) [inferred, upper range needs the P1 census].
- The P1 census (§6, RUN FIRST) replaces these ranges with counted objects per world. No timing run is planned.

## 2. Must-load set

One rule set, `mods/ts3fixes/src/CloudedCore.cs` (`Decide`, `kApiVersion` 1), ported from Atlas P1 `Refusal`
(PagedLots.cs:734-810) and `Born.Pin` / candidate filter (Born.cs:60-86, 425-436). Unknown = must-load: every fact
starts unknown, any unknown or exception refuses. In rule order:

| # | Must-load when | Why |
|---|---|---|
| 1 | world lot | world-level |
| 2 | active household unknown | unknown scope = household |
| 3 | active lot or pending active lot | household, camera start |
| 4 | household home; 5 household property | household untouched |
| 6 | houseboat lot | Atlas pin (houseboat crossing) |
| 7 | any Sim on the lot | Sims and their interactions stay real |
| 8 | within 250 m of a household Sim; 9 within 250 m of the camera target | household near, the view |
| 10 | a Sim refers to it (home lot, current or queued interaction target) | services, situations, roles with a Sim in flight |
| 11 | future world | EA world-start code walks every lot (Atlas docs/038 §2.2) |
| 12 | residential (P2 keeps it; vacant homes are a later package) | story progression moves families in |
| 13 | a household lives there | NPC residents need their home |
| 14 | purchasable venue type | real estate prices a lot by its contents |
| 15 | tomb room manager, apartment / buildable shell | world-start fixups |
| 16 | pinned object: rabbit hole, urnstone, `IHasWorldBuilderData`, a non-EA class, or a class with a world-start fixup (`ParkingSpace`, `Counter`, `Mailbox`, `ObjectSpawner`, `Bed`, `TV`, ... 32 classes) | fixups that run once at world start (Atlas docs/038 §5) |

Rule 10b, built 2026-12-04 (API 2, `ScriptRefers`): a lot that a role giver, situation or service request points at,
with no Sim present, is must-load. Sources [verified in the decompiled Sims3GameplaySystems]: every
`Situation.sAllSituations` entry's abstract `Lot`; every role in `RoleManager.sRoleManager.mRoles` through
`RoleGivingObject`'s `LotCurrent` (tourists are `RoleTourist : Role`, so they are covered); per lot
`Service.IsServiceRequested(lot)` over `Services.AllServices` (the public view of `mLotsRequested`). A walk that throws
makes the fact unknown = must-load. Not scanned: open-hours venues without a role or situation (venue type rule 14
already keeps purchasable ones) [inferred: no other script state holds a bare lot reference that drives a Sim there;
docs/51 §659].

Distance (rules 8 and 9) is now the lot rectangle (`CloudedCore.RectDist`, moved from Atlas `LotFootprint.RectDist`,
G-666): distance to the nearest point of the four `Lot.Corners`, 0 inside; no corners = the P1 centre minus 64 m rule.

Vacant homes (Rodney 2026-12-04): `Decide(f, vacantLater: true)` lets a residential lot with `Occupied == no` load
later; occupied or unknown occupancy stays must-load. The P2 caller must page such a lot in first when real estate
(buy / sell / price), move-in (household move, story progression move-in, `Household.MoveIn`) or Edit Town touches it.
The census logs the vacant-later gain beside the P1 answer (`vacant homes later +N lots +M objects`).

## 3. Architecture: option a (core in Modernization, Atlas calls it)

**Chosen: option a.** Option b (one source module compiled into both) builds two binaries that both patch the same
lot-vtable slot `0x0106528C` and both swap `SimRoutingComponent.DoRoute`; two owners of one hook site is the
conflict class this project spends most triage on, and a shared source tree still drifts per release. Rodney's rule
(one implementation, Atlas calls Modernization) settles it.

Who owns what:

| Layer | Modernization (ts3native + ts3fixes) | Atlas extends |
|---|---|---|
| Rules | `CloudedCore` must-load rules, pin classes | extra refusals (tiles, regions, multi-window), `FarM` per ring |
| Native skip | `[Clouded]` thunk on slot `0x0106528C`, world-file page-in, manifest | page sources: Atlas page files, OOP region store, tile-local pages |
| Progressive load | loader A budget, `CloudedBudgetMs`, decode-ahead worker | ring order, prefetch across tiles, predictive streaming |
| Fog | per-lot cloud while pending | tile fog, rings, imposters |
| Routing | crossing gate + route-around core (`DoRoute` chain) | long-route planner, region edges |
| Saves | per-save manifest (sidecar, never in the save) | page files as save data, tile-local records |

**Handshake.**
- Native: ts3native exports `ts3native_clouded` (pattern of `ts3native_caps` / `ts3native_autshadow`): `{ Version,
  Abi, Enabled, fn RegisterPageSource, fn RegisterPolicy, fn PageIn }`. Atlas already reads `ts3native_caps` through
  `GetProcAddress` (Atlas `native/atlas/oop.cpp:313-315`); the same gate reads `ts3native_clouded` and checks
  `Abi == 1 && Version >= <min>`.
- Managed: `Ts3Fixes.CloudedCore.kApiVersion` (const) plus a `CloudedApi.Register(...)` entry; Atlas binds once per
  world load by reflection into a typed delegate (the way Atlas Fog.cs already chains with ts3fixes `BlockedUse`).
- Hook ownership: ts3native owns the slot; Atlas `born.inl` stands down when `ts3native_clouded.Enabled` is set, and
  is deleted from Atlas once the first Modernization release with the API ships.

**Atlas on an older Modernization:** the dependency gate (Atlas: no fallbacks, stand down if missing) sees no
`ts3native_clouded` export or a lower `Version` / `kApiVersion`, logs one line, shows one notice, and Atlas's clouded
features (born, loader A, fog stages, crossing gate, prefetch) stay off. Nothing Atlas-side re-implements them.

**Release and packaging:** Modernization ships the core in `ts3native.asi` + `ts3native.ini` `[Clouded]` (all keys 0)
and `ts3fixes.package` (switches off). Atlas release notes name the minimum Modernization version and Clouded API
version. Rule changes bump `kApiVersion`; Atlas tests against the newest Modernization (always-latest rule).

## 4. Saves (pages are save data)

Current Atlas born-paged save path (Atlas Born.cs:21-24, 153-186; born.inl BP-2; built, never run in game):
- A lot still empty is saved empty (allowed). Per save, `ts3native\lw\<save key>\<world key>\born.<clock>.txt` names
  the empty lots and the world file (size, time, path); written to a temp file in the save's Pre handler, committed in
  Post (only when the save succeeded); newest 5 per world kept; a ledger lists every save key with manifests.
- A normal save is refused while a page-in is in flight (gate order 35); a travel save drains loader A first (order 10),
  a drain timeout blocks normal saves. A page-in that half-built a lot sets save-guard source 6.
- Load from a save: the manifest with matching game guid and clock -> those lots come back born and page in later.

So **a save made mid progressive load reloads correctly by design**: loaded lots are saved full, pending lots empty +
manifest, the lot in flight is refused or drained.

Missing (P6 closes them):
1. No game run of the save matrix (Atlas docs/007 §12).
2. A changed world file (EA patch, different install) refuses the manifest whole, and the lots stay empty: data loss
   for community lots. Modernization's version re-populates such lots from the current world file (it is the lot a new
   game would get) with one notice, instead of leaving them empty. **Decision for Rodney** (§8).
3. Save-time conversion is new: today a save load (one world-level stream, script state `+0x42 = 1`) is never skipped,
   so an existing save only becomes clouded after a save writes its cloudable lots empty + manifest. That needs a
   content check per lot (vanilla object count, class census, worth vs the world file, already recorded by Born);
   a lot the player changed is must-load (its page would have to be an Atlas page file).
4. Atlas P1 (page files) save-while-dropped gap (Atlas docs/020 243-244) stays Atlas's: it does not arise in the 2048
   core, whose only page is the world file.

## 5. Every Atlas speedup: does it help ordinary 2048 worlds?

From Atlas origin/main 952b8d5 (PRs #13-#51) and branches. All are off by default in Atlas.

| Speedup (Atlas PR) | Helps 2048? | Core to Modernization | Atlas keeps |
|---|---|---|---|
| Born-paged (docs/036, born.inl, Born.cs) | **yes**: load time and memory on any world (community lots) [verified: world-size independent code path] | skip thunk, world-file page-in, manifest, rules | page sources other than the world file |
| Loader A + `CloudedBudgetMs` (#27) | yes once born lots exist (budgeted per-tick init) [verified: loadera.inl only budgets paged lots] | per-tick init budget, clouded/visible switch | ring-ordered dispatch |
| DecodeAhead worker (#27) | yes with the above (CRC, index, script-stream unpack off the sim thread) [verified] | worker decode + CRC | Atlas page format |
| OwnReader (loadera.inl) | partly, loader A only [inferred] | sliced script-stream read | - |
| Prefetch (#28) | partly: lots within 3 x FarM ahead of the camera [inferred] | lot prefetch by camera / route | terrain-tile prefetch |
| Fog stages (#28/#31) | partly: a 2048 world is one tile, only per-lot clouds matter [inferred] | per-lot cloud | tile fog, rings |
| CrossGate (#28/#31/#40) | needed for correctness of P3 (routes into pending lots) [verified header] | `DoRoute` chain, queue jump for the waited lot | region-edge waits |
| Route-aware paging (#48/#51, in progress) | partly: more lots pageable [inferred] | after the Atlas lane lands: the impassable-footprint mark + `RouteAware.Check` classification | long-route planner |
| Adaptive slack scheduler (#44, Rebase.cs:945-953) | yes as a pattern: a budget from the tick's slack (33 ms target, 8 ms cap, 0 in heavy ticks) [verified code; only wired to the Rd census today] | generic slack-budget background scheduler in ts3fixes, used by P3 | Rd census before a slide |
| Script-field registry / Rd classify (#21/#29/#50) | no today: no use outside Rebase*.cs [verified grep]; a heap-scan user (dead-ref sweeps) could reuse it [inferred] | later, if a sweep needs it | slide |
| Tile-local storage (#26) | no: only when a world slides | - | all |
| SplitRender (#17/#43) | no: slide work only [verified PR] | the frame-begin budgeted-chunk hook is generic, no 2048 user yet [inferred] | all |
| NoBlackLayer, strip background / prebuild, gate cost (#13/#29/#32/#45/#47) | no | - | all |
| Lot distance `LotFootprint.RectDist` | helper | lot-rectangle distance (P1 census uses a centre + 64 m margin until then) | - |

## 6. Packages, by value to ordinary worlds

Each: own switch (default OFF), self-test, correctness queue on Sunset Valley (BP 10 min where the rules ask for it,
switch read-back, `scriptErrorsMax 0`, household untouched). Estimates are wall-clock with agents; game runs separate.

| # | Package | Switch | Work | Runs |
|---|---|---|---|---|
| P1 | Must-load census: rules in ts3fixes, one line per lot + summary at world load, changes nothing | `cloudedcensus` | **built** | `clouded-census-1204.json` (RUN FIRST, SV + BP, ~30 min) |
| P2 | Born-paged on a 2048 world in Modernization: port born.inl + Born.cs core to ts3native `[Clouded] Born` / ts3fixes `cloudedborn`; world-file loads first, then save-time conversion (§4.3); Atlas stand-down on the export | `[Clouded] Born=0`, `cloudedborn` | 4-6 h | 2 jobs: new game SV, save -> reload SV |
| P3 | Progressive load after the loading screen: loader A + decode-ahead worker in ts3native, nearest lot first, `CloudedBudgetMs` | `[Clouded] LoaderA=0`, `DecodeAhead=0` | 2-3 h | 1 job (all lots in, counts match) |
| P4 | Crossing gate + route-around core (after the Atlas route-aware lane merges; take its classifier, do not rebuild it); household Sims' destination lots load at once | `cloudedgate` | 3-4 h | 2 forced repros |
| P5 | Save while loading, then reload; world-file mismatch re-populate | in P2/P3 switches | 1-2 h | save matrix, 3 jobs |
| P6 | Pin lifting: replay each world-start fixup at page-in (`ParkingSpace`, `Counter`, `Mailbox`, ...), largest census pins first | per class in `cloudedborn` | 30-60 min per class | 1 repro per class |
| P7 | Slack-budget scheduler (Atlas #44 pattern) as a generic ts3fixes service; P3 budgets from it; Atlas Rd census calls it | `slacksched` | ~2 h | 1 job |
| P8 | Per-lot fog cloud while pending | `[Clouded] Fog=0` | ~2 h | 1 visual smoke |

P2 stays first (P1 is its measurement). P6 may move ahead of P3 if the census shows pins remove most lots.

## 7. Built in this lane (P1)

- `mods/ts3fixes/src/CloudedCore.cs`: `LotFacts`, `Decide`, reason names, `PinClass`, `EstimateMs`, `kApiVersion`.
- `mods/ts3fixes/src/CloudedCensus.cs`: `cloudedcensus` (tuning `kCloudedCensus`, default false), world-load handler;
  lines `cloudedcensus lot=0x... "<name>" community=<b> objects=<n> -> <reason>` and `cloudedcensus summary: world ...`;
  counters 1974-1979 (lots, cloudable, objects, cloudable objects, unknown-fact lots, check errors).
- Self-test `tools/selftest/cloudedcensus` (every fact x yes / unknown / out-of-range, rule order, pins, estimate).
- Builds `ts3fixes.clouded-load-1204` (switch off) and `ts3fixes.clouded-census-1204` (`kCloudedCensus=True`).
- Queue `tools/harness/queues/clouded-census-1204.json` (RUN FIRST + P1 correctness, dry-run OK, NOT RUN).
- API 2 (§2, §9): repinned to `ts3fixes.clouded-census2-1204`; the summary must carry `api 2;`.

## 8. Decisions (Rodney 2026-12-04)

1. World-file mismatch on reload (§4.2): **refill** the lots from the current world file, the way EA fills a lot it
   has never seen; never load them empty. Pure rule built: `CloudedCore.ReloadPlan` (same size and time = born,
   checked against the recorded count; changed or unknown = refill, counts recorded anew, one notice; lot gone = log).
2. Vacant residential lots: **may load later under fog**; real estate, move-in and Edit Town force them first
   (`Decide(f, true)`, §2).
3. Option a stands: Atlas PRs delete `born.inl` / loader A once Modernization ships the API.
4. No timing run: static evidence of the load-time gain is enough; correctness queues still apply.

## 9. P2 lane state (2026-12-04, second agent)

Built (managed, API 2, self-tested, census builds `ts3fixes.clouded-load2-1204` / `ts3fixes.clouded-census2-1204`,
census queue repinned in place before its chain started): rule 10b scan, rectangle distance, vacant-later policy,
`ReloadPlan`. NOT built: the native born core (`[Clouded] Born`), the `ts3native_clouded` export, the save manifest,
P3 and the Atlas handshake PR. Reason: the Atlas native half is not a self-contained module. `born.inl` (621 lines) is
an include of `pagedlots.cpp` (918) and uses its page-in `In()`, `OpenPackage`, `ScriptCtx`, `FindLot`, `Root()`,
the probe's internal-call registration and loader A (`loadera.inl`, 569); moving it is a ~2,100-line native port that
needs its own lane. Plan and order: `docs/handoff/clouded-p2-native-1204.md`.

Third agent (2026-12-04): native core built, default off: `native/ts3native/clouded.cpp` (`[Clouded] Born=0`,
`Verbose=0`; Steam 1.67 only; needs `[SaveWrite] Enabled=1`), the `ts3native_clouded` export (Abi 1), the skip thunk on
slot `0x0106528C`, the world-file page-in (Atlas `In()` born path), refill from the current world file when it changed,
residential rows flagged vacant, and the save manifest sidecar `ts3native\lw\clouded\<world key>\<game guid>\born.<ticks>.txt` (written by `SaveGameHook` after a save with result 0; newest 5; ledger). Keyed by game guid + clock ticks
instead of the save key: the native save hook cannot rebuild ts3fixes' save id key (I-660-4). Selftest `clouded-test.h`
(`selftest.exe --clouded`), mutation proofs on the active-lot refusal and the reload plan. Build `native.clouded-p2-1204`.
Atlas is unchanged (12-10 release guard); switch-over: `docs/handoff/clouded-atlas-switch-1204.md`. NOT built: ts3fixes
`cloudedborn` (mark, page-ins, vacant force-loads), queue `clouded-p2-1204`, P3: `docs/handoff/clouded-p2-managed-1204.md`.
Ledger §660.
