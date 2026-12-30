# 402. Frozen-lot mod guard: keep other mods from changing a lot while it pages out

Date: 2026-12-10. Status: M, G1, G2 built (sec. 9), selftests green, NOT RUN in game; both packages registered in builds.json (default sha db9ed82fb3d1..., -g 259cc61a625c...), both queues dry-run ok (stale kCloudedHouseboats logForbid dropped: houseboats default ON in the fold); M default ON (log only), G1 / G2 default OFF until M counts pass the sec. 9.1 threshold. Ledger §771, §784. Builds on docs/399 (frozen page-out, S1-S6, `kCloudedFrozenPageOut`).
Ask (Rodney, 12-10): our clouding sits under other mods, runs before they change a lot, stops them changing a lot while it pages
out (or cancels the change and resets the object), so page-outs get faster.

Sources: decompiled Steam 1.67 (`game-copy/decompiled`), our `mods/ts3fixes/src` on `merge/clouded-cost-1208s` @8c8a90297, the
NRaas source clone `game-copy/nraas-src` (read and cite only, docs/24 §8), docs/399, docs/68.

## 0. Verdict

- **Layering holds** for every EA method we body-swap: a script mod calls EA methods, so it runs our swapped body first,
  whatever the method's visibility (NRaas calls EA-private methods such as `GlobalFunctions.CreateObjectInternal` through its
  publicized references, `NRaas/Helpers/ObjectCreation.cs:16`, `NRaasStoryProgression/.../Helpers/BuyProductList.cs:112`)
  [verified, source]. Mods do not body-swap EA methods themselves [inferred: no Harmony-style patcher in the TS3 mod scene, none in the NRaas source]; a mod that *replaces* a whole EA feature with
  its own code skips our hook on that feature only (docs/68: StoryProgression's own move-in picker) [verified, doc].
- **Most of the coverage already exists** (§1): NPC inserts / runs on lot objects refused, lot alarms held, Global alarms of lot
  objects held, spawns gated, NPC routes go around, arrivals flush, Edit Town marks. Missing: **object placement into / out of the
  frozen lot** (position writes, slot parenting, inventory take-out), **destroy in D**, and **move-in / move-out, lot type, bulldoze
  of the frozen lot** (hooked today, but they mark or page in, they do not cancel the freeze).
- **No "refuse a create"**: a refused `Simulator.CreateObject` (InvalidObjectGuid) makes EA's own wrapper throw
  (`GlobalFunctions.GetInitializedScriptObject`, `GlobalFunctions.cs:345-349`, NRE "unable to get proxy") and StoryProgression's
  buyer reads `obj.GetType()` on the null (`BuyProductList.cs:124`) [verified]. Creates are mostly out of world anyway
  (`CreateObjectOutOfWorld`, `GlobalFunctions.cs:144-161`); the lot mutation is the later placement, so the guard sits there.
- **No generic "mutate, then reset"** (§3.2).
- **The policy does not need to know who calls** (§2): the freeze already treats every non-household writer the same (EA's own NPC
  work is refused too). Caller attribution is only for the log that measures the gain, sampled and capped.
- **Gain on the dirty share is small on paper** (§7): a lot goes dirty mostly from changes during its live life, before the freeze.
  The guard protects a window of seconds (cap 30 s). Its real gain is fewer freeze cancels / census-moved retries and no D-phase
  end-check FAILs. The lever for "more clean lots" is a different one: page lots out sooner after the household leaves (§7.2).

## 1. Layering and coverage: entry points a mod uses to change a lot

"Ours" = an existing ts3fixes body swap or native hook. F / W / D = docs/399 §2 states (freezing / native write / dropping).

| # | Entry point (EA) | Mod use (NRaas count, `grep` over the source tree) | Covered today on a frozen lot | Gap |
|---|---|---|---|---|
| E1 | `Simulator.CreateObject` (3-arg), `Objects.Clone` (`SimIFace`) | 14 `CreateObject*` in `NRaas/`, 2 SP, 3 Overwatch, 3 ErrorTrap | createdetect `CdHooks` (`CloudedCreate.cs:52-77`) records + creator stack; spawngate class B destroys after place (`CloudedSpawnGate.cs:282-330`) [verified] | none for the guard: create is not placement (§0) |
| E2 | Placement: `ScriptCore.Objects.SetPosition` / `SetTransform` (instance methods over private icalls, `ScriptCore/ScriptCore/Objects.cs:90-112`); every `GameObject.SetPosition` overload ends there (`GameObject.cs:4126-4148`) | SP 1, NRaas 1 direct; most via EA interactions | no | **yes**: object moved into the lot, or a census object moved out |
| E3 | Slot parenting: `GameObject.ParentToSlot` (`GameObject.cs:5182-5243`), `UnParent` (`:5387`) | indirect | no | **yes** (parent is a census object) |
| E4 | `GameObject.AddToWorld` / `RemoveFromWorld` (`GameObject.cs:4254-4300`) | indirect (inventory take-out with `addToScene`) | no | yes, folded into E2 (a placed object's position write) |
| E5 | `GameObject.Destroy` (`GameObject.cs:4350`) | 28 NRaas, 16 Overwatch, 9 ErrorTrap, 9 SP | swapped by `DeadRefsPerLot` (`DeadRefsPerLot.cs:38`); destroy ring "Game" records -> S4 end-check FAIL in D (docs/399 §5); in F after the census: census-moved refusal (retry) [verified, doc + source] | **D**: a destroy of a not-yet-dropped census object is a FAIL today and the stored lot still holds the object |
| E6 | `Inventory.TryToAdd` / `TryToMove` / `TryToRemove` (`Inventory.cs:305-674`) on a lot object's inventory | 7 / 21 / - in `NRaas/`, 11 `TryToMove` SP, 5 Overwatch | no | **yes** for lot-object inventories (fridge, chests); Sim and family inventories are not lot state |
| E7 | Routing onto the lot | SP / Overwatch push Sims | `HpClouded \|\| RcFrozen` route-around for NPCs, arrival `CloudedArrive.cs:62` flushes [verified] | none |
| E8 | Interactions on lot objects: `InteractionQueue.InsertInteraction` (every `Add*` path, `InteractionQueue.cs:251-430`), `InteractionInstance.RunInteractionWithoutCleanup` | SP / Overwatch pushes | `VnQueue.InsertHook` / `VnInst.RunHook` -> `FpoGate`: NPC refused, household-scope cancels F (`CloudedVenues.cs:160-161, 216, 226`) [verified] | `InteractionQueue.cs:1561` inserts into `mInteractionList` without `InsertInteraction` [verified]; the run hook still catches it at run |
| E9 | Alarms: lot `AlarmManager` (Hook A), Global alarms whose owner is a census object | SP 56 `AddAlarm`, Overwatch 7 | lot manager skipped, Global owned timers held (`FarHold.cs:55-65`, `FpoGlobalHold`) [verified] | owner-less Global alarms (SP scenarios, Overwatch cleanups) still run; their effects land on E2-E6 / E10 |
| E10 | `Lot.MoveIn` / `MoveOut` | SP 2, NRaas 3 | `CbLotHook` pages in a clouded lot first (`CloudedBorn.cs:2484-2497`) [verified]; does nothing for a frozen, not yet clouded lot | **yes**: needs the freeze cancel |
| E11 | `EditTownModel.ChangeLotType`, `BinCommon.BulldozeLot`, Edit Town place / move | NRaas 3 `LotType` writes | S6 hooks mark dirty only (`CloudedFrozenPageOut.cs:91-94`) [verified] | **yes**: mark, no cancel; a direct `Lot.LotType` setter write is not hooked |
| E12 | Build/Buy | player only | active lot is never frozen: `FarLotExempt` returns true for `LotManager.ActiveLot` (`FarHold.cs:95`) [verified] | none |
| E13 | Object reset (`SetObjectToReset`, `GameObject.cs:3962`) | Overwatch 5, ErrorTrap 4, NRaas 9 | no | in-object state only, the census does not see it; accepted (§4) |
| E14 | Reflection field writes, direct icalls through reflection, native creates | ErrorTrap / Overwatch 1 `GetField` each | no | uncatchable (§4) |

Native asi hooks (createdetect native count `CdVector`, the destroy ring, `OutWrite`) sit under all of these: they see the effect,
not the caller [verified, docs/399 §5, `CloudedCreate.cs:113-130`].

## 2. Telling a mod from EA, and why the policy does not need it

- **Policy without attribution.** Every entry point in §5 acts the same for EA and mods: the freeze is the only fact read. A
  household / selected / unknown-scope actor never meets a refusal (§5 row rule). That keeps the hot path at one static read.
- **Attribution for the measurement only** (§7.1), taken on a hit (a call that targets the frozen lot), at most 8 per freeze:
  - Interaction: `ii.GetType().Assembly` (O(1), Type -> bool cache) [inferred cost ~0.1 µs].
  - Alarm: the callback's `Method.DeclaringType.Assembly` read when the guard fires inside an alarm (the alarm being run is known
    to Hook A for the lot manager only; Global alarms need a "current alarm" read: open question O3).
  - Anything else: a bounded walk of single frames `new StackFrame(k, false)` for k = 2..12, stop at the first frame whose assembly
    is not EA (`mscorlib`, `System*`, `ScriptCore`, `SimIFace`, `Sims3GameplaySystems`, `Sims3GameplayObjects`,
    `Sims3StoreObjects`, `Sims3Metadata`, `UI`) and not ours. EA's mscorlib builds a full `StackTrace` as O(depth²) frame visits
    (docs/594, [verified, EA mscorlib]); single frames are O(k) each, so the bounded walk is about 12 x 12 / 2 = ~70 frame visits.
    [inferred cost, not measured] ~20-100 µs per walk in Mono 2.x, x 8 per freeze = under 1 ms per page-out.
  - Caveat [verified, source]: NRaas replaces EA interactions with its own types (e.g. Overwatch `GetMailEx`), so "a mod frame on
    the stack" means "a mod took part", not "a mod started it". The log word is `mod` for any non-EA frame, `ea` otherwise.
- **Cost outside the window**: one static read `sFpoId != 0` per call on E2 / E3 / E5 / E6 / E10 / E11 (~1 ns). Inside the
  window, before attribution: the object id against the census set (`Dictionary`, ~50 ns) and, for a position write, the point
  against the frozen lot's corners cached at `FpoBegin` (~20 ns) [inferred].

## 3. Policies

### 3.1 The four options per entry

| Option | Safe when | Cost |
|---|---|---|
| (a) refuse with EA's normal failure return | the caller already handles that return (EA's own pattern) | none; the change never happens |
| (b) defer: queue and replay after page-in, or apply to the stored lot | the call can run later on the paged-in object with the same meaning | a replay list per lot, replayed at page-in; the paged-in object is a new script instance, so a mod's object reference is stale |
| (c) cancel the freeze (`FpoFCancel`) and retry later | in F (fully reversible, docs/399 §7) | the page-out work done so far; the lot pages out at the next pass |
| (d) cancel the mod's interaction / alarm | the existing NPC refusal is this (E8) | the mod sees a refused insert |

### 3.2 "Mutate, then reset the object" is rejected as a general policy

- EA's reset is not neutral: it resets every Sim that uses or references the object, and for some kinds it changes saved state
  (CowPlant comes back alive) [verified, docs/399 §0 and §3.1].
- A destroy cannot be undone: `GameObject.Destroy` removes the object from inventories (`RemoveByForce`), unparents it and destroys
  its slotted children (`GameObject.cs:4350-4375`) [verified]. A snapshot cannot bring back a script instance that callers dropped.
- The mod's own bookkeeping goes out of step with a reverted world: StoryProgression counts and records what it bought / moved
  (`BuyProductList.cs` stats) [verified, source]; a rollback leaves its records pointing at a change that did not happen.
- Narrow cases where it is safe:
  1. EA one-shot spawns (spawngate class B): destroyed after placement, already shipped (`CloudedSpawnGate.cs:295-330`, docs/370 §105).
  2. A plain transform of a census object that is not a Sim, has no user, no slotted children and no parent: putting the old
     transform back with `Objects.SetTransform` is exact for the lot. It is still not recommended: (c) / D-flush gives the mod
     the result it asked for, the rollback does not.

## 4. Uncatchable cases and the fallback

- Reflection field writes (ErrorTrap / Overwatch use `GetField` for repairs) [verified, source counts], icalls reached through
  reflection, native creates (no script create), `SetObjectToReset` state changes, a direct `Lot.LotType` setter write.
- Fallback, all existing: the census taken in F sees adds, moves and removes; a census that moved while F waited refuses the op
  (retry); the S4 end check (`FpoEnd`, `CloudedFrozenPageOut.cs:229`) reports `FAIL frozen-check missing / extra / game-destroyed`;
  a lot whose census differs from the born baseline takes `path=dirty` (docs/399 §8, S5) [verified, source + doc]. In-object state
  changes (reset, field writes) are invisible to the census: the lot can take `path=clean` with them lost at page-in. This is the
  docs/399 §8.1 limit ("the census cannot see in-object state"); it exists today and the guard does not change it.

## 5. Recommended policy per entry point

Row rule for every entry: the guard runs only when `sFpoId != 0` and the target (object, point or lot) is the frozen lot. An
actor that `IsPlayerSim` (household, selected, unknown scope) is never refused: F -> (c), D -> D-flush (below). "D-flush" =
today's `RcSliceFlushLot` (finish the drop in one step), then a sync page-in (`CbFirst`, the docs/384 reader pattern), then the
vanilla call on the live lot.

| Entry | F (freezing) | W | D (dropping) |
|---|---|---|---|
| E1 create | vanilla (no lot yet) | vanilla | vanilla |
| E2/E4 position write into the lot, or a census object out of it | (c), then vanilla | one step, cannot interleave | D-flush, then vanilla (a census object moved out in D would otherwise be in the stored lot **and** live: a twin at page-in) |
| E3 parent to / unparent from a census object | (c), then vanilla | - | D-flush, then vanilla |
| E5 destroy of a census object | before the census: vanilla (the census sees it); after: (c), then vanilla (today's census-moved refusal, made explicit) | - | vanilla destroy + (b) tombstone: the id goes on the lot's replay list and is destroyed right after the next page-in; the end check counts it as `guard-destroyed`, not FAIL. Needs stable ids (`kCloudedStableIds`): O1 |
| E6 lot-object inventory add / move / remove | (c), then vanilla | - | D-flush, then vanilla. Not (a): a mod that ignores `false` leaves an out-of-world orphan [inferred] |
| E7 route | existing route-around | existing | existing flush on arrival |
| E8 interaction insert / run, NPC | (a)/(d) existing refusal | existing | existing refusal |
| E9 lot / owned Global alarms | existing hold | existing | existing hold |
| E10 `Lot.MoveIn` / `MoveOut` | (c), then vanilla (add `FpoFCancel` in `CbLotHook`) | - | D-flush, then vanilla (the existing `CbFirst` then pages it in) |
| E11 lot type, bulldoze, Edit Town on the lot | (c) + the existing dirty mark | - | D-flush + mark |
| E12 Build/Buy | never frozen | - | - |
| E13/E14 | end check + census (§4) | | |

No new refusal is added: the only refusal stays the existing NPC insert / run one (EA-normal `false` from `InsertInteraction`).

Hooks to add: `ScriptCore.Objects.SetPosition` and `SetTransform` (callvirt through `IObjects`, so callers cannot inline them;
the static `SimIFace.Objects.SetPosition` wrapper is small enough that Mono may inline it, so it is **not** the hook site
[inferred]), `GameObject.ParentToSlot(IGameObject, uint, ref TransformParentingReturnCode)` (the overload the others reach: O2),
`UnParent()`, the three `Inventory` methods; plus a guard call in the existing `DeadRefsPerLot` `Destroy` swap, `CbLotHook`
MoveIn / MoveOut and the S6 `FpoEt*` hooks (one swap per method, docs/68 chain rule).

## 6. Household, selected and unknown-scope lots

[verified, source] A lot is never frozen when `FarLotExempt(lot)` is true (`FpoBegin`, `CloudedFrozenPageOut.cs:181-182`), and
the freeze is cancelled before every F step when it turns true (`FpoFCancelWhy`, `:333`). `FarLotExempt` (`FarHold.cs:90-104`)
is true for: no lot, a destroyed lot, the world lot, no active household, the active lot, the household home, a lot where the
selected Sim is or there is no selected Sim, a lot with any household actor, a lot with any `IsPlayerSim` Sim, and any exception.
So the guard never runs on such a lot. The row rule (§5) adds the actor check for calls that come from a household-scope Sim
standing elsewhere (e.g. a household Sim's interaction targeting an object on the NPC lot): those cancel the freeze, as E8 does
today.

## 7. Mod compatibility risk

| Mod | What it does to a lot | Under the guard | Risk |
|---|---|---|---|
| NRaas StoryProgression | buys objects (create + inventory / place), moves households in / out, pushes Sims, scenario alarms (owner-less Global) | creates untouched; placement and move-in cancel the freeze or D-flush; pushed NPC interactions on the lot refused (existing) | low: no new null / false returns. A refused push is EA-normal; SP retries in its next scenario [inferred] |
| NRaas Overwatch | hourly / load cleanups destroy objects (jigs, vehicles, inventories), `StuckCheck` resets Sims, object resets | destroys in F cancel, in D tombstone; resets not seen (§4) | medium: a cleanup destroy in D relies on O1 |
| NRaas ErrorTrap | dereference repairs (field writes, destroys) mostly at load / on exception | load time is before any freeze; field writes uncatchable | low |
| Big story mods (memory story-mod-farsim-compat: census on Tumblr / Nexus / MTS / GitHub) | same EA entry points | same as SP | to be checked per mod at its compat row |

Detection: counters per entry and option (`guard: cancel|flush|tombstone|refuse entry=E# by=mod|ea|hh`), ScriptError xml files
and ErrorTrap logs that name a guarded method, and the existing triage-diff known-cause file (docs/378) for a `frozen-check`
FAIL that follows a guard line.

### 7.1 Expected gain and how to measure it

Today's rule: clean = no household mark **and** census equals the born baseline (docs/399 §8.1, S5). A mod change makes a lot
dirty only through the census. So the gain from the guard is the share of census differences that happen **inside** the freeze
window. On paper [inferred]: the window is seconds (cap 30 s) against a live life of minutes to hours, so well under 5 % of
mod-caused dirty lots. What the guard does gain: fewer F cancels and census-moved retries (each wastes the F work, 1-2 s of sliced
sim time) and no D-phase end-check FAILs (today a FAIL; after the guard, a flush or a tombstone).

Log to measure before any build (cheap, read-only, needs only createdetect and the destroy ring):

- `recloud: frozen path=dirty lot=0x.. why=mark|census mark=arrive|run|build|edittown census-add=N(mod=a,ea=b,unknown=c) census-gone=N census-moved=N`
  where `census-add` attribution reads the creator key createdetect already stores (`CdCreator`, `CloudedCreate.cs:92-104`).
- `recloud: frozen cancel lot=0x.. why=census-moved` already exists as the refusal; count it per world.
- One counter pair: page-outs with `why=census` whose added ids are all mod-created; page-outs cancelled by a census move.

### 7.2 The lever for "more clean lots"

A mod change during the live life is real state; the guard must not undo it. Fewer dirty lots come from a shorter live life:
re-cloud an NPC lot soon after the last household-scope Sim leaves (the census then has less time to drift). That is a
scheduling change in the recloud picker, not a guard, and it is measured by the same `why=census` line.

## 8. Build effort (agent wall-clock) and open questions

| Step | Effort |
|---|---|
| M: measurement line + counters (§7.1), no behaviour change | ~1 h build, one world run |
| G1: E2 / E3 / E6 hooks with F (c) and D-flush, E10 / E11 cancel | ~2-3 h incl. selftest wiring pins + mutants |
| G2: E5 tombstone + end-check class `guard-destroyed` | ~2 h, after O1 |
| Runs | one clouded world run per step; G1 needs a harness op that moves / destroys a lot object from a fake mod assembly |

Recommended order: M first; build G1 / G2 only if the counts show cancels or D FAILs worth it (docs/399 S1-S6 are NOT RUN yet).

- O1. Stable ids across page-out / page-in for the tombstone (E5 in D): does `kCloudedStableIds` keep the `ObjectGuid` of a
  paged object? If not, the tombstone needs a census key (class + position), as the §31 twin rule.
- O2. Which `ParentToSlot` overload every caller ends in (and whether `Slots.AttachToSlot` is reached without it).
- O3. Reading the Global alarm being run, for attribution only.
- O4. Whether Sims moved by native route follow reach `Objects.SetPosition` (expected no; then E2 sees only teleports / placements).

## 9. Build (2026-12-10, branch `feature/mod-guard-1210`, built + selftests, NOT RUN; ledger §784, counters 6178-6189 `fixes-6178`)

Files: `mods/ts3fixes/src/ModGuardCore.cs` (pure: phase, action table, creator / walk attribution, census diff, lines),
`mods/ts3fixes/src/ModGuard.cs` (game side), call sites in `CloudedRecloud.cs`, `CloudedFrozenPageOut.cs`, `CloudedCreate.cs`,
`CloudedBorn.cs`, `DeadRefsPerLot.cs`, `Fixes.cs`. Selftest `tools/selftest/modguard/run.ts [--mutate] [--coverage]`: core 100 %
statement coverage, 51/51 mutants caught (23 core, 28 wiring), queue regexes checked against the lines the code writes.

| Step | Switch (Tunable, `tools/setup/build-fixes.ts`) | Default | What it does |
|---|---|---|---|
| M | `kCloudedModGuardLog` | **ON** (log only) | `recloud: frozen dirty-why lot= why=none\|mark\|census\|both mark=arrive\|run\|build\|- base=0\|1 census-add=N(mod=a,ea=b,unknown=c) census-gone=N frozen-moved=N` once per frozen page-out at the path decision. Creators come from createdetect's `CdSaw` (no extra stack walk; ids created while no born lot existed count `unknown`). `build` covers Build/Buy and Edit Town (one counter, 34). |
| G1 | `kCloudedModGuardG1` | OFF | Hooks (patched only when ON): `ScriptCore.Objects.SetPosition` / `SetTransform` (E2), `GameObject.ParentToSlot(IGameObject, uint, ref TransformParentingReturnCode)` and `(IGameObject, uint, float, bool)` (E3, O2: the two terminal overloads, both call `Slots.AttachToSlot` [verified, source]), `UnParent()` (E3), `Inventory.TryToAdd(IGameObject, bool)` / `TryToMove` / `RemoveInternal(5 args)` (E6, dispose removals left to E5), guard calls in `CbLotHook` MoveIn / MoveOut (E10) and the S6 lot type / bulldoze hooks (E11). F -> `FpoFCancel(why=guard-E#)`; D -> `RcSliceFlushLot` + `CbFirst` (sync page-in; inside a native event the flush defers and no page-in runs here, docs/405), then the vanilla call on the live lot. |
| G2 | `kCloudedModGuardG2` | OFF | `DrPlDestroyHook` (E5): F -> cancel; D -> vanilla destroy + memory-only tombstone, destroyed again right after the next page-in (`MgTombPageIn`, after `CiPageIn`); `FpoForgive` counts it guard-destroyed (6188), not `FAIL frozen-check`. |

Counters: 6178 dirty-why lines, 6179 marked, 6180 census changed, 6181 census equal (would-be clean), 6182 every add mod-made,
6183 mod-made adds, 6184 F cancels, 6185 D-flushes, 6186 tombstones placed, 6187 tombstones destroyed after page-in, 6188 end-check
ids forgiven, 6189 guarded calls left vanilla (own write, W, switch off). Guard line (first 64 a session):
`recloud: guard act=cancel|flush|tombstone entry=E# by=mod|ea|hh|unknown|unsampled phase=F|D lot=0x..`; `by` = `hh` when the current
task's Sim `IsPlayerSim`, else a bounded single-frame walk (frames 3-14, 8 walks a freeze).

Household, selected, unknown scope: the lot is never frozen (sec. 6). The actor is the Sim of `Simulator.CurrentTask`; `IsPlayerSim`
(household / selected / unknown scope) never takes a tombstone, it gets the D-flush, so its result is vanilla on the live lot. A
non-Sim task (alarm, script object) counts as no Sim actor [inferred: such a task has no household scope]. Nobody is refused (no new
refusal, sec. 5). Sims are never E2 / E3 targets (their arrival has its own hooks); Sim inventories are not lot state. Our own writes
are never guarded: the F steps (`sFpoRunning`) and the drop slices (`sMgOwn`, set in `RcSliceTick`). Nothing goes into a save.

Answers to the open questions: **O1** ids are stable over page-out / page-in (`kCloudedStableIds`: ids come back through EA's stream
create, `CiCompare` checks them at every page-in [verified, source `CloudedIdentity.cs`]), so the tombstone and the re-read of a stale
instance work by `ObjectGuid`. **O2** above. **O3** not built (the walk covers alarms too). **O4** open (Sims excluded from E2).
Correction to sec. 5 [verified, source `RcSliceTick`]: the drop destroys census objects by id wherever they stand, so a census object
moved out in D is not a twin; it would come back at its old place at page-in. The D-flush keeps the move (flush, page-in, then the
by-id `SetPosition` hits the paged-in object). Instance-based entries (E3, E5, E6) re-read the caller's object by id after the flush
and call the public EA method on the paged-in one (`MgLive`).

Harness op (test code only): `recloud-guard:<move|destroy>:<F|D>[:<lot>|*]` re-clouds the lot and, between two F steps (F) or before
the first drop slice (D), moves one plain lot object 1 cm or destroys it, as an outside writer would (never a Sim).

### 9.1 Threshold: when G1 / G2 go ON (read from M)

From one M world run (queue `clouded-modguard-m-1210`, then the 1208v world sweeps with M on):

- **G1 ON** when census-moved refusals (`frozen-moved` summed, or counter 6139) are at least 1 per 20 frozen page-outs (5 %), or any
  `frozen cancel ... why=census-moved` repeats on the same lot 3 times (a lot that never pages out).
- **G2 ON** when any `FAIL frozen-check ... game-destroyed` from D shows up in a world run (each one is a FAIL today) and the
  `clouded-modguard-g-1210` ops job is green.
- Neither: both stay OFF; the `why=none` share (6181 / 6178) sizes the sec. 7.2 lever (page out sooner) instead.

### 9.2 Queues (dry-run green, NOT started)

- `tools/harness/queues/clouded-modguard-m-1210.json` (M measurement, SV Central Park + Bridgeport frozen re-cloud, package
  `ts3fixes.package.mod-guard-1210`): the dirty-why line required, everything the S4 jobs check still holds. No mod-heavy lot set
  exists yet: add an NRaas StoryProgression arm when a mod-heavy save is set up.
- `tools/harness/queues/clouded-modguard-g-1210.json` (G1 + G2 correctness, package `ts3fixes.package.mod-guard-1210-g`): S4 SV job
  with the hooks patched + the ops job (repro `clouded-modguard-ops`: move in F -> cancel, move in D -> flush, destroy in F -> cancel,
  destroy in D -> tombstone + `tombstone ids=1 destroyed=1`); `guard act=tombstone ... by=hh` forbidden; `scriptErrorsMax: 0`.

### 9.3 Pre-mortem (how this fails in the first run)

1. **Hook cost while frozen**: every `SetPosition` / `SetTransform` in the world pays `RcObj` + `GetLotAtPoint` during a freeze
   (seconds, cap 30 s). Expected small [inferred]; the ops job and the SV job show it in `max-slice-ms` and hitch numbers. Off: zero
   (not patched).
2. **Re-entrancy**: a D-flush runs inside an EA call (e.g. inside `ParentToSlot` of a mod's interaction). The flush and sync page-in
   are the docs/384 reader pattern, but this is a new call site; inside native events `NevDefers` keeps the flush deferred and skips
   the page-in, so the vanilla call then still sees the half-dropped lot (end check may flag it). Watch for `threw` and FAIL lines.
3. **Stale instance after D-flush**: if `CbFirst` does not page in synchronously (backoff, sliced page-in queue), `MgLive` finds no
   paged-in twin and the vanilla call runs on the destroyed instance: the change is lost (no crash expected; EA calls on a destroyed
   object mostly no-op) [inferred].
4. **Tombstone and save**: tombstones are memory only. A save pages re-clouded lots in first (`SavePageIn`), so they apply before
   the write; a crash or quit between the destroy and the page-in loses the tombstone and the object comes back (same as vanilla
   page-out today).
5. **Attribution is approximate**: `mod` = a non-EA frame took part, not who started it (sec. 2 caveat); creators of objects made
   while no born lot existed are `unknown`.
6. **`Inventory.RemoveInternal` is private**: matched by name + 5 argument types; a missing match logs `tuned: cloudedmodguard on: <hook> MISSING`
   (forbidden in the G queue).

## 10. rc1219 lane A2: own Dispose cascade, unit-out unresolved tokens (2026-12-17, branch `bugfix/rc1219-recloud-census`)

**OL (Loel's Lounge, census differs 502/527)** [verified in code; the run itself inferred]: `Plant.Dispose` during our own frozen drop queues
`Seed.Destroy()` / `soil.Destroy()`; the script tick runs them after `RcSliceTick` left `sMgOwn`, lot still in drop phase, so the guard saw
own=false, by=ea, `caller=?` and wrote an E5 tombstone. `MgTombPageIn` then destroyed the live seed again after the first page-in; an
invalid-data plant is destroyed with its soil and fruit. Fix `ModGuardCore.OwnCascade` (counter 9578): an id the drop noted as a kid
(`sFpoOwn`) destroyed under an owner's Dispose gets no tombstone. Same switches (ON). 67/67 mutants. Which of `ValidateDataDrivenObjects` /
`Plant.ImportContent` fires at the second page-in is [inferred]. france 976/1067 is the same first class (Ingredient) [inferred, no log].

**IP unresolved=280|448** (6 lots, ref 3A7A0055411FA3A0, build clouding-1216-steam167 job ip-clouded-sweep-1215) [verified in the job log]:
the `unresolved-kinds` lines say `object:448` / `object:280` and every named id is census-named by the same houseboat unit lot
`0x3A7A005540D45ED0` (`out-lot=`), which was re-clouded out (page-written, `unit=4`) and stayed out while the other six lots paged in. It is
not a Sim and not a houseboat that moved: it is a unit lot of the sweep whose own seed ran while the six lots were already out. Cause [verified
in code]: `RcSeed` removes a paged lot's own objects from the shared by-ref map `sRcTokObject` (the drop's outside check must not count them), so
an earlier lot's token for those ids has no live object (the unit is out) and no by-ref entry: null, counted, page-in FAIL. Whether the six lots
refer to those objects or only hold the seed's one-token-per-outside-object record is [inferred] (the seed writes a token for every outside object).
Fix: the seed moves the entry to `sRcTokPruned` (not seen by the outside check); `RcResolve` order live, by-ref, pruned (`RecloudCore.TokenSource`),
the map goes with the others. A page-in against a unit that is out thus resolves to the page-out instance, as the by-ref map does for a lot that is in.
Selftest: 4 cases + 3 core mutants + 3 wiring pins (recloud run.ts 187/187, 41 wiring). Pre-mortem: the pruned instance is destroyed when read (same
as by-ref); a lot that really references a unit object keeps a dead reference until that unit pages in [inferred, pre-existing design]; the maps
stay until idle (`TokensIdle`). Queues `rc1219-A-ol`, `-france`, `-ipref`: one clouded sweep job each (page in, re-cloud, page in per lot; no
repro does two reclouds per lot, the 1215 failure needed one), FAIL on census differs, `unresolved-kinds` in the log (logForbid) or unresolved>0.

## 11. gapb2-rerun4 (2026-12-20, branch `bugfix/gapb2-rerun4-1220`): own Dispose cascade on E3/E6/E10/E11

**gapb2-generic-decay HOLLOW** (EA 1.69, Crystal Springs `0x0908001D21C2C960`, job clouding-gap-b2-rerun3-1220) [verified in the log]: 9 of 9
re-clouds ended `recloud: frozen cancel ... step=drop ... why=guard-E3` after `recloud: guard act=flush entry=E3 by=ea phase=D`; every flush comes
in the tick after the first `SoilAutoPlantApple` destroy of the drop (fruit=13, stages Mature:4,Harvest:4). `step=drop ms=1462-2197` is the
wall time from re-cloud start to the cancel (4 ticks, `max-slice-ms` 5.4-7.2), not a hitch. Cause [inferred, deterministic order]: the same
own-cascade as sec. 10, on the parenting entries: the harvest plant's Dispose (queued by our drop, runs after `sMgOwn`) unparents its noted
kids, E3 sees own=false and D-flushes, the lot pages back in. Fix: `MgObjects` skips the guard when either object is a noted kid (`sFpoOwn`)
with an owner's Dispose on the stack (`ModGuardCore.OwnCascade`, counter 9579). Same switch (G1, ON). A remaining E3/E6 hit now logs
`recloud: guard obj entry=E<n> a=<type> b=<type> noted=<ab> caller=<frame>` (max 64 lines) so the next run names the caller; if noted=00 the
cascade guess is wrong and the line says who it is.
