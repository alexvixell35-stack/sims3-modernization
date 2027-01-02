# 2904. Replacing a Sim's wish manager leaves the old one listening (wishmgrswap, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `wishmgrswap` (tuning `kWishMgrSwap`), default ON (stability; restores EA's
intent: EA's own `ResetDnP` drops the old manager before making a new one). Source `mods/ts3fixes/src/WishMgrSwap.cs`, check
`Fixes.WishMgrSwapCheck run|cost|result`. Found by the 2026-12-22 deep wish-system read (lead B8). A likely source of the orphan wish
listeners docs/654 counted without a cause.

## EA's code [verified, decompiled]

1. **Swap without disposal.** `DreamsAndPromisesManager.CreateFromExportData(actor, data)` does
   `actor.SetDreamsAndPromisesManager(new DreamsAndPromisesManager(actor))` with no `Sim.NullDnPManager` on the manager the Sim
   already has. It runs from `Sim.SetUpDnPManagerFromExport`, which `SimDescription.MergeTravelInformation` and
   `SimDescription.ImportContent` call whenever `CreatedSim != null`. On the return home (`GameStates`, `EndVacation`) the home Sim
   object exists, or is instantiated (`simDescription.Instantiate`) just before the merge, so a selectable Sim already has a
   manager. The old manager keeps its 4 member listeners and every node listener (`EventTracker` holds them).
   `ActiveDreamNode.RunFeedbackFunction` reads `mOwner.DreamsAndPromisesManager` (the new manager) and `AddCompletedNode()`s the old
   node there.
2. **Doubled member listeners.** The `DreamsAndPromisesManager(Sim)` ctor registers `mObjectDestroyedListener`,
   `mSimdescriptionDestroyedListener`, `mChildTakenBySocialWorkerListener` and `mRetestVisibleNodesListener`; `OnLoadFixup`
   registers all four again into the same fields with no `RemoveListener` (node listeners there go through `ResetListener`, which
   removes first). `PostWorldStartup` runs `OnLoadFixup` on every `LotManager.Actors` manager, so a manager built this session and
   then fixed up leaks the ctor's four for good. A manager loaded from the save is built by the parameterless ctor and has none.
3. **No ownership check.** `PartialUpdate` runs `OnCompletion`, `ScoreChildren` and `RemoveActiveNode` for every `mCompletedNodes`
   entry; nothing checks `mActiveNodes`. Besides part 1's old nodes, EA's own `SocialNetworkingSkill` blog check creates one-off
   dreams with a live listener (`CreateOneOffDream`, `activateListener: true`) that it never adds to a manager or removes; when such
   a listener fires it completes into the Sim's manager.

## Fix (one switch, three parts)

1. Before EA's `CreateFromExportData`, a manager the Sim already holds is dropped with EA's own `Sim.NullDnPManager`
   (`ClearMemberListeners` + `ClearActiveNodeListeners`, then null), as `Sim.ResetDnP` does.
2. Before EA's `OnLoadFixup`, listeners already in the four member fields are removed (`EventTracker.RemoveListener`, as EA's
   `ClearMemberListeners`) and the fields cleared; EA then registers its four.
3. Before EA's `PartialUpdate`, `mCompletedNodes` entries that are not in `mActiveNodes` are dropped (their listener is already gone:
   `RunFeedbackFunction` returned `Remove`). Edge: an unpromised node that completed and timed out in the same full update (lead B11)
   is removed by EA before `PartialUpdate`; its children are then no longer scored from the removed node (its `OnCompletion` does
   nothing for an unpromised node).

All Sims. Save/load itself is not changed: no field is written or read differently; only listeners are removed and a completed list
is filtered. No tuning value changes.

- Cost: hooks only when the switch is on at load. Part 1 runs per manager swap, part 2 once per manager per load, part 3 once per
  partial update with completed nodes: each completed node is looked up in the manager's own list, and a list is made only when one is
  missing. Until 1 Jan 2027 both lists were copied and a dictionary of all active nodes was filled each time (1 Jan 2027, not yet run in game).
- Efficiency: no efficiency change: cold paths. The fix itself removes the leaked listeners (each one ran on every matching event).

## Counters

| Slot | Meaning |
|------|---------|
| 30510 | old managers dropped before a swap |
| 30511 | managers whose stale member listeners were removed before OnLoadFixup |
| 30512 | orphan completed nodes dropped |
| 30513 | would: any part seen with the runtime switch off (EA's behaviour kept) |
| 30514 | errors (EA's behaviour kept) |
| 30515-30519 | spare |

## Overlaps

- `dnpdisposelistener` (ListenerFixes.cs, docs/191) also hooks `CreateFromExportData` (after EA's body, moves the object listener
  to `kEventObjectDisposed`); `wishlifetimeload` (WishContent.cs) also hooks `OnLoadFixup`. Both stack with these prefixes.
- NRaas Overwatch cleans `DnPExportData` (flag only; nothing copied or used).

## Proof status

Forced repro `wishmgrswap-force`, queue `tools/harness/queues/force-wishmgrswap-1222.json`. The agent step `wishmgrswap_force` uses
a household Sim (not the active one when there is another): EA's `DnPExportData` from its live manager, then EA's
`CreateFromExportData` over that manager (part 1), EA's `OnLoadFixup` on the ctor-built new manager (part 2), and an orphan one-off
node through EA's `AddCompletedNode` + `PartialUpdate` (part 3); anything that leaked with the switch off is removed right after it
is counted. Off must show `would` 30513 >= 3 and old node listeners still registered; on 30510, 30511 and 30512 up and none left;
errors 30514 at 0. The step `cost` compares the new look-up with the old way on copies of the real wish lists of a family member:
same answer, nothing built when every node is owned, and less time than before (it changes nothing of the Sim). Built from code, not
yet run in game.
