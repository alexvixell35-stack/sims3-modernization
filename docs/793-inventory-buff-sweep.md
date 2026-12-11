# 793. Buffs EA holds paused for an inventory item: `inventorybuffsweep`

2026-12-11, branch `fix/invbuff-1211` off `test/combo-1211`. Decompiled code (ilspycmd) + one player report. Built from
code, default off, NOT RUN in game. Ledger §958. Counters 9400-9406 (`kCounterSlots` 9420).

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
- Scope: `inventorybuffsweep` acts on NPCs; household and selected Sims (`IsPlayerSim`) only with `inventorybuffsweephh`,
  which does nothing without the base. The player-reported case is a household Sim: it needs both.

Counters: [9400] unpaused, [9401] dropped (pending add dropped, buff or source removed), [9402] kept (item still
there), [9403] out of scope (household Sim, hh off), [9404] errors, [9405] passes, [9406] log lines (50 a session).
9407-9419 spare. Log `inventorybuffsweep: ...` (no names).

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

- `tools/selftest/invbuffsweep` (`node tools/selftest/invbuffsweep/run.ts`): 32 checks, including an hourly model of a
  missed remove event (EA keeps it for 200 h, the sweep ends it within hours, never while the item stays), 18 hand
  mutants, all killed.
- Harness check `InvBuffSweepCheck` and repro `inventory-buff-sweep` (§6).

## 6. Forced repro (held)

Repro `inventory-buff-sweep` (tools/harness/repros.json), job `invbuff1211` in spool-hold (package built with
`--on kInventoryBuffSweep,kInventoryBuffSweepHh` so the alarm is armed; the repro flips the switches per arm). An NPC gets
a cut Tiberium through `Inventory.TryToAdd` (EA's add event). The live arms cut the pending timer to 0.01 sim-min so
EA's own `UpdateBuffs` brings the buff up paused; the Tiberium then leaves the stacks the way `RemoveDeadItems` drops a
dead entry (no remove event) and is destroyed. Case check: after the missed event EA has no other path that unpauses
or removes TiberiumNausea (`git grep` of the decompiled code: only Tiberium.cs touches it), so the off arm must read
STUCK. Arms: off live -> STUCK; on keep (Tiberium stays) -> KEPT; on pending -> DROPPED; on live -> RELEASED, then after
240 s ENDED (120 sim-min timeout; at normal speed this may still read RELEASED, which is not a failure).
UNVERIFIED: written from code, not yet run.
