# 391. Mod placement vs clouded lots: who puts a Sim on a lot without EA routing (2026-12-08, static audit, nothing built or run)

Rodney 12-08 ("Offline audit now"). Static audit only: no game runs, no builds. Every call in other mods that places a Sim on a
lot, or moves one onto a lot, without EA's route, checked against our clouded guards. Inputs: the NRaas source clone
(`game-copy/nraas-src`, Chain-Reaction/NRaas @2f57186; read and cited, never copied), Rodney's Mods folder (27 packages;
script packages decompiled read-only into a scratch folder with `tools/farsim-compat-scan.ts --packages`), the docs/386
census (241 rows; its download set is not on disk any more, so its §3.1 notes are reused, not re-scanned), EA's decompiled
scripts (Steam 1.67) and the guard code on `feature/clouded-teleport-gate-1207` @da373cfeb (the newest clouded code, not yet
on master). Ledger §721. Tags: [verified] = read in source or decompiled code; [inferred] = not proven.

## 1. Short answer

- **No guard is mod-specific; the arrival backstop is H8 `Sim.InternalOnSetLotCurrent`.** Every lot change of any Sim ends
  there: native world event `OnObjectLotUpdate` (0x11, docs/105 §10.4.4) -> `LotManager.OnWorldEvent` -> `DispatchMessage`
  -> `UpdateObjectLot` -> `Lot.AddObjectToLot` -> `InternalOnSetLotCurrent(lot)` (EA `LotManager.cs:1826-1829`, `:2462-2467`,
  `:2410-2427`, `Lot.cs:5850-5879`) [verified]. A brand-new Sim placed on a lot reaches it the same way through
  `PlaceObjectOnLot` (`LotManager.cs:1762-1768`) [verified].
- **But H8 is not a backstop by default.** It, and the destination hooks H1/H2/H5/H6/H9/H10, call `VnDest`, which returns at
  once unless `kCloudedVenues` is on (`VnOn()`, `CloudedVenues.cs:30`, `:43-48`, `:170-178`) [verified]. `kCloudedVenues` is off by default
  (`Instantiator.cs:616`) [verified]. With the venue lever off, born NPC homes, born vacant lots and re-clouded lots have no
  arrival hook. The only catch is then the once-a-second live scan (§3 G-L), with up to 1 s on a terrain-only lot. On an NPC
  home with `unloaddesim` on, the scan de-sims the Sim that was just placed (`UdLive` -> `ClearArea`, `UnloadDesim.cs:279-286`)
  [verified].
- **H8 also misses re-clouded and Loading lots:** it tests `CbIndex(id) >= 0` only. The teleport gate's `TgState`
  tests `CbIndex || RcIsOut` plus `SpiLoading` and the unloading states (`CloudedTeleportGate.cs:40`) [verified].
- **The teleport gate (docs/370 §136) covers only our own 25 sites.** Mods never call `TgRefuse`. Its `PlaceSim` backstop
  counter only counts our own placements.
- **Household Sims:** two mod paths can move a household Sim onto a far clouded lot with no route, so the household
  route-around rule (250 m `kCldFarM` ring plus route-through, `CloudedHousehold.cs`) never sees them coming. These are
  GoHere's teleport and the Routine Machine (EA store code; also in the Store Updates mod). Details in §4.
- **The generic fix (§5 a1):** make H8 a real arrival guard for every clouded state, gated by `cloudedborn` only. It pages
  in for household scope; for an unseen NPC it does a far take when far-Sim is on, else it pages in. Also give household
  actors the H1/H2 destination page-in with the venue lever off (a2).

## 2. Guards (what exists, what gates it)

| Id | Guard | Where | Gate (default) | Catches |
|---|---|---|---|---|
| G-H1/H2 | destination page-in before run / at queue insert | `CloudedVenues.cs` `VnInst.RunHook`, `VnQueue.InsertHook` | `kCloudedVenues` + cloudedborn (off) | an interaction whose target is the lot, or an object on it |
| G-H5/H6 | service situation / service route | `VnService`, `VnServiceSit` | same (off) | service Sims |
| G-H8 | arrival on a born lot (sync `CbFirst`) | `VnSim.SetLotHook` | same (off); `CbIndex` only | any lot change, any path |
| G-SPI | household queue/run -> ETA page-in + edge wait (<= 5 s); NPC refused on a Loading lot | `SpiQueueHook`, `SpiRunHook` (`CloudedSliced.cs:339-363`) | `kCloudedSlicedPageIn` + `kCloudedPageInEta` (off) | household interactions to a born lot, with the venue lever off too |
| G-UD | page-in before a Sim is built for a lot / goes home | `UdDescHook` -> `BeforeEnter` (`UnloadDesim.cs:290-296`) | `unloaddesim` (off) | EA `SimDescription.Instantiate(Lot, ..)`, `InstantiateOffScreen`, go-home |
| G-MI | page-in before move-in / move-out / NPC move-in pick / real estate / moving dialog | `CloudedBorn.cs:1932-1974` | cloudedborn only | `Lot.MoveIn` (also via `BinCommon.MoveIn`), `MovingDialog` |
| G-L | live scan: `SimsOn` / `SimRefers` (queued target) / household near 250 m / camera near -> must-load page-in, one per frame; NPC-home rules -> `UdLive` clear | `CbScan` (`CloudedBorn.cs:115`, `CloudedCensus.cs:172-190`, `:359`) | cloudedborn | anything, <= 1 s late |
| G-TG | teleport gate: refuse / hold / far | `CloudedTeleportGate.cs` | none (acts only on clouded lots) | our 25 sites only |
| G-SG | spawn gate | `CloudedSpawnGate.cs` | `kCloudedSpawnGate` (off) | objects only, no Sims |
| G-SV | page every out lot in before a save | `CloudedSaveAll.cs` (docs/370 §67) | `kCloudedSaveComplete` (off) | a save with a Sim standing on a clouded lot |
| G-L1 | prefix `GlobalFunctions.CreateObjectWithOverrides("GameSim")` -> `BeforeEnter` | docs/386 §7 L1 | not built (`feature/farmod-l1l4-1207` paused) | NRaas' own build copy |

Page-in cost on arrival (sync `CbFirst`, M0 on Sunset Valley, `docs/handoff/clouded-day-1207.md`) [verified, measured]:
0.55-0.8 ms per object. Central Park (694 objects) took 761 ms in one call, 160 objects 257 ms, 55 objects 31 ms. An
arrival page-in on a full home or venue is therefore a one-frame hitch of 0.1-0.8 s until docs/384 P2 native slicing
lands.

## 3. Placement calls by mod

Scope: HH = household, selected or unknown (counts as household); NPC = non-household. Severity: **HIGH** = a household
result that differs from vanilla, or a stuck or broken state; **MED** = an NPC on a terrain-only lot, or a mod's story
action silently lost; **LOW** = latency or churn only; **none** = the lot is loaded by construction or a guard pages it in
first. "Default" = every clouded switch at its default; "integration" = venue lever, sliced + ETA, `unloaddesim` on (the
clouded-1207m set).

| # | Mod | Call site | Sim scope | Guard that catches it | Gap | Severity |
|---|---|---|---|---|---|---|
| 1 | NRaas Common (in every NRaas package) | `Instantiation.Perform(SimDescription, Lot, OnReset)` `NRaas/Helpers/Instantiation.cs:221-237` -> `AttemptToFindSafeLocation` `:148-183` (`lot.EntryPoint()`, horse: mailbox / front-door room) -> own `CreateObjectWithOverrides` `:358` | NPC (Overwatch `RecoverMissingSimTask.cs:96`, `FixInvisibleTask.cs:69/74`, MasterController `Sims/Advanced/Reset.cs:61`, `Households/Reset.cs:369`, Porter `Unpack.cs:434/768`, Woohooer `KamaSimtraSettings.cs:455`); HH (`Adopt.cs:123`, `AdoptPet.cs:91`, `InstaBaby.cs:89`: household home, never clouded) | none before the build (G-UD sees only EA's `Instantiate`; G-L1 not built); after: H8 (venue lever only), G-L | NPC built on a clouded NPC home stands on terrain only for <= 1 s, then the scan pages the home in (born, no desim) or de-sims it again (desim on): Overwatch's nightly rebuild and our de-sim then loop (docs/386 G2) | MED (NPC); none (HH) |
| 2 | NRaas Common | `Instantiation.AttemptToPutInSafeLocation(Sim, Vector3, bool)` `Instantiation.cs:84-140`: `SetPosition` + `RemoveFromWorld/AddToWorld` at the home entry (homeless / virtual home), else EA `Sim.AttemptToPutInSafeLocation(true)` (EA `Sim.cs:54465-54486`, home lot or `lot.Position`) | any; callers: `ResetSimTask.cs:584` (every NRaas reset: MasterController, ErrorTrap, Overwatch), `:625` (butler to its working lot), Overwatch `RecoverMissingSims.cs:117`, `RecoverStrandedToddlers.cs:80`, `StuckCheck.cs:158`, Consigner `PetSale.cs:135`, Porter `Unpack.cs:521` | H8 (venue lever only), G-L | an NPC reset lands on a clouded NPC home; the same as EA's own reset path (vanilla `AttemptToPutInSafeLocation`). A household reset lands on the household home (never clouded) [verified rule `kHome`] | LOW (NPC: the de-sim result is plausible); none (HH) |
| 3 | NRaas GoHere | `GoHereEx.Teleport` `GoHereSpace/Interactions/GoHereBase.cs:86-131`: EA `Terrain.TeleportMeHere` to `FindGoodLocation` near `destination.FindFrontDoor()` (StayInRoom); called before the vanilla body in `VisitLotEx.cs:47`, `VisitCommunityLotEx.cs:199`, Go Here `GoHereBase.cs:50`, and for caregivers in `CaregiverMonitorHelper.cs:180`, `:370`, `AskToWatchChild.cs:67` | HH (player's vampire, `mVampireTeleport`; the household's child dropped at a caregiver's home) and NPC | H1 pages the target lot in before `Run` (venue lever only); G-SPI edge wait (sliced + ETA only) | **Default:** clouded lot = no front door, so nothing is queued, but `Perform` already returned true: the visit or Go Here ends with the Sim never leaving. The daycare drop returns false before `GreetSimOnLot` (`:180-183`). Household result differs from vanilla. **Integration:** H1 / SPI page in first, then the teleport works (hitch §2) | **HIGH** (HH, default); LOW (integration) |
| 4 | Store Updates 021-040 (= EA store objects, same code in vanilla `Sims3StoreObjects`) | `RoutineMachine.Teleport(Sim, Vector3)` -> `Terrain.Teleport` (scratch decompile `RoutineMachine.cs:2095-2137`); destinations: `TeleportToCommunityLot` (random valid community lot, `:1178-1200`), shop, gym, work/school rabbit hole, point. Same class: Regency Magic Cauldron teleport potion `MagicCauldronRegency.cs:373-388` (`SetPosition` to a terrain point the player picks), Hot Air Balloon ride `HotairBalloon.cs:1700-1714` (balloon with its riders moved to a random `FindGoodLocation` spot) | HH (machine on the home lot; player-directed potion; balloon riders) | H1/H2 see the machine's lot, not the destination [verified: `VnLotOf(target)`]; H8 (venue lever only) pages the venue in sync inside the teleport | community lots cloud only with the venue lever on, and then H8 catches it: a one-frame page-in hitch for a household Sim on arrival. Work/school buildings under `kCloudedRabbitHoleHousehold` (docs/370 §74): the destination rabbit hole object exists only when loaded [inferred I-721-4] | LOW (hitch); MED if §74 lots are clouded (I-721-4) |
| 5 | NRaas StoryProgression | `ManagerSim.Instantiate` `Managers/ManagerSim.cs:1122-1126` -> `Instantiation.PerformOffLot` -> EA `Service.GetPositionInRandomLot` (sidewalk off screen near another lot, EA `Service.cs:1081-1100`) [verified]; then visits / gatherings / dates pushed (`ManagerSituation.cs:829-1344`, `GatheringScenario.cs:311`) | NPC | placement lands off the lot (I-707-1); the visit routes: H1/H2 (venue lever), G-L `SimRefers` (<= 1 s), desim clear | NPC visits to clouded NPC homes are cancelled by the de-sim stub (far arm: taken far). By design (docs/386 §5) | LOW |
| 6 | NRaas StoryProgression / Mover / MasterController | `lot.MoveIn` (`MoveInLotScenario.cs:454`, Mover `GameplayMovingModelEx.cs:871`, MasterController `Households/AddSim.cs:167`, NRaas `BinCommonEx.cs:125-186` via EA `BinCommon.MoveIn`), then `Sims.Instantiate(sim, lot, true)` (`MoveInLotScenario.cs:491`) or `AttemptToPutInSafeLocation` (Mover `:302`) | HH and NPC | G-MI pages the lot in before EA's body (`CloudedBorn.cs:1932`) [verified] | none: the move-in target is whole before any Sim lands | none |
| 7 | NRaas StoryProgression Career | `GraduationScenario.cs:133` `Instantiation.Perform(desc, target.LotCurrent)` | NPC | the target Sim already stands on that lot (`SimsOn` keeps it loaded) | only if the target itself was put there by row 1 or 2 | none |
| 8 | NRaas StoryProgression | `OccupationPushScenario.cs:277-285` (`SetPosition` near a call box + `AddToWorld`) | NPC | the call box object exists, so its lot is loaded | none | none |
| 9 | NRaas Register | `ShowStageEx.cs:79` EA `SimDescription.Instantiate(lotCurrent)` (show stage = role giver, pinned); role fills via `FixInvisibleTask.InstantiateOffLot` (off lot) | NPC | G-UD; pins | none | none |
| 10 | NRaas Traveler, GoHere | ancient portal `SetPosition(positionOfSlot)` (`AncientPortalTimeTravelEx.cs:95`, `...WithEx.cs:123`, GoHere `AncientPortalComponent.cs:275`); world travel (`GameStatesEx.cs:787` builds out of world, then EA travel) | HH, NPC | portal object exists; travel / save loads page born lots in before arrival (docs/370 §92) | none | none |
| 11 | NRaas Woohooer | slot snaps on existing objects: `ElevatorWooHoo.cs:284`, `WardrobeWoohoo.cs:105-136`, `FairyHouseGetOutEx.cs:93`, `HaveLitterEx.cs:149-200`; home births: `HaveBabyHomeEx.cs:165-194` (route, else `PlaceAtGoodLocation` / `TeleportMeHere` to the home) | HH, NPC | same lot (object exists); household home never clouded | none | none |
| 12 | NRaas Mover, Hybrid, Career | `RubLampEx.cs:70-118` (genie at the actor), `MakeFrankensimEx.cs:157` (slot), `Hybrid` jigs, `Career Kill.cs:305` (meteor: actor near itself) | HH, NPC | same lot | none | none |
| 13 | NRaas Overwatch | `RecoverMissingSims` (row 1, docs/386 G2), `StuckCheck` (row 2, docs/386 G3), `RecoverStrandedToddlers.cs:80` (row 2) | NPC | as rows 1-2 | as rows 1-2; lanes L2 / L3 of docs/386 | MED / LOW |
| 14 | Store Updates 001-020 / 021-040 / 041-051 (EA store copies) | `SpellBook.cs:433-444` (jig), `:801` teleport; `VoodooDoll.cs:395-1085`, `DeepFryerVegas.cs:600`, `IndustrialOven.cs:349`, `BabyDragon.cs:5410-5422`, `SurfArea.cs:376-505`, `Violin`, `WishingWell` (slots or spots beside an existing object); `CrystalBall.cs:409` (`AddToWorld` + EA `VisitLot` to the active household's home) | HH, NPC | same lot; visit target = household home (never clouded) | none | none |
| 15 | simler90 Gameplay Core Mod (EA assembly copy) | EA's own placement code | any | our hooks bind by type, so they patch the replacing assembly [inferred I-721-5] | as EA | as EA |
| 17 | TS3 Garbage Service 1.1.0 (Nexus 261) | collector built at the first stop's `lot.Position` with EA `SimDescription.Instantiate(Vector3, ..)` (`CollectorFactory.Spawn` / `Acquire`, `TruckCrew.Dispatch`); per stop: drive (EA routing) or `StopStep.Teleport` -> EA `CarNpcManager.TeleportCarToLot(truck, driver, lot)` (`RunRoute.Do`); `BinService.FindBin(lot)` then works the lot's outdoor trash can | NPC (the mod's own collectors); its route lists residential lots, NPC homes included [inferred I-721-6] | build: G-UD `PosHook` (`Instantiate(Vector3, ..)` pages the lot in first, `unloaddesim` only) [verified hook list]; teleport: H8 (venue lever only), G-L | with default switches: the truck and driver land on a clouded NPC home, `FindBin` finds no bin (the H9 ensure object comes back only at page-in), and the stop is skipped or misreported. Within 1 s the scan pages the lot in or de-sims the driver: the mod's tour loses its collector [inferred] | MED |
| 18 | Abductor 2601 (Nexus 135, Battery) | alien built with EA `InstantiateOffScreen(LotManager.GetFarthestLot(active home))` (`BatteryAlienAbductionSituation.cs:152`, `APIMethods.GetCreateAlien` `:55`); UFO (`CarUFOBatt`) lands at the victim's lot and `PlaceSims` / `ExitUFO` place abductor and abductee at the UFO's get-out spot (`CarUFOBatt.cs:680-773`) or at user-set positions (`Main.Optionen.AlienPosition` / `AbducteePosition`) | HH and NPC (victim) | the victim's lot has the victim on it (`SimsOn`; household home never clouded); alien build: G-UD `OffHook` pages the farthest lot in (`unloaddesim` on) | G-UD pages in the farthest lot for an off-screen build that only needs its sidewalk (a wasted page-in, likely a clouded lot) [inferred I-721-7]; user-set positions on a clouded lot: H8 only. Its dependency Battery Utility 2601 was not read: Abductor calls EA placement directly, so the utility's helpers are not on these paths [verified: every placement call above is in the Abductor assembly] | LOW |
| 19 | AI Population Boost (Nexus 189) | removed by its author on Nexus: not auditable | - | - | - | n/a |
| 20 | other Mods folder packages (OhRudi, Nikel23, TSS Toddler Routing Fix, GoAndPlayInOceanFix, ccmerged, ts3-nointro, MonoPatcher, SmoothPatch, S3DBG, Rivervue, MFC rugs) | no placement call (tuning only, no script assembly, or script with 0 hits) | - | - | - | none |

docs/386 §3.1 census downloads (Lot Population, Apartments & Roommates Fix, Bistro Set, Savvier Seller, Dexter the bear,
Enhanced Vampires) place Sims only through EA's `Instantiate(Lot)` on loaded lots or push routed interactions: none. The
Nexus mods behind a login were fetched by the main session on 12-08 (Abductor 2601, Garbage Service 1.1.0; read only,
decompiled into scratch): rows 17-19. NPCRomance (Tumblr, external link) was skipped.

EA's own teleports (`Terrain.Teleport`, 19 caller files, e.g. `Urnstone`, `UFOInvasionSituation`, `OccultFairy`, `AgeUp`;
`Terrain.TeleportMeHere`) are the same class as rows 3-4. docs/370 §136.2 already leaves them to H8.

## 4. Household rule

- The household-near ring and route-through only see Sims that are already near a lot or routing to it. A teleport moves
  the Sim in one step, so it outruns both. Row 3 (GoHere vampire, caregiver drop) and row 4 (Routine Machine) are the two
  mod paths. Row 3 is HIGH by default: the household result differs from vanilla (the visit never happens).
- A household Sim never lands on its own home, a property or a lot within 250 m that is clouded: those never cloud
  (`kHome`, `kHouseholdProperty`, `kHouseholdNear`).
- Row 4 under the venue lever: H8 pages in synchronously inside `Terrain.Teleport` [inferred I-721-1], so the household Sim
  never acts on a terrain-only lot. The cost is the §2 hitch, the same as the docs/384 §8 rule "a household reader of a
  Loading lot waits".

## 5. Fix list (ranked)

**(a) Generic guards (ours)**

1. **a1 `cloudedarrive`: H8 as the arrival guard for every clouded state.** In `VnSim.SetLotHook`, independent of
   `kCloudedVenues` and gated by `cloudedborn` only, when `TgState(lot) != Loaded`:
   - household / selected / unknown scope: Clouded -> sync `CbFirst`; Loading -> `SpiActivate` now (whole lot this tick);
     Unloading -> flush the drop (`RcSliceFlushLot`), then `CbFirst`. The result equals vanilla: the objects are back
     before control returns to the mover.
   - unseen NPC with the far arm on (`unloaddesimfar`): `FarSurface.TakeForUnload(sim, lot, 6)` (new reason "mod
     placement"); far declines -> page-in.
   - otherwise (seen NPC, far off): page-in, as vanilla.
   - Never `ClearArea` here: the mod meant the Sim to be there.
   - One `CbIndex` / dictionary lookup per lot change, so the cost is no more than today's H8.
   - Covers rows 1, 2, 4 and every EA teleport.
   - Re-entrancy: the hook runs inside the native lot-update dispatch (§1). If the lane finds a sync page-in unsafe there
     (I-721-2), it posts the page-in to a one-shot `Simulator.AddObject` for the next sim tick and hides the Sim for that
     tick (`SetHiddenFlags`, as EA's own instantiation does).
2. **a2 household destinations without the venue lever.** In `VnDest` callers H1/H2, page in for a household-scope actor
   whatever `kCloudedVenues` says. NPC actors keep the venue gate and the far candidate rule. This fixes row 3 (the front
   door exists before `GoHereEx.Teleport` reads it). It is the docs/384 §8 rule "a household destination always goes to the
   queue head", applied with sliced off too.
3. **a3 (already designed) docs/386 L1 `farmodbuild`:** page-in before NRaas' own build copy. This pre-empts row 1 before
   the Sim exists; a1 then becomes only the backstop. Keep L1 (its handoff is in docs/386 §11), and build a1 first: it
   covers L1's cases too, one frame later.

**(b) Upstream notes (rule other-mod-bugs-upstream-pr: only when a player hits it; NRaas has no license file, PR or
report only)**

- GoHere `GoHereEx.Teleport.Perform`: return false when `FindFrontDoor()` is null (or fall back to the lot entry), so the
  vanilla visit runs. That is a vanilla-safe fix for any unloaded or door-less lot (a community lot with no door, a shell
  lot), not only ours. `OnPerform` today drops the visit silently.
- NRaas `Instantiation.Perform(SimDescription, Lot, ..)`: no note; the on-lot placement is intended.

**(c) Docs only**

- Rows 5-12, 14, 15, 20: no gap. Row 19: not auditable. Rows 2 and 13 LOW: the de-sim result is plausible (docs/386 G2 / G3 lanes handle the churn).

## 6. Lane briefs (build now per the build-all rule; clouding-gated, light logs, ship on static counts)

**Lane MP-1 `cloudedarrive` (a1).**
- Branch `feature/clouded-arrive-1208` from `feature/clouded-teleport-gate-1207` (it needs `TgState` / `TpGateCore`).
- Files: `CloudedVenues.cs` (`VnSim.SetLotHook` calls a new `CaArrive(sim, lot)`), new `CloudedArrive.cs` +
  `CloudedArriveCore.cs` (pure rules), `tools/selftest/cloudedarrive/run.ts` (in selftest-all).
- No new switch: acts only on non-Loaded lots (cloudedborn off = no-op), like the teleport gate.
- Counters (reserve with `node tools/registry.ts reserve fixes 6`): arrivals on a non-Loaded lot, household page-ins, NPC
  page-ins, far takes, far declines, deferred page-ins.
- Log `clouded-arrive: <state> sim= lot= scope= action= ms=`, capped at 200 lines.
- Selftest: rules per state x scope x far on/off; source shape (hook before `SetLotOrig`, no `ClearArea` call, no
  `VnOn()` in the new path); `--mutate`.
- Static count to ship: the hook sites listed, the selftest green, `household-touched` = 0 by construction.
- Re-entrancy: read the native dispatch first (I-721-2) and pick sync or next-tick; say which in the doc.
- Repro (queued, not a gate): `CloudedBornCheck arrive npc|hh` puts a Sim on a born NPC home with `SetPosition`.
  PASS: the lot pages in (hh) or a far take happens (npc, far on), 0 script errors.
- Effort ~1 h plus one ~10 min job.

**Lane MP-2 `cloudedhhdest` (a2).**
- Branch `feature/clouded-hh-dest-1208`.
- `CloudedVenues.cs`: `VnDest(lot, why, actor)`. When `IsPlayerSim(actor)`, skip the `VnOn()` test. Sliced on:
  `SpiQueueHook` already owns it.
- One counter, household destination page-ins without the lever.
- Selftest source-shape rows; repro `CloudedBornCheck venuehh` with the lever off plus a GoHere-like vampire visit
  (harness: queue `VisitLot` with a teleport stand-in).
- Effort ~30 min.

Both: Fix ledger rows, docs/370 §137 pointer, PLAN.md line in the same commit, household exemption via `HhExempt` /
`Fixes.HouseholdExempt` (here household = page-in, never a skip).

## 7. Open

- I-721-1 .. I-721-7 (ledger §721).
- Not read: AI Population Boost (removed by its author), NPCRomance (Tumblr, external link), Battery Utility 2601 (not
  needed, row 18).
- a1 also covers rows 17-18 (EA `TeleportCarToLot`, user-set positions). Garbage Service upstream note if a player hits
  it: skip or drive (not teleport) to a lot whose `FindBin` is null.

## 8. Built (2026-12-08, branch `feature/clouded-arrive-1208` on `bugfix/census-objdiff-identity-1208` @75d84c4e0; ships on static analysis, smoke queued, not run)

- **I-721-2 settled: sync page-in** [verified, static]. The native fire of event 0x11 is a direct call into the script host at the tail
  of the object's lot tracker (`0xC8AC70` -> `0xC8A290` -> `0x78F2B0`, invoke slot `+0x134`), after the new lot is written; the only
  native work after it re-reads lots by id. Page-ins create objects, never lots. A far take (reset + fade of the Sim whose dispatch is
  still on the stack) waits one tick. Ledger §721.
- **MP-1 `cloudedarrive`** (`CloudedArrive.cs`, `CloudedArriveCore.cs`; `CloudedVenues.cs` H8 calls `CaArrive` right before EA's body;
  `CloudedBorn.cs` `CaStep` per tick, `CaReset` at world quit). No switch: acts only on a lot that is not Loaded and only with
  `cloudedborn` on, in live state (a travel / save load keeps its own §92 path). State = `RcSlicing` (unloading) > Loading > `CbIndex`
  or `RcIsOut` (clouded); Loading (CloudedSliced): wired in the merge clouded-cost-1208, `CaState` = `TgState`'s terms (`SpiLoading`, the re-cloud clear job), kActivate through `CbFirst` (`SpiActivate "sync"`); the selftest checks it (mutant "Loading lot not guarded").
  Household / selected / unknown scope (`IsPlayerSim`, not `HouseholdExempt`: `HouseholdToo` never lifts it): page in now, sync;
  unloading: flush the drop, then page in (next tick when the flush must settle, `CaStep`, up to 300 ticks, then the live scan).
  Unseen NPC with `unloaddesimfar`'s take on (`UhOn`): `FarSurface.TakeForUnload(sim, lot, 6)` next tick, a decline pages in. Every
  other NPC: page in. Never the de-sim stub.
- **MP-2 `cloudedhhdest`** (`CloudedVenues.cs` `VnDest(lot, why, actor)`, delimited block): H1/H2 pass the actor; with the venue
  lever off, a household-scope actor's clouded destination pages in (NPC actors keep the lever). Fixes row 3 (GoHere vampire
  teleport, caregiver drop): the front door exists before `GoHereEx.Teleport` reads it.
- Counters [6078-6084]: arrivals on a non-Loaded lot, household page-ins, NPC page-ins, far takes, far declines, deferred page-ins,
  household destination page-ins without the lever. Log (capped 200): `clouded-arrive: <state> why= sim= lot= scope= action= ms=`,
  `clouded-arrive: hhdest why= sim= lot= scope=household action=pagein`, `clouded-arrive: far-declined ...`.
- Harness: `CloudedBornCheck arrive hh|npc|arrive-poll|hhdest`; repro `clouded-arrive-bp`; queue `clouded-arrive-1208` (principle
  smoke, not chained; r1f tuning with the venue lever and route hook off). Selftest `tools/selftest/cloudedarrive/run.ts [--mutate]`
  (rules state x scope x unseen x far, source shape, 12 mutants).
- bp-clouded-arrive cost1208 (2026-12-08, bugfix/arrive-ids-1208): H2 paged the re-clouded NPC home in at the insert [verified, log:
  `clouded-arrive: hhdest why=queue VisitLot`, `recloud in-why ... why=venue queue VisitLot`, `recloud in ... census=equal`], but EA's
  VisitLot test refused it (`queued=False`, cause not logged) and the lot read clouded at Add return: a re-clouded lot reads Loaded only
  after RcFinish (next frame), so `state-after=loaded` could not hold. The op now prints EA's result code and tooltip plus the facts
  CommonVisitTest reads; `hhdest-poll` re-runs the test on the whole lot (vanilla answer) and the step needs `match=True`. Re-clouded
  lots log `recloud in-why`, never `cloudedborn: pagein`: the queue requires either. Rerun `clouded-arrive-rerun1-1208`.
- Not covered: the far arm in a game run (needs farsimt4 / farhold / `[Far] Surface=1`); Loading wired in clouded-cost-1208, not run yet.
