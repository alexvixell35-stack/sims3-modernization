# 2652. A houseboat whose gangway is blocked retries the dock step instead of giving up (`hbdockretry`)

2026-12-22, branch `fix/hbdockretry`. Built from code, default ON (improvement), NOT RUN in game.

## 1. What EA does [verified, decompiled `Sims3.Gameplay.Objects.Island`, `Sims3.Gameplay.Abstracts.GameObject`]

- `Houseboat.ReturnToPort` routes the boat to the port gangway's lead slot (`RouteToSlot`), then calls
  `Gangway.EnableDockingFootprint(waitForPush: true)`: one `PushSimsFromFootprint` (gangway push, waits for the pushes), then,
  if any Sim still intersects the docking footprint (or the push failed), the route-fail animation and `return false`.
  The boat stays at sea beside its port. A player has to order Return To Port again; an NPC household's boat waits for the
  next daily `NpcMovePortCallback`.
- `Houseboat.LeavePort` (every undock: Abandon Port, Move To Port, cruising, routes to a point) runs the same step while
  Docked and fails the same way.
- `EnableDockingFootprint` has no other callers. A Sim stays on the footprint when it is in a conversation (EA's push skips
  those), immune to pushes, or walks back on.

## 2. Change (`HbDockRetry.cs`)

`Gangway.EnableDockingFootprint` is swapped (stub `EnableOrig` holds EA's body). When EA's step fails and the boat is driven, by a
Sim at the helm (the current task is the helm interaction's actor, the driver EA passes on) or by the autopilot (no driver, the
boat's own worker, `Houseboat.IsAutopiloting`):
- wait 2 sim-minutes (EA's own wait shape: `Simulator.Sleep(10)` rounds, as in `WaitForSafeToRoute`) and run EA's step again,
  its own push included; at most 3 retries (about 6 sim-minutes);
- an exit reason on the driver (`ExitReason.Default`: the player cancels, a higher-priority push) or a gone driver ends it at
  once with EA's failure; after 3 retries EA's failure stands;
- no Sim is moved by anything but EA's push; nothing is skipped or faked, so it applies to all drivers, household included
  (docs/1024). The player's order is finished, not changed;
- on autopilot the wait ends like EA's own `WaitForSafeToRoute`: when a stop was asked for (`mAutopilotStopRequested`), or when the
  boat or its goals are gone. Corrected 2026-12-22: the autopilot first kept EA's single try, but `houseboathelmend` (docs/711)
  sends stalled NPC boats home on it and EA uses it at the end of a rental, so exactly the boats with nobody to order the dock
  step again stayed in front of a blocked gangway.

The hook goes in only when the switch is on at load; flipped off at runtime the hook keeps EA's single try and counts "would".
Default ON (water / boats rule 12-22: improvements here ship on).

Counters 28720-28727: docked after a retry (ReturnToPort), cleared after a retry (LeavePort), would, errors, gave up, ended by
exit reason or stop, neither driver nor autopilot, retries run (the autopilot counts in the same slots). `HbDockRetryCheck run|result`.

## 3. Overlap

- docs/711 `houseboatwait` swaps `Houseboat.WaitForSafeToRoute` (the freeze wait after this step): independent methods; an NPC
  driver it ends gets an exit reason, which also ends this hook's wait at once.
- `helmportkeep` (docs/2650, own branch) repairs the port when `LeavePort` still fails in Abandon / Move To Port.
- docs/853 (`houseboatlegmemo`, `houseboatgangwayrescue`) and `stuckhbskip` hook route and stuck-check code, not this method.
  No other ts3fixes hook on `Gangway.EnableDockingFootprint` (upstream/main and origin fix branches checked).

## 4. Proof

Forced repro `hbdockretry-force` (agent step `hbdockretry_force`), queue `tools/harness/queues/force-hbdockretry-1222.json`:
simulated. EA's `EnableDockingFootprint` is called for the port gangway of a docked houseboat, as `LeavePort` does, with an entry in
the boat's autopilot list; the footprint query is a stand-in that shows a Sim at the first look and nobody later. Off: one failed
step (would 28722). On: the retry succeeds (28721). No Sim is moved. The older form (an NPC placed on the footprint, a household Sim
ordered to leave the port) failed in game on its set-up: the off run never came to a failed step. The driver at the helm is not
forced. Not run yet in this form.

Larger or streamed worlds: per-call, no world scan, no fixed sizes.
