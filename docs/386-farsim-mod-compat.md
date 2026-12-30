# 386. Story-progression mods under far-Sim and clouding: census and our-side fixes

2026-12-07. Static only: nothing built or run. Branch `feature/farsim-mod-compat-1207` from `import/dalexlol-1207`
(Dalexlol PR #977 far stack). Asked by Rodney 2026-12-07: "We also have lots of mods online that works like nraas story
progression. How can we make them compatible with Modernization farsims? Can we do a census and fixes on our end?"
Builds on docs/347 §3 (StoryProgression and Overwatch site tables, verified), docs/385 (far-Sim takes Sims for unload),
docs/900 (FX-1 surface), docs/328 (compat rules), docs/349 (EA `CreatedSim` readers). Ledger §707.

## 1. Short answer

- Census tool `tools/farsim-compat-scan.ts` counts, per mod, 12 risky call kinds (need a live Sim or lot) and 3 safe
  ones, and buckets each mod HIGH / MED / LOW / SAFE (§2). 241 script packages and projects: 73 NRaas source projects,
  98 packages from the installed Mods folder and the compat sets, 70 from the story-mod census downloads. Buckets:
  HIGH 52, MED 110, LOW 5, SAFE 74 (§3); 51 of them wire objects or Sims only at world load (§5.5).
- Most of what story mods do is already safe under far-Sim: a T4 Sim looks to a mod like an EA townie with no Sim
  object (`CreatedSim == null`), which every story mod already handles, and the far stack already wakes a Sim before
  the EA entry points story mods reach (FS-14: `Household.Add` / `Remove`, job join / leave, `AgeUp.Execute`; FS-8:
  description alarms; FS-16 P4: a Sim built by any other path drops our record) [verified, §4].
- Four gaps, all verified in NRaas source, need our-side fixes (§5, §7):
  1. **G1** NRaas builds Sims with its own copy of `SimDescription.Instantiate` that calls
     `GlobalFunctions.CreateObjectWithOverrides` directly, so the clouded destination rule (`UdDescHook`,
     `UnloadDesim.cs:279-281`) never sees those builds. Every NRaas mod that builds a Sim goes this way.
  2. **G2** Overwatch's `RecoverMissingSims` alarm rebuilds every household member with no Sim object unless an EA
     `Sim.Placeholder` for it stands on its home lot. docs/385 §3 takes residents of an unloading lot far with no
     placeholder, so Overwatch would rebuild them on the clouded home through G1's path.
  3. **G3** Overwatch's nightly `StuckCheck` resets an idle, stationary, non-selectable Sim after a sim-day. A T3-parked
     Sim (hidden, idle, its task asleep) matches; elders, teens, Medical / LawEnforcement and other FsExcl Sims stay T3.
  4. **G4** StoryProgression's home inspection walks `lot.GetObjects<GameObject>()`; on a clouded NPC home it sees no
     beds and fails, which skews `OutOfNestScenario` and `MoveInScenario` (more kids leave home, move-ins refused).
- Six build lanes (§7), no two touching the same file except a one-line row each in `CompatResolveCore.cs`. Effort
  about 4 h of agent build time plus 5 correctness jobs (~10 min each).
- No upstream PR is worth opening now (§8): NRaas' copies exist on purpose and the repo takes few changes.

## 2. Tool

`node tools/farsim-compat-scan.ts` (self-check `--self-check`, in `selftest-all`):

| Input | Flag |
|---|---|
| a source clone, one mod per child dir with a `.csproj` | `--src-root game-copy/nraas-src` |
| one source or decompiled dir | `--src <dir> [--name N]` |
| packages (each `.package` with S3SA assemblies = one mod; ilspycmd into `--scratch`) | `--packages <file|dir>,...` |
| downloads, one dir per mod, archives unpacked with bsdtar; the census JSON names them | `--dl <dir> [--census docs/data/story-mods-census.json]` |

Outputs: `--out` per-mod CSV (counts only, committed as `docs/data/farsim-compat-census.csv`), `--sites` file:line per
risky hit (other mods' code locations: local only, `probe-out/`). Inputs are only read; packages are copied or
decompiled into scratch, never written in place.

Kinds (regex over C# with comments and strings blanked) [inferred: a text match, not an IL call graph; §5 reads the
sites that matter]:

| Kind | Class | Match |
|---|---|---|
| `created_sim` | info | `.CreatedSim` |
| `created_sim_deref` | risk | `.CreatedSim.X` (a chain with no local null test) |
| `created_sim_null_check` | guard | `CreatedSim == / != null` |
| `instantiate` | risk | `.Instantiate(`, `InstantiateOffScreen(`, `InstantiateOffScene(` |
| `iq_push` | risk | `InteractionQueue.Add*` / `PushAsContinuation`, and the push helpers `PushInteraction`, `PushVisit`, `PushGoHome`, `PushGoHere`, `PushMeetUp`, `PushToRabbitHole`, `PushMassVisit`, `PushGathering` |
| `routing` | risk | `RouteTo*`, `DoRoute`, `PlanRoute*`, `CreateRoute*`, `MakeSimGoHome` |
| `move_in_out` | risk | `MoveIn*`, `MoveOut*`, `MoveFamily*`, `MoveSim*`, `household.Add / Remove` |
| `lot_query` | info | `LotManager.*` |
| `world_sim_enum` | risk | `GetObjects<Sim>`, `LotManager.Actors`, `GetAllActors`, `GetSims*` |
| `static_sim_ref` / `persist_sim_ref` | risk | a `static` or `[Persistable]` field of type `Sim` or a collection of `Sim` |
| `persistable_static` | info | `[PersistableStatic]` |
| `sim_alarm` | risk | `AddAlarm*(..., <Sim-like owner>)`; an owner named `*Desc*` counts as `desc_alarm` (safe: FS-8 Hook A) |
| `destroy_fade` | risk | `<sim>.FadeOut / FadeIn / Destroy`, `Annihilation.*` |
| `reset_sim` | risk | `ResetSim*`, `new ResetSimTask`, `SetObjectToReset` |
| `load_hook`, `load_scan` | info, risk | a world-load hook (`OnWorldLoadFinished*` subscription or override); `load_scan` = such a file that also walks every object, Sim, description, household or lot (late-joiner miss, §5.5) |
| `inst_listener`, `placed_listener` | guard, info | `kSimInstantiated`; `OnObjectPlacedInLotEventHandler +=` / `kObjectPlacedInLot` (the way a mod sees late Sims and objects) |
| `desc_ref`, `desc_write` | safe | `SimDescription`; `UpdateLiking`, `AddPoints`, `ModifyFunds`, `AdjustFunds`, `AddPerformance`, trait adds, `AgeUpTo`, `SetFunds` |

Bucket: **HIGH** = builds or moves NPCs (`instantiate` or `move_in_out`) and drives them (`iq_push` or `routing`), the
story-progression shape; **MED** = any other risky kind; **LOW** = only `CreatedSim` / `LotManager` reads; **SAFE** =
description-only or nothing Sim-related.

## 3. Census

Inputs (2026-12-07): the NRaas source clone (Chain-Reaction/NRaas at 2f57186, the same commit as the census zipball;
read and cited, never copied), the installed Mods folder (read-only copy into scratch; our ts3fixes and ts3agent left
out), the compat download sets (`game-copy/compat-mods`, `game-copy/mod-sets`, unique package names), and the story-mod
census downloads (`docs/data/story-mods-census.json`, branch `feature/story-mod-census-1207` @c3a7bb473: 91 entries, 55
downloaded, archives unpacked into scratch with bsdtar; 3 Nexus mods behind a login skipped). The compiled NRaas
packages were not fetched for the census set: the source is the same code, and the compat sets already hold NRaas
packages. A row is one package with script assemblies (a download with several versions gives several rows, identical
rows merged); packages with no script are not rows. Per-mod counts: `docs/data/farsim-compat-census.csv`.

| Input | Mods | HIGH | MED | LOW | SAFE |
|---|---|---|---|---|---|
| NRaas source (73 projects) | 73 | 15 | 35 | 1 | 22 |
| Installed Mods + compat download sets | 98 | 33 | 48 | 4 | 13 |
| Story-mod census downloads | 70 | 4 | 27 | 0 | 39 |
| **All** | 241 | 52 | 110 | 5 | 74 |

Four packages carry a copy of EA's gameplay assembly (simler90 core, Consort 2x Weight integration, NoShoo base game,
Debug Enabler 1.2.7: 914-3,029 `CreatedSim` reads each); their counts are mostly EA's own code and are read as EA
(docs/349 census of EA readers), not as story behaviour.

Risky kinds over all mods except those four (sites / mods): `created_sim_deref` 1,366 / 69, `iq_push` 1,221 / 107,
`routing` 1,184 / 99, `world_sim_enum` 573 / 103, `move_in_out` 189 / 38, `reset_sim` 153 / 33, `instantiate` 128 / 41,
`destroy_fade` 83 / 21, `load_scan` with no `inst_listener` 52 rows / 51 names, `sim_alarm` 21 / 6, `static_sim_ref` 18 / 11,
`persist_sim_ref` 4 / 2.

HIGH mods and the busiest MED ones (first 40 by a weighted score: instantiate x3, move x2, static / persisted Sim x3,
Sim alarm x2, push and routing x1):

| Mod | Input | Bucket | CreatedSim (deref / null test) | instantiate | push | routing | move | Sim enum | static / persisted Sim | Sim alarm | destroy / fade | reset |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| simler90GameplayCoreMod-UPDATE242-Steam (core mod: EA assembly copy) | package | HIGH | 3029 (721 / 676) | 197 | 1883 | 3316 | 200 | 923 | 76 / 8 | 38 | 280 | 134 |
| Consort_2x_Weight_and_Fitness_Integration (core mod: EA assembly copy) | package | HIGH | 2191 (566 / 466) | 125 | 975 | 1558 | 139 | 573 | 61 / 5 | 35 | 229 | 101 |
| debugenabler_1.2.7 (core mod: EA assembly copy) | package | HIGH | 914 (283 / 252) | 37 | 309 | 462 | 55 | 180 | 17 / 3 | 6 | 73 | 57 |
| NoShooMod_BASEGAME (core mod: EA assembly copy) | package | HIGH | 914 (283 / 252) | 37 | 309 | 462 | 55 | 180 | 17 / 3 | 6 | 73 | 57 |
| Sims 3 Store Updates 021-040 v1.4 | package | HIGH | 40 (2 / 3) | 5 | 117 | 166 | 3 | 43 | 0 / 0 | 0 | 0 | 0 |
| NRaasStoryProgression | source | HIGH | 340 (140 / 93) | 17 | 93 | 4 | 8 | 10 | 0 / 0 | 9 | 2 | 2 |
| NRaas_StoryProgression | package | HIGH | 496 (146 / 140) | 18 | 79 | 4 | 13 | 16 | 0 / 0 | 0 | 2 | 8 |
| NRaas_Woohooer | package | HIGH | 217 (60 / 60) | 2 | 83 | 54 | 8 | 22 | 0 / 0 | 0 | 0 | 2 |
| Sims 3 Store Updates 041-051 v1.4 | package | HIGH | 33 (6 / 3) | 1 | 67 | 81 | 0 | 17 | 0 / 0 | 0 | 0 | 0 |
| EnhancedWitches | package | HIGH | 26 (3 / 10) | 15 | 41 | 58 | 1 | 6 | 0 / 0 | 0 | 2 | 0 |
| NRaasWoohooer | source | HIGH | 105 (44 / 26) | 1 | 80 | 49 | 3 | 18 | 0 / 0 | 1 | 10 | 0 |
| The Sims 3 Passion And Romance  [MOD] | package | MED | 0 (0 / 0) | 0 | 48 | 48 | 0 | 1 | 0 / 0 | 0 | 0 | 0 |
| Enhanced Vampires(Update 7/12/22) [Enhanced Vampires] | census | MED | 23 (14 / 1) | 0 | 51 | 42 | 0 | 24 | 0 / 0 | 0 | 0 | 0 |
| The Sims 3 Violence And Aggression  [MOD] | package | MED | 0 (0 / 0) | 0 | 26 | 48 | 0 | 1 | 0 / 0 | 0 | 0 | 0 |
| NRaasTraveler | source | HIGH | 39 (15 / 14) | 6 | 3 | 17 | 11 | 10 | 0 / 0 | 6 | 5 | 3 |
| NRaas_Traveler | package | HIGH | 210 (55 / 63) | 7 | 6 | 17 | 14 | 18 | 0 / 0 | 0 | 2 | 11 |
| Buzz_MoarInteractions | package | HIGH | 17 (8 / 4) | 3 | 29 | 32 | 0 | 8 | 0 / 0 | 0 | 0 | 0 |
| NRaas_GoHere | package | HIGH | 106 (19 / 34) | 1 | 17 | 28 | 4 | 9 | 1 / 0 | 0 | 0 | 3 |
| NRaasStoryProgressionSkill | source | HIGH | 94 (33 / 29) | 0 | 41 | 10 | 2 | 0 | 0 / 0 | 0 | 4 | 0 |
| NRaasGoHere | source | HIGH | 16 (6 / 6) | 1 | 13 | 26 | 2 | 8 | 1 / 0 | 0 | 0 | 2 |
| TSS_MoreRomanticInteractions | package | MED | 0 (0 / 0) | 0 | 17 | 28 | 0 | 3 | 0 / 0 | 0 | 0 | 0 |
| NRaas_Mover | package | HIGH | 122 (20 / 36) | 2 | 0 | 8 | 14 | 8 | 0 / 0 | 0 | 0 | 4 |
| NRaas_MasterController | package | HIGH | 354 (81 / 104) | 2 | 4 | 1 | 14 | 12 | 0 / 0 | 0 | 4 | 18 |
| NRaasHybrid | source | HIGH | 6 (1 / 1) | 0 | 5 | 31 | 1 | 3 | 0 / 0 | 0 | 0 | 0 |
| Enhanced Hospitals | package | HIGH | 22 (5 / 3) | 2 | 16 | 0 | 2 | 6 | 4 / 0 | 0 | 0 | 0 |
| NRaas_Career | package | HIGH | 237 (51 / 73) | 1 | 15 | 10 | 5 | 20 | 0 / 0 | 0 | 2 | 6 |
| [UPDATE: Apr-16-24] Apartments & Roommates Fix [LeapsForCauchy_RoommateFix_v1.3] | census | HIGH | 13 (0 / 4) | 8 | 4 | 4 | 2 | 3 | 0 / 0 | 0 | 0 | 0 |
| NRaas_Register | package | HIGH | 162 (41 / 52) | 4 | 6 | 4 | 6 | 9 | 0 / 0 | 0 | 3 | 6 |
| NRaas_Hybrid | package | HIGH | 54 (10 / 14) | 0 | 5 | 25 | 1 | 2 | 0 / 0 | 0 | 0 | 0 |
| NRaas | source | HIGH | 220 (81 / 61) | 1 | 9 | 5 | 7 | 10 | 0 / 0 | 0 | 8 | 9 |
| NRaas_Porter | package | MED | 153 (33 / 44) | 1 | 0 | 0 | 13 | 7 | 0 / 0 | 0 | 0 | 7 |
| NRaas_StoryProgressionSkill | package | MED | 94 (14 / 29) | 0 | 16 | 13 | 0 | 0 | 0 / 0 | 0 | 0 | 0 |
| TSS_MoreToddlerInteractions | package | MED | 0 (0 / 0) | 0 | 23 | 5 | 0 | 4 | 0 / 0 | 0 | 0 | 0 |
| NRaasCareer | source | MED | 69 (23 / 24) | 0 | 12 | 12 | 0 | 14 | 0 / 0 | 1 | 2 | 0 |
| NRaasMover | source | HIGH | 17 (3 / 5) | 1 | 0 | 8 | 7 | 2 | 0 / 0 | 0 | 6 | 2 |
| Xantak.BreakIntoHouseModArrestAndAlarm | package | HIGH | 2 (0 / 1) | 2 | 2 | 13 | 0 | 1 | 1 / 0 | 0 | 0 | 0 |
| NRaasMasterControllerIntegration | source | HIGH | 0 (0 / 0) | 1 | 4 | 13 | 1 | 0 | 0 / 0 | 0 | 3 | 0 |
| NRaas_MasterControllerIntegration | package | HIGH | 0 (0 / 0) | 1 | 4 | 13 | 1 | 0 | 0 / 0 | 0 | 0 | 0 |
| NRaasRegister | source | HIGH | 23 (9 / 10) | 3 | 6 | 4 | 1 | 3 | 0 / 0 | 0 | 4 | 0 |
| More Entry Points Version 1_EA | package | MED | 0 (0 / 0) | 0 | 1 | 20 | 0 | 0 | 0 / 0 | 0 | 0 | 0 |

### 3.1 Census downloads worth a note

- **Lot Population Mod** (LazyDuchess, MTS 678067): `[PersistableStatic] static Dictionary<Sim, bool>` of Sims that
  walked by recently and a second static Sim dictionary (decompiled `LotWalkbyManager.cs:37-38`,
  `LotPopulationDescription.cs:27`, read in scratch only). Keys are Sim objects; a T4 demote destroys the object, so the
  entry goes stale (as it does today after any EA destroy of a townie) and is saved with the game. Safe for far-Sim
  (the walk-by cooldown is only lost); a stale-key leak of the mod itself, amplified by more destroys: report candidate
  (§8).
- **Apartments & Roommates Fix** (LeapsForCauchy): 8 `instantiate` sites, all EA
  `SimDescription.Instantiate(Household.ActiveHouseholdLot)` (decompiled `RoommatesFix.cs:3033`, `:3048`, `:3164`), the
  hooked EA path on a loaded lot: safe.
- **Bistro Set, Savvier Seller, Dexter the bear** (ani): HIGH by shape only; each builds one service or role Sim for an
  object on a lot the player uses, through EA calls: safe.
- **Enhanced Vampires**: 51 pushes and 42 routes on Sims it already holds (autonomy interactions); no build, no move: safe.
- No census mod carries its own copy of EA's instantiation (G1 is NRaas-only in this set), and none rebuilds missing
  household members (G2 is Overwatch-only).

## 4. What a mod sees

| State (owner) | Sim object | `CreatedSim` | In `LotManager.Actors` | Placeholder | What already protects it |
|---|---|---|---|---|---|
| Live | yes | set | yes | no | nothing needed |
| T3 parked (FS-7, `farsimt3`) | yes, hidden, idle, task asleep | set | yes | no | FS-8 wake on its alarms and EA pushes; FS-14 wake before `Household.Add` / `Remove`, job join / leave, `AgeUp.Execute` (`FarSimNraas.cs:9-20`); a reset or destroy of the sleeping task undoes the park (T15 / T24, `FarSimPark.cs` header) [verified, source comments] |
| T4 at home (FS-16, `farsimt4`) | no | null | no | EA `Sim.Placeholder` on the home lot | wake first at career, alarm and story entries; P4: a Sim built by any other path drops our record and placeholder (per-frame `CreatedSim != null` poll, `FarSimT4.cs:179-181`) [verified] |
| T4 for unload (docs/385 §3, design) | no | null | no | **none** (the home lot is clouded) | as T4, but see G2 |
| Clouded lot (docs/370) | terrain only | - | - | - | page-in before `Lot.MoveIn` (`CloudedBorn.cs:1850-1852`, also reached by the one-argument `Lot.MoveIn(Household)`, EA `Lot.cs:5948-5951`), EA's NPC move-in pick, real-estate, Edit Town; `UdDescHook` before EA's `SimDescription.Instantiate` overloads and `MakeSimGoHome` (`UnloadDesim.cs:279-282`) [verified] |

A story mod meets a T4 Sim the way it meets an EA townie that was never instantiated: the census counts 594
`CreatedSim` reads in StoryProgression and its 7 modules, and the managers test `CreatedSim == null` before acting on a
body (docs/347 §3.1: `JobPerformanceScenario` skips Sims with no body, the push helpers build one first) [verified,
docs/347]. The result is EA-plausible, not EA-exact (rule far-sim-plausible-not-accurate): a far Sim takes part in
fewer story events until it goes live.

## 5. Pattern classes

| Pattern | Class | Why |
|---|---|---|
| `CreatedSim` read with a null test; description reads and writes (relationships, skills, funds, careers) | safe | same as a never-instantiated townie; the far model's drift is additive and reads at apply time (docs/347 §3.3) |
| `desc_alarm` (alarm owned by the description) | safe | FS-8 Hook A rebuilds the Sim before a due description alarm (FarSimT4.cs header) |
| `move_in_out` through EA `Lot.MoveIn` / `Household.Add` / `Remove` | safe | CloudedBorn page-in first; FS-14 wake first |
| `iq_push` through a push helper that builds first | safe once G1 is fixed | the build wakes / replaces the far Sim (P4); the push runs on a live Sim |
| `instantiate` through EA's `SimDescription.Instantiate` | safe | `UdDescHook` pages a clouded destination in; P4 |
| `instantiate` through a mod's own copy (`CreateObjectWithOverrides`) | **shim G1** | bypasses `UdDescHook` |
| missing-member rebuild keyed on a placeholder (Overwatch `RecoverMissingSims`) | **shim G2** | docs/385 T4-for-unload leaves no placeholder |
| stuck / stationary reset of hidden idle Sims (Overwatch `StuckCheck`) | **shim G3** | T3 park matches its test |
| object scans of a lot (`lot.GetObjects<T>`, `CountObjects<T>`) on a clouded lot | **shim G4** where a decision follows (home inspection); safe where the scan only acts on objects it finds (SP arson, break, cleanup scenarios find nothing and do nothing) | terrain-only lot |
| `load_scan` with no `inst_listener` (wires objects or Sims only at world load) | **report + L6 per mod** (§5.5) | misses page-in objects and rebuilt far Sims; GC-11 covers placed listeners only |
| `world_sim_enum` | safe | far Sims are simply absent, as townies are |
| `static_sim_ref` / `persist_sim_ref` | safe for far-Sim; a stale-key leak of the mod where keys are never pruned (Lot Population, §3.1) | a held `Sim` goes stale when T4 destroys it: `HasBeenDestroyed` true. The deadref sweeps (docs/515-519) cover EA holders only |
| `sim_alarm` on a Sim object | safe for T3 (FS-8 wakes); lost for T4 like any EA destroy | EA drops alarms of a destroyed owner [inferred, I-707-3] |
| `destroy_fade`, `reset_sim` on an NPC | safe | T15 / T24 undo a park; P4 / invalid drop a T4 record |
| a mod that keeps its own per-Sim state keyed by `Sim` object identity and expects it to stay | cannot work exactly | T4 destroys the object by design; that state is lost as on an EA reset. None found in NRaas (`static_sim_ref` 2, `persist_sim_ref` 0) |

### 5.1 G1: NRaas' own instantiation copy [verified, source]

- `ManagerSim.Instantiate` -> `Instantiation.PerformOffLot` (`NRaasStoryProgression/.../Managers/ManagerSim.cs:1122-1126`).
- `PerformOffLot` picks `Service.GetPositionInRandomLot` of a random other lot (`NRaas/Helpers/Instantiation.cs:185-206`);
  `Perform(SimDescription, Lot)` picks a safe spot on the lot itself (`:221-238`).
- The private `Perform(..., Vector3, ...)` is marked "From SimDescription.Instantiate" (`:282`) and calls
  `GlobalFunctions.CreateObjectWithOverrides` itself (`:358`), not EA's `SimDescription.Instantiate`.
- Callers through NRaas Common's `FixInvisibleTask.InstantiateOffLot` (`NRaas/Tasks/FixInvisibleTask.cs:79`): Register
  role fills (`NRaasRegister/.../Tasks/RoleManagerTaskEx.cs:217`, `:269`, `:290`), SP visits, dates, gatherings, career
  pushes, pregnancies (17 `instantiate` sites in SP), Traveler, MasterController, GoHere, Mover.
- Effect: the sidewalk spot of `GetPositionInRandomLot` is mostly off any lot [inferred, I-707-1], so the common case
  lands off the clouded lot and walks there (EA's routing and visit rules then apply). `Perform(SimDescription, Lot)`
  (used by Overwatch's rebuild, G2) builds **on** the lot, so a clouded home gets a Sim on a terrain-only lot.

### 5.2 G2: Overwatch rebuilds far residents [verified, source]

`RecoverMissingSims.PrivatePerformAction` walks `Household.sHouseholdList` and, for a household whose member count is
above its Sim object count, calls `RecoverMissingSimTask.Perform(description, false)` (`NRaasOverwatch/.../Alarms/
RecoverMissingSims.cs:64-76`, `:125-127`). `Allowed` refuses only when an EA `Sim.Placeholder` for that description is
on its home lot (`NRaas/Tasks/RecoverMissingSimTask.cs:42-46`); then `Instantiation.Perform(sim, ...)` builds on the home
lot (`:91-96`, G1 path). FS-16 T4 at home keeps EA's placeholder, so it is safe; docs/385's T4-for-unload is not. The
alarm is on by default (docs/347 §3.2). docs/328 already lists `mRecoverMissingSims` off as an installer setting when
`farsimt4` is on; that needs the player's consent and does not cover players who decline.

### 5.3 G3: Overwatch StuckCheck on T3 Sims [verified, source; I-707-2 inferred]

`StuckCheck` (`kStuckCheck` and `kStuckCheckReset` default true, "each night", `PersistedSettings.cs:78-81`) walks
`LotManager.Actors`; for a non-selectable Sim in the world not in a bed: reset at once in a hidden room; reset if it
stood still since the last pass with no or the same interaction and its spot is not safely routable; reset
("Stationary") after a sim-day still on the same interaction (`StuckCheck.cs:181-270`; null equals null). A T3 Sim is
idle, still and hidden in place [verified, FarSimPark.cs header], so it is reset on the second nightly pass unless it
woke between. T15 then undoes the park cleanly, so the cost is churn (a reset and a re-park per Sim per night), not a
broken state. FsExcl Sims never reach T4 and stay T3 the longest (FarSimT4.cs header). Reset target:
`NRaas.OverwatchSpace.Alarms.StuckCheck+ResetTask.Perform(Sim, Vector3, string)` (`StuckCheck.cs:129`, `:145`).

### 5.4 G4: StoryProgression home inspection on clouded homes [verified, source]

`ManagerLot.PassesHomeInspection` builds `new HomeInspection(lot)` for the target lot and for each mover's current home
(`NRaasStoryProgression/.../Managers/ManagerLot.cs:601-646`); `HomeInspection` walks `lot.GetObjects<GameObject>()`
(`NRaas/Helpers/HomeInspection.cs:50`). Callers: `OutOfNestScenario.cs:66` (a household whose home passes is kept
together while it is under its size limit, `:68-72`; a failed inspection drops that gate), `OutOfNestPetsScenario.cs:83`,
`MoveInScenario.cs:208`. On a clouded NPC home the walk finds no objects: too few beds. Effect: young adults leave
clouded homes more often, and moves into clouded homes are refused [inferred effect size, I-707-4]. Vacant lots are not
affected: Play Flow pages every vacant lot in (CloudedBorn.cs header, "First").

### 5.5 Late joiners: mods that wire objects or Sims only at world load

A mod that adds interactions or state to every object or Sim in its world-load handler never sees an object that a
clouded lot pages in later, nor a far Sim that T4 rebuilds later (a new Sim object). For objects, GC-11 replays the
object-placed event (0x12) to mod listeners after a page-in (`kCloudedModPlaced`, docs/376 §11.11, ledger §705, branch
`feature/gc11-nraas-spread-1207`), which covers mods that also listen to that event. For Sims, the T4 rebuild goes
through EA's `SimDescription.Instantiate(Vector3, ...)`, which sends `kSimInstantiated` (InstProbe.cs header, verified
decompile), and NRaas' own build copy sends it too (`NRaas/Helpers/Instantiation.cs:395`) [verified]; that covers mods
that listen to it. A mod with only the load-time walk (`load_scan` and no `inst_listener` / `placed_listener`) misses
both. That is already true in vanilla for every townie instantiated after load; far-Sim and clouding make it more
frequent. No exact our-side fix in general: replaying a mod's whole load handler for one Sim or lot runs its other side
effects again. Class: report to the author (listen to `kSimInstantiated` / the placed event), and lane L6 adds a per-mod
replay only where the setup method is read and judged idempotent.

Census rows: 52 package or project rows (51 names; core mods left out) have a load-time walk and no `kSimInstantiated` listener, 10 of them with an object-placed listener (the GC-11 replay reaches those for objects). NRaas: Dreamer, ErrorTrap, HomeOpener, Register, StoryProgression Money, Tempest, Vector, Woohooer, WrittenWord (source rows), plus Overwatch, Career, Dresser, GoHere, Hybrid, Traveler as packages (a package carries NRaas Common, a source row does not). Installed and compat sets: Buzzler (Build Buy Restriction Choker, Clean House For Everyone, Make NPC Door Fix, Moar Interactions, Short Cheats, Take Home Foods), cmar Pregnancy Controller V5, Consort Grow, Desecrate Death Note, the Gardener service NPC, Enhanced Hospitals, icarus Cook With Any Ingredient and Fun In The Sun, LWE pill script, the Sewing Table V2, NeoH4x0r Core, SimsMx More Alchemy Recipes, Passion And Romance, Violence And Aggression, TST Children Can Carry Toddlers, Break Into House. Census downloads: Aging Manager (Buzzler), Have Coffee With Me, No Shopping from Fridge, Open Cinema, Shop for Clothes, Shop from inventory, Stop Aging My Immortals!, Apartments & Roommates Fix, Write Letters [inferred: text match per file]. Per-row `load_scan` and listener counts are in the CSV.

## 6. Rules

- **Household:** household, selected and unknown-scope Sims are never far (FsExcl, `IsPlayerSim`; unknown = household).
  A mod acting on a household Sim meets a live EA Sim; no shim here changes what happens to it. Each shim tests scope
  first with the shared predicate (`HhExempt` / `Fixes.HouseholdExempt`) and passes household Sims to the mod
  unchanged. `HouseholdToo` is not read (no shim is a realistic-only site for household Sims).
- **Saves:** no mod data in saves. The shims keep no state across a save; FS-7 / FS-16 already rebuild every far Sim
  before EA's save, so the .sims3 holds plain EA Sims and the mods' own persisted state sees nothing of ours.
- **Their files:** never edited, repacked or redistributed. Runtime precedence by name only (docs/328 §7.3 pattern,
  `CompatResolveCore.cs:75` style rows); a missing method logs "method not declared" and that shim stays off.

## 7. Shims as build lanes

| Lane | Gap | Hook | Files | Owner | Collides with | Effort |
|---|---|---|---|---|---|---|
| L1 `farmodbuild` | G1 | prefix on `GlobalFunctions.CreateObjectWithOverrides` for `"GameSim"`: when not inside `UdDescHook` (thread-static depth flag set by the three existing hooks), run `BeforeEnter(LotManager.GetLotAtPoint(pos), "mod build", name)`. Exact: pages the lot in as EA's own path does. The method is already swapped by `HitchCause` and `InstProbe` (diagnostics); stacking is supported (`Fixes.cs:3244-3258`, the PATCHED TWICE guard is per hook) | new `UnloadDesimModBuild.cs`; 3 lines in `UnloadDesim.cs` (depth flag) | us (clouded lane) | none (`UnloadDesim.cs` also gets docs/385's `UdHandOff`: different methods) | ~45 min build + self-test, 1 job |
| L2 `farmodrecover` | G2 | prefix by name on `NRaas.CommonSpace.Tasks.RecoverMissingSimTask.Allowed(SimDescription, bool, ref GreyedOutTooltipCallback)` in `NRaasOverwatch` (its alarm path) and `NRaasErrorTrap`: answer false (callback "far") when the description is far with no Sim (FX-1 read, below) and its scope is `Other`; else the mod's body | `CompatResolveCore.cs` (2 rows), new `FarModRecover.cs` | us; FX-1 read from Dalexlol | FX-1 v2 file (`FarSurface.cs`): one new read call `bool FarSurface.IsFarDesc(ulong simId)`, answering for T4 records (FarSimT4) and docs/385 takes | ~1 h (ours) + FX-1 call (his, ~20 min), 1 job |
| L3 `farmodstuck` | G3 | prefix by name on `NRaas.OverwatchSpace.Alarms.StuckCheck+ResetTask.Perform(Sim, Vector3, string)`: skip when the Sim is T3-parked (`Fp.Parked`, read through FX-1 `FarIsSimHeld` once it answers for T3) and its scope is `Other`; else the mod's body | `CompatResolveCore.cs` (1 row), new `FarModStuck.cs` | us; FX-1 read from Dalexlol | FX-1 (`FarIsSimHeld` today always false, docs/900 §3 row 11) | ~45 min, 1 job |
| L4 `cloudedmodinspect` | G4 | prefix by name on both `NRaas.CommonSpace.Helpers.HomeInspection.Satisfies` overloads (`HomeInspection.cs:99`, `:109`) in `NRaasStoryProgression` and `NRaasMover`: on a clouded lot return no failures (the home as it was when loaded; a lot is clouded only when it was a valid home, docs/370 born rules) [inferred, I-707-4]; a move-in target (`MoveInScenario`) is paged in first instead (`CbFirst`), since a move follows | `CompatResolveCore.cs` (2 rows), new `CloudedModInspect.cs` | us (clouded lane) | none | ~1 h, 1 job |
| L6 `farmodlate` | §5.5 | after a T4 rebuild (FarSimT4 rebuild done) and at GC-11's page-in replay point, call a listed mod's own per-object / per-Sim setup method by name for that one Sim or object, only for methods read and judged idempotent (a list in `CompatResolveCore.cs`, empty until a mod is read) | `CompatResolveCore.cs` (rows), new `FarModLate.cs` | us; GC-11 owner for the page-in side | GC-11 (`kCloudedModPlaced` file): call its replay point, do not change it | ~30 min frame + ~20 min per mod row |
| L5 census refresh | - | rerun `tools/farsim-compat-scan.ts` on new census downloads (Nexus mods once fetched) and append new HIGH or late-joiner mods to §3 / §5.5 | `docs/data/farsim-compat-census.csv`, this doc | us | none | ~20 min per refresh |

All shims: ts3fixes switch default off, counters reserved through `node tools/registry.ts reserve fixes`, one capped log
line per action, household / selected / unknown scope never touched (counter must stay 0), and a
`tools/selftest/<name>/run.ts` for the pure decisions. L2 and L3 wait for the FX-1 read call; L1 and L4 can start now.
Order: L1 first (it also covers non-NRaas mods with their own build copy), then L4, then L2 and L3 with Dalexlol, L6
last (per mod, after GC-11 merges). Effort in total: about 4 h of agent build time, plus 6 correctness jobs of ~10 min.

## 8. Upstream PR candidates

None opened, none urgent (rule other-mod-bugs-upstream-pr: only for bugs players hit; rule mod-audit-report-only:
report with a sample fix). Candidates if a player report shows them:

- NRaas Overwatch `StuckCheck`: skip hidden Sims (`IsHidden`) as it already skips Sims in beds. Small, generic, helps any
  mod that parks Sims. NRaas has no license file: PR only.
- Lot Population Mod (LazyDuchess): its two static `Dictionary<Sim, ...>` (one `[PersistableStatic]`) keep destroyed Sims
  as keys and save them; a prune of `HasBeenDestroyed` keys on each pass fixes it. A leak of the mod today, larger with
  far-Sim. Report with a sample fix; a PR only if the source is public with a license.
- Late joiners (§5.5): ask each author to listen to `kSimInstantiated` / the object-placed event as well as the world
  load. One generic note, sent only with Rodney's OK.
- NRaas Common `RecoverMissingSimTask.Allowed`: also accept a placeholder anywhere in the world, not only on the home
  lot. Does not help docs/385's no-placeholder case, so it does not replace L2.

## 9. Test plan (correctness only, no timing)

One job per top mod, Baseline-BP, mod set = player baseline + the mod, switches `farsimt3`, `farhold`, `farsimt4` on
(RX-9 sign-off pending: jobs wait for it), the lane switch on and off as two arms:

| Job | Mod | Forced action | PASS |
|---|---|---|---|
| `farmod-sp-visit` | NRaas StoryProgression | force `ManagerSituation.PushVisit` of a T4 Sim to a loaded lot, and to a clouded lot | the Sim is built once (P4 +1), visit starts, a clouded destination pages in before the build (L1 +1 on the arm), 0 script errors |
| `farmod-sp-inspect` | NRaas StoryProgression | run `OutOfNestScenario` on a clouded NPC home with a household under its size limit | on: inspection passes, no move-out; off: the gate drops (the bug shown) |
| `farmod-ow-recover` | NRaas Overwatch | resident taken far by docs/385 (or a forced T4 with its placeholder removed), run `RecoverMissingSims` | on: no rebuild, lot stays clouded; off: rebuilt on the clouded home (bug shown) |
| `farmod-ow-stuck` | NRaas Overwatch | park an elder T3, run `StuckCheck` twice | on: no reset, still parked; off: reset, T15 unpark logged |
| `farmod-register-role` | NRaas Register | force a role fill whose pick is a T4 Sim | Sim built once, role started, P4 +1 |
| `farmod-late` | one late joiner with an L6 row | rebuild a T4 Sim, page a lot in | on: the mod's setup ran once for that Sim / object; off: missing (the miss shown) |
| household arm (each job) | - | the same action on a household Sim | untouched: lane counters for household 0, result as vanilla |

Effort: 6 jobs ~10 min each, one chain, after the lanes build. Harness steps that call a mod's method by name already
exist for compat repros (`CompatResolveChecks.cs`).

## 10. Open questions

1. FX-1: who owns `IsFarDesc` (L2) and the T3 answer of `FarIsSimHeld` (L3)? Proposal: Dalexlol, surface version 2
   with docs/385's calls.
2. L4: pass on clouded (plausible) or page in for every inspection (exact, costs a page-in per SP pass over NPC homes)?
   Proposal: pass, page in only for a move-in target.
3. Non-NRaas story mods with their own Sim build copy: L1 covers any copy that ends in
   `CreateObjectWithOverrides("GameSim", ...)`; a mod that calls the native create directly is not covered.
4. `load_scan` is a per-file text match: a mod may reach late Sims another way (an NRaas booter, a per-interaction
   check). L6 rows need each mod read first.
5. EA 1.69: line numbers here are NRaas source and Steam 1.67 decompiles; the hooks are by name, so they carry over.

## 11. Handoff: lanes L1 + L4 (2026-12-07, stopped at usage limit)

- Branch `feature/farmod-l1l4-1207` from `feature/farsim-mod-compat-1207` @87ec33652; worktree
  `.claude/worktrees/farmod-l1l4-1207` (game-copy junction linked). Only this handoff is committed; no code yet.
- Found so far:
  - [verified, source] NRaas' build copy (`NRaas/Helpers/Instantiation.cs:358`) calls the 7-argument
    `GlobalFunctions.CreateObjectWithOverrides(string, ProductVersion, Vector3, int, Vector3, Hashtable,
    Simulator.ObjectInitParameters)` with `instanceName = "GameSim"` for humans but `"Game" + Species` (EP5) for pets,
    and `initData = new SimInitParameters(desc)`. So L1 should filter on `initData is SimInitParameters`, not on the
    name `"GameSim"` (a name filter misses pets).
  - The same 7-argument overload is already swapped by `HitchCause.cs:73` (`HcInstHook`) and `InstProbe.cs:70`
    (`IpCowHook`); `InstProbe.cs:405-430` shows the hook shape to copy.
  - `BeforeEnter(Lot, why, who)` is at `UnloadDesim.cs:269` (static, private to the partial `Fixes` class); the three
    `UdDescHook` hooks at `:283-308` need the thread-static depth flag (`[ThreadStatic] static int sUdInDesc`, ++ before
    `*Orig`, -- in `finally`) so L1 skips builds EA's own path already covered.
- Left: L1 `UnloadDesimModBuild.cs` (switch default off, counter via `node tools/registry.ts reserve fixes`, paging the
  lot in is what EA's own path does, so it is exact for every Sim; still test scope with `Fixes.HouseholdExempt` and
  count household / selected / unknown builds on a separate counter); L4 `CloudedModInspect.cs` + its
  own row block in `CompatResolveCore.cs` (both `HomeInspection.Satisfies` overloads, NRaasStoryProgression and
  NRaasMover; clouded lot = no failures, move-in target = `CbFirst` first); selftests `tools/selftest/farmodbuild`,
  `tools/selftest/cloudedmodinspect` (mod-absent case); queues `farmod-sp-visit`, `farmod-sp-inspect` (§9) dry-run only;
  build + builds.json `ts3fixes.farmod-l1l4-1207`; PLAN.md line.
- Next step: read `HomeInspection.cs:99`, `:109` signatures and `MoveInScenario.cs:208` in `game-copy/nraas-src`
  (read and cite only), then build L1, then L4.
- Risks: L4's move-in detection (which caller is `MoveInScenario`) is not designed yet; a by-name hook cannot see the
  caller, so it may need a second hook on the `MoveInScenario` side or a flag set there.
- Resume: `git -C .claude/worktrees/farmod-l1l4-1207 status`; build `node tools/setup/build-fixes.ts`;
  `node tools/selftest-all.ts`.

### 11.1 Second session (2026-12-07, paused: Rodney paused mod compat)

- Merged `feature/fardesim-swap-1207` @a9d165ccf (FX surface v2: TakeForUnload / UnloadConfirmed / UnloadCancelled)
  into this branch. Still no L1 / L4 code.
- Read since: `UnloadDesim.cs` `BeforeEnter` is idempotent (after a page-in `CbIndex(lot) < 0`, so a nested call
  returns); the depth flag is only needed to count "mod build" apart from EA's own path. Switch wiring pattern:
  `Instantiator.cs` `[Tunable]` field + a `case` in `Fixes.cs` `ShortcutOn` (near `"unloaddesim"`) + an `Apply*()` call
  in `Fixes.cs` (near `ApplyUnloadDesim()`). Scope counting for a build has only a `SimDescription`
  (`SimInitParameters`): use `IsPlayerDesc(d)` (`PlayerSims.cs`; null / no household = exempt), not `HouseholdExempt(Sim)`.
- Planned L1 behaviour: page the lot in for every scope (vanilla has the lot loaded, so paging in is the vanilla-equal
  result for household Sims too); household / selected / unknown builds only counted on their own counter.
- Next steps unchanged from §11 above: reserve counters (`node tools/registry.ts reserve fixes`), switches
  `farmodbuild` / `cloudedmodinspect` (default off), L1 file, L4 file + `MoveInScenario` flag, selftests, builds.json
  `ts3fixes.farmod-l1l4-1207`, queues `farmod-sp-visit` / `farmod-sp-inspect` (dry-run only; game jobs wait on RX-9 /
  farsimt4 sign-off), PLAN.md line.

## 12. nraas-compat-1211: L2-L4 built (2026-12-11, branch `feature/nraas-compat-1211`, NOT RUN)

- Built: `NraasCompat.cs` / `NraasCompatCore.cs`, switches `overwatchshim` (L2 + L3) and `storyprogressionshim` (L4), both
  default OFF, no-op without the mod. Counters 9232-9235 (`fixes-9232`, new maintainer block 9200-9999 ported from
  `feature/world-liveness-g-1211`): 9232 stuck skips, 9233 household-parked (must be 0), 9234 inspect passes, 9235 household
  inspections kept. Build `ts3fixes.nraas-compat-1211`. Harness check `NraasCompatCheck` (status / stuck / parked / inspect).
- Decision (main, 2026-12-11): **no Woohooer shim.** Its scans (`STCDesire.cs:67` LotManager.Actors, `ScanRoom.cs:53`) act
  only on Sims with a body, so far Sims are skipped, which matches the far-sim plausible rule. Liveness impact: fewer
  Woohooer partners while NPCs are far; the world-liveness check (docs/1002) reads it from the OFF arm
  `bp-nraas-liveness-off` against the far arms.
- Overwatch ResetCheck [verified, `ResetCheck.cs:126-160`]: walks `LotManager.Actors` (live bodies only, de-simmed Sims of
  clouded lots are not seen); resets through `ResetSimTask.Perform` only for Sims stuck in an age-up situation twice or
  overdue aging twice. Parking refuses a Sim with aging in progress (`FarSimShadow` fact `FAgeUp`, `FarSimPark` restore
  line `AgeOk`) and FarHold holds no aging alarm [inferred]: no shim.
- Overwatch CleanupVehicles [verified, `CleanupVehicles.cs:216-330`]: deletes loose vehicles only when not in a parking
  space / mooring post, not in use, and for ownables only NPC-generated ones (`GeneratedOwnableForNpc`); EA regenerates those.
  Clouded lots' vehicles are paged out with the lot, so not seen; a T3-parked Sim is never in a car (park needs
  `NoCarry` + standing). Same answer as vanilla + Overwatch [inferred]: no shim.
- L1 (G1 page-in for NRaas' own Sim build) not built: the handoff does not name it a correctness need; design §7 / §11.
- SP home inspection [verified, `HomeInspection.cs:48-60, :115`]: a lot with no objects passes (`mEmpty`), so L4 equals
  that answer; it also skips SP's optional career-item check for that lot [inferred, minor].
- Test mods: `game-copy/compat-mods/nraas-1211` (Overwatch V123 copied from the test install, sha256 f2efcae8a6d0ba09; SP
  V269 + Career/Population/Money/Skill V269, Relationship V267, Extra V266, Woohooer V130 from `downloads/nraas-1122`);
  set `docs/data/nraas-1211.json` -> `game-copy/mod-sets/nraas-1211` (Overwatch stays in-test-install).
- Queue `nraas-compat-1211` (dry-run green, NEEDS RX-9 SIGN-OFF for the farfirst arm): `bp-nraas-compat-on`,
  `bp-nraas-compat-off`, `bp-nraas-liveness-off`; repros `nraas-compat-bp-{on,off,liveness}`.

### 12.6 Static review and pre-mortem (2026-12-11)

Static review (ts3-rule-reviewer rules, diff read, not run):
- Default OFF [verified]: `kCompatOverwatchShim` / `kCompatStoryProgressionShim` are `false` in `Instantiator.cs` (switches `overwatchshim`,
  `storyprogressionshim`); both are on only in the harness repro args. No-op when the mod is not loaded (`CompatResolve` target resolves to
  nothing).
- Household exemption [verified]: the shims use `HouseholdExempt` / the player-scope flag (`NraasCompat.cs:31`, anyPlayer for L4); unknown
  scope counts as player; counter 9233 (household parked) must stay 0, 9235 counts kept household inspections.
- Regex cases [verified]: queue `nraas-compat-1211` carries `regexCases`, `gateBranch` = this branch; dry-run green.
- Fold 2026-12-12 [verified]: merged `bugfix/clouded-1208z-fixes-1212` (real 3-way, 6 source conflicts). The barrier (docs/412) replaces CslBeforeSave: the lane retry-then-refuse is carried into it (`CslPageInDeferred` retries synchronously up to kSaveRetryMs, `CslSaveRefused` refuses the write step with 11 for a normal save, never a travel save; unknown count refuses). Rebuilt `ts3fixes.package.nraas-compat-1212` + `ts3agent.package.nraas-compat-1212` (asi/ini `clouded-1208z-fix-1212`); queue repinned (asi 0.36.344-cc1208zf read-back), dry-run green.
- NRaas [verified]: read and cited only (file:line above); no NRaas code copied, the shims are prefixes by name on its public methods.
- No EA content, personal paths or saves in the diff; selftests `tools/selftest/nraascompat` with mutation 3/0 recorded.

Pre-mortem (how this fails):
1. Overwatch updates and renames `StuckCheck+ResetTask.Perform` / `PassesHomeInspection`: target does not resolve, the shim silently
   does nothing. Check `NraasCompatCheck status` (ow / sp flags) in the correctness queue.
2. L3 skips a reset for a Sim that is truly stuck while T3-parked: it stays parked until the 15 min wake rule; FarHold ceiling covers it.
3. L4 passes an inspection for a clouded home that has objects, so SP skips its career-item check: minor, NPC only.
4. Woohooer partners thin out while NPCs are far (liveness, accepted in §12); judged from `bp-nraas-liveness-off` against the far arms.
5. T3 parks never happen in 15 min (I-832-4): the shim then proves nothing; repro polls `held`, FAIL not VOID.

Pending decision: **RX-9 sign-off** (docs/340 §6, §3 table: "signed off by Rodney"). RX-9 is the go / no-go verdict per lazy stage
(L1, L2 objects, L2 Sims, L3) after RX-2..RX-6 and ST-6; it is a human decision, not a static check, and the far-first arm of the queue
depends on it. Recommendation: allow the far arms for T3 (park) only, which the shims already cover; keep L2 Sims / lazy stages off
until RX-9 itself is signed.

## 13. far-recover-body-1226: Overwatch destroyed a far Sim's new body (our bug; built, NOT RUN)

Branch `bugfix/far-recover-body-1226`. Queue `far-recover-body-1226-ea` (correctness, EA 1.69).

Log of the rerun that lost Xander Clavell (`docs/handoff/frv-claims-tied-1226.md` on `bugfix/far-claim-gone-log-1226`):
claim woken, `has a Sim True`, `recover-refused-return ... by=NRaasOverwatch has-sim=1`, then `has-sim False, bodies 0`.
NRaas Overwatch's InstantationCheck asks `Allowed` for every newly built Sim and destroys the body on false; desim-return's
refusal window (docs/370) answered false. That the refusal caused the loss is [inferred] until the rerun.

Fix: `UnloadDesimCore.RecoverReturnRefused` lets the ask through only for `NRaasOverwatch` with `CreatedSim != null`,
logged `recover-allowed-return` (first 32). Bodiless Sims and NRaas ErrorTrap stay refused (its queued task). Player Sims
were already never refused. No new switch: it narrows the existing `overwatchshim` / desim-return gate. No save change.

Static review (2026-12-26): one caller (`UdRecoverRefused`); the unreadable path still answers the mod's own way; the far
gate (`RecoverRefused`, placeholder rows) is decided before and is unchanged. Selftest `unloaddesim`: pass, mutants not run.

Lost body in the queue: `far repro check: WRONG` at the claim step (`has a Sim False, bodies 0`) and the final
`npc_ledger check` (nobody lost). The `farsimt4: lost id=` lines are on `far-rebuild-visible` / gone-log only, not this base.

Pre-mortem:
1. The allow keys on the mod id, so it also covers Overwatch's RecoverMissingSims alarm. Besides rebuilding residents with no
   Sim, that alarm asks `Allowed` for an existing Sim with an invalid description or no household (`NRaasOverwatch/
   OverwatchSpace/Alarms/RecoverMissingSims.cs:104-130`) [verified, source]; true there means fix up, teleport to a safe place
   and reset. Now allowed in the window: stock NRaas behaviour, and player Sims are still never refused.
2. Overwatch asks before `CreatedSim` is set, or renames its mod id: refused again, the body is destroyed. The queue's
   `by=NRaasOverwatch has-sim=1` forbid cannot catch either case; the claim check and `npc_ledger check` catch a lost body.
3. ErrorTrap has the same destroy-on-false path at instantiation: not observed, stays refused.
4. The job never reaches the recover window (Overwatch absent from the run's Mods): FAIL on the required line, not a pass.

## 14. recloud_free retry after a guard cancel (2026-12-27, test helper only, NOT run in game)

`tools/harness/recloud-free.ts` of this lineage took the first `REFUSED frozen lot cancelled (guard-E<n>)` as final, so one EA write during the freeze made the job HOLLOW (seen on the festival run, docs/405). Ported from 58b395c14 and 90107837a: at most 3 asks, also for `(first-npc-move-in-lot)`; a `(household)` cancel is never asked again. No product code, no build, same pins. Queue `far-recover-body-rerun1-1227-ea`.

Pre-mortem: all 3 asks cancel and the job stays hollow (then find the writer). A retry hides a lot that EA writes on every attempt: each cancel is printed as `recloud_free transient`, count them in the job log.
Static review: only the recloud_free step loop changes; accept patterns, household refusal and logForbid are unchanged (docs/1024).

2026-12-28: the pinned 1227 package had farviewcars on without the FvcRoad fix (slow synchronous road searches per frame). Ported (d7e43c7a6 as e08443b92); queue `far-recover-body-rerun2-1228-ea` now pins EA package `ts3fixes.package.far-recover-body-1228-ea169` (same tuning). Not run in game.
