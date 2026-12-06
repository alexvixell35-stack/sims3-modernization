# 370. Clouded progressive world load (Modernization core, Atlas extends)

2026-12-04, branch `feature/clouded-load-1204`. Design for all packages; package P1 (must-load census) built, NOT RUN.
Rodney 2026-12-04: load-time gains may rest on static evidence (no timing run); correctness tests still apply; the
feature lives in Modernization and Boundless Atlas only extends it. Same rule for every other Atlas speedup that
helps ordinary worlds (§5): one implementation in Modernization, Atlas calls it, nothing copied.

Goal: on an ordinary 2048 m world (Sunset Valley), the loading screen loads only the must-load lots. Every other lot is
born paged under a cloud and loads per tick after the loading screen, inside the clouded budget, with page decode on a
worker. Fog stages, the crossing gate and route-around (non-destination clouded lots unroutable for all Sims, household
Sims included; Rodney's one approved household change) apply. **Superseded for household Sims (Rodney 2026-12-05, docs/376
§11.6):** a household-scope Sim's route through a clouded non-destination lot pages that lot in instead; NPCs keep route-around
(`kCloudedHouseholdPlan`, `CloudedHouseholdCore.RouteAroundApplies`).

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

Fourth agent (2026-12-04): managed half built, default off: ts3fixes `CloudedBorn.cs` (switch `cloudedborn`, tunings
`kCloudedBorn`, `kCloudedVacant` false; counters 1980-1987). Mark after a first-visit load with no born set (lot facts only,
`CloudedCore.MarkFacts`: household, camera and active facts are decided live); live must-load scan once a second (household /
near / Sims / role / unknown scope / no active household = page in, one per frame); fill nearest the camera first, live and
unpaused only, from a light tick's slack (`CloudedCore.SlackStep`: 33 ms target, 8 ms cap, heavy tick empties the bank; until
P3 one lot's page-in still lands in one frame, the bank keeps the average inside the slack). Load-first (Rodney 2026-12-04):
Edit Town pages every born lot in, Play Flow every vacant one; pre-hooks `Lot.MoveIn(Household,bool)` (any move-in),
`LotManager.SelectRandomLotForNPCMoveIn` (vacant born lots passing EA's structural filter, then the result),
`RealEstateManager.ChooseLot` (candidates, prices), `MovingDialog.Show` (vacant lots, prices). With born lots present the fill
runs whatever the switch says (never left empty). Native hook sites re-read on Steam 1.67 (capstone): all verified (V-660-1).
"New game from the menu" check: `run.profile.loadWorld` / `load_world state LiveMode` goes to live mode with no active
household (rule 2 then pages every lot in at once); the player path is the family picker (`load_world state PlayFlow` +
`picker_play`, repro `start-picker-existing` steps passed 2026-10-29), which queue `clouded-p2-1204` uses (NOT RUN).
Remaining: P3 (multi-tick loader + save gate), the census of furnished vacant homes without a mailbox (the vacant repro is
hollow without one), world-file-changed refill run (manual).

## 10. Rerun1 marks 0 and the save-load source (2026-12-04, fifth agent)

**Why rerun1 marked 0 lots.** The job was a new game from `Sunset Valley.world` (family picker), not a save load. Every lot
hit refusal 5: lot `+0x3A8` is the lot's inline stream context and its `+0` package is the world database that `0xC63500`
opens, the DBPF subclass vtable `0x01048DA0` (or PackedStream `0x00FFD790`), never the plain `0x00FB2600` the Atlas port
compared against [verified, docs/51 V-660-2..4; slot `+0x28` of both DBPF vtables returns `[ecx+0x24]`, of PackedStream
`[ecx+0x1C]`, capstone on Steam 1.67]. Fix: `ClSource` takes both DBPF classes (path `+0x24/+0x28`, a trailing terminator
trimmed); PackedStream stays refused (ClOpen reopens the path as `0xFB2600`). The open line now names the refused source's
vtable.

**The save-load path [verified, V-660-5, I-660-8].** New game and save load run the same native path
(`LoadGame_Impl 0x742AC0` -> `0xAABCF0` -> `LoadWorld 0xC6CF80`), and slot `+0x24` reads each lot's objects either way. The
difference is the script side: on a save load `BeginLoadObjects` reads the whole OBJS graph into one reader, and native
objects pair with their managed objects by a save-wide index queued while slot `+0x24` reads the lot; `EndLoadObjects` runs
every `PersistPostLoad` and then clears the reader. A lot skipped on a save load leaves its script objects unbound (invalid
`ObjectId`, post-load already run) and nothing is left to bind them to later. So a save-load lot is **never skipped**:
`ClWorldFile` (the source must end in `.world`) gives refusal 11 for a `.nhd` source, whatever the skip list says
[the `.nhd` source of a save load is inferred, I-660-8; the reload step of the queue proves it: its set must come from
`manifest-read`, not the thunk].

What does work on save loads today (built in §9, now reachable): a lot born in a new game and still empty at a save is
saved empty (allowed: it is the world file's lot, untouched) and listed in the manifest sidecar; the reload is a save load,
those lots are empty in the `.nhd`, the manifest puts them back in the set and they page in from the world file. Content
equals vanilla because a born lot never left the world file's state. Gate: `CloudedBornCheck("roundtrip")` walks every lot
on the world file's skip list (native `ListRow`) and requires its object count and class census to equal the vanilla
first-visit row, none pending (`cloudedborn: roundtrip listed N equal N differs 0 pending 0`).

**Born on an ordinary save (Rodney: content from the save's own lot data) - designed, NOT built.** Two seams:
1. **Deferred bind (the real one).** Pre-hook `LoadSaveManager.EndLoadObjects`: for each skipped lot keep its reader
   entries (the objects queued for the lot's save indexes, their task stacks) out of the clear and skip their
   `PersistPostLoad`; at page-in open the working-copy `.nhd` read-only (DBPF, same `ClOpen`), run slot `+0x24` with a
   context over it so EA queues the (id, index) pairs again, then bind them through the held reader and run their
   post-load. Unknowns (RUN-FREE RE first, ~1-2 h): the native code that queues (id, index) and calls `BindLoadedObject`
   (not traced, I-660-8), whether the working copy `.nhd` stays byte-stable until the next save, and which script
   objects outside the lot point into the held set (references from Sims, households, situations: those lots are
   must-load anyway by rules 7/10/10b). Before a save every pending lot pages in (the save rewrites every lot from
   memory, docs/26 §1.2), so the next save holds the lot's content and never loses it. Effort ~4-6 h + 2 runs.
2. **Page out after a full load.** Load as EA does, then drop the cloudable lots' objects and page them back in from a
   sidecar copy of the lot's resources; no load-time gain (the point of clouded load), memory only. Not chosen.

**Rerun2 marks 0 again (2026-12-04, sixth agent).** The sv job was a new game (load_world `Sunset Valley.world`, PlayFlow; script
context `+0x42` clear, so refusal 5, not 4), and every lot source was PackedStream `0x00FFD790`, a standalone package reader with its
path at `+0x1C/+0x20` (docs/51 V-660-8). `ClSource` takes it (`ClPathAt`); `ClOpen` still reopens the path as `0xFB2600` (inferred to work:
the `.world` is a DBPF; a page-in rc -6 in rerun3 would disprove it). Build `native.clouded-p2e-1204`, queue `clouded-p2-rerun3-1204` (NOT RUN).
Selftest case plus mutation proof (dropping the accept fails `clouded-test.h:64`).

**Rerun3 marks 0, third cause (2026-12-04, seventh agent).** Refusal 5 is gone; SV refused all 92 lots and BP all 82 with
reason 6 (not listed). That is the expected first visit: no skip list exists yet, the load keeps every lot, then the managed
mark writes the list for the next visit (`src vt 0` only means no refusal 5 happened; the second load reads the 0-lot list).
The fault is the mark: `CloudedCore.Decide` refused every lot. Cause [inferred, not logged per lot]: the pin class `Mailbox`.
Every residential lot holds a mailbox, so every vacant-home candidate ended `kPinned`; community lots end on Sims, roles,
rabbit holes and the other pins (census rerun1). Mailbox's only world-start fixup is the static `Mailbox.OnPostWorldLoad`:
alarms (global), a return listener on the active actor's home (household, never born), and a prune of destroyed objects from
every mailbox's invisible list. P6 for Mailbox: the pin is lifted and `CbPageIn` replays that prune on the paged-in lot
(`CbMailboxFixup`). The mark line now logs the refusal mix (`no-count`, reasons, `pin <object> n`), so rerun4 proves the
cause or names the next pin. Selftest case plus mutation proof (Mailbox back in the list fails "Mailbox pin lifted").
Build `ts3fixes.clouded-p2f-1204` (native unchanged, `native.clouded-p2e-1204`), queue `clouded-p2-rerun4-1204` (NOT RUN;
adds `mark world .. lots [1-9]` and a page-in with `left=[1-9]`).

## 11. Before clouded ships in Modernization (default off, then on)

| Missing | Effort (wall clock with agents; runs separate) |
|---|---|
| Rerun2 green (marks > 0, page-in census=ok, mid-fill save + reload, round trip) on SV + BP | queued: ~70 min run, ~15 min read |
| Born on ordinary saves (§10 seam 1: deferred bind, page-all before save) | RE 1-2 h, build 4-6 h, 2 runs |
| P3 multi-tick loader + decode-ahead worker + save gate (one lot per frame today) | 2-3 h, 1 run |
| Vacant-home census (furnished vacant homes without a pin class per world; is `kCloudedVacant` worth it) | ~30 min + census run |
| Edit Town / real estate / move-in force-load: built (§9); needs a non-hollow repro (a vacant born home) and an Edit Town job | ~1 h + 2 runs |
| Fog visuals (P8, per-lot cloud while pending; today an empty lot shows bare) | ~2 h + 1 visual smoke; needed before default on |
| Save round trip on big saves (BP big save, several save/reload cycles, travel) | ~1 h queue work + 2-3 runs (needs the save-load born seam to matter) |
| EA 1.69 parity (`clouded.cpp` is Steam 1.67 only: table rows for ~25 addresses, both DBPF vtables) | 2-3 h static RE + build + 1 EA laptop run |
| World-file-changed refill (manual today) | ~30 min harness key + 1 run |
| Default ON decision: correctness green on all above + the static gain (§1) | Rodney |

## 12. Why rerun4 marks 0 lots, and what can be deferred (2026-12-04, static, nothing built)

Rerun4 mark lines (new game, `kCloudedVacant` on, Mailbox pin lifted):

| World | lots | world lot | a Sim is on the lot | a Sim refers to the lot | role, situation or service |
|---|---|---|---|---|---|
| Sunset Valley | 93 | 1 | 37 | 1 | 54 |
| Bridgeport | 83 | 1 | 24 | 7 | 51 |

`Decide` returns the first failing rule (`CloudedCore.cs:70-91`), so each lot is counted once, under the earliest reason.

### 12.1 The 54 / 51 "role, situation or service" lots are a census bug

- [verified] `Service.IsServiceRequested(lot)` returns the lot's `mLotsRequested` entry, else the virtual
  `DefaultIsRequested()` (decompiled `Sims3GameplaySystems/Sims3.Gameplay.Services/Service.cs:307-314`, base `false` at
  `:328-331`). Exactly two services override it to `true`: `MailCarrier` (`Sims3GameplayObjects/.../MailCarrier.cs:127-130`)
  and `NewspaperDelivery` (`NewspaperDelivery.cs:122-125`). So `CldServiceRefers` (`CloudedCensus.cs:85-93`) answers yes
  for **every** lot, and rule 10b refuses every lot that survives rules 1-10. The 54 / 51 are "all the rest", not real
  references; the real role and situation counts are masked.
- [verified] Neither service ever dispatches to a non-household lot: `MailCarrier.NeedsAssignment` (`MailCarrier.cs:106-108`)
  and `NewspaperDelivery.NeedsAssignment` (`NewspaperDelivery.cs:107`) accept only the active actor's home, the active lot
  or the player home lot. Those lots are household-exempt (rules 3-5) already, so ignoring the two default answers is exact.
- [verified] Roles at the mark: on a new game `RoleManager.Load` clears `mRoles` (`Sims3GameplaySystems/Sims3.Gameplay.Roles/RoleManager.cs:46-63`)
  and the mark runs from the world-loaded event, so the role walk adds nothing at the mark [the mark running before
  `RoleManagerTask`'s first fill is inferred, docs/51 I-660-10].
- [inferred, I-660-9] Situations at the mark: none or nearly none on a new game before Play; any that exist carry a Sim in
  flight, which rule 10 already counts.
- The same bug hits the live path: `CbScan` re-decides each born lot once a second with the same `CldScriptFact`, so a marked
  lot would page in at once. And the in-game census (§9, rerun1: SV 21, BP 32 "role, situation or service") has it too.

### 12.2 Role givers: a correctness gap the mark does not see

[verified] `RoleManagerTask` fills object roles by walking `Queries.GetObjects<IRoleGiver>()` (`RoleManagerTask.cs:60`,
`:295-298`). An `IRoleGiver` on a deferred lot is not in the world, so its role (bartender, pianist, stylist, register
clerk, ...) is never filled: not EA-equal. The mark sees no role at a new game (12.1), and only some role-giver classes are
pinned today (`BarProfessional`, `PoolBar`, `VelvetRopes`; `BarAdvanced` through `IHasWorldBuilderData`). Unpinned
role givers [verified by class declaration]: `BaristaBar`, `FutureFoodSynthesizer`, `Piano`, `StylingStation`, `TattooChair`,
`KissingBooth`, `ShowStage`, `BotShopRegister`, `ShoppingRegister`. Fix options: (a) pin any `IRoleGiver` object (one type
test in `CldFacts`, exact, costs those lots); (b) page in a born lot whose census holds a role giver before its role window
opens (`IRoleGiverExtended.GetRoleTimes` / `RoleData.IsValidTimeForRole`, the checks at `RoleManagerTask.cs:283-290`), from
the live scan, ahead of the task's next fill [exactness of (b) depends on the task's fill period, I-660-11].

### 12.3 Situations created later

[verified] `Situation`'s base constructor adds itself to `sAllSituations` (`Sims3GameplaySystems/Sims3.Gameplay.Autonomy/Situation.cs:94-105`)
while `Lot` is an abstract getter the subclass fills after (`:63`), so there is no single constructor hook that knows the lot.
Coverage today: the 1 s live re-decide (rule 10b) plus rule 10 (a Sim's queued target) and the destination page-in. Gap
[inferred, I-660-12]: a situation that reads the lot's objects in the same tick it is created (before a Sim queues anything)
would see an empty lot. On a new game and in ordinary play the lots this concerns are community venues, which also hold
role givers or rabbit holes (pinned), so the practical exposure is small; a counter (`situation on a pending born lot`)
should prove it before default on.

### 12.4 The 37 / 24 "a Sim is on the lot" lots: NPC homes

[verified in the logs' order] At a new game every NPC household is instantiated at home, so its home lot fails rule 7 (and
rule 13, `Occupied`, behind it; vacant-later only lifts `Occupied == no`). Deferring such a lot while its Sims exist means
Sims standing on an empty lot (no beds, fridge, doors): their autonomy, needs and routing differ from EA, and paging in "on
demand" is every tick they are home. The only exact way is not to instantiate those Sims at load either, which is the far-Sim
work (Dalexlol FX / FS / FM, Atlas docs). **Out of scope for Modernization.** A partial (defer an NPC home while all its
residents are away at work) has no load-time gain, since at load they are home.

### 12.5 Options ranked

| # | Option | Lots gained (SV / BP) | Effort | Exactness risk |
|---|---|---|---|---|
| O1 | Service fact: skip `MailCarrier` and `NewspaperDelivery` defaults (keep explicit `mLotsRequested` answers of every service); log every failing rule per lot in the mark (not only the first) | unblocks all 54 / 51 to rules 11-16; cloudable after it unknown, estimate 5-20 each [inferred: parks, beaches, fishing spots, empty-of-pins venues and vacant homes without `Bed`/`Counter`/`TV`] | ~30-45 min + 1 rerun (the mark logs the answer) | none (12.1: both services only serve household lots) |
| O2 | Role givers: (a) pin `IRoleGiver` now; (b) role-window page-in later | (a) costs the few lots with role givers; (b) wins them back | (a) ~10 min, with O1; (b) ~1-2 h + 1 run | (a) none; (b) low, I-660-11 |
| O3 | P6 replays for the next pins the O1 mark names (likely `Bed`, `Counter`, `TV` in vacant furnished homes) | vacant furnished homes: unknown, the O1 log counts them | ~30-60 min per class + run | medium per class (each fixup must be replayed exactly) |
| O4 | Situation-on-pending-lot counter, then a hook if it ever fires | 0 (guard) | ~30 min | closes I-660-12 |
| O5 | NPC homes | 37 / 24 | far-Sim scale | out of scope (12.4) |

### 12.6 Recommendation

Build O1 + O2(a) together on `bugfix/clouded-born-mark-1204` (one build, ~1 h with the selftest case: a lot with no
explicit request and only the two default services must decide `cloudable`; mutation: restoring the default answer refuses
it), then rerun the rerun4 queue. Its per-lot multi-reason mark line gives the real gain and names the next pin classes for
O3. Add O4's counter in the same build. Do not start NPC-home deferral in Modernization. If O1 shows fewer than ~5 cloudable
lots per world, clouded load in Modernization rests on O3 (vacant furnished homes) and on save-load born (§10 seam 1), and
the default-on decision (§11) should wait for those numbers.

### 12.7 Built (2026-12-04, branch `bugfix/clouded-born-mark-1204`, ts3fixes `clouded-p2g-1204`, queue `clouded-p2-rerun5-1204`, NOT RUN)

- O1: `CloudedCore.ServiceCounts` skips the default answer of `MailCarrier` and `NewspaperDelivery` (an explicit per-lot request of any service still counts); `CldServiceRefers` uses it for the census, the mark and the live re-check (all three share `CldScriptFact`). The explicit request is read through reflection; a missing field counts as none (both services serve household lots only, 12.1).
- Refusal log: per refused lot one line `cloudedborn: refused lot=0x.. objects=N rules: <every failing rule> | pins: <classes>` (capped at 40 per mark), and one `cloudedborn: mark blockers` line with lots per failing rule, lots per pin class and the sole blocker per lot (the next class to replay for O3). `CloudedCore.AllReasons` (first entry equals `Decide`). Census and mark name every pin of a lot; the live scan keeps the early exit.
- O2(a): pin classes `Piano`, `ShoppingRegister`, `BaristaBar`, `ShowStage`, `FutureFoodSynthesizer`, `StylingStation`, `TattooChair`, `KissingBooth`, `BotShopRegister`. `kApiVersion` 3.
- O4: counter `[1992]` (registry slots 1992-1993): situations first seen by the 1 s scan while their lot is still born; logged as `sitpending` in the status and the `cloudedborn: counters` line after the round trip. The seen-set holds only live situations and is cleared at world start and quit.
- Selftest `tools/selftest/cloudedcensus`: service default, explicit request, nine pin classes, `AllReasons`. Mutations (each fails): `ServiceDefaultIgnored` returns false (4 FAIL), `ServiceCounts` ignoring the chain (3 FAIL), `Piano` dropped from the pins (1 FAIL).

## 13. Rerun5: the mark works (SV 16, BP 2 lots), page-in does not (2026-12-04, triage, static)

Logs: `probe-out/queue/clouded-p2-rerun5-1204-2026-12-04-{sv-clouded-p2-1048,bp-clouded-p2-1101}-ts3native.log`.

1. **The status counters were not ours** [verified in code]. `UnseenOutfitDefer.cs` indexes `kOd = 1981` .. 1999 (its registry row
   named only the contributor range 2570-2588), so `registry.ts reserve` handed 1980-1987 and 1992 to cloudedborn. With
   `unseenoutfitdefer` on, "ok / failed / refills / manifests / unknown / differs / sitpending" were outfit-defer counts. Proof: the
   first status of both jobs reads `left 0 ... sitpending 2` while no lot was born (`CbScan` never runs with 0 born lots). So
   `failed 114`, `failed 16`, `sitpending 9` and `sitpending 7` say nothing about clouded. Fix: cloudedborn moved to 1952-1961; the
   registry lists 1981-1999 for unseenoutfitdefer. The native lines are the ground truth for rerun5.
2. **`foreign-objects ... objects=2` (SV 10 + BP 2 vacant lots) is EA's `Lot.EnsureLotObjects`** [verified: EA script, and the
   lots' census `e0d1208f` equals the census of `Mailbox` + `TrashcanOutside`, hash checked by brute force over every class name].
   `LotManager.PostLoadLot` runs `EnsureLotObjects` after each lot's load; on a skipped residential lot it creates a fresh mailbox
   and trash can, so the lot is not empty and the native page-in refuses it (-7) forever (also after the save: the manifest keeps
   them, `left 13` / `left 2`). These 12 lots held nothing else: skipping them gains nothing. Fixes: the mark skips a lot whose objects
   are all of the ensure classes (`CloudedCore.EnsureOnly`, `ensure-only N` on the mark line); a -7 lot whose objects are only
   ensure-class placeholders and has no household gets them destroyed (unused only) and pages in; the world file brings its own.
   The SV community lots with 1-2 foreign objects (`0908001d21c2c960`, `0908001d2809f2b0`, `0908001fdb5cdc40`) are handled the
   same when those are ensure classes; otherwise `cloudedborn: foreign lot=.. classes ..` names them [inferred: post box / trash can].
3. **rc=-21 (`objects=18 vanilla=39`, `8 vanilla=27`)**: -21 = the lot load ran and the native object count differs from the mark's
   [verified, `ClPageInImpl`]. The mark counted after `EnsureLotObjects`; native counts before it. That explains at most a few
   objects; the missing 21 / 19 are not explained [open, inferred candidates: a second resource group per lot, or world-start code
   creating children]. Fix: `CbPageIn` runs `EnsureLotObjects` (EA's post-load step) before the check and takes a -21 as 0 when count,
   census and worth then equal the mark. For the rest the evidence is now logged: `cloudedborn: marked lot=.. classes ..` per marked
   lot (vanilla classes) and `cloudedborn: differs lot=.. classes ..` after a page-in, so rerun6 names the missing classes.
   Correctness note: a -21 lot still leaves the set with fewer objects than vanilla (native `ClDoneImpl` behaviour) and is saved
   that way; rerun6 must show `differs` 0 before any default-on talk.
4. **`rc=0 objects=2 vanilla=2 census=differs`** (`f57b0023fe0b9190`, vanilla classes `PlantBoxwood` + `TreePalmDate` by the same
   census brute force): the count matched, so the class census or the lot worth differed; the managed line that says which went
   only to the 40-line ring [verified]. It now goes to ts3native.log with both censuses and worths [cause open].
5. **Thunk why codes** [verified, `kClWhy` / `ClWhy`]: 6 = not listed (first visit 92, second 76 + 16 skipped), 4 = script-context
   load flags set, which is the save load (92: every lot refused, as §10 requires; the set comes from the manifest). `src vt` is only
   written on a refusal 5; none happened, so 0 is expected, not a missing source class.
6. **sitpending** is counter pollution (1). Whether situations start on pending lots is unproven until rerun6 reads slot 1960.

Build `ts3fixes.clouded-p2h-1204` (native unchanged `native.clouded-p2e-1204`), queue `clouded-p2-rerun6-1204` (NOT RUN, SV only). BP now
marks 0 lots (both were ensure-only), so its repro would be hollow: dropped from rerun6 until the mark finds a BP lot.

## 14. Rerun6: page-in loads, the check ran too early (2026-12-04, triage, static)

Log: `probe-out/queue/clouded-p2-rerun6-1204-2026-12-04-sv-clouded-p2-1120-ts3native.log`. Status after game 1:
`left 5 marks 0 ok 11 failed 0 refills 0 forced 10 manifests 0 unknown 0 differs 11 sitpending 0`.

1. **marks 0, left 5: harness bug, a stale skip list** [verified, log + file times]. `lw\clouded\skip\Sunset_Valley.world.txt` was
   written by rerun5 (18:50, build p2g, 16 lots) and nothing deleted it, so rerun6's game 1 read it (`clouded: born list
   Sunset_Valley.world.txt lots=16`, `born lots 16`) and was a born game, not the first visit: `CbMark` runs only when the set is
   empty, so no mark line and `marks 0` (the slot move to 1952-1961 is fine). `left 5` = 16 - 10 Play Flow - 1 must-load at the
   status step, 10 s into live (the fill had not run). The list also predates p2h, which no longer marks ensure-only lots: 10 of its
   16 lots were Mailbox + TrashcanOutside only. Fix: `CloudedBornCheck("clean")` (native `Mark(4)`: deletes every skip list) is the
   first step of repros `clouded-born-sv` / `-bp`, at the main menu.
2. **forced 10 is by design** (§8 decision: Play Flow pages every vacant born lot in at once, `CbPageAll("play flow")`).
3. **census `811c9dc5` on every page-in, objects=4 vanilla=2: our bug, the check ran before script init** [log verified; mechanism
   inferred from Atlas docs/023 §9.8.2, verified there]. `811c9dc5` is the FNV-1a offset basis, the census of an empty class list:
   right after the native load, `Lot.GetObjects` (a native query by lot id) saw none of the lot's objects, also on the -21 lots with
   8 and 18 native objects. The load binds the script proxies; their init (`ScriptProxy.PostLoad`: `OnLoad`, `PlaceObjectOnLot`,
   `OnStartup`) runs in the host's next simulate pass. So `EnsureLotObjects`, called in the same script call, counted 0 mailboxes
   and 0 trash cans and created a second pair next to the world file's own: the doubled placeholders (4 = 2 + 2, same worth). EA's
   own `PostLoadLot` did not add any during the page-in (else the count would be 6). The worth gap of `f57b0023fe0b9190`
   (3900/5640) and the -21 count gaps (8/27, 18/39: the mark counts after init, `OnStartup` children included) have the same
   cause [inferred]. Fix: `CbPageIn` calls `Done` at once and queues the lot; `CbRunChecks` (each frame, also after the last born
   lot) waits until `CloudedCore.CheckReady` (two passes and lot queries see as many objects as the native list, cap 60 passes),
   then runs `EnsureLotObjects` + recompute and the check. The native `pagein-native ... census=` field is now always `ok`; the
   managed `cloudedborn: pagein ... passes=N ... census=` line is the result. Self-test + mutation (`passes >= 1`) in
   `tools/selftest/cloudedcensus`.
4. **Open.** (a) Lot `6c11001be6105fc0` stayed 2/2 after our `EnsureLotObjects` (no pair added) [cause open]. (b) The first hooks
   (`Lot.MoveIn`, NPC pick, `RealEstateManager.ChooseLot`, `MovingDialog.Show`) page a lot in and hand it to EA in the same call,
   before script init: EA's predicates then see an empty lot [inferred, same mechanism]; Play Flow pages vacant lots in long before
   a pick, but a must-be-exact fix needs the init to run first. (c) NRaas ErrorTrap logged 7 `SimDescription Removed` (Flores,
   Curious) and 3 destroyed doors at the save; other non-clouded runs show the same kind of entries, not proven ours or EA's.

Build `ts3fixes.clouded-p2i-1204` (native unchanged `native.clouded-p2e-1204`), queue `clouded-p2-rerun7-1204` (SV only: BP marks 0).

## 15. Rerun7 failed at the main menu: stale lists now deleted before launch (2026-12-04)

Rerun7 FAILed in 1.3 min: step `CloudedBornCheck("clean")` runs at the main menu, where the native born gate is not live: `cloudedborn: REFUSED native born not live` [repro bug]. Fix: the step is gone; the job key `clearUserDirs: ["ts3native/lw/clouded/skip"]` (queue.ts, game closed, files only, `ts3native/` paths only) deletes the stale born lists before launch. Queue `clouded-p2-rerun8-1204`.

## 16. Rerun8: first exact page-in; ponds, random fruit, save-load tomb rooms, refill-always (2026-12-04, triage, static)

Log: `probe-out/queue/clouded-p2-rerun8-1204-2026-12-04-sv-clouded-p2-1152-ts3native.log`. First exact page-in:
`pagein lot=0xF57B0023FE0B9190 ... objects=2 vanilla=2 worth=5640/5640 census=equal`. FAIL: `status left 3 marks 1 ok 1 failed 23 ... differs 0`.

1. **3 lots -7 `foreign ... classes LotPond`: the ponds are lot content made outside the object layer** [verified, EA script +
   log]. No script code creates `LotPond`; its `OnStartup` binds itself to a terrain pond through `World.GetAllPondIds` /
   `GetPondInfo(...).mObjectID`, so the engine makes one `LotPond` per terrain pond of the lot. The born skip leaves out only the
   lot's object layer (vtable +0x24), so the ponds still appear on the skipped lot, and the vanilla count (marked classes
   `LotPondx2` / `LotPond`) includes them. They must not be destroyed (the layer does not bring them back). Fix: the -7 path
   takes a lot whose objects are only EnsureLotObjects placeholders and ponds (`CloudedCore.WorldContentOnly`), destroys the
   placeholders as before, keeps the ponds and announces them to native (`Mark` op 5: the next page-in of that lot may find exactly
   that many objects, `ClBeforeOk`); the check (vanilla count includes the ponds) catches a layer that brought a second copy. The mark
   also skips lots holding only placeholders and ponds (no gain).
2. **`why=must-load: tomb room or apartment shell` in game 2: a save load gives every lot a TombRoomManager** [verified, EA
   script]. `Lot`'s object-group post-load attaches an empty `TombRoomManager` to every lot with saved data; only the world-builder
   first visit (`TombRoomManager.LoadWorldBuilderData` -> `CreateOrRemoveTombRoomManagerFromLotAsNecessary`) prunes them. So after a
   save every born lot read "tomb room"; at the mark (first visit) the fact was right. Fix: the fact is EA's own test, the lot holds
   a `TombRoomMarker` (a pin class, so a marked lot has none).
3. **2 lots rc=-21 off by one object: one `Ingredient` (fruit) fewer, random per EA load** [verified, EA script + log class
   lists `Ingredientx14` -> `x13`, `x9` -> `x8`]. `HarvestPlant` grows a Gaussian count between `NumHarvestablesMin` and `Max` with
   random quality, and `SoilAutoPlant` starts its plant Mature or Harvest by coin flip, so two vanilla loads of the same lot differ.
   Fix: objects hanging on a `Plant` (fruit) are left out of the mark's count, census and worth (worth minus their `Value`) and of the
   check and the round trip; the mark and pagein lines say `random=N`. The differs line now has `diff missing X; extra Y` against
   the mark's classes (kept in memory for the session). Worth minus `GameObject.Value` equal to the native lot worth's share of the
   fruit is [inferred]: a mismatch shows as `differs` (fails closed).
4. **`failed 23`** counted attempts: 2 lots at -21 plus every 5 s .. 5 min backoff retry of the 3 -7 lots (counters persist across
   the two games). It now counts each failing lot once per load.
5. **Every save reload was a refill (no count check)** [verified, capstone on `out-clouded-p2d\ts3native.asi` 0x10044B01..B2A:
   no compare between the stat and the refill branch]. `ClReloadPlan(size, time, ClStat(src, &cs, &ct), cs, ct)` let MSVC read
   `cs` / `ct` (0) before the stat; every manifest-read line of rerun5-8 says "world file changed" on an unchanged Sunset
   Valley.world (size and time checked). Fix: `ClPlanFor` stats first; the new build compares (0x10044B69..B7B). The selftest case
   covers the plan of an unchanged file; it does not catch the old argument order (MSVC evaluated it the other way in the test
   build), the disassembly check does.
6. **Dalexlol PR #902 (docs/901 §5) applied** [contributor data, checked]: (a) "skip only a lot equal to the world file that the
   save wrote empty" is the design already: the native skip refuses every save load (refusal 4 / 11), and a reload takes only
   manifest lots that are still empty (or foreign = ponds); fix 5 restores the count check on them. (b) `IRoleGiver` pinned by
   interface (`CldPinOf`; `RoleManagerTask` walks `Queries.GetObjects<IRoleGiver>()`, verified in 12.2), so role givers outside
   the nine class pins are covered. **Not applied, listed** (`docs/data/clouded-hot-type-pins.csv` on PR #902, coverage by class
   name [inferred]): `IShowController`, `UnchartedIslandMarker` (repeating alarms), `FishingSpot`, `DiveWell`,
   `IUnderwaterCaveDestination`, `IFieldTrippable` (world-wide destination picks), `Plant` / `Soil` / `LotPond` (weather and
   garden events), and the rest of the 54 (visuals, collectibles, spawn points: a pending lot lacks them until page-in). Next: a
   hierarchy pass over the 54 (docs/356 O1) to decide pin vs page-in trigger per type; `FishingSpot` / pond lots are the likely
   first (the marked SV lots are fishing parks).

Builds `native.clouded-p2f-1204` + `ts3fixes.clouded-p2j-1204` (kCloudedBorn, kCloudedVacant True), queue `clouded-p2-rerun9-1204`
(SV only: BP still marks 0; `clearUserDirs` as rerun8). Open: whether the layer load next to the ponds gives exactly the vanilla
count (rerun9 requires `pagein lot=0x0908001FDB5CDC40 ... census=equal`); the worth subtraction (3).

## 17. Rerun9: 5 of 6 lots exact; script spawns on a born lot (WeatherStone) stay beside the layer (2026-12-04, triage, static)

Log: `probe-out/queue/clouded-p2-rerun9-1204-2026-12-04-sv-clouded-p2-1241-ts3native.log`. Five marked lots page in with
`census=equal` (pond lot `0x0908001FDB5CDC40` included: the layer next to the kept ponds gives exactly the vanilla count, §16 open
point closed). FAIL: `status left 1 marks 1 ok 5 failed 2`, the sixth lot:
`foreign lot=0xF57B0023FE0B9190 objects=1 classes WeatherStone` then `pagein ... why=must-load: near a household Sim rc=-7`, in both games.

1. **The WeatherStone is a Seasons script spawn, not lot content** [verified, EA script]. Live-mode entry (`LiveModeState`, also the
   intro tutorial) calls `Responder.TrySpawnWeatherStone` -> `WeatherStone.TrySpawnWeatherStone`: with Seasons installed and enabled,
   outside travel worlds and the tutorial, when no stone exists, it creates one stone out of the world, picks a random community lot
   (not a port), places it with `FindGoodLocation` near the lot position (routable, empty tiles preferred, grass/dirt/sand) and adds
   it to the world (up to 10 lots tried). The mark runs before live mode (marked classes `PlantBoxwood,TreePalmDate`), so the vanilla
   count never holds it; the stone landed on the born lot, whose layer was skipped, so FGL saw an empty lot.
2. **The general mechanism**: the born skip leaves out only the lot's object layer. Everything on a born lot before its page-in was
   therefore made by something else, in three kinds: (a) `Lot.EnsureLotObjects` placeholders (closed class set, §13: destroyed, the
   layer brings its own), (b) terrain ponds (`LotPond`, §16: kept, in the vanilla count), (c) **any other object = made by script
   after the load** (WeatherStone at live-mode entry; also anything a world-start or gameplay pass drops on a random lot, a Sim leaves
   behind, and so on). There is no single EA pass to enumerate: the static sweep of every script DLL for code that creates an object
   and adds it to the world on a lot it picks from `LotManager` (all EPs/SPs/store) finds 24 files, from rabbit holes and careers to
   vehicles, so a class list would always miss one. The rule covers kind (c) by what it is, not by class: it stays beside the layer.
3. **Fix (ts3fixes.clouded-p2k-1204)**, the -7 path (`CbClearEnsure`): when script sees every native object on the lot
   (`CloudedCore.KeepBeside`: native count == placeholders + ponds + spawns; a native object whose script init has not run keeps -7
   and a later retry), placeholders go, ponds and spawns stay, native is told to load next to all of them (`Mark` op 5 with ponds +
   spawns), and the spawns' ids are kept for that lot's check (`cloudedborn: kept lot=.. spawns=N classes ..`). The check (`CbState`)
   leaves kept spawns out of count, census and worth (worth minus their `Value`, as for the fruit: [inferred], a mismatch reads
   `differs`). After the check (`CbSettleKept`): each kept spawn the layer now overlaps is moved by EA's `FindGoodLocationNearby`
   from its own spot (ignoring itself; its `SamePosition` pass tests the current spot first [verified, EA script], so a free spawn
   stays put); a spawn in use, slotted, a vehicle (may be a household car) or out of the world is never moved. A kept spawn whose
   class the layer also brought (`CloudedCore.SpawnTwins`: a create-if-missing spawn the layer now duplicates) makes the page-in read
   `differs` (fails closed, `kept-settle ... twins=N`). Household lots are never born and never reach this path.
4. **Second game `objects=2 classes WeatherStone`**: native counted 2 objects, script saw one stone, at load before live mode. With
   the fix this is `KeepBeside` false (native-only object, init pending): -7 once, then the backoff retry finds both visible
   [inferred; rerun10 shows it]. Side note [verified, EA script]: `sInstance` is set only by `TrySpawnWeatherStone` and never on
   load, so every live-mode entry after a save load can spawn another stone while the saved one stays (EA bug, no switch yet;
   candidate: bind `sInstance` to a loaded stone in `OnStartup`).
5. **The missing required lines were not the fix**: the repro stops at the first failed `mustMatch` (step 15, status after the
   reload), so `roundtrip ...` and `counters ...` (step 16) never ran. `cloudedborn: npcpick lot` ran in game 1 but answered only to
   the reflect call; `logRequire` reads ts3native.log (0 hits in every rerun so far), so `npcpick` now logs its line too.
   `clouded: born pagein-native ... rc=0 ... left=[1-9]` was met only when a lot without fruit paged in first: native compares its
   count right after the load, before script init, so every fruit lot reads -21 and the managed check decides (§13/§14). The
   require now takes `rc=(0|-21)`.

Builds `native.clouded-p2f-1204` (unchanged) + `ts3fixes.clouded-p2k-1204` (kCloudedBorn, kCloudedVacant True), queue
`clouded-p2-rerun10-1204` (rerun9 + `pagein lot=0xF57B0023FE0B9190 ... census=equal`, `kept lot=`, forbid `twins=[1-9]`).
Self-tests: `KeepBeside`, `SpawnTwins` (mutations `==` -> `>=` and `>` -> `>=` each FAIL). Open: the worth subtraction for kept
spawns (3) and the game-2 native-only object (4).

## 18. Rerun10: all 6 born lots exact; the reload poll could not hold, the save came after the fill (2026-12-04, triage, static)

Log: `probe-out/queue/clouded-p2-rerun10-1204-2026-12-04-sv-clouded-p2.log` (+ `-1329-ts3native.log`). Game 2 pages every born
lot in with `census=equal` (WeatherStone lot `0xF57B0023FE0B9190` included, §17 fix works); after the reload
`status left 0 marks 1 ok 6 failed 0 ... differs 0`. FAIL after 31.7 min:
`reflect_call until [{"path":"result","equals":0}] not met in 1200 s: 0`, plus missing `manifest-written` / `manifest-read`.

1. **The poll was a harness bug** [verified, code]: `reflect_call` answers the method's bare value (`CloudedBornLeft` = int 0);
   the runner (`repro.ts`, `repro-loop.ts`) read path `result` on it, which is undefined, so `equals 0` never held although left
   was 0 at the first poll. Fix: path `""` = the whole answer (self-test: bare 0 holds with `""`, times out with `result`; the
   mutation that drops the `""` case FAILs). The runner also checks `mustMatch` on the first answer, before the poll, so a
   reload that starts with born lots would fail `status left 0` at once: the poll is now its own step before that match.
2. **The manifest lines were a hollow save** [verified, log]: the background fill paged the last lots in within ~1 s of
   `npcpick` (`pagein-native ... left=0` at log line 3593), 45 s before `save_game`, so the save had no born lot; native writes
   no manifest then (`ClSavePost`: no line without lots or a set), the reload found none and ran the mark (`mark-refused`,
   a forbid hit too). Not a fix result.
3. **Fix (ts3fixes.clouded-p2l-1204, harness only)**: `CloudedBornCheck("hold")` stops the background fill (not must-loads near
   household Sims) until the world ends; world load and quit clear it, so the reload fills. Repro `clouded-born-sv` / `-bp`:
   `hold` right after game 2's load (mustMatch `hold left [1-9]`), `status left [1-9]` right before the save, then after the
   reload the `CloudedBornLeft` poll (path `""`) and `status left 0`. Queue `clouded-p2-rerun11-1204` (rerun10 + p2l + require
   `cloudedborn: hold left [1-9]`). Dry-run clean, NOT RUN. Open: a must-load near a household Sim could still page every
   born lot in before the save (rerun10: only 1 of 6 was must-load); the pre-save `left [1-9]` check FAILs that run as hollow.

## 19. Rerun11: two pond lots left out of the manifest came back with only their pond (2026-12-04, triage, static)

Log: `probe-out/queue/clouded-p2-rerun11-1204-2026-12-04-sv-clouded-p2-1421-ts3native.log`. The save landed mid-fill as §18
designed (`hold left 6`, `status left 4` before the save). FAIL: `roundtrip listed 6 equal 4 differs 2 pending 0
[0x0908001D21C2C960 objects 1/54 census 107acca7/9c2184e9; 0x0908001D2809F2B0 objects 1/46 census 107acca7/b6d96cb8]`.

1. **Cause [verified, log + code].** 4 lots were born at the save, but `clouded: born manifest-written lots=2`. `ClManifestWrite`
   kept a set lot only when it held 0 objects or was flagged foreign. The two failing lots are fishing parks whose marked classes
   include one `LotPond` each: the terrain pond is made outside the object layer, so it is on the lot while it is born (§16). The
   foreign flag is set only by a page-in attempt that ends -7; with the fill held, no attempt ran, so the lots were count 1, not
   foreign, and left out. EA saved them with only the pond, the reload (`manifest-read lots=2 of 2`) did not list them, and they
   stayed as saved. Census `107acca7` is not the empty lot (that is `811c9dc5`, §14): it is FNV-1a over exactly one class
   `Sims3.Gameplay.Pools.LotPond` [verified, hash computed]. The 2 listed lots (0 objects) paged in `census=equal`.
2. **Answers to the brief.** The manifest was written and read; the 2 lots did not match it because the write rule dropped them;
   the refill itself works (the 2 listed lots and every rerun9/10 pond lot), and EA's save record does not win over a refill.
3. **Fix (native.clouded-p2g-1204).** A lot still in the set never had its object layer loaded: `ClPageInImpl` refuses -7 before
   the load, and `ClDoneImpl` takes the lot out on any other end. So everything on it is not world-file content (terrain ponds,
   `EnsureLotObjects` placeholders, script spawns). `ClManifestRow`: every set lot found in the world is written, flagged foreign
   when it holds objects; a lot not found is dropped. `ClReloadTakes` (the old reload rule, now a function): a listed lot is taken
   when empty (foreign cleared) or foreign; a non-foreign listed lot with objects (filled after an earlier manifest) stays as
   saved. On the reload the lot holds its saved pond, native page-in returns -7, the managed -7 path (`CbClearEnsure`: placeholders
   destroyed, ponds and spawns kept, `Mark` op 5) loads the world file next to them: the same path as a fresh game (§16, §17).
4. **Design choice: manifest, not fill-before-save.** Paging every born lot in before EA writes would also be correct, but it
   costs the save time of every pending lot (rerun10: 6 lots, 16-35 ms each plus the script-init passes; a big world holds
   hundreds) and takes the gain away from the next load, which is the point of clouded load. The manifest path is the recorded
   design (§4, §10, Dalexlol #902 rule "skip only a lot equal to the world file that the save wrote empty": a born lot is never
   changed by the player, its only objects are ones EA or script makes again), and the fix is one rule. The EA save holds no
   mod data: the lot is saved as it is in memory (pond or placeholders only); the sidecar names it. A save loaded without the mod
   keeps those lots as saved (EA-valid, no layer content): unchanged from §4, Rodney's accepted trade.
5. **Household.** Household lots are never born (rule order in `CloudedCore.Decide`), so they never reach the manifest; the
   managed -7 path also refuses any lot with a household.
6. **Tests.** Native selftest `clouded-test.h` (manifest rows + reload rule, write-then-read of the rerun11 lot). Mutations, each
   FAILs the selftest: the old write rule (count > 0 not foreign = dropped), no foreign flag on write, a lot not found written,
   reload takes a non-foreign lot with objects, reload keeps the foreign flag on an empty lot.

Queue `clouded-p2-rerun12-1204` = rerun11 with `native.clouded-p2g-1204` (ts3fixes `clouded-p2l-1204` unchanged). Dry-run clean,
NOT RUN. Pass proof: `roundtrip ... differs 0 pending 0` after a save made with born pond lots.

## 20. Rerun12: save mid-fill round trip 6/6 equal; the kept line needs a forced spawn (2026-12-04, triage)

Logs: `probe-out/queue/clouded-p2-rerun12-1204-*`. The §19 fix works: after a save made mid-fill (`manifests 1`) the reload reads
`cloudedborn: roundtrip listed 6 equal 6 differs 0 pending 0` (both pond lots included) [verified, log]. The only FAIL was
`events not fired: ^ts3fixes: cloudedborn: kept lot=... spawns=[1-9]` (0 lines).

1. **Verdict: hollow repro.** The §17 path (script spawn on a still-born lot) needs EA's `WeatherStone.TrySpawnWeatherStone` to
   pick a born lot; it picks a random community lot, so in this run it landed on none. Nothing in the fix changed.
2. **Fix (ts3fixes.clouded-p2m-1204, harness only).** `CloudedBornCheck("spawn")` makes an object out of the world (WeatherStone,
   else a base-game fallback) and places it with `PlaceAtGoodLocation` near the first vacant born lot (never a household lot, none
   with a spawn already), logging `cloudedborn: spawn lot=0x.. class ..`. Repros `clouded-born-sv` / `-bp` call it after the
   pre-save `status left [1-9]` step: the save then holds a born lot with a spawn (manifest: foreign), the reload takes the -7
   path and must log `kept lot=.. spawns=[1-9]`, then page in `census=equal` (forbids `differs`, `foreign`, `twins=[1-9]` stay).
3. Queue `clouded-p2-rerun13-1204` (rerun12 + p2m + require `spawn lot=`). Dry-run clean, NOT RUN. Unproven: that the saved spawn
   survives the reload as the same object (the kept line and `roundtrip ... differs 0` decide).

## 21. rerun13 FAIL: p2m built without the switches (hollow)

`ts3fixes.clouded-p2m-1204` was built with plain `build-fixes.ts`, whose default tuning has `kCloudedBorn`/`kCloudedVacant` False (builds.json tuning showed it); the game log had no `settings on: ... kCloudedBorn` (833 on vs 835 in rerun12), nothing was marked (`status left 0 marks 0`), native `born open ... set=0`. Not a code bug: same source as p2l. Fix: `ts3fixes.clouded-p2n-1204` = `node tools/setup/build-fixes.ts --tag clouded-p2n-1204 --on kCloudedBorn,kCloudedVacant`, copy `build/ts3fixes-on-kCloudedBorn-kCloudedVacant.package`. The spawn op already uses `CreateObjectOutOfWorld` by name (no hard EP type reference). Queue `clouded-p2-rerun14-1204` (rerun13 + p2n). Dry-run clean, NOT RUN.

p2n also carries Dalexlol's (alexvixell35-stack) CldLog fix 73c7f4aa (cherry-picked as 608516b54; census lines reach ts3native.log), and the inputs `docs/data/clouded-hot-type-pins.csv` and `docs/data/rx6-createdsim-readers.csv` are copied from his PR #902 head (3feeff16d), PR not merged.

## 22. Rerun14: a native-only object kept one born lot back; the forced spawn was never in the world (2026-12-05, triage, static)

Logs: `probe-out/queue/clouded-p2-rerun14-1204-2026-12-04-sv-clouded-p2*` (+ `-1638-ts3native.log`, 3 NRaas ErrorTrap xml). FAIL 31.7 min:
`CloudedBornLeft` stayed 1 for 1200 s after the reload; `roundtrip` / `counters` (later steps) and `kept lot=` absent; forbid
`foreign lot=` 2 lines.

1. **Stuck lot is `0x0908001F397A8970`, not the spawn lot** [verified, log]: `foreign lot=0x0908001F397A8970 objects=2 classes
   WeatherStone` then `pagein ... why=fill rc=-7`, and no later page-in. It holds EA's own stone (live-mode entry after a save load
   spawns another one, §17.4). Native counts 2 objects, script sees 1: `KeepBeside` wants them equal, so every retry (5 s doubling
   to 5 min) stayed -7, silently (the foreign line logs once). Same pattern as rerun9 game 2 (`objects=2 classes WeatherStone`,
   also stuck at left 1). What the native-only object is: [inferred] something tied to the stone (the spawn lot read native 3 /
   script 2, stone + pond, and dropped both together); not verified.
2. **The forced spawn was out of the world** [verified, EA script + log]: EA's `GlobalFunctions.PlaceAtGoodLocation` only sets
   position and facing; `TrySpawnWeatherStone` calls `AddToWorld` itself, the §20 spawn op did not. The saved stone on
   `0x0908001D2809F2B0` came back out of the world; NRaas ErrorTrap logged `Out of World Object Found 2: ...WeatherStone` and
   destroyed it ~13 s after the reload, after which that lot paged in `census=equal` with nothing to keep, so no `kept` line.
3. **Fix (ts3fixes.clouded-p2o-1204)**. (a) `CloudedCore.KeepBeside(.., retry)` (api 6): the first try stays exact (a native
   object before its script init keeps -7); on a retry, after the 5 s backoff, a native object script still does not see is no
   layer object either (the layer of a still-born lot was never loaded, §19.3), so it stays beside the layer like a spawn:
   `Mark` 5 with the whole remaining native count, `kept lot=.. spawns=N hidden=M`. Script seeing more than native still refuses.
   (b) The check and the round trip leave kept spawns and the `hidden` count out (`sCbKept` / `sCbHidden` now live for the world
   session, cleared at world load, so `roundtrip` does not count the stone as lot content). Hidden objects are counted as they
   were at the page-in: one that later disappears reads `differs` (fails closed). (c) `foreign lot=` logs only on a refused
   retry (the first try is expected to refuse while init is pending). (d) Spawn op: `AddToWorld` after placement, destroyed when
   not in the world. Household lots return -7 before any of this (unchanged).
4. **Tests.** cloudedcensus selftest: retry cases (native 2 / stone 1, stone + pond + hidden, script > native refuses); mutations
   `retry` ignored (strict) and `>=` always each FAIL. Queue `clouded-p2-rerun15-1204` = rerun14 with p2o; regex cases for the
   `kept ... hidden=` line and the real rerun14 foreign line. Unproven: the identity of the native-only object, and that the
   rerun15 spawn survives the reload in the world (the kept line decides).

## 23. Bridgeport: which rule holds every lot (2026-12-05, static, from rerun5's mark)

Evidence: `probe-out/queue/clouded-p2-rerun5-1204-2026-12-04-bp-clouded-p2-1101-ts3native.log` (this worktree), new game,
`kCloudedVacant` on, O1 (MailCarrier/Newspaper default) already fixed. Its `mark blockers` line counts **every** failing rule per
lot; the 40 `refused lot=` lines give all rules and pins per lot for 40 of the 82 non-world lots. The line was 471 chars and
`DiagLine` keeps 470 (`UserDiag.cs`), so the `sole blocker` tail and the urnstone count were cut: fixed below. Dalexlol's census
(PR #877, older head before O1, after 3-10 min of play, first reason only: BP 39 Sim on lot / 32 role-situation-service) is
consistent: his role-situation-service lots are the O1 default answer, his extra "Sim on the lot" lots are visitors after Play.

| Rule (every failing rule, BP 83 lots) | Lots | First reason | Verdict |
|---|---|---|---|
| world lot | 1 | 1 | (a) stays |
| a Sim is on the lot (NPC residents at home at the mark) | 24 | 24 | (a) now, (c) far-Sim |
| a Sim refers to the lot (an NPC's `LotHome`) | 31 | 7 | (a) now, (c) far-Sim: the same 31 homes |
| residential, occupied (`vacant-later` lifts only unoccupied) | 31 | 0 | (a) now, (c) far-Sim |
| a household lives here | 31 | 0 | (a) now, (c) far-Sim |
| purchasable venue type (rule 14) | 17 | 17 | later: real-estate page-in exists (§9 pre-hooks); every venue also holds pins, so lifting it alone gains 0 |
| pinned object | 76 | 28 | per class below |
| no objects | 4 | 4 | nothing to gain |
| marked, then ensure-only (§13.2) | 2 | - | nothing to gain |

Pin classes (lots holding one): `IHasWorldBuilderData` 72, `Counter` 54, `Bed` 43, `ParkingSpace` 39, `TV` 37,
`ElevatorInterior` 36, `BuildableShell` 33, rabbit hole 19, `ObjectSpawner` 18, `Piano` 17 (now any `IRoleGiver`, p2o), `Vehicle`
8, `Crib` 3, `DigitalFishTank` 3, urnstone (count cut). Of the 40 logged lots, 15 are held by pins only: 9 by a rabbit hole (stays:
(a)), 5 by `IHasWorldBuilderData` + `Counter`/`Bed`/`TV`/`ParkingSpace` (+ `ElevatorInterior`/`BuildableShell` on apartments;
furnished vacant homes), 1 by `IHasWorldBuilderData` alone (14 objects).

**No exact one-line bug like O1 in Bridgeport.** Every remaining holder is a real world-start fixup, a Sim, or a venue.

**`IHasWorldBuilderData` (72 lots) is the widest pin, and it is replayable** [verified, decompiled
`Sims3GameplaySystems/.../WorldBuilderUtil/WorldBuilderData.cs` `StartupBegin` / `StartupComplete` / `GetWorldBuilderDataObject`]:
`CommonDoor`, `LightGameObject`, `Stairs`, `Pool` and 50 other classes implement it. At world start, if any `WorldBuilderDataObject`
exists, EA calls `LoadWorldBuilderData()` on every such object, then destroys every `WorldBuilderDataObject`. The data lookup is
per lot (the data object on the object's own `LotCurrent`), but the call is not a no-op without data: a door gets
`SetLockType(Anybody)`, a light `SwitchLightInternal(true)`, stairs `SetHiddenState()`. Exact replay at page-in (O3, not built):
record `HasData` at the born load's `StartupComplete`; on page-in apply `StartupBegin`'s per-lot steps to the lot's data objects
(destroy empty, destroy all when more than one, replace wrong instances), set the read mode with fresh caches, call
`LoadWorldBuilderData()` on the lot's objects (key remap cleared after each), destroy the lot's data objects, restore the mode;
the mark census must then leave out `WorldBuilderDataObject` (it is gone at the mark, present at page-in). Gain in BP alone:
~1 lot of 40 logged; with `Counter`/`Bed`/`TV`/`ParkingSpace` replays ~5 more (furnished vacant homes).

**Needs far-Sim (c):** the 31 NPC homes (Sim on lot, `LotHome` refers, occupied, household lives here: one cause, four rules).
**Needs P6 replays (O3), in gain order:** `IHasWorldBuilderData` (above), then `Counter`, `Bed`, `TV`, `ParkingSpace`,
`ElevatorInterior` / `BuildableShell` (apartments). **Stays (a):** world lot, rabbit holes, urnstones, household and near lots.

Built: `ts3fixes.clouded-p2p-1205` (commit a277d5022, `--on kCloudedBorn,kCloudedVacant`, read back True/True in builds.json):
`CloudedCore.DiagPieces` splits a mark line longer than 470 chars into `+ ` pieces, so `sole blocker` reaches ts3native.log;
every refused lot is logged (cap 40 -> 160). Diagnostics only. Selftest cloudedcensus 4 cases; mutation (tail loop dropped) 2 FAIL.
Repro `clouded-born-ip` = `clouded-born-bp` on `IslaParadiso.world`. Queue `clouded-bp-rerun1-1205` (NOT RUN): bp job = rerun15's
rules on Bridgeport (expected FAIL at `marks [1-9]`; wanted: the full per-lot table on the current pins), ip job = the second-world
candidate (needs marks >= 1 and the rerun15 round trip). Unproven: Isla Paradiso marks > 0 (Dalexlol's 0 was before O1;
houseboats, resorts and role givers may hold it too), and `load_world IslaParadiso.world` by name [inferred, like Bridgeport.world].
If IP marks 0 too, the second world needs the `IHasWorldBuilderData` replay first.

## 26. Isla Paradiso and Bridgeport: per-lot reason tables (2026-12-05, static, from `clouded-bp-rerun1-1205`)

Evidence: `probe-out/queue/clouded-bp-rerun1-1205-2026-12-04-{bp,ip}-clouded-p2-*-ts3native.log` (this worktree), build
`ts3fixes.clouded-p2p-1205`, every refused lot logged with all rules and pins. Both worlds: `hold left 0`. Counted [verified].

| | Bridgeport | Isla Paradiso |
|---|---|---|
| refused lots logged | 80 | 103 |
| NPC homes (Sim on lot / `LotHome` / occupied / household; one cause) | 31 | 27 |
| apartment or tomb shell only (no Sim) | 5 (+8 with venue) | 0 |
| purchasable venue (+ pins) | 17 | 16 |
| no objects | 4 | 4 |
| **pins only** | 23 | 56 |
| pins only, no rabbit hole (liftable by replays) | 10 | 47 |

IP pins-only lots by pin set: `ObjectSpawner`+wb 9, `MooringPost`+wb 8, `MooringPost`+`ParkingSpace`+wb 8, `Bed`+`Counter`+`TV`+wb 7,
rabbit hole+wb 6 (+1 rabbit hole alone, +1 `BikeRack`, +1 `ParkingSpace`), wb alone 6, `Bed`+`Counter`+wb 3, `Counter`+wb 2,
`Bed`+wb 1, `Bed`/`Counter`/`ParkingSpace`/`TV`/`Vehicle`+wb 1, `Bed`/`Counter`/`ParkingSpace`/`TV`+wb 1, `ParkingSpace`+wb 1
(wb = `IHasWorldBuilderData`). BP pins-only without a rabbit hole: `Bed`+`Counter`+`ParkingSpace`+`TV`+wb 5 (one + `ObjectSpawner`,
one + role giver), wb alone 2, `ParkingSpace`+wb 1 (+ the rabbit-hole lots, which stay).

**Expected marks with §27** [inferred, mark rules unchanged otherwise]: IP up to 46 (47 minus the `Vehicle` lot), BP up to 8
(10 minus the role-giver lot; the `ObjectSpawner` lot counts). Lots still go through the ensure-only and no-count filters.

## 27. Pin lever: exact page-in replay of EA's world-start fixups (2026-12-05, built, not run)

Static basis [verified, decompiled Sims3GameplaySystems / Sims3GameplayObjects, initializer order from EA's post-world initializer
list as reproduced by NRaas `OriginalPostWorldInitializers.xml`]. World-builder data (`WorldBuilderData`): `StartupBegin` (first
initializer) destroys empty data objects, all of a lot's when it holds more than one, replaces wrong instances, sets mode Read;
readers in that window: `DonatableComponent` / `TreasureComponent` / `TombObjectData` statics (keyed by the data, so only lots
with data objects), `TombRoomManager` (all `TombRoomMarker`s; still a pin), `AdventureComponent` (every object); `StartupComplete`
(last initializer): if `HasData` (any data object left anywhere) calls `LoadWorldBuilderData()` on every `IHasWorldBuilderData`
(54 classes; per-object data lookup by the object's `LotCurrent`; without data a door gets `SetLockType(Anybody)`, a light its
default on, stairs `SetHiddenState`), clears the key remap after each, mode None, caches dropped, destroys every data object, runs
and clears `PostLoadWorldBuilderData`. No consumer outside these reads the data (grep of every `WorldBuilderData.Get*` caller).
Per-class fixups: `Bed.PostLoadFixup` (end table in a bed slot unparented to the slot), `Counter.PostWorldLoadFixup` (sink in the
food-prep slot moved to the sink slot), `ParkingSpace.PostWorldLoadFixup` (parked vehicle reserved), `MooringPost.PostWorldLoadFixup`
(boat reserved, idle, tether, water footprint; no boat: footprint off), `TV.PostWorldInit` (EP4: a TV on the home-movie channel
replays it), `ObjectSpawner` statics (no-ops unless vacation pre-spawn or spawner warnings). All per-object, so restricting to the
paged lot's objects gives the same result for them; each is idempotent on a fresh object (one-shot state moves).

Built (`CloudedReplay.cs`, `CloudedCore.PinLifted`, `CloudedCensus.CldPinOf`, `CloudedBorn` mark + checks; native `clouded.cpp`):
- Hook `WorldBuilderData.StartupComplete` (read only, only with `cloudedborn` on): records `HasData` before EA's body.
- Mark: pins `world builder data` (only when `HasData` was seen and not edit-in-game), `Counter`, `Bed`, `TV`, `ParkingSpace`,
  `MooringPost`, `ObjectSpawner` (only on a non-vacation, non-future world without spawner warnings) are not pins for the
  cloudedborn mark; every other caller keeps them. Each row gets flag 8 when the mark load had `HasData`; native keeps bit 8
  (was masked to 2). Subclass names on the pin list (`Crib`, `BarProfessional`, ...) still pin.
- Page-in, after script init and before the census check (one pass later): EA's steps in EA's order on the lot's objects only:
  Bed, Counter, ParkingSpace, MooringPost, world-builder data (StartupBegin per lot; with flag 8: mode Read + fresh caches, the
  data-keyed statics (only when no other lot's data object exists), AdventureComponent per object, `LoadWorldBuilderData` per
  `IHasWorldBuilderData` with remap cleared, mode restored, new `PostLoadWorldBuilderData` subscribers run once), destroy the
  lot's data objects (always, as EA does), TV (EP4). One synchronous call, no yield: nothing else reads in the window.
- Household: only lots the mark found cloudable (no household, no Sim, no refs); a move-in pages in before EA reads the lot. No Sim
  is touched; results equal vanilla's world-start state. Known non-exact: `FuturisticWall` picks a random theme (random-equal,
  like the random fruit of §16); spawner alarm phase starts at page-in (random spawns, [inferred] equal in distribution).
- Not lifted: rabbit hole, urnstone, role giver, `Vehicle`, `BikeRack`, `TombRoomMarker`, `ElevatorInterior`/`BuildableShell`,
  NPC homes (far-Sim), venues.

Selftest cloudedcensus +5 checks (`PinLifted`, flag bits); mutation (world builder lifted without `HasData`) 2 FAIL. Native selftest
+1 block (mark keeps bits 2|8 only). Not yet done (handoff): native build + ts3fixes registration, queue `clouded-bp-rerun2-1205`. Built 2026-12-05: native.clouded-p2h-1205 (selftest ok, sha ca6d2cde28e2), ts3fixes.clouded-p2q-1205 (kCloudedBorn, kCloudedVacant True), queue `clouded-bp-rerun2-1205` (bp + ip, marks >= 1 on both, replay read-back and no-threw regexes), NOT RUN. cloudedcensus run.ts also pins the replay step order by source text (mutation: dropping the door/light LoadWorldBuilderData step FAILs).

## 28. Rerun2 marked 0 on both worlds: the mark ran before EA's world-start steps (2026-12-05, triage, static)

`clouded-bp-rerun2-1205` (native.clouded-p2h-1205 + ts3fixes.clouded-p2q-1205, switches read back on: `ts3fixes: settings on: ...
kCloudedBorn, kCloudedVacant`): `clouded: born mark-written lots=0` and `cloudedborn: hold left 0` on Bridgeport and Isla Paradiso.
The per-lot `refused` lines still list `pins: world builder data`; the mark summary still counts it (IP `pin world builder data 49`,
`pin rabbit hole 7`; BP sole-pin lots unchanged from §26). Counter/Bed/TV pins no longer show: those lifts are unconditional.
The read-back `cloudedborn: mark replays world-builder data ...` had 0 lines: it went only to the 40-line ring, not ts3native.log.

Cause [verified, decompiled Sims3GameplaySystems]: the mark ran from `World.OnWorldLoadFinishedEventHandler`. EA's own handler
there (`ToInWorldState.OnWorldLoadFinished`) only queues the scene-ready task that later enters `InWorldState`, whose `Startup`
runs the `PostWorldInitializers` (`WorldBuilderData.StartupBegin` first, `StartupComplete` last). So at mark time the
StartupComplete hook had not run, `sCbWbData` was -1 and `CloudedCore.PinLifted("world builder data", false, ...)` kept the pin on
every load. Our bug: the lift was wired, but read a value set later than its only reader.

Fix (ts3fixes.clouded-p2r-1205, commit 6443aaaee): the world-loaded handler only flags the mark (`sCbMarkPending`, cleared on quit);
`WbCompleteHook` reads `HasData`, runs EA's body, then runs the mark. The mark now records each lot after every world-start fixup
(data objects destroyed, LoadWorldBuilderData applied), the same state the §27 page-in replay rebuilds, so the class check compares
like with like. The read-back line also goes to ts3native.log. Rules and household exemptions unchanged. Selftest cloudedcensus:
mark-timing source check (HasData, then EA body, then mark; no mark in CbWorldLoaded); mutation (mark back in the world-loaded
handler) FAILs. Queue `clouded-bp-rerun3-1205` (bp + ip), dry-run clean. Expected [inferred, §26/§27]: BP up to 8 lots, IP up to
46 (lots held only by world-builder data); lots that also hold a rabbit hole, role giver, vehicle or NPC home stay refused.
Isla Paradiso's ErrorTrap ScriptError (destroyed doors found) is a correction log with 0 lots clouded: not ours.

## 30. IP rerun3: born docks held houseboat hulls; replayed data objects read as extra; kept Stairs twins (2026-12-05, triage, static)

(§29 is reserved for re-cloud.) `clouded-bp-rerun3-1205` job `ip-clouded-p2r` (native.clouded-p2h-1205 + ts3fixes.clouded-p2r-1205,
switches read back on): mark 42 lots, born load hold 26, spawn `lot=0x08F300546D514270 class WeatherStone`, save mid-fill
(`manifest-written lots=25`), reload (`manifest-read lots=25 of 25`), fill to `left=2`, then `CloudedBornLeft` stayed 2 for 1200 s.

1. **The 2 pending lots are Isla Paradiso docks holding a houseboat hull** [verified, log + decompiled `Houseboat` / `Gangway`].
   `pagein lot=0x08F300536B484D30 why=fill rc=-7` and `0x08F3005353628460 ... rc=-7`, then `foreign lot=0x08F300536B484D30
   objects=1 classes Stairs,HouseboatSmall` / `... 8460 objects=1 classes Stairs,HouseboatLarge`: native sees 1 object, script 2,
   so `KeepBeside` (script seeing more than native refuses, §22) keeps -7 on every backoff retry. Both were marked with
   `Gangway,Houseboat*,MooringPostWater` classes; the p2r `MooringPost` lift (§27) let every IP dock be born (18 docks, 10 with a
   houseboat). `Houseboat` (`ICanExistNotOnLot`, `IHasWorldBuilderData`) is the hull of a houseboat lot: its world-builder data binds
   it to its houseboat lot (`HouseboatLotId`) and to the dock's `Gangway` (`PortGangwayId`). The 10 refused `houseboat` lots (6 with
   a household) are the hulls' lots, so a born dock leaves a loaded (household) houseboat lot without its hull, or with a hull and no
   gangway port. How 2 hulls reached the save while their docks were born is [inferred, not traced]: not needed for the fix.
2. **GoHome route failures**: 36 `routefail autonomyfailcooldown: <NPC>, GoHome on Lot ...` lines, all in the reloaded session
   (load #3), 8 Sims of 5 families; the 40 most recent IP logs without clouded have 0-1. [inferred] houseboat households whose hull
   or gangway sat on a born dock (no port to walk home through). NPC homes were not born (every lot with a household is refused).
   No mark bug for homes; the dock pin covers it.
3. **Every play-flow check read `diff extra WorldBuilderData+WorldBuilderDataObject`** (IP 16, BP 5) at `passes=6`, while the
   checks that came at `passes=61` read `diff none`: the replay destroys the lot's data objects (§27, as EA does), and the destroyed
   object leaves the lot list some passes later than the one-pass gap. Our bug (check timing).
4. **Open, not fixed: kept `Stairs` twins.** Every page-in of a lot with stairs logs `kept lot=.. spawns=N classes Stairs` (a
   `Stairs` object exists on the born lot before its page-in, in the born new game too), the layer brings its own, and the check
   reads `kept-settle .. twins=1` -> `differs` (IP 19 `diff none` + twins, BP 6). Who makes the pre-page-in stairs (lot
   architecture load vs script) is not known; the next step is static RE of the `Stairs` create path. rerun5 forbids `twins=[1-9]`,
   so it stays FAIL on this until fixed.

Fix (ts3fixes.clouded-p2t-1205, `CloudedCore` api 7): (1) `Houseboat` and `Gangway` are pin classes (base-type walk, so
`HouseboatSmall/Medium/Large`), never lifted; IP docks stay loaded (expected mark ~42 -> ~24 lots [inferred]). (3)
`CloudedCore.CheckAfterReplay`: after the replay `CbRunChecks` waits until the lot lists no `WorldBuilderDataObject`, capped at
2 x `kCheckMaxPasses` (then checked, fails closed). Household rules unchanged (household lots never born). Selftest cloudedcensus
+6 checks + a source check (replay, wait, finish order); mutations (Gangway pin dropped, wait always true, wait line removed) each
FAIL. Harness: BP and IP jobs no longer require the SV-only lots `0x0908001FDB5CDC40` / `0xF57B0023FE0B9190` (rerun3 listed them
in the FAIL). Queues `clouded-bp-rerun5-1205` (bp + ip) and `clouded-p2-rerun18-1205` (sv), NOT RUN.

## 31. Stairs (and Pool) twins: the lot load's build managers make them on a born lot (2026-12-05, static + logs, built, not run)

Evidence: `probe-out/queue/clouded-bp-rerun3-1205-*-ts3native.log` (BP, IP) and `clouded-p2-rerun16-1205-*-sv-clouded-p2-2038-ts3native.log`
(SV, 17 marked lots, round trip `equal 6 differs 11`).

1. **The pre-page-in objects are architecture objects, not script spawns** [verified, logs]: every `kept` line over the three
   worlds lists only `Stairs` (BP+IP 29 lots, SV 9), `Pool` (1 each) and the forced `WeatherStone` (2). A lot marked with
   `Stairsx3` (vanilla count 119) reads `pagein-native ... objects=123 vanilla=119` right after the page-in with `kept ... Stairsx3,Pool`:
   the layer brought its full 119 including its own 3 Stairs and Pool, so the 4 pre-existing ones are additions. In a vanilla load
   the count is 119, so whatever creates them does not run when the layer brought them. SV round trip: every listed `differs` lot
   reads `objects now/vanilla` + exactly its kept `Stairs` count (e.g. `0x6C11001AF257C5D0` 180/175 with `Stairsx5`); after the
   reload the kept list is gone (cleared at world load) and the saved twins count as lot content. SV does have stairs lots (7).
2. **Who makes them** [verified for the call order, inferred for the Stairs creator]: `Lot_FinishLoad 0xACF170` runs
   `Lot_LoadObjectLayer 0xACE0D0` (our born skip is its slot +0x24 call) and then, still in the lot load, the per-lot managers:
   `+0x298 0xB552B0` (partition / rooms), `+0x2D8 0xC09FC0`, `+0x2BC 0xB6E4F0 -> 0xB6D8F0` (pool manager: `Lot/PoolManager/existingPoolObjects`,
   creates `PoolHelper` / `PoolLadder` objects), `+0x2C0 0xB587D0 -> 0xB57F20` (platform manager: `existingPlatformObjects`; per
   record looks the stored object up and creates one when the lookup fails), `+0x2E4`, then `+0x2C8 0xB675F0` (pond manager). The
   managers keep a record per architecture element and create the object when it is missing, so with the layer skipped they make
   fresh Stairs / Pool objects; the page-in calls only slot +0x24 and does not rerun them, so the layer's copies are extra. Which
   manager makes `Stairs` (the modular stairs data) was not pinned (REA was down; headless decompile of the five managers only):
   [inferred] the same create-if-missing pattern, by the count evidence in 1. Not a WorldBuilderData step and not EA script: the
   objects exist before script init of the layer and in the born new game before any world-start initializer could add them.
3. **Which copy stays** [inferred]: the pre-existing object is the one the manager's record now points to (it made it), so it is
   kept; the layer's copy at the same spot is the duplicate. Destroying the pre-existing one instead would leave the record on a
   dead object (the manager does not run again).

Fix (ts3fixes.clouded-p2u-1205, `CloudedCore` api 8): `CbClearEnsure` no longer treats `Stairs` / `Pool` (`is` checks) as kept
spawns: they are lot content (counted, census, never moved by `CbSettleKept`), recorded per lot (`arch lot=.. objects=N` line).
`CbRunChecks`, before the replay: `CbDropArchTwins` pairs each pre-existing object with one layer object of the same class at the
same spot (`CloudedCore.ArchTwins`: x/y/z within 0.05 m, same level, each pairs once) and destroys the layer copy (`arch-twins
lot=.. arch=N layer=M dropped=D busy=B`); the check then waits until the dropped copies left the lot (same wait as the data
objects). An unpaired or in-use copy stays and the check reads `differs` (fails closed); the lot is never a household's (the mark
refuses those; the drop checks `Household == null` again). Selftest cloudedcensus +6 `ArchTwins` cases + a source check (drop
before the replay, wait, architecture objects not kept); mutations (pair-once dropped, 1 m tolerance) FAIL. Queues
`clouded-bp-rerun6-1205` (bp + ip) and `clouded-p2-rerun19-1205` (sv) = rerun5 / rerun18 on p2u (native p2h unchanged): require
one `arch-twins ... dropped>=1 busy=0` line, forbid `busy>=1`; the twins, differs and round-trip `differs [1-9]` forbids stay. NOT RUN.

## 33. Rerun19: the stone lot's hidden object left after the page-in; hidden objects counted as they are now (2026-12-05, triage, static)

Logs: `probe-out/queue/clouded-p2-rerun19-1205-2026-12-04-sv-clouded-p2*` (`-2113-ts3native.log`). FAIL on one step only:
`roundtrip listed 17 equal 16 differs 1 pending 0 [0x0908001F397A8970 objects 15/16 census ab3f6ad7/ab3f6ad7]`. The §31 fix
held (10 `arch-twins` lines, no `busy>=1`, no `differs` at any page-in). (§32 is the re-cloud lane's.)

1. **The lot is exact; the count rule was not** [verified, log arithmetic]. Vanilla (mark, game 1): `marked lot=0x0908001F397A8970
   objects=16 random=10` and the listed classes sum to 16, so native minus fruit equals what script sees: no native-only object
   in vanilla. After the reload (game 3) the lot was still born: `kept lot=.. spawns=1 hidden=2 classes WeatherStone` (the forced
   stone from game 2 + 2 native-only objects), the page-in read `objects=16 vanilla=16 census=equal`, and the round trip a few
   seconds later `15/16` with the census still equal. `CbState` counts `native - fruit - kept - hidden` with `hidden` fixed at the
   page-in, and the class census (everything script sees) did not change, so the drop of one is a native-only object that went
   away: 2 then 1. The other stone lot (`0x090800218A79BDF0`, `spawns=1 hidden=1`) stayed equal, as did rerun14's stone lot
   (native 2 / script 1): one native-only object rides with a stone [inferred], the second one on this lot was transient. What
   it is: [inferred, not verified] EA's own stone of this live-mode entry (§17.4: `sInstance` is not set on load, so live mode
   spawns another stone) seen natively while `TrySpawnWeatherStone` placed it before it was added to the world or moved on.
   Neither copy is lot content (vanilla has none), so nothing was lost.
2. **Fix (ts3fixes.clouded-p2v-1205, `CloudedCore` api 9)**: `CloudedCore.HiddenNow(atPageIn, native, visible)` = the native-only
   objects as the lot holds them now (native count minus every non-Sim object script sees), never more than at the page-in.
   `CbState` (page-in check and round trip) subtracts that instead of the snapshot. Fails closed both ways: a native-only object
   that appears after the page-in is not subtracted (count differs); one script sees more than native subtracts none. Lots
   without a page-in hidden count (every lot but kept ones) are unchanged; household lots are never born (unchanged).
3. **Tests**: cloudedcensus +6 `HiddenNow` cases (the rerun19 numbers read 16/16) and a source check that `CbState` uses it;
   mutations (snapshot only, `Max` instead of `Min`, no cap) each FAIL. Queues `clouded-p2-rerun20-1205` (SV) and
   `clouded-bp-rerun7-1205` (BP + IP) = rerun19 / rerun6 repinned to p2v (native p2h unchanged). Unproven: the identity of the
   native-only objects (a native lot-object dump would name them), and BP/IP on p2u/p2v (rerun6 had not run at this writing). NOT RUN.

## 34. Rerun6 bp: the harness spawn skipped the only born lot as "has spawn" (2026-12-05, triage, built, not run)

Evidence: `probe-out/queue/clouded-bp-rerun6-1205-2026-12-04-bp-clouded-p2u-2130-ts3native.log` (p2u). `hold left 3` is unchanged
from rerun3; after npcpick and the fill 2, then 1 lot was born (forced 7), so the count is not a regression. The step failed:
`spawn none placed (born 1) skips F5900032D8AD2250 has spawn` for 300 s. That lot was marked with `Stairsx6,PlantHedge,...` (15 objects),
and `CbSpawns` counts every object that is no placeholder or pond, Stairs included; since §31 architecture is lot content, not a spawn.
No `kept` or `foreign` line names the lot, so the answer came from architecture or lot objects, not a script spawn [inferred: the
objects' classes were not logged].
**Fix (ts3fixes.clouded-p2w-1205, `--on kCloudedBorn,kCloudedVacant`, builds.json read-back True/True):** `CbForceSpawn` ignores
`CbArchObj` objects; a lot that holds a real script spawn answers `spawn lot=0x... class <X> existing left N` (the kept path is
exercised by that object, and `kept lot= spawns=[1-9]` still has to fire in the log); otherwise it places the stone as before.
Household lots stay skipped. Regex unchanged (it already matches); a regexCase for the `existing` line was added.
Queue `clouded-bp-rerun8-1205` (BP + IP, NOT RUN). IP job of rerun6 was still running at write time (not read).

## 35. IP rerun6: two round-trip lots; one is §33's case, one names no class (2026-12-05, triage, diag build, not run)

Evidence: `probe-out/queue/clouded-bp-rerun6-1205-2026-12-04-ip-clouded-p2u-2142-ts3native.log` (native p2h + ts3fixes p2u, switches
read back on). Every step passed but the round trip: `roundtrip listed 24 equal 22 differs 2 pending 0 [0x08F3005343EB3F30 objects
113/105 census 9cb15388/22dd2f18; 0x08F30052956C2A80 objects 56/57 census 29a6b994/29a6b994]`.

1. **`0x08F30052956C2A80` (56/57, census equal) is the §33 case, fixed in p2v** [verified, log arithmetic]. The stone lot paged in
   again after the reload (game 3): `kept lot=.. spawns=1 hidden=2 classes WeatherStone`, `pagein-native .. objects=61 vanilla=57`,
   `kept-settle .. moved=0 stuck=1 twins=0`, `pagein .. why=fill rc=0 .. census=equal`; the round trip read 56 = native 59 - stone 1
   - hidden 2 (p2u's page-in snapshot). Script then saw 58 non-Sim objects, so `HiddenNow(2, 59, 58)` = 1 and the count is 57:
   equal. No new code.
2. **`0x08F3005343EB3F30` (113/105, census differs): the extra classes are not in the log** [verified that they cannot be read;
   cause inferred]. The lot (vacant residential, 2 stories, a `StaircaseSpiralClassic`, `Stairsx2`) paged in at the start of game 2
   (`why=play flow`): `arch lot=.. objects=2 classes Stairsx2`, `pagein-native .. objects=108 vanilla=105`, `arch-twins .. arch=2
   layer=5 dropped=2 busy=0`, then `differs .. objects=106/105 .. diff extra WorldBuilderData+WorldBuilderDataObject` at
   `passes=120` (the §30 wait cap, as on 11 other lots that round-tripped equal). Nothing names it in game 3: the round trip prints
   counts and hashes only, the mark's class list was dropped after the page-in check, and the 470-char log cap cut the class
   lists. Two facts point at the twin drop: `layer=5` against a vanilla `Stairsx2` (3 layer `Stairs` without a pre-existing twin;
   the other spiral lot `0x08F30052D7B71A60` read `arch=3 layer=4`) and the lot being the only paged-in one that differs.
   `StaircaseSpiral*` derives from `GameObject`, not `Stairs` (no architecture class here). [inferred, docs/51 I-660-16] the
   unpaired layer `Stairs` ride into the save and come back with copies on the reload; spawner products, a household move-in and
   data objects are not ruled out. No exact fix without the class names (a guess could hide a real difference).
3. **Diag build (ts3fixes.clouded-p2x-1205, commit 5b9eeed06, `--on kCloudedBorn,kCloudedVacant`, builds.json read-back
   true/true)**, no behaviour change: the mark's classes stay for the session (cleared at the next mark); `CbRoundTrip` logs
   `roundtrip-diff lot=0x.. objects a/b diff <ClassDiff>` per differing lot; `arch-twins` appends `unpaired <Class@L<level>>` for
   layer copies with no pre-existing twin. Selftest cloudedcensus source check; mutation (the page-in `Remove` back) FAILs. Queues
   `clouded-bp-rerun9-1205` (BP + IP) and `clouded-p2-rerun21-1205` (SV) = rerun8 / rerun20 on p2x (native p2h unchanged), dry-run
   clean. NOT RUN. Next: if rerun9 ip names `Stairs`, find which manager owns stairs records (§31.2) and pair by record, not by spot.

## 37. Collect-all runs: one clouded run reports every difference (2026-12-05, built, not run)

Rodney's rule: a clouded game run must report **every** difference, not stop at the first. Harness + diag only, no behaviour change.

1. **Soft steps** (`tools/harness/repro.ts`, `repro-loop.ts` `softGate` / `softVerdict`): `"soft": true` on a repro step records a
   failure (step error, `mustMatch`, `until` timeout) as `SOFT FAIL step N <cmd>: ...` and the repro goes on; the run ends
   `FAIL: N soft step failure(s): ...` with every one listed. Crash, hang (stall guard, `watchGame`) and a hard step stay immediate stops;
   a hard stop after soft failures prints them first. `repros.json` `clouded-born-sv/bp/ip`: steps 10 (npcpick), 12 (still empty at the save),
   13 (script spawn), 18 (fill wait), 19 (fill done), 20 (round trip) are soft. repro-loop self-check: gate, verdict, source wiring;
   mutation (`mustMatch` back on a hard `fail()`) FAILs.
2. **Whole diag lines** (`CbDiag` = `DiagPieces` at 470, the a277d5022 split, continuation lines `ts3fixes: + ...`): marked, refused (mark
   refusal reasons + pins), foreign, kept (spawns, hidden, classes), arch, arch-twins (unpaired), pagein, differs, kept-settle,
   roundtrip-diff and the round trip list. `differs` and `roundtrip-diff` add `leveldiff +Class@L1 x2,-Class@L0` (`+` = the lot now holds more
   than the mark, `-` fewer; level = the object's `Level`; the mark's `Lv` list rides next to its class list, cleared at the next mark).
3. **End summary** after the round trip: `clouded summary: world=<w> lots=<listed> equal differs pending kept hidden twins unpaired
   classes=<top diff classes, "+Class@L1 x2,...", at most 12, or none>`. `world=` (one world per run) stands where the brief said `worlds`.
   kept / hidden / twins / unpaired / classes are session totals (reset with the mark).
4. **Offline digest** `node tools/harness/clouded-digest.ts <job log dir> [--prefix <queue>]`: joins the pieces, prints per world every lot
   with a signal (last page-in line not equal, differs, roundtrip-diff, kept, twins, unpaired, foreign), the round trip and summary lines, the
   mark refusal counts, and a class-by-world table. Self-check uses real rerun19 sv and rerun6 ip lines (page-in, kept, round trip,
   arch-twins, a mark-blockers continuation, refusals) plus the new §37 line shapes. Run on rerun6's logs it lists 8 bp / 18 ip lots whose
   check differed at `rc=-21` and the two round-trip lots.
5. **Build** `ts3fixes.clouded-gapb-1205` (commit 120ae0f93, `--on kCloudedBorn,kCloudedVacant`, builds.json read-back true/true,
   sha256 25b7cd7b...); native `clouded-p2h-1205` unchanged. Queue `clouded-all-gapb-1205` (SV + BP + IP in one queue = rerun21 + rerun9
   rules, repinned, plus the summary line required; regexCases for it), dry-run clean, NOT RUN, correctness only (one game per job, ~35 min each).
   Read it with the digest.
6. Not done: the page-in check still runs inside the game's frame loop and its `census=differs` stays a logForbid (the job ends FAIL by design);
   `kept-settle` / `kept` still print classes only for script spawns (hidden native-only objects have no class name; count only).

## 38. Gap audit C: every open or inferred clouded / re-cloud claim (2026-12-05, static, built, not run)

Sources: this doc §22-§35, the re-cloud branch `feature/recloud-1204` §23-§32, docs/51 I-660-*/I-666-*, the code, commit bodies since
12-04. Native Steam 1.67 read with headless Ghidra (REA would not start); managed from the decompiled DLLs (local only). Build
`ts3fixes.clouded-gapc-1205` (commits f4acbe7d9, 0236df616; `--on kCloudedBorn,kCloudedVacant`, builds.json read-back true/true;
native p2h unchanged), NOT RUN. Re-cloud items are on `feature/recloud-1204` and are NOT fixed here (handoff).

| # | Item | Status | Evidence | Fix / commit | Runtime check |
|---|---|---|---|---|---|
| G1 | Dropped Stairs/Pool twin carried world-file state? | **bug, fixed** | EA keys world-builder data by object id (`WorldBuilderData` per-system dictionaries by `ObjectGuid`); `Stairs.LoadWorldBuilderData` reads `mIsHidden` by `ObjectId`, `Pool` is `IHasWorldBuilderData` [verified, decompiled]; the layer copy has the world-file id, the kept copy a new one, so the replay found no data for the kept copy | `CloudedCore.Rekey` + `CbRekeyWbd`: the layer copy's entries move to the kept id before the drop; conflict or unreadable keeps the copy (differs); selftest +6, mutations FAIL (f4acbe7d9) | `arch-twins ... wbd=N` (no `wbdkept=`) |
| G2 | Which copy to keep (I-660-13/14) | **verified** | the modular-stairs pass `0xB22B00` runs inside `Lot_LoadObjectLayer 0xACE0D0` (site `0xACE1F5`), after slot +0x24 under the same success check; per stair group it looks the record's object up (`0xC6DE30`, on this lot), creates a new Stairs on a miss (`0x76D190`) and writes the new id into the record, then binds routing slots (`0xB201A0`); `0x835110` reruns it (save `0xC6BCC0`, routing build, bulldoze) and would make a third copy if the manager copy were dropped | none: keeping the manager copy is right | - |
| G3 | Can Sims use stairs after the drop? | needs runtime | the kept copy is a full Stairs (OnStartup adds its portal component, `0xB201A0` bound its routing slots) [verified]; use not observed | - | a Sim climbs stairs on a paged-in lot (no `routefail` naming Stairs) |
| G4 | 3 unpaired Stairs on IP `0x08F3005343EB3F30` (§35) | inferred cause | no class derives from `Stairs`, `StaircaseSpiral*` is a `GameObject` [verified]; `0xB22B00` puts groups with node+0x15 < node+0x18 on a delete list (`0xB1EC90` -> `0xB1E2B0`) [verified the branch, inferred that it deletes the group's Stairs]: in vanilla the layer's extra Stairs are deleted there, on a born lot the layer comes later and they stay with no record | not fixed (handoff: destroy layer Stairs no record names) | p2x rerun9 ip `arch-twins ... unpaired Stairs@L..` |
| G5 | Hidden native-only objects (§22/§33) | open, gaps A | gaps A (`gaps/a-catalogue-1205`) had no commit at audit time | - | gaps A's catalogue |
| G6 | ObjectSpawner alarm phase | **verified, equal in distribution** | the spawner alarm is set in `OnStartup` with a random delay and never saved; vanilla re-randomises it on every load, so a page-in only delays the first spawn by the page-in time | none | - |
| G7 | FuturisticWall random theme | **verified, random-equal** | the theme is drawn only in `LoadWorldBuilderData`, a theme stored in the data wins; the replay calls it as EA does (and G1 keeps the data keyed) | none | - |
| G8 | Houseboat hulls in the save while docks were born (§30) | inferred, pins complete | a hull is made out of world and placed at the gangway slot, found again only through world-builder data [verified]; native 1 / script 2 on the dock suggests the hull is not in the dock's layer [inferred], so it loads with the world; NPC port moves only use ports with a gangway [verified]; p2t pins `Houseboat`/`Gangway` (base-type walk) keep every dock with a hull loaded | none (p2t) | per hull: `hull id lotCurrent hbLot gangwayAlive` if a dock is ever born again |
| G9 | Household rules: twin drop on a move-in lot | **bug, fixed** | `Lot.MoveIn` pre-hook pages in before EA's body, the check (drop, replay) runs frames later with `Household` set; the drop skipped it, so a household home kept duplicate Stairs | drop runs there too (in-use copies stay); source check + mutation (f4acbe7d9) | - |
| G10 | Household rules: move-in page-in that fails (-7) | **needs runtime, logged** | the retry after EA's body finds `Household` set and refuses forever (never touched): the household would live on a lot without its layer [inferred rare: Play Flow and the fill page vacant lots first] | diag only (0236df616) | `cloudedborn: household-born lot=0x.. tries=N` must never print |
| G11 | Replay / spawn household rules | verified | the replay runs only on lots the mark found cloudable (no household, no Sim) or a move-in lot whose result equals vanilla; `CbForceSpawn` and `CbClearEnsure` skip household lots; unknown scope counts as household (counter 1958) | none | - |
| G12 | GoHome route failures after the IP reload (§30) | inferred | entering a houseboat lot needs the hull, then a gangway, ladder or boat (`SimRoutingComponent`) [verified]; a missing hull/gangway breaks GoHome; the run's cause not proven | none (p2t pins) | on a GoHome routefail: `LotHome.IsHouseboatLot / hull / gangway` |
| G13 | Spawns on several lots, manifest + save | verified by code | kept spawns, hidden and arch lists are per lot (`sCbKept/sCbHidden/sCbArch[id]`), spawns ride in the save, manifest rows are per lot | none | game 3 shows >= 2 `kept lot=` lines when the harness spawns on 2 lots (no queue does yet) |
| G14 | World file changed between save and load | verified by selftest | `CloudedCore.ReloadPlan` refills born rows on size/time change, unknown facts refill (selftest); no queue key swaps a world file | none | MANUAL |
| R1 | Re-cloud never ran end to end | needs runtime | rc1h not run | - | `recloud-rc1h-1204` |
| R2 | `RcOut` walk cost | partly fixed, needs runtime | rc1f census walk gone (`LotCount`/`LotObject` reuse); still per page-out: `RcBuildStatics` reflection over all types, `RcSeed`/`RcPageSet` world walks [inferred tens of ms to 1-2 s] | handoff: build statics once per world | `recloud stage=seed` -> `write` ms |
| R3 | Clouded task after reload | verified ok | task per world epoch, old task clears only its own epoch (e44774c08); race: epoch read at first run, not at creation [inferred rare] | handoff: pass the epoch to the task | - |
| R4 | NPC homes excluded everywhere | **bug, not fixed here** | `RecloudDecide` never checks `Occupied`; the NPC-home check is a Sim's `LotHome`, and only Sims in the world are listed: an NPC home with no resident instantiated passes `recloud` and `recloud:<id>` | handoff: add the occupied fact to both rule arrays + mutation | - |
| R5 | D3: page in before save | **bugs, not fixed here** | `RecloudSavePageIn` yields (`Sleep(0)`) before EA sets save-in-progress: a queued re-cloud can run and the lot saves as an empty shell; a check finishing in the yield removes its lot and the indexer throws (remaining lots skipped); `ClPrune` keeps 5 manifests and `ClPrunePages` can then delete a page an older save still needs [inferred] | handoff: saving flag checked in `RcStep`, `TryGetValue`, never prune a manifest with a `CL_PAGED` row | - |
| R6 | Re-cloud household rules | verified | `RecloudDecide`: active lot, home, property, near household / selected Sim, unknown = household, per-object Sim refusals; `HouseholdToo` never applies | none | - |

## 39. Gaps B + C merged: one diagnostic build and queue (2026-12-05, built, not run)

Branch `gaps/bc-1205` = `gaps/clouded-1205` + B (collect-all, section 37) + C (audit, section 38). Build `ts3fixes.clouded-gapbc-1205` (`--on kCloudedBorn,kCloudedVacant`, builds.json read-back true/true); native stays `native.clouded-p2h-1205` (no native change). Queue `clouded-all-gapbc-1205` (SV + BP + IP, soft steps, summary line) adds the gap-C checks: `household-born lot=` forbidden (G10), `arch-twins ... wbd=` required (G1), the `arch-twins ... unpaired` line (G4, IP 3F30 classes) and `routefail` lines naming a paged-in born lot (G3) are listed by `clouded-digest.ts` (soft, not gated: the queue has no soft log rule). Not armed.
## 36. Catalogue: what EA creates, re-creates or changes when a lot loads (2026-12-05, static, nothing built)

Sources: headless Ghidra decompile of TS3W.exe Steam 1.67 (REA could not start its Ghidra client) and the decompiled Steam 1.67
script DLLs (Sims3GameplaySystems, Sims3GameplayObjects, Sims3StoreObjects, SimIFace, UI, ScriptCore, ~9,700 files). Machine-readable
copy: `docs/data/clouded-lot-load-creators.json`. Ledger: V-660-10..12, I-660-17..21 (I-660-13 now verified). Rules: **WF** world file
is the source; **REC** engine re-creates from a record, pair by record id; **ENG** engine-only, never in the layer, keep; **RP**
script re-creates or fixes, skip on a born lot and replay on the lot's objects after page-in (§27); **SPAWN** keep beside the layer
(§17, §22); **PIN** never cloud.

### 36.0 Hook -> rule (classify by behaviour, for a runtime type classifier)

A classifier inspects each object's type (reflection, cached per type) and takes the first matching row; any world-start hook it
does not know pins the lot (fails closed). EP, store and mod CC types get the rule of the hook they carry, not of their name.

| # | Hook (how EA reaches the object) | Detect | Replayed by a page-in? | Rule |
|---|---|---|---|---|
| H1 | native build-manager record (§36.1): helper kinds of `0x76D190` | type is `Stairs`, `Pool`, `Platform`, `LotPond` (closed native set, V-660-11) | no: created at born load | REC (`Stairs`/`Pool`/`Platform`), ENG (`LotPond`) |
| H2 | `IHasWorldBuilderData` (`WorldBuilderData.StartupComplete`) | interface | yes, by the §27 replay | RP |
| H3 | static PostWorld*/PostLoad* method in the `PostWorldInitializers` XML (I-660-20) | declaring type (or a base) has a static method of that name family no C# calls | only when listed in the §27 replay | known per-object fix-ups (§27, §36.2): RP; any other: PIN |
| H4 | instance `OnStartup` / `OnLoad` / `OnCreation` / `OnLoadFixup` override | declared override below `GameObject` | yes, the page-in's script init runs them (I-660-21) | WF (self-replaying); children they make are not layer content |
| H5 | `World.OnWorldLoadFinishedEventHandler` (or other world-start event) subscriber | subscriber's declaring type present on the lot | no | EA: none touch lot objects; unknown subscriber: PIN |
| H6 | manager list with a lot pick (`ObjectSpawner` subclasses, `TrySpawn*` on a random community lot: `WeatherStone`, `TimePortal`; `WildHorsePool`) | base `ObjectSpawner`; static spawn on a lot pick | n/a (runs live) | spawner lots: §27 conditions; spawns on a born lot: SPAWN; lot picks should skip born lots |
| H7 | lot-bound or cross-lot identity (`ICanExistNotOnLot`, `Houseboat`/`Gangway`, `RabbitHole`, `IRoleGiver`, `Vehicle`, `BikeRack`, `TombRoomMarker`, `ElevatorInterior`/`BuildableShell`, venues, NPC homes) | interface / base type | partly | PIN (§27 list) |
| H8 | live-mode or future-world lot passes (`CauseEffectService`, `FutureDescendantService`, `SeasonalLotMarker.UpdateSeason`, `PlaceLotWizardCheck`, `WaitForLotLoad`) | world type / marker type on the lot | no | PIN on future worlds; seasonal markers RP; target lots paged in first |
| H9 | ensure-by-interface: `Lot.EnsureLotObjects` (`Lot.cs:6368`, per type `:6453`) counts the lot's objects of an interface and creates (or destroys) to a target count, by lot type (§36.5.1) | type implements `IMailbox`, `IResidentialTrashCan`, `IResidentialHouseboatTrashCan`, `IHelm`, `IPostBox`, `IResortFrontDesk`, or is `SeasonalLotMarker` / the houseboat jig | yes: `CbPageIn` runs it after script init (§13.2, §14.3) | WF for the layer copy; the born-lot placeholder EA makes is ENSURE: destroy unused before page-in, re-run after init |

H3 detection by target type (§36.5.2): a world-start initializer reaches lot objects through `Queries.GetObjects<T>()`, so a born
lot's objects of `T` are skipped at world start and need the replay; the classifier keys on `T` (often an interface, e.g.
`ITreasureSpawnableObject`, `IPartOfCookingProcess`, `IDataDrivenObject`, `IHasFootprintOnWorldLot`, `IArtPedestal`), not on the
class that declares the initializer.

### 36.1 Native lot load (who makes objects)

Order [verified]: `Lot_FinishLoad 0xACF170` -> architecture load `0xACA060` via `0xACBC90` (deck/foundation and basement layers,
terrain, partitions `+0x298`, roofs `+0x2AC`, ceilings `+0x2B0`, modular stairs `+0x2B4` data `0xB23080`, stilted foundations
`+0x2B8`, pools `+0x2BC`, platforms `+0x2C0`, curved pools `+0x2C4`, ponds `+0x2C8`, fireplaces, compositors, rugs `+0x2D8`, rain
puddles, sea life `+0x2E4`; manager table from `0xAC9B10`) -> `Lot_LoadObjectLayer 0xACE0D0` (slot `+0x24`, our born skip; then
fix-up `0xAB5130`, `Lot_AddLotObjectsToScene`, then **the modular stairs manager `0xB22B00(0)`**) -> partitions `0xB552B0`, rugs
`0xC09FC0`, pools `0xB6E4F0`, platforms `0xB587D0`, sea life -> floors `0xA952C0` -> ponds `0xB675F0` -> old-version fix-ups
(`0xAC72E0`, `0xACF080`, `0x834DC0`) -> `0xACE220`, `0xAB69F0`, lot-loaded message `0x421EECC`.

Only one function makes the native "helper" objects, `0x76D190`, and it has five callers [verified, V-660-11]:

| Class (managed) | Native kind | Creator | Record (pairing key) | Rule |
|---|---|---|---|---|
| `Stairs` (modular stairs) | `StairsHelper` | `0xB22B00` inside `Lot_LoadObjectLayer` (also `0xB229A0`) | stair record in the `+0x2B4` manager map, object id at record `+0x78` | REC |
| `Pool` | `PoolHelper` | `0xB6D8F0` (finish load; partition refresh) | pool room id -> object id (`existingPoolObjects`) | REC |
| `Platform` | `PlatformHelper` | `0xB57F20` (finish load) | platform room id -> object id (`existingPlatformObjects`) | REC |
| `LotPond` | pond helper | `0xB66910` (finish load) | pond record | ENG (kept, §16) |
| `PoolLadder` | layer object | layer; `0xB6D8F0` removes ladders not on a pool | ladder id | WF |
| `StaircaseSpiral*`, every other buy object | - | layer | - | WF |

Every creator does create-if-missing: look the record's stored id up, create a fresh helper when the lookup fails, store the new
id. On a born lot the lookup fails (layer skipped), so the record now owns a fresh object; the page-in loads the layer copy with the
old id, which no record owns. **This is the twin of §30/§31, and the creator of `Stairs` is the stairs manager in the object-layer
step itself, not a finish-load manager** (I-660-13 closed).

**Page-in rule for REC (replaces the §31 position pairing):** exact by record, two options. (a) Drop, after the layer load, every
layer object of the helper kind that no record of the lot's manager points to (native walk: stairs map `+0x20`/`+0x24`, next
`+0x80`, id `+0x78`; pool/platform maps by room). It also removes I-660-16's orphans, which position pairing cannot. (b) Better
(vanilla identity): on a born lot let `0xACE0D0` skip `0xB22B00`, and have the finish load skip `0xB6E4F0` / `0xB587D0`. The
page-in then runs them after slot `+0x24`, so the records find the layer copies by id and create nothing. The cost of (b) is that a born
lot has no stairs, pool or platform portal before its page-in. Nobody routes there, because the mark refuses lots with Sims or refs. Both rest on I-660-17
(the layer copy carries the record's id); (b) also needs the partition refresh (`0xB6E520`) not to run the pool manager before the
page-in [inferred]. The 3 unpaired IP `Stairs` (I-660-16) are explained by I-660-18 (layer helpers with no live record).

### 36.2 Script side (load, world start, live mode, per-object)

`World.OnWorldLoadFinished` subscribers change no lot objects [verified]. The `PostWorldInitializers` list is an XML resource
(`InWorldState.cs:235`, `Initializers.cs:261`), not in the decompiled code; members below are the static PostWorld*/PostLoad*
methods no C# calls [membership inferred, I-660-20]. New (not in §27) [verified unless marked]:

| Class | Method (file:line) | Trigger | Effect on lots | Rule |
|---|---|---|---|---|
| `SeasonalLotMarker` | `PostWorldLoad` -> `UpdateSeason` (`SeasonalLotMarker.cs:1172`, `:809`) | PWI, EP8 | adds/removes seasonal item sets, moves or destroys intersecting objects, other-lot objects to that household's inventory | RP: `UpdateSeason(false)` after page-in; PIN if a household object can move |
| `Lot.PostWorldLoad` | `LotManager.cs:904`, `Lot.cs:3957` | PWI | lot metadata, houseboat parenting, street parking, room cache | RP per lot (EA's own add-lot path `LotManager.PostLoadLot` `:913` is the model) |
| `GameObject.PostWorldLoadDeleteInvalidObjects` | `GameObject.cs:3626` (+15 `OnLoad` registrants) | PWI | destroys objects whose pack data is gone | RP (same check at page-in) |
| `TreasureSpawnPoint` | `PostWorldInit` `:245` | PWI, new game | destroys duplicate treasure at a spot | RP |
| `ZombieDanceTimeOut`, `Scrap` | `PostWorldStartup` `:38`, `PostLoadWorldFixup` `:203` | PWI, save | destroy orphan stereo targets / scrap | RP |
| `TubeElevator`, `ElevatorInterior` | `:573`, `:937` | PWI | shaft state, route portals (no objects) | RP per lot (`ElevatorInterior` already a pin) |
| `BuyModeSuite` | `PostWorldFixup` `:1069` | PWI | modular unit piece swaps [inferred] | RP |
| `TombRoomManager` | `PostWorldStartup` `:985` | PWI | per-lot tomb room manager, fog rooms | PIN (already) |
| `Crib`, `BarProfessional`, `BikeRack`, `PoolBar`, `StereoCommunity`, `VelvetRopes`, `HorseJump`, `SlidingBookcase`, `MinorPetBirdLarge` | PostWorld* | PWI | state, slots, portals | RP (state) |
| `TimePortal` | `PostWorldInit` -> `TrySpawnTimePortal` (`TimePortal.cs:2093`, `:2289-2329`) | PWI + timer, EP11 until intro done | portal out of world, placed near the home mailbox or a random community lot | SPAWN; a portal on a born lot is not seen by the exists check -> duplicate: page in the chosen lot first or leave born lots out of the pick |
| `CauseEffectService` | `PostFutureWorldLoadProcess` (`CauseEffectService.cs:633`) | live mode, future world | spawners repopulated, helper created, `CleanUpForMoving` on every lot, statues | PIN on future worlds (as §27 spawners) |
| `FutureDescendantService` | `:1158`, `:1822` | live mode, future world | descendant houses on lots [inferred] | PIN on future worlds |
| `LiveModeState.WaitForLotLoad` | `LiveModeState.cs:277` | live mode | waits for the active Sim's lot objects | page that lot in first (a save on a born lot would wait) [hang inferred] |
| `InWorldSubState.PlaceLotWizardCheck` | `:490` | live mode, new EP on an old save | places new venue lots onto target lots | page targets in first |
| `RabbitHole` | `OnLoad`/`OnCreation` -> door jigs (`RabbitHole.cs:4834`, `:4867`) | per object | creates `RabbitHoleDoorJig` per door slot; layer jigs destroy themselves in `OnLoad` when `sGameLoadedFromWorldFile` (`RabbitHoleDoorJig.cs:18-25`) | PIN (already); if lifted: drop layer jigs, the hole re-creates |
| `FirefighterPole`, `DrillHole`, `GnubbField`, `MusicBox`, `ToyBox`, `PetToyCrate`, `Bookshelf`, `ChickenCoopClassic`, `Vehicle` | `OnStartup` | per object | create child/jig/inventory objects when missing | RP (they run on the page-in's script init) |
| `ObjectSpawner` vacation pre-spawn, `WildHorsePool`, magic gnomes | timers | live | spawns | SPAWN (gnomes go to household lots only) |

Known and unchanged: §27's world-builder data, `Bed`, `Counter`, `ParkingSpace`, `MooringPost`, `TV`, spawner statics; `WeatherStone`
(§17); `Houseboat`/`Gangway` pins.

### 36.3 Native-only ("hidden") objects

The native count is the lot object vector `lot +0x14/+0x18` (`ClLotObjects`); the census compares it with the non-Sim objects
script sees. `WeatherStone` creates no child objects (effects, a state machine, fog emitters only during a summon). The hidden
objects are therefore lot-vector entries the census does not count. First candidate: a Sim on the lot, or an object a Sim carries,
because the census drops Sims only on the script side. Second: the §17.4 live-mode stone before `AddToWorld` (I-660-19). Which
code adds to `lot +0x14` is not traced.

### 36.4 Open, needs a run or a dump
1. I-660-17: layer twin ids equal the pre-create record ids (native record dump at page-in).
2. I-660-18: the IP unpaired `Stairs` have no record; rerun9 ip `unpaired` names.
3. I-660-19: identity of the hidden objects (dump the lot vector: vtable, proxy, Sim flag).
4. I-660-20: the `PostWorldInitializers` XML membership and order. Base game to EP8 now read from NRaas `OriginalPostWorldInitializers.xml` (§36.5.0, V-660-13); EP9-EP11 members (University, Island Paradise, Into the Future) still need the resource from the game package.
6. Per-pack coverage: done in §36.5 (static). Open: I-660-22..27.
5. I-660-21: whether page-in runs `OnLoad`/`OnStartup` like a world load. `RabbitHoleDoorJig` and the per-object creators above depend on it, and so does `sGameLoadedFromWorldFile` at page-in time. Partly answered by §14.3: the page-in binds proxies and the script init (`ScriptProxy.PostLoad`: `OnLoad`, `PlaceObjectOnLot`, `OnStartup`) runs in the next simulate pass [inferred there from Atlas docs/023 §9.8.2].

### 36.5 Per-pack pass by world type (2026-12-05, static, nothing built)

Sources: the decompiled Steam 1.67 script DLLs (Sims3GameplaySystems, Sims3GameplayObjects, Sims3StoreObjects; every EP and SP is
in these three), scanned by hook family rather than by class: static world-start methods, instance `OnStartup`/`OnLoad`/
`OnCreation` overrides, `World.On*EventHandler` subscribers, `Queries.GetObjects<T>` targets inside world-start methods,
`LotManager.AllLots` walks and random lot picks, and `IsFutureWorld` / `IsUniversityWorld` / vacation gates. Ledger: V-660-13..18,
I-660-22..27.

#### 36.5.0 The initializer list (H3 membership)

The NRaas source tree carries a copy of EA's `PostWorldInitializers` XML (`OriginalPostWorldInitializers.xml`, 188 `init` entries,
product tags up to EP08; read and cited, not copied). It confirms for base game to Seasons [V-660-13]: `WorldBuilderData.StartupBegin`
first, `StartupComplete` near the end; `LotManager.PostWorldLoad` (8th); `Mailbox.OnPostWorldLoad`; the 25 `Services.*.Create`;
`LotManager.CleanupObjectsNotOnLot`; `GameObject.PostWorldLoadDeleteInvalidObjects`; `ObjectSpawner.CheckAllObjectSpawnersPlacement`
then `ObjectSpawner.PostWorldInit`; `TombRoomManager.PostWorldStartup`; `SeasonalLotMarker.PostWorldLoad`; `WeatherStone.PostWorldInit`;
`RabbitHole.NukeZombieRabbitHoles`. It has no EP9-EP11 entries (`TimePortal`, `TubeElevator`, `CauseEffectService`,
`ImprovedProtestSituation`, `NPCMermaidManager.Startup`, `TreasureChestEP10.StartUp`), so their membership stays inferred (I-660-22).
`Lot.EnsureAllLotObjects` (`Lot.cs:6342`) and `WorldBuilderData.RemoveDataForDeletedObjects` (`WorldBuilderData.cs:526`, drops
world-builder data of every object guid without a proxy) have no C# caller and are not in the list [verified]; the second would
erase a born lot's world-builder data if anything ran it during a born game (I-660-23).

#### 36.5.1 H9: the ensure set ("mailbox-like"), by lot type

`Lot.EnsureLotObjects(bRecheck, import)` (`Lot.cs:6368`) is run by `LotManager.PostLoadLot` (`LotManager.cs:921`) after each lot
load, by `Lot.SetLotType` (`:3563`), `Bulldoze` (`:6599`), lot import (`:8730`), Edit Town placement and `MailboxWall` delete
(`MailboxWall.cs:170`) [verified]. Per lot type it ensures [verified, `Lot.cs:6368-6447`]:

| Lot type (pack) | Ensured interface: instance, count |
|---|---|
| Residential (base) | `IMailbox` `MailboxColonial` 1 (not a post box); `IResidentialTrashCan` `TrashcanOutdoor` 1 |
| Residential, future world (ITF) | `MailboxFuture` 1, `trashcanOutdoorFuture` 1 |
| Residential houseboat (IP) | `MailboxHouseboat` 1, `IHelm` `Helm` 1, `IResidentialHouseboatTrashCan` 1, outdoor trash 0, houseboat jig (`EnsureHouseboatJigOnLot`) |
| Base camp (WA), dormitory, fraternity, sorority (University) | trash can 1; `IPostBox` 1: `PostBoxJobBoard`, dorm `jobBoardDorms` |
| Future base camp (ITF) | mailbox 1, trash can 1 |
| Resort (IP) | trash can 1; `IResortFrontDesk` `FrontDesk` at least 1 (never destroys extras) |
| Festival (Seasons) | `SeasonalLotMarker` 1 |
| Other commercial | none (counts 0, so extra mailboxes / trash cans / post boxes are destroyed) |

Rule: on a born lot the count sees no layer objects, so EA creates a placeholder (§13.2 saw mailbox + trash can); the page-in
already removes unused placeholders and re-runs the ensure after script init (§13.2, §14.3). The resort desk, helm, houseboat jig
and festival marker have the same mechanism and the same fix [inferred: not seen in a run, no IP/Seasons festival lot was born yet].
Note the destroy branch: a commercial lot whose layer holds a mailbox loses it only when the ensure runs after its layer is in.

#### 36.5.2 H3 targets: types the world-start initializers enumerate

A world-start initializer sees only loaded objects, so each `T` below is skipped on a born lot and must be replayed (RP) at page-in or
the lot pinned. From the static hook bodies (one level of same-file callees) [verified unless marked]:

| `T` (enumerated) | Initializer (file:line) | Effect | Rule |
|---|---|---|---|
| `ObjectSpawner` (all spawner subclasses: pets, seasons, IP marine, ITF cause-effect) | `ObjectSpawner.PostWorldInit` `:330` (vacation pre-spawn rolls); `CheckAllObjectSpawnersPlacement` `:677` | spawns, placement flag | SPAWN / RP placement flag |
| `ITreasureSpawnableObject`, `TreasureSpawnPoint` | `TreasureSpawnPoint.PostWorldInit` `:245` | destroys duplicate treasure | RP |
| `IPartOfCookingProcess` | `CookingProcess.PostWorldRecipeCheck` `:555` | recipe validity | RP |
| `IDataDrivenObject` | `GameObject.ValidateDataDrivenObjects` `:6219` | destroys invalid data objects | RP |
| `IHasFootprintOnWorldLot` | `GameObject.FixupObjectsWithFootprintsOnWorldLot` `:6277` | hidden flags | RP |
| `IArtPedestal` | `UberBoxPedestal.AdoptObjects` `:115` | interactions on displayed object | RP |
| `Urnstone` (graveyards, mausoleums, SN) | `SimDescription.Find` `:6293`, `GameStates.PostLoadEditTownFixup` `:2361` | dead Sims are found only through loaded urnstones | H7 PIN (already) |
| `Plant`/`Soil`, `PetToy`, `HotTubBasin`, `FirefighterPoleRim`, `Book`, `PetFood`, `Scrap`, `RabbitHole` | `CleanupGardeningObjects` `:3000`, `ClearInvalidToys` `:216`, `CleanupMissingHottubBasins` `:11`, `CleanupOrphanedRims` `:36`, `DeleteBadWorldbuilderBooks` `:256`, `PetFoodFixup` `:122`, `PostLoadWorldFixup` `:203`, `NukeZombieRabbitHoles` `:4932` | destroy orphans; partners sit on the same lot | RP (born lots are whole, so no false orphan) |
| `Counter`, `BarProfessional`, `PoolBar`, `Crib`, `TV`, `StereoCommunity`, `MinorPetBirdLarge`, `VelvetRopes`, `BikeRack`, `ParkingSpace`, `MooringPost`, `Vehicle`, `FishTank`, `DigitalFishTank`, `HoloGraphicPlantObject`, `ClothingPedestal`, `BuffetTable`, `SculptingStation`, `KeystonePanel`, `HorseJump`, `SeasonalLotMarker`, `TableEnd` (bed) | their PostWorld*/PostLoad* (§36.2) | state, slots, portals, adventure reset | RP (§27 list) |
| `GameObject` (every object) | `RoutingComponent.PostWorldLoad` `:1140`, `ValidateAllReferenceListsAndUseLists` `:6240`, `LotManager.CleanupObjectsNotOnLot` `:2631` | routing init; prunes reference lists to missing objects; world-lot strays | RP; a loaded object's reference to a born-lot object is pruned (the mark refuses lots with refs) [inferred] |

#### 36.5.3 Per pack

| Pack | Feature | Entry (file:line) | Hook | Rule | Page-in replays | V/I |
|---|---|---|---|---|---|---|
| ITF | Oasis Landing world gate | `GameUtils.IsFutureWorld` in `CauseEffectService.PostWorldInit` `:389` (Sims only), `PostFutureWorldLoadProcess` `:633` (`AllLots` `:670`, creates sky VFX holder `:686`) | H8 | PIN on future worlds | no | V |
| ITF | future descendants' homes | `FutureDescendantService.BuildAvailableLotLists` `:1733`, random commercial lot `:1860` | H6/H8 | born lots out of the pick, or PIN future worlds | no | V |
| ITF | time portal | `TimePortal.PostWorldInit` `:2093`, random community lot `:2329` | H6 | SPAWN; pick skips born lots | no | V (PWI membership I) |
| ITF | hover train, stations, tube elevators | `HoverTrain` (`ICanExistNotOnLot`), `HoverTrainStation` (`RabbitHole`, `IHasWorldBuilderData`), `TubeElevator.PostWorldInit` `:573` | H7, H2, H3 | PIN / PIN / RP | partly | V |
| ITF | plumbots, bot station | Sims; `BotMakingStation` `OnStartup` | Sims refuse the mark; H4 | WF | yes | V |
| ITF | future mailbox / trash, future base camp | `Lot.cs:6368` | H9 | ENSURE | yes | V |
| University | dorm, fraternity, sorority lots | `Lot.cs:6368` (`jobBoardDorms`, trash) | H9 | ENSURE | yes | V |
| University | dorm mailboxes | `Mailbox.OnPostWorldLoad` `:2366` (University world type branch) | H3 | RP (`CbMailboxFixup`) | yes | V |
| University | campus rabbit holes, ServoBot arena | `RabbitHole`; `ServoBotArena : ShowVenue` | H7 | PIN | partly | V |
| University | orientation, protests, mascot | `OrientationSituation.PostWorldLoad` `:282`, `ImprovedProtestSituation.PostWorldLoad` `:2652`, `MascotIntroSituation.PostWorldInit` `:448` | H3 (alarms) | situations start live; protest banners created live | n/a | V (PWI membership I) |
| Seasons | festival lots | `Lot.cs:6444` ensures `SeasonalLotMarker`; `SeasonalLotMarker.PostWorldLoad` `:1172`; marker is `IHasWorldBuilderData` | H9, H3, H2 | ENSURE + RP `UpdateSeason` | yes | V |
| Seasons | holiday lights, leaves, snow | `HolidayHouseLights.PostLoadInit` `:346` (`GetValidLots` `:430`); `SeasonsManager.DropLeaves` `:2344` (native per lot id) | H8 | engine per-lot call; a born lot misses one leaf/lights tick [inferred: cosmetic] | no | V / I |
| Seasons | gnomes, umbrellas, wildflowers | `SeasonalGnome.PostWorldInit` `:19`, `Umbrella.StartUp` `:994`, `Wildflower.PostWorldInit` `:308` | H3 | listeners only, no lot objects | n/a | V |
| Supernatural | graveyards, mausoleum urns | `Urnstone` (§36.5.2), `Urnstone.HandleWorldBuilderDeaths` `:3359` | H7 | PIN | partly | V |
| Supernatural | zombie dance stereo | `Lot.AddZombieDanceStereo` `:6219` from `UpdateNumZombiesOnLot` `:8406`; `ZombieDanceTimeOut.PostWorldStartup` `:38` | H6 (live), H3 | SPAWN; RP | n/a | V |
| Supernatural | magic gnomes, evil gnome, lunar cycle | `MagicGnome*.PostWorldInit`, `EvilMagicGnomeUtil.PostWorldInit` `:59`, `LunarCycleManager.CreateLunarCycle` `:76` | H3 (alarms), H6 | gnomes go to household lots only | n/a | V |
| Supernatural | ley lines, fairy houses | no script class for ley lines (grep); `FairyHouse` has only `OnCreation`/`OnStartup` | WF/ENG; H4 | WF | yes | I (ley line = world/engine only) |
| Pets | wild horses, unicorns, strays, NPC animals | `WildHorses.FindGoodLot` `:285`, `UnicornPool.StartSpawnAlarm` `:275`, `StrayPets.Startup` `:69` + `StrayPetHelper` `:126`, `NPCAnimal.GetRandomLotToVisit` `:530`; `PetPoolManager.PostWorldLoadStartup` `:55` (descriptions) | H6 | SPAWN; picks skip born lots | n/a | V |
| Pets | horse jumps, pet toys, pet food | `HorseJump.PostWorldLoadStartup` `:1316`, `PetToyCrate.ClearInvalidToys`, `PetFood.PetFoodFixup` | H3 | RP | yes (§27 path) | V |
| Showtime | venues, stages, SimFest | `ShowVenue : RabbitHole`; `NPCShowManager.CreateNPCShows` `:82` (alarm) + `CreateNPCTipsPerformer` `:107` (`AllLots`); `SimFestManager.Startup` `:22` | H7, H6 | PIN; picks skip born lots | n/a | V |
| Late Night | apartments, penthouses | `ShellWithDoor.PostLoadFixup` `:16`, `HybridShellWithDoorAndRabbitHole.PostLoadFixup` `:97`, `BuildableShell.PlaceDoor` `:599` (creates the shell door), `ElevatorInterior.PostWorldLoadFixup` `:937`; penthouse `MailboxWall` | H7, H3, H9 | PIN (already) | partly | V |
| Late Night | subway, celebrity, bars, velvet ropes | subway is a `RabbitHole` (`ISubway`); `CelebrityManager.PostWorldLoad` `:710` (Sims only); `RolePaparazzi` lot pick `:402`; `BarProfessional`, `PoolBar`, `VelvetRopes` | H7, H6, H3 | PIN / skip born / RP | partly | V |
| Island Paradise | resorts | `Lot.cs:6441` front desk; `ResortManager.DailyUpdate` `:2437` (`AllLots`, live trash piles `:3696`) | H9, H8 | ENSURE; live pass skips born | partly | V |
| Island Paradise | houseboats | `Lot.cs:6436-6439` (mailbox, helm, trash, jig); `Houseboat`/`Gangway`; `MooringPost.PostWorldLoadFixup` `:41` | H9, H7, H3 | PIN (already) | partly | V |
| Island Paradise | hidden islands | `UnchartedIslandMarker` (`IHasWorldBuilderData`, `GetRandomLotWithDiscoveryType` `:422`) | H2, H6 | RP; discovery pick skips born | yes | V |
| Island Paradise | dive lots, mermaids, treasure | `NPCMermaidManager.Startup` `:290` (alarm, requests on lot entry); `TreasureSpawnPoint`, `TreasureChestEP10.StartUp` `:388` (listener), `MarineLifeSpawner.GameplayInit` `:163` (data) | H6, H3 | Sims only; RP | n/a | V (PWI membership I) |
| Island Paradise | lighthouse | no script class (grep); a rabbit hole or deco [inferred] | WF / H7 | WF | yes | I |
| World Adventures | tombs, hidden rooms | `TombRoomManager.PostWorldStartup` `:985`, `TombRoomMarker` / `HiddenRoomMarker` (`IHasWorldBuilderData`), `KeystonePanel.PostWorldLoadAdventureFixup` `:215`, `TombObjectData` / `AdventureComponent` / `TreasureComponent` / `DonatableComponent` data loads | H7, H2, H3 | PIN (tomb lots) | partly | V |
| World Adventures | base camps, rabbit holes, travel | `Lot.cs:6368` (post box, trash); `RabbitHole`; `Passport.OnWorldLoadFinished` `:995`, `MiniSimDescription.PostVacationWorldFixUp` `:761` (descriptions) | H9, H7, H5 | ENSURE / PIN / none | partly | V |
| Ambitions | services, carpools, firefighter poles, scrap | `Services.PostWorldLoadStartup` `:101` + 25 `Services.*.Create`; `CarpoolManager.PostWorldFixup` `:928`; `FirefighterPoleRim.CleanupOrphanedRims` `:36`; `Scrap.PostLoadWorldFixup` `:203`; `ConsignmentRegister.Startup` | H3 | service NPCs only [inferred]; RP for rims/scrap | n/a / yes | V / I |
| Generations | parties, sleeping bags, imaginary friend | `TeenParty`, `BonfireParty`, `VideoGameLANParty`, `TailgatingParty` PostLoadFixup; `SleepingBagUtil.Startup` `:31`; `OccultImaginaryFriend.PostLoadFixUp` `:1749` | H3 | situations / Sim state, no lot objects | n/a | V |
| Store | fountain, fryer, veggie stand, ice cream, oven, voodoo doll | `World.OnObjectPlacedInLotEventHandler` subscribed in their `OnStartup` (`ChocolateFountain.cs:1469`, `IndustrialOven.cs:1922`, `FruitVeggieStand.cs:609`) | H4 | WF (self-replaying) | yes | V |

#### 36.5.4 Mailbox-like items (vanilla re-creates or fixes at world or lot start), per pack

- Base: mailbox, outdoor trash can (H9); `Mailbox.OnPostWorldLoad` prune (H3); orphan cleanups (soil, hot tub basin, books, data-driven objects).
- WA: base-camp post box and trash can (H9); keystone panels reset (H3); tomb world-builder data (H2).
- Ambitions: firefighter pole rims and scrap cleanups (H3).
- Late Night: shell doors (`BuildableShell.PlaceDoor`), penthouse wall mailbox (H9 via `MailboxWall`), elevator portals (H3).
- Generations: none on lot objects.
- Pets: horse-jump links, pet toys, pet food cleanups (H3).
- Showtime: none on lot objects (venues are rabbit holes).
- Supernatural: zombie-dance stereo (live, `Lot.cs:6219`); urnstone-held dead Sims (H7).
- Seasons: festival `SeasonalLotMarker` (H9) and its season item sets (H3 `UpdateSeason`).
- University: dorm / Greek-house job boards and trash cans (H9); dorm mailbox branch (H3).
- Island Paradise: resort front desk (H9, never destroyed), houseboat mailbox, helm, trash can and jig (H9), duplicate treasure (H3).
- Into the Future: future mailbox and trash can (H9); time portal re-placement (H6); future-world lot pass (H8).
## 40. Offline world scan: every installed world against the current mark rules (2026-12-05, static, gaps D, calibrated)

Tool `tools/clouded-world-scan.ts` (self-check: synthetic object list, key table, lot record, class rules), output
`docs/data/clouded-world-scan-1205.csv` (world, lot id, kind, venue sub type, objects, would_born, first reason, unseen classes),
seen-class list `docs/data/clouded-seen-classes-1205.txt` (308 leaf names from every `marked/kept/foreign/arch/refused` line of the
SV/BP/IP clouded logs; lines are cut at 470 chars, so it is a lower bound). Formats and rules: tool header. Lot classes come from
the lot object list `0x4D1A5589` -> key table `0x05ED1226`/`0xF0B54D` -> OBJK `scriptClass` [verified on file]; lot type and
(from record version 43) venue sub type from the lot record [verified: the 46 lots the game refused as purchasable decode to 18
venue types, the 207 other refused lots never to one of them]; occupancy from the world script stream's `Household.mLotId`.

**Installed worlds (Steam):** Sunset Valley, Al Simhara (Egypt), Champs les Sims (France), Shang Simla (China), Twinbrook,
Bridgeport, Appaloosa Plains, Starlight Shores, Moonlight Falls, Sims University, Isla Paradiso, Oasis Landing, plus EA's
`GPE8_Future` and `SWE7UniversityTest` dev worlds. Generations and Seasons ship no world. **Not installed** (no file under the
install or `InstalledWorlds`, which holds only our generated Atlas worlds): Riverview, Barnacle Bay, Hidden Springs, Lunar Lakes,
Lucky Palms, Sunlit Tides, Monte Vista, Aurora Skies, Dragon Valley, Midnight Hollow; no other CAW world. They need a download first.

| World | lots | would born | venue? | no | agreement with the game mark | world-type flag |
|---|---|---|---|---|---|---|
| GPE8_Future | 31 | 0 | 0 | 31 | no mark log | future / v2 key tables not decoded |
| Sunset Valley | 92 | 22 | 13 | 57 | 56 of 58 (96.6%), 13 venue unknown | - (record v32: no venue sub type) |
| SWE7UniversityTest | 19 | 0 | 0 | 19 | no mark log | future / v2 key tables not decoded |
| China | 54 | 16 | 15 | 23 | no mark log | vacation (v38: no sub type) |
| Egypt | 51 | 10 | 3 | 38 | no mark log | vacation: `ObjectSpawner` pin kept |
| France | 60 | 26 | 5 | 29 | no mark log | vacation |
| IslaParadiso | 119 | 38 | 0 | 81 | 101 of 103 (98.1%) | houseboat flag (v69) refuses 10 lots |
| Oasis Landing | 65 | 0 | 0 | 65 | no mark log | future world: rule 12 refuses every lot |
| Twinbrook | 83 | 18 | 13 | 52 | no mark log | - |
| Bridgeport | 82 | 11 | 0 | 71 | 80 of 80 (100%) | - |
| AppaloosaPlains | 69 | 17 | 2 | 50 | no mark log | - |
| Starlight Shores | 73 | 13 | 0 | 60 | no mark log | - |
| Moonlight Falls | 83 | 22 | 2 | 59 | no mark log | - |
| Sims University | 56 | 12 | 2 | 42 | no mark log | university: no rule differs today [inferred]; dorms read venue? |

**Calibration (2026-12-05, `--logs`):** the offline verdict is compared per lot with the first `cloudedborn: marked|refused` line of the latest
run per world (SV p2 rerun19, BP and IP p2u rerun6; fixture `docs/data/clouded-marks-fixture-1205.csv`, 254 lots, checked by
`--self-check`). Agreement on lots whose venue is decidable: **Sunset Valley 56 of 58 (96.6%; 13 community lots have no venue sub type in
record v32: 10 refused, 3 marked, kept as `venue?`), Isla Paradiso 101 of 103 (98.1%), Bridgeport 80 of 80 (100%)**. First pass was 73% / 64% /
93%. Offline too generous: 0 lots in all three. The three causes and what fixed them:
- **NPC homes:** the `Household` record keeps `mLotId` at offset 13 in Sunset Valley and 21 in Isla Paradiso (layouts differ per world
  version): any u64 in the record head that equals a lot id of the world is the home [verified: IP 36 of 36 households].
- **Houseboat lots:** `World.IsHouseboatLot` is byte 6 from the end of a lot record of version 69 or later [verified: 10 of 119 IP lots, the
  10 the game refused as `houseboat`; 0 of 65 Oasis Landing, none in the 12 older record versions].
- **Rabbit holes, houseboats, gangways, vehicles:** they are not (all) in the lot object list. (a) Script stream records that reference
  the lot's `Lot` record and are GameObjects (a bookstore rabbit hole on a plain community lot) [verified]; (b) a key block holds several
  products: the block of a mooring post also names the Gangway and the Houseboat, so every product of a block counts [verified on the IP
  docks; over-approximate by design, a block can span neighbours].
- **World-builder pin:** Sunset Valley has no `WorldBuilderDataObject` yet the game lifted all 12 wb pins; any `WorldBuilder*` record in the
  script stream now counts as data [inferred from that one world; the others hold the object itself].
Left (4 lots, offline too strict = the safe side): 2 Sunset Valley and 2 Isla Paradiso lots a script `Household` points at but the game
marked: likely households without Sims [inferred, not read]. `venue?` stays undecided: the 8 Sunset Valley lots are unknowable offline.

**Uncovered classes by gap A's hook table** (`docs/data/clouded-uncovered-by-hook-1205.csv`, 691 classes on lots the rules still let be
born; hook = text detection over the base chain below `GameObject`, `--hooks-out`; A's table `docs/data/clouded-lot-load-creators.json`,
§36; pack agent A2's branch `gaps/a2-packs-1205` has no commit past A's yet). Pins (rabbit hole, urnstone, role giver, vehicle, gangway,
mooring post, houseboat) are already pinned, so H7 and H8 classes never reach this list.

| Hook | classes | lots | rule |
|---|---|---|---|
| H1 native build-manager record | 1 (`Platform`) | 2 | engine-record: pair by record id (A) |
| H2 `IHasWorldBuilderData` | 126 (door/window frames, light and lamp mimics, `Fireplace+Chimney`, all with H4) | 121 | script-recreate, replayed by §27 |
| H3 static `PostWorld*`/`PostLoad*` | 2 (`Guitar` 7 lots, `PostBoxJobBoard` 2) | 9 | known: script-recreate if in the §27 replay list, else pin: **check both** |
| H4 `OnStartup`/`OnLoad`/`OnCreation`/`OnLoadFixup` override | 569 (trash cans, tubs, shelves, sinks, dressers, ...) | 161 | world file, self-replaying |
| H5 world-load subscriber | 0 detected | 0 | text rule finds none below `GameObject` [inferred: subscribers sit in managers, not objects] |
| H6 spawner | 16 (`FishingSpawner*` x15, `VisualEffectSpawnerFog`) | 21 | spawn-beside; `ObjectSpawner` lift already in the mark |
| none (no creator in the chain) | 94 (trees, plants, columns, `StoveExpensive`, a class named `Null`) | 116 | world file is the source, safe |
| **unknown** (class not in the decompiled tree) | **28, all `?product <id>`** (no OBJK class: `b85` 9 lots, `b87` 5, `98b44a` 4, `98b4c5` 4, `e4c` 3, `98b317` 3, 16 singles) | 29 | **pin until resolved** |

**Next surprises, ranked by lots affected:** (1) the 28 `?product` keys (29 lots: native-only or build objects; resolve their product to a
class, else pin the lots); (2) `Fireplace+Chimney` 20 lots (H2+H4; the chimney is made by the fireplace: A's engine-record question);
(3) `FishingSpawner*` 21 lots (H6; the Egypt and France vacation lots keep the `ObjectSpawner` pin, the rest need the spawn-beside rule);
(4) `Guitar` and `PostBoxJobBoard` (H3, 9 lots: confirm they are in the replay list); (5) `Platform` 2 lots (H1: pair by record id);
(6) door and window frames 40+ lots (H2, §27 replay, seen families); (7) the 4 lots the game marked with a household home: read their
households. Store worlds (ten) are still not installed: scan them once they are.

Next: run the three calibration worlds on the final mark build, then the store worlds; settle (1) and (4) before the default-ON decision.

## 41. Gap E: CloudedHooks classifier, pairing method, kept-spawn count (2026-12-05, built, not run)

Branch `gaps/e-classifier-1205` = `gaps/bc-1205` + gaps A, A2, D (gap D's offline scan section renumbered §40). Build
`ts3fixes.clouded-gape-1205` (`--on kCloudedBorn,kCloudedVacant`, builds.json read-back true/true); native stays
`native.clouded-p2h-1205`. Queue `clouded-all-gape-1205` (copy of gapbc, same steps and rules, plus a required
`cloudedhooks: type=` line; `cloudedhooks: disagree` lines listed, not forbidden, until reviewed). Not armed. Switches: none new
(the classifier is part of `cloudedborn`, default off).

### 41.1 Static answers
- **H3 membership [verified]:** the 1.67 `PostWorldInitializers` resource (`GameplayData.package`, type `0x0333406C`, instance
  fnv64 of the name, the only copy, no pack override) holds 227 actions, base game to EP11, 203 declaring types. Present: `TimePortal`,
  `TubeElevator`, `CauseEffectService` (EP11), `OrientationSituation`, `ImprovedProtestSituation`, `MascotIntroSituation` (EP9),
  `NPCMermaidManager.Startup` (EP10), `TreasureChestEP10.StartUp`. Absent: `MarineLifeSpawner.GameplayInit`,
  `WorldBuilderData.RemoveDataForDeletedObjects`. **`Lot.EnsureAllLotObjects` is in the list** (18th action), so V-660-17 was wrong
  for that half: it runs in every game and makes the mailbox / trash can placeholders the page-in already clears and re-ensures (§13.2).
  Resolves I-660-20 / I-660-22.
- **I-660-23 [verified]:** `RemoveDataForDeletedObjects` has no C# caller, is in no initializer list and no name string in TS3W.exe
  or a DLL. Nothing to guard.
- **Pairing (I-660-17/18) [verified, static]:** the born skip still reaches the managers' create step; `0xB1E2B0` destroys a
  delete-listed record's object (id `+0x78`) and erases the record. The 3 unpaired IP Stairs are delete-list objects whose records
  were erased at the born load, so their layer copies arrive with no record. Method (b), deferring the native creators on a born lot
  until the page-in layer load, keeps vanilla ids by construction and lets vanilla delete those 3; (a) needs native record
  enumeration and still re-creates ids. Chosen: (b). Not built (native; §41.4).
- **H9 [verified]:** `LotManager.PostLoadLot` runs `lot.PostWorldLoad()` then `lot.EnsureLotObjects()`; `CbFinish` already runs
  `EnsureLotObjects` after script init, so ensure counts follow vanilla. The classifier now names the ensure set.
- **Gap D product keys:** 27 of 28 `?product` keys are OBJK stubs with no script class (rocks, kelp, planters, signs, road grates,
  chimney tops): plain `GameObject`, no hook, WF. One (AppaloosaPlains) is in no installed package (store or CC): stays pinned offline.

### 41.2 Classifier (CloudedCore.ClassifyHooks, CloudedCensus.CldHooksOf)
Per type, cached: the chain below `GameObject` (declared world-start statics, `OnStartup`/`OnLoad`/`OnCreation`/`OnLoadFixup`
overrides, static constructor, assembly in the catalogue or not) and the interfaces. Matches, in order: H7 rabbit hole / urnstone /
role giver, H2 world-builder data (RP), CC fail-closed (any hook declared on a non-catalogue class: PIN), H1 REC (`Stairs`, `Pool`,
`Platform`) / ENG (`LotPond`), H3 (initializer classes: RP for the §27 replay set + `Mailbox` + `ObjectSpawner`, WHOLE for orphan
prunes, every other listed class PIN), H7 identity classes, H9 ENSURE, H3 targets (WHOLE), H4 (WF). First pinning match wins
(RP pins unless the mark lifts it). Logged once per type: `cloudedhooks: type=<T> hook=<H> rule=<R>[ pin=<key>]`; the old class
lists run beside it and log `cloudedhooks: disagree type=<T> classlist=<k> hooks=<k>`. Only the cloudedborn mark uses it; the live
scan, census and Atlas keep the class lists. Page-in kinds (`CbArchObj` REC, `CbPonds` ENG, `CbEnsureObjects` ENSURE) come from it:
`Platform` objects the born load made are now architecture, not kept spawns. Gap D risks: fishing spawners (ObjectSpawner, lifted
when quiet), fireplaces (H2 lifted + H4), `PostBoxJobBoard` (Mailbox RP + H9) are covered; `BandInstrument` subclasses pin.
New pins vs the class lists (fail closed, review from the disagree lines): `BandInstrument`, `FishHere`, `Phone`, `Umbrella`,
`Gift`, `WeatherStone`, `SculptingStation`, `MagicGnome*`, `Meteor`, `Potion`, `TraitChip`, `TimeMachine` and other listed classes.

### 41.3 Kept spawn count (gapbc SV 0x090800218A79BDF0, round trip 27/26)
`CbState` subtracted a kept spawn only while lot queries returned it; the check ran before `CbSettleKept` moved the WeatherStone,
the round trip after. Now `CloudedCore.CountNow` also leaves out kept spawns alive on the lot that queries no longer return.

### 41.4 Left (handoff `docs/handoff/gaps-e-classifier-1205.md`)
Native pairing (b): gate the rel32 calls at `0xACE1F5`, `0x8351AA` (`0xB22B00`), `0xB6E4F2`/`0xB6E518`/`0xB6E52E` (`0xB6D8F0`),
`0xB587D4`/`0xB587F9`/`0xB58826` (`0xB57F20`) for born lots, re-call `0xB22B00(0)`, `0xB6E4F0`, `0xB587D0` after the page-in layer
load; then drop `sCbArch` / `CbDropArchTwins` / re-key and the Mark op 5 pre-count of Stairs/Pool/Platform. `DropByRecord` (selftested)
is the fallback (a). The WHOLE rule for H3 target interfaces is [inferred] (§36.5.2).

### 41.6 Gapbc BP fixes (2026-12-05)
- 5 lots read `differs` with one replayed `WorldBuilderData` data object still on the lot when the §30 wait hit 2x the check cap
  (gone by the round trip, 9/9 equal). The wait now runs to `kWbdMaxPasses` (10x the cap); at that ceiling the check logs
  `cloudedborn: wbd-pending lot=... left=N` instead of `differs` (the final `pagein` line still says `census=differs`).
- The required `mark blockers ... | sole blocker:` line is split by the 470-char diag cap on BP (gap B), so the tail sits on a
  `ts3fixes: + ` piece; the gape queue regex accepts either line.
- Lot `0xF590003344965830` 120/119 with census equal and no class diff: count-only, not explained statically; `CountNow` (§41.3)
  covers it only if the extra object is a kept spawn off the query. Watch it in the gape run.

### 41.7 Gape2: native helper creators deferred on born lots (pairing method b, built, not run)
`[Clouded] Born` (no new switch; Born is default off) now also rewrites 9 `call rel32` sites [verified, capstone 1.67, V-660-23]:
`0xACE1F5` (`Lot_LoadObjectLayer`) and `0x8351AA` (`0x835110` routing rebuild) to the stairs manager `0xB22B00`; `0xB6E4F2`,
`0xB6E518`, `0xB6E52E` to the pool manager `0xB6D8F0`; `0xB587D4`, `0xB587F9`, `0xB58826` and `0xACF0EA` (active-lot change) to the
platform manager `0xB57F20`. Contract: thiscall, ecx = manager, lot = `[mgr+0x18]` (stairs) or `[mgr]` (pool, platform), 1 / 1 / 2
stack args, no caller reads eax. The gate skips the call (`ret 4` / `ret 8`) when the lot id (`+0x48/+0x4C`) is in the born set and is
not the lot being paged in, and records the class in the row's `defer` bits; otherwise it tail-jumps to the creator (RouteSnap's
`0xB57F20` detour stays). After the page-in's layer load and scene add, inside the lot CS, the page-in calls `0xB22B00(0)` on
`lot+0x2B4`, `0xB6E4F0` on `lot+0x2BC` and `0xB587D0` on `lot+0x2C0` (each only when its call was skipped; also after a failed load,
which then makes fresh helpers as vanilla would). Each record finds its layer copy by its stored id (`0xC6DE30` / `0xB201A0` for
stairs; the room-to-id vector at `mgr+8` for pool and platform) and creates nothing; vanilla's delete list (`0xB1EC90`/`0xB1E2B0`) then
removes the IP delete-listed copies (I-660-29). Log: `clouded: born pagein-native ... defer=0x<bits>` (1 stairs, 2 pool, 4 platform,
0x100 late calls ran); `CloudedNative.Expect(id, 4)` returns the bits, top bit = gates written. Not deferred: `LotPond` (ENG,
`0xB66910`, kept as before). The positional pairing (`CbDropArchTwins`) stays as the fallback: with the gates on it finds no
pre-existing helper (arch=0) and drops nothing; the IP lot `0x08F3005343EB3F30` `unpaired Pool@L-1x3` (gapbc) is the case the
deferral removes. Native selftest + build OK (one `unseenfbc-test.h:503` timing assert flaked under a running game job, rerun clean).


### 41.8 New H3 pins reviewed (static, docs/51 V-660-24)
The world-start statics of the classes gape pinned by default were read [verified unless marked]. **WF** (global alarms, statics, the
active household, empty or shutdown-only; a later-loaded object needs nothing): `BakeSaleTable`, `BandInstrument`,
`ConsignmentRegister`, `PotionShopConsignmentRegister`, `FishHere`, `Gift` (Debug-only entry), `MagicGnome*`, `Meteor`,
`MountedFish`, `ShellWithDoor`, `Phone`, `SeasonalGnome`, `TimeMachine`, `Umbrella`, `WeatherStone` (static only; the stone is a kept
spawn), `UberBoxPedestal` (its `AdoptObjects` is the `IArtPedestal` replay below). **Still PIN:** `Urnstone` (grave claim across lots,
households), `Potion` / `SculptingStation` / `SlidingBookcase` / `TraitChip` (need a per-lot replay: `CheckVfxState`, the
`StartUpInits` body, `FogIfUnexplored`, destroy owner-less chips; not built), `TreasureChestEP10` (listener timing [inferred]),
`Wildflower` (winter ends loaded flowers' lifespan; a later page-in keeps them). **H3 targets (task 3):** `ITreasureSpawnableObject`
WHOLE holds only because `TreasureSpawnPoint` pins its lot (the static prunes treasure at spawn points); `IHasFootprintOnWorldLot` WF
(world-lot objects only); `IPartOfCookingProcess`, `IDataDrivenObject`, `IArtPedestal` are RP, now replayed per lot in
`CbWorldStartReplay` (recipe check, invalid-data destroy, `AddInteractionsToDisplayedObject`) and lifted. I-660-28 closed.

### 41.9 World-builder data left on paged lots (gapbc IP, 15 lots +1, lot 3F30 +7)
Under play flow 16 native page-ins ran back to back, then their replays; each replay destroyed only data objects whose `LotCurrent`
was its lot and skipped the data-keyed readers (`others` 15..2). EA's `StartupComplete` destroys every data object in the world
[verified]; destroy is deferred to the script tick. The ones left settle on a lot later (lot 3F30: `others=7` at its replay, 7 at the
round trip) [inferred, I-660-33]. Fix: once every queued page-in has been replayed, `CbRunChecks` destroys every data object left
in the world (`cloudedborn: wbd-sweep destroyed=N`), as vanilla has none after world start. Open (not built): the skipped
data-keyed readers (`DonatableComponent`, `TreasureComponent`, `TombObjectData`) are a correctness gap under play flow; fix = run
their per-object loaders for the lot's objects only (I-660-34).

### 41.10 Offline: expected born lots per world (tools/clouded-world-scan.ts, hook classifier port)
The scan now reads the classifier's tables from `CloudedCore.cs` and reports `hooks:` beside the class lists plus `DISAGREE` lines
(`--disagree-out`). New game, kCloudedVacant on, born yes (class lists = gape2 hooks): Sunset Valley 22, China 16, Egypt 10, France
26, Twinbrook 18, Bridgeport 11, Appaloosa Plains 17, Starlight Shores 13, Moonlight Falls 22, Sims University 12; Isla Paradiso 38
class lists vs 32 hooks (6 lots with `TreasureChestEP10`). Before gape2 (gape's H3 table) lots that flipped to not born held `Phone` (44, overlapping),
`BandInstrument` 7, `UberBoxPedestal` 2, `PostBoxJobBoard` 2. Remaining offline disagreements: `TreasureChestEP10` (6 IP lots),
`SculptingStation`, `SlidingBookcase` (no born change). Queue `clouded-all-gape2-1205` (copy of gape; requires the deferral OK line).

### 41.11 Gape3: data-keyed readers, data-object adopt + scoped sweep, pairing log, threads, replays (built, not run)
Build `native.clouded-gape3-1205` (gape2 source, rebuilt) + `ts3fixes.clouded-gape3-1205` (`--on kCloudedBorn,kCloudedVacant`);
queue `clouded-all-gape3-1205` (SV/BP/IP collect-all, dry-run clean, not armed). No new switch (all under `cloudedborn`, off).
- **Data-keyed readers (I-660-34 closed):** the replay skipped `DonatableComponent` / `TreasureComponent` / `TombObjectData`
  whenever another lot's data object was in the world (`others` > 0, nearly every play-flow page-in). What that skipped [verified]:
  Donatable `mValidTypes` / `mSelectedType` / `mDefinitions` + its `Fixup`; Treasure `RegularTreasureInfoKey` /
  `OneTimeTreasureInfoKey` / `AdventureKey`; Tomb trigger links (+ `TombObjectDynamicComponent` on linked objects), TNS texts,
  cause-effect FX flag, adventure key, NPC-activatable triggers. Fix (`CbReadKeyed`): EA's key enumeration (every data object in
  the world, `GetAllAttributes` / `GetAllRoots` as EA builds them), then EA's own per-object loader (reflection) only for keys whose
  object is on the paged lot, in EA's order. Donatable / Treasure read through the object's own lot data object as in EA, so other
  lots' data objects cannot change the result; no object of another lot is read twice. Log `data-keyed readers ran: objects=N others=M`.
- **Unsettled data objects (I-660-33):** a data object that stands on the lot but has `LotCurrent` null / world lot at the replay is
  adopted by `LotManager.GetLotAtPoint` (EA's `Get` would otherwise find no data for the lot, so `LoadWorldBuilderData` read
  nothing); the read window's lot cache is pre-filled with it, it gets the StartupBegin steps and the destroy. An adopted
  wrong-instance object is not replaced (EA's replacement needs `LotCurrent`): logged `old-instance=N`. Log `wbd-adopted=N`.
- **Sweep scope (task 5):** live games create no data object (`WorldBuilderData` mode is None after `StartupComplete`; Write only
  under the edit-in-game switch; the only other creator is the StartupBegin replacement) [verified]. The sweep now destroys only data
  objects first seen while a page-in waits for its replay (outside edit town); ones already in the world when a page-in starts with
  none pending (e.g. a library lot's, which vanilla keeps) are `foreign` and never touched. It only queries `WorldBuilderDataObject`,
  so no other object can be destroyed; vanilla destroys every world-file data object at world start, household lots included, so a
  data object from a born lot's layer is one vanilla never has. Log `wbd-sweep destroyed=N kept-foreign=K`.
- **Pairing log:** `cloudedborn: pairing lot=0x... path=defer|position|none defer=0x<bits>` (defer = gates written, no pre-existing
  helper; position = `CbDropArchTwins` fallback). The gape3 queue requires `path=defer`. **LotPond** needs no deferral: the engine
  makes the pond helper from the terrain pond outside the object layer at the same load step in vanilla and born games (§16), so it
  is vanilla's own object with vanilla's id and has no layer twin; a second copy reads `differs`. Fallback is exact for it.
- **Threads (task 2) [verified, static agent]:** all 9 gated sites run on the sim thread (callers: `Lot_FinishLoad` / `Lot_Load`,
  `0x835110` from routing-rebuild / houseboat / bulldoze / save ICs, lot import, `ServiceList_SimUpdate` slot `+0x20` for
  `0xB58826`, `IC_World_SetActiveLotImpl` / user-tool IC for `0xACF0EA`); build-tool vtable wrappers `0xB6E500` / `0xB587E0`
  [inferred sim]. Same thread as the page-in, so no lock is needed; no caller reads eax; `0x835110` does not read stair records
  after the call; the wrappers' `mgr+0x1C` counter is decremented before the call (skip keeps it right); `0xB58800` clears
  `mgr+0x28` even when skipped (the late full pass covers it) [inferred]. After a failed load the `defer` bits stay, so a retry
  re-runs the creators; they are idempotent (records adopt by id; vanilla calls them repeatedly) [inferred].
- **Replays (task 4):** `Potion` (lab slot 0 potion `StopVisualFX`), `SculptingStation` (slot 0/1 sculpture added-to-station),
  `SlidingBookcase` (`FogIfUnexplored`, before the world-builder data step as in EA) replayed per lot and lifted [verified].
  Still PIN [verified]: `TraitChip` (EA destroys owner-less chips by world-start owner state; page-in can only read it now),
  `TreasureChestEP10` (a household switch while the lot is out resets loaded chests only), `Wildflower` (winter while out does not
  end the flowers' lifespan). Exact rules would need world-start owner ids and household-switch / winter event times recorded by the
  StartupComplete hook (next step). Offline scan: IP 38 class lists vs 32 hooks; only `TreasureChestEP10Land/Water` disagree (3 lots
  each); the queue forbids every other `cloudedhooks: disagree`.
- **Lever 1 cherry-pick (5f5b878bc):** `Lot.PostWorldLoad` gives a non-residential lot without a venue sub type its type from an
  object count; born it counts 0 (`MiscellaneousExpectingPeople`, never recounted). Picked: such lots stay loaded at the mark
  (`UntaggedVenue`, CloudedCore api 11), a recount after page-in for lists from older builds, `marked-venue ... sub=` log, scan rule
  `untagged venue type`. Lever 1's §43 text stays on its branch.

## 42. Sim-blocked unload (all paths): the de-sim stub (2026-12-05, static, built, not run)

Rodney 2026-12-05: NPC homes cloud; non-household Sims on the lot or heading to it are de-instantiated, far-Sims replace this
later; a seen Sim does not make the lot wait (cancel, walk off screen, de-instantiate). Widened the same day: one module for
**every** unload path (born clouding, re-cloud, street cloud docs/372, Atlas layered tile page-out and paging).

**Module** `mods/ts3fixes/src/UnloadDesim.cs` (game side) + `UnloadDesimCore.cs` (pure rules, selftest `tools/selftest/unloaddesim`).
Switch `kCloudedDesimStub` (shortcut `unloaddesim`, default **off**, needs `kCloudedBorn`). API, swappable for far-Sim hand-off:
`ClearArea(lot, reason, clouded, out refs)` -> true = the area unloads now (walks in flight do not hold it), false = keep it loaded;
`BeforeEnter(lot, why, who)` = destination rule, synchronous page-in before EA's body. Street cloud and Atlas call the same two later.

| Per Sim (`UnloadDesimCore.Classify`) | Action |
|---|---|
| household, selected, null description, unknown scope (`IsPlayerSim`: no active household = household) | keep the area loaded, never touched |
| non-household, on the area, unseen (`TownieUnseen`) | cancel queue (EA `CancelAllInteractions`), EA fade-and-destroy |
| non-household, on the area or heading to it before the unload, seen | cancel, EA Go Here to `Service.GetPositionInRandomLot(lot)`, destroy once unseen; 2 s real-time ceiling or failed walk -> EA fade-and-destroy (never a pop) |
| heading to an area that is already out | page the area in (`pagein-for ... why=heading`) |
| resident away, not heading | ignored (its `LotHome` alone loads nothing; going home pages in) |

Hooks: mark (`CbMark`) sets `LotFacts.DesimClear = yes` with the switch, so `Decide` / `AllReasons` skip the four NPC-home rules
(a Sim is on the lot, a Sim refers to the lot, residential, a household lives here; `UnloadDesimCore.Lifts`); household rules 3-5
stay live. Live scan (`CbScan`): a born lot whose first refusal is one of the four goes through `UdLive` -> `ClearArea`. Destination
pre-hooks: `SimDescription.Instantiate(Lot, ResourceKey)`, `SimDescription.InstantiateOffScreen(Lot, ResourceKey)`, `Sim.MakeSimGoHome`
(7-argument overload the shorter two call). Walk-offs polled each frame (`UdTick` in `CbStep`), cleared at world load / quit.
Logs: `clouded-desim: lot=0x.. sims=N walkoff=M refs=<reason>`, `clouded-desim: pagein-for sim=.. lot=.. why=..`,
`clouded-desim: walkoff sim=.. lot=.. ms=.. result=..`, guard `clouded-desim: household-touched` (must never print).
Harness op `CloudedBornCheck desimhome`: a de-instantiated resident is made for its still-born home (destination page-in), then sent home.

### 42.1 Gap table (static)

| # | Reference from a Sim / description into the lot | Status | Evidence / handling |
|---|---|---|---|
| D1 | EA's own de-instantiate path keeps `SimDescription` + household | [verified] | `GameObject.FadeOut(false, true)` sets opacity 0 and adds a persisted global alarm **one sim-minute** later that calls `Destroy` (`kGlobalObjectFadeTime`); `Sim.Destroy` -> `Dispose` clears `SimDescription.CreatedSim`, disposes the queue, removes the autonomy actor, notifies situations (`NotifyParticipantDeleted`), `RemoveSimFromAllServices`, releases vehicle references, `Occupation.OnDispose`. Stub: EA's `SetObjectToReset` then `FadeOut(false, true)` (EA `DaycareSituation.ForceRemovePerson` pattern); **the area stays loaded until the touched Sim is destroyed** (fade entries tracked in `sUdWalks`, `ClearArea` answers `desim in flight N`) |
| D2 | Ownership, family inventory, bed/seat assignments, relationships to objects | **closed** [verified] | Relationships, money, career, `LotHome`, family inventory, pregnancy live on `SimDescription` / `Household` (pregnancy re-binds in `Sim.OnCreation`); `PreferredSeat` is a sit context, not ownership. **Broke, fixed:** `BedData.Owner` holds the Sim instance and nothing clears it on destroy (the bed part stays owned by a dead Sim) -> EA `Bed.RelinquishOwnership(s, household)` on the home lot's beds before the fade (also unhooks `HouseholdSimsChanged`); the page-out drops a dangling owner anyway. **Broke, fixed:** the Sim inventory is destroyed (`Inventory.Dispose`) -> D13 |
| D3 | Home-lot routing (go home) | handled | `MakeSimGoHome` pre-hook pages the home in first; route-to-lot via queued targets: live scan rule 10 pages in (1 s) |
| D4 | Instantiation for a lot (visitors, invites, pick-ups, story-progression arrivals) | **closed** [verified] | every `SimDescription.Instantiate` overload ends in `Instantiate(Vector3, ResourceKey, bool, bool)`; EA `SendSimHome` places an un-instantiated resident at `lotHome.EntryPoint()` (on the home lot; callers: gangway, `RoleManagerTask`, special merchant, story-progression add Sim / pet / horse / servo / roommate, move-ins, merges, offspring). Hooked: `PosHook` pages in `LotManager.GetLotAtPoint(position)` before EA's body (`pagein-for ... why=instantiate at`); the `Lot` overloads keep their hooks (their point is off the lot, `GetPositionInRandomLot`). [inferred] `Service.CreateNpcSim(pos)` positions: covered by the same base hook |
| D5 | Story-progression move-ins | handled before (Lot.MoveIn, SelectRandomLotForNPCMoveIn pre-hooks) | |
| D6 | Service / role Sims bound to the lot | unchanged | services serve household lots only (§12.1); role givers and situations keep `kScriptRefers` (not lifted); a Sim with `AssignedRole` on the area now keeps it loaded (D7) |
| D7 | Pets, horses, babies, toddlers, carried, ghosts, plumbots, statues | **closed** [verified] | `Terrain.GoHere` serves pets and horses (horse branches), `MakeSimGoHome` has no species check; plumbots / servos are `Sim`s on the same path; `Destroy` returns a ghost to its grave. Differences handled: **babies and toddlers** cannot take Go Here off a world lot -> EA fade directly (as EA `SendSimHome`); **carried Sims, Sims in a vehicle or on a horse** (`Parent` set), **carriers / ridden horses** (a Sim parented to them: destroying the carrier destroys the slotted child, possibly household), **role Sims, sculpture Sims** (`Sim.SculptingTemporarySimDescriptionIDs`), **genies, imaginary friends** -> never touched, keep the area loaded (`UdOdd`). [inferred] a household passenger in an NPC's car: covered (`Parent` on the passenger is the vehicle, the driver too) |
| D8 | Off-screen point | [verified] | `Service.GetPositionInRandomLot(lot)`: footpath/sidewalk off screen near the lot entry, 30 m then 200 m |
| D9 | Repeated scans re-trigger a walk-off | handled | one entry per Sim (`sUdWalks`, walks and fades) |
| D10 | Re-cloud (`RecloudDecide`, `feature/recloud-1204`, R4) | **closed** (branch `gaps/f2-recloud-desim-1205`) | `RcFacts` sets `DesimClear` only with `unloaddesim` and a complete household reference walk that does not reach the lot; `RecloudDecide` then skips the four NPC-home rules (R4 occupied among them); non-household Sims on / living at / with a queued target on the lot no longer count as open interactions (exit slot / posture container still refuse); `RecloudOut` calls `ClearArea(lot, "recloud", false)` and holds the page-out (`desim in flight`) until the Sims are gone. Selftest: D10 cases + mutation (lift without `DesimClear`) in `tools/selftest/cloudedcensus`. Build `ts3fixes.recloud-rc1j-1204`, queue `recloud-rc1j-1204` |
| D11 | Street cloud (docs/372) and Atlas tiles | **closed** (pointer) | docs/372 §7 note on `feature/street-cloud-1204`: street cells call `ClearArea` / `BeforeEnter`, no own de-sim code. Atlas tile page-out / paging: same two calls when Atlas wires its unload (Atlas repo not touched here) |
| D12 | A household Sim in a household window (multi-window) | [inferred] covered by `IsPlayerSim` (selectable) | |
| D13 | Instance-held state lost at destroy | **closed** [verified] | Lost and re-derived on the next `Instantiate`: buffs (removed in `Dispose`), current outfit (back in the default outfit; `AgingState.PreInstantiateSim` may age the Sim on the way), motives, queued interactions, carried objects (destroyed with the slots) [motives / carried: inferred]. Invisible: the stub only touches unseen Sims or Sims that walked out of view, the same as EA's own townie departure (`GoToVirtualHome` fade). **Fixed (was a real loss):** the inventory: EA re-grants only starter objects, so the items move to the household's family inventory (EA `Inventory.MoveObjectsTo` precedent) and come back on the next instantiation (`UdRestore` in the base hook), each replacing a fresh EA grant of the same type; after a world quit the stash is gone and the items stay in the family inventory (kept, not lost). Accepted: buffs / outfit / motives of an NPC reset as after an EA departure (no save data, not visible) |
| R8 | Hooks on yielding methods; cancel + Go Here pushed from our task, not the Sim's thread | **closed** [verified] | yielding hooks (`Instantiate`, `MakeSimGoHome` reach `Simulator::Sleep`) are stub-remapped (swap-stack audit, `SavedStacks.cs`). EA pushes onto other Sims from a task: `RoleManagerTask` -> `SendSimHome` -> `MakeSimGoHome` -> `InteractionQueue.Add`; `CancelAllInteractions` is asynchronous (the head interaction only gets an exit reason); `FadeOut(false, true)` only adds an alarm (EA `DaycareSituation.ForceRemovePerson`, `MovingSituation.ReachedOffscreen` call it from callbacks). Same pattern, no change |

Build `ts3fixes.clouded-gapf-1205` (`--on kCloudedBorn,kCloudedVacant,kCloudedDesimStub`). Queue `clouded-desim-gapf-1205` (BP + IP,
soft steps; marks above gapbc BP 9 / IP 24; round trip equal; `household-touched` forbidden; `desimhome` gohome check), dry-run clean,
**NOT ARMED** (Rodney: no test until this gap list is closed: D2, D4, D7, D10, D11, D13).

### 42.2 Gap list closed (2026-12-05, static, built, not run)

All rows of §42.1 are closed or accepted with a reason (static: decompiled script DLLs; runtime coverage in soft steps). Code
changes in `UnloadDesim.cs`: EA reset before the fade; the area answers `desim in flight N` until each Sim it touched is
destroyed (EA's fade destroys one sim-minute later, so a paused game keeps the lot loaded) or has walked off the lot; residents'
inventory goes to the family inventory and back on the next instantiation; bed owners released; odd Sims (carried, carriers, riders,
vehicle, role, sculpture, genie, imaginary friend) keep the area; babies and toddlers fade without Go Here; a queued interaction that
targets the Lot itself counts as heading; base `Instantiate(Vector3, ResourceKey, bool, bool)` hooked (D4). Logs: `clouded-desim: fade
sim=.. kind=<species>/<age> stash=N`, harness ops `desimhomepos` (D4) and `desimstate` (`fades= stashed= restored= beds= walks= kinds=`).

Build `ts3fixes.clouded-gapf2-1205` (`--on kCloudedBorn,kCloudedVacant,kCloudedDesimStub`), queue `clouded-desim-gapf2-1205` (BP + IP,
gapf steps + `desimhomepos` + `desimstate` soft; `fade ... kind=` required; `household-touched` forbidden at 0: the gapf queue allowed
one line, fixed). Re-cloud port (D10): branch `gaps/f2-recloud-desim-1205` off `feature/recloud-1204`, build
`ts3fixes.recloud-rc1j-1204`, queue `recloud-rc1j-1204`. Both NOT ARMED.

Known limits [inferred, docs/51 I-660-88..90]: a non-household Sim routing near the lot without a queued target on it still refuses a
re-cloud for the moment (`PendingRoutes`, transient; ClearArea cannot see a terrain Go Here target); the inventory stash lives in
memory, so a world quit between the fade and the next instantiation leaves the items in the family inventory; a fresh EA grant is
replaced one-for-one by type only (two phones before: both come back, the fresh one is dropped).

## 43. Lever 1: cloud venues, community and rabbit-hole lots (2026-12-05, static + offline scan, switch only, not built)

Goal (Rodney): cloud lots as necessary, including the venues refused today as "purchasable venue type" (BP 17, IP 16, §26) and
the rabbit-hole and role-giver pins. Static read of the script decompile (Sims3GameplaySystems / Sims3GameplayObjects; the pack
code is merged into these). Line numbers are the decompile's; method names only.

### 43.1 Holder table (summary; per-row evidence in the handoff `docs/handoff/lever1-venues-1205.md`)

| group | holder | reads the lot's objects? | treatment |
|---|---|---|---|
| lot picks | `Lot.HowMuchItWantsSimToCome`, `IsOpenVenue`/`GetHoursOfOperation`, `LotManager.GetCommercialLots`/`GetAllCommunityLots`, hot spots, active-career picks (firefighter, stylist, lifeguard, performer), `Service.IsServiceRequested` | no, the Lot record [verified] | KEEP |
| visit / go-to | `VisitCommunityLot.Run` (front door, `IResortTower`, shell, after-arrival autonomy), `GoToCommunityLot.Run`, `GoToLot.Run`, `VisitLot.Run`, phone invitations | `VisitCommunityLot`/`VisitLot` yes [verified] | PAGE-IN-ON-DEST (hook H1/H2 below) |
| NPC venue filler | `FakeMetaAutonomy.FindAssignment` (rabbit-hole interactions on every community lot), `FakeMetaAutonomySituation` ctor (`GetObjects<RabbitHole>`) | yes [verified] | PAGE-IN at `Service.CreateSituation` (H5) |
| service Sims | `ServiceSituation.DoRouteToLot` (may teleport onto the lot) | no [verified] | PAGE-IN at H6 |
| venue type | `Lot.PostWorldLoad` -> `UpdateCommercialMetaAutonomyType`: on an **untagged** lot (undefined sub type) the venue type comes from an object count (park, gym, bookshelf, graveyard, pool, beach, fishing, rabbit hole) | yes [verified] | PIN untagged lots (born: counts 0 -> wrong type, never recomputed by us) |
| role givers | `RoleManagerTask.FillRoleGiverObjects` (`Queries.GetObjects<IRoleGiver>()`, fill pass every >= 120 sim-min, plus forced passes; corrected §52.5 [verified]), roles drop when the giver is gone | yes [verified] | PIN in role hours (a page-in on arrival brings staff up to 30 sim-min late for a household visitor) |
| rabbit holes | `RabbitHole.OnLoad` -> `CareerLocation.OnLoadFixup` fills `Career.Locations`; `Career.OnLoadFixup` binds the saved rabbit-hole id, else first location / none; `CareerManager.FixUpCareersAndCareerLocations` repairs and reassigns school | yes, at world start [verified] | PIN (a household Sim's job / school would move: household rule) until a per-object must-load stub exists natively |
| rabbit-hole lookups | `GetRabbitHolesOfType` / `GetClosest...` / `GetRandom...`, `Occupation.SpawnRandomJobHelper`, combo parts | yes [verified] | PIN with the rabbit hole |
| Showtime gig | `Gig.PrepareVenueForShow` (`IShowFloor`, `ICrowdMonster`) | yes [verified] | PIN while a gig is scheduled, or page in at the alarm (H10) |
| resorts | `ResortManager` hourly / wedding / feeding checks | yes [inferred] | PIN |
| spawns on lot picks | wildflowers, scavenger, unicorn pool, meteor, time portal, protest | spawn [inferred] | page in on pick (existing §27 rule) |
| prices / buy venue | `RealEstateModel.GetPropertiesForSale`, venue map tag, `PurchaseVenue` test | worth from contents [verified call sites] | PAGE-IN when the UI opens (H9, like `MovingDialog.Show`) |
| nightly cleanup | `LotManager.CleanUpLotsAndInventories` | yes; a born lot has nothing to clean [inferred equal] | KEEP |

Destination page-in hook points [verified signatures]: H1 `InteractionInstance.RunInteractionWithoutCleanup()` (every
interaction run; target is a born `Lot` or sits on one), H2 `InteractionQueue.Add` / `AddNext` (x2) / `PushAsContinuation`
(early start), H3 `Lot.PlanToLotEx` / `PlanToLot` / `RoutingComponent.RouteToLot(ulong)` (backstop only: `VisitCommunityLot`
reads objects before routing), H5 `Service.CreateSituation(Lot, Sim, int, ObjectGuid)`, H6 `ServiceSituation.DoRouteToLot`,
H7 `Situation.ForceSituationSpecificInteraction` (3 overloads), H8 `Sim.InternalOnSetLotCurrent` (arrival / teleport
backstop), H9 `RealEstateModel.GetPropertiesForSale`, H10 `Gig.PrepareVenueForShow`. None virtual except H8.

### 43.2 What the lever can lift exactly today

Rule 14 (purchasable venue type) for **tagged** venue types (not undefined, not `kEP10_Resort`), with H1/H2/H5/H6/H7/H9/H10
page-in first. Rabbit holes, role givers, untagged community lots, resorts and gig lots stay pinned (reasons above). Offline
scan (`tools/clouded-world-scan.ts`, new columns `would_born_venues`, `reason_venues`; installed worlds, new game):

| world | born today | lever on | gained lots (objects) |
|---|---|---|---|
| Isla Paradiso | 38 | 49 | +11 (1923) |
| Appaloosa Plains | 17 | 25 | +8 (1916) |
| Moonlight Falls | 22 | 30 | +8 (1649) |
| Bridgeport | 11 | 16 | +5 (638) |
| Sims University | 12 | 16 | +4 (424) |
| Starlight Shores | 13 | 16 | +3 (573) |
| Sunset Valley, Twinbrook, China, Egypt, France | 22, 18, 16, 10, 26 | same | 0 (record v32: no venue sub type offline; `venue?` 13/13/15/3/5 decided only in game) |
| future worlds, university test | 0 | 0 | 0 |

Community lots still pinned with the lever on (all worlds): role giver 19 (alone 12), `ObjectSpawner` 7, `BikeRack` 6 (+3 with
others), urnstone 5, `StereoCommunity` 4 (+5), `BuffetTable` 3, `Vehicle` 2, `HorseJump` 1. Rabbit-hole lots stay out of the count.

### 43.3 Gaps (open)

- G1 untagged venue type: fixed in the mark, §43.4.
- G2 role givers: a must-load stub (giver object only) or a role-hours pin needs native per-object skip; not built.
- G3 rabbit holes: same per-object stub; careers bind at world start, so a page-in cannot repair them [verified].
- G4 not checked: every enqueue passes H2; bistro / dance club / university / future venue managers; Sims3StoreObjects;
  saved roles with an absent giver; `EnsureAllLotObjects` has no C# caller [inferred].
- Proposed ledger rows (docs/51, ids at merge): A2/E1 untagged venue type from object count; D2 careers need the rabbit hole at
  world start.

Built: switch `kCloudedVenues` (default False, `Instantiator.cs` + `build-fixes.ts` tuning XML), scan columns. Not built:
`CloudedVenues.cs`, hooks, build, queue (handoff).

### 43.4 Untagged venue type: the mark pinned too little (2026-12-05, static + fix; own commit, cherry-pick for `gaps/e-classifier-1205`)

Cause [verified, decompile]: `Lot.PostWorldLoad` reads the lot's sub type from the world file, then calls
`CalculateMetaAutonomyTypeAndConsiderAddingToPublicMetaObjects`; for a non-residential lot whose sub type is
`kCommercialUndefined`, `UpdateCommercialMetaAutonomyType` sets the venue type (`GetMetaAutonomyType`) from object counts (graveyard
objects, gym objects, bookshelves, art, pools, beach objects, fishing spots, park objects, school / police / business / criminal /
science / military rabbit holes). A born lot has 0 objects at that point, so it reads `MiscellaneousExpectingPeople` (vanilla could
be `SmallPark`, `BigPark`, `Library`, ...). The other callers are Edit Town exit, the active lot's build/buy exit and an options
change, so nothing recounts it after a page-in. The type feeds venue picks (`HowMuchItWantsSimToCome`, public meta objects, active
topics), household autonomy included. Exposure [inferred]: the mark's `IsPurchasableType` test answers no for
`kCommercialUndefined`, so untagged lots passed; SV's 3 born community lots (`0x090800218A79BDF0` with `ChessTableOutdoorPark`,
`0xF57B0023FE0B9190`, `0x0908001F397A8970`; mark log `clouded-all-gapbc-1205`, rerun logs `clouded-p2-rerun*`) are record-v32 lots
with no sub type in the file; the logs never printed their in-game sub type, so whether they were untagged is not proven.

Fix (CloudedCore api 11): fact `UntaggedVenue` = `LotType != Residential && CommercialLotSubType == kCommercialUndefined` (EA's
own condition), rule `kUntaggedVenue` ("untagged venue type (counted from objects at world load)") after rule 14: such lots stay
must-load. Unknown = refuse as for every fact. A skip list written by an older build can still birth one for one load: `CbFinish`
then recounts the type after the page-in (`CalculateMetaAutonomyTypeAndConsiderAddingToPublicMetaObjects`, the public meta add is
idempotent; diag `cloudedborn: untagged recount lot=... type ...`). New diag `cloudedborn: marked-venue lot=... sub=... type=...`
for every non-residential lot the mark births (the next run names the SV lots' sub types). Offline scan: rule mirrored
(`untagged venue type`); 13 lots on newer records now report it, born totals unchanged (they had pins too). Self-test: fact table,
source shape, mutant "untagged venue not refused" (7/7 killed). Expected in game: SV born 17 -> 14 if all 3 are untagged.

### 43.5 Built: CloudedVenues.cs, the mark lift and the destination hooks (2026-12-05, built, not run)

- Mark: `CloudedCore.Decide(f, vacant, venues)` / `AllReasons(f, vacant, venues)` (api 12): rule 14 skipped when the venue switch
  is on and the new fact `Resort` is known no (`kEP10_Resort` stays must-load; unknown refuses). Pins (rabbit hole, role givers,
  urnstone, ...), the Sim rules and §43.4 untagged lots stay. `CbMark`, the vacant flag, the blocker list, the live scan and
  `UdLive` (§42) pass `VnOn()` = `Instantiator.kCloudedVenues && ShortcutOn("cloudedborn")`. No row flag: the live scan reads the
  switch itself (switch off on a later load = the lot refuses live = paged in).
- Destination page-in, synchronous before EA's body, a lot not in the born list costs one `CbIndex`: H1
  `InteractionInstance.RunInteractionWithoutCleanup` (target lot or the target's `LotCurrent`), H2 the private
  `InteractionQueue.InsertInteraction` (every `Add` / `AddNext` / `AddNextIfPossible*` / `PushAsContinuation` / `ReplaceInteraction`
  ends there [verified], so H7 `ForceSituationSpecificInteraction` needs no own hook; chains with CallCensus' hook), H5
  `Service.CreateSituation`, H6 `ServiceSituation.DoRouteToLot`, H8 `Sim.InternalOnSetLotCurrent` (backstop: diag
  `cloudedborn: venue-missed lot=` = a path the others missed; the queue forbids it), H9 `RealEstateModel.GetPropertiesForSale`
  (`CbPageAll`), H10 `Gig.PrepareVenueForShow` (chains with gigpullaudience). H3 (route-to-lot) not built: H1/H2 come first.
  Role Sims made for a venue page it in through §42 `BeforeEnter` (`SimDescription.Instantiate(Lot)`); unseen NPCs on a born
  venue go through §42 `ClearArea` in `UdLive`. Household / selected / unknown Sims: nothing here changes a Sim.
- Harness: `CloudedBornCheck venuenpc|venuehh` gives an NPC (or the selected Sim) EA's `VisitCommunityLot` to a born community lot
  and reports `listed-after=False` when the queue insert paged it in. Repros `clouded-venue-sv/bp/ip` (= `clouded-born-*` + those two
  soft steps). Self-test: Decide with venues on/off, resort / unknown resort / pinned / untagged / Sims-on refused, AllReasons,
  source shape (each hook pages in before its `Orig`, every Decide caller passes `VnOn()`), mutant "resort lifted" (8/8).
- G4 static pass (venue managers, store objects, saved roles) [verified unless marked]: show stages, velvet ropes and advanced bars
  are `IRoleGiver`, so NPC shows, gig lot checks, celebrity and bar code only touch pinned lots. Open for a venue born with the
  lever on (fix before arming the lever by default; the queue shows them): G5 `Lot.PostWorldLoad` also caches room portal objects,
  buildable shells, the festival venue type (`SeasonalLotMarker`) and pet bowls (DogPark / CatJungle) on 0 objects: replay on page-in
  or pin festival / pet-park lots; G6 `LotManager.CleanUpLotsAndInventories` (daily) skips the born lot's magic cleanup and season
  change (also true for today's born homes): replay on page-in; G7 `Bartending.BartendingVenueHelper.OnOpen/Close` lights and music
  of a bar-type lot with no bar (a bar is a role giver) [inferred rare]: set the open/closed state on page-in; G8 `HorseJump`
  (new game) `CheckForConnectingJumps` on page-in (HorseJump lots are pinned today). Food trucks skip a born lot's wide parking
  (accept). Saved roles with an absent giver: `Role.OnLoadFixUp` keeps a role whose giver comes back null (only non-standard
  givers, role-giver lots stay loaded).

### 43.6 Gaps G5-G8 closed statically: page-in replays what vanilla did while the lot was born (2026-12-05, built, not run)

Static answers (script decompile, method names only):

| gap | vanilla while the lot is born | on a born lot | fix (`CloudedDayReplay.cs`, from `CbFinish`) |
|---|---|---|---|
| G5 lot caches | `Lot.PostWorldLoad`: venue type (`CalculateMetaAutonomyTypeAndConsiderAddingToPublicMetaObjects`: object counts on untagged lots, `IPetBowl.OnHandToolPlacementOnTerrainBase` on DogPark / CatJungle), untagged community sub type from that type, portal cache (`CacheRoomObjects<IPortalConnectionObject>`), buildable shells / cost (`UpdateCachedValues`) [verified] | ran on 0 objects | portal cache and cached values were already redone (`RefreshObjectCaches`, `UpdateCachedValues`); `CbVenueReplay` redoes the venue step for every non-residential lot (pet bowls) and sets an untagged lot's sub type as EA does. Other world-start object indexes are §41 H3 (pin or replay) |
| G6 daily cleanup | `LotManager.CleanUpLotsAndInventories` at 3:00, every lot: `MagicallyCleanUp(!IsWorldLot)` unless the active Sim may treat it as home (or it is controllable) without virtual slots; else `MagicallyChangeSeason` [verified] | the record part ran (puddles, burnt tiles, fire restore, shared fridge, dive-lot glow); the object loop (`FindAllObjectsToClean`: clean, snack bowl refill, throw away, books back to shelf or gone, `IDestroyOnMagicalCleanup` gone) and `RepairAllObjects` found nothing; `MagicallyChangeSeason` needs a `SeasonalLotMarker` (pinned) [verified] | `CbCleanupReplay`: when at least one 3:00 passed since the lot was born (`CloudedCore.DailyRunsBetween`; born since this session's mark, or since day 0 after 3:00 for a save's list [inferred]), the object loop and repair once (idempotent: no Sim used the lot in between) under EA's own branch test and its active-job exit. Unknown scope (no active Sim / household) or the active household's lot: skipped and logged |
| G6 season / weather | flag poles get the wind state only when the wind level changes (`IFlagPole.SetWavy`); spring `Wildflower` list of every community lot (+ active home), one random flower per hour placed outside; fountains freeze/thaw; plant look; LeafPile rot; face-paint patterns [verified] | flags still; a flower placed on a born lot avoids no objects; fountains (`OnStartup` reads extreme cold), plant look (`OnStartup` -> `UpdateSeasonalState`) and LeafPile (needs a raking Sim) come out equal [verified]; FacePaintingBooth through `OnCreation` [inferred] | `CbFlagReplay` sets the current wind state (SeasonsManager's last level by reflection; no Seasons = still). `CbWildflowerPick` (in the existing `WildflowerTaskHook.GrowHook`, before EA's body): a born pick pages in at the alarm, so the flower lives its vanilla life and EA's random draws keep their order (deferring would need lifespan + winter replayed) |
| G7 bar lights | `Bartending.BartendingVenueHelper` open / close alarms switch indoor lights, `ITurnOnOffOnVenues`, music and ambience on every lot of the bar type [verified] | missed | `CbBarReplay`: on a `Bartending.IsBarVenue` lot EA's own hour test picks open or closed and EA's own (private) switches run by reflection |
| G8 horse jumps | `HorseJump` world-start connect | `HorseJump` is in the pin list and the H3 list: never born, the lever does not lift pins [verified] | none |

Order: the census check compares the world-file state with the mark first (`census=equal` keeps its meaning), then the day replay
logs `cloudedborn: day-replay lot=0x... cleanup=runs=N objects=a removed=b flags=... bar=...`. Still open [inferred]: a born
lot's plants miss their own growth alarms (water, growth, harvest) and a reviving rain (`Plant.OnRevivingRain`); a fresh plant
is alive and unweeded, so it differs in water / fertilizer / growth stage only (new gap G9, not built). Objects removed by the
cleanup replay lower a later round-trip count against the mark: the day-replay line names them. Not covered here:
TraitChip / TreasureChestEP10 (other lanes).

Build `ts3fixes.clouded-lever1c-1205` (--on kCloudedBorn, kCloudedVacant, kCloudedVenues, kCloudedDesimStub, read back True x4).
Queue `clouded-lever1c-1205.json` (NOT ARMED): repros `clouded-day-sv/bp/ip` = `clouded-venue-*` plus, with the fill held, a
season change to spring and a clock jump past 3:00 (soft); requires a day-replay line with runs >= 1, forbids `threw` and
`unknown-scope`. Self-test: `DailyRunsBetween` cases, source shape (replay after the census line, unknown / household exits
before the object loop, born clock set at the mark, bar test, wildflower pick before `GrowOrig`), 2 new mutants (10/10 killed).

### 43.7 Venue type from existing logs: none (2026-12-05, checked, no new run)
- Decision (Rodney 12-05): Sunset Valley and Riverview community lots whose venue type the offline scan cannot read (record v32 has no venue sub-type) take the type from existing game logs if any hold it; otherwise they are clouded without the type.
- Checked `probe-out/**` (ts3native.log, ts3fixes lines, queue and chain logs, jsonl repros), `docs/data` and `game-copy` for a lot id or lot name next to a venue value (`CommercialLotSubType`, `kMisc_`/`kBar`/`kPark`-style venue names, `venue=`). Every hit is an API or hook name (`World_GetCommercialLotSubType`, `GetMetaAutonomyVenueType` in stack lists, `kVenueIntensity`-style switch names) or a switch list. No log records a per-lot runtime venue type for Sunset Valley. Riverview has never run (none expected). Sunset Valley has no rows in `clouded-holders-store-1205.csv` at all (11 other worlds only); Riverview has 13 `venue?` community rows.
- Result: 0 lots resolved, no `venue-runtime-sv-1205.csv`, no scan-tool change. These lots stay "decided in game": the venue lever pages any born community lot in before EA reads it, so it works without the type.

## 44. Lever 2: port + houseboat units (2026-12-05, static, built, not run)

Rodney: "the goal is to be able to cloud lots as necessary". Branch `gaps/lever2-houseboat-1205` (from `fc55899ab`). Switch
`kCloudedHouseboats` (ts3fixes tuning, default off, needs `kCloudedBorn`; `kCloudedVacant` for the houseboat lot). Files
`CloudedHouseboats.cs` (glue), `CloudedHouseboatsCore.cs` (rules), native `clouded.cpp` (`CL_UNIT`).

### 44.1 Houseboat model [verified, decompiled Steam 1.67 `Houseboat`, `Gangway`, `Lot`, `Helm`, `MovingDialog`, `GameEntryMaptagManager`]
- **Port lot (dock):** `Lot.IsPortLot()` = commercial sub type `kEP10_Port`; `Lot.GetGangway()` = the lot's first `Gangway`.
- **Hull:** `Houseboat` (`HouseboatSmall/Medium/Large`, `ICanExistNotOnLot`, `IHasWorldBuilderData`) keeps `mHouseboatLotId` and
  `mPortGangwayId`; world-builder data (keys `HouseboatLotId`, `PortGangwayId`) sets both at world start (`LoadWorldBuilderData` ->
  `SetHouseboatLot` -> `Lot.ParentToHouseboat`, `SetPortGangway` -> `Gangway.SetHouseboat`, docked fixup). Status `StationaryAtSea`,
  `Routing`, `Docked`. The hull is a product of the dock's mooring-post block (§40), so it loads with the dock lot's layer.
- **Houseboat lot:** a residential lot flagged in its record (§40); `Lot.mHouseboatParent` (save data) is the hull's id and
  `Lot.PostWorldLoad` re-parents the lot to it (`World.ParentLotToHouseboat`). Its `EnsureLotObjects` makes the houseboat mailbox, the
  `Helm` (`IHelm`), the houseboat trash can and the `HouseboatJig` (H9, already re-run by the page-in).
- **Sailing:** `PushSimToMoveHouseboatToPort(sim, portLot)` routes the hull to a port's gangway (docking slots). NPC households move
  ports by a daily alarm on the hull (`kNpcMovePortDailyChance` 0.15, 8-20 h, `Helm.GetRandomValidPortForHousehold`).
- **Who lists ports:** the helm's port pick (`IsUnoccupiedPortLot`), the move dialog's port select (`MovingDialog`, every
  `kEP10_Port` lot with `IsUnoccupiedPortLot`) and the map tags (`GameEntryMaptagManager` unoccupied ports) all read the live
  `Gangway` object: a clouded port is not offered. So while the household lives on or stands on a houseboat every port stays loaded.

### 44.2 Safe states
| State | Clouds? |
|---|---|
| empty port (gangway, no hull) | yes, unit of 1 |
| port + docked hull + houseboat lot with no household, hull idle (not in use, no driver), hull on the dock lot, lot bound to the hull | yes, unit of 2 |
| port + docked NPC-household houseboat | only through UnloadDesim (§42, `UdOn`/`UdLive` found by reflection; absent: stays loaded) |
| household houseboat, unknown scope, hull driven or in use, hull at sea or sailing | never |
| any port while the household lives on or stands on a houseboat, or the household is unknown | never (live: every unit pages in) |

### 44.3 Built
- **Mark:** before the loop, candidate units are numbered (1-255) by `CloudedHouseboatsCore.Candidate` (household rules first); the
  units' hull and gangway ids are skipped by `CldFacts`' pin pass (mark only), the houseboat lot's `houseboat` rule is lifted
  (`HbMember`), NPC homes go to `HbDesim`. Members are deferred and marked after the loop only when every member passed every other
  rule and filter (`Whole`), each row with the unit number in the row ext word, bits 0-3 (§55; was flag bits 16-23). Lines: `cloudedhouseboats: candidates units=`,
  `port lot=... stays loaded: <why>`, `unit=N not whole`, `marked unit=N lot=`, `mark units whole=`.
- **Native** (`clouded.cpp`): the mark keeps `CL_UNIT` (0x00FF0000) beside vacant and world-builder bits; skip list and manifest
  carry it unchanged (rows already write flags). Selftest +1 assert.
- **Page-in:** `CbPageIn` of any member (fill, must-load, move dialog, Edit Town, NPC pick) pages the whole unit in, port lot first
  (`PageOrder`: the dock layer brings hull and gangway and the §27 replay binds them before the houseboat lot's layer).
  `CbPageAll` (play flow, move dialog, NPC pick) now pages unit rows too, not only vacant ones.
- **Live scan:** a born member is must-load (`houseboat`) when the switch is off or the household is on a houseboat or unknown;
  else the same lifts as the mark.
- **Split at load:** once per session in live mode, a unit whose skip-list members are partly born (native refused one at load:
  script context, cap, other source) pages its born members in (`unit=N split at load`).
- Self-check `tools/selftest/cloudedhouseboats` (14 rule checks, 8 glue-shape checks, 6 mutations killed); in selftest-all.

### 44.4 Offline count (`tools/clouded-world-scan.ts --houseboats`, Isla Paradiso, kCloudedVacant on)
Off: born 38 of 119. On: born 54 (+16): 8 empty ports, 4 port + houseboat-lot units (8 lots); 6 hull ports stay (their houseboat
lots are household homes at a new game, 6 lots); 2 port lots read `household lives here`. Pairing is count-capped offline
(`unitCap`: the world-builder `HouseboatLotId` is not decoded) [inferred]; the run's `mark units` line is the real count.

### 44.5 Queue, risks, open
- Queue `clouded-lever2-1205` (IP only, the gape repro's soft steps, unit read-backs, `kCloudedHouseboats` read-back), dry-run clean, NOT ARMED. Builds: native.clouded-lever2-1205 (sha 545407de5889), ts3fixes.clouded-lever2-1205 (sha d692db784633, commit 7bed6d43a, builds.json read-back kCloudedBorn/Vacant/Houseboats true). Native selftest ok on rerun (first run spun in the fbjc timing block 4c under load).
- [inferred] A page-in after a reload rebinds the fresh hull through the replayed world-builder data (flag 8 rows; the data objects
  come with the dock layer). Not seen in a run.
- [inferred] NPC houseboats loaded elsewhere never pick a clouded port (no live gangway); uncontrolled Sims only.
- Houseboat lots marked vacant (flag 2) also page in with the vacant triggers (move-in, real estate), which page the unit.
- Every residential born row carries flag 2 (the mark's `Decide(f, false)` refuses residential lots), so native skips a de-simmed
  NPC houseboat lot like a vacant one; the vacant triggers then page its unit in too.
- Not built: a houseboat sailing to a clouded port (cannot happen for the household: its pickers see loaded ports only, and every port
  is loaded while it is on a houseboat); a per-unit round-trip line (the per-lot round trip covers each member).
## 45. Lever 3: world-type rules per hook (2026-12-05, static, built, not run)

Switch `kCloudedWorldTypes` (default off, needs `kCloudedBorn`); rules `CloudedWorldTypesCore.cs`, glue `CloudedWorldTypes.cs`,
self-check `tools/selftest/cloudedworldtypes` (6 mutations), offline count `tools/clouded-world-scan.ts --world-types`.
Ledger V-660-27..24, I-660-37..39. Branch `gaps/lever3-worldtypes-1205`, build `ts3fixes.clouded-lever3-1205`.

| World type | Blanket rule today | Source of the rule | EA hook (decompiled 1.67) | Lever 3 rule | V/I |
|---|---|---|---|---|---|
| Future (Oasis Landing, `GPE8_Future`) | rule 12 refuses every lot | ours (P1, Atlas docs/038 §2.2), not EA | arrival only (`GameStates.cs:2652`, travel): `FutureDescendantService.PostFutureWorldLoadProcess` `:1158` reads cost + `World.LotIsEmpty` of every plain residential lot (`:1733`) and `MoveIn`s descendants (`:1872`) | residential lots stay refused (reason logged per lot: `cloudedworldtypes: refused lot=... why=future world: descendant home pick ...`); commercial lots go to the per-hook rules | V |
| Future | (same) | | `CauseEffectService.PostFutureWorldLoadProcess` `:633`, only when `WorldStateDirty`: cause-effect spawners clear + populate (random) + alarm; not dystopia: `MeteorShower.DisposeMeteorShowerRocks` `:712` (meteors, uncollected space rocks, fires, burnt tiles per lot id); `Lot.CleanUpForMoving` `:7978` on every lot; `BuildTimeStatues` `:766` (statue from a Sim, buff on the Sim); sky VFX helper at a fixed point | read hook on the pass: dirty + dystopia read before EA clears them, born set taken; page-in replays meteor/rock/fire dispose (not dystopia) then `CleanUpForMoving` on lots still born at the pass; cause-effect spawners and time statues PIN (random repopulate; Sim buff) | V (exactness I-660-38, order I-660-39) |
| Future | `ObjectSpawner` pin | ours | `ObjectSpawner.PostWorldInit` `:330` runs only vacation pre-spawn; future worlds are not `IsOnVacation` | `ObjectSpawner` lifted on future worlds (cause-effect spawners pinned above) | V |
| Vacation (Al Simhara, Champs les Sims, Shang Simla) | `ObjectSpawner` pin | needed | pre-spawn only when `IsTravelling && IsNewGame` (`:315`): 2 random rolls per spawner; a vacation born load is always a first arrival | kept, per lot (pin key `ObjectSpawner`); tombs (`TombRoomMarker`), treasure points, base camp ENSURE, tourists (roles), visa (descriptions) unchanged | V / I-660-37 |
| University (Sims U) | none | - | dorm/Greek lots are household homes, campus rabbit holes pin, `jobBoardDorms` ENSURE, `Mailbox.OnPostWorldLoad` dorm branch replayed (`CbMailboxFixup`) | no change | V-660-29 |

**Offline count** (`--world-types` vs off, `--atlas`, 2026-12-05; born `yes` + `venue?`): Oasis Landing 0+0 -> 0+1 (the
`kEP11_Wasteland` lot), `GPE8_Future` 0 -> 0 (key tables not decoded), every other world unchanged (vacation China 16+15,
Egypt 10+3, France 26+5; Sims U 12+2). Lifting rule 12 alone frees almost nothing: Oasis Landing's 65 lots are held by
households 21, descendant pick (residential) 11, purchasable venue 8, and pins on the rest, cause-effect spawner on 19 lots (4
as the only pin, 11 with a rabbit hole). Vacation lots whose only blocker is the `ObjectSpawner` pin: China 2, Egypt 8, France 0.

**Next levers** (by lots freed): cause-effect spawner pin only when the arrival pass will repopulate (state changed; not known at the
mark, a mark-time snapshot of `Previous/CurrentCauseEffectWorldState` could decide it) - 4 Oasis lots; vacation pre-spawn replay at
page-in (random-equal like §16's fruit, Rodney's call) - 10 lots; descendant pick: hand EA the mark's recorded worth for born lots
(native) - 11 lots.

**Open:** `TimePortal` intro placement on a random community lot (home worlds, live, `TimePortal.cs:2329`) can land on a born lot
(spawn-beside, `FindGoodLocation` sees an empty lot: placement differs) - not a world-type rule, H6 spawn. Travel-house move-in
(`TravelUtil.ProcessDeedsAndMoveInHousehold` / `MoveIntoUniversityHousehold`) goes through the `Lot.MoveIn` pre-hook, which pages
in [inferred: `MoveIn(Household)` forwards to the hooked overload]. The harness cannot reach a future/vacation born load with
`load_world` (that is not a travel arrival); the queue needs travel steps (handoff).

## 46. Lever 3b: future-world holders served or replayed (2026-12-05, static, built, not run)

Branch `gaps/lever3-worldtypes-1205` (+ `gaps/f-desim-stub-1205` merged). Same switch `kCloudedWorldTypes` (default off); no new switch.
Self-check `tools/selftest/cloudedworldtypes` (9 mutations). Offline count `tools/clouded-world-scan.ts --lever3b [--desim]`.

| Holder (Oasis Landing, 65 lots) | Lots (first reason, lever 3) | EA step | Lever 3b | V/I |
|---|---|---|---|---|
| Descendant home pick | 11 | `FutureDescendantService.BuildAvailableLotLists` at travel arrival: residential, `!World.LotIsEmpty`, not a descendant home, plain subtype; `UpdateCachedCost` writes the cached cost; random pick per wealth bucket, then `Lot.MoveOut` of an NPC household and `Lot.MoveIn` | the mark records each residential lot's cost with EA's own `UpdateCachedCost` (cached value put back) and `LotIsEmpty`; hook `PickHook` runs EA's loop with lots still born served from the record (cost written to the cached field as EA would), live lots read live, same `AllLots` order; picked lot pages in at the new `Lot.MoveOut` pre-hook or the `Lot.MoveIn` pre-hook. Fallback on any throw: page every recorded born lot in, EA's own loop | V (code); cost equal between mark and pick I-660-40 |
| Cause-effect spawners | 19 (4 sole) | `CauseEffectService.PostFutureWorldLoadProcess`: spawners touched only when `WorldStateDirty`; `SetCurrentCauseEffectWorldState` returns on equal, so dirty = state changed = clear + random repopulate + alarm | the mark reads `WorldStateDirty` once (`cloudedworldtypes: mark ce-dirty=`): clean = pin lifted (the pass never touches them, exact); dirty or unread = pin kept (random) | V |
| Time statue | 1 | `BuildTimeStatues` every arrival: statue built from the record holder, buff on that Sim (may be a played Sim) | pin kept: a clouded statue would drop the buff on a played Sim. Exact path (buff at the pass from the mark's statue type, `BuildStatue` at page-in) not built | V |
| NPC homes (household lives here) | 21 | - | lifted by `kCloudedDesimStub` (§42); the pick's `MoveOut` of a born NPC home now pages in first (also fixes story-progression move-outs of born homes) | V |
| Travel-house move-in | - | `TravelUtil.ProcessDeedsAndMoveInHousehold` / `MoveIntoUniversityHousehold` call `Lot.MoveIn(Household)` | `MoveIn(Household)` forwards to `MoveIn(household, false)`, the hooked overload: pages in. The home picker reads only the cached `Cost` field (equal) | V (resolves §45 open) |
| Other pins (not world-type) | rest | rabbit hole 11, purchasable venue 8, role giver, Vehicle, BikeRack, TubeElevator, HoloGraphicPlantObject, StereoCommunity, BuildableShell, ClothingPedestal, Crib, TimePortal | unchanged, open | - |

**Offline count** (Oasis Landing, `--atlas`, born yes + venue?): lever 3 0+1 -> lever 3b 11+2 -> lever 3b + desim 12+2. The 21
NPC homes become pinned by Vehicle / BikeRack / role giver instead (desim alone frees 1). Household Sims: the descendant households
are NPC (`IsFutureDescendantHousehold`); the player's travel household lives on the base camp / a vacation home, which the household
rules keep loaded; a born lot never holds a played household, so `MoveOut` on it never touches one.

**Open:** queue `clouded-lever3b-1205` not written (handoff `docs/handoff/lever3b-1205.md`); the harness has `travel_future`
(`TravelHandlers.cs`) so no new op is needed. Next holders by lots: Vehicle and BikeRack on NPC homes, role givers, rabbit holes.

## 47. Lever 3c: the pick record survives to the born game; spawner lots page in before a dirty pass (2026-12-05, static, built, not run)

Branch `gaps/lever3-worldtypes-1205`. Same switch `kCloudedWorldTypes` (default off). Builds `native.clouded-lever3c-1205` (row bits)
+ `ts3fixes.clouded-lever3c-1205` (`--on kCloudedBorn,kCloudedVacant,kCloudedWorldTypes,kCloudedDesimStub`). Queue
`clouded-lever3b-1205` (not armed). Ledger V-660-30, I-660-40, I-660-41.

**Bug found in lever 3b (V-660-30):** the pick record lived in the mark session's memory and was cleared at world quit, but the
mark only runs on a first-visit load with no skip list, so the born load is always a later game. At a real born arrival the pick
hook fell through to EA's loop and born residential lots read empty: they dropped out of the descendant pick. The live scan also
refused them (no record), so they paged in a second later anyway.

**Fix:** the record rides in the lot's skip-list row. Native now keeps every flag bit the managed mark passes except the two it owns
(foreign 1, refill 4); before it kept only vacant 2 and world-builder 8. Row bits (`CloudedWorldTypesCore`): `kRowCwt` 0x10 (row
written with the lever), `kRowPick` 0x20 (pick recorded), `kRowNotEmpty` 0x40, `kRowCeSpawner` 0x80, cost in bits 8..31 (above
16,777,215 = no record, lot stays refused).

| Step | Lever 3c |
|---|---|
| Mark | `CwtRow` adds the bits to each future-world row: pick record from EA's own `UpdateCachedCost` + `LotIsEmpty`, spawner bit from `Queries.GetObjects<ICauseEffectSpawner>` |
| Live scan rule 12 | reads the row (`CwtLivePickServed`), not memory |
| Descendant pick | a born lot with `kRowPick` is served from its row; a born lot without one (older mark or native) pages in first and is read live (`paged-in=` on the diag line). The picked lot pages in at `MoveOut` / `MoveIn` as before |
| Arrival pass | when `WorldStateDirty` (or unread), every born lot with `kRowCeSpawner` or without `kRowCwt` pages in before EA's body, so EA clears and repopulates live spawners (I-660-41). The born set for the per-lot replay is taken after those page-ins |
| Cause-effect spawner pin | gone (the pass page-in covers it, whatever the save's world state) |

Older native (mask 2 \| 8): rows lose the bits, so born residential lots page in at the pick, and spawner lots page in on a dirty
pass. That is exact, with no gain.

**Cost between mark and pick (I-660-40):** EA's pick (`GameStates.cs:2655`) runs before the cause-effect pass, and the only step
between the last post-world initializer and the pick works on the travel house. `UpdateCachedCost` is native lot worth, which
includes the world-start random fruit (§16) and subtracts parked non-owner vehicles. So the served cost is one vanilla sample, not
the same roll. It differs only when a lot's fruit value crosses a wealth bucket edge. Rodney decides (same call as §16 fruit).

**Time statue: pin kept, exact path chosen.** `BuildTimeStatues` runs on every arrival. It finds statues with
`Queries.GetObjects<ITimeStatue>` and buffs the record holder, who may be a played Sim.
- Paging the lot in at the pass is exact, but it frees nothing: the lot would page in at every arrival.
- The exact path is the per-object skip (branch `gaps/rh-roleskip-1205`): the statue stays loaded, the rest of the lot is born, and EA's pass sees the live statue.
- Not built here, because it depends on that branch. Oasis Landing has 1 such lot.

**Future-only pins without an owner** (static read, `CloudedCore` `sPinClasses` + H3 `kRulePin`; EA file:line in the decompiled
1.67 scripts, not in the repo):

| Class | EA world-start step | Cross-lot reader | Exact fix (designed, not built) | Now |
|---|---|---|---|---|
| `TubeElevator` | `PostWorldInit` (`TubeElevator.cs:573`) runs only when `IsNewGame` (a born load is one): `UpdateTubeElevatorsOnLot` per lot (shaft geometry + `TubePortal.AddTubeElevatorPortals`) | routing reads portals; no static list [verified] | replay `UpdateTubeElevatorsOnLot(lot)` at page-in (EA's own hand-placement call, `:614`); idempotent [inferred] | pin |
| `HoloGraphicPlantObject` | static `PostLoadFixup` destroys a plant with no parent (orphan prune) | none; partner pedestal on the same lot [verified] | add it to the H3 WHOLE rule (orphan prune, same-lot partner), which needs the pedestal to always be created with the plant [inferred] | pin |
| `StereoCommunity` | `PostWorldInit` (`StereoCommunity.cs:404`): stop timers, on/off hours from the lot's hours of operation, start timers, auto on/off | none; per-lot readers [verified]; station name from world-builder data, already replayed (flag 8) | replay the per-stereo body at page-in (idempotent: stops timers first) [verified] | pin |

All three are per-lot state with no cross-lot reader, so each is a small replay package. They stay pins until a replay is built and
passes a run. Order by lots freed: the offline scan did not split which of the 51 refused Oasis Landing lots these pins hold alone.

**Offline count** (Oasis Landing, `--lever3b --desim --atlas`, 2026-12-05): 12 born + 2 venue?, 51 no. This is unchanged from §46:
the scan already treated spawners as lifted, and the fix makes that true at a real born load.
## 60. Holders: EP worlds A (WA, Pets, Supernatural, Seasons, Twinbrook) (2026-12-05, static, small fixes built, not run)

Branch `gaps/holders-epA-1205` (from `gaps/e-classifier-1205`). Offline scan (`tools/clouded-world-scan.ts --atlas`, new game,
kCloudedVacant): China 16 born + 15 `venue?` of 54, Egypt 10+3 of 51, France 26+5 of 60, Twinbrook 18+13 of 83, Appaloosa Plains
17+2 of 69, Moonlight Falls 22+2 of 83 (unchanged by the fixes below: every lot they free still has another holder). Riverview is not
installed (§40). Out of scope here (other owners): NPC homes (§42 de-sim stub: China 13, Egypt 16, France 15, Twinbrook 30,
AP 23, MF 23), venues (§43), rabbit holes / role givers (native per-object skip, `gaps/rh-roleskip-1205`), `Vehicle`, `BikeRack`,
`Crib`, `BuildableShell` (another agent). Ledger I-660-51..56.

| World | Holder | Lots (scan) | EA behaviour while the lot is clouded | Fix | V/I | Effort |
|---|---|---|---|---|---|---|
| China, Egypt | `ObjectSpawner` (relic, plant, rock spawners) vacation pre-spawn | Egypt 9 (8 sole), China 2 (2 sole) | `ObjectSpawner.PostWorldInit` (`ObjectSpawner.cs:330`) only when `IsTravelling && IsNewGame` on a vacation world: up to `kInitialVacationRolls` `TrySpawnObject` per loaded spawner, in object order, then the spawn alarm; a born lot's spawners are not loaded, so they get no rolls and every later spawner draws other random numbers | exact: keep the spawner objects loaded on the born lot (native per-object skip) so EA's loop runs in vanilla order; the spawns sit beside the layer as kept spawns (§17 SPAWN). Today: PIN (`ObjectSpawner` key, `spawnerQuiet` false). Not exact alternative: roll at page-in (random-equal, §45, Rodney's call) | V (code), I-660-51 (order) | build item B1, ~1 h after `rh-roleskip` |
| China, Egypt, France | tomb lots (`TombRoomMarker`, rule 15 `kTombOrShell`) | China 7, Egypt 11, France 7 (holder matrix: 29 / 31 / 22 lots touched) | `TombRoomManager.PostWorldStartup` (`TombRoomManager.cs:985`): with world-builder data, markers load their data (`:116`) and every lot gets or **loses** its tomb manager by marker count (`CreateOrRemoveTombRoomManagerFromLotAsNecessary` `:1375`: a born lot counts 0); then `DeleteExtraneousDesiredOpacityEntries` (`:836`) and `FogAppropriateRooms` (`:717`) per manager; `KeystonePanel.PostWorldLoadAdventureFixup` (`KeystonePanel.cs:215`, reads the travel household's used panels); `TreasureSpawnPoint.PostWorldInit` (`:245`, new game, destroys duplicate treasure); the tomb data readers (`TombObjectData`, `TreasureComponent`, `DonatableComponent`, I-660-34) | build item B2 (per-lot tomb replay at page-in, in EA order): §27 world-builder replay (markers already `IHasWorldBuilderData`) -> create manager + `RetrieveTombRoomInfoFromTombRoomMarkers` -> opacity cleanup -> fog -> keystone reset with the travel household's list -> treasure dedupe (new game) -> the three data readers for the lot's objects. Must-pin until then: a household adventure (opportunity targets, explored rooms) reads these lots, and the `Remove` branch would drop a saved manager if a save-load ever runs with data (I-660-52) | V (code), I-660-52 | B2 ~3 h + tomb repro on a travel arrival |
| all | urnstones (graveyards, mausoleums) | Twinbrook 5, China 1, Egypt 1, AP 1 (matrix 31 touched) | dead Sims are found only through loaded urnstones (`SimDescription.Find`, §36.5.2); ghosts rise live from them | keep the urnstone objects loaded (native per-object skip, `rh-roleskip`), the rest of the lot clouds | V | with `rh-roleskip` |
| Appaloosa Plains | `HorseJump` | 2 (always with another holder) | `HorseJump.PostWorldLoadStartup` (`HorseJump.cs:1316`, new game only) links each jump to jumps on its lot whose slots meet (`CheckForConnectingJumps`, active lot if set, else `LotCurrent`) | **built**: H3 RP, replayed per lot (`CbLinkHorseJumps`, `GameStates.IsNewGame`, on `LotCurrent`) | V; I-660-53 (active lot null at world start) | done |
| Appaloosa Plains (also SV, SU, Starlight) | `BuffetTable` | 1 (with `HorseJump`, on the `kEP5_HorseRanch` venue) | `BuffetTable.PostLoadFixup` (`BuffetTable.cs:620`): per table `OnLoadFixup` (served recipes vs serving containers in its slots) | **built**: H3 RP, replayed per lot (`OnLoadFixup` on the lot's tables) | V | done |
| Appaloosa Plains | wild horses, stray pets, NPC animals: lot picks | 0 in world files | `WildHorses.FindGoodLot` (`WildHorses.cs:285`), `StrayPets` (`:189`), `NPCAnimal` (`:546`), `StrayGoToLot` (`:41`) weight or refuse a lot by its stray / wildlife gnomes (`Lot.GetObjects<IStray*Gnome>`); a born lot reads "no gnome" | **built**: classifier H6 PIN for `IStrayCatGnome` / `IStrayDogGnome` / `IStrayWildlifeGnome` (fails closed; world files hold none). The animals themselves are Sims: destination page-in (§42 `BeforeEnter`; position-placed spawns are §42 D4, open) | V | done; D4 with §42 |
| Appaloosa Plains | equestrian center, horse ranch, cat jungle, dog park | 1+2 venues | venue type and role givers | §43 (venue lever) | V | §43 |
| Moonlight Falls | lunar cycle, zombies, gnomes | 0 lot pins | `LunarCycleManager` alarms only; zombies are Sims (full moon spawns go through instantiate -> §42); `Lot.AddZombieDanceStereo` (`Lot.cs:6219`) live SPAWN; magic gnomes household lots only | none needed (Sims: §42) | V (§36.5.3) | - |
| Moonlight Falls | fairy houses, witch / werewolf lots, elixir consignment | `kEP7_WerewolfBar` 2 (venue?), 1 role giver | `FairyHouse` H4 (self-replaying); `PotionShopConsignmentRegister` WF (§41.8); werewolf bar = venue | none (WF) / §43 | V | - |
| Moonlight Falls | untagged venue type | 6 | §43.4: venue type counted from objects at `Lot.PostWorldLoad`; a born lot counts 0 | build item B3: store each lot's meta autonomy type in the mark's skip-list row (counted while the lot was loaded) and set it after EA's `PostWorldLoad` on the born load (exact: same objects, same count); then lift `kUntaggedVenue` | V (§43.4), I-660-54 | B3 ~1 h |
| Moonlight Falls | `SlidingBookcase` | 2 (flips 0) | world-start fog of unexplored hidden rooms (§41.8) | stays PIN until a `FogIfUnexplored` per-lot replay (with B2) | V | with B2 |
| Twinbrook | `SculptingStation` | 2 (flips 0) | `StartUpInits` body (§41.8) | stays PIN (per-lot replay not built) | V | 30 min |
| every world (Seasons) | festival lots (`SeasonalLotMarker`), festival lot placement | 0 in these world files | marker: H9 ENSURE + H3 `UpdateSeason` (pinned today); `InWorldSubState.PlaceLotWizardCheck` (`InWorldSubState.cs:490`) places the festival venue onto a target lot on the first live load with Seasons; a born target would get the venue while its old layer is still to page in [inferred] | build item B4: pre-hook the wizard, page in every born lot before it runs (rare, once per save); marker RP `UpdateSeason(false)` after page-in to lift the pin | V / I-660-55 | B4 ~1 h |
| every world (Seasons) | holiday lights, leaves, weather | engine per lot | `HolidayHouseLights.PostLoadInit`, `SeasonsManager.DropLeaves` (native per lot id): a born lot misses one tick (cosmetic) [inferred]; weather is global | none | I (§36.5.3) | - |
| WA | base camp, visa, tourists | - | base camp post box + trash can: H9 ENSURE (page-in re-ensures); visa and tourists live on descriptions / Sims (`Passport.OnWorldLoadFinished` `:995`) | none (Sims: §42) | V | - |

**Must-pin with reason (today):** tomb lots (B2), vacation spawner lots (B1), urnstone lots (per-object skip), `SlidingBookcase`,
`SculptingStation`, `SeasonalLotMarker` (B4). **Arrival note:** a vacation born load is always a travel arrival; the harness has no
travel step yet (§45), so B1/B2 need a travel repro before any of them is lifted (I-660-56).
Selftest `tools/selftest/cloudedcensus` +5 checks, mutations 9/9 (3 new; the stale `BakeSaleTable` anchor re-pointed to
`BarProfessional`, it was red on the base branch).

### 60.1 Built: B3 stored venue type, B2 tomb replay + guards, I-660-53 log (2026-12-05, built, not run)

Branch `gaps/holders-epA-1205` (lever 1 `gaps/lever1-venues-1205` merged first). Builds `ts3fixes.clouded-epA-1205`
(`--on kCloudedBorn,kCloudedVacant,kCloudedVenues`) and `native.clouded-epA-1205` (needed: the mark mask keeps the venue bits, flag bits 24-31 since §55).
- **B3** (`CloudedVenueType.cs`, CloudedCore api 13): with venues on, the mark counts an untagged lot with EA's own counters
  (`Lot.CountObjects<...>`, `GetSwimmingPoolCount`) and EA's `kNum*` tunables (reflection), runs `CloudedCore.CountedVenueType`
  (EA's first-match rule, own code) and stores the type in row flag bits 24-31 (§55; was 16-23) only when it equals EA's world-load answer
  (`lot.GetMetaAutonomyType`, line `venue-type mark ... equal=`); else the §43.4 pin stays. Born load: a hook on
  `Lot.UpdateCommercialMetaAutonomyType` sets the stored type on a born untagged lot (then EA's own switch adds the public meta
  object; `OnLotUpdateType` when it changed), line `venue-type set from list N lots`. Page-in: EA's count with the hook bypassed,
  line `venue-type page-in ... stored=X counted=Y equal=yes|no|none` (the queue's soft step). A list from before api 13 has no
  type: the pin rule kept those lots loaded, and an older list that birthed one is recounted as before. Self-test: 18 synthetic
  object sets against EA's rule, bit packing, 2 new mutants (13/13), native assert on the mark mask.
- **B2** (`CloudedTomb.cs`): guards on `TombRoomManager.CreateOrRemoveTombRoomManagerFromLotAsNecessary`,
  `DeleteExtraneousDesiredOpacityEntries`, `FogAppropriateRooms` skip a born lot (saved manager and opacities kept, I-660-52
  settled: `HasData` needs a loaded data object and `StartupComplete` destroys them all, so the remove branch cannot run on a
  save-load [verified]; the opacity cleanup could, now deferred). Page-in replay in EA's order: inside the §27 world-builder window
  (row flag 8) markers' `LoadWorldBuilderData`, create-or-remove, `RetrieveTombRoomInfoFromTombRoomMarkers`; after it opacity
  cleanup, fog, keystone panels against the travel household's used list copied at world start, treasure dedupe (new game).
  **The tomb pins stay** (`kTombOrShell`, TombRoomMarker / KeystonePanel / TreasureSpawnPoint classes) until a travel arrival
  repro (lever 3b, `gaps/lever3-worldtypes-1205`) runs this replay (I-660-56): no tomb lot is born yet, the guards are idle.
- **I-660-53**: lines `cloudedborn: active-lot at world-load|world-start` (new game, travelling, active lot id or null).
- **Not built:** B1 (waits on `rh-roleskip`), SlidingBookcase / SculptingStation (gap E3), the `SeasonalLotMarker` pin lift
  (RP `UpdateSeason(false)` after page-in; the marker keeps its lot loaded, so a festival lot is never born today).

### 60.2 Built: B4 EA venue placement page-in (2026-12-05, built, not run)

Static [verified, decompiled `InWorldSubState`, `PlayFlowState`, `EditTownState`, `LiveModeState`, `EditTownModel`]: EA places
a missing EP venue (Seasons festival grounds among them, `kEP8_Festival`) on two paths. **New game:** `PlayFlowState.Startup`
calls `PlaceRequiredEPVenues` first (gate `ShouldPlaceRequiredEPVenues`: new game, not travelling, not edit-in-game, no previous
sub state), before any frame of our fill runs; for each type in `EditTownModel.LotTypesToPrompt` (an EP's venue types no
in-world community lot has yet, from the bin info list; parks never count as present) it takes the world's
`AutoVenuePlacement` row (`GetPlacementDataByWorldName`: highest installed product version), bulldozes the row's target lot
(`PlaceLotContents(..., forceBulldozeSpawners: true)`) and places the venue. A born target would get the venue while its own
layer is still to page in (§60 B4 [inferred: no run yet]). **Old save:** `PlaceLotWizardCheck` (Play Flow, Edit Town, Live
Mode startup; gate: not a new game, Base or Downtown world, no previous sub state, no world move) prompts, then forced
locations go through Edit Town.

Fix (`CloudedBorn.cs` `CbEpVenueHook`, rides `kCloudedBorn`, idle when no lot is born): pre-hooks on both methods, each behind
EA's own first gate, page in the target lots first. `CloudedCore.EpVenueTargets` picks them: per venue type of this world's
rows, EA's row pick, kept unless a commercial lot of the world already has that type; parks and the EP2/EP3 types an EP5 tag
reads as (`Lot.GetOutwardFacingLotSubType`) always count as missing, so the set is a superset of EA's targets. EA's
`LotTypesToPrompt` is not read (its first read caches the answer before EA fills the export bin). EA's table is parsed and
shut down only when not loaded (a second `Parse` would double EA's rows). Any exception: every born lot pages in. Line
`cloudedborn: ep venue placement|wizard rows=R targets=T born=B`; harness verb `CloudedBornCheck venuetype` (mark / page-in
equality counts and the B4 runs). No harness step forces a festival or the wizard; B4 runs on its own at every new game.
Self-tests in `tools/selftest/cloudedcensus` (3 mutations). Queue `clouded-epA-1205` (Moonlight Falls + Twinbrook).

Offline rescan (2026-12-05, `docs/data/clouded-world-scan-1205.csv`, untagged rule off with venues on): born lots with the
venues lever, Sunset Valley 22, China 16, Egypt 10, France 26, Isla Paradiso 49, Twinbrook 18, Bridgeport 16, Appaloosa
Plains 25, Starlight Shores 16, Moonlight Falls 30, Sims University 16, Oasis Landing / future / test world 0. Untagged lots
still read "no" with venues on (13 lots: other pins hold them), so B3 adds no offline count; it lifts them live only when
the mark's equality holds.

## 48. Holders: EP worlds B (Sunset Valley, Bridgeport, Starlight Shores, Sims University, Isla Paradiso; 2026-12-05, static, small fixes built, not run)

Sources: `tools/clouded-world-scan.ts` on the installed Steam worlds (new game, kCloudedVacant on) and the holder matrix
(`gaps/holders-matrix-1205`, `docs/data/clouded-holders-matrix-1205.csv`), decompiled Steam 1.67 scripts. Split of work: `Vehicle`,
`BikeRack`, `Crib`, `BuildableShell` = another lane; rabbit hole, role giver, urnstone = the native per-object skip
(`gaps/rh-roleskip-1205`); venues and untagged venue types = lever 1 (§43); `Gangway` / `Houseboat` / unit partner = lever 2 (§44);
Oasis Landing / GPE8 = lever 3b (§45); NPC homes = the de-sim stub (§42). "lot type / venue type / object list not decoded"
(SWE7UniversityTest 19, GPE8) are scan gaps, not holders. Ledger: I-660-57..64.

| World | Holder | Lots (held after all levers) | EA behaviour while clouded | Fix | V/I | Effort |
|---|---|---|---|---|---|---|
| SV, SS | `BuffetTable` | SV 1 (NPC home), SS 2 community + 2 NPC homes | `BuffetTable.PostLoadFixup` (`BuffetTable.cs:620`) runs the public per-object `OnLoadFixup` (served recipes / serving containers) once at world start; a born table misses it | **built**: RP, `CbReplayEpB` calls `OnLoadFixup` on the paged lot's tables; lifted | V | done |
| IP, BP, SU | `StereoCommunity` | IP 2, BP 1 (+1 apartment), SU 6 (+1 apartment) | `StereoCommunity.PostWorldInit` (`:404`) restarts the on/off timers on the lot's bar hours (`Bartending.TryGetHoursOfOperation`, else 8-17) and switches by time | **built**: RP, same body per paged lot object (fields passed by ref as EA does); lifted | V | done |
| BP, SS (bars) | `BarProfessional`, `PoolBar`, `VelvetRopes` | with role givers | `PostWorldLoad` statics: cabinetry list + extenders (`BarProfessional.cs:675`), posture VFX of Sims using the bar (`PoolBar.cs:267`, none on a born lot), `OnCreationAlarmCallback` (`VelvetRopes.cs:1145`) | **built**: RP replay; the lots stay pinned as `IRoleGiver` until the per-object skip lane lifts them | V | done |
| IP | `TreasureChestEP10` | 6 residential | `StartUp` (`:388`) only adds a `kHouseholdSelected` listener; on a household switch it calls `ResetToUnopened` on every **loaded** chest (`:398`), so a clouded chest keeps `bHasBeenOpened` | **build item B1**: own `kHouseholdSelected` counter, stored per row at mark / re-cloud; at page-in, counter moved -> `ResetToUnopened` on the lot's chests. Exact if the event never fires between EA's listener add and the mark (I-660-59) | V (EA) / I (timing) | ~30 min + 1 run |
| BP, SS, SU | `Piano` (5 BP lots, 4 NPC homes), any role giver on a residential lot | 5 | `RoleManagerTask.FillRoleGiverObjects` (`RoleManagerTask.cs:295`) drops every giver whose lot is not a community lot (`!IsCommunityLot`): a residential piano never fills a role | for the per-object skip lane: role-giver pin only on community lots (exact by EA's own filter); `Piano` also carries H7 / class-list keys, drop them with it | V | ~15 min (that lane) |
| BP (+SS 1, SU 1) | apartment shell rule 16 (`TombOrShell`: `HasVirtualResidentialSlots` / `IsApartmentLot` / `TombRoomMarker`), `PublicRoomMarker`, `ElevatorInterior`, `TombRoomMarker` on apartment lots | BP 37 (31 NPC homes), SS 1, SU 1 | multi-household lots: virtual residential slots hold several households (`ApartmentManager`-style data on the lot), shell doors made by `BuildableShell.PlaceDoor` (`:599`), elevator route portals (`ElevatorInterior.PostWorldLoadFixup` `:937`), penthouse `MailboxWall` (H9), public-room markers fence hallways | **pin kept** for any apartment lot with a household slot used by the active household or unknown (household rule). Vacant / NPC-only apartment lots: **build item B2**, cloud only as a whole unit after every household on it is de-simmed (§42 `UnloadDesim`), replaying `ElevatorInterior` + `ShellWithDoor` + `HybridShellWithDoorAndRabbitHole` `PostLoadFixup` per lot; until B2 the pin stays [I-660-61] | V (EA) / I (replay sufficient) | ~2 h + 2 runs |
| BP | celebrity, paparazzi, VIP venues | 0 own lots | `CelebrityManager.PostWorldLoad` (`:710`) touches Sims only; `RolePaparazzi` picks a lot (`:402`); VIP venues are velvet-rope / bouncer role givers on community lots | Sims: §42; paparazzi pick: destination page-in (§43 H1/H8); VIP venues: role-giver lane | V | none here |
| BP | vampires, bands | 0 own lots | occult state on Sims; `BandInstrument` statics WF (§41.8) | none | V | - |
| SS | `ShowStage`, `ShowVenue`, `NPCShowManager`, SimFest, SimPort | role giver / rabbit hole lots | venues are rabbit holes (H7), gigs read `IShowFloor` at `Gig.PrepareVenueForShow`; `CreateNPCTipsPerformer` walks `AllLots`; SimPort is a Sim-only trip | rabbit hole / role giver lane; gig: page in at §43 H10 | V | none here |
| SU | dorms, Greek houses (NPC households on community lots), campus rabbit holes, social-group lots, influence, term state | 5 community NPC homes, 8 rabbit holes, 2 group lots `venue?` | dorm / Greek-house ensure (H9 `jobBoardDorms`, trash, §36.5.1) and `Mailbox.OnPostWorldLoad` dorm branch (already replayed); influence and term state live on `SimDescription` / `AcademicCareer` [I-660-62] | NPC dorm households: §42 then cloud; **a dorm with any household Sim (roommates of the active household) is that household's home: never** | V / I | §42 |
| IP | resorts, front desk, staff and guests | purchasable `kEP10_Resort` (§43 keeps it pinned) | `ResortManager.DailyUpdate` (`:2437`) walks `AllLots`, trash piles live (`:3696`); front desk H9 ensure | pin kept (lever 1); guests/staff are Sims (§42) | V | lever 1 |
| IP | diving spots, mermaids, lifeguard tower, lighthouse, hidden islands | none held by these alone | `NPCMermaidManager.Startup` alarm + lot-entry requests (Sims); `MarineLifeSpawner` data; lifeguard = role giver; lighthouse no script class; `UnchartedIslandMarker` H2 RP + discovery pick (`:422`) | discovery pick must page the lot in first (§43 H1); rest none | V / I (lighthouse) | none here |

Household-adjacent cases: an apartment or dorm lot whose virtual slots hold the active household is a household home (rule 5):
never clouded, never de-simmed. NPC co-residents of such a lot stay live (they share the lot). Only lots whose every household is
NPC and de-simmed by §42 could be clouded as a unit (B2); a partial unload (one apartment of several) is not exact, because the
shell doors, elevators and hallway markers are shared lot objects. Built (behind `[Clouded] Born`, no new switch): CloudedCore H3 RP
+ `PinLifted` for the five classes, `CloudedReplay.CbReplayEpB`, scan port, selftest checks + mutation (`cloudedcensus` 7/7), and the
stale `unknown H3 default` mutant anchor. Offline born gain (hook classifier): Isla Paradiso 32 -> 34; SU one more `venue?`.

### 48.1 Built: B1 chest counter, B2 apartment units, B08 recheck (2026-12-05, static, built, not run)

Merged into this branch first: `gaps/f-desim-stub-1205` (§42, gapf2) and `gaps/scan-decode-1205` (scan decodes every record version,
§43). Switches unchanged (no new switch; everything sits behind `[Clouded] Born`, B2 also behind `kCloudedDesimStub`, both default off).

**B1 `TreasureChestEP10`** (I-660-59 closed by design, B09). `CbChestHooks` wraps EA's private `OnHouseholdChanged` and counts each
call that passes EA's own `ActiveHousehold` test; the count resets at world load (before EA's `StartUp` adds its listener), so the
order of the listener and the mark no longer matters. The class moves from H3 PIN to RP (`PinLifted`). Page-in (`CbReplayEpB`): when
the count moved since the lot left the world (born = 0), `ResetToUnopened` on the lot's chests, log
`cloudedborn: chest-reset lot=.. chests=N sel=M base=B`; first three counts log `cloudedborn: chest-select n=..`. A born chest reloads
from the world file, so no saved counter is needed; a re-cloud must call `CbChestLeft(lot)` and keep the value in its sidecar (recloud lane).

**B2 apartment units** (I-660-61 answered, B10). Static answer (decompiled 1.67): the shell door `PostLoadFixup`s are empty, the elevator
fixup is per lot and repeatable, but a lot out at world load breaks two saved things: `UpdateVirtualResidentialSlots` (from
`Lot.PostWorldLoad`) clears the slots flag when no `PublicRoomMarker` is loaded, and `PlayFlowModel.Shutdown` ->
`FindSuitableServiceAndTownieAccomodations` then evicts the virtual residents; `AssignNPCDoors` drops every door mapping whose door is not
loaded. Built:
- `CbAptHooks`: while a lot is out (still in the native born list) `UpdateVirtualResidentialSlots` and `AssignNPCDoors` keep the saved
  data (`cloudedborn: apartment-slots kept`, first 3); `GetAssociatedNPCDoor` (virtual-home routes, a virtual resident instantiated at
  its door) pages the lot in first (`cloudedborn: pagein-for apartment door`).
- Mark: `LotFacts.ApartmentUnit` (virtual slots or EA apartment); with the stub, `Decide` skips rule 16 for a unit and the classifier
  lifts `AptUnitLifted` (TombRoomMarker, PublicRoomMarker, ElevatorInterior, BuildableShell) on unit lots only (own cache). Household
  rules 3-5 stay: the active household's building, with its NPC co-residents, never clouds. Live scan: a vacant unit refused by rule 16
  goes through `UdLive` like an NPC home. `kApiVersion` 12.
- Page-in replay (`CbReplayEpB` step `apartment`): `CacheRoomObjects<IPortalConnectionObject>`, `UpdateAllElevatorPortalsOnLot`,
  wall mailbox `MoveIn(h, true)` per virtual household, `AssignNPCDoors`; `CbFinish` already re-derives the slots flag and cached values.
  Log `cloudedborn: apartment-replay lot=.. households=N sims=M`.
- Not covered [inferred, B10]: VisitLot / Go Here / elevator interactions into a clouded unit rely on the live scan's queued-target
  page-in (rule 10, 1 s); a resident without a door gets EA's own random pick at page-in.

Selftest `cloudedcensus`: B1/B2 Decide and classifier checks, mutation `B2 apartment unit lifted without the stub` (9/9 killed).
Build `ts3fixes.clouded-epB-1205` (`--on kCloudedBorn,kCloudedVacant,kCloudedDesimStub`), queue `clouded-epB-1205` (correctness,
collect-all: BP apartment round trip + household visit, IP chest lots + household switch). Offline rescan per world: see the table below.

## 49. Root creation detector: every creator that puts an object on a clouded lot (2026-12-05, static + built, not run)

Branch `gaps/create-detector-1205` (from `gaps/e-classifier-1205`). Switch `cloudedcreatedetect` (tuning `kCloudedCreateDetect`,
default off, needs `cloudedborn` and native `[Clouded] Born=1`). Detector only: it never destroys, moves or defers an object.
Goal: an unknown creator (store content, CC, an unknown pack, native code) cannot silently put an object on a clouded lot; the
lot is paged in (fail-closed) and the `(class, creator)` pair goes to a sidecar the classifier (§41) and the world scan (§41.10)
can turn into rules.

### 49.1 Choke points and coverage
- **Managed [verified, decompiled 1.67, V-660-31]:** every script create ends in `Sims3.SimIFace.Simulator.CreateObject(ResourceKey,
  Hashtable, ObjectInitParameters)`. Its 1- and 2-argument overloads call it; its only body call is the private `ISimulator` field
  (ScriptCore's `Simulator_CreateObjectImpl`, the only native create entry in ScriptCore besides the clone below). Callers: SimIFace 1
  (the overloads), Sims3GameplaySystems 4 (the three `GlobalFunctions` create bodies, which carry `CreateObject*` /
  `CreateObjectOutOfWorld` and their 1,176 call sites, and `CASLogic`'s preview Sim), UI 1 (`BuyController`, buy-mode placement);
  0 direct calls in GameplayObjects, StoreObjects or Metadata. The second managed entry is `Sims3.SimIFace.Objects.Clone(ObjectGuid)`
  (ScriptCore `Objects_Clone`): no EA caller, CC may call it. `ThumbnailManager.CloneObject` makes thumbnail-scene objects, not
  world objects, and is left out. `LoadSaveManager.StaticCreateObjectGroup` is the object-from-record path of a layer or save load: on
  a born lot it does not run (the native skip), and on a page-in it is our own op. A mod reaching the private field by reflection is
  the one managed path not covered; the lot vector check below catches its objects.
- **Native [verified for the sites, inferred for the vector, I-660-42]:** the layer load (object-from-record) is skipped on born
  lots by `ClThunk` and runs only in our page-in. The helper creator `0x76D190` has 5 callers (V-660-11); gape2's 9 gated call
  sites defer 3 of them on born lots (§41.7). The ungated ones are `0xB229A0` (stairs) and `0xB66910` (`LotPond`, ENG, kept),
  plus any native create we never catalogued. All of them, and every managed create too, end with the object in the lot's own
  object vector (`lot +0x14/+0x18`, `CloudedNative.LotCount`), so the **lot vector check** is the root choke point for every
  creator: once a second each born lot's native count is compared with the last look. A rise with new script objects reports
  them (`path=vector`, creator unknown); a rise with none and no Sim on the lot reports `class=native-only creator=native
  path=native`; a rise explained by a Sim walking on is not reported (the must-load scan pages that lot in). No native detour of
  `0x76D190` was added: it would add a return address to the native lines, but its lot argument layout is not read yet and the
  vector check already catches its objects (next step if the run shows `native-only` lines).
- **Own ops excluded (scope flag `sCdOwn`):** `CbPageIn` (native page-in, its script init and `CbClearEnsure`), `CbRunChecks`
  (EnsureLotObjects, the §27 replay, arch twins, the wbd sweep) and the harness spawn (`CloudedBornCheck("spawn")`). Objects
  created inside the scope are remembered so the vector check skips them too.

### 49.2 Behaviour
1. Swaps (tuning-gated, `ApplyTuned`, `tuned: cloudedcreatedetect on: Simulator.CreateObject|Objects.Clone patched`): after the
   original body, while born lots exist and the call is not ours, the guid and its creator (first stack frame below the plumbing:
   `Simulator`, `Objects`, `GlobalFunctions`, `Ts3Fixes.*`; `CloudedCore.CreatorOf`) go to a pending list (cap 4096).
2. Once a frame (`CbStep`, sim thread, at most 64 pending per frame): an object in the world is judged by its `LotCurrent`
   (`CloudedCore.CreateVerdict`): on a clouded (born, not paging in) lot = hit; other lot or no lot = clear; destroyed = drop;
   not placed after 600 frames (inventory, out of world) = drop (counted). The lot id is checked against the born set (a lookup
   rebuilt when the native count changes).
3. A hit logs `clouded-create: lot=0x.. class=.. creator=.. path=managed|vector|native phase=load|play` for the first 3 per
   `(class, creator, path)`, then counts; sends each new pair once per session to native `CloudedNative.Seen`, which appends it
   to `lw\clouded\clouded-create-seen.txt` (deduplicated across sessions, 256 KB cap; never in a save); and queues the lot for a
   page-in, one per frame in the must-load section of `CbStep` (live mode, before the background fill). The created object stays
   where its creator put it, now on a loaded lot.
4. Summary `clouded-create: summary when=world-load-end|10min|quit total= keys= lots= pageins= pending= dropped= top=`.
5. Household: born lots are never household (the mark refuses them; `household-born` stays forbidden); the detector changes no
   Sim and no object, only the order lots load in. With born lots gone it does nothing but one native count per create.

### 49.3 Cost per call [inferred, I-660-43]
Off: one swapped frame per create plus one bool. On, no born lot left: plus one native call (`Count`). On with born lots: one
stack walk (`StackTrace(2)`, up to 14 frames) per create, one guid-to-object lookup and one dictionary lookup per placed object,
one native count per born lot a second. The background fill normally empties the born set within minutes of live play, so the
stack walk is limited to the load and the held-fill window. Not measured (no timing run: the switch is a diagnostic).

### 49.4 Build, tests, queue
Self-tests: cloudedcensus +20 cases (`CreateVerdict`, `VectorVerdict`, `CreatorOf`, `FirstN`, line formats), a source check of the
own-op scope and step wiring in `CloudedBorn.cs`, 4 new mutants (own op reported, Sim walk-on as native, plumbing as creator,
unplaced never dropped), all killed; the stale gape2 mutant anchor (`BakeSaleTable` moved to WF in §41.8) now uses
`BarProfessional`. Native: `ClFileLine` (ledger append shared), `ClSeenLine` + selftest. Builds `native.clouded-createdetect-1205`
and `ts3fixes.clouded-createdetect-1205` (`--on kCloudedBorn,kCloudedVacant,kCloudedCreateDetect`). Queue
`clouded-createdetect-1205` (SV, BP, IP; repros `clouded-createdetect-sv|bp|ip`: game 1 marks, game 2 loads born with the fill held,
20 min at speed 3, quit): DIAGNOSTIC, the soft gate is the three summary lines, every `clouded-create` line is data; census
`differs` after a detector page-in is expected (the object sits beside the layer) and not forbidden. NOT RUN.

## 50. No-owner pin families: Vehicle, BikeRack, Crib, BuildableShell (2026-12-05, static, built, not run)

Master holder matrix (`docs/data/clouded-holders-matrix-1205.md`, before this section): after every lever, `Vehicle` held 169 lots,
`BikeRack` 74, `Crib` 40, `BuildableShell` 28, all without an owner. Source: decompiled Steam 1.67 script DLLs (not committed).

| family | why it pins today | what EA does with it while the lot is clouded | fix | status |
|---|---|---|---|---|
| `Vehicle` (all subclasses: `CarOwnable`, `Bicycle`, `Motorcycle`, `Scooter`, `MagicBroom`, boats) | H3: `Vehicle.PostWorldLoadFixup` walks every vehicle once at world start [verified]: occupants' household map tags, `OnStartupFogSnow` (EP8), hover effect of a vehicle in use (EP11) | Not created; its parking space / rack is not either. Read from other lots only through a Sim: `Sim.GetOwnedAndUsableVehicle` (parked vehicles on `LotHome`: `ParkingSpace`, `BikeRack`, `BroomStand`; preferred vehicle by guid), `SocialTest.TestHasNewCar` / `TestHasExpensiveNewCar` / `TestBoastAboutCar` / `TestBoastAboutBicycle` (`actor.LotHome`), `Vehicle.IsOwnershipMeaningful` (`a.LotHome`) [verified]. `GetPreferredVehicle()` comparisons with a loaded vehicle answer as vanilla (the preferred one is never the loaded target when its lot is out). Headlights: `OnStartup` sets them from the clock [verified] | RP: `CbOwnablesReplay` replays the static on the lot's vehicles at page-in (EA's body, same order). A vehicle that is read from another lot keeps its lot (`CloudedCore.OwnableHold`): **resident vehicle** (a household lives on the lot: its Sims read `LotHome` from away), **owned elsewhere** (`GetOwnerLot()` is another lot), **preferred vehicle** (some Sim's preferred or reserved vehicle) | built, switch `kCloudedOwnables` |
| `BikeRack` | H3: `BikeRack.PostWorldLoadFixup` sets each slot's reserved bike from the contained bicycle [verified] | Not created; read from away only via `LotHome` (above) | RP replay (`step = "BikeRack"`); the bikes are vehicles, so a resident's rack lot stays held by the vehicle rule | built, same switch |
| `Crib` | H3: `Crib.PostWorldLoad` clears a gone stuffed-animal guid or re-parents the stuffed animal (no fade) [verified] | Not created; every reader is on the crib's own lot (`PutChildInCrib`, `InteractionQueue`, `GetObjects<ICrib>(LotCurrent)`) [verified, grep]. NPC babies live on the lot (occupied home: de-sim stub rules) | RP replay (`step = "Crib"`) | built, same switch |
| `BuildableShell` (apartments, EP6 clubs, EP9 library / union, EP11 shells) | H7 by name (no world-start static of its own; `ShellWithDoor.PostLoadFixup` is WF) | `Lot.BuildableShells` (cached `GetObjects<BuildableShell>()` per lot) is read world-wide: `DreamsAndPromisesDelegateFunctions` and `ChallengeDelegateFunctions` walk every lot's shells for household wishes, `MapTagsModel`, `Camera` (all lots), `LotManager` active-lot switch [verified, grep]. A born lot answers an empty array: a household wish would differ | **no exact rule here**: keep the shell (and its door children) loaded = native per-object keep (`gaps/rh-roleskip-1205`, planned); rule 15 (apartment) holds Bridgeport's lots anyway | pin stays, owner reassigned |

**Why the resident rule, not a page-in on demand.** A pre-hook on the readers could page the home in, but page-in is synchronous
only for the native load: script init (`ScriptProxy.PostLoad`, `OnStartup`) runs in the next simulate pass (§14.3, §14.4b), so
the reader's own call still sees no `ParkingSpace` / car [verified §14]. A home page-in when a resident becomes live (de-sim
`Instantiate` pre-hook) would precede the first read by at least a pass [inferred, timing not traced]. Not built: it pages every
NPC home whose residents go anywhere. Exact owner: native per-object keep of the vehicles plus their holders (`ParkingSpace`,
`BikeRack`, `BroomStand`), so every reader sees the real objects.

**Built** (`kCloudedOwnables`, default **off**, needs `kCloudedBorn`; household lots are never marked: rules 3-5 stay live and no
Sim is touched): `CloudedCore` H3 `Vehicle` / `BikeRack` / `Crib` now RP, lifted by `PinLifted` only with `OwnablesLift` (set by
`CbMark`); `OwnableHold` per lot; `CldVehPicksFill` (all households' preferred vehicles, live Sims' reserved vehicles); hook cache
context includes the switch; `CbOwnablesReplay` in `CloudedReplay.cs` (runs on every page-in; lots marked without the switch hold
none). Self-test `tools/selftest/cloudedcensus`: 8 new checks, mutants "ownables lifted without the switch", "resident vehicle
released", "ownables pin again" (10/10 killed; the stale "unknown H3 default" anchor fixed). Offline scan `--ownables`.

**Lots freed** (offline, `clouded-world-scan.ts --houseboats --world-types --ownables`, all levers incl. de-sim stub): born with
all levers 330 -> **368 (+38)**: Moonlight Falls +9, China +4, Isla Paradiso +4, Sunset Valley +4, Sims University +3, Starlight
Shores +3, Twinbrook +3, Appaloosa Plains +2, France +2, GPE8_Future +2, Bridgeport +1, Egypt +1, Oasis Landing 0, SWE7 0. Families
after the lever: `BikeRack` 74 -> 0, `Crib` 40 -> 0, `Vehicle` 169 -> 0 as a class pin, of which **155 lots (116 sole) stay held as
"resident vehicle"** (owner: native per-object keep), `BuildableShell` 28 unchanged. [inferred] offline: owner-elsewhere and
preferred vehicles need a live game (the world file's vehicles are taken as owned by their own lot).

**Found on the way** [verified, read]: `IceCreamTruck` picks a parking space on its destination community lot
(`mDestinationLot.GetObjects<ParkingSpace>()`); the truck is no Sim, so no destination page-in covers a born venue lot there (the
§27 `ParkingSpace` lift). Open, owner §43 venues.

Ledger candidates (not reserved, merger assigns I-660 ids): parked vehicles of a world file have no occupants (the map-tag part of
the replay is then a no-op); a resident page-in at instantiation precedes the first vehicle read.

Build `ts3fixes.clouded-veh-1205` (`--on kCloudedBorn,kCloudedVacant,kCloudedOwnables`), queue `clouded-veh-1205` (SV + BP,
collect-all), dry-run clean, **NOT ARMED**.

## 51. Skip without create: per-record skip, per-object scope, save safety (2026-12-05, static, nothing built)

Rodney 12-05: no per-object keep (§56 not armed). Rabbit holes, vehicles and shells unload with their lot; readers get answers
from records / proxies (`gaps/reader-proxy-1205`). Goal: load and unload any object at will, saves stay safe. Capstone on
TS3W 1.67 Steam.

### 51.1 Static answers

| # | claim | status |
|---|---|---|
| S1 | EA's missing-content path creates anyway. `0x939B60` reads the record head (u32 record version >= 7, u32 component count <= 0x20, one u32 hash per component folded into a mask by `0x938B10`, 1-3 u16 key indices by version 9 / 10, mapped through the layer key table), resolves the keys (`0x938910` / `0x939000` / `0x93C0E0`), tries substitutes (`0x93BD50`), then always allocates (`0x9361D0`) and runs `0x935A70`. That calls each mask bit's component reader (vtable +8) with no length. An unresolved object becomes the placeholder (`0x93A184`), destroyed in the caller tail. EA never steps over a record: the component readers are the only thing that advances the stream | [verified] |
| S2 | Layer layout (`0xC70320`, resource `0x4D1A5589`, instance = lot id, opened by `0x7D8290`): u32 layer version, key tables (`0x93C2E0`, version >= 0x10), version >= 0xD: u32 offset to a side table read by seek-and-back (`0x7D3950` / `0x7D47B0`), version >= 0xC: one u32, version >= 8: u32 S = byte size of the whole record block; tell, seek past S, read the per-component-type shared sections after the block (`0x937260`, each handler's vtable +8), seek back; u32 count; per record u64 id (`0x4DD660`) then `0x939B60`. No per-record offset or size exists; only the whole block has one (why the born whole-lot skip is exact and free) | [verified] |
| S3 | Reader: tell = stream vtable +0x24 (`0x7D8240`), seek = vtable +0x28 (`0x7D8260`), both used by EA on this stream, so a known [start, end) per record can be stepped over or re-read later | [verified] |
| S4 | Record loop: a create that returns 0 continues the loop; with the preset flag byte set it posts message `0x7E44AD3` via `0x7692C0` (missing-object report). A skip that returns 0 must clear that flag first | [verified loop; which argument pointer holds the flag: inferred] |
| S5 | The offline record-head scan (`tools/clouded-world-scan.ts`) is a heuristic: it stops at `count`, so a false head inside a payload still passes the count check, and it allows 40 components where EA caps at 32 | [verified in the script; impact inferred] |
| S6 | The lot save writer opens the same resource type (function around `0xC6F520`) and builds its key table from live objects (`0x9389D0` / `0x93C270`), so it writes live objects only. A skipped record is missing from a save | [inferred] |

### 51.2 Options and costs

| option | exact? | gain | cost |
|---|---|---|---|
| A. Whole-lot skip (born, slot +0x24 returns 1) | yes, exists | zero objects, terrain only | none: with §56 off this is already the target for every born lot, rabbit-hole lots included once the reader-proxy lane removes their pins |
| B. Per-record seek by an index taken from EA's own parse | yes (lengths measured by EA's reader on the same bytes) | object never allocated | ~2-4 h build. Each load where a record is created normally logs `start = tell - 8` and `len` in the create gate. Rows per world file carry its size, time, the block size S and a hash of the block. On a later load of the same bytes the gate seeks over a skipped id and returns 0 with the report cleared. Hash or end mismatch means no seek (create as vanilla). Uses no format knowledge, so every EP and type is covered. Needs one vanilla load per world to seed the index |
| C. Read and discard on a scratch object | yes | none: still allocates per record | rejected, it is the instantiation Rodney wants gone |
| D. Offline index from the scan | no (S5) | as B | needs every component reader ported; use only to cross-check B |

### 51.3 Per-object scope (any subset, any time)

- At load: B skips any subset of a lot's records.
- Later page-in of a subset: re-open the layer and run `0xC70320` with the gate inverted (create the wanted ids, seek over ids that are
  live or still clouded). A live id must never reach `0x939B60`: it returns before reading and desyncs the stream (§56 N4). Open: is it
  safe to re-run the layer preamble (`0x936D40`, `0x936E80`, `0x937580`, shared sections `0x937260`) on a lot that already has live
  objects?
- Unload one object: `DestroyById 0x939420` plus the managed destroy. The record can recreate it only while the object is unchanged
  since load. A changed object needs its own page (Atlas page file).
- Ids: the record restores the vanilla id through `0x9399F0` (§56 N4). Script creates draw random 64-bit ids (docs/344), so a
  skipped id is not reserved. A collision is unlikely but possible. The page-in must check `FindById 0x939560` first and seek over a
  live id.

### 51.4 Save safety

- S6: a save while records are skipped leaves them out. With the mod, the manifest + index put them back from the world file.
  Without the mod they are gone, the same as today's born lots (§4).
- Mod-free-safe options: (a) page in every skipped object before the save writer runs, re-cloud after (exact, vanilla-readable,
  costs page-in time at save); (b) a lot with nothing live writes the world file's layer bytes verbatim (the layer holds its own key
  tables, S2; the separate key table `0x05ED1226` group `0xF0B54D` must match [inferred]); (c) splice raw records into the written
  layer: needs the u16 key indices and per-layer component versions remapped, not exact without more RE. Recommended: (b) for
  fully skipped lots, (a) for mixed lots.
- Save loads: lot objects of a save also have script state in the one world script stream (docs/344 L3, `0x950280`). Skipping a record
  on a save load orphans that state: the binding drains skip missing ids (§56 N5), and the next save loses it. B stays world-file
  loads only (as the born skip is today) until the script half has its own skip.

Ledger: V-660-32..28, I-660-44..46. Handoff `docs/handoff/skip-nocreate-1205.md`.


## 52. Reader proxy: readers outside a clouded lot without its objects (2026-12-05, static, core built, live rules not built)

Goal (Rodney 2026-12-05): a clouded lot leaves only terrain; no kept objects. The readers outside the lot must get the vanilla
answer from a lot record, a non-object proxy, or a page-in that finishes before the reader. Branch `gaps/reader-proxy-1205`
(on gap E + `holders-veh`, `rh-roleskip`, `f-desim-stub`). Source: decompiled Steam 1.67 script DLLs (not committed).

### 52.1 Reader table

| family | readers outside the lot (needs; when) | record / proxy exact? | exact source chosen | status |
|---|---|---|---|---|
| rabbit holes | `Career.Locations` is filled only by `RabbitHole.OnLoad` -> `CareerLocation.OnLoadFixup` [verified]; `Career.OnLoadFixup` binds the Sim's job by owner object id, else the first location, else fails, and `CareerManager.OnLoadFixup` then drops the job (school: `AssignSchool`, same) [verified]; `GetRabbitHolesOfType` / closest / random, job lists (`ShowRandomJobs`, story-progression `GetJob`, `IsEligible`), `CareerSelectionModel`, carpool scheduling at startup (`ScheduleCarpool` dereferences the bound location) [verified]; carpool departure = work start - 1 h - travel; go-to-work push targets the rabbit hole object [verified]; destroying a rabbit hole runs `RepairLocation` (Sim moved or quits) [verified] | no: the location object must exist at world load, and a proxy is not a `RabbitHole` for the object queries | early page-in is exact only with a load-time hook: hold `CareerManager.OnLoadFixup`'s drop for jobs whose location lot is proxy-born, page the lot in before the first reader (job lists, carpool at work - 3 h, any interaction), then rerun `Career.OnLoadFixup` (rebinds by id, clears old alarms first [verified]). Re-cloud of such a lot must never run `RabbitHole.Dispose` while a Sim works there | **not built** (keep §56 stays the only working path) |
| role givers | `FillRoleGiverObjects` (object query on `IRoleGiver`, community lot, inside the window) runs every >= 120 sim-min, not 30 (§56.1 M4 corrected [verified]); `Role.CreateRole` -> `StartRole` pushes on the giver; daily start alarm needs the giver; `Role.OnLoadFixUp` removes a role whose giver is missing [verified] | no: `IRoleGiver` extends the engine object interfaces; the query returns engine objects only [inferred] | early page-in: per lot the earliest window start (`IRoleGiverExtended.GetRoleTimes`, else `RoleData.StartTime`), page in by start - lead (lead >= one page-in + one simulate pass), and before any fill pass inside the window; keep in until the last window end. A new game has no saved roles, so `OnLoadFixUp` is moot on the born load [inferred] | core rule built (`Due`), live wiring **not built** |
| resident vehicles (NPC homes) | `GetOwnedAndUsableVehicle` (returns the real vehicle; drives it), `SimRoutingComponent.SetRouteOptions` reads it on **every route** (EP8 `CarUFO`), socials `TestHasNewCar` / `TestHasExpensiveNewCar` / boasts (`mOwnerLot == actor.LotHome`), `IsOwnershipMeaningful` [verified]. Every reader is a live Sim whose `LotHome` is the lot | socials only (owner lot, `TimeOfPurchase`, `Value`); driving needs the object | early page-in at the Sim's instantiation: every `SimDescription.Instantiate` overload ends in one create, and `Sim.OnStartup` registers `SimUpdate`, so the Sim's first own route runs in a later pass [verified]; the page-in started in the pre-hook queues script init before that [inferred, order inside the pass not traced]. Page-in keeps world-file ids (preferred-vehicle guid stays valid) and loads from the stream (no `OnCreation`, `TimeOfPurchase` kept) [inferred, to check live]. Owner-elsewhere and preferred vehicles stay pinned (`OwnableHold`) | core rule built, hook **not built** |
| `BuildableShell` | penthouse wish/challenge checks (`[0].Tuning.kIsPenthouse`, `Length`), `GameplayMovingModel`, `Camera.GetClosestVisibleLot` (`Length == 0`), `Household.RemoveGreetedLotForHousehold` (min `Level`), `MapTagsModel` (shell id); routing into the lot = destination page-in [verified] | yes from a record `{count, [0] penthouse, min level}` if `GetObjects` order of `[0]` is kept [inferred]; map tag needs the id | record (mark time) + per-reader pre-hooks | **not built** |
| time statue (Oasis Landing, §47) | `CauseEffectService.BuildTimeStatues` (from `Terrain`) builds from the statue objects; `TimeStatueRecordData.GetStatueLotObjectGuid` (UI) [verified, coordinator note: its buff can reach a played Sim] | lot guid from a record `{type, lot}`; the build needs the object | page in ahead of the build pass, or replay `BuildStatue` at page-in | **not built** |
| urnstone | `FindGhostsGrave`, `SimDescription.Find`, unique-id checks, homeless descs from urns, genealogy, haunting [verified] | no: the dead Sim's `SimDescription` lives only in the urn | stays pinned | by design |
| TreasureChestEP10, TraitChip | writers (`OnHouseholdChanged` resets loaded chests; `NukeZombieTraitChips` destroys ownerless chips) [verified] | record of "reset pending" / chip owner, replayed at page-in [inferred] | replay | **not built** |
| Wildflower | `CanSpawnWildflowers` counts uncollected flowers world-wide against `kMaxWildflowersInWorld` [verified] | record of the per-lot uncollected count (+ lifespan, winter expiry) [inferred] | record + reader hook | **not built** |

Small replays designed in §47 (not built here): `TubeElevator`, `HoloGraphicPlantObject`, `StereoCommunity` (safe to run twice).

### 52.2 Built

- `CloudedReaderProxyCore` (in `CloudedCore.cs`, api 13): `Served` / `ProxyLot` (served pins: rabbit hole, role giver, resident
  vehicle, BuildableShell; owner-elsewhere / preferred vehicles, urnstones and every other pin stay), `kFlagProxy = 32`, window
  rules `MinutesUntil` / `InWindow` (over midnight) / `Due(now, start, end, lead)`.
- Native `clouded.cpp`: `CL_PROXY = 32` kept by the mark (row flag), native selftest updated.
- `tools/clouded-world-scan.ts --reader-proxy`: columns `would_born_proxy`, `reason_proxy`, line `PROXY`; venues lever assumed on.
- Self-test `tools/selftest/cloudedcensus`: 7 new checks, 4 new mutants (21/21 killed).
- No switch, no build, no queue yet: `kCloudedReaderProxy` must ship with the live rules, never with the classifier alone (a
  rabbit-hole lot born without the load-time job hold drops household careers).

### 52.3 Lots freed (offline, `--houseboats --world-types --ownables --reader-proxy`, upper bound)

Against venues lever + hook pins: **+63 lots** with zero kept objects (50 rabbit hole, 7 role giver, 3 both, 3 BuildableShell;
plus 37 venue-lever lots that need no proxy). Per world (all gains incl. venue lever): Isla Paradiso +20, Starlight Shores +20,
Moonlight Falls +18, Appaloosa Plains +16, Bridgeport +14, Sims University +11, Oasis Landing +1. SV, Twinbrook, China, Egypt,
France: 0 (venue type not in that record version). Resident-vehicle lots need the de-sim stub (occupied homes), not in this scan.

### 52.4 Ledger candidates (ids at merge)
Rabbit-hole missing at load drops the job (`CareerManager.OnLoadFixup`) [V]; `RabbitHole.Dispose` runs `RepairLocation` [V];
role fill pass >= 120 sim-min [V]; `SetRouteOptions` reads home vehicles on every route (EP8) [V]; born page-in keeps world-file
object ids and skips `OnCreation` [I]; instantiate pre-hook page-in init runs before the new Sim's first route [I].

### 52.5 Live rules built (2026-12-05, second pass; static, not run)

Switches (ts3fixes, both default off): `kCloudedReaderProxy` (needs `kCloudedBorn`; vehicles also `kCloudedOwnables` +
`kCloudedDesimStub`) and `kCloudedRabbitHoleHold` (rabbit holes; ships off pending Rodney). Code: `CloudedProxy.cs`, the mark in
`CloudedBorn.cs` `CbMark`, the scan in `CbScan`, the instantiate pre-hooks in `UnloadDesim.cs`.

- **Mark:** a lot pinned only by served pins gets a row record instead of kept objects: flag 32 + family bits (64 rabbit hole,
  128 role giver, 256 resident vehicle) + one daily role window (quarter hours, start bits 9-15, end 16-22; §55). Native keeps bits 6..31 as is
  (`CL_PROXY_REC`, native selftest case). A family whose rule is off or not exact keeps the pin: rabbit holes without the hold
  switch, vehicles without the de-sim stub or with a non-resident reader (owner lot elsewhere, a Sim living elsewhere prefers
  or reserves it: checked per vehicle because `OwnableHold` names a resident lot first), role givers whose windows cover the
  whole day, BuildableShell (not built). The live rules read the row, not the switches.
- **Role givers:** EA's `RoleManagerTask` loop fills, then sleeps 4 x 30 sim-min (each runs only the active-role update), so
  the fill pass runs every >= 120 sim-min [verified]; `VelvetRopes` and `Bartending` set `RoleManager.sForceSimulate` and force
  a pass at any time [verified]; the pass asks `IsValidTimeForRoleGiver` (`GetRoleTimes`, else every `RoleData` window)
  [verified]. Rule: the lot is must-load from window start - 150 sim-min to window end (a cover of every giver's windows, start
  rounded down, end rounded up + 15 min), so any pass, also a forced one, inside a window finds the giver. The fill period does
  not enter the rule. `GetRoleTimes` read at mark time equals the live value [inferred: no giver class was checked for
  state-dependent times].
- **Resident vehicles:** `CbProxyHome` runs first in all three `SimDescription.Instantiate` pre-hooks (any scope): the home
  pages in before the Sim exists. `Sim.OnStartup` registers `SimUpdate` with `Simulator.AddObject` [verified], so the Sim's own
  first route (which reads the home vehicles through `SetRouteOptions`) runs in a later simulator pass; the page-in loads the
  objects synchronously and their script init runs before or in that pass [inferred, order inside the pass not traced: the queue
  logs `why=proxy home` first]. A resident already in the world at a scan makes the home must-load (`resident instantiated`).
- **Rabbit holes (`kCloudedRabbitHoleHold`):** pre-hook on `CareerManager.OnLoadFixup` (one hook covers its three vanilla
  callers: `SimDescription` fixup, `Household` import, `Sim` startup [verified]). While a born proxy row with rabbit holes is out,
  a job or school whose `mCareerLocOwnerGuid` names no object in the world is taken out of the manager before EA's body and kept
  aside (EA would bind it to `Locations[0]` or drop it [verified]); the manager has no job until the rebind, so no reader sees a
  half-fixed career. Every rabbit-hole row is must-load from live start (job lists, pushes and map picks that read rabbit holes
  are unbounded, so no later trigger is exact). Once no rabbit-hole row is out and every page-in finished its replay, the job goes
  back and EA's `CareerManager.OnLoadFixup` reruns: `Career.OnLoadFixup` binds by owner id (the paged-in `RabbitHole.OnLoad`
  ran `CareerLocation.OnLoadFixup` [verified]), clears and sets the work alarms [verified]. Household result = vanilla: the same
  fixup on the same objects; vanilla never drops the job because the building exists there [verified, static]. Ceiling 5 min
  real: rebind anyway (EA's own no-building result) with `ceiling` in the line. Lines: `rabbit-hole hold sim=`, `rabbit-hole
  rebind jobs=N bound=N dropped=N`. Open [inferred]: `CbLive` answers during world load (the hook resets the cache), and the
  born rows are set before the first career fixup; a held Sim's celebrity state is computed without the job until the rebind.
- **Harness:** `CloudedBornCheck("careers-base")` stores every Sim's job/school/level/bound rabbit hole in the first-visit game
  (every lot loaded = the vanilla control), `"careers"` compares the born game against it.
- **Not built:** BuildableShell record + reader hooks (penthouse checks, camera, greeted lot, map tags need the shell id), time
  statue page-in / replay, TreasureChestEP10 / TraitChip / Wildflower records, `TubeElevator` / `HoloGraphicPlantObject` /
  `StereoCommunity` replays (handoff).
- **Offline rescan** (`--houseboats --world-types --ownables --reader-proxy --atlas <boundless-atlas>`, BuildableShell no longer
  served, role windows not checked offline, upper bound): +104 lots against the hook pins (venue lever + proxy): IP +20, MF +20,
  SS +19, AP +18, BP +14, SU +12, OL +1; SV, TB, China, Egypt, France 0.
- **Queue** `clouded-proxy-1205.json` (NOT ARMED, correctness, SV + BP): careers equal after the rebind (`differs 0 missing 0
  held 0`), BP proxy lots marked, rabbit-hole rebind `dropped=0`, a household Sim to work, BP art gallery (role giver, born under
  the proxy) visit, round trip equal; `scriptErrorsMax: 0`.

Ledger candidates (ids at merge): role fill pass >= 120 sim-min plus forced passes [V]; `SetRouteOptions` vehicle read happens in a
later pass than the instantiate pre-hook [I]; mark-time `GetRoleTimes` equals live [I]; `CareerManager.OnLoadFixup` has three
vanilla callers and tolerates reruns [V].

## 53. Save safety for lots that are out (born, vacant, NPC homes with de-sim, re-clouded): matrix (2026-12-05, static, built, not run)

Scope change (Rodney 2026-12-05): no per-object keep; a lot is out whole (vehicles, parking, shells included). Branch
`gaps/savesafe-1205` (e-classifier + f-desim-stub + holders-veh). Re-cloud code is not in this tree (`feature/recloud-1204`);
its rows come from §38 R5.

| # | Case | Today | Status | Evidence / fix |
|---|---|---|---|---|
| S1 | Save while lots are out, reload **with** the mod | lots saved empty (or pond / spawn only), manifest sidecar names them, reload pages them in from the world file | **ok** [verified: code + rerun12 6/6 equal, §20] | `ClManifestRow` / `ClReloadTakes`; queue `clouded-savesafe-1205` repeats it with all levers on |
| S2 | Reload an **older** save of the same game (Save As slots, backups) | manifests were pruned to the newest 5 per game: the 6th-oldest save found "no usable manifest" and its lots stayed empty for good (and the next save wrote them empty without a manifest) | **bug, fixed** [verified: code] | `ClPrune` removed: manifests are never pruned (a few KB each); exact-tick lookup finds each save's own |
| S3 | Save **mid page-in** (between the native page-in and the next passes: arch twins dropped, world-start replay, world-builder data sweep, kept-spawn settle) | the lot left the set at page-in, so the save wrote it full **with** whatever the pending check had not yet removed (stairs / pool twins §31, world-builder data objects §41.11); the reload never cleaned them (not in the manifest) | **fixed, not run** [inferred: code order in `CbRunChecks`; fix verified by selftest only] | `CbSaveFlush` on EA's static `LoadSaveManager.SaveGame` / `SaveTravel` (every save path passes one, no yield between it and the write, docs/353 §1): a normal save waits up to 180 frames (`kSaveDrainFrames`) for the pending checks, CbStep starts no page-in meanwhile; leftovers (travel saves: CbStep stands still while travelling; the ceiling) get `CbDropArchTwins` + `CbWorldStartReplay` + the data-object sweep at once. Open [inferred]: whether a `Destroy()` made in the forced path is out of the lot vector before the write (the drain path waits for the normal check, so it is not affected). Harness: `pageinsave` freezes the check until the save starts, `savedups` after the reload; queue `clouded-savesafe2-1205` |
| S4 | Load **without the mod** a save made while lots are out | EA's lot writer writes only the objects in the lot's own vector (§53.1 W1, verified): the lots load empty (community venues, vacant houses, NPC homes with de-sim, vehicles, shells). Loss stays while the mod is off | **hard FAIL by design today**; verbatim world-file bytes are **not exact** (§53.1) | Recovery [inferred, code]: reinstall the mod and load the same save (exact manifest), or a later mod-off save of the same game (nearest earlier manifest, `ClUse`). Fix options and effort: §53.2. Rodney decides whether mod-off safety is required. Harness: no mod-off load step yet (two jobs sharing a save) |
| S5 | Save after the fill finished (no lot out) | `.sims3` holds every lot; a 0-lot manifest | **ok, mod-off safe** [verified: code] | uninstall procedure today: load, wait until `left 0`, save, then remove the mod |
| S6 | Save mid fill (some in, some out) | in lots full, out lots S1 | ok [verified: rerun12] | same as S1/S4 |
| S7 | Re-clouded lots (page files) | `RecloudSavePageIn` yields before EA's save flag; a queued re-cloud can run in the yield, a check finishing in it throws; `ClPrunePages` could drop a page an older save needs | **bugs, not here** [§38 R5] | re-cloud lane; S2's rule (never prune) must extend to page files |
| S8 | Food / ice-cream truck parks on an out community lot | `OneShotRouteToLot` reads `mDestinationLot.GetObjects<(Wide)ParkingSpace>()` after the drive; no Sim page-in covers it | **fixed** [verified read; timing inferred] | `CbTruckHook` on `FoodTruckBase` + `IceCreamTruck` override pages the destination in at route start (the drive yields many passes before the read) |

**Verdict:** saves are safe with the mod (S1, S2 fixed, S6); not safe for a mod-off load while lots are out (S4). S3 is fixed (not run). Builds `native.clouded-savesafe2-1205` (S2 never-prune, first native build of it; native selftest ok with the shared SrRetry load fix 69a74393e) + `ts3fixes.clouded-savesafe2-1205` (`--on kCloudedBorn,kCloudedVacant,kCloudedOwnables,kCloudedDesimStub`, read back True in builds.json), queue `clouded-savesafe2-1205` (SV + BP, save right after a forced page-in, reload, no twins), NOT ARMED. The first build `ts3fixes.clouded-savesafe-1205` and its queue are superseded.

### 53.1 S4: EA's lot object writer (static, TS3W 1.67 Steam, headless Ghidra on game-copy)

Known before: `0xC6F520`, `0xAB49C0`, `0x939220` in docs/25 §1 e, docs/26 §1.2 / §7.1, docs/344 §4. New rows here; ledger rows not
written (no reservation in this lane): W1-W4 go to docs/51 as V, W5-W6 as I at merge.

| # | claim | status |
|---|---|---|
| W1 | `0xC6F520` (lot vtable +0x28) writes the records from the lot's own object vector `lot+0x14..+0x18`, never a world object manager walk; the key tables (`0x2DC343F`, `0x736884F1`) come from the same vector when `lot+0x9D` is set; a failed record rolls the managed writer back. So a record never created (born skip) never reaches the save | [verified] |
| W2 | One resource per lot: type `0x4D1A5589`, group 0, instance = lot id (`lot+0x48/0x4C`), opened by `0x7D8290(key, 1)`, closed by `0x7D7840`. A lot with 0 objects is still written (header, count 0, shared sections). Called from `0xAB49C0`, which first writes `0xB125533A` (`0xC6DA40`) and runs only when `lot+0xC`, `lot+0x2D0` and the context are set | [verified] |
| W3 | The version written is always 0x14. Order: version, two key tables (`0x93BFC0`), a 16-byte lot transform (vtable +0x64), a float (+0x68), placeholders, side-table begin (`0x7D3D10`), preamble (`0x936E80(0x14)`, `0x936D40`, `0x936E40`), the lot's script object group index (`SaveObjectGroup`, -1 when `lot+0x75` is clear), placeholders, per object u64 id + `0x939220`, shared sections (`0x937450`: tag 0x101, u16 type count, per type mask + back-patched length + handler vtable +0x1C), side table (`0x7D44E0`) with back-patched offset / size. Corrects §51 S2: version > 0x11 also carries the transform + float (the reader re-transforms objects when they differ from the live lot); version >= 0xD has two u32s (side-table offset and size); the >= 0xC u32 is the script group index | [verified]; which placeholder is S and which is the count: [inferred] |
| W4 | Script component per object: writer `0x94F280` writes component version 6, a blob, a byte, then the save-wide script index + stack index (`0x94EEA0`), or -1 / -1 with no proxy. Reader `0x950280`: index >= 0 binds to the save's script stream (OBJS `0x06B981ED`, `0x94FCE0`); index < 0 with a blob queues a fresh logic object (`0x9501B0`), managed `ScriptProxy.CreateLogic` -> `SetLogic(postLoad: false)` -> `GameObject.Init(false)` -> `OnStartup()`. That fresh path runs on a save load too | [verified] |
| W5 | World-file records carry script index -1 (a world file has no save-wide stream) | [inferred] |
| W6 | The separate key table `0x05ED1226` group `0xF0B54D` and the world-file layer's own version / group index were not read (need world-file bytes) | open |

**Verdict: verbatim world-file bytes as the save's layer are not exact.** A mod-off load of such a save would give the lot its
objects as a fresh first load inside a save load: (a) every object gets new logic with `OnStartup`, no saved script state (on a born
lot nothing else ever referenced them, so (a) matches what our page-in makes, but (b)-(d) do not); (b) the lot's script group index is
the world file's, not the save's [inferred]; (c) the layer version / header differ (world-file version vs 0x14) [verified reader
behaviour]; (d) shared-section script data is read in world mode, not save mode (`0x94F640`, flag +0x42) [inferred]; (e) EA's
world-start fixups (§27: the ones our `CbWorldStartReplay` replays) never run for them on a save load, so the lot differs from a
vanilla first visit exactly where our replay exists [verified: the replay list, §27]. Result: objects present, close to vanilla, not
byte-for-byte what a vanilla save of that lot holds.

### 53.2 S4 fix options (not built; Rodney decides whether mod-off safety is required)

| option | exact? | cost at save | build effort |
|---|---|---|---|
| **A. Page every out lot in before the save, re-cloud after** (S3's flush already waits for checks) | yes: the save holds what a vanilla game holds (the page-in is the census-equal path) | all out lots' page-in time on every save (not measured; §50 counts 368 born lots with all levers); re-cloud needs the re-cloud lane (`feature/recloud-1204`) | ~1-2 h on top of S3 + re-cloud; only as an opt-in "mod-off safe save" switch (default off), or a one-shot "prepare for uninstall" op |
| **B. Write world-file layer bytes for fully-out lots** (`0x7D8290` / stream +0x38 / `0x7D7840` after EA's writer, or replace lot vtable +0x28 for listed lots) | no (§53.1 a-e) | none | ~3-4 h + RE of W6; needs (b)-(d) patched in the bytes (group index -1, version kept, mode) and still lacks the world-start fixups (e) |
| **C. Today's procedure** (load with the mod, wait for `left 0`, save, then remove the mod: S5) | yes | none | 0 h; document in the player notes |

Recommendation: C now (documented), A as an opt-in "save fully" op if Rodney wants mod-off safety for every save; B is rejected
(not exact). A mod-off harness job (two jobs sharing a save) is needed for A either way.


## 54. Gap G9: objects' own sim time on born and re-clouded lots (catch-up at page-in) (2026-12-05, static + built, not run)

Goal (Rodney): load and unload every object at will with saves safe, as the base for streaming. A born lot's objects are made
from the world file at page-in; vanilla made the same objects at the world load and let them run their own timers since. G9 =
everything those timers did in between. Switch `kCloudedCatchUp` (shortcut `cloudedcatchup`, default off, needs `cloudedborn`),
code `CloudedCatchUp.cs`, pure scheduler `CloudedCore.CatchUpRun` / `CatchUpFirst`.

### 54.1 Catalogue: per-object time mechanisms on lot objects (script decompile, method names only)

How EA runs them [verified]: `GameObject.AddAlarm*` puts an object's alarm on its lot's own `AlarmManager` (a Sim's, or an object
without a lot, on `AlarmManager.Global`); `Lot.Simulate` runs that manager outside the `ShouldSimulate` gate, so alarms fire on
lots without Sims. `AddAlarmDay` (every day) is `AddAlarmRepeating(hours to that hour, 1 day)`: its phase is the clock's, not the
call's. A late repeating alarm fires once and skips the missed repeats. No object owns its own RNG stream: `RandomUtil` and
`RandomGen` are the global `SimIFace.RandomGen` (only `Pregnancy` seeds a `Random`). No lot object ticks through
`ISimulationObject` / `Simulator.AddObject` for its own state (only household `SharedFridgeInventory` and `TreeOfProsperity`).

| mechanism | classes (examples) | EA entry | after dt, no Sim | draws | catch-up (§54.2) |
|---|---|---|---|---|---|
| plant growth, daily | `Plant`, `HarvestPlant`, `MoneyTree`, `OmniPlant` | `OnCreation`: `AddAlarmDay(5:00 + up to 15 min, EvaluatePlantGrowth)` | on every lot that is not the active household's home or owned property `PlantHelper.IsLotAutoPlantGrow` -> private `AutoGrow`: alive, no weeds, no fertilizer, water 50, then p = 0.5 one stage up (at Harvest: `DeleteHarvestables`). A born lot is always auto-grow: no wilting, no death [verified] | global | replayed (EA's `EvaluatePlantGrowth`, dormancy from today's season) |
| fruit | `HarvestPlant` | `PostGrowthEvaluation` -> `CreateHarvestables` (Gaussian yield, random slots, timeout `HarvestStateDurationMin..Max` days) -> `DeleteHarvestables` -> fade -> `DeleteHarvestablesEnd` | fruit appears, rots away, plant back to Mature; auto-grow lots never go barren [verified] | global | replayed (both one-shots) |
| prepared food spoil | `PreparedFood`, `ServingContainer`, `Cake`, `PizzaBox` | `AddSpoilageAlarm` -> `ForceSpoil` re-arms every 8 h (`kBaseTimeToNextFoodSpoilageStage`) until Horrifying | quality steps, smell broadcaster, VFX [verified] | none | replayed (deterministic) |
| raw ingredients | `Ingredient` | none | never spoil (`IsFresh` never reset) [verified] | - | nothing to do |
| fridge food | `SharedFridgeInventory` (household) | spoil multiplier on the food's alarm | household inventories only; community lots have none and the nightly cleanup empties non-home fridges [verified] | - | nothing on a born lot |
| ageing / decay | `TrashPile` (fresh -> old -> ancient), `HarvestableShreds`, `CarvedPumpkin` (rot, light out), `MeltedHeap`, `Wildflower` (lifespan) | one-shot / repeating alarms | look and smell change, object fades or is destroyed [verified] | `Wildflower` jitter global | replayed |
| honey, nectar | `BeekeepingBox.ProduceHoney` (repeating), `NectarRack.GenerateDailyBottles` (daily) | alarms | stock grows / daily bottles [verified] | wax chance global | replayed |
| object spawners | `ObjectSpawner` (seeds, insects, rocks / gems / metals, shells, sea life, minor pets, dig sites), `FishingSpot` | `OnStartup` -> `TriggerSpawn` / `DeleteOldestUntakenObject` (NeverPersisted); fishing spot daily activate / deplete | spawns up to capacity, oldest untaken item deleted [verified] | global | NOT replayed: spawns are the §16 random / §17 kept content of the census; open |
| fish tank / bowl | `FishTank`, `FishBowlBase` | `OnIncreaseDirtiness`, `OnFilthyFishShouldDie`, `OnHungryFishShouldDie`, woohoo / prey, `KillFish` | dirt, deaths, breeding [verified alarms] | global (Gaussian intervals) | NOT replayed (callbacks not read in full); open |
| coop, pet feeder | `ChickenCoopClassic` (`AddEggs`, `OnEggGoesPutrid`, `RemoveChicks`), `PetFeedingStation.AutoFeedAlarmCallback` | alarms | eggs, bowl refill [verified alarms] | not read | NOT replayed; open |
| fire, candles, fireplaces | `Fire`, `Fireplace`, `FirePit`, `BonFire`, `Candle` | spread / going out alarms | only after a Sim lights them; `Candle` has no alarm [verified] | global | nothing on a born lot [inferred] |
| dirt, breakage | `CleanableComponent`, `RepairableComponent` | use only (`DirtyInc`, `BreakObject`) | nothing over time [verified] | - | nothing to do |
| puddles, burnt tiles | lot `PuddleManager`, `FireManager` | evaporate / spread / remove | on the lot record, ran while born (§43.6 G6) | - | nothing to do |
| shop registers | `ConsignmentRegister`, `BotShopRegister`, `RelicStoreRegister`, `BakeSaleTable`, `ShoppingPedestal` | daily / magic-hour alarms | stock rotation; payouts are the active household's [verified alarms] | not read | NOT replayed; open |
| cosmetic | lights, gnomes, TV, VFX, car headlights | visual callbacks | no saved state | - | nothing to do |
| lot-wide: daily cleanup | `LotManager.CleanUpLotsAndInventories` (3:00) | `Lot.MagicallyCleanUp` | §43.6 G6 `CbCleanupReplay` | - | done (§43.6) |
| lot-wide: neighbour chores | `Lot` `CheckMail`, `EmptyTrash`, `GardenOutside` | push Sims on the lot | none without Sims [verified] | - | nothing to do |
| lot-wide: bills / mail, newspaper, value change | `Mailbox` / `Bill` (`CreateRegularBillForHousehold`), `NewspaperDeliverySituation`, `GameObject.AppreciationDepreciationCallback` | global alarms / service Sims | active household only (newspaper: households [inferred]) | - | nothing on a born lot (household lots never cloud) |

### 54.2 What vanilla gives after dt, and the catch-up (built)

Virtual time: 0 = the moment the lot was born (this session's mark, a new game's load, else a save's day 0 after 3:00, as
§43.6), dt = now. At page-in (`CbFinish`, after the census line and the day replay) `CxCatchUp` reads the lot's `AlarmManager`
timers (private `mTimers`, by reflection) and replays the allowed ones in fire order, exactly as `AlarmManager.Simulate` would
have on a loaded lot: a one-shot is removed before its callback, an alarm a callback adds counts from that virtual fire (fruit
timeout, fade end, the next spoil step), an alarm a callback removes drops out. Afterwards each surviving allowed alarm is moved
(`UpdateAlarmTime`) to vanilla's next fire. A whole-day repeat keeps its hour of day; every other alarm counts from when it was set
(a page-in alarm stands for the one vanilla set at the world load). Allowed = object-only callbacks read in the decompile:
`Plant.EvaluatePlantGrowth`, `HarvestPlant.DeleteHarvestables` / `DeleteHarvestablesEnd`, `PreparedFood.ForceSpoil` /
`FoodSpoilageAlarmHandler`, `TrashPile` fresh -> old -> ancient, `HarvestableShreds` decay, `CarvedPumpkin` rot / light out,
`MeltedHeap.Melt`, `Wildflower` lifespans, `BeekeepingBox.ProduceHoney`, `NectarRack.GenerateDailyBottles`. Yielding alarms,
Sim-owned alarms and every other callback are never fired or moved. Cap 2000 fires per lot (logged `capped`).

Deterministic (spoil, ageing, lifespans without jitter): equal to vanilla. Random (plant stage, fruit yield and timeout, honey
wax, wildflower jitter): the draws are EA's own calls from the global stream, so each result is from EA's distribution with the
right number of draws, but not vanilla's exact sequence (vanilla's sequence depends on every other draw in the world; there is no
per-object stream to replay). A household Sim visiting the lot sees a plausible garden. Plant dormancy is read from today's season
for every replayed day [inferred, I-660-76].

Log: `clouded-catchup: lot=0x... mechanisms=Plant.EvaluatePlantGrowth:6,... dt=52.0h fires=N moved=M plants=P
plants-without-alarm=Q [capped] [threw=T]`; `unknown-scope` / `household` lines fire nothing. `plants-without-alarm` > 0 would mean
the page-in made plants without `OnCreation` (their daily alarm is only added there; I-660-75).

### 54.3 Re-cloud (design, not built here: the re-cloud lane is `feature/recloud-1204`)

A re-clouded lot comes back from its page-out state, not the world file. Capture at page-out, per object: the allowed alarms'
time left (handle -> callback name, left, period) plus the state the callbacks read (plant `GrowthState`, alive, fruit in slots;
food quality step; trash pile age; ageing objects' stage). Page-in restores the state, re-arms the alarms with the captured time
left, then calls `CxCatchUp(lot, id, t0 = page-out clock)`: the same replay runs from the page-out moment. Sidecar only (no mod data
in saves). Until then a re-cloud page-in replays from the born clock.

### 54.4 Open

Fish tanks, coops, pet feeders, shop registers, fishing spots and the GalleryShop sale: once catch-up per lot-local alarm
behind `kCloudedAlarmPark` (docs/376 §11.7, GC-9, 2026-12-05); out-reaching ones (register payouts, pet feeders) keep their lot.
Earlier note: spawners (census interplay §16 / §17), fish tanks, coops and pet feeders, shop registers and fishing spots: catalogued, not
replayed. Harness: queue `clouded-catchup-1205.json` (§54.5). Build `ts3fixes.clouded-catchup-1205`.

### 54.5 Queue

`clouded-catchup-1205.json`, SV, collect-all (NOT ARMED): game 1 (the mark, every lot loaded = the vanilla control) picks the
lowest marked non-household lot with plants (`catchuppick`), jumps the clock two days (5:00 passes twice) and logs its state
(`clouded-catchup: state ... born=False`); game 2 (born) holds the fill, makes the same jumps, pages the lot in (`catchuppage`,
why=catchup) and logs the catch-up line and its state (`born=False` after the page-in). Compare the two state lines by hand: stages
within one or two steps per plant (p = 0.5 a day), `dead=0`, `weeds=0`, food spoiled equal. Self-test: `CatchUpRun` / `CatchUpFirst`
cases (day phase, one-shot chain, alarm added by a fire, removed alarm, cap) and source shape; 4 new mutants (14/14 killed).

## 55. Skip-list row layout: flags word + ext word (2026-12-05, static, built, not run)

One layout for every clouded skip-list / manifest row bit (native `clouded.cpp` `CL_*` comment block, managed `CloudedCore`
`kFlag*`, `CloudedHouseboatsCore.kUnitMask`, `CloudedWorldTypes.kRow*`). Before this, lever 2's unit (`CL_UNIT`, bits 16-23) and
the §60 B3 stored venue type (`CL_VTYPE`, bits 16-23) used the same bits (a port lot with a stored venue type read a wrong unit),
and lever 3c (bits 4-31) overlapped the reader-proxy record (bits 4-31). About 67 bits do not fit one word, so a row has two.

| Word | Bits | Mask | Owner | Meaning |
|---|---|---|---|---|
| flags | 0 | `0x1` | native | FOREIGN: objects of another source on the born lot |
| flags | 1 | `0x2` | ts3fixes | VACANT: vacant home |
| flags | 2 | `0x4` | native | REFILL: refill from the current world file |
| flags | 3 | `0x8` | ts3fixes | WBDATA: EA's world-builder step ran with data (§27) |
| flags | 4 | `0x10` | ts3fixes | KEEPS: born with kept objects (§56, CloudedCore.kFlagKeeps) |
| flags | 5 | `0x20` | ts3fixes | PROXY: reader proxy (§52, CloudedReaderProxyCore.kFlagProxy) |
| flags | 6-8 | `0x1C0` | ts3fixes | proxy kinds (rabbit hole 64, role giver 128, vehicle 256; §52 kPx*) |
| flags | 9-15 | `0xFE00` | ts3fixes | proxy role window start, quarter hours (§52 EncodeWindow, shift 9) |
| flags | 16-22 | `0x7F0000` | ts3fixes | proxy role window end, quarter hours (§52 EncodeWindow, shift 16) |
| flags | 23 | `0x800000` | reserved | re-cloud page row (`CL_PAGED` / `kFlagPaged`, `gaps/clouded-identity-1205`, remap at merge) |
| flags | 24-31 | `0xFF000000` | ts3fixes | §60 B3 stored venue type (MetaAutonomyType ordinal, 0 = none) |
| ext | 0-3 | `0xF` | ts3fixes | §44 houseboat unit 1..15 (0 = no unit); a 16th port unit stays loaded (`kUnitsFull`); Isla Paradiso needs 12 |
| ext | 4 | `0x10` | ts3fixes | §47 lever 3c `kRowCwt`: row written with the lever |
| ext | 5 | `0x20` | ts3fixes | `kRowPick`: descendant pick record present |
| ext | 6 | `0x40` | ts3fixes | `kRowNotEmpty`: !World.LotIsEmpty at the mark |
| ext | 7 | `0x80` | ts3fixes | `kRowCeSpawner`: lot holds a cause-effect spawner |
| ext | 8-30 | `0x7FFFFF00` | ts3fixes | pick cost (`kRowCostMax` 0x7FFFFF = 8,388,607; a lot worth more gets no record and stays refused, the EA path) |
| ext | 31 | `0x80000000` | ts3fixes | adventure-key row (`CL_EXT_ADVKEYS` / `CloudedCore.kExtAdvKeys`, §70.4 / §70.5) |
| ext | 8-12 | `0x1F00` | ts3fixes | §72 time-statue types (bit per `TimeStatueType` 1..5), only on rows without `kRowPick` |

- Native strips only FOREIGN and REFILL at the mark (`CL_NATIVE_ONLY`); every other flag bit and every ext bit is stored as given.
- File: the ext word is a 6th column. Header `# clouded born-skip 2`; `born-skip 1` files still read, a 5-column row reads ext = 0.
  The manifest (`clouded-born 1`) carries the same 6th column; an older 5-column manifest reads ext = 0.
- Calls: `CloudedNative.MarkExt(lo, hi, ext)` sets the ext word of a row `Mark(1, ...)` added this mark; `Expect(lo, hi, 5)` and
  `ListRow(lo, hi, 5)` return it (`Expect` selector 4 stays the §41.7 defer bits). `CloudedCore.kApiVersion` 15.
- Reader-proxy merge: its `kStartShift 10` / `kEndShift 17` become 9 / 16 and `CL_PROXY_REC` becomes `CL_PROXY_KINDS |
  CL_PROXY_WSTART | CL_PROXY_WEND` (bits 6-22), so the venue type keeps bits 24-31.
- Self-checks: `native/ts3native/clouded-test.h` (masks per word pairwise disjoint and covering 32 bits, 5- and 6-column reads,
  header 1 and 2, `MarkExt`), `tools/selftest/cloudedcensus` (managed masks pairwise disjoint), `cloudedhouseboats` (unit cap 15).

## 56. Per-object keep: rabbit-hole and role-giver lots born with their kept objects (2026-12-05, static, built, not run)

Goal (Rodney): load and unload all lots. Lever 1 (§43) left rabbit-hole lots (careers bind at world start) and role-giver lots
(staff up to 30 sim-min late) pinned. Switch `kCloudedKeepObjects` (ts3fixes, default False) + `[Clouded] KeepObjects=1`
(ts3native.ini, default 0); needs `kCloudedBorn`. Branch `gaps/rh-roleskip-1205` (gap E + gap F merged).

### 56.1 Static answers

| # | claim | status |
|---|---|---|
| N1 | The only call of `ObjectService_CreateFromStream 0x939B60` is at `0xC71067` inside 0xC70320's record loop (thiscall, ECX = service, 11 stack args, `ret 0x2C`, returns the object or 0); args 3/4 = the record's object id, the only fact known before the create | [verified, capstone 1.67] |
| N2 | A record has no length prefix: it cannot be stepped over, the create always runs (no load-time gain, fewer live objects only) | [verified] |
| N3 | EA's placeholder path: `or [obj+0x28], 0x400000` (0x93A184) + Script component (0x741D50) byte +0x22 = 1 (0x93A18B); the tail at 0xC71206 sends flagged objects to `DestroyById 0x939420` instead of the layer add (+0x30 = 0xACDFC0); names / fix-up / scene add run later over the layer list | [verified; layer list = +0x14/+0x18 inferred from docs/274] |
| N4 | A live id makes 0x939B60 return before reading the record (stream out of step); id (0,0) draws a fresh id and reads the record in full | [verified 0x9399F0] |
| N5 | The pending script-binding drains 0x94EF80 / 0x94FB60 skip ids that are gone (FindById 0x939560) | [verified] |
| M1 | Rabbit-hole lookups (`GetRabbitHolesOfType` / closest / random) read only `GetObjects<RabbitHole>()` + the proxy position; careers bind in `RabbitHole.OnLoad` -> `CareerLocation.OnLoadFixup` -> `Career.OnLoadFixup` | [verified] |
| M2 | Door jigs (`RabbitHoleDoorJig`) are made by `RabbitHole.OnLoad`; a jig loaded from a world file destroys itself; combo parts (15 classes) are made out of the world by `AddComboPiece` | [verified; "no lot" inferred] |
| M3 | Going to work routes to the proxy's enter slots through the lot's routing world; leaving routes outside on the lot | [verified call; path effect inferred] |
| M4 | `FillRoleGiverObjects` (every >= 120 sim-min: the 30-min sleeps run only the active-role update; `RoleManager.sForceSimulate` from `VelvetRopes` / `Bartending` forces a pass early; corrected §52.5) uses `GetObjects<IRoleGiver>()`; `Role.StartRole` needs the giver in the world | [verified] |
| M5 | Givers that read other lot objects: Piano (band instruments), BarAdvanced / BarProfessional (extenders, counters, surfaces), ShowStage (show floor, lights), VelvetRopes (other ropes), PoolBar (world-start fixup); registers, barista bar, kissing booth, concessions tend only the giver | [verified; the last group inferred] |
| M6 | `SeasonalLotMarker` is a community-lot world-start reader outside both kinds | [verified] |
| M7 | `FillRoleGiverObjects` skips givers on non-community lots (§48, I-660-58) | [verified, holder hunt EP-B] |

### 56.2 Built

- Native (`clouded.cpp`): mark op 6 writes `k <lot> <object>` rows (the lot's cloud ids; old readers skip them), row flag 16
  (`CL_KEEPS`). Born load of a keep row: EA's layer load runs with the gate on; every record whose id is on the cloud list is
  flagged as EA flags a placeholder, so EA's own tail destroys it. Records on no list (combo parts, world-file jigs, anything the
  lot query did not return) load: fail-safe. Page-in: a record not on the cloud list is a live kept object; its record is created
  with id (0,0) and flagged (twin destroyed in the tail); `before` may hold the kept objects. Gate site patched only with
  `KeepObjects=1` (log `OK   clouded: born keep objects (...): 1 call sites`).
- Managed (`CloudedBorn.cs` `CbKeepCloud`, `CloudedCore.KeepKind` / `KeepPlan` / `KeepNeedsOthers`, api 11): a lot whose only
  pins are kept kinds (`RabbitHole` base or `IRoleGiver`, EA assemblies, not a class of M5) is born with the keep set = kept-kind
  objects closed over parent/child links (a link off the lot refuses, the whole lot kept = no keep). Log
  `cloudedborn: keep lot=0x.. objects=N clouded=a/b kept=k`; mark summary `keep-lots N`.
- Destination rule: a keep lot pages in when any Sim targets one of its objects (SimRefers, live scan) or is on it; the de-sim
  stub never clears Sims for a keep lot (mark drops the desim lift, live scan skips `UdLive` on flag 16). Household, selected and
  unknown Sims: never touched (page-in only).
- §48 input: role-giver pins (IRoleGiver, H7 role-giver classes) apply only to community lots (`ClassifyHooks(..., community)`,
  `CldHooksOf(type, community)`); a Piano on a residential lot no longer pins it.
- Census: the row's count is the vanilla count; after the page-in the lot holds kept + the rest, checked as before.

### 56.3 Offline (tools/clouded-world-scan.ts, columns `would_born_keep`, `reason_keep`, `kept_objects`; line `KEEP`)

| world | born (hooks) | keep on | gained lots | objects clouded | kept |
|---|---|---|---|---|---|
| Isla Paradiso | 32 | 40 | +8 | 458 | 38 |
| Bridgeport | 11 | 22 | +11 | 371 | 38 |
| Appaloosa Plains | 17 | 25 | +8 | 459 | 41 |
| Starlight Shores | 13 | 19 | +6 | 213 | 48 |
| Moonlight Falls | 22 | 30 | +8 | 900 | 99 |
| Sims University | 12 | 21 | +9 | 463 | 55 |
| SV, Twinbrook, China, Egypt, France, future, test | | same | 0 | | |

The scan does not apply M5 or the §48 community rule yet (upper bound for role-giver lots).

### 56.4 Gaps

| # | gap | status |
|---|---|---|
| K1 | Twin create side effects (footprint, rabbit-hole portals, events 0x27/1/7) undone only by DestroyById | [inferred], queue checks the round trip |
| K2 | NPC enter/exit routes before the page-in (SimRefers pages in when the interaction is queued; a Sim already inside at world start: none at a new game) | [inferred] |
| K3 | Re-cloud of a keep lot (gaps/f2): `CareerLoc` must keep the kept rabbit hole; re-cloud must use the same keep set | open |
| K4 | `SeasonalLotMarker`, ShowStage, gig, resort, untagged venue lots stay pinned | by design |
| K5 | If 0x936DF0 fails, EA frees its list without the tail: flagged objects stay half made (as EA placeholders) | [verified branch 0xC711AD] |
| K6 | Queue's work / school steps are optional (the new-game household may have no job) | open: forced job fixture |

Builds `native.clouded-rhskip-1205`, `ts3fixes.clouded-rhskip-1205` (`--on kCloudedBorn,kCloudedVacant,kCloudedKeepObjects,kCloudedDesimStub`).
Queue `clouded-rhskip-1205` (SV + BP, repros `clouded-rhskip-sv` / `-bp`), dry-run clean, **NOT ARMED**.
Proposed docs/51 rows (ids at merge): N1+N2 (V), N4 (V), N5 (V), M2 door jigs / combo parts (V/I), K1 (I).

## 57. Record skip: per-object load and unload on world-file loads (2026-12-05, static + built, not run)

Option B of §51.2, the base for per-object streaming. Switch `[Clouded] RecordSkip=1` (native, default 0, needs `Born=1`) +
ts3fixes `kCloudedRecordSkip` (harness half, default off). Code: `native/ts3native/clouded-recskip.inl` (index, gate choice),
`clouded-recskip-ops.inl` (load hook, files, page-in / page-out, save), `mods/ts3fixes/src/CloudedRecSkip.cs`.

### 52.1 Static answers (closes I-660-44, I-660-46 natively)

| # | claim | status |
|---|---|---|
| R1 | Create-site args: a1 = stream context (stream at ctx+8, the one the loop reads the id from: tell - 8 = record start), a10 = the missing-object report byte. A 0 return with a10 = 0 is a clean continue | [verified] V-660-36, V-660-37 |
| R2 | The tail walks only objects this load created; the preamble writes only the per-load I/O set (lot gets +0x9C = 1). Re-running the layer load on a lot with live objects, seeking over every live record, is safe natively | [verified] V-660-38, V-660-39; script side I-660-47 [inferred] |
| R3 | A record = u64 id + what `0x939B60` reads; only a non-zero return read to the end (EA's live-id and error returns stop early, never measured) | [verified] V-660-39 |
| R4 | Transform fix-up `0xAB5130` is not idempotent on live objects: the subset page-in runs it over a swapped object list of only the created objects | [verified] V-660-41 |
| R5 | Names `0xC71740` and scene add `0xAC1130` are idempotent for live objects; created objects need the scene add | [inferred] I-660-48 |
| R6 | No component reader seeks inside a record (so measured [start, end) is the record) | [inferred] I-660-49, every seek is re-checked by hash |

### 52.2 Design as built

- **Index (measuring load).** The first world load from a .world file with no index for its size + time: at the create gate,
  start = tell - 8, end = tell after a non-zero create; the record's bytes are read back once (seek start, read len) and hashed
  (FNV-1a 64). Records of a lot must be contiguous; a gap, a 0 return or a short read drops that lot's rows. At world open the
  rows go to `lwclouded
ecord-index-<world key>-<hash>.bin` (hash over every row hash; header: world file size + time).
  An index for another size / time is deleted. Sidecar only, never in a save.
- **Skip at load.** `lwclouded
ecskip<world key>.txt` (written through `RecSkipNative.Pick`): "s <lot> <obj>" rows plus
  harness census rows. On a world-file world load (never a save load, §51.4), a community lot (type 1) that is not the active
  lot: a picked record whose start and bytes match its row is seeked over, a10 cleared, 0 returned. Any mismatch: the reader
  goes back to start + 8 and EA creates it (vanilla). A lot on the pick list is never born whole (thunk refusal 12).
- **Page-in `PageInObjects(lot, ids)`** (export appended to `ts3native_clouded`, Abi stays 1; IC `RecSkipNative.PageIn`): the
  lot's layer loads again from the world file (`ClLayerRun`, shared with the born page-in) with the gate in mode 2: a wanted id
  that is not live is created; every other record is seeked over after its hash check; a record without a good row would load
  as a twin and be destroyed in EA's tail (§56 path). Refused (-2) when the lot has no rows, (-4) when the world file changed.
- **Page-out `PageOutObjects(lot, ids)`**: records objects the caller already destroyed (managed teardown in ts3fixes after its
  exemptions); refuses an id that is still live (-3) or is not a record of the lot (-2). They page back in from the record.
  shortcut: a changed object comes back in its world-file state; the re-cloud capture is not on this branch, use it when it merges.
- **Saves.** `ClSavePre` pages every skipped / paged-out record back in before the writer (§51.4 option a), so the save is
  vanilla-readable; a failure logs `recskip save-pagein-fail`. Objects stay live after the save (no re-cloud after).
- **Household.** Only community lots, never the active lot, never a lot with a household; the harness never picks a Sim, a rabbit
  hole object, an object in use or a carried object. Unknown scope = not skipped (lot type other than 1).

### 52.3 Queue `clouded-recskip-1205` (NOT ARMED, correctness)

SV new game 1 (measuring, index written) -> pick 3 community lots, one with a rabbit hole -> new game 2: census = vanilla minus
skipped -> page in -> census equal -> page out one object -> census = vanilla minus 1 -> page in -> census equal -> save with
all live. Load ms: the `recskip open ... layer-ms=` line of game 1 vs game 2; the gape3 comparison is by the harness load time.

### 52.4 Open

- I-660-47..49 (script-side OBJS re-read, scene add / names idempotence, no in-record seeks): the queue's census and the
  hash checks cover them on SV; BP / IP after a green SV run.
- Save loads still never skip (script state, §51.4). Next for streaming: re-cloud capture for changed objects, page-out of
  objects with state, a pick policy (distance / view) instead of the harness pick.

## 58. First page-in at Play refused rc=-7 on every vacant lot; a lag now settles uncounted (2026-12-05, static, built, NOT RUN)

Logs: `recloud-rc1i-1204-...-sv-recloud-rc1i-2330-ts3native.log` (re-cloud line) and `clouded-p2-rerun19-1205-...-sv-clouded-p2-2113`
(born line): game 2, all 14 vacant residential born lots `why=play flow rc=-7` on the first try, each paged in exact on the backoff
retry 5 s later (`failed 14 forced 14`; `forced` counts Play Flow loads, not retries). The same 14 lots passed first try in
`clouded-all-gapbc-1205` SV, `clouded-p2-rerun6` and `-rerun16`: a race, on both lines, not a re-cloud regression.

1. **17 marked lots (rc1g: 6) is expected** [verified, log]. rc1g predates the `gaps/clouded-1205` merge (mark: `a Sim is on the
   lot 37, pinned object 37`); rc1i and the born line's gapbc SV both mark 17 (`vacant-later True`, 14 vacant residential + 3
   community/park). Nothing wrong with the mark.
2. **What was on the lots** [verified, log arithmetic]: native `foreign-objects objects=N` = the lot's `arch` count (Stairs, Pool)
   + 2 (+3 on two lots), identical in rc1i and rerun19: EA's `EnsureLotObjects` placeholders (§13.2) beside the architecture
   objects (§31). No `kept ... hidden=` line on the retry, so script and native agreed 5 s later: nothing foreign stayed.
3. **Why the first try refused** [inferred, two known lags]: `CbClearEnsure` returns -7 when (a) the first try sees a different
   count than the native list (`KeepBeside` exact; §17/§22: script init pending, `rerun9 game 2`), or (b) the destroyed
   placeholders are still on the native list (§30: a destroy leaves the lot list passes later). Either way the old code counted a
   failure and backed off 5 s. Which of the two fired is not in the log (counter 1961 is not reported); the new `settled` line names it.
4. **Fix (`ts3fixes.recloud-rc1k-1204`; managed only, native unchanged)**: `CbClearEnsure(id, out lag)` reports `view` (a) or
   `destroy` (b); `CbPageIn` then retries on the next frame without a failure, backoff or `pagein ... rc=` line
   (`CloudedCore.SettleWait`, cap `kSettleMaxTries` 60 tries), and logs `cloudedborn: settled lot=.. tries=N lag=view|destroy`
   when the lot comes in. A real refusal (object in use, household, a retry that still sees a foreign object) and the cap fall
   to the old counted path: the backoff retry stays the ceiling and now logs `cloudedborn: pagein-forced-retry lot=.. failed=N`.
   Household lots are never born and `CbClearEnsure` still refuses them first (unchanged). Stone lots with native-only objects
   (§22, §33) wait the 60 uncounted tries, then take the counted retry as before.
5. **Tests**: cloudedcensus +7 `SettleWait` / `LagName` cases, a source check (the settle sits before the counted failure, both
   lag sites wired, the forced-retry line exists) and a mutation (no cap) that FAILs. Queue `recloud-rc1k-1204` = rc1j repinned to
   rc1k plus a gate: `why=play flow rc=-` and `pagein-forced-retry .* why=play flow` must not appear. The fix is its own commit
   for a cherry-pick into `gaps/e-classifier-1205` (born line has the same race, rerun19). NOT RUN.

Integration note (2026-12-05, `gaps/clouded-integ-1205`): only this born-line part of e34add8a0 is taken (its re-cloud and
de-sim parts stay on `gaps/f2-recloud-desim-1205`); the section was §43 there and is §58 here (§43 is lever 1). The rc1k build and
queue named above belong to the re-cloud line; here the fix rides in the integration build. Ledger row I-666-7 there = I-660-50 here.

## 59. gape3 bp round trip: two stair-only born lots not taken back from the save; a Sim counted on the park (2026-12-05, triage, built, not run)

Logs: `probe-out/queue/clouded-all-gape3-1205-2026-12-05-bp-clouded-gape3*` (`-0147-ts3native.log`). One soft fail (step 20):
`roundtrip listed 9 equal 6 differs 3 pending 0`. Every other step passed; the ScriptError xml is NRaas Overwatch "Destroyed
Object Found" x4 (doors, no stack).

1. **`0xF5900032D8AD2250` (community, `kMisc_Visitors`, 6/15) and `0x6C1100342B1C14C0` (`kSmallPark`, 2/37): our bug, objects
   lost** [verified, log + code]. Both were born at the mark (holders matrix: born, no holder), never paged in during game 2 (left 3
   at the save), and `manifest-written lots=3`; the reload read `manifest-read lots=1 of 3 (not empty 2)`. The lots held only
   their architecture `Stairs` (x6, x2) after the reload and the round trip names every non-architecture class missing. A row is
   written foreign only when the lot vector holds objects at the save (`ClManifestRow`), so both counted 0 at the save; at the
   save load the build managers make the `Stairs` (not a world-file load, the helper-creator deferral does not apply), the lots
   read "not empty", and `ClReloadTakes` kept them as saved ("filled after an earlier manifest"). That reason only holds for a
   nearest-earlier manifest. Fix (native): with this save's own manifest (`exact`), a listed lot with objects is taken foreign
   (layer beside them, §31 twin drop). The third lot made it only because the forced `WeatherStone` made it foreign at the save.
2. **`0x6C11003475C24E60` (`kSmallPark`, 70/69, census equal): count rule** [inferred: a Sim]. Paged in `census=equal` 69/69, the
   round trip seconds later read 70 with no class change. `lot.GetObjects` walks the same lot vector as the native count
   (docs/121), and `CbState` dropped Sims only on the script side, so a Sim walking onto the park reads +1 (§36.3's first
   candidate). Fix (ts3fixes): `CbState` subtracts the Sims script sees in the vector (`CloudedCore.NativeLessSims`); the
   `roundtrip-diff` line now prints `native N sims S` so a non-Sim hidden object (I-660-19) still reads differs and is named.
3. Tests: native selftest (exact-manifest take, gone still dropped), cloudedcensus (Sim case, unreadable count, source check).
   Unproven until a rerun: the two lots page in at the fill after the reload with twins dropped, and the park extra was a Sim.


## 61. Switch list (clouded integration, 2026-12-05)

All default off. ts3fixes tunables (`ts3fixes.ini`, tuning names) and the native keys (`ts3native.ini`, `[Clouded]`):

| switch | needs | what | doc |
|---|---|---|---|
| `[Clouded] Born` (native) + `kCloudedBorn` | - | born-paged mark and fill | P2, §27 |
| `[Clouded] Verbose` (native) | - | extra log lines | - |
| `kCloudedVacant` | Born | vacant homes born too | §30 |
| `kCloudedVenues` | Born | community and rabbit-hole lots born too | §43 |
| `kCloudedHouseboats` | Born | dock + houseboat unit | §44 |
| `kCloudedWorldTypes` | Born | per-world-type rules (future, vacation) | §45, §46 |
| `kCloudedOwnables` | Born | vehicles, bike racks, cribs replayed at page-in | §50 |
| `kCloudedDesimStub` (`unloaddesim`) | Born | NPC homes: household Sims de-instantiated by the stub | §42, §48 |
| `kCloudedReaderProxy` | Born | role givers, resident vehicles served by the proxy | §52 |
| `kCloudedRabbitHoleHold` | ReaderProxy | rabbit-hole job hold (pending decision) | §52.5 |
| `kCloudedCatchUp` | Born | objects' sim time at page-in | §54 |
| `kCloudedKeepObjects` + `[Clouded] KeepObjects` | Born | per-object keep | §56 |
| `kCloudedRecordSkip` + `[Clouded] RecordSkip` | Born | per-record skip | §57 |
| `kCloudedCreateDetect` (`cloudedcreatedetect`) | Born | logs objects any creator makes on a clouded lot | §49 |
| `kCloudedCensus` (`cloudedcensus`) | - | one log line per lot, logs only | P1 |

The ts3agent `PatchHandlers` switch names list the four that are swap-based (`cloudedborn`, `cloudedcatchup`, `cloudedcensus`,
`cloudedcreatedetect`); the others are tuning values read by those swaps.

## 65. Stable object ids and one central reattach list (2026-12-05, static, built, not run)

(Numbered 58 at the re-cloud merge: §56 and §57 are taken by gaps/rh-live-1205; its §56 (now §69) finds the same ObjectGuid stability, docs/51 V-613-1/3.)

Rodney 2026-12-05 ~10:00 PHT: clouded objects keep stable ids; one catalogue of outside holders replaces per-holder rebinds.
Switch `kCloudedStableIds` (default off, needs `kCloudedBorn`). Branch `gaps/clouded-identity-1205` (base `gaps/clouded-integ-1205`
e15d1db97, before reader-proxy / savesafe were merged there). Code: `CloudedIdentityCore.cs` (pure), `CloudedIdentity.cs` (game),
selftest `tools/selftest/cloudedidentity` (17 checks, 8 mutations killed).

### 65.1 How EA assigns ids (static)

- Stream create (world load, lot load, save load) restores the id stored in the lot's object stream: `LotObjects_LoadFromStream
  0xC70320` -> `ObjectService_CreateFromStream 0x939B60`; `ReserveId 0x9399F0` returns the stored id when no live object has it,
  else the create fails [verified, docs/344 §2.2, V-613-3]. A born lot's page-in reads the world-file stream, so its objects get
  their world-file ids, the ids a normal load gives [verified for the layer copy, §38 G1; the live equality is what the queue checks].
- Script create (`Simulator.CreateObject`, EA's `EnsureLotObjects` mailbox / trash can, spawns) draws a random unused id
  (`0x939680`) [verified, docs/344]. Such objects differ between two new games in vanilla too.
- Forced id: natively possible (`ObjectService_CreateObject 0x93A1E0` and both factories take the id; only the script caller
  passes 0) [verified, docs/344]; no managed call carries one. Not needed: every paged object comes back through the stream path.
- Collision: the stream create fails closed when the id is live (the page-in then differs, never a twin). A random script id
  taking a not-yet-created born id is a 64-bit draw against a few thousand ids [inferred, I-660-56a: not guarded].

### 65.2 Id rules

- Born lot: the world-file id. An object EA script-creates at each load gets its id at the first page-in ("remade", paired by
  class with the mark game's), fixed from then on. Reference = ids at the first page-in this process session; every later
  page-in, round trip and the ids op must equal it exactly.
- Save / reload: S4 option A pages everything in before a save, so the save holds the real ids and the reload restores them.
  No mod data in the save.
- Re-cloud (page-out, branch `gaps/f2-recloud-desim-1205`, not in this base): the page file is EA's own writer and the page-in
  its own reader, so ids come back through the same stream path [inferred until the recloud merge runs the queue].

### 65.3 Central reattach list

`CloudedIdentityCore` catalogue rows: `kById` (EA keeps the ObjectGuid: `Career.mCareerLocOwnerGuid`,
`SimDescription.mPreferredVehicleGuid` / `mPreferredBoatGuid`, world-builder data by id [verified fields]), `kRelease`
(`Career.mCareerLoc`: released by a field write that keeps EA's guid, reattached as EA's `Career.OnLoadFixup` does, worker added),
`kLifecycle` (`CareerLocation.Owner` / `Workers`, `Lot.mObjects`: EA's destroy / load), `kCustom` (needs its module live).
`Fixes.CiRelease(lot, walkHits)` is the one page-out entry: hits from the recloud reference walk; an uncatalogued hit, a custom
holder without its module, or no walk refuses the lot (logged `clouded-ids: refused`). Household, selected or unknown-scope
descriptions (`IsPlayerDesc`) and live Sims are never released: their lot refuses. All-or-nothing: nothing is released on a
refusal. Page-in: `CiReattach` by id; a ref whose object is back but cannot attach is logged `dangling` and dropped, never kept.
A null `CareerLoc` on a not-instantiated non-household description while its building is out is safe [inferred, I-660-56b].

### 65.4 Folded and custom holders

- Folded (catalogue): career / school building (`Career.mCareerLoc`), preferred car / boat ids, world-builder data ids.
- Stay custom (not ref -> id -> ref; listed as `kCustom`, refuse until live): rh-live job hold (gaps/rh-live-1205, pins bound
  jobs), resident-vehicle and role-giver reader proxies (gaps/reader-proxy-1205), tomb / keystone replay (`CloudedTomb.cs`, live).
  At their merge: add their names to `CiLiveCustom`; the rh-live hold's rebind can call `CiAttach` (same EA binding).
- Not done: urnstones (Rodney 10:15 added scope, handoff `docs/handoff/clouded-identity-1205.md`); the recloud call site of
  `CiRelease` (recloud merge).

### 65.5 Checks

Lines `clouded-ids: mark|first|differs|refused|released|reattached|dangling`, harness `CloudedBornCheck("ids")` /
`("idsrefs")` (career buildings destroyed, preferred-vehicle ids naming no object beyond the mark game's count). Queue
`clouded-ids-1205` (handoff): not written yet.
### 65.6 Re-cloud page-out wired (2026-12-05, built, not run)

- `gaps/f2-recloud-desim-1205` merged (re-cloud, UnloadDesim, rc=-7 lag fix, repro fix b091d9cd1). Row layout clash fixed: the
  re-cloud page row was bit 4 (= §55 KEEPS); it is now bit 23 (§55 spare, native `CL_PAGED`, managed `kFlagPaged`), `CL_SAME`
  moved to the in-memory `defer` word, and a paged row writes ext as the 6th column and its generation as a 7th. Re-clouded lots
  lose their §55 ext word (unit / lever 3c) on page-out (`row.ext = 0`): fine for RC1 lots, a gap for houseboat units.
- `RcOut` calls `CiOutGate` last, after the page set and before `OutBegin`: a walk from every description (depth 4, 200,000
  nodes) names each field that holds a non-Sim object on the lot or a `CareerLocation` of one; a household / selected /
  unknown-scope description holding one refuses; then `CiRelease` (catalogue, unknown holder refuses and logs
  `clouded-ids: refused`). Every "lot untouched" failure after the release (begin refused, seed abort, write fail) reattaches.
  Page-in reattach: `CbFinish` -> `CiPageIn` -> `CiReattach` (already). Statics are not in the walk (re-cloud's own token
  seed covers page -> outside refs; outside statics -> page objects are an open gap, see 65.7 for the urn ones).

### 65.7 Urnstones (static, 2026-12-05; code NOT built)

From the script DLLs [verified unless marked]:
- `Urnstone.Dispose` is the only teardown that touches the description: with `DeadSimsDescription` set, the Sim not
  instantiated and not edit-town, it calls `SimDescription.Dispose(true, false, !IsTravelling)` (pets without EP5:
  `MiniSimDescription.RemoveMSD` first). That dispose drops relationships (`Relationship.RemoveSimDescriptionRelationships`),
  genealogy (`Genealogy.ClearSimDescription`, `mGenealogy` null), household membership and partner, outfits, alarms, and the
  loaded-description list. Bypass: assign the field to null directly before Destroy (not `SetDeadSimDescription(null)`, which
  also zeroes `mOriginalHouseholdId` and the plaque). With the field null, Dispose walks Sims for a
  `WorldBuilderDeath.ClaimedGrave` equal to the urn id and destroys them (normally none [inferred]).
- Ghost spawn is per urn (`mGhostAlarm`, `CreateAlarmSpawnGhost` / `AlarmCallbackSpawnGhost`), no global pick: an urn that is
  out has no alarm. Page-in must reassign the field, then run what `OnLoad` runs: `CreateAlarmSpawnGhost`,
  `UpdateMaterialState`, `DeadSimsDescription.Fixup` [inferred order].
- Description lookups that miss a paged-out urn: `SimDescription.Find`, `GetHomelessSimDescriptionsFromUrnstones`,
  `GetSimDescriptionsInWorld`, `DoesUrnstoneExistForSimDescriptionId`, `IsSimDescriptionIdUnique`, `FindGhostsGrave`. The
  daily `PurgeDistantGenealogyRelations` protects urn Sims as roots: a paged-out dead Sim can lose distant genealogy
  (docs/51 I-660-58d). Our module must serve these (hook `Find` / `GetSimDescriptionsInWorld` misses from the held set).
- Links to the urn object (stubs holding the urn id, resolved at page-in): `BuffHaunted.BuffInstanceHaunted.mUrnStone`,
  `GrimReaperSituation.mGrave` / `LastGraveCreated`, `ScienceLab.mUrn` (+ inner `.Urn`), `GameStates` travel
  `mPendingRemovals` / `mPendingAdditions`; `WorldBuilderDeathComponent.mUrnstoneID` is an id already (kById). The ghost's
  return-to-grave alarm lives on `MyGhost`: never page out an urn with `MyGhost != null`. Mausoleum fieldtrip, genie, burial
  ground and mourn callbacks read urns through queries (miss = no urn there, same as vanilla without that urn).
- Inventory urns: `UrnstoneItemComponent` allows only Sim and `IMausoleum` inventories; skip an urn whose
  `Inventory.ParentInventory(urn).Owner` is a Sim or a mausoleum (never clouded).
- Save: the description is saved by reference with the urn's object graph [inferred]; S4-A pages lots in before a save, so
  saves never hold a detached description.
- Next: catalogue rows `Urnstone.DeadSimsDescription` (kRelease, held object), the five urn-object links above (kRelease, id
  stub), `MyGhost` refuse, inventory skip; then lift the classifier's urn pin (`RcObjectsRefusal` "pinned: urnstone", mark
  pin) under `kCloudedStableIds`. Queue step: cemetery lot page-out / page-in, relationships + family tree equal,
  description not disposed, ghost alarm back.

### 65.8 Id collision guard (static, 2026-12-05)

- Reserve layer (NOT built): a script create (`ObjectService_CreateObject` `0x93A1E0` -> `ReserveId` `0x9399F0` -> zero id ->
  `0x939680`) draws from `0x7CFC00` (clock + counter, not random), looks the id up in the live table (`0x939100`) and redraws
  on a live clash. A clouded object is not live, so a draw can take its id; the later stream create of that object then fails
  in `ReserveId` (non-zero id held -> 0). Hook design: rewrite the two calls into `0x7CFC00` (`0x93968B` `E8 70 65 E9 FF`,
  `0x9396D7` `E8 24 65 E9 FF`) to a wrapper that redraws while the id is in a native set of clouded / born ids (filled from
  the born list and page-out). Stream creates (saved ids) take `0x939B94` and never reach the allocator. Steam 1.67 only.
  Native addresses from the ts3-static-re pass (docs/51 V-660-58c); `hook-sites.ts --check` not run yet.
- Remap layer (managed core built, native create retry NOT built): `CloudedIdentityCore.Collisions` pairs a reference id that
  is missing but held by a live object elsewhere with a same-class new id; `Remap` rewrites the released refs; log line
  `identity: collision remap old=... new=... holders=N`. Without the native retry the object does not come back at all, so
  today the check reports it as `differs` (logForbid). An uncatalogued holder of the old id must pin the lot (not built).

### 65.9 Urnstones built (2026-12-05, third agent; static + selftest, NOT RUN)

`CloudedIdentityUrn.cs` + `CloudedIdentityCore.UrnDecide` / `DeadDescPlayer` (selftest `cloudedidentity`: 12 new checks, 5 new
mutations, 16/16 killed). Under `kCloudedStableIds` only:
- Page-out (`CiRelease` -> `CiUrnsOf`, all-or-nothing with the career release): each urn of the lot's vector. In an inventory
  (`InInventory`: Sim or mausoleum) = skipped, stays live with the page set. Refuse the lot: travel in progress (GameStates
  pending lists), a Sim's `WorldBuilderDeath.ClaimedGrave` equals the urn (Dispose would destroy that Sim), `MyGhost != null`,
  a player / unknown-scope description, a household / selected / unknown Sim haunted by it. Else: haunted non-player Sims'
  `BuffInstanceHaunted.mUrnStone` set null (stub = their `SimDescriptionId`), `DeadSimsDescription = null` (plain field write,
  so `Dispose` skips `SimDescription.Dispose`), description held keyed by urn id, ghost-alarm presence recorded.
- Scope of a dead description: dead, no household, no live Sim = known non-player (`DeadDescPlayer`); anything else falls back
  to `IsPlayerDesc` (no active household = unknown = refuse). The description walk (`CiWalkHits`) uses the same rule, so urn
  Sims no longer count as player holders.
- Page-in (`CiReattach` -> `CiUrnsReattach`, also on every "lot untouched" failure): field back, `Fixup` when no Sim (as
  `OnLoad`), `CreateAlarmSpawnGhost` when an alarm was set, `UpdateMaterialState`, haunted stubs back. The spawn hour is re-rolled
  (EA's own `CreateAlarmSpawnGhost` adds 0-3 h at random) [inferred: only the ghost's first visit time differs from vanilla;
  NPC dead Sims only]. An urn that comes back holding another description logs `clouded-ids: dangling urn=..`.
- While out (hooks installed at start only with `kCloudedStableIds`): `SimDescription.Find` miss, `GetHomelessSimDescriptionsFromUrnstones`
  (so `GetSimDescriptionsInWorld`) and `Genealogy.PurgeDistantGenealogyRelations` (held descriptions with the current home world
  added as dead roots with EA's `kPreservedGenealogyLinksForDeadSims`) answer as if the urn were in (closes I-660-58d for re-cloud).
  Not served: `DoesUrnstoneExistForSimDescriptionId`, `IsSimDescriptionIdUnique`, `FindGhostsGrave` (a 64-bit id clash or a
  ghost of a held Sim cannot occur: ghost out refuses) [inferred].
- Pins: the re-cloud pin (`RcObjectsRefusal` "pinned: urnstone") is lifted under the switch. The **mark pin stays**
  (`ClassifyHooks` H7): a born cemetery would have no live descriptions at all until its page-in (they come from the lot layer),
  which the held set cannot serve. Decision for Rodney if born cemeteries are wanted.
- Counters in the `ids` op line: `urns out/in/dangling held N`. GrimReaperSituation `mGrave` / `LastGraveCreated`: a reaper is a
  Sim on the lot, which `RecloudDecide` refuses [inferred]. `ScienceLab.mUrn` reads only urns in the actor's inventory (never paged)
  [verified, decompiled].

### 65.10 Fourth agent (2026-12-05): build, harness ops, queue, reserve hook (static + selftest, NOT RUN)

- Build `ts3fixes.clouded-ids-1205` registered (`--on kCloudedBorn,kCloudedVacant,kCloudedVenues,kCloudedOwnables,kCloudedRecloud,
  kCloudedDesimStub,kCloudedStableIds`, read-back x7 true). Native `native.clouded-ids-1205` built in a job gap (sha256 c8a12cc5cb98,
  full native selftest ok), managed rebuilt with the ops below (sha256 5c93b62c77de), both at ec9c3e117. Queue dry-run clean.
- Harness ops: `deadrel[:<hex desc id>]` (read-only): each dead Sim in a lot urn or held by §65.9, relationships (other id + LTR) and
  family tree (spouse / parent / child / sibling ids) hashed order-free (`CloudedIdentityCore.RelHash`); first answer per id = the
  reference, later answers `equal / differs / disposed (IsValidDescription false) / lost`, ghost alarms on live urns (`ghost-lost`).
  `recloud-kind:<rabbithole|npccar|venue|cemetery>`: a loaded non-born non-household lot of that kind that the re-cloud checks accept,
  else the first of the kind (the answer names the refusal). Rabbit-hole lots stay pinned in re-cloud (`pinned: rabbit hole`):
  their ids are checked through the born page-in and the reload only. Selftest `cloudedidentity`: 4 new checks, 2 new mutations (18/18).
- Queue `clouded-ids-1205.json` (SV + BP, repros `clouded-ids-sv` / `clouded-ids-bp`): mark, born + fill, `idsrefs` + `deadrel`
  reference, re-cloud NPC home with car / venue / cemetery (rabbit hole soft), `deadrel` while out, page-in, checks, cemetery again,
  checks, save, reload, fill, checks. NOT ARMED.
- Reserve + remap native half (`[Clouded] ReserveIds=0`, needs `Born=1`; clouded.cpp): calls `0x93968B` / `0x9396D7` into the id
  generator `0x7CFC00` (cdecl, one int arg, u64 in edx:eax, caller pops [verified, capstone 1.67]) go to a redraw wrapper while the id
  is in a native open-addressing set (16384 slots); the stream create's `ReserveId` call `0x939B94` (thiscall, `ret 8`, u64, 0 = id held
  by a live object [verified]) goes to a wrapper that, only inside a clouded page-in, retries with a fresh draw and keeps the old -> new
  pair (256 max; log `clouded: identity collision lot= old= new=`). Icall `CloudedNative.Reserve(op, lo, hi)` (ops in clouded.cpp).
  Native selftest (`selftest --clouded`): set, probing, delete, redraw past 2 clouded ids, retry only in a page-in, pair read-out;
  mutations "no redraw" and "retry outside a page-in" both fail it. NOT wired managed-side yet (handoff): filling the set at page-out /
  born, reading the pairs at `CiPageIn` into `CloudedIdentityCore.Remap`.
- Ghost respawn after a forced de-instantiate (Rodney 11:10 rule, static, decompiled script DLL): EA's own return path
  (`Urnstone.ReturnToGrave`) runs `RemoveFromWorld`, `GhostCleanup(ghost, modifyHousehold: true)`, then `CreateAlarmRequiredIdle`
  (24 sim-hours, `kNumHoursBeforeSpawn`), which then calls `CreateAlarmSpawnGhost` [V]. While a ghost is out, `mGhostAlarm` is its
  return-to-grave alarm, not the spawn alarm [V]. The spawn alarm is a daily alarm at `MinuteOfDeath / 60 + mGhostSpawnHour +
  RandomUtil.GetFloat(0, 3)` [V]: that is the "up to 3 h re-roll" (every `CreateAlarmSpawnGhost`, also EA's `OnLoad`). The ghost spawns
  at the urn (`GhostSpawn(false)` passes the urn's `Position` / `LotCurrent`) only when `AlarmCallbackSpawnGhost` rolls `kSpawnChance`
  (+ full moon at night), `MyGhost == null` and the urn is `InWorld` [V]. So a forced de-instantiate that ends like `ReturnToGrave`
  (cleanup + `CreateAlarmRequiredIdle`) never respawns the same night: at the earliest the first spawn hour after 24 h [V, from the
  alarm code]; an urn that is clouded then has no alarm at all until its page-in (§65.9), so it cannot spawn while out.

### 65.11 Fifth agent (2026-12-05): ghost rule, reserve wiring, statics, houseboat units (static + selftest, NOT RUN)

- **Ghost rule (Rodney 2026-12-05).** `UrnDecide` no longer refuses "its ghost is out" for an NPC ghost: household / selected /
  unknown-scope descriptions, a ghost haunting such a Sim and playable ghosts still refuse (checked before the ghost), and with
  `unloaddesim` off the old refusal stays. Else the urn answers `ghost-desim`: once every other urn of the lot passed, `CiGhostOut`
  queues the ghost and the page-out refuses this pass with `desim in flight (urn ghosts N)`; `RcStep` now retries any re-cloud op
  in flight for 60 s (was NPC homes only). Per frame (`CiGhostTick` next to `UdTick`): off screen (`UcOnScreen`, camera only, also
  on the household home lot) -> EA `CancelAllInteractions` (ghost actions too), then UnloadDesim's `UdFade` (reset + EA
  fade-and-destroy). `Sim.Destroy` of a non-playable ghost runs EA's `ReturnToGraveCleanup` itself (`GhostCleanup(modifyHousehold:
  true)`, `CreateAlarmRequiredIdle`) [V, V-660-58h]; the description stays with the urn and is held on the next pass (§65.9). On
  screen: never popped; past 60 s `clouded-ids: ghost seen ceiling ... (lot stays)`. `UdKeepState` keeps no inventory for an NPC
  ghost (EA's return path keeps none either). A ghost standing on the unloading lot itself reaches UnloadDesim's `ClearArea` first:
  `UdStart` hands an urn ghost to the same wait (`CiGhostTake`, with `kCloudedStableIds`) instead of the Go Here walk-off and its
  2 s fade, and a waiting ghost holds its lot (`ClearArea` held count). Respawn: the release records whether the urn's alarm is EA's required-idle alarm
  (callback `CreateAlarmSpawnGhost`) and its hours left; page-in re-adds it with the hours left minus the hours out
  (`UrnAlarmAtIn`), or EA's `CreateAlarmSpawnGhost` once the idle is over: never a spawn the same night, always at the urn, the old
  position is never restored. Counters in the `ids` line: `ghosts <desims>/<gave up>`.
- **Reserve wiring (§65.8 managed half).** `CloudedNative.Reserve` icall; world load: op 0, then the mark ids of every born lot
  (`CiResWorld`); re-cloud: the page's ids after `OutWrite` ok (`CiResAdd`); page-in (`CiPageIn`, before the reattach): our ids of
  the lot leave the set (op 2), every native pair (ops 5..9, any lot) rewrites released refs and held urn ids (`Remap`), op 10;
  quit: op 0. Native absent or `ReserveIds=0`: no-op (op 13). Queue ini `Clouded.ReserveIds=1`, logRequire the native OK line.
  Shortcut: born mark ids come from this process session's mark (a fresh process has none: the remap is the backstop).
  Counters: `reserve <added>/<full> remaps N`.
- **Static holders.** The description walk has no static roots. After the re-cloud drop, every static field that can hold a game
  object (object, array or one collection level, 5,000 items) is read; one still holding a destroyed page object logs
  `clouded-ids: static dangling Type.field` (queue logForbid) and is pinned: later page-outs of a lot with a live object in a
  pinned field refuse (`static holder pinned`), fail-closed. Registries that EA's teardown clears are no holders (I-660-58j).
- **Houseboat units.** Native `OutWrite` writes `ext = 0`, so re-cloud refuses a unit member (port lot, houseboat lot, or a unit at
  the mark) with `recloud: houseboat unit lot=... refused (ext word not carried through re-cloud)` (`RcUnitRefusal`). Carrying
  the word needs a native row change (a `MarkExt` for paged rows): later.
- **Rabbit-hole lots** stay pinned in re-cloud: rh-live's `RhRecloudRefusal` / `RhRecloudDetach` / `RhRecloudRowBits` (§68.4 on
  `gaps/rh-live-1205`) are not on this branch; wiring them needs that merge (integration: call both in `RcOut` next to
  `CiOutGate`, carry the row bits, then lift `pinned: rabbit hole`).
- Selftest `cloudedidentity`: 16 new checks (ghost decide / step / respawn alarm, pair halves), 12 new glue checks (ghost order: EA cancel
  before the fade, no `Dispose(` in the step; reserve wiring order), 28/28 mutations killed (10 new, 1 changed). Build `ts3fixes.clouded-ids-1205b`
  (sha256 6cdeac86777d, commit 1add85fbe; native unchanged: `native.clouded-ids-1205`). Queue `clouded-ids-1205.json` repinned; SV repro gains the ghost step (camera away,
  night, `ghostout` -> cemetery re-cloud -> `ghoststate` held -> page-in -> idle alarm left > 0 -> +25 h -> spawn alarm -> `ghostspawn`
  at the urn; the spawn is forced through EA's `GhostSpawn` because the nightly spawn is a random roll). NOT ARMED.

## 71. Born cemeteries: where a world-file urn's dead Sim lives (2026-12-05; §71.6 built, NOT RUN)

Rodney 2026-12-05 ~11:00 PHT chose option B (urn lots born at world load, the dead Sims' descriptions held and served, links
reattached at page-in). Branch `gaps/born-urn-1205` (base `gaps/clouded-identity-1205` ba5db2812). Static pass done; the build
stopped at the context limit, plan in §71.4 and `docs/handoff/born-urn-1205.md`.

### 71.1 Where the description lives

- Every EA world file has one script graph, resource `0x06B981ED` (OBJS), beside the per-lot layers `0x4D1A5589` [measured:
  12 installed EA worlds, 14,600-56,062 records each]. Living households, their `SimDescription` / `Genealogy` /
  `Relationship` records and the persisted state of some objects (phones, books, fish bowls, a few doors) are in it. So W5 of
  §57 ("a world file has no save-wide stream") is wrong as worded; what holds is that lot records carry no index into it (below).
- Urns with a dead Sim inside are in the graph only in **Moonlight Falls**: 5 `UrnstoneHuman` records (+ 5
  `UrnstoneItemComponent`). Sunset Valley, Isla Paradiso, Oasis Landing, Twinbrook, Bridgeport, Appaloosa Plains, Starlight
  Shores, Sims University, China, Egypt, France: 0 urn records [measured, V-660-60a]. Store worlds are not installed here.
- The description is not in the urn's lot record and not in its own resource: it is a record of the global graph, referenced
  from the urn logic's `DeadSimsDescription` field. Its relationships and family-tree links are separate records of the same
  graph, linked from the living Sims' side as well.

### 71.2 How EA deserializes and binds it at a world-file load [verified, managed decompiled]

- `LoadSaveManager.BeginLoadObjects` runs one `PersistReader.Load` over the whole OBJS stream: every record, the dead Sim's
  description, genealogy and relationships included, is built in that one call, whatever native records the layer loads later
  create or skip. `EndLoadObjects` runs `ExecutePostLoads` and drops the reader.
- World-file script objects pair with their native objects by ObjectGuid, not by record index: `ScriptObjectGroupData`
  (`mObjects`, `mObjectGuids`, `mTaskIndices`) -> `ScriptObjectGroup.Load` -> `AttachObjectPostLoad(obj, guid)`; then
  `Gameflow.ObjectGroupLoaded` calls `Simulator.AddObjectPostLoad(logic, guid)` per attached `IScriptLogic` (new
  `ScriptProxy`, `SetLogic(postLoad: true)`, `Simulator_AddObjectImpl` `0x76CC70`), and on a 0 result again with
  `InvalidObjectGuid`. A search of every MF resource for the 5 urn record indexes as u32 found none [measured], consistent
  with no index in the lot records.
- Side effects that need the urn object: only `Urnstone.OnLoad` (`DeadSimsDescription.Fixup()` when no Sim; horse ghost
  return alarm) and the ghost alarm (`mGhostAlarm`, `CreateAlarmSpawnGhost`). Relationships, genealogy and memories are graph
  records that exist without it; the lookups that find a dead Sim through urns are the ones §65.9 already serves from the held
  set (`SimDescription.Find`, `GetHomelessSimDescriptionsFromUrnstones` -> `GetSimDescriptionsInWorld`, the purge roots).

**Consequence:** option B needs no deserialize of our own. EA already builds the description at every world-file load; for a
born urn it is stranded on the urn logic that has no native urn to bind to.

### 71.3 What happens to a born urn's logic today, and the gaps

- **[V] V-660-60c (closes I-660-60a, Steam 1.67 headless Ghidra):** `0x76CC70` -> host `0xD77920` registers the stranded logic
  script-only under its own guid, without reading the native object map; a fresh id is never used (0 only when the id is already a
  proxy). `ReserveId` reads only the native map, so the page-in create succeeds, but its proxy add under the same id is refused
  (`0xD74300`): the urn would come back with no script half. So the design is **park**, not attach (§71.6).
  Old text kept: I-660-60a [inferred, `0x76CC70` not read]: with no native object for the guid, `AddObjectImpl` either registers a
  script-only urn under that guid or fails and `Gameflow` adds it under a fresh id. Either way the old logic, with its
  description, is a live script-only urn. Then (a) urn queries find it (vanilla-looking by accident), (b) the page-in stream
  create of that guid fails in `ReserveId` (id live, §65.1) and the urn never comes back natively, or (c) with a fresh id, the
  page-in adds a second urn (fresh logic, `OnStartup`, no description, I-660-60b) beside the script-only one. Never two
  descriptions, but a twin urn. Today the mark pin (`ClassifyHooks` H7 + `CldPinOf` "urnstone") keeps every urn lot loaded, so
  none of this runs.
- Gap list for a born cemetery (brief item 3):

| reader | via the urn object? | answer while born |
|---|---|---|
| ghost spawn | yes (`mGhostAlarm` per urn) | no ghost while out, as §65.9 for unseen; alarm re-created at page-in when the stranded logic had one. A household Sim visiting pages the lot in first (born page-in on arrival) |
| mourn / pray at grave | object interactions on the lot | not reachable while the lot is out (no object to target), same as any born object |
| grim reaper | `GrimReaperSituation.mGrave` / `LastGraveCreated` are new urns made at a death | not affected: a born urn is never a new grave |
| science lab | `ScienceLab.mUrn` reads inventory urns | not affected: an inventory urn keeps its lot pinned (below) |
| travel / world-builder claims | `GameStates` pending lists; `WorldBuilderDeath.ClaimedGrave` | born only on world-file loads (no travel pending); a claimed urn keeps the pin |
| haunted buff | `BuffInstanceHaunted.mUrnStone` | arises in play only, after the page-in; re-cloud stubs it (§65.9) |
| memories, family tree UI | `SimDescription` + `Genealogy` records | unchanged: graph records, live without the urn; `Find` served from the held set |
| story progression, homeless list | `GetSimDescriptionsInWorld`, purge roots | served by the §65.9 hooks from the held set |
| `DoesUrnstoneExistForSimDescriptionId`, `IsSimDescriptionIdUnique`, `FindGhostsGrave` | urn queries | not served (as §65.9) [inferred safe: id clash 64-bit; no ghost out at world load] |

### 71.4 Plan (built as §71.6; step 2 became park + destroy, step 3 transplant by guid)

1. Mark (game 1): lift the urn pin in `ClassifyHooks` (new `CloudedCore.UrnLift`, cache context bit 8) and in `CldPinOf`
   only for an urn that `UrnDecide` would release: not in an inventory, no claiming Sim, no ghost out, not player scope.
2. World load (`CbWorldLoaded`, born lots > 0): walk every script object group's `AttachedObjects` (reflection on
   `ScriptCore.LoadSaveManager.mObjectGroups`, fallback `GetGlobalObjectGroup`). An `Urnstone` logic whose guid is in a born
   lot's mark ids (in-process) or that is not bound to a native object (fresh process [inferred test]) is stranded: hold its
   description and the logic itself as the field template (key = guid, lot = mark lot or 0), set its `DeadSimsDescription`
   null, destroy it when live (Dispose then skips `SimDescription.Dispose`), detach it from its group. Duplicate guard (pure
   core, selftest + mutation): one held entry per `SimDescriptionId`, never one that a live urn already holds.
3. Page-in: `CiUrnsReattach` also takes the lot-0 list; a born entry copies the template's persisted value fields onto the
   fresh urn (epitaph, time of death, original household, plaque, ghost hour; not alarms, effects, broadcasters), then the
   §65.9 steps (description, `Fixup`, ghost alarm, material).
4. Scope: the held born descriptions are dead with no household and no Sim, so `DeadDescPlayer` calls them non-player once a
   household is active; before that (unknown) they are only held and served, unchanged. A player-scope one pages its lot in.
5. Queue `clouded-bornurn-1205` (Moonlight Falls, the only world with urn records, + SV as a 0-urn control): game 1 vanilla
   hash of every dead Sim's relationships / genealogy; game 2 born: same hash at load, after cemetery page-in, after
   save / reload; no twin urn, no duplicate description.

### 71.5 Lots gained and decision for Rodney

- Lots gained: Moonlight Falls only, at most the lots holding its 5 urns (lot mapping needs the guid list of
  `ScriptObjectGroupData` decoded or the game-1 census; likely 1 cemetery lot [inferred]). Every other installed EA world: 0
  from dead Sims. Empty decorative urns (no description), if any world places them, would also stop pinning their lot; their
  count needs the lot-layer class decode or the census.
- Born applies to world-file loads (new games) only; dead Sims made in play live in saves, and save loads are never born
  (§51.4). Those cemeteries are re-clouded after load by §65.9. **Decision:** build §71.4 for one MF lot, or keep the mark pin
  and rely on re-cloud for cemeteries.

### 71.6 Built: park and transplant (`kCloudedBornUrns`, default off, needs `kCloudedStableIds` + cloudedborn; NOT RUN)

Branch `gaps/born-urn-1205`, own file `CloudedBornUrn.cs`, pure rules in `CloudedIdentityCore` (`BornDescPlayer`, `BornStranded`,
`BornHold`, `BornFieldCopies`; selftest `cloudedidentity` + 9 mutations). Build `ts3fixes.clouded-bornurn-1205`.

1. **Mark:** `CloudedCore.UrnLift` (hook cache context bit 8) drops the type-level urnstone pin; each urn decides in the census loop
   (`BuMarkHold`): `UrnDecide` with `BornDescPlayer` (a dead description with no household and no live Sim is non-player even before
   a household is active, it is only held unchanged; any other shape keeps the §65.9 rule, unknown = household), an inventory urn,
   a claimed grave, a ghost out, a haunt (any Sim) or travel keep the pin.
2. **Born world load** (`CbWorldLoaded`, born lots > 0): every `Urnstone` attached to a script object group (`ScriptCore.LoadSaveManager
   .mObjectGroups`, reflection) whose guid has no native object (`Objects.IsValid`, native map only) or is a born lot's mark id is
   parked: claimed grave kept (Dispose would destroy the claiming Sim), ghost alarm removed from the `AlarmManager` (the field keeps
   its value), `DeadSimsDescription` set null, detached from its group, `Simulator.DestroyObject` (script-only: disposed and erased
   at the next script tick). Its description is held in `sCiHeld` (the §65.9 lookups serve it) unless the duplicate guard refuses
   (`BornHold`: one per dead Sim id, never one a bound urn holds). Other stranded classes are only counted (I-660-60c).
3. **Page-in** (`CiUrnsReattach` -> `BuReattach`, by guid, so a fresh process needs no lot map): the urn the page-in made under
   the guid gets the parked logic's own persisted value fields (`BornFieldCopies`: declared on `Urnstone`, value type or string,
   never `AlarmHandle`), the description, `Fixup`, the ghost alarm when the world file had one (else a creation alarm is removed),
   its material.
4. **Save** (`DisposeSaveHook`): parked logics are attached again with their description, and their dead proxy reports the guid
   (`ScriptProxy.mObjectId`, reflection) so `ScriptObjectGroup.Save` writes what vanilla writes; detached again after the write
   (`CbStep` while `SaveGameInProgress`). The reload strands and parks them again. No mod data in the save.
5. **Harness:** `CloudedBornCheck("urnsref")` / `("urns")`: hash of every dead Sim's relationships (other id, liking, LTR) and
   family tree (parents, children, spouse, siblings) over live urns + held, alarm count, ghosts out, per-lot urn map, compared
   with the game-1 reference. Queue `clouded-bornurn-1205.json` (MF + SV control, dry-run clean, NOT ARMED), repros
   `clouded-bornurn-mf` / `-sv`.

Risks: the field copy and save attach run on a disposed logic (fields only); the save's detach waits for `CbStep` (a save from a
paused game detaches at the next live step); store or custom worlds with other urn classes (`IUrnstone` not `Urnstone`) keep the pin.

## 64. Born lots: stranded script state of every object, not only urns (2026-12-05; §64.5 built, NOT RUN)

Brief: I-660-60c says every object with saved script state on a born lot is stranded like the urn. Branch `gaps/born-script-1205`
(base `gaps/born-urn-1205` e034317aa). Result: the risk is real but small and **the binding path differs from §71.2/§71.6**, which
changes the urn fix too. No `kCloudedBornScriptState` code was built: its design depends on the new path (§64.4).

### 64.1 Two binding paths for world-file script records

- **Group-attached objects** (`ScriptObjectGroupData.mObjects` / `mObjectGuids`, `Gameflow.ObjectGroupLoaded` -> `AddObjectPostLoad`,
  the path V-660-60c read): decoded in all 14 installed world files, the one global group holds 17-167 entries and they are only
  `Household`, `SharedFamilyInventory`, `SharedFridgeInventory`, the meta objects (`HomeMetaObject`, `WorkMetaObject`,
  `GardeningMetaObject`), `SimClockUtils`, `Camera+PersistedData`, `Lot+SavedData`, `PersistStatic`, a few situations [measured,
  V-660-64a]. **No lot object is attached, no urn**: Moonlight Falls' 97 entries hold 0 `Urnstone`. So `BuWorldLoaded`'s walk of
  `AttachedObjects` finds no urn to park (`stranded 0`, `other 0`) [inferred from the decode; the bornurn queue's world-load line
  will show it].
- **Lot objects** bind by stream index: native calls `LoadSaveManager.BindLoadedObject(proxy, index)` (no managed caller; it takes
  `mObjectGroupReader[index]` and `proxy.Load(logic)`), then `ScriptProxy.PostLoad` -> `logic.Init(postLoad: true)` [verified,
  managed decompiled; V-660-64b]. The reader lives from `BeginLoadObjects` to `EndLoadObjects` only (`ExecutePostLoads`, then
  `Dispose`, `mObjectGroupReader = null`) [verified]. The native caller that passes the index was not read.

### 64.2 What a born skip does to a lot object's record [inferred, I-660-64a]

The skipped native record never calls `BindLoadedObject` for its index, so its logic is never bound, gets no proxy and no `Init`.
It is not registered script-only (that is the group path only). After `EndLoadObjects` it lives only as long as something in the
graph references it: Moonlight Falls' 5 `UrnstoneHuman` records are reached only through the global `AlarmManager` (`Lot+SavedData`
-> `AlarmManager` -> the ghost alarm's callback) [measured, reach walk of the MF graph], so their ghost alarms stay queued on
proxy-less urns. Records nothing references are collected with the reader. The page-in object is created after the reader is gone,
so it gets fresh logic (`OnStartup`, defaults), as I-660-60b says for urns. Vanilla relies on the record: every world-file lot object
is bound to its record and `Init(postLoad)` runs on the saved state; no class resets on a world load in vanilla [inferred, nothing
re-creates bound state].

### 64.3 Objects affected per world (`node tools/clouded-world-scan.ts --script-halves --desim --ownables --world-types --atlas ..`)

Standalone records = GameObject script records that no Sim, household, description or inventory reaches (household-owned items, such
as phones, laptops, books and fridge food, ride with their Sims on occupied homes, never born). Counted against instances on lots the
mark (hook classifier) would let be born. `(bound)` = the class has more instances than records; which instance owns a record needs
the native index (not decoded), so the count is an upper bound [measured, V-660-64c].

| world | affected (upper bound) | classes on born lots |
|---|---|---|
| Starlight Shores | 29 | SculptureTableCowPlant 25, SculptureVaseOrchids 2, SculptureVaseSunFlower 2 |
| Sims University | 6 | SculptureVase* 4, Football 1, SculptureWallLifePreserver 1 |
| Sunset Valley | 4 | FishBowl 1, DoorSlidingPatio 1, DoorFrenchTwoTile 1, DoorSingleStenciledGlassMission 1 |
| Moonlight Falls | 0 (5 urns once `kCloudedBornUrns` lifts their pin) | UrnstoneHuman 5 |
| 10 other worlds | 0 | standalone records only on pinned lots (rabbit holes, RelicStoreRegister on vacation venues, MovieSet, houseboats) |

Starlight Shores carries 34 records each of 13 gift-like classes (sculptures, cake, juice, toys); they look like a per-lot set,
likely store or gift contents [inferred]. Sunset Valley's 82 `FishBowl` records vs 3 lot instances: most bowls are reached through a
path the owner walk does not name (inventories of a class not in its list) [inferred]; the bound stays 1.

### 64.4 What a fix must do instead (design, not built)

1. **Capture while the reader lives.** The stranded logics exist only inside `mObjectGroupReader`; by `CbWorldLoaded` it is gone.
   A capture needs a step between `BeginLoadObjects` and `EndLoadObjects`: either native (ts3native hook at the born skip: keep the
   skipped record's script index; then a managed call reads `mObjectGroupReader[index]` before `EndLoadObjects`), or managed with a
   reflection read of the static `mObjectGroupReader` from a step that runs inside the load (none of ours does today).
2. **Urns without a capture:** walk the global `AlarmManager` for alarms whose callback target is an `Urnstone` with no proxy
   (`Proxy == null`); that is the stranded urn with its description. This replaces the `AttachedObjects` walk of §71.6 step 2 and
   needs no native change. The same walk finds any other stranded logic that keeps an alarm.
3. **Page-in:** match by the native record's object id (the index map from step 1 gives id -> logic), copy the record's persisted
   fields onto the fresh object, run `Init(postLoad)`-equivalent steps per class (urn: §71.6 step 3).
4. **Saves:** vanilla writes a lot object's logic through its proxy; a stranded record has none, so a save before page-in writes the
   fresh-default object only after page-in, and nothing for a still-born lot (the lot layer of a born lot is the world file's, §51.4).
   No mod data needed.
5. **Census check:** a per-object script-state hash (persisted instance fields of the logic, order-free) in the round-trip census,
   game 1 vanilla vs game 2 born after page-in. Not built.

**Decision for Rodney:** the gain is at most ~40 objects in 3 worlds (doors, sculptures, one fish bowl) plus MF's 5 urns. Options:
(a) build step 2 now (urn fix that works, small), keep a pin for the standalone classes of §64.3 (a lot holding one stays loaded:
SS <= 25 lots, SU <= 6, SV <= 4); (b) build step 1 (native index capture) for the generic fix.

### 64.5 Built: option (b), generic hold and bind (`kCloudedBornScriptState` + `[Clouded] KeepScriptState`, both default off; NOT RUN)

Brief 2026-12-05 PM: Rodney ruled out (a) (terrain only, no kept objects). Native read (Steam 1.67, headless Ghidra) [verified unless marked]:

- EA queues every lot object's (id, stream index) in `ScriptComponent_LoadFromStream` `0x950280` via `0x94FCE0` (call `0x9503F3`), and one
  drain `0x94EF80` (from `0x94F3BF`, loader slot +0x10, `0x936D70` at `0xC67E26`) binds the whole queue (Bind wrapper `0xD7EC50`, host
  +0x1624) and then calls `EndLoadObjects` (`0x94F109`), after every lot (V-660-71). `OnObjectGroupsPostLoad` (`0xC6D36E`) runs after End
  (V-660-72), so no managed event sees the reader with binds done.
- A page-in builds an I/O set with no OBJS stream: the queue is filled and freed, never drained (I-660-83). So today a born record
  with saved state comes back with **no logic at all**, not with defaults (corrects §64.2's "fresh logic"). Index < 0 records get fresh
  logic by class name (`0x9501B0`), which is why most page-ins look fine. The index a page-in reads equals the world load's (same
  record bytes; I-660-84).

Build (branch `gaps/born-script-1205`, `CloudedBornScript.cs`, pure rules in `CloudedIdentityCore`, selftest `cloudedidentity` 35/35 mutations):

1. **Capture, managed, no native hook:** `LoadSaveManager.ObjectGroupLoaded` fires inside `BeginLoadObjects` with the reader set; we add one
   extra table to the reader holding a sentinel `IPersistPostLoad`. `ExecutePostLoads` (inside End, after the drain) reaches it last: every
   `GameObject` record with no proxy, never a `Sim` (`ScriptHold`), is held by stream index. Memory only.
2. **World loaded:** the hold stays only on a born new game (`GameStates.IsNewGame`, born lots > 0); a save load drops it (its indexes are
   the save's). Orphan alarms: every timer whose owner or callback target is a held logic is cloned (same absolute time) and removed
   (`AlarmPark`); MF urn ghost alarms are this case. A held urn's dead Sim is served by the §65.9 lookups (duplicate guard of §71.6).
3. **Page-in:** native `[Clouded] KeepScriptState=1` redirects the queue call `0x9503F3`: during our page-in of a plain born row it records
   (id, index) (512 max); refill (-2) and page-file (-3) rows record nothing (`ScriptBind`). ts3fixes `BsBind` (after `PageIn` rc 0, before
   the census/ids steps) binds each held index with `Simulator.AddObjectPostLoad(logic, id)` (new proxy, `Init(postLoad: true)`), puts the
   parked alarms back, stops serving the urn's description, frees the entry. [inferred] that the post-load add links the proxy to the
   existing native object as the drain's Bind wrapper does (it registers by id; V-660-60c read the opposite order only).
4. **Save while born:** a held logic has no object, and the reload cannot rebind it (a save load has no world-file reader), so
   `DisposeSaveHook` pages every born lot left in while anything is held (`BsSavePageIn`); the save then holds what vanilla holds.
   shortcut: the index -> lot map is unknown before a page-in; a mark-time map would limit this to the holding lots.
5. **Urns:** with `kCloudedBornScriptState` on, `BuWorldLoaded` stands down (its group walk found 0 anyway, I-660-64a); urns bind through
   step 3 with their own description and alarms (EA's `OnLoad` via `Init(postLoad)`). `BuUrnsOp` counts held urns' parked alarms.
6. **Census:** harness ops `scriptref` (mark game: hash of every marked lot object's persisted value fields, `HashField`/`FieldHash`,
   order-free) and `script` (born game: each bound object vs its reference; equal / differs per class / gone).

Not done (handoff `docs/handoff/born-script-1205.md`): native selftest + registered native build (a game job ran all session), the
queue `clouded-bornscript-1205.json` with its repros and regex cases.

## 75. Re-cloud on demand (2026-12-04, design + RC1 core, static; NOT RUN)

Rodney 2026-12-04 (memory `recloud-on-demand`, Atlas docs/071): a loaded lot can be paged back out under fog and page in on
approach like a born lot. Difference from a born lot: the page is the lot's **current** state (player and NPC changes), so it
comes from a page file, never from the world file. Branch `feature/recloud-1204` (from `bugfix/clouded-born-mark-1204` 20c6218b1).

### 75.1 Reuse: Atlas P1 page-out is the code, moved here (option a, §3)

Atlas P1 (Atlas `native/atlas/pagedlots.cpp` `OutBegin` :413 / `OutWrite` :463 / `In` :584, `mods/atlas/src/PagedLots.cs`
`Out` :1152, `Seed` :1259, `PageMarshaler` :341, `Drop` :1317, `Detach` / `Reattach` :1093-1150, `Verify` :1622, `PageSetCore.cs`)
is the only page-out implementation. It moves into ts3native `clouded.cpp` + ts3fixes the way born.inl did (§9): Modernization
owns it, Atlas calls it through `ts3native_clouded` and deletes its copy. Nothing is rewritten [verified, Atlas origin/main b7cbf13].

What EA's own path offers [verified in Atlas code + docs/016; addresses Steam 1.67]:
- **Write**: EA's per-lot object-layer save, the lot vtable slot `+0x28` (`0xC6F520`, the inverse of the `+0x24` load the born
  page-in uses), into a fresh DBPF package (`0x4A8F70`) with a writer set (`0x7D3F70`, mode `0x936DB0(set, 0)` = per-lot tables),
  script save cycle `0x94ED90` (managed `BeginSaveObjects`), resource table `0x7D6710` in group `0x00F0B54D` keyed by lot id.
  `lot+0x75` cleared so no group record is written (docs/016 §6.4). This is the same serializer EA's travel / save writer calls per lot.
- **Read**: the exact page-in this branch already runs for born lots (`ClPageInImpl`: context, set, table `0x7D71C0`, slot `+0x24`,
  names `0xC71740`, scene add `0xAC1130`), with the page file as the package instead of the world file.
- **Destroy**: managed `GameObject.Destroy` per object (EA's own teardown removes autonomy entries, broadcasters, effects, alarms,
  routing footprints and the object from the lot's lists, as a lot reset does).

### 75.2 Holder checklist for page-out

| Holder | Handling | Source |
|---|---|---|
| Lot objects (native lot vector) | written by `+0x28`, destroyed by `Destroy`, vector must read 0 after | P1 `OutWrite`, `Drop` |
| Terrain ponds (`LotPond`) | kept beside the page (made outside the layer, §16); counted in the census as for born lots | §16, `CloudedCore.KeepBeside` |
| Script spawns / `EnsureLotObjects` placeholders | page includes them (they are current state); after the drop `EnsureLotObjects` may re-add placeholders: the -7 path (`CbClearEnsure`) destroys them before page-in, as born | §13, §17 |
| Inventories (object inventories on the lot) | P1 page set: contents of an inventory on the lot ride in the page; a lot object in a **Sim's** inventory is never paged (refused per object) | `PageSetCore.cs`, P1 rerun1 169 vs 167 |
| Slotted children / parent chains | `Detach` before write, `Reattach` after page-in (kept slotted objects outside the lot) | `Detach` / `Reattach` |
| Script fields of outside objects referencing lot objects | instance-field walk after the drop (`Dangling`): any outside reference to a paged object = re-cloud must not have run; refused before the out by `SimRefers` / `ScriptRefers` and the per-object scan | `Verify` :1673 |
| Script statics referencing lot objects / outside objects referenced by lot objects | tokens: `Seed` puts every outside object, Sim, SimDescription, household and static in EA's writer `mVisited`, `PageMarshaler` answers them as tokens and resolves them at page-in; an unresolved token fails the page-in | `Seed`, `PageMarshaler` |
| Routing footprints, effects, broadcasters, alarms, autonomy lists | EA `Destroy` removes, EA load (`OnStartup` / `PostLoad`) re-adds | docs/007 :166 [verified Atlas] |
| Static `ReactionBroadcasterParams` | **open**: copied, not tokenised (Atlas docs/020 §7) | design question D2 |
| Script message scope (`0x7D2DB0`, `0xB22B00`) | **open**: not mirrored (Atlas docs/020 §7) | design question D2 |
| World-lot tree | the lot shell stays (only its object layer goes); `ClFindLot` walks it | `ClFindLot` |
| Sims' references (interactions, routes, home lot, roles, situations, services) | never re-cloud (21.4); NPC homes are refused by "a Sim refers to the lot" until far-Sim | `CloudedCore.RecloudDecide` |
| Imposter dirty byte `lot+0xBA` | saved and restored around the out and every save (`ClSavePre` already covers set lots) | P1 `Imposter`, §4 |

### 75.3 Page file and the save path

- **Name**: `ts3native\lw\clouded\<world key>\<game guid>\page.<lot id 16 hex>.<generation 8 hex>.pkg` (+ the Atlas 64-byte
  `PageHeader` 'ATLP' v1 sidecar `.hdr`: lot, generation, world hash, game guid, sim ticks, link stamp, length, CRC-32, object
  count, census hash). Pages are immutable: a new generation per re-cloud.
- **Keyed like the born manifest**: by game guid, beside `born.<ticks>.txt` in the same folder. Save-as and rename keep the guid,
  so the page follows the game, never the save name [inferred from the manifest keying, §9; checked by the repro's save-as-free
  reload only].
- **Manifest row**: a re-clouded lot is a row of the born set with flag `CL_PAGED` (16 since §66; was 8) and its generation as a 6th column
  (old 5-column rows read generation 0). The save writes the lot as it is in memory (empty, or ponds / placeholders = foreign);
  the row names its page. Reload: `ClReloadTakes` as for born rows; a changed world file refills born rows only (`ClPlanFlags`):
  a paged row's source is always its page file. **Built** (selftest `--clouded`).
- **Prune**: `ClPrunePages` after each manifest write deletes a page that no kept manifest (newest 5, plus every manifest with a page since §66 R5c) and no live row names; an
  unreadable manifest keeps every page. **Built**.
- **Save while a page-out is in flight**: refused (the script save cycle is open, Atlas `AtlasSaveBlock`); the page-out takes one
  frame and runs only from the harness op or a trigger, never during a save (`wm+0x45`).
- Nothing goes in the `.sims3`. A save loaded without the mod keeps the lot as saved (empty shell): the trade Rodney accepted for
  born lots (§19.4) now covers player changes too. **Decision for Rodney (D3)**: acceptable for re-clouded lots?

### 75.4 Never re-cloud (`CloudedCore.RecloudDecide`, built)

World lot; unknown active household (unknown scope = household); active lot; household home and property; houseboat; a Sim on the
lot; near a household Sim (250 m rectangle distance) or the selected Sim; a Sim, role, situation or service refers to the lot
(NPC homes included); an object in use; an interaction targets the lot or its objects; a route ends on or crosses it. Any unknown
fact refuses. Pins, residential, venue type and future world do not matter (the page is current state, not the world file).
Per object (P1 `ObjectsRefusal`): no script proxy, a Sim, in use, held by a Sim, in a Sim's inventory, current lot elsewhere,
parent chain too long, unknown class scope. These are the never-list, not stopgaps: each names a Sim-side holder that stays live.

### 75.5 Triggers

1. RC1: harness op `CloudedBornCheck("recloud:<lot id>")` and `("recloud-in:<lot id>")` (switch `cloudedrecloud`, tuning
   `kCloudedRecloud`, default off).
2. Later, default off: memory pressure (`[MemDiag]` budget), distance from every household Sim > 3 x FarM.

### 75.6 RC1 status

Built (this branch): never-re-cloud rule + selftests and one mutation per rule (each FAILs `cloudedcensus`); native page rows,
page-name parse, page-keep and plan rules, `ClPrunePages`, selftest `--clouded` and mutations. Counter slots reserved:
ts3fixes 2006-2011 (re-clouds, page-ins ok, page-ins differ, refused, page files written, page files read); ledger §666.

NOT built (handoff `docs/handoff/recloud-rc1b-1204.md`): the move of P1 `OutBegin` / `OutWrite` / page-file `In` into
`clouded.cpp`, and of `Seed` / `PageMarshaler` / page set / `Detach` / `Reattach` / `Drop` / `Verify` into ts3fixes; the harness
ops; build registration; repro `recloud-sv` and queue `recloud-rc1-1204.json`. Reason: ~1,000 lines of port that has never passed
an out / drop / in / equal round trip in game (Atlas P1 rerun1-1204: 169 vs 167, inventory paged inline, fix not rerun), larger
than this agent's context budget; a queue pinned to a build that does not exist cannot dry-run.

### 75.7 Design questions for Rodney

- **D1 (tokens across a reload)**: answered in §75.9 (ids survive for objects in memory at save; Sims key on `SimDescriptionId`). Original question: `PageMarshaler` tokens name outside objects by id. A page written before a save and read after
  the reload needs the same ids. EA keeps object ids across a save [inferred, docs/51 §666]; the repro's save/reload step is the
  proof. If ids change, the page needs the save's id map (a second sidecar).
- **D2 (two open holders)**: static `ReactionBroadcasterParams` and the script message scope are not handled by P1. Options:
  (a) tokenise both in `Seed` (preferred: no refusal), (b) refuse lots holding a broadcaster with static params (a stopgap, not
  allowed). RC1b does (a) or stops.
- **D3**: a save loaded without the mod loses re-clouded lots' content (player changes), not only world-file content.

### 75.8 RC1b managed half (2026-12-05, static + offline selftest; NOT RUN)

Branch `feature/recloud-1204`. Atlas P1 page-out script half (Atlas origin/main b7cbf13 `PagedLots.cs` + `PageSetCore.cs` with
the option-B inventory fix 4a42969) moved into ts3fixes: `mods/ts3fixes/src/CloudedRecloud.cs` (game side) and
`RecloudCore.cs` (pure). Switch `cloudedrecloud`, tuning `kCloudedRecloud` (default off). Atlas later calls this copy.

- **Out** (`CloudedBornCheck("recloud[:<hex id>]")`): live facts -> `CloudedCore.RecloudDecide` (household, selected Sim,
  unknown scope refuse; `SelectedNear`, `ObjectsInUse`, `OpenInteractions`, `PendingRoutes` filled here, the household reference
  walk folds into `SimRefers`), per-object refusals as P1 `ObjectsRefusal`, page set, `OutBegin` -> `RcSeed` on
  `ScriptCore.LoadSaveManager.mObjectGroupWriter.mVisited` -> `OutWrite(count, census, same)`; a managed exception in Seed ends
  the cycle through `OutAbort` (native contract, lot untouched). Then detach kept objects and `Destroy` the vector; any outside
  or kept object destroyed, or objects left, sets the sticky damaged flag. Log `recloud out lot=<id> objects=<n> census=0x.. same=0|1 kept=..`.
- **In**: the born page-in (`CbPageIn`: must-load, `recloud-in`, the save); the fill never takes a re-clouded lot. After script
  init `RcFinish` reattaches kept objects and compares the native-vector `id:class` census with the census at re-cloud:
  `recloud in lot=<id> census=equal|differs ...`; `unresolved=` / `Dangling=` appear only when non-zero.
- **D1** (tokens): one function (`RcTokenFor` / `RecloudCore.TokenKind`): Sims by `SimDescriptionId` (docs/51 I-666-4),
  descriptions by `SimDescriptionId`, households by `HouseholdId`, lots by `LotId`, other objects by `ObjectGuid`.
- **D2**: static `ReactionBroadcasterParams` are tokens at any depth that matters: a static field of type RBP (as P1) and, new,
  an RBP held in an instance field of a static object (`WashingMachineTuning.kRudeAwakeningParameters`,
  `IncenseHolderTuning.kBroadcasterParams`, `MinorPetTerrarium.Tuning.kMournReactionBroadcasterParams`,
  `FireworksBase.Tuning.kWatchFireworksBroadcasterParams`, `BuffBaseTan.Tuning.kTanReactionBroadcasterParams`: the five
  instance RBP fields in the script DLLs [verified, script read]) as token kind 8 (type, static field, instance field).
  `ReactionBroadcaster.BroadcasterParams` is a persisted public field [verified], so without the token the page held a copy.
  Script message scope: it is a native page-in step; `AddLotObjectsToScene 0xAC1130`, which the born page-in calls, opens it
  itself (docs/50 [verified]); the outer scope of `Lot_LoadObjectLayer` and `0xB22B00` belong to native. No managed handler for
  message ids `0x4C55E8C` / `0x4C55EFA` exists in the decompiled ScriptCore / SimIFace / gameplay DLLs (searched hex and decimal).
- **D3** (save): `DisposeSaveHook.SaveHook` (installed always by `Apply`, not under its switch) calls `RecloudSavePageIn` before
  `SaveOrig`: each re-clouded lot whose row is a page (`PagedState & 8`) pages in synchronously (yields for script init when the
  save runs in a task), reattach + census check, `recloud save page-in lot=<id> objects=<n> ms=<t>`. Unchanged =
  `RecloudCore.Unchanged`: census at re-cloud equals the census recorded when the lot's born check passed this session, and no
  kept object (a kept item would be saved beside a world-file copy of its container); unchanged lots pass `same=1` and stay clouded.
- **169 vs 167**: `RecloudCore.Token` makes every non-vector kind a token (kept inventory never inline) and the census reads the
  native lot vector only (`RcCensus`), so kept inventory objects are outside both the page and the count; selftest
  `tools/selftest/recloud` (49 checks, 10 mutations each FAIL, one is the pre-option-B Seed).
- Counters 5230-5235 (re-clouds, page-ins ok, page-ins differ, refused, page files written, page rows paged in): the
  registry tool's 2006-2011 are `ageupswap` / `outfitwaitpoll` slots in code, so a free block under `kCounterSlots` 5320
  (outside Dalexlol's far block) was reserved by hand in `registry-reservations.json` + docs/registry.md; the 2006-2011 rows are released.
- Repro `recloud-sv`, queue `tools/harness/queues/recloud-rc1-1204.json` (correctness; build pins are placeholders).

### 75.9 RC1b native half, D1 answer, builds (2026-12-05, static + selftest; NOT RUN)

- **Native** (`clouded.cpp`, moved from Atlas `pagedlots.cpp` `OutBegin` / `OutWrite`): internal calls on `Ts3Fixes.CloudedNative`
  `OutBegin(lo, hi)` (0; -1 switch off or a page-out open, -2 no world or a save running, -3 no lot, -4 no object layer,
  -5 no objects, -6 no guid / folder, -7 page-in in flight, already clouded or set full, -8 no free generation, -9 package,
  -10..-13 script context, -99 fault), `OutWrite(count, census, same)` (0; -1 nothing open, -20 cycle did not end, -21 package
  incomplete or set full, -22 rename, -23 header, -25 lot left the world, -99), `OutAbort`, `LotObject`, `Imposter`,
  `PagedState` (flags: 8 paged, 16 same). Page `page.<id>.<gen>.pkg` + 64-byte `.hdr` (CRC-32, length) in `ClDir()`;
  `ClPageInImpl` takes the page for a `CL_PAGED` row (header check instead of the world-file size/time). A `CL_SAME` row is
  written as a plain 5-column born row (`same` is ignored when the set has no `.world` source). Save backstop: a paged row still
  clouded at save keeps its page and logs `clouded: save kept paged lot=..`. Addresses re-read with capstone on Steam 1.67:
  writer `0x7D3EC0` / `0x7D3F70` / `0x7D4420`, table save `0x7D6710`, set mode `0x936DB0`, script save begin `0x94ED90` and
  end `0x94F3D0` (vtable +0x1C, `ret 4`, new: used by `OutAbort`), lot save `0xC6F520`, package `0x4A8F70` (docs/68 row).
  Selftest `--clouded`: page name round trip, next generation, `CL_SAME` rows as born rows, header CRC; 5 mutations FAIL.
- **D1 (object ids across save/reload)** [verified, static]: EA's lot load (`0xC70320` -> `ObjectService_CreateFromStream
  0x939B60`, call `0xC71067`) reserves each saved object's own id (`0x9399F0`); no old-to-new map. Ids survive only for objects
  in memory at the save; a script create after load draws a random id (`0x939680`), so a Sim instantiated after load gets a new
  `ObjectId` [inferred, I-666-4]. EA links objects inside a save by `PersistWriter` table index, never by id. Tokens therefore
  key Sims and descriptions on `SimDescriptionId`, households on `HouseholdId`, lots on `LotId` and only plain objects on
  `ObjectGuid` (docs/51 I-666-1 now verified for the load path). With D3 a page is read after a reload only in the backstop case.
- **169 vs 167 (Atlas P1 rerun1-1204)**: cause [verified in atlas.log, mechanism inferred, Atlas `docs/handoff/p1-inventory-page-set-1204.md`]:
  inventory contents are not in the lot vector, so the page writer wrote each content object inline as a script record with no
  native object; after page-in EA's inventory fix-up dropped those unbound copies into the world on the lot (`ComputerLaptop`,
  `UberBoxPedestal`: 167 -> 169 during init). Fixed in the moved code: kept inventory / slotted children are tokens (stay live,
  reattached), the census counts the native vector only.
- **Counters** 5230-5235 (§75.8). **Builds**: `native.recloud-rc1-1204`, `ts3fixes.recloud-rc1-1204` (kCloudedBorn,
  kCloudedVacant, kCloudedRecloud True) in builds.json. **Queue** `recloud-rc1-1204` (repro `recloud-sv`): correctness, dry-run
  clean, NOT armed.
- **Risks**: "unchanged" = the `id:class` census equals the born-check census: a move-only NPC change on a re-clouded lot counts
  as unchanged and is refilled from the world file at reload. The save page-in waits for script init inside the save hook;
  untested when the save runs outside a task. Every outside object is a token (shortcut: fine for RC1, revisit if pages grow).

### 75.10 RC1c: "unchanged" made exact, every re-clouded lot is a page row (2026-12-05, static + selftest; NOT RUN)

Gap (RC1b, §75.9 risks): `RecloudCore.Unchanged` called a re-clouded lot unchanged when its `id:class` census equalled the
census of its born check. A lot where an NPC only moved, turned, dirtied, broke or burnt an object, or changed an inventory or
a script field, kept the same census, was written as a born row (`CL_SAME`) and refilled from the world file at the reload:
the change was lost. That breaks "fast paths exact, no gaps".

**Rule chosen: every re-clouded lot is changed** (a `CL_PAGED` page row; D3 pages it in before EA writes the save).
- An exact "page == world file" compare is not possible at a sane cost [inferred from §75.1 / §75.9]: the page is EA's
  per-lot *save* writer (`+0x28`) output and carries live sim state (object ages, timers, script fields, token ids), the world
  file holds the authored layer read through `+0x24`; byte equality would never hold even for an untouched lot, and a canonical
  hash would have to walk every persisted field of every object (re-implementing EA's serializer). Lots that age or tick
  (plants, timers) would almost never compare equal anyway, so the census shortcut saved little.
- Born lots (never paged in) keep the born rule (manifest row, world file): untouched by this change.
- Code: `RecloudCore.Unchanged` returns false (arguments kept, the `same=` log field stays and always reads 0); native
  `ClOutWriteImpl` never honours `same=1` (logs `recloud same ignored`), so an older managed build cannot make a born row
  either. `CL_SAME` plumbing stays unused (shortcut comment in `clouded.cpp`).
- **Save cost**: one born-style page-in per re-clouded lot still out at the save, synchronous in the save hook. Logged per lot
  as `recloud save page-in lot=.. objects=N ms=T`. Expected ~85-120 ms per lot (the born per-lot cost, §1 [verified as a
  division of measured totals]) plus script init; measured by the queue below. A lot that is already paged in costs nothing.
- **Pose check** (new, game side): `RcPose` = sorted `class@x,y,z/fx,fz` lines (`RecloudCore.PoseLine`, cm / hundredths,
  invariant) of the native lot vector. Taken at re-cloud and compared at page-in (`recloud in ... pose=equal|differs`, a
  difference counts as in-differ), taken at the save and compared after the reload (`recloud: status ... pose equal N differs M`,
  appended at the end of the status line).
- Harness op `recloud-move`: moves (`PlaceAtGoodLocation` 1.5 m off) and turns one free object (no parent, not in use, not a
  Sim) on an unchanged born lot that `RecloudDecide` and the per-object refusals accept (household, selected-Sim and unknown
  scope refused there); the moved lot is picked first by `recloud` with no id.
- Selftest `tools/selftest/recloud` (53 checks): moved-object fixture (census equal, pose differs -> changed), state fixture
  (rotation, census equal -> changed), pose format; mutations 10 of 10 FAIL, incl. "RC1b census rule restored" and "pose ignores
  position".
- Builds `native.recloud-rc1c-1204`, `ts3fixes.recloud-rc1c-1204` (kCloudedBorn, kCloudedVacant, kCloudedRecloud True); repro
  `recloud-sv-move` (new id, so the armed `recloud-rc1-1204` / `recloud-sv` stay as pinned); queue `recloud-rc1c-1204.json`
  (correctness), NOT armed.
- Not covered by the pose check: dirt, breakage, fire damage, inventory and script-field state. They are exact by the rule (the
  page / the save carries them), but only class, count, position and orientation are compared in game.

## 24. recloud-rc1c FAIL: the §22 stuck lot, rc1d = rc1c + p2o (2026-12-05, triage)

recloud-rc1c-1204 FAIL (29.5 min): the born fill never finished (`status left 2 ... failed 1`, then `left` stuck at 1 for 1200 s), so
no `recloud out/in` line ran [verified, log]. `ts3native.log`: `foreign lot=0x0908001D21C2C960 objects=3 classes WeatherStone,LotPond`,
then `pagein ... why=fill rc=-7`: the §22 stuck lot (EA's own stone, an engine object scripts cannot see); recloud-1204 was branched
before clouded-p2o. Fix = merge `bugfix/clouded-born-mark-1204` (185b516f6, 6793f9e75); the re-cloud section moved from §36 to §36 (now §75).
Builds `native.recloud-rc1d-1204` (native source unchanged by the merge), `ts3fixes.recloud-rc1d-1204` (`--on kCloudedBorn,kCloudedVacant,
kCloudedRecloud`, tuning equal to rc1c); queue `recloud-rc1d-1204.json`, dry-run clean, NOT RUN, not armed.

## 25. recloud-rc1d FAIL: the harness pick stalled the sim thread, rc1e (2026-12-05, triage)

recloud-rc1d-1204 FAIL (9.4 min): born fill reached `left 0`, `recloud-move` moved `SoilAutoPlantLime` on lot `0x0908001F397A8970`,
then `CloudedBornCheck("recloud")` got `no reply to 'reflect_call'` (the harness agent timeout is 8 s). No crash report, no hang
capture, no ScriptError from our code (the two NRaas ErrorTrap files are correction logs only) [verified, logs]. The game was alive:
Apex logged render-thread lines until 02:18:49 and the probe detached cleanly [verified]. `ts3native.log` has no line after the move,
so the stall came before the first native page-out call or any `recloud refused` / `out` line [verified]. The memory sampler shows
the managed heap's free space falling 155 -> 5.9 MB in the 10 s after the call [verified, memory.csv]: heavy managed allocation.

Cause [inferred, strong]: `RcPick` (the op without a lot id) ran `RcFacts` for every non-world lot before ranking. `RcFacts` builds
the Sim refs, script refs, a household reflection walk (up to 60000 nodes) and the route walks; all are lot-independent. `recloud-move`
(stops at its first accepted lot) alone took ~3 s, so ~60 lots run far past 8 s on the sim thread. Not lot specific: the plant /
LotPond / WeatherStone lot never reached the page-out.

Fix (rc1e, commit 612cb4cf0): `RcPick` ranks every lot by its census (native, cheap), checks them in `RecloudCore.PickOrder` (rank,
then world order) and stops at the first accept, the same lot as before; the lot-independent walks are computed once per harness op
(`RcWalk`, set in `RcHarness`, null outside it) and shared by the pick and `RcOut`. Detector: `recloud pick lot= lots= checked= ms=`.
Selftest recloud 55 checks, mutation 11 (pick order ignores ranks) caught. Builds: native unchanged (`native.recloud-rc1d-1204`),
`ts3fixes.recloud-rc1e-1204` (`--on kCloudedBorn,kCloudedVacant,kCloudedRecloud`, read back true); queue `recloud-rc1e-1204.json`,
dry-run clean, NOT RUN, not armed. Open: the single facts walk in `RcOut` still blocks the sim thread ~1-3 s per re-cloud; a
production trigger (not the harness) needs it cheaper or sliced.

## 76. recloud-rc1e FAIL: the harness move found no lot free at that moment, rc1f (2026-12-05, triage)

recloud-rc1e-1204 FAIL (9.1 min): `recloud-move` answered `recloud: move none placed (born baselines 6)`; in rc1d the same step
moved `SoilAutoPlantLime` on `0x0908001F397A8970` [verified, logs]. Not a race with the fill: `born baselines 6` means all six born
checks had passed and recorded their baseline (`RcBornPassed`) before the move, and `CloudedBornLeft` read 0 at 18:50:55, one second
before it [verified, log]. Not the rc1e pick change: `RcMove` does not use `RcPick` / `PickOrder`, and the shared `RcWalk` holds only
the lot-independent walks of one call, the same values the per-lot walks gave in rc1d [verified, source 612cb4cf0].

Cause [inferred, not provable from rc1e's logs]: `RcMove` skipped every born lot silently. It needs, at the one moment of the call, the
census equal to the baseline and `RecloudDecide` plus the object refusals to accept; several of those are live and short-lived (a Sim
routing near the lot, an object in use, the household or selected Sim near). The game ran at normal speed for the fill, so one call
can find all six refused; rc1d's call found one free. A hollow repro: the move under test never happened.

Fix (rc1f, harness + a detector; fix behaviour unchanged): the `none placed` answer and a log line now name each born lot's skip
reason (`skips <lot> census differs | <RecloudDecide reason> | object ...: in use | no free object placed (tried N)`); the repro
step polls the op (`until` with the new `matches` condition, a regex on the answer, every 10 s, maxS 300, hollow text names the
skips) until it places one object; a refused call changes nothing. `matches` is shared by repro.ts and repro-loop.ts (`condMet`),
linted like `mustMatch` with `regexCases` (real rc1d / rc1e lines); repro-loop self-check covers it, mutation (`&&` to `||`) caught.
Build `ts3fixes.recloud-rc1f-1204` (`--on kCloudedBorn,kCloudedVacant,kCloudedRecloud`), native unchanged (`native.recloud-rc1d-1204`);
queue `recloud-rc1f-1204.json`, NOT RUN, not armed. Open: step 12 (`recloud`, no id) can still find the moved lot refused for a moment
and page out another lot; the reasons in the log will show it.

## 29. recloud-rc1f FAIL: the pick's census walked the world per object, rc1g (2026-12-05, triage)

recloud-rc1f-1204 FAIL (9.2 min): the move worked (`recloud: move lot=0x0908001F397A8970 class SoilAutoPlantLime ... turned`, 1 s),
then `CloudedBornCheck("recloud")` got `ERROR no reply to 'reflect_call'` (8 s) [verified, job log]. `ts3native.log` has no line
after the move: not even `recloud pick ... ms=`, which `RcPick` writes before `RcOut` starts, so the stall was inside `RcPick`
[verified, log + source]. No hang capture; the two ErrorTrap files are NRaas correction logs. The managed heap stayed flat during
the stall (memory.csv `gcFreeMB` 161.9 -> 159.1 at 03:51:39, inside the call) [verified]: not the heavy-allocation picture of rc1d.

Cause [inferred, strong; timing not measured]: `RcPick` (rc1e) ranked every lot of the world by its census first. `RcCensus` asks
native `LotCount` once and `LotObject` per index; every `LotObject` ran `ClFindLot`, which walks every lot node of the world tree with
a `VirtualQuery` (`Readable`) per node. So the pick cost (objects on all lots) x (a full world walk), thousands of world walks on
Sunset Valley, on the sim thread. `recloud-move` was fast because it censuses only the six born lots. The same cost sits in every
census and pose read (page-in checks, the save page-in), smaller there. The reflection walks of §25 are not ruled out as a second
cost, so they were made cheaper too.

Fix (rc1g, commit bb6d42423):
- native `clouded.cpp`: `LotCount` finds the lot afresh and arms a one-entry memo; `LotObject` reuses it for the same id while the
  node still reads as that lot (vtable, id). The managed census asks both in one sim-thread call with no yield between. Every other
  `ClFindLot` caller still walks (the OutWrite "lot left the tree" check stays exact). Memo cleared on quit.
- `RcPick`: only lots with a born baseline are censused for the rank; the others are censused when their turn to be checked comes
  (rank order, first accept, as rc1e).
- reflection walks (`RcReach`, `RcDangling`): `RecloudCore.Fields` caches the walkable fields per type; ref-free structs and
  ref-free struct arrays are skipped (no children, the lots found stay the same); `Children` gets the node budget left and answers
  incomplete when a node has more children than that (the same refusal as the cap: `SimRefers` / `PendingRoutes` unknown); the walk
  stops once walked + queued nodes pass the cap (every queued node would be counted: same answer, sooner).
- harness op begin + poll: `recloud[:id]` only queues (`recloud: begun recloud`), `CbStep` runs it on the next unpaused frame of
  the clouded task (one call, so every fact is read at one moment, and no sim-state work while paused), `recloud-poll` answers
  `recloud: running ...` and then the result. Before each stage a `recloud stage=<name> ms=` line goes to `ts3native.log`
  (pick-rank, pick-check, census, facts, refs, walk-route, walk-house, pageset, begin, seed, write, detach, destroy, done): a stall
  names its stage. Repros `recloud-sv` / `recloud-sv-move`: each `recloud` step is begin + `until` poll (every 2 s, maxS 90).
- Not sliced over ticks: the decision needs every fact at one moment (exactness); slicing would need a re-check of every walked fact
  at the end. Expected cost per re-cloud [inferred]: tens to a few hundred ms (one world walk per lot checked plus one VirtualQuery per
  object; the walks with cached fields). The rc1g `stage=` lines measure it; if a stage still costs seconds, that stage is next.

Selftest recloud 63 checks (walk steps, a 60000-node walk 8 ms on host .NET), mutations 15 of 15 caught (4 new: struct arrays boxed,
array budget ignored, no field cache, ref-free struct fields kept). Native selftest `clouded: PASS` (the memo has no offline test:
it needs the game's lot tree). Builds `native.recloud-rc1g-1204` (asi 3b48c819a3d9, version 0.36.311-m1203m) and
`ts3fixes.recloud-rc1g-1204` (`--on kCloudedBorn,kCloudedVacant,kCloudedRecloud`, read back true); queue `recloud-rc1g-1204.json`
(logRequire `recloud stage=done` x2), dry-run clean, NOT RUN, not armed.

## 32. recloud-rc1g FAIL: no clouded task after the world reload, rc1h (2026-12-05, triage)

recloud-rc1g-1204 FAIL (9.5 min): the move step worked (`recloud: move lot=0x0908001F397A8970 ... turned`), then
`CloudedBornCheck("recloud")` answered `recloud: REFUSED clouded task not running` (job log 21:06:25) [verified]. The log has two
`cloudedborn: world SunsetValley` lines (born lots 0, then 6): the job loads a world twice [verified].

Cause [inferred from source; no log line proves the task state]: `CbWorldLoaded` started the task only when `sCbRunning` was false.
At the second load the first task was still winding down (it sees the epoch change on its next frame and only then cleared
`sCbRunning`), so the new world got no task; the old one then ended. Nothing ran the queued re-cloud, and the begin op refused. Not
a "task exits at left 0" case: the loop runs until the epoch changes or the world shuts down.

Fix (rc1h, commit e44774c08): one task per world epoch (`sCbTaskEp`, `RecloudCore.TaskNeeded`); a stale task's exit no longer
clears the new one's flag; the begin op calls `CbEnsureTask()`, so a task that ended is restarted when an op is queued (refuses only
when the native is not live). The task still ends with its world; no idle exit (the loop is a cheap `Sleep(0)`, and must-loads and
checks need it). Pause/CAS gating unchanged (`RcStep` waits while paused). Selftest recloud 67 checks, mutation 16 of 16 caught (new:
a new epoch gets no task). Native unchanged (`native.recloud-rc1g-1204`); `ts3fixes.recloud-rc1h-1204` (`--on
kCloudedBorn,kCloudedVacant,kCloudedRecloud`, read back true); queue `recloud-rc1h-1204.json`, dry-run clean, NOT RUN, not armed.

## 66. Re-cloud gap table: R2-R5 fixed, static gap pass (2026-12-05, static + selftest, rc1i built, NOT RUN)

Branch `feature/recloud-1204` after merging `gaps/clouded-1205` (re-cloud §23 and §26 clashed with clouded's §23 Bridgeport and
§26 per-lot tables: renumbered §36 and §39, every reference moved; old §21.x code comments now say §36.x). Row flag clash:
clouded's `CL_WBDATA` took 8, so `CL_PAGED` is now 16 and `CL_SAME` 32 (`RecloudCore.kClPaged` 16); rc1-rc1h manifests
(test-only) with flag 8 would read as world-builder rows. Gap source: gap audit C (branch `gaps/c-audit-1205`, its §38 R1-R6).

| # | Item | Status | Evidence | Fix | Runtime line |
|---|---|---|---|---|---|
| R1 | Re-cloud end to end never ran | needs runtime | rc1c-rc1h each failed before the first full out/in | - | `recloud-rc1i-1204` |
| R2 | Reflection scan over all gameplay types per page-out | **fixed** | `RcBuildStatics` ran `GetTypes`/`GetFields` on every re-cloud | `RecloudCore.FieldScan`: field list once per assembly set, values read at every re-cloud (lazy tunings stay exact); test + mutation 19 + wiring check | `recloud stage=seed` minus `stage=pageset` ms |
| R3 | Two clouded tasks for one world epoch | **fixed** | `CbTask` read `sCbEpoch` at its first frame: a task queued before two reloads served the new epoch beside that epoch's own task | epoch passed to the `CbTask` constructor, `RecloudCore.TaskRuns(created, now, shutdown)`; test + mutation 17 + wiring | - |
| R4 | NPC home with no resident instantiated re-clouds | **fixed** | `RecloudDecide` had no `Occupied` fact; residents not in the world never set `SimRefers` | `kOccupied` (`lot.Household != null`) in both `RecloudDecide` arrays, after houseboat; NPC homes never re-cloud until far-Sim; census test loops it at yes/unknown/odd, mutation FAILs | - |
| R5a | Re-cloud during the pre-save page-in (empty-shell save) | **fixed** | [verified, decompiled `OptionsModel.SaveGame`] `mSaveInProgress` is set inside `SaveGame`, after our `DisposeSaveHook` pre-step; the page-in yields (`Simulator.Sleep(0)`), so the clouded task could run a queued `RcOut` | `sRcSaving` set around the page-in walk; `RcStep` waits (`RecloudCore.StepRuns(job, paused, saving)`), the job stays queued; test + mutation 18 + 2 wiring checks | `recloud save page-in lot=` before `born manifest-written` |
| R5b | A check finishing in the yield breaks the save walk | **fixed** | `sRcLots[id]` threw for a lot paged in meanwhile; the hook's catch skipped every later lot | `TryGetValue` + skip line, per-lot try/catch, `sCbChecks.Remove(k)` decides who finishes the check (no double `CbFinish`); wiring check | `recloud save skip lot=` (allowed), `recloud save page-in ... threw` (must not print) |
| R5c | Page files pruned while an older save needs them | **fixed** | `ClPrune` kept the newest 5 manifests whatever they named; `ClPrunePages` then deleted their pages (EA's `.backup` or a copied save loads with the older manifest) | `ClPruneVictim`: a manifest with a `CL_PAGED` row (or unreadable) is never pruned; beyond the newest 5 only page-free ones go; `ClPrunePages` rows grow (no 5-manifest cap); native selftest + manual mutation (FAILs at the first assert). shortcut: paged manifests accumulate per game | `clouded: recloud page pruned` names no page a kept manifest lists |
| H1 | Holder: lot objects, ponds, placeholders, inventories, slotted, statics, broadcaster params (§75.2) | verified by code + selftest | §75.8-§75.10: page set, `Seed` tokens (D1 ids, D2 static params tokenised), detach/reattach | none | rc1i `recloud: in ... equal` |
| H2 | Holder: script message scope | verified | §75.8: opened by `AddLotObjectsToScene` in the born page-in path | none | - |
| H3 | Holder: Sims, roles, situations, services | verified + R4 | `RecloudDecide` never list plus `Occupied` | R4 | - |
| H4 | Holder: imposter byte `lot+0xBA` | verified | `Imposter(lo, hi, 0)` before `OutBegin`, saved around every save | none | - |
| S1 | Save/reload: unchanged lot saved as a born row | verified by selftest | `ClSaveRow` (CL_SAME), `RecloudCore.SavePageIn` | none | rc1i reload `recloud reload ... equal` |
| S2 | Save loaded without the mod | decision D3 (open for Rodney) | the `.sims3` holds the lot as saved; R5a makes that the paged-in content for every changed lot | none | - |
| P1 | Pause/CAS/build/menus gating | verified | `RcStep` returns while paused; `RcOut` refuses outside live mode and during a save | R5a adds the save page-in | `recloud-poll` answers `(waits: paused)` |
| C1 | Cost: facts walk per re-cloud (~1-3 s, §25/§29) | inferred, needs runtime | one `RcWalk` per op; pick checks lots in rank order | none here | `recloud stage=` lines (already in the queue's log) |
| L1 | Page file lifecycle: write, keep, prune, read | verified by selftest | generations immutable, `ClPageKept` + R5c | R5c | as R5c |

Diagnostics added: one line each, `recloud save skip lot=` and `recloud save page-in lot=... threw` (both in the save walk).
Nothing else needs a new run line: every remaining runtime item already has a stage or result line in `recloud-rc1i-1204`.

### 42.3 D10: re-cloud of NPC homes through the shared de-sim stub (2026-12-05, static, built, not run; merges under §42 of the gap F branch)

Branch `gaps/f2-recloud-desim-1205` (off `feature/recloud-1204`). Design and gap table of the stub: docs/370 §42 on `gaps/f-desim-stub-1205`
(module `UnloadDesim.cs` / `UnloadDesimCore.cs`, switch `kCloudedDesimStub` / `unloaddesim`, default off; copied here unchanged). R4 (§66, NPC homes never
re-cloud) is replaced while the switch is on: `RcFacts` sets `DesimClear` only when the household reference walk is complete and
does not reach the lot; `RecloudDecide` then skips the four NPC-home rules (occupied, Sim on, Sim refers, residential); a non-household
Sim that is on the lot, lives there or has a queued target on it no longer counts as an open interaction (exit slot / posture container still
refuse); `RecloudOut` calls `ClearArea(lot, "recloud", false)` (household, selected, unknown-scope and odd Sims refuse) and holds the page-out
(`desim in flight`) until every touched Sim is destroyed or off the lot. Switch off: R4 unchanged (selftest D10 cases + mutation in
`tools/selftest/cloudedcensus`). Harness op `recloud-npc` (a loaded NPC home, one with a Sim on it first; retries the in-flight refusal
up to 60 s). Build `ts3fixes.recloud-rc1j-1204` (`--on kCloudedBorn,kCloudedVacant,kCloudedRecloud,kCloudedDesimStub`), queue
`recloud-rc1j-1204` (rc1i + read-back, `household-touched` forbidden, soft steps `recloud-npc`, `desimstate`, `desimhome`). NOT ARMED.
[inferred, docs/51 on the gap F branch] a non-household Sim routing near the lot to a terrain point still refuses (`PendingRoutes`, transient).

## 67. Save-complete: every out lot pages in before a save, re-clouds after (2026-12-05, built, not run)

Rodney 2026-12-05 ~09:15 PHT chose §53.2 option A as an opt-in switch. Branch `gaps/savesafe-a-1205` (re-cloud rc1k line +
`gaps/savesafe-1205` merged; in the merge S2 wins: `ClPrune` is gone, manifests are never pruned, orphan page files still go).

- **Switch** `kCloudedSaveComplete` (ts3fixes tuning, default off; needs `cloudedborn`; the re-cloud after the save needs
  `kCloudedRecloud`). Code: `CloudedSaveAll.cs` (rules in `SaveAllCore`, selftest `tools/selftest/savecomplete`, 5 mutations)
  plus four hook lines in `CloudedBorn.cs` (both save prefixes, `ScStep` in `CbStep`, the harness op, the resets).
- **Before EA writes** (prefix of `LoadSaveManager.SaveGame` / `SaveTravel`, so Save, Save As, autosaves and travel saves):
  every row of the native set (born, vacant, re-clouded page rows and same rows) pages in through `CbPageIn(id, "savecomplete")`
  (backed-off lots are tried too). No page-out runs meanwhile (`sRcSaving`; `CbStep` starts no born page-in while `sCbSaving`).
  Then S3's `CbSaveFlush` drains the page-in checks (normal saves, up to `kSaveDrainFrames`) or forces them (travel). Re-cloud D3
  (`RecloudSavePageIn`, earlier on `OptionsModel.SaveGame`) still pages the changed re-clouded lots in first; they join the list.
- **After the save** (game saves only): the same lots go to a queue; `ScStep` hands one lot at a time to the re-cloud job
  (`recloud:0x<id>` -> `RcOut`). So every re-cloud rule applies: household home / property / near, selected Sim near, unknown
  scope (a throw) and every live fact refuse, and non-household Sims on the lot go through the de-sim stub (`ClearArea`, §42);
  "desim in flight (retry)" is retried for 60 s. An untouched born lot has its born baseline (`RcBornPassed`) and writes a
  same row (= a born row from the world file, no page file); a changed lot writes a page. A refused lot stays in (vanilla state).
- **Travel saves** page in at once (native page-in is synchronous) and then take S3's forced path (replay + sweep without
  waiting); they do not re-cloud (the world is leaving). Open [inferred], as in §53 S3: whether a `Destroy()` made in the forced
  path is out of the lot vector before EA's writer walks it.
- **Log**: `clouded-savecomplete: lots=N pagein-ms=X recloud-ms=Y save=game:<rc> left=L reclouded=R refused=F` once the
  re-cloud queue is empty (`recloud-ms=off` without re-cloud, `skip-travel` for travel). `pagein-ms` = page-in plus the check
  drain, i.e. what the save waited for. Per lot: the usual `cloudedborn: pagein ... why=savecomplete ... census=` line.
- **Cost** [inferred, not measured]: every save waits for all out lots' page-ins (up to §50's 368 lots with every lever on);
  the re-cloud then runs one lot per step on the sim thread (`RcOut` census + facts per lot), so a hitch per lot after each
  save until the queue is empty. Measure in the queue before any default change.
- **Harness**: ops `savecomplete-hold` (the re-cloud waits), `savecomplete-go`, `savecomplete-status`
  (`on= out= lots= queued= running= reclouded= refused= hold=`). Queue `clouded-savecomplete-1205` (SV + BP, NOT ARMED):
  born lots held out + one re-cloud, save, `out=0` and `census=equal` for each save page-in (the per-lot object count check
  against the world file / page: the harness cannot read a save file's lot object counts), re-cloud after (`same=1` rows),
  reload with the mod (`manifest-read lots=0`: the save holds every lot). A mod-off load is not a harness job yet: steps in
  `docs/handoff/savesafe-a-1205.md`.
- No mod data in saves (the manifest sidecar stays the only file; with save-complete it lists 0 lots). Household Sims: untouched
  (household lots are never in the set; re-cloud's household rules refuse the rest).

## 73. recloud-rc1k FAIL: re-cloud page-in brings plants back with `PlantDef` null; EA deletes them at the reload (2026-12-05, triage, built, NOT RUN)

Job `sv-recloud-rc1k` (queue `recloud-rc1k-1204`, Sunset Valley, lot `0x0908001F397A8970` "Sunnyside Strand", 22 objects:
4 decor plants, 4 `SoilAutoPlant`, 3 `PlantLargeTree`, 1 `HarvestPlantFrostable`, ingredients, 6 spawned plants/produce).
- First page-in after the moved-object re-cloud: `census=equal objects=22/22 ... pose=differs` (in-differ 1). Same second,
  NRaas ScriptErrors: `NullReferenceException` in `Plant.StartVFX` from `Plant.OnStartup` (`HarvestPlant.OnStartup`,
  `GameObject.Init`, `ScriptProxy.PostLoad`) for "Big Ol' Tree" and "Ground Vines" on that lot; again at the save page-in.
- Reload: `recloud reload ... census=differs objects=4/22 ids=changed pose=differs`; the same NREs at PostLoad of the save.
- Cause [verified static, mechanism of the loss inferred]: `StartVFX` only dereferences `PlantDef` (IL `ldfld PlantDef;
  ldfld VFXName` behind `mGrowthState == Harvest`), so the page brought the plants back with `PlantDef == null`.
  `Plant.OnLoad` then calls `GameObject.RegisterForDeletePostWorldLoad(this)` for a null `PlantDef`; the save wrote the nulls
  and the reload deleted every plant (and what hangs off them): 4 of 22 left, the decor plants. The page writes the
  `PlantDefinition.mDictionary` instances as `kTokStaticKey` tokens and all tokens read back (unresolved 0), so why the field
  ends null is still open.
- Change (switch `cloudedrecloud`, game side only): at re-cloud every non-null reference field of each lot-vector object is
  recorded (`id:Type.field`; a `PlantDefinition` keeps its `PlantName`). At page-in every field that came back null is
  listed on the `recloud in` line (`nulled=N repaired=M [Type.field xK, ...]`, counts as in-differ) and a `PlantDefinition`
  field is set back from the plant list by name (EA's own `ImportContent` rule) and taken off EA's post-world-load delete list.
  `pose-was [...] pose-now [...]` (3 lines a side) is added to a pose difference on the in and reload lines, and the reload
  line names the missing classes. Household Sims are never on a re-clouded lot (RecloudDecide refuses), nothing else changes.
- Still unproven: the root of the null (the in line now names every nulled field, collect-all), and which object the first
  in moved (the pose lines name it). Build `ts3fixes.recloud-rc1l-1205`, queue `recloud-rc1k-1204-r1`.
## 68. Rabbit-hole lots clouded in live mode (2026-12-05, `kCloudedRabbitHoleLive`, static, built, not run)
Goal (Rodney 2026-12-05): rabbit-hole lots stay clouded in live mode; every reader defers and attaches after the lot loads or
pages it in first; Sims keep their jobs through clouding and re-clouding and wait for a page-in only when they must get there.
Branch `gaps/rh-live-1205` (on `gaps/reader-proxy-1205`). Code: `CloudedRabbitHoleLive.cs`, `CloudedRhLiveCore.cs`, small hooks in
`CloudedProxy.cs` (mark map, scan rule, rebind). Switch `kCloudedRabbitHoleLive` (default off, needs `kCloudedRabbitHoleHold`).
Source: decompiled Steam 1.67 script DLLs (not committed), one static RE pass.
### 68.1 Choke points (by kind)
| choke point | kind | readers behind it | strategy |
| `Sims3.SimIFace.Queries.GetObjects(Type)` / `CountGlobalObjects(Type)` with a rabbit-hole type (`RabbitHole` or subclass, or an interface only rabbit holes add) | engine query (managed wrapper) | `RabbitHole.GetRabbitHolesOfType` / closest / random (31 call sites: shopping, books, theatre, careers, opportunities, City Hall rewards, hospital, academics, map tags, burglar) and ~51 direct `GetObjects<T>` / `CountObjects<T>` (challenges and dreams "exists" checks, map tags, real estate, meta-autonomy, phone / computer) [verified] | (b) every out rabbit-hole row pages in synchronously before the query answers |
| `Career.get_Locations` (`SharedData.Locations`, filled only by `RabbitHole.OnLoad`) | property | every job list: `ShowRandomJobs`, `ValidRabbitHoleCareers`, `FindProfessionTest`, `FindClosestCareerLocation`, `CareerSelectionModel`, story-progression `GetJob` (a career with no location is hidden) [verified] | (b) the rows that may host that career (career map, 55.2) page in first |
| `CareerManager.OnLoadFixup` | load fixup | job / school binding by `mCareerLocOwnerGuid` [verified, §52.5] | (a) hold, rebind per Sim once its own building is in |
| `CareerLocation.Dispose` (from `RabbitHole.Dispose` at re-cloud) | dispose | `RepairLocation`: rebind to another location or `LeaveJob` [verified] | (a) detach first (`RhRecloudDetach`) |
| `GetJob.SimSearchContext.IsValid` | story progression | jobless Sims get a job [verified] | (a) a held Sim is employed: not valid |
| `RabbitHole.RouteNearEntranceAndEnterRabbitHole`, `RabbitHoleInteraction<,>.Run`, `InRabbitHolePosture` | base method / generic base / posture | every visit and work shift [verified] | none needed: they need a `RabbitHole` target, which exists only when the lot is in; the target is found through the query or a camera-near / destination page-in. Sims inside keep the lot (55.4) |
| `CareerLoc.Owner` dereferences | field | 50 of 55 sites without a null check (careers 24, opportunities 10, ...); the work interaction's test reads `target.CareerLocations[career.Guid]` [verified] | a bound job's building must exist: bound household / instantiated jobs keep their rows in (55.3) |
Not found: `RabbitHoleSituation` (none), tombs are not rabbit holes, `ShowVenue` is a rabbit hole (covered). Not hooked: per-lot
`GetObjects(Type, lotId)` (SpatialCache owns that patch; a per-lot query on a clouded lot reads it empty like any clouded lot) and
the 9 direct `RouteNearEntranceAndEnterRabbitHole` callers (they need the object too). Stand-in rabbit-hole objects for (c) were not
pursued: the readers need `Owner.RabbitHoleProxy` position and id, and the engine query returns engine objects only [inferred].
Split: (a) 3, (b) 2 hooks covering ~82 reader sites + job lists, (c) 0 (the career map is a record used only to pick rows).
### 68.2 Mark: career map
A rabbit-hole row with the switch on and no role window (no kPxRoleGiver) carries flag 512 (bit 9) and one bit per hosted career /
school guid (13-bit hash, bits 10..22): the row flags word has no free bit (0-8 native / keeps / proxy / kinds, 9-22 role window,
23 CL_PAGED, 24-31 venue type), and the window is only written and read on role-giver rows, so the map reuses those bits there
(merge fix 2026-12-05: rh-live's first layout put the map in 24..31 and 10..23, over the venue type and CL_PAGED). A role-giver
row carries no map, and a row without flag 512 hosts every career (old marks fail closed); `HasMap` is the one gate. A false hit
only pages a lot in early. Self-test (tools/selftest/rhlive): map clear of low flags, kinds, CL_PAGED, venue; map only inside
the window bits; a role row never reads a map.
### 68.3 Live rule (scan, `RhLiveMust`)
A rabbit-hole row is must-load while a held job / school it may host belongs to: a household, selected or unknown-scope Sim, or an
instantiated Sim (always: `CareerLoc.Owner` readers run every frame), or an unseen NPC from work start - 180 sim-min to work end
on a work day (schedule unknown, a lead over midnight, an overnight tail: due). Otherwise the row stays out. Commute: the
two-hour alarm runs at start - 2 h, go-to-work at start - average travel, carpool at start - 1 h [verified]; a household Sim's job
is bound (its row in) before any of them, so the commute waits 0. Not-instantiated Sims need no rabbit-hole object for their work
day: every work alarm checks `CreatedSim` first and there is no off-screen work path [verified]. Lateness: no separate penalty;
pay runs from `mTimeStartedWork`, `mSkippedDayOfWork` only when the Sim never arrives [verified].
Rebind (`RhTick`, switch on): per Sim once each held occupation's building resolves (or no out row may host it: EA's own
no-building result), after every page-in replay; no 5-min ceiling drop.
### 68.4 Re-cloud (for the re-cloud branch to call)
`RhRecloudRefusal(lot)`: refuse while a household / selected / unknown-scope or instantiated Sim's job or school is bound there,
or any Sim is inside one of its rabbit holes (`ActorsUsingMe`; `RabbitHole.Dispose` does not eject them, the posture would dangle
[verified dispose body, dangling inferred]), or a fact is unknown. Else `RhRecloudDetach(lot)` right before the objects go: NPC jobs
and schools bound there leave the manager (owner id written) and join the hold, so `CareerLocation.Dispose` finds no bound
career. The re-clouded row must carry `RhRecloudRowBits(lot)`. Not wired here: `RecloudDecide` lives on
`gaps/f2-recloud-desim-1205`; the integrator adds the two calls (`RcObjectsRefusal`, before dispose).
### 68.5 Lots kept clouded (offline, `clouded-world-scan --reader-proxy`, upper bound)
Rabbit-hole lots pinned only by proxy families stay out after live start unless a household job / school maps to them (new game:
typically 0-2), until the first rabbit-hole query or job list: Bridgeport 12, Twinbrook 13, Future 15, Isla Paradiso 10,
Starlight Shores 10, Appaloosa Plains 9, Moonlight Falls 9, Sims University 9, University test 4, Sunset Valley 5, Oasis Landing,
China, Egypt, France 0 (other pins); total 96 of 137. How long they stay out depends on how often live play runs a rabbit-hole
query (map tags, shopping, opportunities): the queue logs `rhlive page-in lots=N why=...` per reader [unmeasured].
### 68.6 Built, queue, open
Self-test `tools/selftest/rhlive` (core rules + hook shape, 10/10 mutants killed). Build `ts3fixes.clouded-rhlive-1205` (born +
vacant + desim + ownables + proxy + hold + rhlive ON, test only; native unchanged = `native.clouded-proxy-1205`). Queue
`clouded-rhlive-1205.json` (NOT ARMED; SV + BP; repros `clouded-rhlive-sv/bp`): control careers, rows out after live start, job
list + query page-ins, ~2 sim-days at speed, careers equal, re-cloud answer. Ledger candidates (ids at merge): job lists hide
zero-location careers [V]; work alarms need an instantiated Sim [V]; `RabbitHole.Dispose` does not eject Sims inside [V];
`CareerLocation.Dispose` skips careers not in the manager [V]; re-cloud page-in keeps rabbit-hole object ids [I].
Open: the hooks fire on the sim thread only (worker queries skip); a visit target found by `@type` / broad `GetObjects<GameObject>`
does not page in (same as any clouded lot); NRaas StoryProgression's own job finder is not guarded.
## 69. Deferred rabbit-hole queries (2026-12-05, `kCloudedRabbitHoleDeferredQuery`, static, built, not run)
Rodney 2026-12-05: "Can't we just replace it with our own deferred implementation?" §68 (b) pages in every out rabbit-hole row
the first time any reader queries a rabbit-hole type, so the gain may end at the first map tag or shopping test. Goal: a query
pages in only what its caller uses, or nothing. Code: `CloudedRhQuery.cs`, `CloudedRhQueryCore.cs` (pure), hooks in
`CloudedRabbitHoleLive.cs`; native skip-list records in `clouded.cpp`. Switch `kCloudedRabbitHoleDeferredQuery` (default off,
needs `kCloudedRabbitHoleLive`). Source: one static pass over the decompiled Steam 1.67 script DLLs (not committed).
### 69.1 Reader sites by what the caller uses [verified, static]
Correction to §68.1: 26 helper call sites (`GetRabbitHolesOfType` H3 24 + `GetClosestRabbitHoleOfType` H4 2; `GetRandomRabbitHoleOfType`
has no managed caller) and 69 direct global queries = **95 global sites** (not ~82), plus 34 per-lot queries that §68 does not hook.
`Queries.CountObjects<T>()` goes through `SimIFace.Queries.CountObjects(Type)`, not `CountGlobalObjects`: §68 missed the 18 count
sites (a count on a clouded rabbit-hole lot read low). Fixed here for both switch states (the count hook pages in with the deferred
switch off, answers from records with it on).
| class | sites | examples | deferred answer (built) |
| 1 count / exists | 23 | `CountObjects<ISchoolRabbitHole>` (aging), coupon checks, `GoShopping` / `GoToBookstore` / `TakeToHospital` tests, `WorldHasSchoolRabbitHole`, `TestCanBeScouted`, subway / hover-train `Length > 1` tests | 17 built: every `CountObjects` site (12 in this class) = loaded + records, no page-in (exact); 5 H3 "any?" tests (`GoShopping` ×2, `GoToBookstore`, `TakeToHospital`, `WorldHasSchoolRabbitHole`) = loaded matches, else one lot of that `RabbitHoleType` pages in. Not built (6): 3 `Length > 1` / `>= 2` tests, School graduation `Length == 0`, bar-brawl police `Length`, opportunity requirement (filters first): fail closed, type-narrowed |
| 2 type / position / lot / name | 12 | map-tag picker (`LotCurrent`), protest schedule (`[0].LotCurrent`), opportunity lot targets, real-estate list, graduation alma mater name, rewards notice (`ObjectId`) | not built: the readers keep the object (`AddTag(rh)`, `FindProperty(rh)`), a stand-in would have to be a `RabbitHole`; fail closed, type-narrowed |
| 3 pick one, use it | 53 | random by type ~25 (shopping, bookstore, theatre, police, mausoleum, rewards, field trip), closest ~10 (H4 hospital / hideout, science lab voucher, subway, hover train, **route station lookup**), first / type match ~9, type + lot 5 (job creation, opportunities), player picks in a store UI 3 | H4 (2 sites): the closest pick runs on loaded proxies + records, only the winner's lot pages in, then EA's body picks it (exact; a tie pages in). Not built: random picks (an exact uniform draw needs the caller's own list), the direct closest sites (no position reaches the engine-query hook): fail closed, type-narrowed |
| 4 iterate all, touch each | 7 | `MapTagManager.Reset` (×2: map-tag rebuild on household switch / travel / load), `EnsureLawEnforcementWorkers` (new private-eye job), Stadium `StartNewGame`, 3 without a managed caller or dev-only | every row holding that type (exact needs them); runs per map-tag rebuild, rare otherwise [inferred] |
Hot site [verified call, rate inferred]: `SimRoutingComponent.CheckAndUpdateRouteForStations` queries `IStation` on every route plan
with subway / hover-train planning on, then picks the station closest to the route start and end. Fail-closed type narrowing pages in
only the station lots (BP subway, Future hover train), not every rabbit-hole lot. A record pick there needs a hook on that method.
**Type narrowing (all classes, built):** a query the table does not answer pages in only the out rows holding a rabbit hole of the
queried type (and `RabbitHoleType` for H3 / H4): exact, since no other row adds to the result. Records unusable (old skip list, an out
row without records, an unknown type key, any throw) = every out row, as §68.
Sites still paging in (type-narrowed, records present): classes 2 + 4 = 19, class 3 without H4 = 51, class 1 not built = 6:
**76 of 95** (48 since §69.4); page-in-all of every rabbit-hole row happens only with unusable records. Per-lot queries (34) read a clouded lot empty,
as any clouded lot (§68.1, unchanged).
### 69.2 Records and object ids
The mark writes one record per rabbit hole of a proxy row into the skip list (native ops 7 / 8, `r <lot> v0..v7` lines; old readers
skip them): object id, type key (FNV-1a of the full type name), `RabbitHoleType`, proxy position (EA's closest pick reads
`RabbitHoleProxy.Position`). `CloudedNative.RhRec(i, what)` reads them back; native selftest covers the parse and the read.
Object id: stable across clouded and paged [verified by construction]: the page-in loads the lot's object stream, and the stream create
restores each object's saved id (`ObjectService_CreateFromStream 0x939B60` from `0xC70320`, `ReserveId 0x9399F0`: a non-zero id is used
when no live object holds it, docs/51 V-613-1, V-613-3). The clouded lot has no live rabbit hole, so the id is free [inferred: no
other object takes a world-file id meanwhile; `ReserveId` draws random ids for new objects]. The records key on lot id + object id;
the stand-in mapping fallback (lot + type + position) is not needed.
### 69.3 Built, queue, open
Log: first call per site `cloudedborn: rhquery: class=N site=<type.method> pagein=N`; harness op `rhqstats` (per-class calls / page-ins,
first 12 sites). Self-test `tools/selftest/rhquery` (core + hook shape, 8/8 mutants killed); native selftest `clouded-test.h` 'r' rows.
Builds `ts3fixes.clouded-rhquery-1205` (switch on) and `ts3fixes.clouded-rhquery-off-1205` (same, deferred off), native
`native.clouded-rhquery-1205` (records; needed for the on arm). Queue `clouded-rhquery-1205.json` (NOT ARMED; SV + BP, on / off arm;
repros `clouded-rhquery-sv/bp` = rhlive steps + `rhqstats` after the 2-sim-day fast-forward and at the end; careers equal, household,
`scriptErrorsMax 0` kept). The mark must be fresh (the repro's game 1 marks): an old skip list has no records and fails closed.
Results for every caller equal vanilla (exact answers or a page-in before the vanilla body runs), so no scope rule is needed.
Ledger candidates (ids at merge): count path is `CountObjects(Type)` [V]; 95 global + 34 per-lot sites [V]; route station lookup per
route plan [V call, rate I]; page-in keeps rabbit-hole ids [V construction, I no reuse].
Open: random picks (~25) need per-caller hooks that draw from the caller's list (`Sim.GoShopping.Run`, `GoToBookstore.Run`,
`GoToTheatre.Run`, `RewardsManager`, police / mausoleum situations); the station lookup hook; class 2 readers keep the object (no stand-in).
### 69.4 Pick-one sites, route stations, map tags, lookup cost (2026-12-05, built, not run)
**Query order [verified, static RE of Steam 1.67 TS3W.exe].** `Query_GetObjects` (`0x749630` → `0xD798F0`) walks two EASTL
`hash_map<ObjectId, …>` of the script host: A (`+0x1658`, live objects) then B (`+0x1678`, created since the last ScriptTick).
Buckets go 0..n-1 by `(uint32)id_lo % bucketCount`; a new or re-created object goes to the HEAD of its bucket chain (`0xD72BF0`);
a rehash (`0xD72170`) reverses chains. `Query_CountObjects` (`0xD74C00`) walks only A. So the order is neither id order nor
insert order, and a clouded session already differs from vanilla: fewer objects (a smaller prime bucket count), paged objects
in B until the next tick, then at the head of their chain. The §68 / §69 page-in paths therefore never kept the vanilla order.
**Pick-one sites (class `pad`, 21 caller methods, 26 query sites).** Each verified site takes a global rabbit-hole query (or a
copy of it), draws once with `RandomUtil.GetInt(0, n - 1)` (no draw when n = 1), reads only the drawn slot, and has no other RNG
draw or rabbit-hole query in between: Hideout (drill-hole convict reward), `Theatre.ForceShowAtRandomTheatre`, `GoShopping.Run`
(H3 Clothing + Grocery joined), `GoToBookstore.Run`, `GoToTheatre.Run`, alma mater name, field trip, coupon store (3 types, its own
`GetInt`), spa coupon, rewards celebration / delivery (H3 City Hall), mausoleum ×4 (grave, KillSim, KillRoommate, future
descendant), police ×3 (keg / teen party break-up, arrest), prom location, secrets text, intro tutorial ×3. The answer:
1. candidates = loaded objects + out records of the type, ordered by **mark rank**: the mark now writes one record per rabbit hole
   of the WORLD in the global query order (record index = rank; a combo piece under its combo's lot), so loaded and out candidates
   sort into the marking session's order;
2. the draw is peeked: native `CloudedNative.Rng` saves the script MT19937 (host `+0xC30`, 0x9C8 bytes, docs/125 §2.1) in place,
   ts3fixes calls the caller's own `GetInt(0, n - 1)`, pages in only the winner's lot, then restores the RNG (the page-in's own
   draws are undone too);
3. the returned array / list has the vanilla length n with the winner in every slot, so the caller's real draw (same state, same
   n) lands on the winner.
`BarBrawlSituation.CallPoliceAndJoinBrawl` (class `paddraw`) draws but never uses the result: loaded objects in their slots, nulls
for out ones, no page-in. Joined pick (`GoShopping`): the first H3 call draws over both types and hands the second call its share.
**RNG equality [verified by construction per site, order inferred].** Same draw count (n kept, the one `GetInt` per site read in
the decompiled bodies), same RNG state at the caller's draw (restored), same candidate set (loaded + records, type and
`RabbitHoleType` filters as EA's). Order equals the marking session's order. Cases where it can differ from a given vanilla
session, all [inferred]: (a) two candidates of the queried type in one hash bucket in a session whose insert history differs
from the mark's (a fresh vanilla load of the same save builds the chains in load order), or a rehash since the mark; (b) a rabbit
hole created since the mark has no rank: the site falls back to the narrowed page-in (`(pad fallback)` in the site log); (c) a
combo piece re-created at page-in with a fresh id: same fallback; (d) the autshadow reference run or a non-engine `RandomGen`:
no peek, fallback. A fallback is the §69 behaviour (rows of that type page in), never a wrong pick. The old page-in paths had
(a) for every candidate (head insert / map B), so the padded answer is closer to vanilla than paging in.
**Route station lookup (class `station`, own hook).** `SimRoutingComponent.CheckAndUpdateRouteForStations` is wrapped; while it
runs, an `IStation` query answers from loaded stations + records (records keep the station's own position). The closest station
to the route start and to the destination (first strictly closer, `Vector3.Length`, as EA): out stations that win neither end stay
out (they lose EA's loop, answer = loaded stations); an out winner pages in only when the body then builds the station route (the
same test: both found, not the same station, saving enough distance or the hover-train interaction); when the body would return,
the answer is empty and it returns at that test. A tie at a minimum with an out record falls back to the narrowed page-in. The hook
names the caller, so this hot query does no stack read.
**Map tags and the real-estate list (class 2) [verified, static].** `MapTag` keeps a `GameObject` target, subscribes to its
`ObjectDisposed` in the constructor and its subclasses read the target (`ActiveCareerMapTag` the career rabbit hole, clicks route
to `Target`); `RealEstateManager.FindProperty(rh)` keys property data by the object. With `kCloudedStableIds`
(`gaps/clouded-identity-1205`), a lazy tag would need: hooks on the base `MapTag.Target` / `ObjectGuid` / `Position` getters
(subclass overrides bypass them), a constructor path that takes a stable id instead of an object, and a reattach entry that
re-subscribes `ObjectDisposed` when the lot pages in. Every `new XMapTag(rh, …)` site still needs a real object to construct.
Left paging in (type-narrowed); a design after the identity module lands, not built here.
**Class 4 frequency [verified callers, rate inferred].** `MapTagManager.Reset` ×2: household switch, travel return, world load;
`EnsureLawEnforcementWorkers`: a new private-eye job; `Stadium.StartNewGame`: new game / world start; 3 without a managed caller or
dev-only. All rare: left as is (exact needs every row).
**Site lookup cost.** `RhqCaller` (up to 12 `StackFrame` reads) is timed: `rhqstats` prints `lookups <n>/<us>us`. It runs only on
rabbit-hole queries while rabbit-hole rows are out; the hot station query no longer uses it. Replace the rest with per-caller flags
only if the run shows it matters (more than ~1 ms per sim-minute).
**Still paging in (type-narrowed, never every row while the records are usable): 48 of 95** [counted against the §69.1 classes]:
class 2 (12) + class 4 (7) + class 3 without pads, H4 and station (24: closest sites without a position at the query, first /
type match, type + lot job creation and opportunities, store UI picks, `AcademicCareer.OnLevelUp` (types joined in a loop),
`Occupation` job creation (filter + shuffle), `OpportunityManager.GetLotTarget` (iterates the proxies' lots), hover-train `Run`
(closest + random index)) + class 1 not built (5).
Code: `CloudedRhQuery.cs` (pad, station, mark), `CloudedRhQueryCore.cs` (`OrderByRank`, `Draws`, `StationWin`,
`StationProceeds`), native `ClRngImpl` (`clouded.cpp`, IC `Rng`). Self-test `tools/selftest/rhquery` 16/16 mutants. Builds rebuilt
under the same names (`ts3fixes.clouded-rhquery-1205`, `-off-1205`, `native.clouded-rhquery-1205`); the queue's on arms read back
`rhqstats on True records N lookups n/us` (per class: `pad`, `paddraw`, `station` page-ins next to `unknown` / `pick`).
Ledger candidates (ids at merge): query order A-then-B hash buckets with head insert and rehash reversal, Count walks only A [V];
the 26 pad sites draw once and read only the drawn slot [V]; mark-rank order equals the marking session's order [V construction],
equals a vanilla session's order except (a)-(c) [I]; MapTag needs a live target at construction [V].

## 62. Map tags of clouded rabbit holes: design C (2026-12-05, `kCloudedMapTags`, static, built, not run)

Rodney 2026-12-05 ~11:25 PHT: "build C now": the most mod-robust design. Mods only ever see EA's map tag types; a tag on a clouded
lot holds the target's stable id (the record, §69.2 / §65), known EA readers are served from the record, any other access to the
target pages the lot in first. Branch `gaps/maptag-c-1205` (on `gaps/rh-live-1205`). Code: `CloudedMapTag.cs`,
`CloudedMapTagCore.cs` (pure), small hooks in `CloudedRabbitHoleLive.cs`, `CloudedBorn.cs`, `CloudedRhQuery.cs`. Switch
`kCloudedMapTags` (default off; needs `kCloudedRabbitHoleDeferredQuery` for the records, so also `kCloudedRabbitHoleLive`).
Source: one static pass over the decompiled Steam 1.67 script DLLs and UI.dll (not committed).

### 62.1 Lifecycle [verified, static]
- `MapTag` (abstract, `[Persistable]`) keeps a private `GameObject mTargetObject` and `Sim mOwner`; `Target` is a virtual getter;
  `ObjectGuid` = `Target.ObjectId` (else invalid), `LotId` = the target's lot id only when the target is a `Lot`, `Position` =
  Invalid unless the target is a stellar observatory, `UsesCustomPosition` = target is an observatory.
- `MapTagManager` (one per Sim that has one; `Sim.MapTagManager`) keys `mMapTagList` by `tag.ObjectGuid`. `AddTag(MapTag)` dedupes by
  that key; `AddTagInternal` calls `OnAddedToManager`, which subscribes the target's and owner's `ObjectDisposed`; the handler
  `ObjectDestroyed` removes the tag from the owner's manager. `RemoveTag` unsubscribes. `Reset` (household switch, travel return,
  world load) = `ClearMaptags` + rebuild: Sims, home / private lots, roles, City Hall tags (H3), then `GetObjects<RabbitHole>()`
  (each with `RabbitHoleTuning.kHasMaptag` gets `AddTag(rh)` -> `rh.CreateMapTag` = `new RabbitHoleMapTag(rh, actor)`;
  `kReplaceLotMaptag` takes its lot out of the lot list), shells, then a lot tag for each community lot left.
- No EA class derives from `RabbitHoleMapTag`; 71 rabbit-hole classes override the per-type getters (icon key etc.), which read statics.
- Lot targets (`HomeLotMapTag`, `VenueMapTag`, `NeighborLotMapTag`, ...) never cloud: the `Lot` object stays when its contents are out.
  Clouded targets are objects on out lots: rabbit holes (here), shells, opportunity / career targets (household jobs keep their
  rows in, §68.3).
- Map draw (UI.dll): `MapTagController.GetMaptagPos` uses the lot box when `LotId != 0`, else the object box by `ObjectGuid`
  (`UIManager.GetMapTagInfo`), else `Position` when `UsesCustomPosition`. `MapTagWin.Update` attaches the window to the object by
  `ObjectGuid` (lot id 0) and drops the tag when `GetObjectWorldPosition` is Invalid; else to the world position. Filters read
  `FilterType`, culling `AlwaysShow` / `ShouldShowActiveSimPlumbob`, icons come from `MapTagsModel.GetRabbitHoleIconKey` /
  `GetAdditionalRabbitHoleIconKeys` (both `GameObject.GetObject<RabbitHole>(tag.ObjectGuid)`). Click: `MapTag.ClickedOn` ->
  `Target.OnPick`; camera `FocusOnRabbithole(ObjectGuid)`. The camera map-view callbacks only refresh the list.

### 62.2 Readers of a rabbit-hole tag's target
| reader | served from the record | needs the object (page-in first) |
|---|---|---|
| manager key, `HasTag` / `GetTag` / `RemoveTag` / `RefreshTag` | `ObjectGuid` = record id | |
| draw position | `LotId` 0, `UsesCustomPosition` true, `Position` = record position (the proxy position, not the box centre: the tag sits up to half the building height lower [inferred]) | |
| map window attach | `ObjectGuid` Invalid inside `MapTagWin.Update` only (attach to the position); the window's real-estate line for that rabbit hole is empty until a page-in [inferred, minor] | |
| `FilterType`, `AlwaysShow` | tuning from a prototype (uninitialized instance of the record's type, never handed out); hospital / science-lab conditions as EA's | |
| `ShouldShowActiveSimPlumbob`, `ContainsNonActiveHouseholdSims`, `SimsInside` | false / false / empty: nobody is inside an out rabbit hole (§68.4 refuses a re-cloud with Sims inside) | |
| `LotAddress` | the lot's address | |
| icons | the prototype's `RabbitHoleMapTagIconKey` / `AdditionalRabbitHoleMapTagIconKeys` | |
| `HoverText` (catalog name, per object), `Hours` (sale state), `ClickedOn`, every other `Target` read (mods, unlisted EA code, casts) | | yes: hover, click and unknown callers |

### 62.3 Mod readers (local NRaas copies and the other mod sources in game-copy, read only; 2026-12-05 grep)
Both NRaas trees hold the same 193 files that name `MapTag` (hash-equal); no other local mod source touches map tags.
| mod | what it reads or does | rabbit-hole / shell tag? | runs from | served or paged in |
|---|---|---|---|---|
| Tagger (MapTagHelper, Tagger) | `GetCurrentMapTags` over all tags; for `TagType == Venue`: `LotId`, `Owner`, `RemoveTag(ObjectGuid)`, `AddTag`; never `Target` | shell tags (EA's `ShellMapTag` is type Venue); rabbit-hole tags filtered out by type | UI events (live mode, selection, map refresh) | `TagType`, `ObjectGuid`, `Owner` served; shell tags of clouded lots do not exist yet (§62.7) |
| Tagger (TrackedSim) | `HasTag(sim.RabbitHoleCurrent)`; `PreyMapTag.Target` (a Sim) | existence check only | UI | `HasTag` keys by the object id = the record id |
| ErrorTrap (DereferenceMapTag, DerefMapTag) | dereference pass: `GetCurrentMapTags` as keys, `OnRemovedFromManager`, writes `mTargetObject = null` on a tag whose target is a destroyed object | all tags | its cleanup pass | a clouded tag holds no object, so the pass has nothing to clear on it; a reattached tag holds the live object |
| Traffic, Mover, StoryProgression, Common (DreamCatcher) | own tag types, `ResetMapTagManager` / `ActiveMapTagManager.Reset()` | Reset: all tags | tasks, UI | Reset goes through the §62.4 Reset hook (records, no page-in) |
| Traveler, Register, Career, MasterController | map-tag pickers, `MapTagController` subclass, text keys | no | UI, boot | not affected |
No mod reads `Target` of a rabbit-hole or shell tag, and none reads map tags from an interaction Test or autonomy scoring path
[verified, grep of the local copies; Simler90's decompile matches EA's call sites]. Any other or future reader of `Target` pages in
and gets the real object; it logs once: `maptag: unknown caller asm=<assembly> site=<type.method> pagein lot=<id>` (EA map-tag /
UI sites log as `maptag: needs object`).

### 62.4 Built
- Reset: a per-caller flag (`MapTagManager.Reset` hook) answers its `GetObjects<RabbitHole>()` with the loaded ones only (no page-in,
  no stack read) when every out record's type is servable (`CreateMapTag` not overridden, tuning readable from the prototype); else
  the §69 narrowed page-in as before. After Reset, each out record with `kHasMaptag` gets `new RabbitHoleMapTag(null, actor)`
  through EA's `AddTag` (dedupe by id: no duplicate). `kReplaceLotMaptag`: inside Reset after its rabbit-hole query, `AddTag(lot)`
  for that lot returns null, as EA's list removal does.
- Unknown access: `MapTag.get_Target` on a clouded tag pages the lot in (`CbPageIn`), reattaches, returns EA's field (the real
  object). A failed page-in or a worker-thread read: §62.6.
- Reattach list (`sMt`, tag -> record; the identity catalogue entry of §65.3 is not merged here: same role, own table, fold in at the
  merge): page-in by any path (swept each step) sets the target back and re-subscribes `ObjectDisposed` (EA's private handler);
  object missing or of another type = `maptag: dangling`, EA's tag removed and EA's `AddTag` remakes the lot's tags. Re-cloud:
  `RhRecloudDetach` calls `MtRelease` (unsubscribe, then record, then field null: the key stays) before the dispose; any other tag
  type with a target on the lot refuses the page-out (`MtRecloudRefusal` after `RhRecloudRefusal`). Reset drops the manager's
  stale entries first.
- Household, selected and unknown Sims: tags are display only; their values equal EA's except the position note above; household
  job buildings never cloud (§68.3), so `WorkMapTag` / `ActiveCareerMapTag` never hold a clouded target. Save: §62.5.
- Harness ops `maptagstats` (clouded / added / served / pageins / reattached / dangling / released + per-site list) and
  `maptagprobe` (an outside `Target` read of the first clouded tag: `real=True clouded=False` expected).
- Self-test `tools/selftest/maptag` (core + hook shape, 9/9 mutants killed). Build `ts3fixes.clouded-maptag-1205` (rh-live base
  switches + `kCloudedRabbitHoleDeferredQuery` + `kCloudedMapTags` ON, test only); native unchanged (`native.clouded-rhquery-1205`).
- Open: shells (`GetObjects<Shell>` in Reset) on an out lot get no tag (as any clouded object); City Hall tags (H3 in Reset) still
  page City Hall lots in; the queue (`clouded-maptag-1205.json`) is in the handoff `docs/handoff/maptag-c-1205.md`.
Ledger candidates (ids at merge): MapTag keys by `Target.ObjectId`, subscribes `ObjectDisposed` at `OnAddedToManager` [V]; map draw
positions by lot box, object box or custom position [V]; no EA subclass of `RabbitHoleMapTag` [V]; per-type rabbit-hole getters read
statics, so a prototype answers them [I, checked on Hospital, 71 overrides not each read].

### 62.5 Save [verified, static]
EA never writes a map tag through the manager: `mMapTagList` and every other tag field of `MapTagManager` are `[Persistable(false)]`.
A tag reaches a save only through its owner's `ObjectDisposed` invocation list (`OnAddedToManager` subscribes `OnOwnerDestroy`;
delegates are saved, docs/09). `MtSaveHook` on `OptionsModel.SaveGameSynchronous` (Save, Save As and the async `SaveGameTask` all
write inside it): `MtSweep()` first (lots already in reattach), then every tag still clouded leaves its owner's list for the write
and is back in a `finally` right after. So no tag with a null target is written and no mod data either; after a load EA's Reset
rebuilds every tag (vanilla saves carry the same tags only as orphans that Reset never uses). The page-all of §65.2 is not on this
branch; at the merge it runs before this hook's sweep, which then finds nothing left. Counter `saveout` in `maptagstats`; log
`maptag: save, clouded tags kept out of the write n=`.

### 62.6 Null cases closed (2026-12-05)
- Page-in fails: up to 3 page-ins in a row (`CloudedMapTagCore.RetryPageIn`). Any failed try pins the lot in for the session
  (`sMtPinned`: `MtRecloudRefusal` refuses its re-cloud; logged `maptag: lot=<id> pinned in for the session`). If all 3 fail, the
  tag stays clouded (no dangling verdict on a lot that did not come in) and reattaches when the lot comes in by the background
  fill's backoff; if the object is in the world anyway the caller gets it. Left: all 3 failing and no object = the caller sees
  `null`, which is EA's own answer for a tag whose target is gone (`ObjectDestroyed` nulls the field); counter `failed`, log
  `maptag: no object for lot=...`. A native page-in failure is the only way there [inferred: no such failure seen in the clouded
  runs so far].
- Worker thread [verified, static]: the only managed code off the sim thread is the autshadow M5 worker (autonomy scoring). EA
  reads tags outside MapTags / UI only for `SelectedSimMapTag` (VideoCamera, CarUFO), `PassportShow` (Passport) and lot tags
  (Relationship), none from a Test; no mod in §62.3 reads tags from a Test. If one ever does, `MtNeed` on the worker does no
  page-in: it aborts the worker pass (`AutShadowNative.Abort(kReasonOther)`), so its result is thrown away and the sim thread runs
  the same scoring, where the read pages in and gets the real object. Counter `worker`.
- Tag height: `MtRelease` (re-cloud page-out, object still in) records EA's own draw point (`MapTagController.GetMaptagPos`: object
  box centre, y at the box top, from `IUIManager.GetMapTagInfo`), and `Position` serves it. Born records (mark time) still carry
  the proxy position: §62.7.
- Harness ops: `maptagreset` (EA Reset on the active manager, then stats), `maptagpos-base` / `maptagpos` (EA draw points of the
  control game vs the served positions), `maptagstats` adds `retries failed worker pinned saveout`.
- Queue `tools/harness/queues/clouded-maptag-1205.json` (SV + BP, NOT ARMED, dry-run clean): control game stores careers + EA draw
  points; game 2: rows out -> `maptagreset` (pageins 0) -> map view on/off x3 (pageins 0) -> `maptagpos` (soft) -> `maptagprobe`
  (`real=True clouded=False`) -> stats (reattached >0, dangling 0, failed 0, worker 0) -> rhquery gates -> save while clouded ->
  reload -> stats (dangling 0); `scriptErrorsMax 0`, careers equal (household untouched). Re-cloud keeping the tag needs the
  re-cloud branch (gaps/f2-recloud-desim-1205): not in this queue.
- Build `ts3fixes.clouded-maptag-1205` rebuilt (same switch set); native unchanged.

### 62.7 Open (next agent)
1. Born records: the mark (`RhRecMarkAll`, native `Mark` 7/8, 8 words all used) stores the proxy position, not EA's draw point.
   Needs a native record word set (op 9: tag x, y, z; parse backward compatible) and `MtVanillaPos` at the mark; then `maptagpos`
   becomes a hard gate.
2. Shells on clouded lots (`GetObjects<Shell>` in Reset): no tag yet; same pattern (record at mark, `ShellMapTag` served by
   `LotId` / `ObjectGuid` / `TagType`, `Target` pages in). Tagger reads shell tags (`LotId`, `Owner`): `ShellMapTag.LotId` reads
   `Target.LotCurrent`, so it must be served before shells can carry clouded tags.
3. City Hall (H3 in Reset) still pages City Hall lots in at every Reset: find which object reads it needs and serve them from the
   record when exact.
4. Fold `sMt` into the §65.3 identity catalogue (`kCustom` entry `maptag`) at the identity merge.
Ledger candidates (ids at merge): map tags never saved through the manager, only as owner-event orphans [V]; no mod in the local
copies reads a rabbit-hole / shell tag's `Target` or reads tags from a Test [V, grep]; native page-in failure is the only null left [I].

### 62.8 Second step: born tag height, shells, City Hall (2026-12-05, static, built, not run)
Items 1-3 of §62.7 built on `gaps/maptag-c-1205`; build `ts3fixes.clouded-maptag-1205b` (same switch set as 1205) +
`native.clouded-maptag-1205b`; queue `clouded-maptag-1205b.json` (SV + BP, NOT ARMED, dry-run clean). The armed
`clouded-maptag-1205` queue and its build are unchanged.
- **Born tag height** [built]: native `Mark` op 9 (x, y, z bits of EA's draw point on the last record; `r` lines get v8..v11,
  v11 = 1 when set). Parse takes 9 or 13 fields; a reader that expects 8 words stops after v7, so old natives read new lists.
  Internal-call version 2 (`CL_IC_VERSION`; the export struct stays 1): managed sends op 9 only on version >= 2. `RhRecMarkAll`
  calls `MtMarkTag` per rabbit hole (EA's `GetMapTagInfo` box, the same formula as the re-cloud point); unread = no op 9 and
  the record position stands in. `RhqRecs` reads v8..v11, `MtAddPending` serves it; `maptagpos` is a hard gate in 1205b.
  Records are in the skip list beside the world (sidecar), never in a save.
- **Shells** [built]: the mark writes one record per `Shell` after every rabbit hole (rabbit-hole ranks unchanged), then a
  marker record (lot `FFFFFFFFFFFFFFFF`, key `5E11A7ED`). `RhqRecs` keeps shell records apart (`sMtShellRecs`); no marker =
  a list marked by an older build: out shells get no tag, as before (fail closed). Reset: shells on out lots that EA's
  `Shell.CreateMapTag` would tag (community lot, or not a `BuildableShell`) get EA's `ShellMapTag(null, actor)` through EA's
  `AddTag`; their lots get no lot tag after Reset's shell query (flag set in the `GetObjects(Shell)` hook), as EA's
  `list4.Remove` does. Served from the `Lot` (it stays): `LotId` (= record lot; Tagger's read), `FilterType` (public spaces,
  nightlife by the lot's venue type, real estate by `IsPurchaseableVenue`), `LotName`, `LotAddress`, `Hours`, `ShowHotSpotGlow`
  (read by `MapTagWin.Update` every refresh), and nobody inside (plumbob, household, inside list). Position / custom position
  stay EA's (Invalid / false: shells draw by the lot box). `Owner`, `TagType`, `ObjectGuid` are EA's fields or the record id.
  Re-cloud release and reattach take shell tags like rabbit-hole tags; any other tag type still refuses the page-out.
- **City Hall at Reset** [built]: Reset's H3 `GetRabbitHolesOfType(CityHall)` reads `ShowInProgress` (the firework flag) and
  `RewardAvailable(actor)` (award lists keyed by Sim description id) per hall. An out hall is answered from the records:
  Reset gets the loaded halls only (no page-in, site `maptag reset cityhall (records)`). Exact when an out hall's answers are
  false/false: a born hall is the world-file hall (flag false, lists empty) [inferred, docs/51 candidate; the queue compares
  with a page-in: `maptagch` then `maptagch-in`]. A hall paged out by a re-cloud this session may hold state: then the old
  path (its lot pages in).
- Harness ops: `maptagpos-base` also stores every shell tag of the control game; `maptagshells` (equal / differs / missing /
  clouded); `maptagch` (City Hall tags of the active manager + served-site calls); `maptagch-in` (City Hall lots paged in,
  EA Reset, compared). Log `maptag: mark shells N`. Selftest `maptag` 15/15 mutants, native `TestClouded` 13-field records.
- Household, selected and unknown Sims: display tags only; every served value equals EA's for the same lot state; City Hall
  answers are per actor but read only award lists that a born hall has empty.
- Open: re-cloud keeps the tag (needs gaps/f2-recloud-desim-1205); fold `sMt` into the §65.3 identity catalogue; shells are
  marked only when the mark has rabbit-hole proxy rows (`RhRecMarkAll` returns early otherwise: shells fail closed).
Ledger candidates (ids at merge): a born City Hall answers `ShowInProgress` false and `RewardAvailable` false [I];
`GetMapTagInfo` returns the box at mark time (after a first-visit load) [I, the queue's hard `maptagpos` measures it].

## 74. Household job / school lots clouded between commutes (2026-12-05, `kCloudedRabbitHoleHousehold`, static, built, fails closed)

Decision (Rodney 2026-12-05): a household Sim's job / school lot may cloud while nobody of the household needs it; it must be in
while a household Sim works there, commutes there or its commute window is open. Non-household Sims: as rh-live (§68.3, their
rows may stay out at any time outside the unseen commute window; checked, no change). Branch `gaps/rh-household-1205` (on
`gaps/rh-live-1205` 7bde24f6e). Code: `CloudedRabbitHoleHousehold.cs`, `CloudedRhHouseholdCore.cs`; hooks: `RhLiveMust`
(household-scope occupations use `RhHhMust`), `RhHook.FixHook` (park), `RhTick` (`RhHhAfterRebind`), `CbStep` (`RhHhTick`).
Switch `kCloudedRabbitHoleHousehold` (default off, needs `kCloudedRabbitHoleLive`; off = no hook installed).

### 74.1 Rule (`CloudedRhHouseholdCore.MustLoad`)
A rabbit-hole row stays in while any household / selected / unknown-scope occupation it may host (career map, §68.2) has: unknown
facts, an unclassified or unguarded reader (74.2), a Sim inside a rabbit hole, a work / school / carpool trip in the queue, a
pending on-demand page-in, an unreadable schedule, or an open commute window: work start - 3 h (two-hour alarm at start - 2 h
[V] + 60 sim-min page-in margin) to shift end on a work day; a shift over midnight and a lead over midnight are open (fail
closed). Otherwise it may stay out. Park: at load a household-scope job whose building is out is put back into the
`CareerManager` unbound (`mCareerLoc` null, `mCareerLocOwnerGuid` kept: the property setter would clear the id [V]) after EA's
fixup ran without it; the rh-live rebind (`CareerManager.OnLoadFixup` once the building and its replay are in) binds it.

### 74.2 Readers of the job building (census `tools/selftest/rhhousehold/readers.tsv`, 90 rows, one static pass, Steam 1.67)
G 24 (answer from the mark record: lot, position, name, type; e.g. `CarpoolLotEndLocation`, `ScheduleCarpool`, `OnStartup`,
`SetLevel`, graduation names), P 30 (page in first: `Career.CreateWorkInteractionInstance` is the choke point for the go-to-work
alarm, HUD Go to Work / School, carpool and bus drop-off [V]; bypasses: beepers, ProSports game push, car menu, teleporter /
routine machine, phone call-in-sick, fake-sick end alarm, holiday bonus, `LeaveJobNow`, opportunity setup / target / completion),
S 5, W 17 (reachable only while the Sim is at work / inside: the lot is in by rule), F 14. The F rows are EA code that destroys
an unbound job or reads the building with no stand-in: `CareerLoc` setter, `Career.OnLoadFixup` fallback to `Locations[0]`,
`CareerManager.OnLoadFixup` quit loop, `RepairLocation`, `FixUpCareersAndCareerLocations` (every build/buy exit and Edit Town,
all households), `CareerLocation.Dispose` (repairs or quits every worker, NPCs too), `SimDescription.AssignSchool` (Sim creation,
age-up: re-enrolls another school), `Household.ImportContent`, `FindClosestCareerLocation`, `OfficeLocation`, `Sim.CareerLocation`
(autonomy stops scoring work-building interactions), `WorkMapTag.Target` (map tag gone), `Opportunity.MapTagTarget` [V].
In code (`RhHhReaders`, generated from the TSV) every G / S / P / F row installs through `RhHhTodo` (false) until its guard is
built, so `RhHhReadersOk` is false and nothing parks: **household lots stay in today (fail closed)**. To build: 73 guards.

### 74.3 Commute timing (proof, [V] unless marked)
Alarms: two-hour warning at start - 2 h; go-to-work push from it at start - `AverageTimeToReachWork` (measured route history,
never the building position), clamped to start - 2 h; carpool at start - 1 h; walk faster at start - 0.5 h / - 0.25 h; start
alarm; end alarm. The page-in (start - 3 h) precedes the earliest alarm, and the rebind runs `CareerManager.OnLoadFixup`, which
sets the work-day alarms for today's times still ahead: the Sim leaves at the vanilla time, wait 0. Late arrivals cost pay and
performance (pay from `mTimeStartedWork`, set in `Career.StartWorking`; no separate late penalty; `mSkippedDayOfWork` cleared on
arrival). A late page-in (load inside the window, on-demand) is synchronous on the sim thread, so sim time does not advance [I];
any measured wait is logged (`rhhh late page-in sim= wait=`) and the compensation is `CompensatedArrivalHour` (arrival moved back by
exactly the wait, never more) at `Career.StartWorking` (hook not built yet, part of the 73). Not deferred: Occupation / Career
fixup work besides the bind (task listener, anniversary alarm, carpool, career events) runs at rebind, so it is missing while
parked; the census says run the fixup and skip only the bind (a G/P item in the to-build list).

### 74.4 Lots cloudable (upper bound)
Per world at most the household's own job / school lots (new game: 0-2, §68.5); with readers ok they join the 96 rh-live lots.

### 74.5 Self-test, build, queue
`tools/selftest/rhhousehold` (core rules, 16/16 mutants killed: never late because of us = page-in before the two-hour alarm +
exact compensation, unclassified reader = in; reader table: every census row in the game table with its class; switch off;
household / unknown scope only). Build `ts3fixes.clouded-rhhh-1205` (rh-live set + household ON, test only; native unchanged =
`native.clouded-proxy-1205`). Queue `clouded-rhhh-1205.json` (NOT ARMED; SV + BP; repros `clouded-rhhh-sv/bp`): game 1 vanilla
control (careers + per-shift commute log `rhhh commute`), game 2 parked jobs, readers no throw, manual Go to Work early,
rabbit-hole Tour, 2 sim-days, `commute ... waited 0 ok`, careers equal. It fails at `rhhh ... readers ok` until the guards are built.
Ledger candidates (ids at merge): `CareerLoc` setter clears the owner id [V]; `CareerLocation.Dispose` repairs / quits every
worker [V]; build/buy exit runs `FixUpCareersAndCareerLocations` [V]; `Career.OnLoadFixup` falls back to `Locations[0]` [V];
`CreateWorkInteractionInstance` is the work-trip choke point [V]; a synchronous page-in advances no sim time [I].

### 74.6 Guards built (2026-12-05, second pass): 37 of 73, 36 still `RhHhTodo` (household lots still stay in)
- **Park redesign (design note, replaces the take-and-give-back):** `FixHook` masks the owner id of every household-scope job,
  school and quit career whose building is out and whose lot is one known out row (`RhHhLotOf`: exactly one rabbit-hole row may host
  the career, else no mask = old hold, fail closed), runs EA's `CareerManager.OnLoadFixup` in full (tones, level, hours history,
  work-day alarms, career events, `OnStartup` carpool), then restores the id in a `finally`. `Career.OnLoadFixup` binds only when the
  id is valid [V], so only the bind (and its `Locations[0]` fallback) is skipped; nothing is deferred. Once the lot is in,
  `RhHhBind` does EA's bind step only (location whose owner id matches; Sim added to its `Workers`), for job, school and quit careers;
  a building missing after page-in falls back to EA's own fixup. F rows now G: `CareerLoc` setter (we write fields only),
  `Career.OnLoadFixup`, `CareerManager.OnLoadFixup`, quit loop, `Household.ImportContent`.
- **`Career.RepairLocation`:** parked = return (vanilla's career is bound, `RepairLocation` returns at once [V]).
- **`FixUpCareersAndCareerLocations` (build/buy exit, Edit Town):** a parked job / school reads as bound for the call (an
  uninitialised `CareerLocation` placeholder nobody lists), so neither `RepairLocation` nor the school `LeaveJob` + `AssignSchool`
  branch runs, as in vanilla; restored to null in a `finally`. The rest of the method (boss / coworker maps, invalid occupations)
  reads `mbIsValid` only [V].
- **`SimDescription.AssignSchool(bool)`:** a parked school pins vanilla's answer (bound school kept, returns false [V]); a teen
  still in elementary school goes on to EA's high-school choice (does not read the parked building).
- **`CareerLocation.Dispose`:** the re-cloud detach parks household workers first (field null, owner id kept, out of `Workers`), so
  Dispose neither nulls nor quits them; the re-cloud refusal counts only household workers that cannot park now. Shortcut: park on
  re-cloud needs a career with one building in the world (`Locations.Count == 1`).
- **Carpool (G x5):** `Career.CarpoolLotEndLocation` answers `LotManager.GetLot(RhHhLotOf)` for a parked career (covers
  `ScheduleCarpool`, `OnStartup`, `OnOwnerBecameSelectable`, `SetLevel`) [I: the rabbit-hole proxy stands on the rabbit hole's lot].
- **By window (P/G x8):** the commute window now ends at shift end + 15 sim-min (`kEndMarginMinutes`), so EA's end alarm
  (FinishTime + 0.016 h: fake-sick branch, anniversary, `CheckForReward`) finds the lot bound; the go-to-work alarm, carpool and bus
  drop-offs run inside the window [V]; `SchoolRabbitHole` runs inside the building.
- **Policy (G/S x15):** null answer equals vanilla or the path never reaches a parked career (table rows name `RhHhPolicy`).
- **Late page-in fix:** hook `Career.StartWorking` (after EA): `mTimeStartedWork` moved back by exactly the logged wait
  (`CompensatedStartTicks`, never forward, never more), so `FinishWorking` pays the vanilla hours [V pay formula]. The wait counts
  from the vanilla leave hour `LeaveHour` = start - `AverageTimeToReachWork` (clamped to 2 h). Performance accrued per hour at work
  is not compensated [I, small; needs a measured A/B].
- **Census re-check of bypasses:** every decompiled file that pushes `WorkInRabbitHole` / `GoToSchoolInRabbitHole` or reads
  `CareerLoc.Owner` / `OfficeLocation` / `Sim.CareerLocation` is in the census except `BoardingSchool` and `HouseParty`, which only
  cancel the work interaction [V grep]. The known bypasses of the choke point stay P: beepers, ProSports push, car menu, teleporter,
  routine machine.
- **Still `RhHhTodo` (36):** the choke point and its HUD / car / teleport callers (a page-in is not synchronous: objects init over
  frames, so the hook needs a stand-in interaction that waits for the rebind; callers do not accept null [V]), `LeaveJobNow` x2,
  transfers, debug assign / carpool cheat, holiday bonus, phone call-in-sick, beepers, ProSports x3, opportunities x4, worklot bonus,
  graduation names x2, Film age-up, Restaurant / `BeforeExitRabbitHoleAndRouteAway` / `InRabbitHole` (NRE on a parked career; a
  hide-the-parked-job wrapper gives vanilla's answer at 548 [V], others unread), `FindClosestCareerLocation` (the rh-live
  `Locations` page-in fills the list only after replay), `OfficeLocation`, `Sim.CareerLocation`, `WorkMapTag.Target`,
  `Opportunity.MapTagTarget`. Map tag: page in the household's job lots on map-view open is the default plan; not built (no map-view
  hook yet); `kCloudedRhHouseholdMapTagRecord` not added.

### 74.7 Third pass (2026-12-05): work-trip stand-in, beepers, ProSports; 46 of 73, 27 still `RhHhTodo`
- **Choke point:** `Career.CreateWorkInteractionInstance` (non-virtual, the only builder of the work interaction [V]; callers: go-to-work
  alarm, `CreateWorkOrCarpoolInteractionInstance` fallback, carpool and bus drop-off, `CarpoolManager`, `SchoolRabbitHole`) returns,
  for a parked job, a stand-in `RhHhWaitWork` on the Sim: `RhHhDemand` pages the lot in, `Run` sleeps a frame at a time until RhTick
  has bound the job (replay done + `RhLiveReady`, the same readiness the rebind uses; ceiling 5 min real, cancel = vanilla cancel),
  then pushes EA's own work interaction as its continuation (must-run). Its `Test` is EA's `WorkInRabbitHole` / `GoToSchoolInRabbitHole`
  test without the building match (that clause holds in vanilla for the bound building) [V]; greyed-out tooltips are not ported (the
  stand-in never shows in a pie menu). Leave time unchanged; a wait past the vanilla leave hour is logged and paid back (§74.6).
  The type name contains "Work", so `RhHhCommuting` keeps the lot in while it is queued.
- **Beepers** (LawEnforcement, Medical): EA's handler runs (alarms, TNS, counters); its last statement, the push on `CareerLoc.Owner`,
  throws on a parked job and is replaced by the stand-in (same `AddNext`, priority, flags) [V: the push is the only building read].
- **ProSports never parks** (`RhHhNoPark`, old hold): `GamesTillSeasonEnds` reads live stadium state any time and the game-day push
  uses `Sim.CareerLocation` from an alarm outside the work-day window; no record can stand in.
- **Multi-building careers** (no unique out row) keep the old hold, now logged (`rhhh no park`).
- **Static reads for the next pass [V unless marked]:** hide-the-job wrapper equals vanilla for `BeforeExitRabbitHoleAndRouteAway` (548)
  and `InRabbitHole` (3290, same RNG draws), NOT for `Restaurant.GetCostForSim` (all-restaurant chef discount lost) nor
  `Opportunity.CheckRequirement` NotWorkplace (guid 7 restaurant branch flips the answer): those two need the record (rabbit-hole
  type / career level) instead. Performance: accrues per tick in `UpdatePerformance`, independent of `mTimeStartedWork`; a late
  arrival of N min loses r·N/60 (r = at-work `LastPerfChange` x multipliers), and `mHoursToReachWork[0]` records the longer commute
  (shifts later leave hours): both need compensation (credit r·N/60 once after the first at-work `UpdatePerformance`; skip the
  commute-history sample of a waited trip) [I: exact only if perf metrics do not change in those minutes]. Carpool end lot:
  `RabbitHoleProxy` is the building itself except for combo-building pieces, whose proxy is the combo building (its lot) [V], so
  `RhHhLotOf`'s row lot is right for both [I: combo row = combo lot]. Map view: `CameraController.OnCameraMapViewEnabledCallback`
### 74.8 Fourth pass (2026-12-05): interaction waits, beeper narrowed, performance credit; 52 of 73, 21 still `RhHhTodo`
- **Interaction-run readers (P, wait inline):** `Teleporter` and `RoutineMachine` `TeleportToWorkOrSchool.DoTeleport`, `AgeUp.RunNonPersistable`
  (Film), phone `CallToTakeUnpaidTimeOff.OnCallFinished`, `Terrain.DEBUG_Carpool.Run` (the only caller of `ScheduleCarpoolDebug` [V grep]),
  `SocialCallback.BeggedForJobBack` (target's job): `RhHhWaitSim` pages the lot in and waits for the rebind (`RhHhWaitBound`) before EA's
  body, which then runs on a bound career = vanilla. `SocialTest.TestBegForJobBack` reads only `CareerLoc != null` [V]: a parked job reads as
  bound for the call (placeholder, as in the FixUp guard).
- **Beeper catch narrowed:** the stand-in replaces the NRE only when the job is parked, EA's last block ran (Law: `mBeeperEventsThisWeek`
  changed; Medical: `mIsSpecialWorkTime` / `mHourSpecialWorkTimeEnds` changed), the Sim's queue exists and the throw is in the handler's own
  frame (or no frame is readable); everything else rethrows (`CloudedRhHouseholdCore.BeepIsOurs`, 6 self-test cases, 3 mutants).
- **Commute record [V]:** `WorkInRabbitHole` starts its commute timer inside its own Run (`previousDateAndTime`, WorkInRabbitHole.cs:188) and
  reports it at :210; the stand-in waits before that interaction exists, so our wait is never in `mHoursToReachWork`. Subtracting it would
  make the sample shorter than vanilla, so nothing is subtracted. Residual [I]: a later start can pick the fast-walk / run style (HoursUntilWork
  lower), a shorter route than vanilla's.
- **Performance credit:** lost minutes = min(wait, arrival - start) (`LostWorkMinutes`, 0 when vanilla would also arrive before the start, wraps
  midnight); after EA's first at-work `UpdatePerformance` sets `LastPerfChange`, `AddPerformance(LastPerfChange x lost / 60)` once
  (`rhhh perf credit` log line). [I] exact while the metrics do not change in those minutes. Pay compensation unchanged (§74.6).
- **Map view:** `CameraController.OnCameraMapViewEnabledCallback` pages the parked household job lots in (`RhHhOnMapView`). Minimal fallback
  only: Rodney chose design C (`kCloudedMapTags`, branch `gaps/maptag-c-1205`); the fallback steps aside when that switch exists and is on
  (read by reflection) and can be dropped at merge. The four map-tag / `OfficeLocation` / `Sim.CareerLocation` rows stay F here.
- **Settings fingerprint 85681de410c7 -> 1709ec7f52f3 (builds of 63ea1f788 and d7eb9ba0f):** expected, not a tuning change. All tuning values
  in the two builds.json entries are identical [V, compared key by key]; the template and `Instantiator.cs` did not change between the commits
  [V git diff]. The digest is sha256 of the tuning XML text, which also carries the `<!-- build tag -->` comment, so a different `--tag` or
  `--on` spelling changes it. The pass-4 rebuild with `--tag clouded-rhhh-1205` and the rh-live `--on` set gives 85681de410c7 again [V],
  so 1709ec7f52f3 came from one build with a different tag or `--on` text, same values: no stray tuning change.
- **Still `RhHhTodo` (21):** car menu `GoToWorkOrSchoolProxy.AddInteractions` (plan: hide parked jobs for the call, insert stand-in pairs
  in EA's order; the pie name needs the building, `WorkInRabbitHoleName`), `LeaveJobNow` x2 (emulate workers' coworker / boss unlink over
  `sRhHeld` + parked careers with that owner id; vanilla adds a plain rabbit-hole map tag; School keeps the id), `TransferBetweenCareerLocations`,
  `AssignJob` / `AssignSchool`, `CheckForHolidayBonus`, opportunities x4, worklot bonus, graduation names x2, `FindClosestCareerLocation`,
  `Restaurant.GetCostForSim`, `BeforeExitRabbitHoleAndRouteAway`, `InRabbitHole`, map tags / `OfficeLocation` / `Sim.CareerLocation` (4 F).
- **ProSports:** unchanged (old hold, `RhHhNoPark`); readers listed in §74.7; page-in-on-read not studied this pass.

  (static event, raised by the native callback and `EnableCameraMapView`) is the map-open hook for the household page-in.

### 74.9 Fifth pass (2026-12-05): lend; 70 of 73, 3 still `RhHhTodo`
- **Lend (`RhHhLend`, mod-robust proxy pattern):** a known EA reader of a parked job's building runs with the job bound for the call.
  The rows that may host it page in first (`RhHhDemand`, synchronous); the career's `mCareerLoc` field is set to the building's own
  `CareerLocation` when `RabbitHole.OnLoad` already made it, else to a stand-in `CareerLocation` whose `Owner` is the building object
  (the object exists right after the page-in [I]; when it does not, `Owner` is null and `rhhh read before init sim= why=` is logged,
  capped 20). The field (and the owner id) is restored after the call unless EA changed it. EA's own body then runs on a bound career,
  so every branch, RNG draw and side effect is EA's [V: each site reads only `CareerLoc.Owner` / its members, or unlinks `Workers`].
  Sites: `Career.LeaveJobNow` (workers unlinked, rabbit-hole map tag, setter clears the id as in vanilla), `School.LeaveJobNow` (keeps
  the location across `base`: the restore puts the owner id back), `CheckForHolidayBonus`, `CareerManager.AssignJob` / `AssignSchool`
  (every parked career lent, only when the assigned Sim is parked: story progression's NPC assignments page nothing in),
  `Opportunity.CheckRequirement` (NotWorkplace), `OpportunityManager.GetSetupObject` / `GetTargetForEvent` (also hooked by the combo
  feature, chained) / `GetCompletionEventTarget`, `Sim.IsScenarioForSetObjectWorklotBonus`, `Sim.SetDefaultGraduatedStateIfNeccessary`,
  `School.ApplyGraduation` (graduated school lent too), `Restaurant.GetCostForSim`, `Occupation.OfficeLocation`, `Sim.CareerLocation`.
  The F rows `OfficeLocation` / `Sim.CareerLocation` are P now.
- **Policy:** `TransferBetweenCareerLocations` on a parked job equals vanilla [I]: the old building's `Workers` list does not exist
  while out and is rebuilt from bound careers on page-in, where the moved career no longer points.
- **Job search:** `FindClosestCareerLocation` reads `Career.Locations`, which rh-live pages in first (`RhLiveLocHook`) [I: holds the
  building once `RabbitHole.OnLoad` ran; the queue checks it]. **Map tags:** `WorkMapTag.Target` / `Opportunity.MapTagTarget` ride on
  design C (`kCloudedMapTags`) or the map-view fallback (`RhHhMapOk`).
- **Still `RhHhTodo` (3):** car menu `GoToWorkOrSchoolProxy.AddInteractions` (plan §74.8), `BeforeExitRabbitHoleAndRouteAway` and
  `InRabbitHole` (methods of the generic `RabbitHoleInteraction<,>`: our swap does not target generic types; needs a non-generic entry).
  ProSports: old hold unchanged, page-in-on-read not studied. Late page-in lead / margin: no run yet, so no logged waits to size it from.

### 74.10 Sixth pass (2026-12-05): 73 of 73, readers ok
- **Generic rabbit-hole readers (`BeforeExitRabbitHoleAndRouteAway` :548, `VisitRabbitHoleBase<>.InRabbitHole` :3290):** both read only
  `CareerLoc.Owner == Target` [V], inside generic classes our swap does not target. The hook sits on the callee, `Career.get_CareerLoc`
  (virtual, reached by `callvirt`, never inlined, docs/293; shape 3 on a class field, layout-safe). A bound career returns EA's field at
  once. A parked career still returns null, except when the first EA frame above the getter (our frames and the getter skipped, up to
  7) is one of those two methods, matched on the generic definition (`RabbitHoleInteraction<,>`, `VisitRabbitHoleBase<>`): a mod
  subclass that calls `base` keeps the frame; a mod's own read is an unknown reader and keeps null, as before. It then gets the
  building's own `CareerLocation` when the building is in, else a read-only stand-in whose `Owner` is the object with the parked id
  (null while out). Target is a live rabbit hole the Sim is inside, so `Owner == Target` gives vanilla's answer either way; no page-in, no
  field write [I: ObjectGuid stable across page-in, as the lend uses]. When it is the job building (paged in, not yet rebound), EA's
  `LeaveJob(kFired)` runs through the `LeaveJobNow` lend. `RhHhParkedOcc` now reads the field (no stack walk from our own code).
  Log: `rhhh rabbit-hole read served sim= in=` (first 5). [I] StackFrame names generic frames by their inflated or definition type
  under the game's Mono: checked live by the queue (the rabbit-hole visit step on a parked Sim); a miss = the old NRE, caught by
  `scriptErrorsMax: 0`.
- **Car menu (`GoToWorkOrSchoolProxy.Definition.AddInteractions`):** nothing parked = EA's body. Otherwise `CanBeUsedBy` first, then EA's
  pairs in EA's order: a bound school / job keeps EA's pair (EA's definitions with the car, by reflection), a parked one gets a stand-in
  pair on the Sim (`RhHhCarDef`, `[DoesntRequireTuning]`). Name from the record: work = EA's base `WorkInRabbitHoleName` text [V: only
  Stadium and ServoBotArena override it, both for ProSports, which never parks]; school = the stand-in's own text (shortcut: EA's name
  comes from the tuning key of the building's type, not in the record). Test = the stand-in's vanilla test; greyed tooltip = EA's work
  text (school: none, [I] UI only). Picking it runs `RhHhWaitWork` (page-in, wait for the bind), whose continuation is EA's own car
  work / school definition on the bound building with the same priority and flags. A non-Career occupation next to a parked school
  (not reachable in vanilla [I]) runs EA's body under the lend.
- **Tuning digest 85681de410c7 -> 1475c0e76dd8 (entry `ts3fixes.clouded-rhhh-1205`, commit f97bd0072):** not a tuning-template change.
  The registered file is the default package: its tuning map has all eight `kClouded*` switches of the `--on` set false, every other
  value equal to the 05f2db346 entry [V, compared key by key]. So that queue arm would have been hollow (household off). Replaced by
  `ts3fixes.clouded-rhhh-1205b` from `build/ts3fixes-on-...-kCloudedRabbitHoleHousehold.package`; its map differs from the 05f2db346
  entry in nothing but the tag comment's digest.
- **ProSports:** unchanged (old hold, `RhHhNoPark`), page-in-on-read not built this pass (handoff).

## 70. Special lot kinds: tombs, festivals, dive sites, beaches (2026-12-05, static, built, not run)

Branch `gaps/lots-special-1205` (from `gaps/clouded-integ-1205`). Sources: decompiled Steam 1.67 scripts (paths relative to the
decompiled tree; GS = Sims3GameplaySystems, GO = Sims3GameplayObjects). Switches (all default off, all need `kCloudedBorn`):
`kCloudedTombs`, `kCloudedFestivals`, `kCloudedDiveSites`, `kCloudedBeaches` (`CloudedSpecial.cs`, `CloudedCore.SpecialLifted` /
`TombRuleLifted` / `SpecialHold` / `SpecialDue`). No Sim is touched by any of them (household, selected and unknown Sims unchanged).

### 70.1 Holder table

| Kind | Holder | Stored | EA reader | Read from outside? | Fix | V/I |
|---|---|---|---|---|---|---|
| tomb | traps, secret doors, rubble, levers, hideables, coin piles, sarcophagus flags, warp-well discovery, chest opened | object fields (`TombTrap.cs:1293`, `SecretDoor.cs:93`, `TreasureChest.cs:397`, `RubblePile.cs:214`, `WallLampLever.cs:170`, `Sarcophagus.cs:1195`, `DiveWell.cs:890`) | the objects | no | page holds them (save data); born lot keeps the world file's state | V |
| tomb | trigger links (`TombObjectData` `TriggerInfo`, ObjectGuid keys) | object component | same lot | no | same-lot; a re-cloud needs stable ids (`kCloudedStableIds`, `gaps/clouded-identity-1205`) | V |
| tomb | room info, desired opacities, explored-by lists | **Lot** saved data (`Lot.cs:1760`, `TombRoomInfo.cs:25`) | `TombRoomManager` | refog on household change (`TombRoomManager.cs:937`) | kept on the lot; B2 guards + fog replay (§47.1) | V |
| tomb | keystone panels used | household | `KeystonePanel.PostWorldLoadAdventureFixup` `:215` | household | B2 replay (§47.1) | V |
| tomb | `AdventureComponent.AdventureKeys` (static key -> ObjectGuid, never pruned on dispose) | static | opportunities: `Opportunity.cs:871/1974/3392`, `OpportunityManager.cs:3786/3857/5021/5136/5217/5301`, `TombRoomManager.cs:1409` | **yes** | **hold**: an object listed in `AdventureKeys` at the mark keeps its tomb lot (`adventure key`). Exact page-in on demand needs a hook on ~9 opportunity sites + stable ids: not built | V |
| tomb | TravelComplete resets: chest refill (`TreasureChest.cs:428` -> `:665`), treasure reset (`TreasureComponent.cs:1156` -> `:1721`), spawn points (`TreasureSpawnPoint.cs:231`, world query) | event subscriptions | the objects | no | **hold** (`tomb treasure roll`): the resets roll random numbers; a page-in roll is random-equal only (same call as B1, Rodney's) | V |
| tomb, dive | named warp: `DiveWell.GetNamedWarpWell` `:1082`, `UnderwaterCave.GetNamedDestination` `:1377` (world queries) | object names | `Dive`, cave Explore / teleport | **yes** (target may be on another lot) | **hold** (`named warp`, any switch state): when the world holds any named link, every lot with a DiveWell / UnderwaterCave / IUnderwaterCaveDestination stays loaded | V (code), I-660-S03 (shipped worlds) |
| festival | `SeasonalLotMarker` season, item sets, lot name, alarms | marker fields (`SeasonalLotMarker.cs:271`) | `PostWorldLoad` `:1172` -> `UpdateSeason` `:1037` | **yes**: `Lot.Name` (`Lot.cs:1385`), `Lot.GetMetaAutonomyVenueType` (`Lot.cs:3412`, D&P `VenueTypeExistsInWorldCheckFunction`) | pin lifted with `kCloudedFestivals`; the born lot pages in on the first fill pass (`SpecialDue`: EA has no festival schedule, the festival is permanent); page-in replays `UpdateSeason(false)` (`CbSpecialReplay`). Gap: readers between world load and that pass see the H9-ensured marker (I-660-S04) | V / I |
| festival | egg hunt (`Lot.ChangeSeason` `:7908`, daily cleanup 3:00), spring dance (8:00 last spring day) | Lot / object | daily | no | covered: the lot is paged in at once, long before 3:00 | V |
| festival | contest objects (apple bobbing, face paint, rink ...) | object | own lot venue type | no | none | V |
| dive | dive lot (`Lot.IsDivingLot` `:1718`), map tags, front desk, highlighted dive lots | lot record | `ResortFrontDesk.cs:1178`, `EditTownModel.cs:562` | through the record | none | V |
| dive | scuba from the sea (`GoHereAndScubaDive`), `MarineLifeSpawner` (needs a selectable Sim on the lot) | - | destination | destination | destination page-in; switch off = born dive lots page in at once | V |
| beach | `kBeach` record, lifeguard tower (`LifeguardChair` not a role giver, `LifeguardChair.cs:18`), sea flag, towels | record / native | `Sim.cs:4207` autonomy, `Terrain.cs:853` | through the record | none | V |
| beach | lifeguard career: `Lifeguard.cs:1278` `GetCommercialLots(kBeach)`, `Terrain.SurveyBeach` `PlanToLotEx`, fallback `GetObjects<Shell>` | lot objects | lifeguard job | **yes** | `SpecialDue`: a born beach lot pages in while any Sim is a lifeguard; switch off = at once | V |

### 70.2 What each switch does

- `kCloudedTombs`: mark lifts `TombRoomMarker` / `KeystonePanel` / `TreasureSpawnPoint` and rule 16 on a lot that is not an
  apartment (unknown apartment fact keeps the rule); `SpecialHold` keeps adventure-key and treasure-roll lots. B2 (§47.1) replays the rest.
- `kCloudedFestivals`: mark lifts the `SeasonalLotMarker` pin; live `CbSpecialMust` pages a born festival lot in at once; page-in `UpdateSeason(false)`.
- `kCloudedDiveSites` / `kCloudedBeaches`: off (default) = a born dive / beach lot pages in on the first fill pass (closes the
  cross-lot reads that `kCloudedVenues` left open); on = it stays out (beach: until any Sim is a lifeguard).
- `named warp` hold: at every mark, any switch state (it only keeps lots loaded).

**Pins left, with reason:** adventure-key tomb lots and treasure-roll tomb lots (above); `ObjectSpawner` (B1 vacation rolls),
urnstones (per-object keep lane) and role givers (§52 proxy) on tomb lots (their own owners). Re-cloud (not on this branch) must
drop a lot's `AdventureKeys` entries at page-out: a stale guid is an NRE path at `Opportunity.cs:3392` / `OpportunityManager.cs:5139`.

### 70.3 Offline (holders scan, upper bound)

`tools/clouded-world-scan.ts --houseboats --lever3b --desim --apartments --ownables --reader-proxy --atlas <dir>` with and without
`--tombs --festivals` (born with venues): China 44 -> 50 (+6), Egypt 24 -> 32 (+8), France 48 -> 49 (+1); every other world +0
(no festival lot in the shipped world files; beaches were already born with venues; dive lots hold no pin). The scan cannot see
adventure keys or treasure components, so these are upper bounds [I-660-S01]. Remaining tomb-lot holders offline: ObjectSpawner 8,
urnstone 6, role giver 3.

Selftest `cloudedcensus`: 16 new checks, mutations 53/53 (10 new). Scan self-check covers `--tombs` / `--festivals`.

### 70.4 Adventure keys on demand (`kCloudedTombKeys`, 2026-12-05, static, built, not run)

New switch `kCloudedTombKeys` (default off, needs `kCloudedTombs`): an object listed in `AdventureComponent.AdventureKeys` at the
mark no longer holds its tomb lot. The row gets `kExtAdvKeys` = **ext word bit 31** (§70.5; first built on row-flag bit 23,
`CL_SPARE`, which the integration agent assigned to re-cloud's page-row flag; bit 23 is spare again on this branch).

- **Readers hooked** (pre-hooks, `CloudedSpecial.cs` `CbAdvKeyHooks`, inert without such rows) [verified, decompiled 1.67]: the seven
  EA methods that hold the nine reads: `Opportunity.MapTagTarget` getter (`:871`), `Opportunity.Cleanup` (`:1974`),
  `Opportunity.CheckRequirement` (`:3392`), `OpportunityManager.SetupOneListener` (`:3786`, `:3857`),
  `SetupObjectsPostAcceptance` (`:5021`), `SetupObjectsPreAcceptance` (`:5136`, `:5217`, `:5301`), `TombRoomManager.GetTombMarkerLotId`
  (`:1409`). Each pages every born `kFlagAdvKeys` row in (bounded by those rows, one native load each, counter [1956]) and logs
  `cloudedborn: adventure key ask site=<s> lot=<id> pagein=ok keys-ready=no`. No Sim waits and none is touched (the page-in is
  synchronous); household, selected and unknown Sims are not read.
- **Due at once:** a `kFlagAdvKeys` row is due on the first fill pass whatever the switches say now (`AdvKeysDue`, line
  `special due ... kind=advkey`). The key reaches `AdventureKeys` only with the page-in replay a few passes later.
- **Key replay (gap found, any born lot):** EA's world start with world-builder data (not Isla Paradiso) runs
  `AdventureComponent.LoadAdventureKeys`, which rebuilds the table over every object and moves the data keys (treasure, tomb object,
  room marker names) onto `AdventureComponent` [verified]. A born lot's objects missed that pass and the §27 replay did not run it, so
  a born lot with data keys never got them into the table. Page-in now runs EA's own `LoadAdventureKeys` again when the row has the
  world-builder flag (`CbAdvKeysReplay`, line `cloudedborn: adventure keys lot=... rebuilt=yes keys a->b`); without the flag the
  objects' own startup adds the keys (EA's `OnStartup` / `AddInteractions`).
- **Re-cloud (not on this branch):** `Fixes.CloudedAdvKeysDrop(lot)` drops every entry whose object is on the lot; call it before the
  page-out destroys the objects. Ids come back as world-file ids (§65.1), the objects' startup re-adds the keys at the next page-in.
  For the re-cloud merge: wire it into the page-out path next to `CiRelease` (§65.3; `AdventureKeys` is a by-id holder).
- **Not exact yet [I-660-S05]:** a reader that runs between world load and the lot's replay (an adventure opportunity carried over
  travel sets its listeners up at load; a map tag refresh in the first seconds) sees no key, where vanilla has one. The page-in on
  demand cannot hand the key over in the same call: the key comes from the world-builder data replay, which waits for script init.
  **Closed by §70.5** (exact keys).
- **Treasure rolls:** the `tomb treasure roll` pin stays (random-equal only, Rodney's call, same as B1). The mark now logs the reason
  once per lot: `cloudedborn: tomb treasure roll pin lot=... reason=TravelComplete resets roll random numbers; a page-in roll is
  random-equal only (kept pinned pending Rodney's call)`.

Selftest `cloudedcensus`: +4 checks (served key, treasure and named warp still hold, row bit due, bit disjoint), mutations 55/55.

### 70.5 Exact adventure keys (`kCloudedTombKeys`, 2026-12-05, static, built, not run)

Closes I-660-S05: a reader that asks for a key before the lot's replay (an adventure opportunity carried over a travel arrival)
gets the vanilla answer.

- **Row bit:** `kExtAdvKeys` = ext word bit 31 (integration assignment 2026-12-05). Lever 3c pick cost is now ext bits 8-30
  (`kRowCostMax` 0x7FFFFF; a larger cost leaves the lot refused, as before for > 24 bits). Row flag bit 23 is spare again.
  Native `CL_EXT_ADVKEYS` / `CL_EXT_COST` 0x7FFFFF00; the §55 masks still cover both words (selftests).
- **Mark:** every `AdventureKeys` entry whose object is on a lot born with the bit is written to the skip list as
  `t <lot hex> <object hex> <key>` (native `MarkKey`, after the row's `Mark(1)`; old readers skip `t` lines). The mark load
  is a vanilla first-visit load, so the entries are vanilla's, and the object ids are world-file ids (§65.1: a page-in gives
  the same ids). A key that is not printable ASCII (1..95 chars) or past 512 keys per world keeps its lot (`adventure key`
  hold): no lossy record. Line `cloudedborn: adventure keys marked lot=... keys=n/n`.
- **Born load:** `CbAdvKeysLoad` reads the list's keys (native `AdvKeyCount` / `AdvKeyId` / `AdvKeyChar`, the same list
  `ListRow` reads), keeps those whose lot is born now with the bit, and writes each into `AdventureKeys` (overwriting a key a
  loaded object took first: the mark's entry is vanilla's). Seeded again at the end of `WorldBuilderData.StartupComplete`
  (EA's world-start `LoadAdventureKeys` clears the table) and at the start of every hooked reader. Line
  `cloudedborn: adventure keys from list n=.. born=.. skipped=.. seeded=..`.
- **Ask:** the 7 hooked readers still page every born adventure-key lot in first (synchronous, world-file ids), so the seeded
  entry points at a live object when EA's body runs: `keys-ready=yes`. A lot that stays out (page-in failed or backed off) has
  its entries removed before EA reads, so EA never dereferences a guid of an absent object (the NRE paths of §70.1); the other
  value uses of the table are `ContainsKey` / `Add` / `Remove` [I-660-S08].
- **Replay (page-in):** after the §70.4 `LoadAdventureKeys` rerun, `CbAdvKeysLive` turns the lot's records live: entry = the
  record (fixed if another object holds it), an absent object drops its entry (`miss`), and `srcmiss` counts objects that no
  longer carry the key on any of EA's four sources [I-660-S07]. The objects' own startup finds the key present (`ContainsKey`):
  no duplicate. Live records are not touched again; `CloudedAdvKeysDrop` (re-cloud) puts the lot's records back to seeded.
  Line `cloudedborn: adventure keys lot=... records=n fixed=f miss=m srcmiss=s`.
- **Saves:** nothing in the save (the list is the world file's skip list; a save load gets the same keys for its born rows).
- **Household:** no Sim is read or changed; the table is world state, the answer equals vanilla for every Sim.

Selftests: `cloudedcensus` +3 checks (ext bit due / not due, cost untouched, key storable), mutations 58/58; native
`clouded-test.h` (`t` line parse, row and cloud parsers skip it, masks cover both words). Queue `clouded-special-1205.json`.

### 70.6 Repro ops that close the queue's weak spots (2026-12-05, built, not run)

Queue `clouded-special-1205` had four weak spots; each now has an op or a log line (ts3agent `LotsSpecialHandlers.cs`, ts3fixes `CloudedSpecial.cs` / `CloudedBorn.cs`; all harness-only, no Sim changed except through EA's own paths as the selected household Sim, as a player's pick).
- **Accept an adventure:** `opp_accept {sim?, name?, category?}` picks the first adventure of the current vacation world (Egypt / China / France by `GameUtils.GetCurrentWorld`) that the Sim's manager reports available, or `name` (an `OpportunityNames` value), and accepts it through `OpportunityManager.AddOpportunityNow` as a game task; `opp_state` reports `{phase: none|running|accepted|refused|error, name, id, active, error}`; the id is the enum name and its number. The accept runs the pre / post acceptance setup, so the 7 hooked key readers run and the queue now requires `adventure key ask ... pagein=ok keys-ready=yes` [I-660-S10, inferred].
- **Scuba dive:** `scuba_dive {sim?, lot?}` is two-phase. Without the Sim on a dive lot with a `ScubaBuoy` it queues a player-directed GoTo to the first dive lot (`IsDivingLot`; a born dive lot pages in at the destination) and answers `phase: visit`; called again on the dive lot it queues EA's own `ScubaBuoy` `ProxyScubaDiveHere` through the `do_interaction` menu path and answers `phase: queued`. `scuba_state` gives `at_dive_lot`, `diving`, sticky `seen`, the current interaction class. The IP job gates on `at_dive_lot` then `seen` (hollow messages name the stage) [I-660-S09, inferred].
- **Vacation first-visit mark:** the mark already hangs on the world-load event plus `StartupComplete`, the same for a travel arrival [I-660-S11, inferred]. Read back by `CloudedBornCheck markworld` (`cloudedborn: markworld world=Egypt marked=yes pending=no born=N travelling vacation`); `markforce` runs the same `CbMark` only when the load asked for it (pending) and the hook never fired it (`forced=yes`), nothing else. The queue requires `markworld world=Egypt marked=yes` and `mark world Egypt lots [1-9]` (the home world's mark cannot satisfy them).
- **Dive / beach state line:** `cloudedborn: special state lot=0x.. kind=dive|beach when=mark|pagein lift=on|off born=yes|no`, once per lot and moment, read only. Dive and beach lots are cloudable with the switches on, so no `special due` line appears for them; the IP job now requires dive at mark and at page-in and beach at mark.

Builds `ts3fixes.lots-special-1205` (same 15 switches), `ts3agent.package.lots-special-1205`; native unchanged (`native.clouded-special-1205`). No new switch.

## 72. Time statues: hold, serve, replay (2026-12-05, static + built, not run)

Switch `kCloudedTimeStatue` (default off; needs `kCloudedBorn` + `kCloudedWorldTypes`), `CloudedTimeStatue.cs` +
`CloudedTimeStatueCore.cs`, self-check `tools/selftest/cloudedtimestatue` (round-trip model + 13 mutations). Lifts the §47 time-statue
pin (`CloudedWorldTypesCore.Pin`). Queue `clouded-timestatue-1205` (not armed).

**61.1 What a time statue is** [verified, EA 1.67 scripts]
- One class, `TimeStatue` (Objects, `Sculpture` subclass, `ITimeStatue`). No separate legacy or descendant statue object: the
  future-world statues are world-file objects of Oasis Landing; nothing creates the pedestal at run time.
- Pedestal fields: `mType` (`TimeStatueType` 1..5: TimeKeeper, ParentOfRobotics, Entertainer, Philanthropist, Trendsetter; set from
  world-builder data or the export stream), `mRepresentedSimId` (Sim shown, 0 = none), `mStatue` (guid of the bronze sculpture object,
  `HumanStatueBuff`, placed at the pedestal's containment slot), `mSculptureKey` (generated model in the travel DB), `mCreateTask`
  (pending one-shot). No alarms or timers. Interactions on the pedestal (Read Inscription, Refer to Almanac) come from `OnStartup`.
- Built / unbuilt = sculpture present or not. EA's `BuildStatue(sd)`: no task pending and another Sim than shown -> schedule
  `CreateStatue` (destroy the old sculpture and its travel-DB model, generate the new one from the Sim's everyday outfit 0 and the
  type's pose, add one `StatueInteractionProxy` to the sculpture); else -> add one more proxy to the existing sculpture.
  `AddInteraction` has no duplicate check, so each call adds one. `Dispose` destroys the sculpture and clears the shown Sim.
- Save-level state (not on the lot): `CauseEffectService` persistable `CurrentStatueRecords` (type -> record, holder id). Holders change
  by event listeners (`MakeSimBreakTheRecord`, any world, the future world too) and by `CreateRandomRecordHolderIfNecessary` (holder 0
  only; called at departure by `PreFutureWorldLoadProcess`).

**61.2 Readers and writers outside the lot** [verified]
| Who | When | Reads / writes |
|---|---|---|
| `CauseEffectService.BuildTimeStatues` | end of `PostFutureWorldLoadProcess` (every future arrival; `GameStates.OnArrivalAtVacationWorld`), and the Terrain debug interaction "Create All Time Statues" | every live `ITimeStatue`: holder lookup (full description, else the mini one unpacked and disposed), `BuildStatue`, then buff on the holder's live Sim (HonoredTimeKeeper / HonoredRoboticist / HonoredEntertainer / HonoredPhilanthropist / Trendsetter, `Origin.FromTimeStatue`). The buff is the only effect off the lot, and it may reach a played Sim. |
| `TimeStatueRecordData.GetStatueLotObjectGuid` | Time Almanac "go to statue" (`HudModel.MoveCameraToLot`) | lot of the live statue of that type, else invalid |
| Dreams / wishes | `TimeStatueEvent` from Read Inscription and record breaks | on-lot interaction or the record, not the object |
| Map tags, story progression, achievements | none found for the statue object | - |

A plain save load in the future world runs no pass: statues come back from the save with their sculpture and shown Sim, without the
runtime proxy interactions [inferred: interactions are not persisted, I-660-82].

**61.3 What the switch does**
- Mark (born): the pin is lifted per statue; its type bit goes into the lot's row ext word bits 8-12 (§55, shared with the pick cost,
  so a descendant-pick lot keeps the pin), unless a household, selected or unknown-scope Sim uses the statue (refused, logged
  `cloudedtimestatue: refused`). At the mark (world start) the statues are unbuilt.
- Arrival pass (`BuildTimeStatues` hook): the record holders are read, EA's body runs for live statues, then each born row's types get
  EA's buff on the holder's live Sim (no unpack: a mini holder has no Sim). The holders are kept (`sCtsHolder`). Log `pass served=N`.
- Page-in (after the census check, beside the §43.6 day replay): each live statue with no sculpture and no create pending gets EA's
  build with the kept holder, synchronously (`CreateStatue` via reflection, so a save right after holds it), then the proxy count set to
  one per pass that ran this world (`ProxiesAfterReplay`): 1 after the arrival, 0 on a reload or before the pass (which then adds its
  own), 2 after a debug call. Unresolvable or zero holder: unbuilt, as EA.
- Holder change: once a frame and before a save, a held type whose holder changed pages its born lot in first, so vanilla's "shown =
  holder at the last pass" holds; a reload then takes the load's holders (the save had no changed held type).
- Time Almanac: `GetStatueLotObjectGuid` returns the born lot when EA finds no live statue.
- Per state: active (holder resolvable) = built at page-in with the pass holder; inactive (no or unresolvable holder) = stays unbuilt;
  a page-in before the pass = built with the load holder, then EA's pass adds the proxy (or rebuilds if the holder changed).
- Born path: the measuring load's row (types) is exact for the buff; the statue object needs no record (world-file state, built by the
  replay). Logged: `born statue lots=N`, `pass served=N`, `replay lot=... built=1`.
- Not on this base: re-cloud (page-out of a live lot, `feature/recloud-1204`). Its page-out must keep the sculpture (EA's `Dispose`
  deletes its travel-DB model and clears the shown Sim) or rebuild it at page-in with `CtsReplay`.

**61.4 Limits** [inferred]
- Two statues of one type on held lots: buff added twice, as EA does per statue.
- A debug `BuildTimeStatues` that resolves a holder unresolvable at the arrival, with the lot born through both: proxy count 2 where
  vanilla has 1 (debug only).
- Sculpture outfit: vanilla reads the holder's outfit at the pass, the replay at page-in (differs only if the holder changed everyday
  outfit 0 in between; no detector).

## 63. Holder round 2: Piano, future replays, spawners, horse jumps, shells, weather stone (2026-12-05, static + built, not run)

Branch `gaps/holders-r2-1205` (from `gaps/clouded-integ-1205` c35d309b9). Source: decompiled Steam 1.67 scripts (not committed);
holder counts from `docs/data/clouded-holders-matrix-integ-1205.md` (regenerated here). Sub-switches default **off**, each needs
`cloudedborn`. Household lots are never marked (rules 3-5), no Sim is touched by any step below, so household, selected and
unknown-scope Sims see vanilla.

| Holder | Lots (matrix before) | Why it held | Fix | Switch | V/I |
|---|---|---|---|---|---|
| `Piano` | BP 16 (14 sole) | Offline scan only. In game `ClassifyHooks` already drops role-giver pins off community lots (EA's `RoleManagerTask.FillRoleGiverObjects` skips them, §48) and returns `role giver` first on community lots, which the reader proxy serves (§52). The scan applied neither rule. No cross-lot Piano reader exists: `BandInstrument` play-for-tips and `Bookstore` skill lookup read the object itself or the static skill. | Scan: `CUR.community` per lot, role-giver classes key as `role giver` on community lots, no pin elsewhere | none (game unchanged) | V (code, grep) |
| `TubeElevator` | OL 12 (6 sole) | H3 PIN: `PostWorldInit` (new game) runs `UpdateTubeElevatorsOnLot` per lot (shaft geometry + tube portals); a born lot's elevators never get it, Sims cannot route through them | RP: `CbFutureReplay` calls EA's public `UpdateTubeElevatorsOnLot(lot)` at page-in (EA's own hand-placement call) | `kCloudedFutureReplays` | V (code); I-new: idempotent on a lot that already has portals |
| `HoloGraphicPlantObject` | OL 15 (8 sole) | H3 PIN: static `PostLoadFixup` destroys a plant with no parent | RP: `CbFutureReplay` calls the public per-object `OnLoadFixup` on the lot's plants | `kCloudedFutureReplays` | V |
| `ObjectSpawner` (vacation) | Egypt 9, China 2 | `PostWorldInit` pre-spawn (`IsTravelling && IsNewGame` on a vacation world): `kInitialVacationRolls` (2) spawn attempts per loaded spawner below `MaxSpawnCapacity`, then its spawn alarm; a born lot's spawners miss them | **round 2b (no keep, Rodney 2026-12-05: random-equal accepted)**: the lot is born without its spawners; on a born row's first page-in (not a re-cloud row, `kFlagPaged`) `CbVacationPreSpawn` runs EA's body for that lot's spawners (EA's public `ForceAnUnscheduledSpawnAttempt` = `TrySpawnObject`, then `UpdateSpawnAlarm`, which removes any alarm first). EA's own draws at page-in time, not vanilla's sequence; with `kCloudedSpawners` a vacation world counts as spawner-quiet for the mark (`CwtSpawnerQuiet`). The per-object keep and `KeepObjects=1` are no longer needed | `kCloudedSpawners` | V (code); I (the arrival session's OnStartup skips the alarm, a later session's sets it) |
| `ObjectSpawner` (any world) elapsed time | spawner lots already born off vacation | the spawn alarm (`TriggerSpawn`, random delay, NeverPersisted) and the untaken-item prune never ran while out; vanilla holds up to `MaxSpawnCapacity` items after dt | catch-up (§54): `ObjectSpawner.TriggerSpawn` / `DeleteOldestUntakenObject` join the allowed list. Draws are EA's own from the global stream: **random-equal** (accepted by Rodney 2026-12-05; part of the clouded set, default off) | `kCloudedSpawnerCatchUp` (needs `kCloudedCatchUp`) | V (alarms on the lot's manager), I (spawn `Time` stamps all read page-in time; the prune takes the first-inserted on a tie, which is the oldest) |
| `HorseJump` | AP 6 (4 sole) | Scan only (managed lifts it since §60, the scan's `pinLifted` missed it, also `Potion` / `SculptingStation` / `SlidingBookcase`). Real gap found: the replay ran only on a new game, but a save's born lot pages in from the world file, which never had EA's new-game link; vanilla's link is saved (`mPreviousConnectingJump` / `mNextConnectingJump` persist) | link on every page-in of a born row (not a re-cloud row, `kFlagPaged`): `CloudedCore.WorldStartLinkDue` | `kCloudedHorseJump` | V (code) |
| tomb room / apartment shell | 33 (Egypt 16, France 8, China 7, BP 2) | rule 15 / 16 | tombs `gaps/lots-special-1205`, apartments as a unit `gaps/holders-epB-1205` (§48 B2): neither builds a shell record (checked 12-05). **Built here, reader side only** (`kCloudedShellRecord`): the only `BuildableShells` readers outside the lot's own code that a household result depends on are the wish and challenge `SimAlreadyLivesInPenthouseCheckFunction` (both: lots with virtual residential slots, `[0].Tuning.kIsPenthouse`). The mark stores ext bit 8 (`kExtPenthouse`) when the lot passes that predicate; both readers are pre-hooked and page in only rows with the bit, then EA's body runs: exact. A future-world row (ext bits 8-30 = lever 3c cost) cannot carry it: such a lot stays pinned. Camera, map tags, `LotManager` active-lot switch read the active / household lot only (never born). Shell count / min level not stored (no reader needs them) | `kCloudedShellRecord` | V (readers, decompiled 1.67) |
| `WeatherStone` spawn | create detector on BP | `TrySpawnWeatherStone` (live-mode entry, Seasons, no live stone) picks a random community lot (not a port) and places the stone with `FindGoodLocation` near it: a born lot answers with terrain only, so the spot differs, and the stone sits by a lot with no page-in | **built** (`CloudedWeatherStone.cs`): the static is hooked; when its guards pass and a candidate lot is out, EA's loop runs with each drawn lot paged in (only that lot) before its spot search: EA's draws (`GetRandomObjectFromList`), EA's constraints and 10 tries. No candidate out = EA's body. The loop is synchronous, so no save can fall in between (no save gate needed). Random-equal by Rodney's 12-05 call | `kCloudedWeatherStone` | V (code) |
| `DigitalFishTank` / `ClothingPedestal` / `MinorPetBirdLarge` | BP 3, OL 1, AP 1 | H3 PIN: `DigitalFishTank.OnPostLoad` (each tank's `PostLoadFixup`: its own items), `ClothingPedestal.PostLoadFixup` (public per-object `OnLoadFixup`: its own outfits), `MinorPetBirdLarge.PostWorldInit` (`ResetFromFlying` per bird). No body reads another lot | RP: moved from the PIN to the RP list; `CbSmallReplay` runs the per-object bodies on the lot's objects at page-in (fish tank skipped in edit-in-game, `ResetException` swallowed as EA). Phone ring (`NotifyNearbyBirds`) queries birds near the phone = the household lot | `kCloudedSmallReplays` | V (code); I (the fixups are idempotent at page-in time) |
| `TimePortal` | GPE8 1, OL 1 | H8: `PostWorldInit` per portal `UpdateState(State, fromFixUp)` and `IsBroken = false` when `HasTravelData`; the portal is also the travel-return arrival spot | **pin kept** (logged reason): the per-object part would replay, but `HasTravelData` is a world-start fact (gone by page-in) and the return arrival reads the portal before any page-in can run; needs a world-start page-in of the portal lot (next round); superseded by §77 (`kCloudedTimePortal`) | - | V (code) |
| `TreasureChestEP10` / `TraitChip` / `Wildflower` | not in the matrix any more | chest: §48 B1 built; chips and flowers hold no lot in the world files | none | - | - |

Offline (`clouded-world-scan.ts --houseboats --lever3b --desim --apartments --ownables --reader-proxy --future-replays --spawners`):
born with all levers **735 -> 785 of 937 (+50)**; round 2b (`--small-replays`) **790** (Bridgeport +3, Oasis Landing +1, Appaloosa Plains +1): Bridgeport +14, Oasis Landing +19, Egypt +8, Appaloosa Plains +4, China +2,
Twinbrook +2, Moonlight Falls +1. Left: tomb / shell 33, urnstones 32 (per-object skip, planned), SV venue type not decoded 27, scan
gaps 12, time portal 2, time statue 1 (`gaps/time-statue-1205`) (round 2b lifted `DigitalFishTank` 3, `ClothingPedestal` 1, `MinorPetBirdLarge` 1).

Tests: cloudedcensus 7 new checks + 3 mutants (51/51 killed); `clouded-world-scan --self-check` (§63 lifts, residential role giver).
Build `ts3fixes.clouded-holdersr2-1205` (integ switches + `kCloudedFutureReplays`, `kCloudedHorseJump`, `kCloudedSpawners`,
`kCloudedSpawnerCatchUp`), queue `clouded-holdersr2-1205` (NOT ARMED).

### 63.1 Round 2b (2026-12-05, static + built, not run)

**Decision (Rodney, 2026-12-05 ~12:10 PHT):** "We don't need to match exact for randoms. As long as they load unload with almost the
same state or looks the same visually." Random-equal (EA's own draws and distribution, not the vanilla RNG sequence) is accepted for
random outcomes. Deterministic state stays exact; household-controlled outcomes stay vanilla-equal. Consequences here: vacation
spawners drop the per-object keep (no `KeepObjects=1`), `kCloudedSpawnerCatchUp` joins the clouded set, the weather stone uses EA's
draws at spawn time.

New sub-switches (default **off**, each needs `cloudedborn`): `kCloudedWeatherStone`, `kCloudedShellRecord`, `kCloudedSmallReplays`.
Harness check `Ts3Fixes.Fixes.CloudedHolderCheck(op)` (`CloudedHolderCheck.cs`, test-only): `piano` / `tube` page in one born lot
holding the holder and push the active Sim's Play / Ride (a player click), `use-check` reads the running interaction's target,
`horsejump` counts linked jumps on a born ranch lot after the save-load, `spawner` checks items <= `MaxSpawnCapacity`, `stone` calls
EA's `TrySpawnWeatherStone` and fails when the stone stands beside a lot still out. Repros `clouded-holders-{bp,ol,ap,egypt}`;
queue `clouded-holdersr2-1205` now has 4 jobs (Egypt: two new games from BP, trip 1 marks, trip 2 is born). Offline matrix 790 of 937.
Not run.

### 70.7 Tomb treasure rolls lifted (2026-12-05, integ-1205b, built, not run)

Rodney 2026-12-05: random-equal treasure rolls are accepted (same call as B1 / the vacation spawners, §63). New sub-switch
`kCloudedTombTreasure` (default off, needs `kCloudedTombs`, `CloudedCore.kSpTreasure` = 32): `SpecialHold` no longer returns
`tomb treasure roll`, so a tomb lot with chests, treasure components or spawn points may be born. `CbTreasureReplay` (in
`CbSpecialReplay`): a born tomb lot paged in after this world's `GameStates.TravelComplete` (own subscription, reset per world)
runs EA's TravelComplete bodies on that lot's objects: `TreasureChest.ResetTreasureChestSettings`, `TreasureComponent.ResetTreasure`
(`OnTravelToWorld`'s body), `TreasureSpawnPoint.SpawnTreasure` + `SetupEventListening` inside a fresh relic weight cache (as EA's
static `OnTravelComplete`). Paged in before TravelComplete: the objects' startup subscribed them and EA rolls them itself. Log:
`cloudedborn: tomb treasure replay lot=.. chests=N treasure=N spawn=N`. Rolls are EA's own draws, not vanilla's sequence
(random-equal) [inferred, I-660-91]. Selftest cloudedcensus +2 checks, mutation `§59.7 treasure lift ignored`.

## 77. Last held lots: time portals, PublicRoomMarker, Roaring Heights tomb marker (2026-12-05, lane-a-lastlots-1205, static + built, not run)

Rule: docs/376 §11 ("clouded = away"). Targets: the 2 time-portal lots (GPE8_Future `0x6C110028E5F5AA30`, Oasis Landing base camp
`0x37020058F6654360`), the 1 Bridgeport PublicRoomMarker lot (`0xF5900033BA9E8B40`) and the Roaring Heights tomb marker lot
(`0x08F30059611DF820`, docs/375 G9). Switch `kCloudedTimePortal` (default off, needs `[Clouded] Born`).

### 77.1 Time portal: readers and dependants [verified, decompiled 1.67]

| who reads a world-file portal | when | under the rule |
|---|---|---|
| `TimePortal.PostWorldInit` (`:2093`) | world start, every loaded portal: `UpdateState(State, fromFixUp: true)`, `IsBroken = false` when `GameStates.HasTravelData` | dependant: replayed at page-in (77.2) |
| `CauseEffectService.OnWorldChangeRequest` (`:471`) | each `CauseEffectEvent`: `RestartPortal` on every loaded portal | dependant: counted, one `RestartPortal` at page-in (77.2) |
| `TravelUtil.PlaceSimsOnSafeSpots` (`:2005`), `ArriveHomeBehaviorInVacationWorld.PushArriveHomeInteraction` | travel arrival: the household's vacation home portal is the spawn spot (`ShouldArriveByTimePortal(lotHome)`) | planned household target: paged in (77.2) |
| `MapTagManager` (`:390`) | household map tags for all portals | reader: not there; the page-in's `OnStartup` adds the tag |
| `TimePortalExists`, `SocialComponent` (`:1657`), `ReturnHomeBehaviorInHomeWorld` (`:114`), `TimeTravelerSituation` | the household's home lot or a portal object by guid in the home world (portals there are save data, never world-file rows) | not born (rules 3-5) |

The old "pin kept" note (§63 table) said the arrival reads the portal before any page-in can run. Checked: the arrival runs
`ProcessDeedsAndMoveInHousehold` -> `ChooseHomeLot` (the future base camp `LotManager.GetBaseCampLotFuture`, or an owned vacation
home) -> `Lot.MoveIn`, whose pre-hook (`CbLotHook.MoveInHook`) already pages the lot in, and only then `PlaceSimsOnSafeSpots` reads
the portal. The gap is a page-in that has to settle (`SettleWait`, a frame of lag): `MoveIn` returns with the lot still out.

### 77.2 Built (`CloudedTimePortal.cs`)

- Mark: `TimePortal` moved from H3 PIN to RP; `CloudedCore.PinLifted("TimePortal")` = `TimePortalLift` (set from the switch at the mark).
- Page-in of a born row (`CbWorldStartReplay` step `time portal`, re-cloud rows skipped): EA's per-portal body when EA's own
  `PostWorldInit` already ran this world (hook keeps EA's `HasTravelData` value of that call; before it, EA's call covers the lot),
  then `RestartPortal` once when `OnWorldChangeRequest` restarted portals this world (hook counts `CauseEffectEvent` calls). Log
  `cloudedborn: time portal replay lot=.. portals=N init=.. travel=.. restart=.. changes=N` (first 20).
- Travel arrival: hook on `TravelUtil.ProcessDeedsAndMoveInHousehold`: after EA's move-in, while the household's new home is still
  out, sleep a frame and page it in again (EA's `ChooseHomeLot` sleeps in the same call), stop on a counted failure, ceiling 600
  frames; log `cloudedborn: travel arrival lot=.. frames=N paged|still out`. Still out = EA's own no-portal spawn (fade in).
- Household: the home and owned lots never born (rules 3-5); the arrival lot is the plan and is paged in; nothing household-side
  is skipped or faked. Time stands still on the out lot: the portal's state alarms start at page-in (§11.1.3).
- Selftest cloudedcensus +3 checks, mutations `§77 time portal lifted without the switch`, `§77 time portal init replayed before EA ran` (71/71 killed).
- Ledger: I-660-92 (one `RestartPortal` equals several), I-660-93 (arrival page-in settles inside the ceiling).

### 77.3 Bridgeport PublicRoomMarker lot: offline-only gap

`Lot.UpdateVirtualResidentialSlots` (`Lot.cs:5303`) sets `HasVirtualResidentialSlots` for a residential lot with a `PublicRoomMarker`,
so the live mark's `LotFacts.ApartmentUnit` is yes and §48 B2 (de-sim stub + `AptUnitLifted`) already lifts PublicRoomMarker and
TombRoomMarker on it [verified]. The scan only called a lot "apartment" for `kEP9_Apartment`, BuildableShell or ElevatorInterior;
`aptByMarker` adds residential + PublicRoomMarker. Offline with every lever: the lot is born (was "PublicRoomMarker" held).
Live check: queue job `bp-publicroom-lastlots-1205` requires `apartment-replay lot=0xF5900033BA9E8B40`.

c1205c10 run (FAIL, bugfix/bp-publicroom-born-1205): the live mark still refused the lot (`pins: PublicRoomMarker`): the slots
flag is first computed in `PlayFlowModel`'s start, after the new-game mark, so `ApartmentUnit` read false. The mark now derives it
with EA's formula (`CloudedCore.AptSlots`: residential + PublicRoomMarker + an NPC door or an elevator), and the page-in's apartment
step calls `UpdateVirtualResidentialSlots` before its check (the slots hook kept the flag unset while the lot was out). Same run:
13 failed page-ins, 11 `wbd-pending` rc=-21: `ReplaceWithCorrectInstanceIfNecessary` (old-instance data objects) makes a new data
object whose LotCurrent is set a pass later, so the replay's readers and destroy missed it and it settled on the lot after the
replay; data objects new since the replace are now the lot's own (readers' lot cache + destroy) [inferred from the log counts:
replay `others` 20->11 then 20->10, sweep destroyed 10 kept-foreign 11; confirm on the rerun: `replaced=1` lines, 0 wbd-pending].

### 77.4 Roaring Heights tomb marker lot: already lifted

`0x08F30059611DF820` (community, `kHangout`, 894 objects) holds `TombRoomMarker` + `BikeRack` only [verified, scan of the store world
with DCCache-less product classes]. `kCloudedTombs` lifts the marker (tomb-only lot, no virtual slots), `kCloudedTombKeys` /
`kCloudedTombTreasure` lift its holds, `kCloudedOwnables` the rack. With every lever the scan's next rule is "purchasable not known for
kHangout" (docs/375 G3), an offline gap only: live the mark reads `RealEstateData.IsPurchasableType` (EA's `RealEstate` XML), and
either answer frees the lot (not purchasable: no rule; purchasable: lever 1). Nothing built; the store census queue
(`world-census-store-1205`, Roaring Heights job) is the live check.

### 77.5 Offline result

`clouded-world-scan.ts --atlas --houseboats --world-types --lever3b --desim --apartments --ownables --tombs --festivals --reader-proxy
--future-replays --spawners --small-replays --time-portal` over Bridgeport, Oasis Landing, GPE8_Future: all three target lots born
(OL base camp via the reader-proxy column, its role giver). Queue `tools/harness/queues/lane-a-lastlots-1205.json` (2 jobs, correctness
only, not armed). Open: no repro travels into Oasis Landing through a portal with born lots, so the arrival wait (77.2) has no live
job yet.
## 78. Lane B re-cloud (2026-12-05): rc1k root cause, houseboat unit ext word, retry throttle (static + selftest, NOT RUN)

Branch `gaps/lane-b-recloud-1205` off `gaps/clouded-integ-1205b` (9196a2430).

### 78.1 rc1k root cause: the seed put 0-based slots into EA's 1-based visited table [verified static, effect in game inferred, docs/51 §674]
- EA `ScriptCore.PersistWriter` (decompiled Steam 1.67): `ReferenceHashtable.TryAdd` gives `index = ++mElementCount` (1-based);
  `GetObjectIndex` returns that and an `ObjectRef` field writes it; `PersistReader` reads `table[ref - 1]`, `ref 0` = null.
  `AddObject` returns `objectIndex - 1`, the 0-based slot (what `LoadSaveManager.SaveObject` hands native code for the
  reader's indexer). `RcSeed` (moved from Atlas P1 `Seed`) did `mVisited.Add(outside, AddObject(token))`: every reference from
  a page object to an outside object wrote the slot, so the page-in read the record **before** its token.
- Effect: the previous token's object (tokens are added in one run: lot-vector-outside objects, households + descriptions,
  then statics, then `PlantDefinition.mDictionary` by key). A `Plant.PlantDef` read the neighbouring plant definition (wrong
  species: `StartVFX` with a VFX name the model has no joint for), or a non-`PlantDefinition` record (type check fails, field
  left null), or null for the first token. Every token still resolved (`unresolved=0`), which is why the null looked
  unexplained. Same shift on Sim / description / household / lot / object / tuning references; nothing checked identity.
- Fix: `RecloudCore.VisitedIndex(slot) = slot + 1` at all four seed sites. Selftest `recloud`: writer/reader model check,
  mutation "seed maps the 0-based AddObject slot" caught. **Atlas P1 `PagedLots.Seed` has the same line** (Atlas repo, not
  changed here; it calls this copy once moved).
- Detector: `RcRefs` records each reference's identity (`plant:<name>`, `sim:` / `desc:` / `hh:` / `lot:` id, else type
  name); the page-in `recloud in` line now reports `nulled=N changed=M repaired=K [Type.field xN, Type.field changed xN]`,
  both count as in-differ. The `PlantDefinition` set-back by name stays as a logged backstop (also for `changed`).

### 78.2 Houseboat unit lots: native carries the ext word of a page row (native + managed built, lane B3; NOT RUN)
- Native `PagedExt(lo, hi, ext)` (`ClPagedExtImpl`): sets the ext word of a `CL_PAGED` row of the live set (-1 no row,
  -2 not a page row). Rows already save and reload ext on paged rows (6th column). Native selftest asserts.
- Managed (next, design): a unit op re-clouds the houseboat lot first, then the port lot (hull + gangway ride in the port
  layer), each `OutWrite` followed by `PagedExt(unit)`, only when `CloudedHouseboatsCore.Candidate` accepts the unit
  (household / selected / unknown scope refuse; hull idle and docked) and both members pass `RecloudDecide` without the
  houseboat rule. Page-in: existing unit grouping (`PageOrder`, port first); after the houseboat lot pages in, re-bind
  `World.ParentLotToHouseboat` (open: a page row has no §27 world-builder replay). `RcUnitRefusal` stays until then.
- Managed half built (lane B3, branch `gaps/lane-b3-houseboat-1205`, `CloudedRecloudUnit.cs`; switch `cloudedrecloudunits`,
  tuning `kCloudedRecloudUnits`, default off, needs `cloudedrecloud`; counters [6000] units out, [6001] units refused,
  [6002] hull re-parents). Harness ops `recloud-unit[:<port or houseboat lot>]` (vacant houseboat first) and
  `recloud-unit-npc` (houseboat lot with an NPC household; its Sims go through UnloadDesim, retried like `recloud-npc`).
  - Gate: `CloudedHouseboatsCore.Candidate` with `HbHouseholdSails()` (household on or living on any houseboat, or no active
    household = unknown scope, refuses every unit), household or unknown-owner houseboat refuses, hull docked on its dock,
    bound to its lot, not in use or driven. Both members then pass `RecloudDecide` and every `RcOut` check; the op lifts only
    the houseboat-lot rule (houseboat lot) and the hull / gangway pins (port lot, `sHbObj` for the op).
  - Order: houseboat lot out, `PagedExt(unit)`; port lot out, `PagedExt(unit)`. Unit number = lowest 1..15 no live row holds
    (`FreeUnit`). Port refused for good (or retry past 55 s): the houseboat lot pages back in (`UnitUndo`), never half out.
    `RcUnitRefusal` lets only the op's houseboat lot and, once that is out, its port lot through (`UnitLift`).
  - Hull: EA `Houseboat.Dispose` deletes its houseboat lot (`World.DeleteHouseboatLot`, docs/51 §675). After `OutWrite` (the
    page holds the hull as it was) and before the destroys, `RcHullsOut` sets the hull's `mHouseboatLotId` to 0 and unparents
    the lot natively; `Lot.mSavedData.mHouseboatParent` stays. A hull bound to a houseboat lot that is not out = FAIL (damaged).
  - Page-in: `CbPageIn` of either member reads the unit from the row (`Expect(..., 5)`) and pages both, port first
    (`HbPageUnit`). `RcFinish` of any lot calls `RcHullRebind`: the paged-in hull (its own `mHouseboatLotId` came back) calls
    EA `Lot.ParentToHouseboat`. Lines: `recloud unit out unit=N houseboat=0x.. port=0x.. household=none|npc`,
    `recloud unit hull 0x.. detached from houseboat lot=0x..`, `recloud unit rebind houseboat lot=0x.. hull=0x.. id=same|new`.
  - Selftest `cloudedhouseboats`: 8 new checks, 4 new mutations caught (10/10), glue shape 21.
  - Queue `recloud-hb-unit-1205` (Isla Paradiso, jobs `hb-unit-recloud` and `hb-unit-recloud-npc`, repros `recloud-hb-unit`,
    `recloud-hb-unit-npc`): dry-run clean, NOT RUN, not armed. Hollow when the played family lives on a houseboat.
  - Open: `EnableDynamicFootprint` on the paged-in hull (docs/51 I-675-4); a dock without a hull stays refused.

### 78.3 Re-cloud retry while Sims or urn ghosts leave a lot
- Before: `RcStep` reran the whole op (census, pose, refs, facts walks) every unpaused frame for up to 60 s; the save-complete
  queue (`ScStep`) requeued a "(retry)" lot and ran it again the next frame.
- Now: a retry waits `RecloudCore.RetryGapUs(waited)` = waited / 8, clamped 100 ms .. 1 s, in both loops (`sRcRetryAt`,
  `sScDue`); the decision is still the op's own, so the outcome is exact, only up to 1 s later. Line on finish:
  `recloud retries=N waited-ms=M`. Selftest `recloud`: 3 checks, 2 mutations caught.

### 78.4 Builds and queue (2026-12-05, NOT RUN, not armed)
- Builds: `native.lane-b-recloud-1205` (`ts3native 0.36.312-lb1205`, `build.cmd out-laneb`, native selftest ok) and
  `ts3fixes.lane-b-recloud-1205` (`build-fixes.ts --name ts3fixes-laneb --on` every kClouded* that `ts3fixes.clouded-integ-1205b2` has on),
  staged in game-copy, registered in docs/data/builds.json. Test hook: `recloud-kind:houseboat` picks a port lot, houseboat lot
  or unit at the mark (RecloudDecide-cloudable first, else any).
- Queue `tools/harness/queues/recloud-laneb-1205.json` (dry-run clean): job 1 = rc1k rerun (`recloud-sv-move`) repinned, gate
  `logForbid` `recloud in .* (nulled|changed)=[1-9]` and `Plant.StartVFX` (both fields print only when nonzero); job 2 =
  repro `recloud-ip-houseboat` (Isla Paradiso): the houseboat pick must get the clean `houseboat unit (ext word not carried)`
  refusal twice, one ordinary IP lot re-clouds and pages in census=equal. Both: version read-back, `scriptErrorsMax: 0`,
  household refusal + `clouded-desim: household-touched` forbidden. Arm after `generic-cloud-1205`.
## 79. Rabbit-hole readers under "clouded = away" (2026-12-05, lane C, `kCloudedRhAway`, static + built, NOT RUN)
Rule: docs/376 §11.1 (authoritative). A clouded rabbit hole counts as gone; a reader gets EA's answer for a rabbit hole that does
not exist; only a planned household target pages in. Code: `CloudedRhAway.cs` (hooks, harness ops), `CloudedRhQueryCore.Away` /
`IsModSite` (pure, self-test `tools/selftest/rhquery`: 6 cases, 4 mutants). Switch `kCloudedRhAway` (default off, needs
`kCloudedRabbitHoleDeferredQuery`). Ledger: docs/51 §672.
### 79.1 ProSports (household job at a stadium): the plan holds, nothing new built [verified, static]
- The rule's "plan" covers a household Sim with a job there (lane brief). ProSports already never parks (`RhHhNoPark`, §74.7), so
  its stadium row answers must-load `rabbit hole bound job` (`RhLiveMust` -> `RhHhMust`) and a stadium that is out pages in through
  the born check loop (`CbProxyMust`, `CloudedBorn.cs`). That is "hold, or page in" exactly as §11.3 says. A household Sim who joins
  while the stadium is out goes through EA's `FindClosestCareerLocation` with household scope: rh-live's `Career.Locations` hook pages
  the stadium in first (the away guard below never applies to household scope).
- Why the readers cannot be lent instead: EA's game-day end alarm (`ProSports.GameDayEndAlarmHandler`) reads the live stadium score
  (`GetTeamPoints` / `GetOpponentPoints`), which the stadium simulates with its own game-day alarms (`ResetScore` .. `StopScore`) from
  kick-off to the end; a stand-in has no score. `GamesTillSeasonEnds` reads a static (`mGamesPlayedInSeason`, `[PersistableStatic]`)
  through any `IStadium`, so it alone could be served without the object.
- New fact for GC-9 (§11.2): the stadium's `ResetScore` alarm calls `StartNewGame`, which advances the static season counter and, at
  season end, resets the season record of every worker of every loaded stadium (a household athlete included). The alarm reaches
  outside the lot (rule 5), so a stadium lot pins under GC-9 until a catch-up exists. Catch-up candidate (deterministic, not
  random-equal): one `StartNewGame` per missed game day, in order. Until then an NPC-only stadium that is out freezes the season
  counter; a household athlete's stadium is held, so the counter runs while one exists.
- Window [inferred]: a ProSports career that becomes household scope while its stadium is out (household switch) is unbound until
  the next born check pages the row in; a game-day alarm in that gap reads a null location. Not built; the queue's `rhaway` line
  reports `prosports N bound N` after the join and after 2 sim-days.
### 79.2 The 48 query sites that still paged in (§69.4) [sites verified, classes inferred]
Static pass over the decompiled Steam 1.67 DLLs: 83 global non-count sites, 35 already answered, **48 left** (class 1: 5, 2: 12,
3: 24, 4: 7), the §69.4 count. Table: `docs/data/clouded-rhq48-sites-1205.tsv` (site as the runtime frame name, queried type,
class, verdict, reason, household reach). Verdict rule: PLAN when any path can run for a household-scope Sim or the player's UI,
builds map tags, or picks a job / school location a household Sim may take; AWAY only when every caller is NPC or world only and a
not-there answer is a state EA produces itself. Unsure = PLAN.
- **AWAY (4), registered `kAway`:** `RabbitHole.NukeZombieRabbitHoles` (no caller in the game DLLs or the local NRaas sources);
  `Sim+NPCUseHoverTrain+Definition.Test` and `Sim+NPCUseHoverTrain.Run` (autonomous and not selectable only, checked in the body;
  under 2 stations = EA's own false); `ImprovedProtestSituation.ScheduleTodaysprotest` (daily alarm, protester not selectable; no
  City Hall = EA picks parks only).
- **PLAN (44):** keep the type-narrowed page-in of §69. Notable: `Stadium.StartNewGame` (resets household athletes' records),
  `MapTagManager.Reset` (household UI), job creation / transfer, store UI picks, opportunities. No site indexes `[0]` without a count.
- Any unclassified caller whose frame is outside the game's code (`IsModSite`: not `Sims3.`, `ScriptCore.`, `System.`, ours) is away
  too: §11.1 item 4, bulk mod readers miss clouded objects. An unreadable frame (`?`) keeps the page-in (fail closed).
### 79.3 NRaas StoryProgression job finder [verified, local NRaas source, read only]
`FindJobScenario` picks the location with EA's `Career.FindClosestCareerLocation(Sim, guid)`, which reads `Career.Locations`; rh-live's
`RhLiveLocHook` paged in every row that may host the career on each such read. Now (switch on): `FindClosestCareerLocation(SimDescription,
OccupationNames)` is wrapped; for a Sim outside household scope (`IsPlayerSim` / `IsPlayerDesc` false; unknown or a throw = household)
the `Career.Locations` read inside it pages nothing in, so EA's loop picks the closest loaded location or returns null (EA's answer for
no building). The same holds for EA's own townie job search. A mod's direct `Career.Locations` read (SP `AssignSchoolScenario`,
`CoworkerBaseScenario`, `NewBossScenario`) is away by `IsModSite`. Broad `Queries.GetObjects<RabbitHole>()` walks (SP `ManagerSituation`,
`ManagerCareer`) and `GetRabbitHolesOfType(CityHall)` (SP `Retired`) are away through §79.2's mod rule. Nothing in NRaas files is
patched. When a lot loads back, spreading mod walks over ticks is GC-11 (not built here).
Household reads: unchanged (page in = the plan). Results for controlled Sims equal vanilla [inferred: every household-scope path is the
§69 path].
### 79.4 Builds, queue, open
- `ts3fixes.clouded-rhaway-1205` (`--on` the integ set + `kCloudedRhAway`), pairs with `native.clouded-integ-1205b` (native unchanged).
- Queue `tools/harness/queues/clouded-rhaway-1205.json` (NOT ARMED): SV ProSports household job (join via EA's path, 2 sim-days,
  careers equal, `prosports N bound N`), SV with the NRaas StoryProgression mod set (`lc7-nraas-1123`, story progression on, 2 sim-days,
  `rhaway ... away [1-9]`), `scriptErrorsMax 0` both.
- Harness ops: `rhaway` (`cloudedborn: rhaway on <b> sites 4 away <n> rhout <b> prosports <n> bound <n>`), `prosports-join` (yields in AcquireOccupation: run it with `reflect_call_async`, a plain `reflect_call` throws NotSupportedException; answer via `prosports-join-result`, clouded-integ-1205c).
- Open: the household-switch window (§79.1); GC-9 stadium catch-up; GC-11 tick spreading; the 44 PLAN sites stay paging in.
## 80. NPC-home rows reach native (2026-12-05, bugfix/clouded-npchome-row-1205, built, not run)

Cause [verified, read in code]: with `unloaddesim` on, §42 marks NPC homes (DesimClear lifts the residential and occupied
rules), but `CloudedCore.VacantRow` set row flag 2 only for unoccupied homes, and native `ClWhy` refuses every residential
row without flag 2 (`clouded.cpp`, why 10). So NPC homes were listed and never born (clouded-integ-1205 bp: why 10 on
the homes, after the vacant fix 8edf71123 only the NPC homes remain there).

Fix (managed only; native unchanged, it already takes any residential row with flag 2): `VacantRow` also flags an
occupied residential lot when DesimClear is kYes and the household facts are known and clear (HouseholdKnown kYes,
HouseholdHome / HouseholdProperty / ActiveLot kNo; unknown = household, never flagged), on top of Decide's own household
rules. No new switch: rows come only from `cloudedborn` + `unloaddesim` (kCloudedDesimStub). Flag 2 now reads "residential
row native may birth". Side effects, both on the safe side: the live scan still sends an occupied born lot through
`UdLive` (or pages it in when unloaddesim is off later, since Decide refuses kResidential/kOccupied without DesimClear);
the vacant-only page-alls (play flow, move dialog, NPC move-in pick) page NPC homes in too.

Diag: `cloudedborn: npc-homes world <w> marked <n> unloaddesim <bool>` after the mark summary. Selftest: cloudedcensus
(9 new checks; mutations: dropped household-home check, dropped DesimClear check, vacantLater ignored, occupancy unchecked
all FAIL). Queue `tools/harness/queues/clouded-npchome-1205.json` (bp + sv): npc-homes marked >= 1, thunk why 10 = 0,
de-sim lines present, household-born / household-touched forbidden.
## 81. Clouded sweep: every clouded lot of a world in one session (2026-12-05, harness only)

Branch `feature/clouded-sweep-1205` (off `gaps/clouded-integ-1205b`). Clouded correctness so far took one launch + load per
repro (~61 clouded-* repros). The sweep checks every clouded lot of one world in one session, with no new game code: it drives
the ops the integ build already has (`CloudedBornCheck` `recloud-in:<hex>`, `recloud:<hex>`, `recloud-poll`, `Fixes.CbIndex`,
agent `list_lots`) [verified: CloudedRecloud.cs `RcHarnessOp`, CloudedBorn.cs `CbIndex`, ControlHandlers.cs `ListLots`].

- **Repros** `clouded-sweep-<world>`: 7 EP / base new-game worlds (sv tb bp ap ss mf ip), 11 store worlds (as bb dv hs lp ll mh mv rv
  rh st), the vacation worlds (egypt france china), `su` and `ol`, plus `clouded-sweep-sv-smoke` (3 lots). New-game worlds use the
  mark game + born game of `clouded-born-sv` (the queue clears the skip lists per job, so the mark is needed: one launch, two world
  loads); travel worlds reuse the trip prefixes of `clouded-special-egypt`, `clouded-integ-su`, `clouded-lever3c-ol`, then `hold`.
  The 14 shipped `.world` files also hold `GPE8_Future` and `SWE7UniversityTest` (docs/99 §10.4): test worlds, no repro.
- **Step** `clouded_sweep` (repro.ts local step, `tools/harness/clouded-sweep.ts`): lots that `CbIndex` lists as clouded at the
  start, ascending id. Per lot: (1) page in, wait for `cloudedborn: pagein lot=0x<id> ... rc=0 ... census=equal`; (2) re-cloud,
  poll until `recloud: recloud out lot=...` (a `REFUSED` answer is RecloudDecide's rule: SKIP with the reason); (3) page in again,
  wait for `recloud in lot=0x<id> census=equal ... pose=equal` with no `nulled=`, `Dangling=`, `unresolved=`, `problem:`,
  `walk-incomplete`. Any ts3native.log line naming the lot with a failure word (ids, map tags, holders, catch-up lines) FAILs it.
  The `recloud in` line has no `changed=` field; census + pose equal is the check.
- **Household**: the active household's lots (any household lot when the active one cannot be read: unknown scope counts as
  household) SKIP before any call; the native side refuses them too (`household-born`, RecloudDecide). The sweep moves no Sim.
- **Collect-all, crash-safe**: `sweep lot i/n 0x<id> start` before each lot, `sweep 0x<id>: PASS|FAIL|SKIP <detail>` after it,
  `summary: clouded-sweep <world>: lots N PASS p FAIL f SKIP s N/A a not-reached r budget ok|hit` at the end. Stall limits per
  stage `pageInS` / `recloudS` (120 s: that lot FAILs, the sweep goes on), world budget `budgetS` 2700 s (lots not reached FAIL the
  step). After the sweep: `idsrefs` and `maptagpos` (baseline `maptagpos-base` in the mark game), soft.
- **Lane hooks** `laneSteps` (empty today): `{ name, at: clouded|in|out|back, gate: {cmd, args, mustMatch}, cmd, args, mustMatch }`,
  `{lot}` / `{hex}` filled per lot. Gate not matching (switch off) = N/A, never FAIL; an answer starting `N/A` = N/A. Slots for the
  merged lanes: alarms catch-up, rabbit-hole away answers, houseboat units, NPC car, time portal, venue lever.
- **Verdict**: queue.ts keeps every lot FAIL line and the summary in the row; `verdict.ts` prints the per-lot table under the job.
- **Queue** `clouded-sweep-1205` (NOT ARMED, dry-run clean): smoke (3 lots, stopQueueOnFail), Sunset Valley, Bridgeport; pins
  and ini / logRequire / logForbid of `clouded-integ-1205b` (native.clouded-integ-1205b + ts3fixes.clouded-integ-1205b2). Every
  job has the same start (menu save, pins, ini, gameArgs): rewind-groupable.

### 81.2 Rewind isolation per lot (2026-12-05, harness only, not run; branch `feature/clouded-sweep-rewind-1205`)

Rodney 12-05: an error on one lot must not taint later lots. Correction to §81: the sweep jobs are not rewind-groupable (save
`menu`: `rewindBlock` "no save to share"); each job starts fresh, and per-lot isolation comes from a rewind session the sweep
holds itself.

- **Bin state**: player-rewind (docs/270 §41; queue.ts sets `rewindMode = True` in both `bridge.conf` after the player record and
  puts them back) or apex-rewind. Queue jobs with `sweepRewind: true` (queue `"rewind": "auto"`; `TS3_REWIND=off` wins) get the
  `[Rewind]` ini (`REWIND_INI`) and make queue.ts set player-rewind even without a rewind group. Never both a group session and a
  sweep session on one game (sweep jobs cannot group).
- **Snapshot** after the born-clouded load, before the first lot: repro.ts `sweepDeps` runs `rewindReady` (rewind-spike.exe fresh,
  `rewindMode = True`, bridge runs, `[Rewind] Park on` / `Offline on` in ts3native.log) and the shared `rewindSession` (park, pause,
  probe agent out, settle, steady thread set). Not ready or refused: the sweep runs as before; the summary ends `rewind off (<why>)`.
- **Dirty lot** = a lot FAIL (census / pose diff, nulled / Dangling / unresolved, page-in or re-cloud stall, any lot log line with a
  failure word) or ScriptError_*.xml count rose during the lot (that also FAILs it, SKIPs included). It is rewound to the snapshot and
  verified: code 0 (memory hash equal when reported) and `readSwitches` equal to the read after the snapshot (`switchDiff`). Each
  lot re-baselines its log offset and script-error count. `rewindEvery: N` (sweep arg, default off) also rewinds after N clean lots.
  Stuck Sims are not checked per lot (the sweep moves no Sim; the repro's world checks run after it).
- **Rewind refused / failed / switches differ**: first time in a job, a fresh load in the session (`reload`: the repro's born-game
  steps from `main_menu` to the step before the sweep, copied into the step args) and a new snapshot, then the next lot; no reload
  steps or the game gone: the sweep stops, progress says `resume`, queue.ts queues the resume job. Second failure in a job: no more
  rewinds, later lots carry `[tainted-possible]`.
- **Crash-safe progress** `probe-out/queue/clouded-sweep/<repro>.jsonl` (begin, start, done, rwfail, resume, end). A FAIL with the
  game not answering leaves the lot open and stops. After the job queue.ts reads the file (written during this job) and, when the
  sweep began and did not end, queues `<id>-resumeN` next (max 3, `sweepResume`; repro.ts `--sweep-resume`): fresh start + load,
  done lots skipped, the open lot recorded `FAIL [crash]` and never run again, later lots `[resumed after crash]` /
  `[resumed after a failed rewind]`. `crashStop` still applies: a crash in the resume job right after a crash stops the queue.
- **Verdict**: lot lines `sweep 0x<id>: PASS|FAIL|SKIP [flags] <detail>` (flags: `rewound`, `rewound (rewindEvery)`, `rewind failed:
  ...`, `crash`, `resumed after crash`, `tainted-possible`); `verdict.ts` table keeps them. Summary adds `rewound R rewind-fails F
  tainted-possible T rewind on|off (<why>)` and `stopped: <why>` when the sweep did not end.
- **Self-tests**: `clouded-sweep.ts --self-test` (rewind on, rewindEvery, switch diff, two failures + reload, stop + resume, crash +
  resume, no session, progress parser), `queue.ts --self-check` (`sweepResume`), queue regexCases for the step's mustMatch.
- [inferred, I-677-1] A rewind puts the lot's clouded / paged state back with the rest of memory (native lot layer, `CbIndex`
  skip-list rows, ts3fixes statics), so a rewound lot is clouded again; check: `CbIndex` of a rewound FAIL lot >= 0 in the first run.
- [inferred, I-677-2] `main_menu` + the born-game load steps in the same session give the same born-clouded lot set as the job's
  first load (the mark from the mark game stays); check: `sweep <world>: ... clouded at start` count equal after an in-session reload.
- **Needs**: the rewind harness (`feature/rewind-player-baseline-1205`) and this branch merged to master between game runs; queue
  `clouded-sweep-1205` NOT ARMED.

## 82. Save round trip baseline (2026-12-05, gaps/clouded-integ-1205c, build ts3fixes.clouded-integ-1205c5, not run)
c1205c4 sv-smoke step 27: `roundtrip listed 46 equal 27 differs 19 pending 0 ruled 0`. 45 of the 46 listed lots were paged in
before the save and played live; the gate compared them with the world-file row (world start), so live churn counted as loss:
cars missing x4 (CarHatchback, CarUsed1, CarUsed2, CarVan4door; no away vehicle alive anywhere, so RuleRoundTrip rightly did not
rule them), SocialJigTwoPerson x2, Null x3 (EA jigs), native count drift with Sims on the lot (10 lots "diff none"), one
Fireplace+Chimney level move, EA's weather stone on 0x0908001FD5991D50 (EA spawn, `why=weather stone`). Verdict: class (c), EA
churn on live lots, not the round trip. Fix: a lot live at the save is compared with itself (CbState at the save hook against
CbState at the reload's world start, same game guid, before sim time); a lot born at the save by its page-in check after the
reload; the row only without a reload of this session's save (`CloudedCore.RoundTripBase`, answer adds `via save S pagein P row R`,
differing lots log `roundtrip-diff ... via=save|pagein`).
The 19th lot was our bug: 0x6C11001AFEEEF710, re-clouded and still out at the save, reloaded with its re-cloud row (native-vector
count + RecloudCore.Hash) but judged by the born formula (CbState count + ClassCensus): `objects 152/153 ... diff none` could never
match. CbFinish now judges such a row by its native-vector classes against the classes at the save (kept spawns left out):
`recloud reload-in lot= census=equal|differs`.
Failed 6 (status `ok 21 failed 6`): 2x `venue arrival rc=-7` (0x6C11001BCDB06290, 0x6C11001BA3DC4EF0: `foreign-objects ... stays
born`, both paged in ok by play flow later), 2x rc=-21 before the save (0x6C11001B51A4D8B0 toys Boat/Car/Pony/Rabbit/Rocket at
level MaxInt, 0x0908001FD5991D50 EA weather stone), 2x after the reload on 0x6C11001AFEEEF710 (`fill rc=-7`, then rc=-21 by the
re-cloud row formula above, fixed). Open: the toy objects on 0x6C11001B51A4D8B0 (not classified here).

### 82.1 No reload: the page-in check, not the row (2026-12-06, bugfix/ol-roundtrip-row-1205, static + selftest, not run)
c1205c10 `ol-timeportal-lastlots-1205` (repro clouded-holders-ol) step 21: `roundtrip listed 28 equal 18 differs 10 pending 0
ruled 0 via save 0 pagein 0 row 28`. Loading `Sunset Valley.world` first is intended: Oasis Landing is only reached through the
time portal (`travel_future`), twice (game 1 trip, main menu, game 2 trip). The repro never saves a game, and §82 ignores travel
saves (`CbSaveSnapAfterFlush(travel)` returns), so every lot fell to the world-file row. All 28 listed lots were born at the trip 2
mark and paged in at arrival (`venue-missed lot=... sim=...` for 19 of them, NPCs walking on; `status ... ok 28 failed 2`), then
played live: about 45 s at normal speed while `CloudedBornLeft` filled to 0. Differing classes (the per-lot `roundtrip-diff` lines
were dropped by the native diag line budget; the summary survived): `+HoloPet x11, +CaregiverRoutingMonitor+ChildPlaceholder x1,
-HoverCarSports x1`. `HoloPet` is made only by `HoloDisc.CreateHoloPet` (EP11, a Sim playing with an inventory holo disc), the
caregiver monitor by EA's child-carry routing, the hover car is driven away: verdict (b) EA churn on lots played live, the same
case §82 fixed for saves. None is "clouded = away" (docs/376 §11): every lot was paged in. 0x5DE50055511F82E0 (page-in
`census=equal` 379, roundtrip 383, `clouded-ids differs ... new 2`) is the same churn: two objects made after its page-in check.
Fix: every page-in check is recorded (`sCbPageIn`, cleared at the mark, failed by a catch-up failure like `sCbReloadIn`); without a
reload `CloudedCore.RoundTripBase` judges a paged-in lot by that check (count, census and worth against the same row, before sim
time), the row stays only for a lot never paged in. With a reload nothing changes. Selftest cloudedcensus +2 checks, mutations
`rt base no-reload page-in falls to the row`, `... never-paged lot skips the row`, `rt base reload takes a pre-save page-in` (97/97).
Not covered by the gate (as in the reload path): objects our day-replay adds after the page-in check; the page-in `clouded-ids`
line still names them.

## 83. Round trip: inventory-held objects, page-in duplicate guard (2026-12-06, build ts3fixes.clouded-integ-1205c6, not run)
c1205c5 sv-smoke step 27: `roundtrip listed 46 equal 39 differs 7`. The answer prints `save objects <reload>/<save>`, so
`0x6C11001FE4606BD0 278/326` is 326 at the save and 278 after the reload, not growth by the reload. Its diff line:
`objects 278/326 native 278/326 ... diff missing BookGeneralx24,BookSkillx18,BookToddlerx6 leveldiff -Book...@L2147483647`
[verified, log]. The 48 books are the re-cloud's kept inventory items (`recloud out ... kept=48 (detached 48, layout 48)`):
not in the lot vector at the page-out (`objects=278`), not after the native page-in (`in lot ... objects 278`), in it at the
save (326), out of it again after EA's reload (278 = the vanilla mark, `marked ... objects=278`). The non-recloud born lot
0x6C11001B51A4D8B0 shows the same shape with toy-box toys (born page-in 291 vs vanilla 259, reload 259) [verified, log]. So
EA's loads never list inventory-held objects in the lot vector; our page-ins leave them there. No duplicate is shown: the
reload count equals the vanilla mark on both lots [verified], and a duplicate kept item would have failed RcReattach's
layout check [inferred: the `recloud in lot=` line was lost, see below].
Fix (measurement, no behaviour change): the via=save compare leaves inventory-held objects (`GameObject.InInventory`) out of
count and census and compares instead the inventory contents of the lot's objects (`Container>Item` lines,
`CloudedCore.RoundTripSame`), so a duplicated or lost inventory item still differs. New duplicate guard: RcFinish names any
id on the lot after a re-cloud page-in that was neither there at the page-out nor a kept item (`RecloudCore.Grown`), logs
`recloud: FAIL page-in created objects lot=...`, counts kRcInDiffer and adds the lot to the roundtrip answer as a differ.
Open: (1) PhoneSmart@L0 on 4 lots (count equal, census differs): at the save script sees the phone in the vector, after the
reload only native does (count kept equal via the native-only term). No vanilla control (all 46 listed lots are born rows), not
ruled. (2) Our page-in leaves inventory items in the lot vector (vanilla does not); the root cause is not found. (3) Lost
evidence: ts3native's text-line cap has 64 prefix keys (`userdiag.cpp` kUdKeyMax), this session had ~166, so every later new
prefix (`recloud out lot=`, `recloud in lot=`, `recloud reload-in lot=`) fell into the capped overflow bucket. Raising
kUdKeyMax needs a ts3native build.

## 84. Inventory items follow their container into the lot vector; Sim content out of the census (2026-12-06, build ts3fixes.clouded-integ-1205c7, not run)
Cause of §83 open (2) [verified, static RE of TS3W.exe 1.67 + decompiled script; ordering inferred]: an object belongs to one
object manager (object `+0x30`: a lot or the world lot); `World_MoveObjectToObjectManager` (IC `0x789420`) removes it through
lot vtable `+0x3C` (`0xACE060`) and adds it through `+0x30` (`0xACDFC0`) to `lot +0x14`. `SetPosition` / `RemoveFromWorld` do not
touch the vector. EA's `GameObject.InternalOnSetLotCurrent` calls `Inventory.MoveItemsToManager(ObjectGroupId)` for every non-Sim
container whose lot changes, so its inventory items join the lot's vector. EA's load fills containers with the lot already set
(items stay in the global manager); our page-in sets the lot after `OnStartup` (ToyBox / Bookshelf) or after the re-cloud
reattach [inferred], so the items followed. Fix: `CbHomeInventories` at the start of `CbFinish` (born and re-cloud page-ins)
moves every inventory item of a non-Sim container on the lot back to `World.GlobalObjectManagerId` with EA's own per-item call;
`cloudedborn: inv-home lot=... moved=N`. The §83 inventory-content compare and the duplicate guard stay.
Cause of §83 open (1) [verified decompiled, filter inferred]: PhoneSmart is EA's per-Sim phone (`Sim.GivePhoneOfType`, EP9), held in
a Sim's inventory; `InternalOnSetLotCurrent` skips Sims, so it stays in the native vector after EA's load (native 229/229) but the
host-side query filter (`0xD798F0`: handle map, `isinst`, `+0xBFC` list) never lists it. EA's load rule, `CloudedCore.HeldKind`: a
Sim's inventory item or an object carried by a Sim is Sim content (out of census, Ids and classes; native count unchanged), a lot
container's item is held (out of census, `Held` subtracted), the rest is lot content. Mark and check use the same `CbState`, so
both sides follow the rule. Not proven: which host check hides the phone; the page-in ordering (a run shows `inv-home` moved=N
and the via=save `held 0/0`).

## 85. Round trip count rule for inventory items in the global manager; re-cloud reload-in line visible (2026-12-06, build ts3fixes.clouded-integ-1205c8, not run)
c1205c7 sv-smoke step 27: `roundtrip listed 46 equal 43 differs 3` [verified, log].
(1) 0x6C11001FE4606BD0 `save objects 278/230 census dbf460e1/dbf460e1 inv 48/48`, diff line `objects 278/278 held 0/48 native
278/278`. `inv-home moved=48` ran right before `save-snap`, and the native vector went from 326 (c1205c6) to 278, which matches the
reload. So the vector is in EA's post-load state [verified, log]. The lot query still listed the 48 books at the save: its walker
(`0x7499B0`, native/ts3native/autshadow.cpp `AsMixVec`) also takes the world lot's vector entries whose world component lot (`+8/+0xC`) is
this lot [verified disassembly, earlier docs]. The moved books keep that component lot, while EA's reload does not list them, so
one half-state is left: the vector is EA's, the component lot is not [inferred: what clears it in EA's load is not RE'd]. The
miscount was ours: `Held` subtracted listed books that the native count no longer held. Fix: `Held` counts only held objects whose
object manager is the lot (`CloudedCore.HeldInVector`), so both sides use the same rule. A missed inv-home still differs. The census
and inventory compares are unchanged.
(2) 0x6C11001B51A4D8B0: born page-in `rc=-21 objects=291/259`, with 32 toys (Boat/Car/Pony/Rabbit/Rocket @L MaxInt) listed as
lot content (`held 0/0`, no `inv-home`, no `clouded-create` line). So they are neither inventory-held nor created during
the page-in; they come from the page (native `born pagein-native objects=291`). Not classified yet: the new `cloudedborn:
oow lot=... n=N [...]` line on every differing born check names, for each level-MaxInt lot-content object, its inventory
flag, inventory owner, object manager, parent and proxy.
(3) 0x6C11001AFEEEF710: re-clouded (gen=2), 2 WeatherStone spawns while out (`foreign-objects ... stays born`), `save kept
paged`, after the reload `fill rc=-7`, then a born-formula `differs ... objects=152/153 census 0f1c1211/b31b51f6 worth 77874/0
diff none`. The §82 reload-in verdict (`recloud reload-in lot=`) fell into ts3native's shared overflow bucket (`(overflow
keys) lines capped at 400`, kUdKeyMax 64). So which branch failed (no `sRcSaved` row, or the class compare) is not in the log.
The line now goes out under the `cloudedborn:` key, and the differs line says `rcrow` when the re-cloud branch judged it.
Classified as unknown until the c1205c8 run.

## 86. EA's CleanupObjectsNotOnLot on page-in; a refused save page-in keeps its page census (2026-12-06, build ts3fixes.clouded-integ-1205c9, not run)
c1205c8 sv-smoke step 27: `roundtrip listed 46 equal 44 differs 2` [verified, log].
(1) 0x6C11001B51A4D8B0 `save objects 259/291 inv 26/26`; born page-in `differs rc=-21 objects=291/259 ... diff extra
Boatx9,Carx5,Ponyx7,Rabbitx5,Rocketx6`, `oow n=32 [Rabbit inv=0 owner=none mgr=lot parent=none ...]`. Cause [verified decompiled,
world-file origin inferred]: the native count right after the layer run is already 291 (before script init), so the 32 toys come
from the world file as loose out-of-world objects, not from a ToyBox (its `OnStartup` fills a new inventory with 4 toys that stay
in the global manager). Every toy class is `ToyBoxToy : IDeletedIfOutOfWorldOnLoad`; EA's world-start initializer
`LotManager.CleanupObjectsNotOnLot` destroys such an object when it is out of the world, not in an inventory and not
interactions-disabled, before the mark (259). A page-in never ran it. Not a lost inventory link: no container ever held them.
Fix: `CbOowCleanup` first in `CbWorldStartReplay` (born and re-cloud page-ins) runs EA's branches on the lot's objects
(`CloudedCore.OowCleanup`: inventory item put out of the world, parented chair/plant fixup, out-of-world deletable destroyed,
no floor or another lot's floor destroyed unless `ICanExistNotOnLot` or Sim-held); Sims are never touched (household rule).
`cloudedborn: oow-cleanup lot=... stowed=N destroyed=N [classes]`.
(2) 0x6C11001AFEEEF710 `recloud reload-in census=differs objects=154/2 kept-out=1 missing [WeatherStone] extra [<no script> x6,
SmokeDetector, ...]`. Cause [verified, log + code]: a WeatherStone spawned on the paged lot, so the save page-in was refused
(`born foreign-objects objects=2: stays born`, `save kept paged gen=2`) and `RcSavePageInOne` stored the live vector (the 2
objects beside the page) as the census at the save. After the reload the lot pages in from its page (153) next to them, so every
page object read as extra; the "missing" WeatherStone is the kept spawn the reload side leaves out (kept-out=1) while the save
side counted it. The 6 `<no script>` are the page's 6 native-only objects (recloud out `native-only=6`), once each: no duplicate.
Fix: when the lot is still paged after the save page-in, the census at the save is `RecloudCore.PagedSaveCensus`: the page's
census at the re-cloud plus each object beside it that script does not list (native-only, it stays beside the layer); listed
ones (kept spawns, arch twins, ponds, ensure objects) are left out or held by the page. `recloud save paged lot=... page=N beside=N saved=N`.
Not proven: the reload's own `rc=-21` there (158 objects = page 153 + objects beside) is accepted by design when the class
compare passes; the step `tomb` replay threw `TargetException` on that lot (later replay steps skipped), open.

## 87. Round trip: an object placed at one end and Sim-held at the other (2026-12-06, build ts3fixes.clouded-integ-1205c12, not run)
c1205c11 sv-smoke step 27: `roundtrip listed 46 equal 45 differs 1 ... [0x6C11001ADE9027C0 save objects 284/284 census
a58d6049/5e69b812 inv 47/47]`, diff line `objects 284/284 held 0/0 native 284/284 sims 1/1 diff missing TrashPile leveldiff
-TrashPile@L0 invdiff none` [verified, log]. Not the re-cloud: the plain `recloud`/`*` steps named 0x6C11001AFEEEF710,
0x6C11001FE4606BD0 and others, never this lot (no `recloud` line for it). Not 60669b8a2: that lot logged no `replay` line and
the replaced object is a WorldBuilderDataObject. The lot's mark has no TrashPile; a new runtime object (`autshadow mark first lot
0x6C11001ADE9027C0 by 0xF87500F607BA8FE0`, then `mark room`) appeared ~15 s before the save while its resident NPC Thornton
Wolff ran his own task: an NPC's trash bag (EA's EmptyTrash makes a TrashPile bag, docs/646 §2) [inferred: class of that id not logged].
The native count stayed 284 on both sides, so the bag is still on the lot after the reload, just not in the census: the only
census-excluded kind the native count keeps is Sim content (§84, carried or in a Sim's inventory) [inferred from CbState].
Placed at the save, Sim-held at the reload: EA's Sim state, not a lost object.
Fix: `CbLotState` keeps the ids of Sim-held objects and of the census objects; the save compare drops, on each side, the
objects whose id the other side holds as Sim content (`CloudedCore.CensusWithout`). A bag destroyed by the reload still
differs (its id is in no Sim's hand). `cloudedborn: roundtrip simheld lot=... placed at the save N at the reload N` when the rule
decides, and the roundtrip-diff line now says `simheld <reload>/<save>`, so a rerun shows whether the hand hypothesis held.

## 88. Reload-in census: a load-time native-only object beside the page (2026-12-06, triage, build ts3fixes.clouded-integ-1205c13)

Evidence: `probe-out/queue/clouded-integ-1205c13-2026-12-06-sv-smoke-c1205c-0035-ts3native.log`, step 45/46. The §86 lot
`0x6C11001AFEEEF710` (WeatherStone spawned on the paged lot, save page-in refused): `recloud save paged .. page=153 beside=2
saved=154` (stone + 1 native-only), then after the reload `kept lot=.. spawns=1 hidden=2 classes WeatherStone` and
`recloud reload-in .. census=differs objects=155/154 kept-out=1 missing [] extra [<no script>]`.

1. **Cause** [verified by log arithmetic; identity of the object inferred]. Before the page-in the lot held 7 objects: Mailbox and
   TrashcanOutside (ensure, destroyed), the stone, Poolx2 (arch, dropped as twins after) and 2 native-only. The save held 1
   native-only beside the page, so the second one arrived with the load (`clouded-create .. class=native-only .. phase=load`).
   The c1205c-1850/1933 and c11 runs read `hidden=1` and `reload-in .. equal 154/154`: it comes and goes, as §33's transient
   native-only object next to a stone (EA's live-mode stone spawn, `sInstance` not set on load). `CbState` (page-in check and
   round trip) already leaves hidden objects out (§22/§33 `HiddenNow`); `RcReloadSame` (§82/§86) counted every vector entry.
2. **Fix**: `RecloudCore.ReloadNow(now, saved, hidden)`: `RcReloadSame` leaves out native-only objects whose id neither the page
   nor the save held, at most the page-in's hidden count; the line gains `beside-out=N`. Page and saved ids and every script object
   always count, so a lost page object, a script twin or extra native-only objects past the hidden count still differ.
3. **Tests**: recloud selftest +5 `ReloadNow` cases (c13 numbers), 2 mutations (saved ids left out, script objects left out) and a
   wiring pin; each fails on the pre-fix rule. Unproven: what the native-only object is (product key not logged for hidden objects).
4. **Rerun1 (`clouded-integ-1205c13-rerun1-1206`, c1205c13): the id rule was wrong** [verified]. `kept .. hidden=2`, then
   `reload-in .. objects=153/154 kept-out=1 beside-out=1 missing [<no script>]`: before the filter the vector read 154 = the save
   (the transient object had gone), and the saved native-only object came back under a new id, so it was left out. Fix
   (c1205c14): each saved native-only id not seen now is matched by one new-id native-only object first; only the surplus (at
   most hidden) is left out. +2 selftest cases with the rerun1 and c13 numbers, +1 mutation (the matching removed).

## 89. Round trip judged a lot whose page-in check was still queued (2026-12-06, triage, build ts3fixes.clouded-integ-1205c15)

Evidence: `clouded-integ-1205c13-rerun2-1206-2026-12-06-sv-smoke-c1205c` (queue log + `-0129-ts3native.log`).

1. **Order** [verified, logs + code]: after the reload the lot `0x6C11001AFEEEF710` paged in (`born pagein-native .. rc=-21 objects=157
   vanilla=153`, `pagein-forced-retry .. failed=1`): `CbPageIn` took it off the born list and queued its check. Step 27 read
   `status left 0 .. checks 1` and the roundtrip ran in the same second: `roundtrip-diff lot=0x6C11001AFEEEF710 objects 155/153 ..
   diff extra Poolx2` via the `row` path. Only after it did `CbRunChecks` -> `CbFinish` log `arch-twins .. arch=2 layer=2 dropped=2`,
   `recloud reload-in .. census=equal objects=154/154` and `pagein .. census=equal`. `CbRoundTrip`, `CiCheckOp` and `RcStatus`
   counted a lot as pending only while it was on the born list (`CbIndex`), and the harness wait `CloudedBornLeft` returned only that.
2. **The 2 Pools** [verified, §31]: the pool manager's create-if-missing at the lot load makes the Pools when the layer is skipped;
   the page-in's layer brings its own; `CbDropArchTwins` (in the queued check) drops the layer copies. Our known side effect, handled
   by design; the check had just not run yet. No new duplication.
3. Fix (c1205c15): `CbNotDone(id)` = on the born list or a page-in check still queued; the three gates count such a lot pending.
   `CloudedBornLeft` adds the queued checks (not frozen pageinsave checks), so every repro's fill wait also waits for them. No check
   loosened. Selftest cloudedcensus source check.

## 90. Weather stone placed after its own page-in read as differs (2026-12-06, triage, build ts3fixes.clouded-integ-1205c16)

sv-smoke-rewind-c1205c13 failed on `cloudedborn: differs lot=0x7D6F0014C9E07310 rc=-21 objects=12/11 ... diff extra WeatherStone leveldiff +WeatherStone@L0` (Llama Memorial Stadium). [verified, ts3native.log order] the §63 path (CloudedWeatherStone.cs) paged the drawn lot in (`born pagein-native ... rc=-21`, line 2565), then placed the stone on it (`weather stone ... placed 1`, line 2566); the queued check ran 3 passes later (line 2616) and counted the stone as lot content. The §17 kept rule only took spawns on the lot before the page-in (CbClearEnsure), so a spawn between page-in and check was missed. Not the rabbit-hole lot type or the level.

Fix (kCloudedWeatherStone hook, cloudedborn only): after TrySpawnWeatherStone (our path or EA's), `CbKeepLate` adds the live stone to the lot's kept spawns when that lot's check is still queued, logged `cloudedborn: kept lot=... spawns=1 hidden=0 classes WeatherStone late`. A lot whose check already finished keeps the stone as plain content (vanilla). Community lots only; household lots are never born.

## 91. Kept spawn at the save read as extra after the reload (2026-12-06, triage, build ts3fixes.clouded-integ-1205c17)

sv-smoke-c1205c (c1205c13), round trip 45/46: `roundtrip-diff lot=0xF57B0023FE0B9190 via=save objects 4/3 held 0/0 native 4/4 ... diff extra WeatherStone`.
Cause [verified, log + code]: in the saved game the §63 stone path paged this lot in and placed the stone on it (`weather stone lot=0xF57B0023FE0B9190 paged 1 placed 1`,
`kept ... classes WeatherStone late`, §90). The save snap (`CbState`) leaves kept spawns out (count 3, no WeatherStone class). `sCbKept` starts empty at every world
load, so the load snap after the reload counted the same stone as lot content (4). Native is 4/4: no object was made after the reload; it is not a second EA
spawn. `clouded-ids: differs ... new 1 +F87500F609F33160` compares against the world-file mark (2 plants), not the save, so the stone reads as new there too.
Fix (cloudedborn, round trip only): the save snap keeps its kept-spawn ids (`CbLotState.Kept`); the load snap leaves out exactly those ids again
(`load-snap kept-at-save lot=... ids=N on-lot=M`). Matched by id, never by class: a new object of the same class still differs. Covers every kept spawn
(§17 page-in spawns and §90 late ones), not only the stone. Not covered (no origin record yet): EA's own `TrySpawnWeatherStone` after a reload while the saved
stone stays (`sInstance` is never set at load, §17 side note) on a lot live at the save; it did not happen in this job.

## 92. Page-ins before the world-loaded event lost their checks (2026-12-06, triage, build ts3fixes.ol-roundtrip-1206)

ol-timeportal-lastlots-1205-c1205c (c1205c13, and c1205c on 12-05 with the same lots): `roundtrip listed 28 equal 18 differs 11 ... via save 0 pagein 8 row 20
[0x5DE500554047DE10 objects 520/516 ...; 0x3702005847536CA0 objects 442/440 ...]`, summary `+HoloPet x9, -HoverCarSedan, -HoverCarSports`. The job never passed.
"via save 0" is expected: the repro travels (travel saves keep their own path) and never saves a game.
Cause [verified, log + code]: on the second trip the travel load pages 20 of the 28 born lots in before `CbWorldLoaded` (each one after a
`venue-missed lot=... sim=...` line: the Sim.InternalOnSetLotCurrent backstop pages the lot in while Sims are placed). Each page-in queued its check, then
`CbWorldLoaded` cleared `sCbChecks` (and the kept / arch lists and the world-builder data notes). Those 20 lots never got a check (no
`cloudedborn: pagein lot=` line), no arch-twin drop and no `sCbPageIn` entry, so the round trip judged them by the world-file row after live play (§82.1 churn).
Fix (cloudedborn): checks and their per-lot lists are cleared at world quit, not at the next world-loaded event; checks still queued at that event are marked
pre-start. They keep the arch-twin drop but skip our world-start replay and arrival pass, because EA's own world start still runs on those lots.
`sCbPageIn` is cleared at each world load, so a check from an earlier visit to the same world is never read. Household: unchanged (which lots page in and when is the same).

## 93. Data object settled after the replay, saved, gone after the reload (2026-12-06, triage, build ts3fixes.clouded-bprt-1206)

Job `bp-publicroom-lastlots-1205-c1205c` (clouded-integ-1205c13, Bridgeport): `roundtrip listed 49 equal 35 differs 14`. By class [verified, ts3native.log]:
- 11 lots `diff missing WorldBuilderData+WorldBuilderDataObject` at the reload (10 alone, `0xF5900033449658C0` with a `TreeBamboo`). The same 11 lots read
  `wbd-pending ... left=1 passes=600 objects=N+1/N` at their play-flow page-in check: one data object settled on the lot after its replay, with no
  `replaced=`/`wbd-adopted=` line, so neither the replay's destroy nor the sweep (`wbd-sweep destroyed=10 kept-foreign=11`) took it. The save wrote it;
  the reload's `StartupComplete` saw `HasData` and destroyed it (and re-ran `LoadWorldBuilderData` on the world's objects, which vanilla never does after
  a reload). Vanilla has no data object after world start.
- 2 lots `diff missing TreePlumbPurple` / `TreeBamboo` (save one more mimic tree than the reload, the reload equals the mark) [cause not found; inferred
  a page-in twin of a world-file mimic tree, open].
- 2 lots `diff none`, reload one object more (`0xF590003344965820` resident-vehicle lot, `0xF590003344965840`) [inferred: an object outside the class
  census, e.g. a resident car made at load; open].

Fix (cloudedborn): at the check ceiling, a lot still holding data objects that are exactly its surplus over the mark (and no household) gets them destroyed
once (`cloudedborn: wbd-late lot=... destroyed=N passes=600`); the check then waits one more cap for them to leave. Repro: `clouded-holders-bp` steps 13/16
re-cloud `0x6C1100337D1DB570,*` (the fixed lot was refused `near a household Sim`, so step 14 `recloud: in asked 0` was a test miss).

Follow-up (2026-12-06, build ts3fixes.clouded-bprt2-1206, handoff `docs/handoff/bp-roundtrip2-1206.md`) [diag + exact count, causes still open]:
- Tree lots (`0xF59000345CBEA780` `TreePlumbPurple`, `0xF5900033449658C0` `TreeBamboo`): the page-in check read `objects=83 vanilla=83 census=ok`, so the extra tree appeared after the check and before the save; no log line names its creator. New diag `cloudedborn: roundtrip-ids lot=...` lists the save-side ids of each class the reload lacks, flagged `m` (in the mark) or `r` (alive after the reload): it tells a world-file id from a new one (page-in twin vs EA spawn).
- The roundtrip-diff line now names the extra object's class or product key, and gains `outside N/N odd [..]/[..]`.
- Counting rule (pattern of section 85): objects listed from the global manager that EA's load moves into the lot vector are counted as `Outside`, and the round trip compares `Count + Outside` at both ends. That makes the two `diff none` lots (`0xF590003344965840`, `0xF590003344965820`) exact if candidate (b) is the cause; a native vector entry with no proxy is listed as `Odd` by product key (candidate a, no-script native-only entry), and a real extra still differs.
- Repro `clouded-holders-bp`: piano, set_speed and use-check steps removed. Test miss [verified]: after the reload only the re-clouded residential lot is born, and no Bridgeport lot with a Piano is a community lot, so `holder piano FAIL no born community piano` and use-check read the Sim's own `SocialInteractionA`. Piano is covered by `clouded-holdersr2-1205`.

## 94. Slotted VFX effects remade by EA at the page-in read as grown (2026-12-06, triage, build ts3fixes.recloud-vfx-1206)

ol-timeportal-lastlots-1205-c1205c (c1205c13): `recloud: FAIL page-in created objects lot=0x37020057BB38CB80 grew +7 <no script>x7`,
`recloud in ... objects=725/725 ... missing [7 F87500F60B31xxxx] extra [7 F87500F60B31xxxx]`. Not a leak: the page-out dropped all 48 native-only
objects (`native-only=48 gone=48`) and the count stayed 725.
Cause [verified, log + EA script + FNV-1]: the 7 are native-only VFX effect objects (product type 0x2DA18F83 `kEffectsObjectResourceID`, docs/662 §5).
Instance 0x6D8EBE60 = FNV-1 of `fountainModern` (x5, the lot holds FountainModernx5), 0xB119EAEF = `stereoExpensiveModernFx` (x2, StereoExpensive
left/right speakers). EA's `Fountain.OnStartup` / Stereo music make them with `VisualEffect.Create` + `ParentTo(owner, slot)`; `Dispose` destroys them.
So every page-in remakes them under new ids by design.
Fix (RecloudCore.EffectLine, CloudedRecloud.RcLine): a native-only object of type 0x2DA18F83 with a slot parent (`Slots.GetParentId`) gets the
census line `FX<owner id>.<effect instance>` instead of its id, in every re-cloud census (out, in, born baseline, save, reload-in). Same owner
and effect = equal; another owner, another effect, one lost or one extra still differs and still counts as grown. An effect without a parent keeps its
id line. Not world-specific: fountains, stereos and any EA object that makes slotted effects on startup (Sunset Valley, Bridgeport too).
Household: unchanged (check code only).

## 95. Holder matrix refreshed for 12-06 code (2026-12-06, static + offline scan, no game run)

Files: `docs/data/clouded-holders-matrix-1206.{csv,md}` (937 lots, 14 worlds), inputs `docs/data/clouded-world-scan-1206-{today,levers}.csv`. 1205 files kept for comparison.
**today** = `clouded-world-scan.ts` with no lever flags (every sub-switch defaults off in `Instantiator.cs`); **levers** = `--houseboats --world-types --lever3b --desim
--apartments --ownables --tombs --festivals --reader-proxy --future-replays --spawners --small-replays --time-portal --household-plan --urns --time-statue`.

Scan rules checked against `CloudedCore.cs` / `CloudedCensus.cs` at integ 1205c. Changed, each with a `--self-check` case: `--household-plan` (GC-12, `CarPins`: an NPC home's
car stops pinning; no count change, the reader-proxy column already lifted it), `--urns` (`kCloudedBornUrns` §71.6: type pin lifted; per-urn live checks keep some, so **upper
bound**), `--time-statue` (§72). The PublicRoomMarker apartment formula (`AptSlots`) and `--time-portal` were already mirrored. Not modelled (live facts only): `kCloudedGenericClass`
(GC-2 behaviour classifier), dive and beach lots (live page-in rule `SpecialDue`, no mark-time pin), tomb adventure keys and treasure (`SpecialHold`, upper bound as in §59).

| | lots | born today | born with all levers | never |
|---|--:|--:|--:|--:|
| 12-05 matrix | 937 | 221 yes (+20 venue?) | 465 | 472 |
| integ 12-05b regen | 937 | 223 | 825 | 112 |
| **12-06** | 937 | 223 | **867** | **70** |

Never (70, after all levers): empty lots 39 (nothing to cloud, not a holder); untagged venue type 28, all Sunset Valley (record v32 has no sub type; the mark refuses by rule 20,
seen live 12-06 on lot `0x090800218A79BDF0`; **open**, an exact mark-time fix from EA's object-count rule (`CountedVenueType`) looks possible [inferred], not built); resort
venue type 3 (Isla Paradiso rabbit holes, rule 14; **open**). Player household homes are never cloudable by rule and are not in the world files, so 0 rows. Lifted since 1205b:
urnstones 38 (`kCloudedBornUrns`, upper bound), time statue 1, time portals 2, PublicRoomMarker apartment 1 (born yes by scan; needs live proof for urns).
Per world and per family: see the md. Next open fix: untagged venue from the world-file object counts.

## 96. Object diff: which objects differ after cloud/uncloud and save/reload, scripted (2026-12-06, build ts3fixes.clouded-objdiff-1206)
The round-trip and page-in checks logged a count and a hash (`objects 520/516 census d57b0534/8c1ee3ec`), so finding the object took an agent. [verified: code] Now each lot whose check differs also logs one object-diff block, under the existing clouded diag (no new switch, nothing on an equal lot, logging only; household rules untouched).
- Where: `CbRoundTrip` save-vs-reload (after `roundtrip-ids`) and the page-in `differs` check (mark classes vs now). The save snapshot keeps per-object details as numbers (`CbRecs`: id, class reference, product key, position in tenths, owner, level; no string is built, and the objects are gone by the reload compare). The reload snapshot keeps ids and classes only; its details are built inside `CbRoundTrip` for a lot that differs and is under the cap, never for an equal lot. The mark holds classes only, so a page-in compare is by class count (`basis=classcount`, a `missing` row has `id=?`; save vs reload is `basis=id`).
- Lines (`CloudedCore.ObjDiff`, <= 40 rows per lot, sorted missing, extra, changed; rows are counted and sorted as numbers, only the 40 shown are formatted):
  `cloudedborn: objdiff-sum lot=0x<16> via=save|pagein basis=id|classcount missing=N extra=N changed=N rows=N`
  `cloudedborn: objdiff lot=0x<16> kind=missing|extra|changed class=<short> key=<product key> id=0x<16>|? pos=x,y,z owner=<-|Class:id|lot:0x..> [fields=key,pos,owner,level]`
  `cloudedborn: objdiff lot=0x<16> more=N` when rows are cut. Key text is `0x<type>-0x<group>-0x<instance>`.
  `cloudedborn: objdiff lot=0x<16> via=save|pagein none <fields> basis=id|classcount` when the check differs but no object does (the check uses census, worth, level, random; the diff uses class, id, key, position, owner, level): `<fields>` lists only the check fields that differ, now/mark: `census=<hex>/<hex> worth=a/b level=<+Class@L1_x2,...> random=a/b objects=a/b inv=a/b`, or `-`. A differing lot always gets at least one objdiff line.
  `cloudedborn: objdiff more-lots=N` (plus ` via=pagein`) after the pass: differing lots over the cap of 20 per pass (save-vs-reload pass, and page-in checks per world), not logged. Native-only entries with no script object (parented VFX such as `FX<owner>.<effect>`, docs/370 §94) appear as `class=NoScript` with their product key.
- Tool: `node tools/harness/clouded-objdiff.ts <log|folder> [--lots] [--json]` prints `N differing objects on M lots`, then per class and kind `TreePlumbPurple extra x1 on 2 lots [UNKNOWN]` or `[known: cause]`; a folder is read as one world per `.log`. Known causes match by class and kind (`KNOWN` in the tool: WeatherStone kept spawns, WorldBuilderData objects, NoScript, TrashPile / VFX). Two paths compare runs: `same N, new N, gone N` with the NEW and GONE rows (key: lot, kind, class, product key).
- Self-checks: `node tools/harness/clouded-objdiff.ts --self-check` (parser on real-shaped lines, regex cases, grouping, known cause by class, compare), `tools/selftest/cloudedcensus` (ObjDiff by id, by class count, row cap, none line, numeric position text; source shape: `CbRecs` only at the save snap and in `CbObjDiff`, lot cap present).
- [inferred] Unproven live: the position, key and parent reads on real objects (each in try/catch), and the line volume on a lot with a large diff (cap 40).

## 97. Owner-less effects outlive the re-cloud drop: refuse before it (2026-12-06, triage, build ts3fixes.recloud-houseboat-1206)
- Job `ip-recloud-houseboat-laneb-c1205c` (d1, Isla Paradiso, build 252dd436f): the ordinary re-cloud picked Plaza Park (0x08F30052956C2AA0, community, festival objects up: 501 objects vs 41 at the start census) and ended `FAIL drop ... destroyed=479 native-only=22 gone=22 left=20` (half-dropped, `sRcDamaged`). It is not a port or houseboat lot: `RcUnitRefusal` stayed silent there and refused Pretty Port (0x08F300536B484CF0) as it should.
- The 22 native-only objects were 2 OBJD objects and 20 effect objects (product type 0x2DA18F83, 16x instance 0x6FDB3FFE). EA's writer does not page effects (the page-in read `objects 481 (vanilla 501)` = 501 - 20; §94: owned effects are made again by their owner). The census at page-in was 497 = 481 + 16 effects still standing, hence `census=differs` and `pose=differs` (`pose-was` shows only `?` = no-proxy lines). [inferred] the 20 left are those effects: they have no owner among the lot's dropped objects, so `Simulator.DestroyObject` does not take them down and no owner remakes them; the second `recloud refused ... houseboat unit` (expect x2) never ran because the job stopped at this drop (not a test-only miss).
- Fix (kCloudedRecloud): `RcObjectsRefusal` refuses a lot with a native-only effect whose slot parent is invalid or not in the lot vector ("effect without an owner on the lot"), before `OutBegin`, so the lot is never half-dropped; the pick skips such lots the same way. A drop that still leaves objects names up to 8 of them in the FAIL line. Household untouched (refusal only).
- Same session: `recloud-unit` / `recloud-unit-npc` hollow with `no docked unit candidate` port=0 (port 0 = no dock picked, not a pick bug; separate rewound sessions, so not the half-dropped lot). The answer now lists each port lot passed over and why (port clouded, gate reason, houseboat lot clouded, vacant / NPC household). Cause still unproven.

## 98. Owner-less effects drop with the re-clouded lot (2026-12-06, triage, build ts3fixes.recloud-orphan-fx-1206)
- §97's 20 effects on Plaza Park, by FNV-1 of the effect names in the decompiled DLLs against the logged instances [verified]: 0x6FDB3FFE `stereoWallSpeakerFx` x16 (StereoCommunity), 0x20E219DC `ep8LoveTesterInactive` x2 (LoveTesterMachine), 0xB3419FDE `ep10FirewalkPitHot` (FirewalkPit), 0x341A7835 `ep8AppleBobbingRampDown` (AppleBobbingContestTank). Festival / park objects, not fireworks and not timed transients: each maker does `VisualEffect.Create` + `ParentTo(this, FXJoint_0)` at `OnStartup` (Stereo also at `ImportContent`) and `Stop` + `Dispose` at its `Dispose` [verified, decompiled]. An owned one is remade by its owner at page-in (§94).
- Which of the 20 had no slot parent is [inferred] from §97 (the drop left exactly 20 after `RemoveObjectFromObjectManager` + `Simulator.DestroyObject`, which EA's `VisualEffect.Dispose` never uses: it is `Swarm_StopVisualEffect(handle, Hard)` + `Simulator.DestroyObject(handle)`, handle == ObjectId).
- Fix (kCloudedRecloud, `RecloudCore.FxFate`): a native-only effect with no slot parent (no owner can hold it through a slot, nobody remakes it, EA's writer never pages it) drops with the lot through EA's own pair (`RcFxDispose`) and its census line leaves `before` before the row hash (`recloud orphan-fx` line per effect, `orphan-fx=N` on the out line). The page-in census must still be equal: an orphan that outlives the drop (`left`) or comes back differs. Owned on the lot: unchanged (owner + effect line). Owned by an object off the lot: still refused ("effect owned by an object off the lot"). Household untouched: re-cloud never runs on household lots or near household Sims (RcFacts).
- Handle safety [inferred]: a script still holding an orphan's `VisualEffect` that later calls `Dispose` sends `Simulator.DestroyObject` for a gone id, which the native-only drop already does live without a throw (gone effects, c1205c13 OL gone=48); `Swarm_StopVisualEffect` on a gone handle is not proven.
- Rerun: tools/harness/queues/recloud-orphan-fx-rerun1-1206.json (ip-recloud-houseboat only).
