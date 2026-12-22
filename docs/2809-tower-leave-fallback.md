# 2809: resort NPCs whose tower leave fails stay on the resort (towerleavefallback)

Built 2026-12-22 from decompiled code. Not yet run in game. Switch `towerleavefallback` (tuning `kTowerLeaveFallback`), **default ON**: an improvement beyond EA's code that is clearly better (EA's own leave paths, retried once each, bounded) and keeps EA's intent that the NPC leaves the resort.

## Cause [verified, decompiled]
- `Sim.GoToVirtualHome.Run`: on a lot with `CommercialLotSubType.kEP10_Resort`, a human child-or-above Sim that is not a paparazzo gets `ResortTower.EnterTower` for a random `IResortTower` of the lot, created with a plain `InteractionObjectPair` (no callbacks) and pushed with `PushAsContinuation`; `Run` then returns true. The virtual-home walk (`GoToVirtualHomeInternal`) and the tourist / fade-out fallback below it are skipped.
- `ResortTower.EnterTower.Run` (private nested): `RouteOutside`, then `RouteNearEntranceAndEnterRabbitHole`; on success the Sim is destroyed. When either route fails, `Run` returns false and nothing follows: no callback, no other tower, no walk off the lot. The NPC stays on the resort with an empty queue until something else picks it up.
- The resort staff path (`ServiceSituation`) and `FakeMetaAutonomySituation` push the same `EnterTower` through `ForceSituationSpecificInteraction` with completion / failure callbacks, so their interaction pair is an `IopWithCallbacks`; they handle the failure themselves. The fix leaves them alone.

## Fix
Hook on `ResortTower+EnterTower.Run` (installed only when the switch is on at load). After EA's `Run` returned false, and only when the pair is not an `IopWithCallbacks`, the interaction was not cancelled, the actor is alive, not a player Sim (`Fixes.IsPlayerSim`) and still on a resort lot:
1. First failure: EA's `EnterTower` on another tower of the same lot (random, not the failed one), pushed as a continuation with the failed instance's priority and autonomy flag; its id is remembered (at most 64, cleared when full).
2. Failure of that retry, or no other tower: EA's `GoToVirtualHomeInternal` to the lot EA's `GoToVirtualHome` would pick (the virtual home, else EA's random-lot filter: not the current lot, not the active lot, not the selected Sim's home, not partly in the sea), pushed as a continuation. That is EA's normal walk off; its own route-fail `FadeOut` stays EA's.

Bound: one retry tower and one walk per EA push. No teleport, no player order touched, household and selected Sims untouched (`EnterTower` tests `IsNPC` too).

Counters: 30190 would (switch off: EA's EnterTower failed on that path for an NPC, nothing follows), 30191 retried on another tower, 30192 walked off, 30193 errors, 30194-30199 spare. Check `Fixes.TowerLeaveFallbackCheck("run"|"result")`.

## Forced repro
`towerleavefallback-force` (queue `force-towerleavefallback-1222`, save Baseline-IP-Spring, a resort lot with towers such as La Costa Verde). A blocked entrance on every side of a resort tower cannot be laid out reliably offline (big rabbit hole; `rhoutside` already places unseen townies on enter slots), so the agent step `towerleavefallback_force` marks the test NPC's next N `EnterTower` runs as failed routes (AppDomain data the hook reads: that run answers false without routing, EA's failed-route result) and pushes EA's real `GoToVirtualHome`. Off arm (fail 1): would 30190 up, the Sim stays. On arm (fail 2): retried 30191 (2+ towers) then walked 30192. Errors 0.

## Efficiency
None: `EnterTower.Run` is two route calls; no repeated scans or per-tick work on this path.

## Sibling leads (not fixed)
- `VisitCommunityLot` pushes `GetExitTowerDefinition()` (arrival twin; a failed exit leaves the Sim inside, not stranded outside). Lead only.
- `Urnstone` ghost return and `OccultImaginaryFriend` despawn end in `Actor.Destroy()` after a route; check whether their failure paths leave the Sim standing. Leads only.

## Unbounded worlds
Per-Sim, per-lot work only (the lot's towers, EA's own lot list when walking off); no world-size assumptions.
