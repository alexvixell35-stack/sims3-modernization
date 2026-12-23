# 793. Buffs EA holds paused for an inventory item: `inventorybuffsweep`

2026-12-11, branch `post/inventorybuffsweep-1211` off upstream/main (built on `fix/invbuff-1211`). Decompiled code (ilspycmd)
+ one player report. `inventorybuffsweep` ON in the v0.3.5 RC, `inventorybuffsweephh` ON since 2026-12-15; forced repro `invbuff1211` PASSED in game (§6). Ledger §958. Counters 9400-9407 (`kCounterSlots` 9420).

## 1. Report

Player log 2026-12-11 (v0.3.4, issue 2): the TiberiumNausea moodlet stayed for days after the cut Tiberium had left the
Sim's inventory. The save was a World Adventures trip. The logs have no buff or inventory lines, so which path lost the
event is not known (inferred: one of the three in §2).

## 2. EA's code [verified, decompiled]

- `Tiberium.OnStartup` hooks `ItemComp.OnAddToInventoryEvent` / `OnRemoveFromInventoryEvent` (it also runs after a load).
  Add: cut Tiberium (`CutName != null`) into a Sim's inventory, the first one -> `AddElementPaused(TiberiumNausea,
  FromTiberiumInInventory)`. TiberiumNausea has DelayTimer 480 and TimeoutLength 120 sim-min, so this is a pending
  delayed add (`BuffManager.mDelayedBuffs`, `TimeoutPaused` true) that comes up paused 8 hours later.
  Remove: when `!inventory.ContainsType(typeof(Tiberium), 1)`: no live buff -> `RemoveElement(TiberiumNausea)` (drops
  the pending add), else `UnpauseBuff(TiberiumNausea)` (the 120-minute timeout runs). EA never removes it outright.
- The buff ends only through that handler. The handler does not run when:
  1. `Inventory.RemoveDeadItems` (post-load fix-up) drops entries of dead objects straight from the stacks: no
     `UpdateBuffCounters`, no `TriggerOnRemoveFromInventoryEvent`.
  2. The inventory's owner is not a Sim at the time of the remove (`inventory.Owner is Sim` fails).
  3. Travel: buffs (paused flag included, `BuffInstance` persists `mTimeoutPaused`) and inventories are exported and
     imported separately.
  4. (new, same code) The last CUT Tiberium leaves while an uncut one is still in the inventory: `ContainsType(Tiberium)`
     counts the uncut one, so the buff is never unpaused.
- Nothing re-checks later: no load or hourly test. One missed event means the moodlet stays for good, also in the save.

Siblings (rule `tools/static/inventory-paused-buff.astgrep.yml`, run over all of `game-copy/decompiled`: 7 sites, all
covered; `mods/` has no hit):

| Row | Buff | Added at | Released by EA | Item that holds it |
|---|---|---|---|---|
| TiberiumNausea | `TiberiumNausea`, origin `FromTiberiumInInventory` | Tiberium.OnAddToIventory, 2-arg `AddElementPaused` | `RemoveElement` (pending) / `UnpauseBuff` (live) | cut `Tiberium` |
| DryingUp | `DryingUp`, origin `FromFlameFruit` (mature mermaid) | Inventory.UpdateBuffCounters +1, no id | `UnpauseBuff(guid, id, true)`: no ref count, so `TogglePause` | `FlameFruit` |
| CozyFire | `CozyFire`, origin `FromFlameFruit`, source id = fruit, inventory true | UpdateBuffCounters +1 | `RemoveElement(guid, id, true)` | `FlameFruit` with that id |
| Disgusted/TrashPile | `Disgusted`, `FromTrashPile`, source id, inventory true | UpdateBuffCounters (TrashPile's ItemComponent buffs) | `UnpauseBuff(guid, id, true)` | `TrashPile` with that id |
| Disgusted/food | `Disgusted`, `FromDisgustingFood`, source id, inventory true | UpdateBuffCounters (ServingContainerItemComponent, PreparedFood spoiling in the inventory) | `UnpauseBuff(guid, id, true)` | spoiled `ISpoilable` with that id |
| Eggstatic | store guid 0x9A7E...576 (`ChickenCoopClassic.kGuidEggstatic`), Origin.None | GoldenEgg add event | `RemoveElement(guid)` when no GoldenEgg is left | `ChickenCoopClassic.GoldenEgg` |
| HereComesTheSun | store guid ...548 (`PvZSunFlower.kGuidHereComesSun`), Origin.None | PvZSun add event (also the sunflower's broadcaster) | `RemoveElement(guid)` when no PvZSun is left | `PvZSunFlower.PvZSun`, or a sunflower near |

The ref-counted rows (CozyFire, Disgusted) stay paused as long as one stale inventory source is in the buff's
`mBuffCountList`; travel gives imported objects new ids, so an old id can outlive its item.

## 2b. Wider sweep: any state set on an inventory add and undone only by the remove (2026-12-11)

Four more rules, run over all of `game-copy/decompiled` (ast-grep, `--no-ignore vcs --no-ignore parent`) and `mods/`:

- `tools/static/inventory-held-state-add.astgrep.yml` (shape A): Sim state set from an inventory-add, pick-up, carry or
  hold path: plain and paused buffs, traits, motive / decay / skill modifiers, walk styles, solo interactions,
  conversation topics, alarms, broadcasters, VFX, situations, listeners, map tags; plus every field assigned in an add
  handler (`held-flag-set-on-add`). Decompiled: 67 hits (8 calls, 0 broadcasters, 59 fields); `mods/`: 1 (a method named
  `OwNoticeHold`, not an inventory path).
- `tools/static/inventory-held-state-undo.astgrep.yml` (shape B): the matching undo inside a remove / put-down / drop
  handler. Decompiled: 18; `mods/`: 9 (our own cleanup methods named `Drop*` / `*Unparent*`, not inventory paths).
- `tools/static/inventory-containstype-release.astgrep.yml` (shape C): a remove handler that decides with
  `ContainsType(typeof(T))`, and a remove override that undoes Sim state only when `!bFromDispose`. Decompiled: 5 + 1.
- `tools/static/inventory-silent-drop.astgrep.yml` (shape D): where `Inventory` drops a stack entry without
  `RemoveInternal` (no `UpdateBuffCounters(-1)`, no remove event). Decompiled: 6; only `RemoveDeadItems` drops live
  entries silently (dead objects and, on every load, any `AttractionGift`, which has no add handler state). The others
  (`DestroyItems`, `ValidateInventory`, `AddInternal`'s NPC purge) destroy the object, whose `Dispose` fires the event.

Every hit was read (decompiled). Carried in hands (`CarrySystem`) and travel: no Sim state is set on pick-up / put-down
outside an interaction (postures and walk styles are undone by the interaction's own cleanup), and travel strips no
item from the inventory; both matter only through the rows already in the table (the sweep looks in the hands, and
per-source rows survive new object ids).

| Site (decompiled) | State | Reachable | Player-visible | Saved | Covered / why not |
|---|---|---|---|---|---|
| `Tiberium.OnAddToIventory` | TiberiumNausea, paused | yes (§2) | moodlet | yes | row TiberiumNausea |
| `Inventory.UpdateBuffCounters` | DryingUp, CozyFire, Disgusted (TrashPile, food) | yes | moodlet | yes | rows DryingUp, CozyFire, Disgusted/* |
| `ChickenCoopClassic.GoldenEgg`, `PvZSunFlower.PvZSun` add events | Eggstatic, HereComesTheSun, paused | yes (store) | moodlet | yes | rows Eggstatic, HereComesTheSun |
| `WishingWell.LuckyCoin.OnAddToInventoryEvent` (store) | Seeing Aces (`kGuidSeeingAcesStore` ...518), plain `AddElement`, RUNNING; only `OnRemoveFromInventoryEvent` removes it (no coin left) | yes: the well's wealth wish gives the coin (`GiveLuckyCoin`); same missed paths as Tiberium (`RemoveDeadItems`, travel) | moodlet | yes (buffs persist) | **new row SeeingAces** (`kModeHeldRemove`): EA's `RemoveElement(guid)` when no coin is carried, live (paused or not) or pending. Only the coin uses that guid (no other writer in the decompiled code), so no other origin can be hit. Its timeout is in store tuning we do not have; with a finite one EA would end it anyway, so the row only matters when it does not |
| `SketchBook.OnAddToInventory` | conversation topic "SketchBook" (`ActiveTopic.AddToSim`); the remove override undoes it only when `!bFromDispose` and no sketchbook is left | yes, also without a missed event: destroying a sketchbook inside the inventory (dispose path) skips the undo | no: the sketchbook socials test the inventory for an `ISketchBook` (`SocialTest` / `SocialCallback`), so a stale topic offers nothing | yes (`SocialComponent` persists its topics) | not covered: no visible effect; EA's `RemoveTopicFromSim` would be safe, a lead if a topic ever shows |
| `MapToTheStars` add / remove | celebrity map tags (`MapTagManager.mCelebrityMapTags`), cleared on remove | only through `RemoveDeadItems` (load fix-up, before any tag exists); `Dispose` also clears them | yes (map view) | no (`[Persistable(false)]`) | not covered: not reachable as a lasting state |
| `Megaphone.LocalOnAddToInventoryEvent` | solo interaction `MegaphoneInteractionProxy` added, never removed (by EA either) | yes | no: its tests require `ContainsType(IMegaphone)` | not checked | not covered: gated, not a stuck state |
| `Camera` / `PhoneSmart` add / remove -> `OpportunityManager.CameraAdded/RemovedFromInventory` | opportunity callback on the camera's own inventory | only for a dead camera | no | no (delegate) | not covered: the object holding it is gone |
| `Camera`, `PhoneSmart`, `HoloDisc`, `ArcadeClawMachine`, `SeedSpawnerRarity` | skill added (`SkillManager.AddElement`) | yes | yes | yes | not the shape: a learned skill is meant to stay |
| `UniqueObject`, `SleepingBag`, `RelicItemComponent`, key fragments, fairy dust, festival tickets, loot, candy, soda | claim / ownership, relic stats, `EventTracker.SendEvent` | yes | yes | yes | not the shape: permanent by design (ownership, collections, wish / opportunity progress) |
| `VoodooDoll` remove | queued interactions of the owner and bound Sim removed | yes | briefly | no (queues) | not covered: not saved, a reset clears it |
| `Cane`, `Jetpack`, `Backpack`, `Hoverboard` | `Using*` flag on the object | - | - | - | not the shape: cleared on add and on remove |
| `HauntedGnome`, `GenericPerformanceObject`, `MagicGnomeElvis`, `SculptureWithEffects`, `FairyGold`, Life / Vampire fruit, kelp, potions, salt lick, `Widget`, `TimePortal` | object alarm / broadcaster / music / VFX that runs while the object is OUT of an inventory | missed remove only for a dead object | - | - | not the shape (object state, inverse direction) |
| `CollectionHelperItemComponent` | HUD search type of the selected Sim | yes | HUD highlight | no | not covered: UI state, reset on reselect / load |
| `MinorPet` / `Terrarium` / fish item components | `CatHuntingComponent.IsUnconscious` of the item | - | - | - | not the shape (object state) |
| `VomitPile` clean-up, `AncientCoinPile` | Disgusted from cleaning (timed); an alarm that removes the coin itself | - | - | - | not the shape (matched by method name) |
| `ItemComponent.AddInteractionsToCommodityInteractionMap` | the inventory's own commodity map | - | no | no (new map each load) | not covered |

ContainsType (shape C): Tiberium (the add test is narrower than the type: covered by the row's cut-only predicate, §2
case 4); GoldenEgg, LuckyCoin, PvZSun and SketchBook test the same type they add for, so no mismatch there.

## 3. Fix `inventorybuffsweep` / `inventorybuffsweephh`

`InvBuffSweep.cs` (rules in `InvBuffSweepCore.cs`). No swap. When `inventorybuffsweep` is on at load (`ApplyTuned`), each
world load starts one NeverPersisted alarm: first pass one sim-minute after the load, then hourly. Off at load: no alarm.

Each pass, for each instantiated Sim (`LotManager.Actors`) and each table row:
- What the Sim carries: its inventory, one level of inventories inside those items, and the objects in its hands.
- Whole-buff rows (Tiberium, DryingUp, Eggstatic, HereComesTheSun): the buff must be live and paused (or, for the
  Tiberium and store rows, a pending delayed add of the row's origin), and of the row's origin (store rows: any). With
  no item of the row's type carried (and, for the sun, no PvZ sunflower within 15 m), the pass makes EA's call:
  `UnpauseBuff(guid)` (live) or `RemoveElement(guid)` (pending; store rows always). DryingUp's pending add is left, as EA
  leaves it; it is handled once it is live.
- Per-source rows (CozyFire, Disgusted): each source with `InInventory` and the row's origin whose object is not carried
  is released with EA's call (`RemoveElement(guid, id, true)` / `UnpauseBuff(guid, id, true)`), unless an item of the
  row's type is carried under an id that is not among the buff's sources (it may hold the same source after travel).
  EA's own code then re-adds the buff from the remaining sources.
- Held-running row (Seeing Aces, §2b): EA adds it running, so the buff counts whether its timeout is paused or not; with
  no `WishingWell.LuckyCoin` carried the pass calls `RemoveElement(guid)` (live or pending), as the coin's remove handler
  does.
- Both switches are ON since v0.3.5 (2026-12-15). Scope: `inventorybuffsweep` acts on NPCs; household and selected Sims (`IsPlayerSim`) only with `inventorybuffsweephh`,
  which does nothing without the base. The player-reported case is a household Sim: it needs both.

Counters: [9400] unpaused, [9401] dropped (pending add dropped, buff or source removed), [9402] kept (item still
there), [9403] out of scope (household Sim, hh off), [9404] errors, [9405] passes, [9406] log lines (50 a session),
[9407] removed a live running buff held by an item (Seeing Aces; its pending add counts in 9401). 9408-9419 spare. Log `inventorybuffsweep: ...` (no names).

## 4. Pre-mortem

- **A buff whose source is still there is released.** Every row needs the item truly absent from everything the Sim
  carries (own inventory, nested inventories, hands). The cut-Tiberium test is wider than EA's add test only where
  that keeps more (any cut Tiberium keeps it). Risk left: an item held somewhere the pass does not look (a container in
  the household inventory that EA counts as the Sim's: none found in the decompiled code). Watch 9400/9401 log lines
  in a soak with Sims that hold Tiberium or flame fruit: there must be none while the item is in the inventory.
- **A sunflower's broadcaster keeps HereComesTheSun paused and the pass drops it.** The broadcaster's radius is
  private tuning (default `PulseRadius` 3 m); the pass keeps the buff when any PvZ sunflower is within 15 m. A Sim
  farther away whose broadcaster exit was missed loses the buff, which is what EA's exit callback does anyway.
- **DryingUp from the sun or a fire.** Those add it unpaused with other origins: the origin test leaves them alone.
  Whether a later fire re-add changes the live origin of a fruit-added DryingUp is not checked (inferred: AddBuff on a
  live buff); either way it is unpaused only with no fruit carried.
- **Ref-count source after travel.** Old ids of carried items: kept by the "unaccounted item" rule. Cost: a truly stale
  source next to an unrelated item of the same type is kept (counted in 9402) until that item leaves.
- **Running in the same tick as an add.** Sims 3 script is cooperative; the add event runs after the item is in the
  stack (`AddInternal`), so the pass never sees "buff added, item not yet there".
- **Cost.** One pass an hour over instantiated Sims: a few `GetElement` / `HasDelayedElement` calls per Sim; the
  inventory is listed only for a Sim with a held buff. No per-tick work.
- **Save.** The pass only makes EA's own buff calls; nothing of ours is saved.

## 5. Checks

- `tools/selftest/invbuffsweep` (`node tools/selftest/invbuffsweep/run.ts`): 42 checks, including hourly models of a
  missed remove event (Tiberium and Seeing Aces: EA keeps it for 200 h, the sweep ends it within hours, never while the
  item stays), 22 hand mutants (4 for the Seeing Aces row), all killed.
- Harness check `InvBuffSweepCheck` and repro `inventory-buff-sweep` (§6).

## 6. Forced repro

Repro `inventory-buff-sweep` (tools/harness/repros.json), job `invbuff1211` in spool-hold (package built with
`--on kInventoryBuffSweep,kInventoryBuffSweepHh` so the alarm is armed; the repro flips both switches per arm). A
selectable household Sim (the player's case) gets a cut Tiberium through `Inventory.TryToAdd` (EA's add event). The live arms cut the pending timer to 0.01 sim-min so
EA's own `UpdateBuffs` brings the buff up paused; the Tiberium then leaves the stacks the way `RemoveDeadItems` drops a
dead entry (no remove event) and is destroyed. Case check: after the missed event EA has no other path that unpauses
or removes TiberiumNausea (`git grep` of the decompiled code: only Tiberium.cs touches it), so the off arm must read
STUCK. Arms: off live -> STUCK; on keep (Tiberium stays) -> KEPT; on pending -> DROPPED; on live -> RELEASED, then after
240 s ENDED (120 sim-min timeout; at normal speed this may still read RELEASED, which is not a failure).
Setup gate: each setup step has `mustMatch` + `hollow` ("pending add True, removed without the event True" / "Tiberium
stays True"); a setup that does not produce the case ends the job HOLLOW, not FAIL.

First run (2026-12-11, invbuff1211): HOLLOW in fact, scored FAIL. The check picked an NPC, and EA's
`Inventory.AddInternal` destroys any object `TryToAdd` puts in an NPC's inventory (`testPurge`, `Owner is Sim { IsNPC }`,
`IsNPC = !IsSelectable`) [verified, decompiled]: no Tiberium stayed, no buff was added (setup "pending add False,
removed without the event False"). So NPCs hold Tiberium only through paths without the purge (`TryToAddTemporary`,
travel import); the base switch matters little for this buff, the hh switch is the one for the report. Rerun with
the household Sim: PASS (2026-12-11, invbuff1211): off live arm STUCK (EA leaves the buff paused); on keep arm KEPT
(nothing released while the Tiberium stays); on pending arm DROPPED; on live arm RELEASED (EA's `UnpauseBuff`; the later
read still said RELEASED, which the repro allows at normal speed); errors 0. One earlier attempt was VOID (the game load
ended before idle), not counted.
