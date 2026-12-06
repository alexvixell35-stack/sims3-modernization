# 376. Generic object cloud: a behavioural classifier for objects of any assembly (2026-12-05)

Goal (Rodney, 12-05): store lots and CC lots must cloud too, through one general interface instead of code per item. Today the
clouded mark accepts only object classes from EA's three base script assemblies. Every other class (EA store add-on assemblies,
script CC, mod objects) is "unknown scope" and pins its lot. This doc replaces that assembly allowlist with a per-object behaviour
check made at mark time. The check looks at what the object has registered with the game (alarms, listeners, tasks, users,
references, readers), not at which assembly declares it, and maps each behaviour onto a clouded mechanism that already exists or
is listed here as missing.

Status: design only. Static RE on the Steam 1.67 script DLLs (`game-copy/decompiled`, local only) and on the 21 store assemblies
extracted from `DCCache` with `tools/extract-assemblies.ts` and decompiled to a scratch folder (never committed). Nothing built,
no game run. Ledger: docs/51 §669. Related: docs/370 (§36.0 hook table, §41 hook classifier, §52 reader proxy, §54 catch-up,
§64 born script state, §68/§69 query hook), docs/375 (store census, gaps G1/G2/G5).

Tags: [V] = read in the decompiled code or our source; [I] = inferred, needs the live census or a check.

## 1. Where the allowlist sits today [V]

All paths below are on `gaps/clouded-integ-1205b` (`mods/ts3fixes/src`).

| site | what it does with a non-catalogue class |
|---|---|
| `CloudedCensus.cs:29` `kCldGameplay` | the list: `Sims3GameplaySystems`, `Sims3GameplayObjects`, `Sims3StoreObjects` |
| `CloudedCensus.cs:257` `CldHooksOf` | marks each class of the type chain `Known` or not; `ClassifyHooks` (`CloudedCore.cs:741`) pins a not-known level that declares an `OnStartup`/`OnLoad`/`OnCreation`/`OnLoadFixup` override, a world-start static or a static constructor (key `unknown scope <class>`) |
| `CloudedCensus.cs:310` `CldPinOf` | class-list cross-check: any non-catalogue class is "class of unknown scope" |
| `CloudedBorn.cs:106` `CbKeepKind` | a kept rabbit hole / role giver must come from the catalogue |
| `CloudedRecloud.cs:80`, `:450` `RcObjectsRefusal` | re-cloud refuses a lot holding a non-catalogue object |
| `CloudedRecloud.cs:649` `RcBuildStatics` | the shared-object static scan reads catalogue assemblies only, so a mod's static field that holds a lot object is never seen |

Almost every store or CC object declares `OnStartup`, so in practice the H4 row of `ClassifyHooks` pins it. The decision then
rests on the assembly name, not on anything the object does.

## 2. What an object can have registered, and how to enumerate it per object

Every row is a registry in EA's script code. "Per object" says how the mark finds the entries that belong to one object without
scanning the world per object; "per mark" maps are built once per mark pass and then looked up.

| # | behaviour | EA registry (Steam 1.67 decompile) | enumerate | cost | tag |
|---|---|---|---|---|---|
| B1 | alarms the object owns | `AlarmManager.mGameObjectIndex` (`Dictionary<IAlarmOwner, List<AlarmHandle>>`, `Sims3.Gameplay.Utilities/AlarmManager.cs:236`), filled by `InternalAddAlarm` (`:302`); timers in `mTimers` (`:234`). An object's alarms live on its lot's manager (`Lot.AlarmManager`, `Lot.cs:1744`) or on `AlarmManager.Global` (`:254`); `GameObject.Dispose` clears both (`GameObject.cs:3561-3573`) | per object: `TryGetValue(obj)` on the lot manager and on Global | O(1) | V |
| B2 | alarms that call the object but are owned elsewhere (owner null, a jig, a Sim) | `Timer.CallBack` (`AlarmManager.cs:24`), `Timer.ObjectRef` (`:30`) | per mark: walk `mTimers` of Global and every lot manager once, map `CallBack.Target` -> timers (the walk `BsWorldLoaded` already does for held logics, `CloudedBornScript.cs:110-123` on `gaps/born-script-1205`) | O(all timers) once | V |
| B3 | event listeners | `EventTracker.mListeners` (`Dictionary<ulong, Dictionary<ulong, List<EventListener>>>`, `EventTracker.cs:17`); inner key = `EventListener.Key` = the listener's script object id (`EventListener.cs:22-31`); `TargetObject` (`:38`); `DelegateListener.mProcessEvent` (`DelegateListener.cs:7`) | per mark: walk once, map object id, `TargetObject` and delegate `Target` -> listeners | O(all listeners) once | V |
| B4 | world-event subscriptions | static delegate fields on `World` (`SimIFace/Sims3.SimIFace/World.cs:1084-1172`, e.g. `OnObjectPlacedInLotEventHandler`, `OnWorldLoadFinishedEventHandler`) | per mark: `GetInvocationList` of each static delegate field of `World` (reflection, once), map `Target` -> event name | O(subscribers) once | V (fields), I (no other static event family reaches lot objects) |
| B5 | simulator tasks | `Simulator.AddObject(object)` (`SimIFace/.../Simulator.cs:397`); store users keep the task in an instance field (`BlackjackTable`, `PokerTable`, `RouletteTable` dealer function, `TreeOfProsperity` tree function, `SlotMachine` task) | per type: instance fields whose type is a script task (`Sims3.Gameplay.Function`, `IScriptLogic` not `GameObject`); per object: field non-null | per type once + O(fields) | V (store calls), I (no managed list of running tasks to read instead) |
| B6 | users and routing references | `GameObject.mActorsUsingMe`, `mReferenceList`, `mRoutingReferenceList` (`GameObject.cs:1797-1801`), `InUse` (`:2027`) | per object: three counts | O(1) | V |
| B7 | interactions queued on it | `Sim.InteractionQueue` targets | already in the mark: "a Sim on it or referring to it" (`CloudedBorn.cs:62`) | existing | V |
| B8 | components | `GameObject.mObjComponents` (`GameObject.cs:1808`); `ObjectComponent` has no tick or simulate virtual, only `OnCreation`/`OnLoad`/`OnStartup`/`OnReset`/`Dispose` (`ObjectComponent.cs:31-59`) | per object: inventory contents (`ItemComp`/inventory component) are classified as objects themselves; other components are static | O(components) | V |
| B9 | reaction broadcasters | `Lot.mSavedData.mReactions` (`Lot.cs:89`), registered by the `ReactionBroadcaster` constructor (`ReactionBroadcaster.cs:170-175`), `BroadcastingObject` (`:81`) | per lot: one walk of `mReactions` | O(broadcasters on the lot) | V |
| B10 | outside readers by type | every typed query ends in one of the `SimIFace.Queries` entry points: `GetObjects(Type)`, `(Type, ulong lotId)`, `(Type, ulong, int roomId)`, `(Type, Vector3, float)` and the four `CountObjects` twins (`SimIFace/Sims3.SimIFace/Queries.cs:14-54`); `Sims3.Gameplay.Queries.GetObjects<T>` wraps them (`Sims3.Gameplay/Queries.cs:54-84`) | per row: the type set of its objects (classes + interfaces); per query: one dictionary lookup | O(1) per query | V (entry points), I (hookability of the per-lot and radius flavours) |
| B11 | references from Sims and households | owned vehicles, bike racks, cribs (`kCloudedOwnables`, docs/370 §50), routing Sims' reach (`RcRouteLots`, `CloudedRecloud.cs:421`) | existing walkers | existing | V |
| B12 | references from static fields of any assembly | `RcBuildStatics` (`CloudedRecloud.cs:644`) with its field memo, today catalogue only | per mark: same scan over every loaded assembly | O(static fields of shared-object type) once | V (scan), I (mod field counts) |
| B13 | save-relevant script state | born lot: world-file record held and bound at page-in (docs/370 §64.5, `kCloudedBornScriptState`); re-cloud: page-out capture | born: existing; re-cloud: missing (M5) | - | V (born path built, not run) |

Not a registry: `Simulator.AddObject` tasks have no enumerable managed list (B5 reads the object's own fields), and native-only
helpers (docs/370 §36.3) are covered by the native per-object skip, not by this classifier.

## 3. The classifier

One pure function `CloudedCore.BehaviourOf(facts)` takes the per-object facts of §2 and returns one bucket; the mark logs it once
per type and once per pinned object. It runs for every object, catalogue or not; the assembly name is only logged (`asm=`).
The existing interface and identity rules of `ClassifyHooks` (H1, H2, H6, H7, H9: rabbit hole, urnstone, role giver, world-builder
data, ensure-by-interface, stray gnomes) stay as they are: they key on interfaces and base types, so a store or mod class that
implements `IRoleGiver` or derives from `RabbitHole` already gets the right rule. Only the "not Known" pin (H3/H4/H5 on a
non-catalogue level) is replaced.

First match wins, top to bottom.

| order | bucket | facts | mechanism | exists? |
|---|---|---|---|---|
| 1 | HOUSEHOLD | §5 | lot or object stays loaded, untouched | yes (`IsPlayerSim`, household lots never cloud) |
| 2 | BUSY | B6 counts > 0, B7, carried, in a Sim's inventory | not cloudable now; the mark retries later (as for a Sim on the lot) | yes |
| 3 | IDENTITY | H1/H2/H6/H7/H9 interface or base-type rules | the existing rule (REC, RP, ENSURE, PIN, reader proxy, de-sim stub) | yes |
| 4 | LISTENER | B3 listener whose event can fire while the lot is out; B4 subscription to a world event other than the lot-local set | PIN, logged with the event id or name | pin yes; lot-local event set M3 |
| 5 | TASK | B5 task field non-null | PIN, logged | yes (pin) |
| 6 | STATIC-REF | B12: a static field of a non-catalogue assembly holds the object (re-cloud only; a born object never existed, so no mod holds it) | PIN on re-cloud, logged with the field's assembly and name | M4 |
| 7 | TIMED-KNOWN | B1/B2 alarms whose callback is on the catch-up list (`CxAllowed`, docs/370 §54.2) | park + catch-up at page-in | yes (`kCloudedCatchUp`, built, not run) |
| 8 | TIMED | any other B1/B2 alarm | deadline page-in: the lot pages in before the earliest such alarm fires, the alarm fires on a loaded lot as in vanilla, then the lot may cloud again | M1 (+ re-cloud) |
| 9 | READ | B10: some reader outside the lot queries a type the object has | type-set row + query hook: a typed query that matches an out row pages that row in first (unknown caller = page in, logged by assembly), served answers where a record exists | global query: yes for rabbit holes (§68/§69); any type, per-lot and radius flavours: M2 |
| 10 | STATIC | none of the above; hooks are `OnStartup`/`OnLoad`/`OnCreation`/`OnLoadFixup` overrides (H4), broadcasters (B9), components (B8) | born / clouded; page-in runs the object's own startup, which re-adds its broadcasters and startup alarms | yes |

Unknown facts fail closed: a reflection failure, a timer whose callback target cannot be read, or a type that cannot be walked is
PIN with `why=unreadable`.

Notes on the buckets:
- **TIMED vs TIMED-KNOWN.** The catch-up list holds callbacks we read and replay exactly. Every other alarm gets the deadline
  page-in instead of per-class code: the callback runs at its own time on a loaded lot with no Sims, which is what vanilla does
  (alarms run outside the `ShouldSimulate` gate, docs/370 §54.1 [V]). That is exact by construction and needs no knowledge of the
  callback. Its cost is one page-in per fire; an alarm whose period is shorter than the minimum out time (switch, default 6 h)
  makes the lot PIN instead (`why=alarm period <p>`).
- **Startup alarms.** Alarms an object adds in `OnStartup` (GalleryShop daily sale check, gallery door sign flip and eviction) are
  re-added by the page-in's own startup. For a born lot the mark game saw them live; the born game never creates them until the
  page-in, so the deadline is taken from the mark game's timer (absolute time of day for `AddAlarmDay`, docs/370 §54.1 [V]) [I].
- **READ.** A typed query is only a gap when the type is the object's own or narrow; the broad types (`object`, `GameObject`,
  `IGameObject`, `IScriptLogic`, `IScriptObject`) are answered without out objects, as for every born EA object today (open
  decision D2).
- **LISTENER.** Store and mod objects observed so far add listeners only during use (wood-fire oven `kAteMeal` in the eat
  interaction, dragon `kSimWokeUp` per Sim), which BUSY already catches. A listener left on an idle object is a real holder and
  pins.

## 4. Missing pieces

| id | piece | why | where it hooks |
|---|---|---|---|
| M1 | deadline page-in | TIMED objects; generalises the role-giver early page-in (`CloudedReaderProxyCore.Due`, docs/370 §52.2) from role windows to alarm times | per row: earliest non-catch-up alarm time recorded at mark (sidecar manifest, never the save); scheduler in the page-in pump; after the fire the lot re-clouds through the re-cloud lane |
| M2 | type-set rows + any-type query hook | READ objects; today the hook narrows only rabbit-hole types and only for the global and count flavours | per row: type ids of every class and interface of its objects, written at mark; hook all four `GetObjects` and `CountObjects` flavours of `SimIFace.Queries`; page in matching rows before the query answers; log `cloudedgeneric: query type=<T> asm=<caller asm> pagein rows=<n>` |
| M3 | lot-local world-event set | LISTENER: a subscription to an event that can only fire for a loaded lot (object placed in lot, lot edit zones, hand tool) is harmless while out | one list in `CloudedCore`, from the `World` static fields (`World.cs:1084-1172`); every other event pins |
| M4 | statics scan over every assembly | STATIC-REF on re-cloud | `RcBuildStatics` takes all loaded assemblies, memo per assembly; a hit on a non-catalogue field pins with the field name |
| M5 | re-cloud capture of persisted state for any class | re-cloud of a changed object of any assembly | page-out capture through EA's own persistence of the object (as the save writes it), restored at page-in; today a changed object comes back in its world-file state (docs/370 §52-§54 notes) |
| M6 | offline behaviour scan for S3SA | the offline matrix must predict the live buckets for store and Mods assemblies | `tools/clouded-asm-behaviour.ts`: extract S3SA (`extract-assemblies.ts`), decompile in a scratch folder, count per class the registry calls of §2 and the `OnStartup` alarms; feeds `clouded-world-scan.ts` |

## 5. Store objects (21 assemblies from DCCache)

Read from the scratch decompile of each store DLL (method names only). "World lots" = what docs/375 found placed on store-world
lots. Several of these classes (`BabyDragon` with `DragonEgg`, `SaunaClassic`, `WoodFireOven`, `WishingWell`, `TreeOfProsperity`
and the casino tables) also exist in decompiled `Sims3StoreObjects`; which copy binds at run time stays the open question I-668-1.
The classifier makes that question moot: both copies get the same bucket.

| assembly | world lots | live facts on an idle object | bucket | catch-up |
|---|---|---|---|---|
| BabyDragon (`DragonEgg`) | Dragon Valley 7 | `OnStartup` adds item component and interactions only; the hatch alarms are added by `StartIncubation`, called only when the egg enters a Sim's inventory with an owner [V]. An egg placed on a lot has no timer | STATIC (BUSY or HOUSEHOLD while a Sim carries it) | none: docs/375 G5 "hatch timer while clouded" does not hold for placed eggs; I-668-4 corrected |
| BabyDragon (`BabyDragon`) | none placed | sleep alarms, `kSimWokeUp` listener per owner Sim | TIMED / LISTENER (pet with an owner: HOUSEHOLD in practice) | deadline page-in |
| GalleryShopBase (pedestal, shelf, rug, parking space) | Midnight Hollow 5 (176 objects) | `OnStartup`: 0 s NeverPersisted alarm (fires at start, gone by mark), `AddAlarmDay(0:00)` daily sale check (random sale across the lot's gallery objects), one-day-sale end alarm after a sale | TIMED (daily) + READ (per-lot queries of its own type, lot-local) | deadline page-in at 0:00 (or a catch-up entry: the check is a no-op when already run today, so one fire at page-in equals the missed ones in distribution: random-equal, open D3) |
| GalleryShopBase (`GalleryShopRegister`) | Midnight Hollow | subscribes `World.OnObjectPlacedInLotEventHandler` in `OnStartup` (lot-local, M3); clerk summon alarms from `RestartAlarms`; `HireNewClerk` runs a global `GetObjects<GalleryShopRegister>()` to skip clerks other registers prefer [V] | TIMED + READ (global, own type) | deadline page-in; the global query pages the out register lots in (M2) |
| GalleryShopDoor | Midnight Hollow | `OnStartup`: `AddAlarmDay` sign flip (geometry state) at open and close hours, eviction at close | TIMED (daily) | deadline page-in, or STATIC if the startup sets the sign from the clock (not read) |
| WoodFireOven | Monte Vista 1 | `OnStartup` adds interactions; `kAteMeal` listener only inside the serve interaction; dough and food children are objects of their own | STATIC (BUSY while used) | none [I: no other timed state on the idle oven] |
| WishingWell | Lucky Palms 1 | wish alarms are added on the wishing Sim (`mAffectedSim.AddAlarmRepeating`), not the well; `AddEffectsTimer` (10 min VFX repeat) only while enchanted; reader `GetHotSprings` walks every lot with `GetObjects<GameObject>(lot)` and filters by instance name | STATIC when not enchanted; TIMED (10 min: PIN by period) while enchanted | none; the hot-spring reader is a broad per-lot query (D2) |
| SaunaClassic | Sunlit Tides 1 | proximity alarm from `StartProximityAlarm` while in use; buff alarms on Sims; broadcasters re-added by startup | STATIC (BUSY while used) | none |
| ComboBookstoreBistroDOT07, ComboMilitaryPolice | store rabbit-hole lots | `ComboRabbitHole` subclasses | IDENTITY (rabbit hole: reader proxy / pin as EA rabbit holes) | as EA rabbit holes |
| WeddingCakeDOT07 | not placed | food with cooking process | STATIC (spoil alarm only after serving: TIMED-KNOWN via `PreparedFood`) | catch-up list |
| TreeOfProsperity | not placed | `Simulator.AddObject` tree function | TASK: PIN | - |
| BlackjackTable, SlotMachine, GamblingSkill | not placed (casino CC) | dealer / spin tasks while playing, money | BUSY / TASK while playing; STATIC idle [I] | - |
| FixerCar, HotairBalloon, MassageTable, PlaypenClassic, ShowerOutdoor, ToyMachine, WalkerClassic, FountainOfYouth | not placed on store worlds | alarms and broadcasters only inside use (from the counts of §2 calls per DLL) [I] | STATIC idle, BUSY in use | - |

Offline counts per DLL (calls of §2 registries, whole assembly): BabyDragon 15 alarm calls / 1 listener / 5 all-lot walks;
GalleryShopBase 6 / 0 / 1 world-event subscription / 7 typed queries; GalleryShopDoor 3 alarm calls; WoodFireOven 1 listener;
WishingWell 2 alarm calls / 3 queries / 1 all-lot walk; SaunaClassic 3 alarm calls / 2 broadcasters; TreeOfProsperity,
SlotMachine, BlackjackTable 1 simulator task each.

Lots this frees (offline, upper bound): Dragon Valley 7, Monte Vista 1, Sunlit Tides 1, Lucky Palms 1 as STATIC; Midnight
Hollow 5 as TIMED + READ once M1 and M2 exist. The live census (`world-census-store-1205`) confirms the buckets.

## 6. Script CC and mod objects

The same classifier runs for any loaded assembly; nothing keys on a name. Risks it has to handle:

- **Mods that hold objects in static fields.** Born objects never exist, so no mod holds them; a mod that finds objects later does
  so through `Queries`, which M2 pages in. On re-cloud, M4 finds the static and pins. A mod that stores object *ids* (not
  references) and later resolves them with `Simulator.GetProxy` gets null for an out object [I]; the stable-id layer (docs/370
  §65, `kCloudedStableIds`) reserves the ids, but a proxy lookup by id does not page in today (open D4).
- **Mods that run their own alarms.** A mod alarm on `AlarmManager.Global` whose callback target is a lot object is found by B2
  and the object is TIMED. A mod alarm whose callback is a static method that then walks objects is a reader (READ via M2), not a
  holder. NRaas sources (read only, counts): 61 `AlarmManager.Global.AddAlarm` calls, 47 `EventTracker.AddListener` calls, 40
  `Simulator.AddObject` calls, 204 typed `Queries.GetObjects` calls of which 41 use `GameObject` / `IGameObject`, 9
  `OnWorldLoadFinishedEventHandler` and 3 `OnObjectPlacedInLotEventHandler` subscriptions, 27 object classes of their own.
- **Broad sweeps.** 41 broad NRaas queries walk all objects (cleanup, error trapping). Born EA objects are already invisible to
  them; the classifier does not change that (D2).
- **Mod objects that tick.** A mod object with a simulator task is TASK and pins; the log names the class and assembly so a mod
  author can see why.
- **World-load handlers of mods** run while the born lots are out; their typed queries hit M2 and page in during the load
  (correct, slower load; logged by caller assembly).
- **Interface spoofing.** A mod class that implements an EA interface (`IRoleGiver`, `IMailbox`) gets the EA rule of that
  interface (IDENTITY), which is the intended behaviour of the existing hook table.

## 7. Household exemption

An object is HOUSEHOLD (never clouded, never paged out, nothing parked or caught up) when any of these holds:

- its lot is the active household's home or owned property, a household Sim's job or school lot while the Sim is there or on the
  way (docs/370 §74), or the active household is unknown (unknown scope = household);
- a household, selected or unknown-scope Sim (`IsPlayerSim`) is in its `ActorsUsingMe`, `ReferenceList` or
  `RoutingReferenceList`, carries it, has it in an inventory, or has it as the target or destination of a queued interaction or
  route (destination page-in);
- a B1/B2 alarm or B3 listener tied to it has a household Sim as owner, actor or callback target (wishing-well and sauna buffs,
  dragon owner listeners);
- a household owns it (vehicle, bike rack, crib through `kCloudedOwnables`, pets' objects, the egg's `Owner`).

`[Experimental] HouseholdToo` does not lift any of these: deadline page-ins and query page-ins are exact, catch-up is the existing
random-equal rule for non-household objects only.

## 8. Cost

Per mark pass, built once [I, to be measured by a counter]: the alarm walk (all timers of Global and lot managers), the listener
walk, the `World` delegate walk, the statics scan (memoised per assembly). Per object: about ten dictionary lookups and three list
counts, plus per type once: reflection over fields and declared methods (already cached per type in `CldHooksOf`). Estimate in
the Mono interpreter: 2-5 us per object. A heavy CC lot of 3,000 objects costs 6-15 ms; a 100-lot world with 60,000 objects
0.1-0.3 s for the whole mark, spread one lot per frame like the current mark. The query hook adds one dictionary lookup per typed
query (type id -> out rows count), which matters only on hot query sites (docs/370 §69 hot site: station queries per route).

## 9. Build plan (lanes; superseded by §11.5)

Wall-clock for Claude with agents; game runs listed apart.

| lane | content | depends | model | estimate |
|---|---|---|---|---|
| GC-1 | `CloudedCore.BehaviourOf` pure classifier + buckets + log line; selftest `cloudedcensus` cases and mutants (every bucket, fail-closed paths, household rows) | - | Opus | 45-60 min |
| GC-2 | live fact collector (B1-B9, B12 maps per mark); switch `kCloudedGenericClass` (default off, needs `cloudedborn`); replace the four allowlist sites of §1 behind it; `asm=` in `cloudedhooks` lines | GC-1 | Sonnet | 1-1.5 h |
| GC-3 | M3 lot-local world-event list + M4 statics over every assembly | GC-2 | Sonnet | 30 min |
| GC-4 | M2 type-set rows (native row ext or sidecar) + any-type hook on the four `GetObjects` and four `CountObjects` flavours | GC-2; static RE of the per-lot and radius icall entries first (Opus, 45 min) | Opus + Sonnet | 2-3 h |
| GC-5 | M1 deadline page-in scheduler + period floor switch | GC-2; re-cloud lane for the cloud-again step | Opus | 1.5-2 h |
| GC-6 | M6 offline behaviour scan for S3SA (store DCCache + Mods folder) into `clouded-world-scan.ts` | - | Sonnet | 45 min |
| GC-7 | M5 generic re-cloud capture | re-cloud lane | Opus | 3-4 h (own design doc first) |
| GC-8 | queue: store census with the switch on (11 worlds) + one CC-heavy lot repro (BUSY, TIMED, READ, TASK each forced) | GC-2..GC-5 | Sonnet | 30 min to write; 11 game runs x 25-40 min |

GC-1, GC-6 and the GC-4 RE pass can run in parallel. The first useful build is GC-1 + GC-2 + GC-3: it frees the STATIC store lots
(Dragon Valley, Monte Vista, Sunlit Tides, Lucky Palms) and logs the bucket of every CC object; Midnight Hollow needs GC-4 and
GC-5.

## 10. Decisions (Rodney; all decided 12-05, see §11.4)

- **D1.** Deadline page-in period floor: lots whose idle objects have alarms shorter than N hours stay pinned. Proposed N = 6 h.
- **D2.** Broad queries (`GameObject`, `IGameObject`, `object`) from non-catalogue callers: keep today's behaviour (out objects
  invisible, as for born EA objects) or page in every out row the query covers (exact for mods, a long hitch per call; the
  wishing-well hot-spring list and 41 broad NRaas sweeps would page whole worlds in).
- **D3.** GalleryShop daily sale: deadline page-in every midnight (exact) or one catch-up fire at page-in (random-equal, no daily
  page-in).
- **D4.** `Simulator.GetProxy(id)` for an out object: return null as today, or page in synchronously when the caller is not EA
  (needs a hook on the proxy lookup, not designed here).

## 11. Rule: clouded = away (Rodney 2026-12-05)

Rodney's calls of 12-05 on D2, D3, D4 and the holder kinds, as one rule. It overrides §3 (READ, TIMED), §4 (M1, M2) and §9
where they differ; §11.5 is the lane plan that replaces §9. Ledger: docs/51 §670.

A clouded object counts as gone for now. Nothing new is invented for it: whatever reads it or depends on it gets the answer or
the fallback EA already has for an object that is not there.

### 11.1 Readers, dependants, time, bulk readers

1. **Readers get EA's not-there answer.** A query, count or lookup that would find a clouded object gets what EA returns when
   the object does not exist. No lot is paged in to serve a reader. The one exception is a planned household target (§11.3):
   that lot is held loaded or paged in for the plan, not for the reader. Existing exact reader paths behind their own switches
   (role-giver reader proxy §52, rabbit-hole deferred query §69, rabbit-hole household §74) stay as built.
2. **Dependants take EA's existing missing-object fallback:**
   - a ghost leaves when its urn's lot clouds (the same as a ghost leaving anyway);
   - an NPC whose car sits on a clouded lot gets a newly spawned car (EA's own spawn path); once the NPC is off screen, the NPC
     and that car are removed (§11.2 NPC Sim);
   - opportunities that target a clouded lot are not offered;
   - wishes about clouded objects drop.
3. **Time stands still on a clouded lot.** Its alarms are ended or parked (§11.2 Alarm) and caught up once when the lot comes
   back (random-equal, the tomb-treasure rule; the GalleryShop daily sale is one catch-up fire, D3).
4. **Bulk mod readers (NRaas) miss clouded objects** (D2, as today for born EA objects). When a lot loads back in, their walk
   over its objects is spread over several ticks instead of one hitch.

### 11.2 Holders

| holder | what happens | lane |
|---|---|---|
| Alarm | try to end it cleanly first (EA's own finish or cancel path), then cloud. Every alarm is ended or parked; the lot stays loaded only when the alarm's callback reaches outside the lot and cannot be ended (replaces D1) | GC-9 |
| NPC Sim | cleared safely by the sim-blocked-unload design (cancel, walk off screen when seen, de-instantiate; `UnloadDesim.cs`, docs/370 §42) | existing + GC-12 |
| Household Sim referring to a lot | near lot: hold. Far lot with no plan: forget the lot (drop the reference: the wish drops, the opportunity is not offered). Planned lot: hold, or page in | GC-10 |

"Ended or parked" per alarm, first match wins:

1. callback on the catch-up list (`CxAllowed`, docs/370 §54.2): park + catch-up (built, `kCloudedCatchUp`);
2. callback target is the lot's own object (instance method of an object or component on the lot, or the owner is that object)
   and the callback reaches nothing outside the lot: park. Born: the alarm never exists; re-cloud: it goes with the object's
   `Dispose` (`GameObject.cs:3561-3573`); the page-in's own `OnStartup` re-adds startup alarms; one catch-up fire at page-in
   (random-equal);
3. the alarm belongs to a use in progress (an NPC user's interaction): end it through EA's own interaction cancel (the cancel's
   cleanup removes the alarm), then rule 2;
4. the callback targets an NPC Sim: clear the Sim (sim-blocked-unload), then rule 2;
5. anything else (static callback, a household / selected / unknown-scope Sim, an object on another lot, unreadable target):
   the lot stays loaded, logged `why=alarm reaches outside <callback>`.

This is an approved narrow exception to the household-untouched rule: only far, unplanned lots are forgotten, and only through
EA's own drop paths. `[Experimental] HouseholdToo` plays no part: forgetting is never a realistic-only site.

### 11.3 "Near" and "plan", from the code

Household scope = `Fixes.IsPlayerSim` (household, selected, selectable or unknown scope; `PlayerSims.cs`). Not `HouseholdExempt`:
a forget is a drop, and drops keep `IsPlayerSim` (`PlayerSims.cs` header, docs/271). An unknown active household = every lot
near (hold everything).

**Near** = the mark's existing lot facts, the ones that already keep a lot loaded (`CloudedCensus.cs` `CldFacts`):
- `ActiveLot`: the lot is `LotManager.ActiveLot` or `ActiveLotPending`;
- `HouseholdNear`: the lot's rectangle is within `kCldFarM` = 250 m (`CldNear` / `CldDist`, the Atlas `[PagedLots] FarM`
  default) of any active-household Sim (`hh.AllActors`);
- `CameraNear`: the same 250 m from the camera position;
- the household's home and owned properties (`HouseholdHome`, `HouseholdProperty`) never cloud at all.
Near covers every Sim-level "seen" answer (`FarFromViewers`: camera reach or 80 m of a household Sim, `Fixes.cs`), so no seen
household Sim ever loses a reference.

**Plan** = any of these, for any household-scope Sim; a walk that throws or stops early (`complete=false`) = plan (hold):
- a queued interaction targets an object on the lot, or the lot is the Sim's home (`CldSimRefs`);
- the lot is on the Sim's route: `RcRouteLots` (routing component + queue reach, `CloudedRecloud.cs:421`);
- the lot is reachable from the household's roots (household, Sims, descriptions; depth 6, 60,000 nodes): owned vehicles,
  career and school locations, accepted opportunity targets, carried objects (`RcHouseLots`, `CloudedRecloud.cs`);
- a job or school lot while the Sim works there or is on the way (docs/370 §74, `CloudedRhHouseholdCore`);
- an event on the lot: any `Situation` in `Situation.sAllSituations` whose lot is this lot (`CldScriptRefs`; household and NPC
  events alike, the conservative superset).

Not near and no plan = far and unplanned: the reference is forgotten (GC-10). Near or planned = held; a planned lot that is
already out pages in through the destination page-in (docs/370 §74).

### 11.4 What changes in §3 and §4

| was | now |
|---|---|
| READ bucket: typed query pages the row in (M2) | READ is not a holder. Readers get not-there; the bucket stays a log tag only (`reads=<n>`) |
| M2 any-type query hook | dropped. Planned household targets use the existing destination page-in |
| TIMED: deadline page-in before the earliest alarm (M1) | dropped. TIMED = ended or parked (§11.2); only rule 5 alarms pin |
| D1 period floor (6 h) | replaced by §11.2: end or park every alarm; keep the lot only when the callback reaches outside the lot and cannot be ended |
| D2 broad queries | decided: they keep missing clouded objects; page-in spread over ticks (GC-11) |
| D3 GalleryShop sale | decided: one catch-up fire at page-in |
| D4 `GetProxy(id)` | decided by the rule: null (not there), no page-in |

Until GC-9 is built, the GC-2 build pins every TIMED object whose alarm is not on the catch-up list (fail closed,
`why=alarm park not built`), and a born lot's startup alarms are counted, not caught up.

### 11.5 Lane plan (replaces §9)

| lane | content | depends | model | estimate | state |
|---|---|---|---|---|---|
| GC-1 | `CloudedCore.BehaviourOf` pure classifier + selftest | - | Opus | 45-60 min | building 12-05 |
| GC-2 | live fact collector (B1-B9 maps per mark), `kCloudedGenericClass` (default off) replaces the allowlist sites of §1 | GC-1 | Sonnet | 1-1.5 h | building 12-05 |
| GC-3 | M3 lot-local world-event list + M4 statics over every assembly | GC-2 | Sonnet | 30 min | building 12-05 |
| GC-4 | dropped (M2): readers get not-there | - | - | - | - |
| GC-5 | dropped (M1): replaced by GC-9 | - | - | - | - |
| GC-6 | M6 offline behaviour scan for S3SA into `clouded-world-scan.ts` | - | Sonnet | 45 min | open |
| GC-7 | M5 generic re-cloud capture | re-cloud lane | Opus | 3-4 h (design doc first) | open |
| GC-8 | queue: store census with the switch on (11 worlds) + heavy-CC lot | GC-2..GC-3 | Sonnet | 30 min; 11 runs x 25-40 min | short correctness queue written 12-05 |
| GC-9 | alarm end or park: §11.2 rules 2-5 per alarm at mark and page-out, generic once-on-return catch-up (random-equal) | GC-2, catch-up | Opus | RE 45 min + 2-3 h | new |
| GC-10 | household near/plan check (§11.3) + forget: drop the wish through EA's own removal, opportunity offer check refuses a clouded target lot | GC-2; RE of the wish and opportunity offer paths | Opus | RE 45 min + 2 h | new |
| GC-11 | NRaas tick-spreading: page-in exposes a lot's objects to bulk walks over several ticks | RE of which event or query NRaas walks on lot load | Opus + Sonnet | RE 45 min + 1-1.5 h | new |
| GC-12 | NPC car cleanup: NPC on a clouded lot's car gets EA's spawned car; NPC + car removed once off screen (de-sim stub check) | de-sim stub | Sonnet | 1 h | new |

Game runs apart: GC-8 short queue ~3 jobs x 25-40 min; the full 11-world census after GC-9 and GC-10.
