# 403. Uncloud catch-up items (2026-12-10, `feature/clouded-uncloud-catchup-1210`, `feature/coop-eggs-catchup-1210`, registry doc-403, built, NOT RUN)

Continues docs/370 §54.6 (fishing spots, full replay, built first). Policy change from Rodney 12-10: catch-up targets a REALISTIC end state
cheaply, not vanilla exactness: closed form from the elapsed time, set once at page-in (inside the sliced page-in budget), no per-fire replay,
negative accumulators (melt, dirt, hay decay) advanced only a little (elapsed x rate x damping, capped well below the vanilla maximum, state that
existed at page-out is kept), tests check plausibility (in range), not equality. An item whose state is invisible or corrects itself is skipped.
Fishing spots (docs/370 §54.6) are left as built; a separate design lane reworks them.

## 1. Items

| item | callbacks (read in the Steam 1.67 decompile, [verified]) | decision |
|---|---|---|
| fish tank dirt | `FishTank.OnIncreaseDirtiness` (repeating `AddAlarmRepeating`, `Tuning.kIntervalToIncreaseDirtiness` min, AlwaysPersisted): `Count <= 0` returns; else `Cleanable.DirtyIncFishtank()` once + one more per fish with `kChanceForAdditionalDirtinessIncrease`; each call lowers `mDirtyLevel` by `DirtyIncPerUse` (5) down to -100 | BUILT, switch `kCloudedCatchUpFishTankDirt` (ON in source and tuning). Calls = floor(elapsed periods x 0.5), at most 4 (`CloudedCore.EndFires`, `kEndStateItems`), run once at the first due moment through EA's own callback. From catch-up alone a tank gains at most 4 x (1 + fish extras) x 5 dirt, far below the -100 floor; existing dirt is kept. No deaths (NPC residents feed and clean in vanilla; `OnFilthy/OnHungryFishShouldDie` untouched) |
| hay pile deplete | `HayPile.TryDeplete` (1-minute repeating, armed only after `mLifeTime >= MaxLifeTime`, i.e. after a horse ate it) | SKIPPED: binary (pile or depleted pile, no partial state); a damped advance would be "do nothing". The alarm keeps EA's page-in value. No shipped world holds an armed alarm either (it appears only after eating) |
| sculpture melt | `SculptureComponent.AdvanceMeltStage` / `AdvanceMeltStageInstant` (one-shot, kIceMeltToBlock h; creates the melted heap, destroys the sculpture, `Simulator.Sleep`) | SKIPPED: binary (sculpture or heap), "no fully melted sculpture from catch-up alone" leaves nothing to set. No shipped world has an ice sculpture (made by Sims) |
| shopping pedestal sale | `ShoppingPedestal.OnSaleCallback` (every 14 min, 50 %), `EndSaleCallback` (2 h) | SKIPPED: corrects itself within about two game hours of play (a new roll every 14 min); the GC-9 once-fire (docs/376 §11.7) already leaves a plausible state |
| coop eggs | `ChickenCoopClassic.AddEggs` (daily 05:00, 17:00 too when fed; sets eggs, then counts uncollected batches, chicks at 5) | BUILT 12-10 (§1b), switch `kCloudedCatchUpCoopEggs` (ON): producer closed form, min(5, missed alarms) calls; the repro places a coop (no shipped world has one) |

## 2. Code and tests

`CloudedCore.kEndStateItems` rows `{item, maxCalls, callbacks}`, `EndSteps`, `EndFires`, `kEndDamp` = 0.5; `CatchUpAlarm.Steps`; the catch-up
snapshot marks an end-state alarm `Once` + `Steps` (CloudedCatchUp.cs) so `CatchUpRun` fires it min(periods x 0.5, 4) times at the first due moment and
moves it to vanilla's phase. `CxRun`'s exits are unchanged: the active household's lot and an unknown scope fire nothing, Sim-owned alarms never fire.
Self-test `tools/selftest/cloudedcensus`: item map, steps, fires clamp, a sweep asserting the cap (never past 4 calls and never past the damped
elapsed) over dt 0..5000 h, scheduler cases (100 h away -> 4 calls, 2.2 h -> 2 calls), wiring of the switch (source, tuning, case), mutants (cap, damping, clamp loop).

## 3. Repro and queue

Harness: `catchuppick:fishtankdirt` picks the lowest marked non-household lot whose alarm manager holds a `FishTank.OnIncreaseDirtiness` alarm;
`catchupstate` adds `tanks=<n> dirt=<sum of 0..100>`. Repro `clouded-catchup-fishtankdirt`, queue `clouded-catchup-fishtankdirt-1210`: game 1 control (lot loaded
two days) vs game 2 (born lot paged in); pass = dirt after page-in in 0..(control dirt) and below 60 per tank (damped), `tanks` equal, household untouched, scriptErrorsMax 0.
World: no world census lists `FishTank` objects (the scans list only uncovered classes; `DigitalFishTank` is a different class, apartments in Bridgeport); the repro runs on
Sunset Valley and a `pick lot=none` line means no non-household tank there [inferred, unchecked]: rerun on Bridgeport / Moonlight Falls. Dry-run OK, NOT chained.

## 1b. Coop eggs: producer closed form (2026-12-10, `feature/coop-eggs-catchup-1210`, ledger §786)

Rodney 12-10: build it although no world has a coop. Source: the Store chicken coop (`Sims3.Store.Objects.ChickenCoopClassic`, in Sims3StoreObjects and
again as `StoreObjectsChickenCoopClassic.dll` in the player's Store repack "Store Updates 041-051 v1.4"; OBJD 0x319E4F1D:0:0xF5B5A / 0xF5B5E) [verified].

- First instance of the generic per-family catch-up's "producer" (parallel design lane docs/generic-catchup-1210): `CloudedCore.kProducerItems` rows
  `{item, storage cap, callbacks}`, `ProducerCount(elapsedH, intervalH, cap)` = min(cap, floor(elapsed / interval)), plausible not exact, undamped
  (a producer is a positive accumulator; the §1 damping is for negative ones). `CatchUpAlarm.Producer` picks it in `CatchUpRun`'s once-clamp loop;
  elapsed = dt - first virtual fire + one period, so a coop 52 h away with its alarm 5 h ahead gets 2 calls (an end-state row would damp to 1).
- Coop: cap 5 = `kEggsSkippedCollectionsToGenerateChicks`: an empty coop never hatches chicks from catch-up alone; the calls go through EA's own
  `AddEggs` (rooster sound once, material, `RestartAlarms` -> vanilla's next 05:00). A fed coop's 17:00 alarm is dropped by the first call's
  restart (at most one batch a day counted). Switch `kCloudedCatchUpCoopEggs` (ON, tuning + source); off = the GC-9 once-fire (one batch).
- Household / selected Sim / unknown scope: `CxRun` returns before any fire on the active household lot and with no active household (unknown =
  household); household lots never cloud. Coops there are only counted (6200). No Sim is touched; nothing is written to saves beyond EA's own fields.
- The cap holds per coop, not per alarm: the fire delegate counts producer calls per owner (`prodCalls`), so a fed coop's two alarms or a
  carried twin never pass 5 calls together.
- Counters 6198 batches set, 6199 coops caught up, 6200 coops exempt; log: the `clouded-catchup:` line gains `coops=<n> coop-eggs=<calls>` when the lot
  has a coop (mechanism `ChickenCoopClassic.AddEggs:<n>`).
- Harness: `catchupcoop` places the Store coop on the picked non-household lot (out-of-world create, `FindGoodLocationNearby`, `AddToWorld`, EA's
  `RestartAlarms` to move the alarms to the lot manager); `catchupstate` adds `coops= eggs= chicks=` (eggs = uncollected batches). Coops are matched by
  type name (two assemblies carry the class).
- Tests: `tools/selftest/cloudedcensus` cases (item map, cap 5, ProducerCount table and sweep -10..5000 h, scheduler 52 h -> 2, 1000 h -> 5, 4 h -> 0,
  damped twin -> 1), 9 mutants (cap, clamp, ceiling, bad interval, damping, elapsed, IsProducer, item map, steps), switch wiring needles.
- Repro `clouded-catchup-coopeggs-sv` (copy of `clouded-alarmcarry-sv`): mark, pick, page in, place coop, re-cloud, +2 days, page in; pass =
  `coops=1 eggs=1..5 chicks=0`, catch-up line `coop-eggs=1..5 path=recloud`, scriptErrorsMax 0. Queue `clouded-catchup-coopeggs-1210` (1208v asi / ini /
  agent + `ts3fixes.coop-eggs-1210`), dry-run OK, NOT RUN, NOT CHAINED. Needs the Store coop package in Mods/Packages: `created=none` = setup gap.
- Pre-mortem (what would make the run fail): the re-cloud refuses the lot once the coop is on it (its walking chicken or state machine as an outside
  reference) -> REFUSED at `catchuprecloud`; the coop's alarms come back from the carry and from OnStartup twice (two AddEggs alarms): the cap is per
  coop (`prodCalls` in the fire delegate), so still <= 5 calls and no chicks; the page-in's OnStartup runs `RestartAlarms` before the catch-up snapshot (expected: the snapshot sees one alarm 05:00 ahead).

## 4. Generic object catch-up: census and design (2026-12-10, `docs/generic-catchup-1210`, design only, NOT BUILT; ledger §792)

Rodney 12-10: "if it's a generic plant, we do a generic catch-up"; same for other build/buy and Store items. Rules as §1 (plausible, closed
form, set once at page-in, no replay, not every item; negative states damped; household, selected and unknown scope exits unchanged; no mod
data in saves). This section groups every object class with time-driven state into families, gives each family one closed-form policy, and
matches classes by their alarm callback key, so a new class needs one table row, not new code.

### 4.1 Census method

Source: `docs/data/alarm-callback-census.csv` (docs/346, every `AddAlarm*` site of Sims3GameplayObjects, Sims3GameplaySystems and
Sims3StoreObjects, Steam 1.67) plus a scan of the 61 Store script assemblies decompiled from the player baseline's Store repacks (83
`AddAlarm*` sites; `game-copy/decompiled-cc`, local only). Kept: callbacks whose declaring type descends from `GameObject` (inheritance
scan over all 64 assemblies) and whose owner is not a Sim. Family by callback name rules, hand-checked for every row whose policy is not
`leave`. Result `docs/data/generic-catchup-families.csv`: 376 callback keys (family, key, assembly, registrations, covered today, policy).
EP code ships inside the core assemblies, so the pack of a class is not in the census (OBJD not read); Store = `Sims3StoreObjects` or a
Store S3SA [verified]. Time state outside alarms: none that needs catch-up. Timestamps read lazily against the global clock keep
counting while clouded (`SimClock.ElapsedTime` against a saved `DateAndTime`, e.g. the coop's chick age), and dirt and breakage change
only on use (docs/370 §54.1) [verified].

### 4.2 Families

| family | match | callbacks / classes (Store) | state the callbacks change | covered today | policy |
|---|---|---|---|---|---|
| P plant | base type `Plant` (9 classes: `Plant` + 8 subclasses, all Sims3GameplaySystems) | 3 / 2 (0) | growth stage, fruit, dormancy | all: §54.2 replay, §54.7 240 h window, §54.8 season jump | covered. No Store assembly subclasses `Plant` [verified, 64-assembly scan], so a Store plant is an OBJD on EA's plant classes [inferred, I-792-1] and the base-type walk already matches it |
| R producer | key table | 33 / 24 (6) | eggs, honey, bottles, spawned items, shop stock | 6 (spawner 2, fishing 3, honey, nectar via §54.7) | `steps` (6: coop eggs, cow plant milk, junk pile, treasure pedestal, sunflower sun, tiberium growth), `once` (15: registers, pedestals, lot-local daily rolls = today's GC-9), `leave` (6: global alarms, pets needed, household) |
| D decay | key table | 33 / 27 (4) | spoil, dirt, ageing, expiry | 10 (spoil, trash, shreds, pumpkin, melt, wildflower, fish tank dirt) | `end-steps damped` (6: terrarium dirt, chocolate fountain, ice cream spoil, putrid egg, vomit, crystal plant charge), `never` (5: fish deaths, unfed fish, cow plant starvation), `once` (3: expiry), `leave` (9: Sim-made mess, household value) |
| T process | key table | 26 / 19 (11) | done flag of a started cycle (dryer, dishwasher, clothesline, cauldron, ice cream, deep fryer, chicks, hatch) | 0 (GC-9 once where lot-local) | `finish-once` (15), `leave` (11: recharge, sprinklers, meteor timers) |
| H hazard | key table | 38 / 15 (1) | fire start / spread, cooking loops, meteors, window fire, convict escape | `Fire.*` by `kCloudedCatchUpFireDamp` (§54.7) | `never` (22) |
| C, X, O | none | 243 / 150 (55) | VFX, lights, sound, Sim autonomy, timeouts, contests, active-lot gnomes | n/a | `leave` |

Store items in the census: 61 S3SA [verified scan]; the time-driven ones are coop, cow plant, pet feeding station, fruit and veggie stand,
chocolate fountain, ice cream maker, deep fryer, cauldron, wishing well, baby dragon, tree of prosperity, sunflower.

### 4.3 Chicken coop verdict

- Store item [verified]: class `Sims3.Store.Objects.ChickenCoopClassic` is in `Sims3StoreObjects.dll` (game install) and again in its own
  Store assembly `StoreObjectsChickenCoopClassic` (title `Sims3StoreChickenCoopClassic`), held by `Sims 3 Store Updates 041-051 v1.4.package`
  in the player baseline's `Mods\Packages\Sims 3 Store` (S3SA index scan, read-only). The two copies differ (1,380 vs 1,516 decompiled lines);
  which one the game binds the OBJD to is open [inferred, I-792-2]. A key match by type name + method (as `CxAllowed`) hits both.
- No shipped world places one (docs/403 §1) [inferred]: a coop exists only where a player bought it, so on a clouded lot only through
  re-cloud (page-out of a lot the player built on) or a save's world file.
- Mechanism [verified, decompile]: `AddEggs` on `AddAlarmDay` 5:00 (and 17:00 once fed), AlwaysPersisted. Each fire: no eggs = eggs now;
  eggs already = skipped + 1; at 5 skipped the eggs hatch into chicks (`AddChicks`: VFX, loop sound, a notice only for the active
  household), chicks leave after 48 h (`RemoveChicks`, a one-shot re-made from the saved hatch time). `AddEggs` ends with `RestartAlarms`,
  which removes and re-adds its own alarms. Egg yield and quality are drawn at harvest, not at the fire.
- First producer instance: row `coopeggs`, family R, steps 1, keys `ChickenCoopClassic.AddEggs`. Result: a coop that missed at least
  one 5:00 has eggs waiting; never chicks from catch-up (5 more steps). `RemoveChicks` (a re-clouded coop with chicks) = family T
  `finish-once`: chicks gone when the 48 h passed. The exotic egg's `OnEggGoesPutrid` = family D, damped, 1 step.

### 4.4 Design

**Table.** `CloudedCore.kFamilyRows` replaces `kEndStateItems` (same shape plus two columns): `{item, family, policy, steps, damp,
keys...}`. Policies, all through EA's own callback, at the single page-in moment, after `CxFireDamp` and inside CxRun's household /
unknown-scope exits:

| policy | calls at page-in (n = whole periods missed: `(dt - next) / period + 1`, one-shot n = 1) | then |
|---|---|---|
| `steps` (R) | `min(steps, n)`; the callback's own storage limit still applies (as honey) | alarm moved to vanilla's phase (`UpdateAlarmTime`), skipped when the callback re-made its alarm (handle gone) |
| `end-steps damped` (D) | `min(steps, floor(n x damp))`, damp 0.5, steps 1..4 (= today's `EndFires`) | as above |
| `finish-once` (T) | 1 if the one-shot was due, else 0 | none (one-shot) |
| `once` | today's GC-9 `ApOnce` (lot-local, not reach-out) | as today |
| `never` (D deaths, H) | 0 | alarm keeps the time EA set at page-in (counts from now); `ApOnce` must not fire it either |
| `leave` / no row | today's path unchanged (GC-9 once if lot-local and not reach-out, else nothing) | as today |

Closed forms per family: producer = `min(cap, floor(elapsed / interval))` with cap = steps to a visible, non-extreme state (coop 1);
decay = damped elapsed fraction, capped below EA's end; process = done if its finish was due; plants and the §54.7 window items unchanged.

**Matching.** Key = declaring type `Name` + `.` + method name, walking base types (`CxAllowed`), so subclasses, the two Store copies and a mod
subclass that does not rename the method all match. Alarm callbacks are `AlarmTimerCallback` (no arguments), so the signature cannot
discriminate; the key is the match. EA's interfaces do not span a family [verified, 64-assembly scan]: `ISpoilable` (PreparedFood,
ServingContainer: already covered), `IHarvestable` (2 classes), `IProducesFood` (Fridge, FutureFoodSynthesizer: no alarm), so a base-type rule
is used only for `Plant`. Unmatched classes (CC, later Store items, mods) keep today's path: nothing new runs for them.

**Never list (finding).** Today GC-9 once-fires any lot-local alarm whose callback does not reach out (docs/376 §11.7), and §54.7 accepts
"a fish death advances one step". `FishTank.OnHungryFishShouldDie` / `OnFilthyFishShouldDie`, `FishBowlBase.KillFish`, `CowPlant.OnStarvationAlarm`
can therefore run once on a page-in when their alarm is due [inferred, I-792-3: depends on `ApReach` for these bodies]. Rodney's negative rule
(never a death from catch-up) needs them in `never`, checked before `ApOnce`.

**Cost.** One pass over the lot's timer snapshot (as today); per alarm at most `steps` calls (<= 4, coop 1), `finish-once` 1, `never` 0;
the per-lot cap 2000 stays shared. Bound: O(alarms on the lot), independent of dt. No reflection beyond today's timer read; the key
lookup is a string compare on a table of ~40 rows (a dictionary if a live line shows it in a frame).

**Logging and counters.** The catch-up line gains `fam=R:a/D:b/T:c never=d once=e` (calls per family, never-skips). Counters at build time
(reserve with ts3-agent-merge): calls per family (R, D, T), never-skips, unmatched lot-local alarms seen. Harness: `catchuppick:<item>` /
`catchupstate` per item as docs/403 §3 (`coop=eggs|chicks|none`).

**Household and saves.** CxRun's exits come first (active household lot and unknown scope fire nothing; Sim-owned alarms never fire); a
household lot never clouds. The state lands in EA's own fields, saved as vanilla saves them; nothing of ours is saved.

### 4.5 Pre-mortem

1. A callback re-makes its own alarm (`AddEggs` -> `RestartAlarms`): the stale handle's move must be a no-op, and the steps loop must not
   pick up the new alarm as a second due fire [verified body; check in the unit case].
2. Side effects at page-in: VFX and sound start on a lot being revealed (rooster call, hatch VFX). Cosmetic; run before the reveal (inside
   the sliced finish step, as today).
3. A callback that notifies or pays the active household (registers, `AddChicks` notice): exits and `ApReach` keep them out; registers stay
   `once`/`leave`.
4. Global RNG draws (random-equal, §63.1): accepted.
5. Steps that cross a threshold EA treats as an event (5 skipped eggs -> chicks): caps sit below such thresholds unless the event is wanted.
6. A death or destruction reached through a non-listed callback: `never` list plus the per-lot `lost=` assert (< 26) from §54.7.
7. A class whose `OnStartup` did not run on page-in has no alarm: nothing to catch up (as I-660-75); counted `unmatched`.
8. Mods that replace a class with a different method name: unmatched, today's path.
9. Two Store copies of one class with different tuning: the key matches both; tuning is read by EA's callback, so it follows whichever binds.
10. Re-cloud t0: catch-up from the page-out clock (§54.3), so no double catch-up across page-out / page-in pairs.
11. Process `finish-once` on a cycle whose Sim was de-simmed: the machine ends done (dishes clean, clothes dry), plausible; a cooking loop is `never` (fire risk).
12. Cost growth if a mod adds many alarms on one lot: the 2000 cap per lot stays.

### 4.6 Lanes (one family per lane; design only, nothing built)

| lane | scope | est. |
|---|---|---|
| G0 table | `kFamilyRows` (folds `kEndStateItems`), policy switch in CxRun, `never` before `ApOnce`, log fields, counters, self-test (`cloudedcensus`: table shape, every CSV row with a non-`leave` policy has a row, never-list cases, mutants) | ~1-2 h |
| G1 producers R | coop eggs first (`coopeggs`), then cow plant milk, junk pile, treasure pedestal, sunflower, tiberium: read each callback, set steps; repro: coop on a re-clouded lot (needs a buy step in game 1) | ~2-3 h + 1 game run |
| G2 decay D | terrarium dirt (as fish tank), chocolate fountain, ice cream spoil, putrid egg, vomit, crystal plant; never list (fish deaths, cow plant starvation) | ~2 h + 1 game run |
| G3 processes T | finish-once rows (dryer, dishwasher, clothesline, microwave, cauldron, wishing well, ice cream, deep fryer, chicks, baby dragon hatch, gnome age-up) | ~1-2 h + 1 game run |
| G4 census tool | script that rebuilds the families CSV from the census CSV + Store scan and fails on a callback without a family (keeps new Store items visible) | ~1 h |

Order: G0, then G1 (coop) and G2 in parallel, then G3; G4 any time. Hazards stay with `kCloudedCatchUpFireDamp` (§54.7) plus G0's never list.

### 4.7 G0 built (2026-12-10, `feature/generic-catchup-g0-1210` off `feature/catchup-cost-1210` 716d13a85 + this design; NOT RUN; ledger §793)

Classification, log and counters only; **G0 applies nothing to the game.**

- `GenericCatchUpCore.cs` (pure, self-test `tools/selftest/genericcatchup`): `kRows` = the 97 rows of
  `docs/data/generic-catchup-families.csv` whose policy is not `leave` (families P/R/D/T/H, policy names with spaces as dashes), in
  family order P R D T H. The self-test fails when the CSV and the table differ in either direction. `Classify(chain, exempt)` takes an
  object's type names, most derived first. The rules, in order:
  1. A household, selected or unknown-scope object is `never-hh`.
  2. Otherwise a `never` row anywhere on the chain (CSV `never`, 27 rows, plus the seed `kNeverSeed` = FishTank, FishBowlBase,
     CowPlant for I-792-3) gives `never`.
  3. Otherwise the most derived type with a row names the family (one type with rows in two families: P before R before D before T
     before H; the coop is R, the ice cream maker is D).
  4. Otherwise the object is `none`.
  `Policy(key)`, `Missed(dt, next, period)` and `Calls(policy, missed, steps, damp)` are the closed forms of §4.4 for G1-G3. They are
  tested, but nothing in the game calls them yet.
- `GenericCatchUp.cs`: `GcClassify(lot, id, objs, dt)` runs at the top of `CxRun`, which is the first slice of the existing catch-up
  run (page-in and re-cloud, after the §54.10 ordering). It runs before CxRun's exits, so an unknown-scope or household page-in still
  logs a line, with every object `never-hh`. It reuses the `GetObjects` array the run already reads (no new pass). It writes one line
  per run: `clouded-generic: lot=0x… fam P=a R=b D=c T=d H=e never=f never-hh=g none=h applied=0 dt=…h [unknown-scope|household]
  [threw=n]`. The family of each type is cached per `Type`. `GcApply(kind, o, dt)` is the per-family hook and returns 0 in G0.
- Household: `lotExempt` = no active household, or the lot is the active household's. Objects held by a Sim (parent chain) use
  `IsPlayerSim`, not `HouseholdExempt`: HouseholdToo never lifts catch-up, because the later families include damped and finish-once
  ends. An object that throws while it is classified counts as `never-hh`.
- Switch `kCloudedGenericCatchUp` is ON in the source and in the tuning XML (it only logs). It works only under `kCloudedCatchUp`.
  Counters 6232-6241 (`fixes-6232`).
- Build `ts3fixes.package.generic-catchup-g0-1210`. Queue `clouded-generic-g0-1210` (SV, BP and IP sweeps; needs the family line,
  `P>=1` once per world, no `applied=[1-9]`, no `threw=`; dry-run 81/81 ok, 0 warn, NOT RUN, NOT CHAINED).

**Pre-mortem (G0).**
1. The line floods the log on a sweep: one line per page-in, as `clouded-catchup:`. `CbDiag` splits long lines.
2. A type name collides with an unrelated CC class (for example a mod class called `Fire`): it is mislabelled in the log only. G1-G3 match
   by key (type + method), as `CxAllowed` does.
3. Page-in cost: a type-chain walk once per new type, then one dictionary hit per object. `GetObjects` now also runs on the
   `dt<=0` and scope exits, which is one array read per page-in.
4. `IsPlayerSim` on a Sim parent that is being destroyed: it is inside the per-object try, so the object counts as `never-hh`.
5. `never` before `ApOnce` IS in G0 (main decision 12-10): a `never` owner (fish tank, fish bowl, cow plant and the other CSV never rows) skips the GC-9 once-fire and keeps its state as EA set it (plausible, not exact; vanilla never once-fires, so it also holds under household scope). `GcOnceSkip` counts it in 6241 and the catch-up line gains `never-skip=N`. Self-test: never skips, non-never fires, never-hh skips, 2 mutants. Queue: `applied=[1-9]` stays forbidden (skips are not applied calls); `never-skip=` is allowed.
6. A household lot never clouds, so `never-hh` should appear only when the scope is unknown or the active household moved onto a
   clouded lot. A `never-hh` count on a sweep is a finding to read, not a FAIL.

**Static review (G0).**
- Hook order: `GcClassify` comes before the `dt<=0` exit and both scope exits. The self-test pins this.
- Sim thread only: `CxRun` is reached from `CbFinish` and `RcFinish`.
- Nothing writes game state: no alarm, field or save change.
- Per-object exceptions are caught.
- `sGcKind` grows with the number of distinct object types, which is bounded.
- The counter slots are inside `kCounterSlots` 7000.

### 4.8 G1-G3 built (2026-12-12, `feature/generic-catchup-1212` off `merge/integration-1212` bd5323e43; NOT RUN; ledger §846)

Each family is a set of rows in the existing replay tables (`CloudedCore.kProducerItems` for R, `kEndStateItems` for D and T), so the
calls go through EA's own callback inside `CxRun`'s replay: after the household / unknown-scope exits and `CxFireDamp`, with the
per-lot cap, the slicing and the once-clamp loop as they are. `CloudedCore.GenericFamily(item)` names the family of a row,
`CxItemOn` asks `GcFamilyOn(family)` for its switch. Off = `CxAllowed` returns null for the row = today's GC-9 once-fire path
(and `GcOnceSkip` for `never` owners), unchanged. `GcApply` (G0 hook) stays 0: it runs in `GcClassify`, before the exits.
Calls per family: counters 9330 R, 9331 D, 9332 T (`fixes-9330`); each call is also in the `mechanisms=` list of the
`clouded-catchup:` line under its callback key. Coop eggs (§1b) and fish tank dirt (§1) keep their own switches and rows.

| family | switch (default) | rows (item, cap, key) [verified bodies, Steam 1.67 decompile] | left out [verified] |
|---|---|---|---|
| R producers (G1) | `kCloudedGenericProducers` (off) | `junkpile` 4 `JunkPile.RollForFillUp` (daily 33% refill of an empty pile; a full pile ignores rolls); `sunflower` 3 `PvZSunFlower.SpawnSun` (a sun every 5 h, each sun self-destructs after 19 h); `tiberium` 1 `Tiberium.TryGrowth` (one-shot small -> large) | `CowPlant.OnMilkAlarm`: the milk-gone expiry, not a producer, and its owner is `never` (I-792-3); `TreasurePedestal.SpawnObjectCallback`: on `AlarmManager.Global`, never in a lot's snapshot |
| D decay (G2) | `kCloudedGenericDecay` (off) | `terrariumdirt` 4 `MinorPetTerrarium.OnIncreaseDirtiness` (repeating, damped half the periods as the fish tank); one-shots, 1 call when due: `chocolatespoil` `ChocolateFountain.OnSpoiled`, `icecreamspoil` `IceCreamMaker.IncSpoiledCallback` (re-arms itself; reads the first lot actor's traits, changes no Sim), `vomitstink` `VomitPile.BecomeExtraDisgustingAlarmCallback` (VFX), `crystalcharge` `CrystalPlant.ReduceChargeCallback` (charge step, clamped at 0) | `ChickenCoopClassic.OnEggGoesPutrid`: replaces the egg and, in a Sim's inventory, gives that Sim Nauseous and a notice |
| T processes (G3) | `kCloudedGenericProcesses` (off) | one-shots, 1 call when the finish was due: `clothesline` `Clothesline.ClothesAreDryCallback`, `dishwasher` `Dishwasher.DishwasherFinishedCallback`, `clothespile` `ClothingPileDry.OnAgeUp` (one age step; putrid is the last, never removed), `coopchicks` `ChickenCoopClassic.RemoveChicks` (chicks gone, skip count reset) | `Dryer.DryerFinishedCallback` (one-shot task on a state machine that a page-in may not have); `Microwave.MicrowaveDoneCooking_TimerCallback` and `DeepFryerVegas.CookingProcessFinished` (cooking, the fryer arms `FireStart`); `MagicGnome.AgeUpGnome` (the elder step destroys the gnome); `IceCreamMaker.IceCreamMadeCallback` (queues interactions on lot Sims); `MagicCauldronRegency.PotionCallback`, `WishingWell.PotionCallback` (act on the affected Sim); `BabyDragon.*` (owner Sim, yielding state machine) |

Policy notes. A one-shot row fires at most once (`CatchUpStep` loops extra steps only for repeating alarms), so steps 1 on a
one-shot equals `finish-once`. A row's owner that G0 classifies `never` cannot match: no row type is on the never list.
Household: CxRun's exits come first; no row's body touches a Sim except `IceCreamMaker.IncSpoiledCallback`, which reads the first
lot actor's traits [verified]. No row writes our data to a save.

**Pre-mortem (G1-G3).**
1. A row's callback throws on a paged-in object whose VFX field is null (`Clothesline` stops `mDripFX`): caught in the fire
   delegate (`Threw`), the alarm is removed as Simulate does; no script error. The run line shows `threw=`.
2. Sunflower suns: up to 3 calls x (1 or 2) suns placed by `PlaceAtGoodLocation` at page-in; each is a new object on a lot being
   revealed. Cap 3 bounds it.
3. Tiberium growth destroys the small crystal (FadeOut destroy) mid-replay: the next snapshot drops its alarms (`Proxy == null`).
4. A family switch on with `kCloudedCatchUp` off does nothing (CxRun is not reached).
5. Counters 9330-9332 count calls, also the capped-out ones are not counted (the producer cap returns before the count).

**Queue.** `clouded-generic-g13-1212` (correctness, SV sweep, all three family switches on by tuning override): pass = the
`clouded-catchup:` line on every page-in, `scriptErrorsMax: 0`, household untouched (the sweep's household check), no `threw=`.
Dry-run only, NOT RUN, NOT CHAINED. Families fire only where such objects sit on a clouded lot, so 9330-9332 may stay 0 on SV:
a zero is "not reached", not a FAIL; a forced repro needs a placement op per item (not built).

## 5. Clouding gaps A2, B1, B2: test ops and repros (2026-12-19, `test/clouding-gaps-lenovo-1219`, built, NOT RUN)

Scope: harness-only ops and repros that prove existing OFF switches (kCloudedTimeStatue, kCloudedHolidayLights, kCloudedProtestPage, kUnloadDesimFarBlock/Wake, kFarSimOccult, generic catch-up families, HomesAtLoad, record skip). No new behaviour switch and no game path change: every added C# entry point (`gapa2-*` in CloudedGapsA2.cs, `catchupplace:<item>` in CloudedCatchUpCoop.cs, `farnpc-visit` / `farview` in FarTake.cs, agent `pick_lot` and the `household:N` Sim form) is reached only by a harness `cloudedborn` / reflect call. Lane notes: docs/handoff/clouding-gaps-a2-1219.md, -b-1219.md, -b2-1219.md, -lenovo-1219.md.

Household: `CpPlace` refuses a household lot; `farnpc-visit` moves only Sims passing `UhEligible` (`UdPlayer` excluded, `FxDescScope == Other`, so unknown scope never moves) and `TownieUnseen` [verified, read in FarTake.cs]; `pick_lot` is read-only.

Pre-mortem (how this fails in game):
- A repro passes hollow: a precondition is missing (no lit NPC home, no occult NPC, no community lot) and the step reads PASS. Guard: every such step has a `hollow` text, the waits are sim-clock progress polls, not `sameMaxS` (which drops the hollow text).
- A regex matches the wrong owner line: the gapa2 ops answer `gapa2: ...`, only the DiagLine has `cloudedborn: ` [verified, CloudedGapsA2.cs]; the generic-producers cap check accepts only the exact caps.
- `gapb2-recordskip` false FAIL when the keep gate owns the create site: accepts `record skip` or `born keep objects`; `SKIP` still fails.
- Test op mutates a household Sim or lot: blocked by the predicates above.
- Old queues run against the rewritten repros: the 7 old queues are archived (docs/data/queue-archive-2026-12-19.md).

Static review: done per lane by Duet (PR #3 hollow reviews, A2 @da1a58236a, B1 @787ce91bf) and Redemptor (B2); `TimePortal.TrySpawnTimePortal` is `public static void` with no parameters and `ImprovedProtestSituation.Create` reaches the hooked `StartImprovedProtest.Run` through EA's alarm [verified, read in the decompiled game scripts, see the A2 handoff]. Open, not fixed: producer cap one-shot alarm (CloudedCatchUpCoop.cs `CpPlace`), see the Lenovo handoff point 1.

## gapa2-timestatue-1220 (2026-12-20, bugfix/gapa2-timestatue-1220, harness only, no code change)
Rerun2 verdict for `clouded-gapa2-statue-ol`: hollow repro plus verify timing race (verify read raced the EA build), NOT our bug. Fix: all verify/build reads poll `verify` until `differs 0`; trip 2 forces a born statue lot (recloud lot 0x5DE50055482D9E50, test-only `reflect_set Ts3Fixes.Fixes.sCtsBorn = null`, forced `build`, log_match `pass served=[1-9]`, hollow if recloud refused or born-lots=0); 6 regexCases. Queue `tools/harness/queues/clouding-gap-a2-timestatue-1220.json`; handoff `docs/handoff/gapa2-timestatue-1220.md`.

## gapa2-protest-lights4-1220 (2026-12-20, bugfix/gapa2-protest-lights4-1220)
Rerun3 verdicts: `gapa2-holidaylights` FAIL was a harness bug (log_match drops the `ts3fixes: ` prefix, the until regex required it: now optional, 3 sites + regexCases); `gapa2-protestpage` HOLLOW because the protest lot pin was missing. The pin commits 0744d6d06..f6dad52fb lived only on the never-merged gapa2-rerun-1219 lane (not a merge drop); ported (`sGa2Pin`, ops `gapa2-pin:`/`gapa2-unpin`, `CbBackedOff`/fill scan `Ga2Held`, unpin at protest start). Build `ts3fixes.package.gapa2-protest-lights4-1220-ea169` sha256 fbc3555e949b. Queue `tools/harness/queues/clouding-gap-a2-rerun4-1220.json` (new logRequire: unpin line); handoff `docs/handoff/gapa2-protest-lights4-1220.md`.

## L1 switched-off test: end reads and build set (2026-12-31, `test/clouding-off-1231`, built, NOT RUN)

Test plan lane L1: `kCloudedGenericProducers`, `kCloudedGenericProcesses`, `kCloudedGenericDecay` (all stay default OFF; the queue's repro sets them and reads them back). Queue `clouding-off-l1-1231-ea`, set `clouding-off-l1-1231-ea169`.

Test-only additions, reached only by a harness step: `catchuppage-repick`, `catchupalarms:<item>`, `catchupend:dishwasher|terrariumdirt`, and `catchupalarms:junkpile` counting the alarm EA arms itself.

### Static review (diff 8958879b72..head)

- `CloudedCatchUp.cs`: the pick test moved unchanged into `CxPickOk`; `catchuppage` behaves as before. `catchuppage-repick` picks again only when the earlier pick is no longer clouded.
- `CloudedCatchUpCoop.cs`: `catchupalarms` and `catchupend` only read and log. No switch, default or save-data path changed. Native and agent sources unchanged.
- Compiles against the EA 1.69 reference assemblies with no error; pair mark `ts3n-pair=2` in both `ts3native.asi` and `Ts3Fixes.dll`.

### Pre-mortem

- A required object cannot be bought or placed, or no lizard fits the terrarium: the repro reports hollow, not PASS.
- The end reads pass even with the switch off, because an alarm EA fires by itself also clears the dishwasher: the `mechanisms=` logRequire lines carry the switch evidence.
- `catchupplace` arms the dishwasher and terrarium alarms by hand: a PASS does not prove EA's own alarm is carried, nor the exact caps.
- The dishwasher handle or the pet does not survive the re-cloud: FAIL at the end read.
