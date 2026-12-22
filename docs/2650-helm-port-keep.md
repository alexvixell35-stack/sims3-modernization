# 2650. Abandon Port / Move To Port keep the port when the houseboat never left it (`helmportkeep`)

2026-12-22, branch `fix/helmportkeep`. Built from code, default ON, NOT RUN in game.

## 1. What EA does [verified, decompiled `Sims3.Gameplay.Objects.Island`, `Sims3.Gameplay.Core.Lot`]

- `Helm.AbandonPort.Run`: when the boat is Docked it calls `Houseboat.LeavePort(Actor)` and ignores the result, then always
  `UnsetPortGangway` and `RefreshReturnToPortButton`.
- `Helm.MoveToPort.Run`: after the port picker (player) or the definition's port (NPC push) it calls `LeavePort(Actor)` the same
  way, then always `SetPortGangway(new gangway)` and pushes `Helm.ReturnToPort` as a continuation.
- `Houseboat.LeavePort` returns false with the boat still Docked when a Sim is still on the gangway's docking footprint after
  EA's push (`Gangway.EnableDockingFootprint`), when the driver gets an exit reason in `WaitForSafeToRoute` (the loop that
  waits out the 15 sim-minute freeze every gangway crossing sets), or when the leave route does not plan. Its finally only runs
  `DockedStatusFixup`, which keeps Docked.
- `Lot.IsUnoccupiedPortLot` is "the port's gangway names no houseboat"; `UnsetPortGangway` clears that name.
- `Helm.ReturnToPort.Definition.Test` refuses a Docked boat.

Effect: the boat lies in its old dock, Docked, with no port (Abandon) or a far port (Move). Its old dock reads as free, so
another houseboat may be sent into it, the Move order's ReturnToPort is refused, and the boat's household sees no Return To
Port for the dock it is in.

## 2. Fix (`HelmPortKeep.cs`)

`Helm.AbandonPort.Run` and `Helm.MoveToPort.Run` are swapped (stubs `RunOrig` hold EA's bodies). The hook reads the boat's
status and port before EA's Run and, after it, when the boat was Docked, is still Docked and its port changed:
- puts the old port back with EA's `SetPortGangway` and `RefreshReturnToPortButton`, and returns false (the interaction ends
  as failed). Only when no other houseboat took the old gangway meanwhile (there is no yield between EA's port change and the
  hook, so this is a guard only; counted as "taken").
- When `LeavePort` worked (the boat is no longer Docked), nothing is touched: the player's order does what the player asked.
- A state repair, not a fake: all Sims, household included (docs/1024). The player loses nothing: the order already failed.

The hooks go in only when the switch is on at load; flipped off at runtime the hook keeps EA's result and counts "would".
Default ON (water / boats rule 12-22: bugs here ship on).

Counters 108012-108016: kept (Abandon Port), kept (Move To Port), would, errors, old gangway taken. `HelmPortKeepCheck run|result`.

## 3. Overlap

- docs/711 (`houseboatwait`, `houseboathelmend`) swaps `Houseboat.WaitForSafeToRoute`, which `LeavePort` calls: it only ends
  NPC waits early (an exit reason), which is one of the failures this fix repairs. Both work together: houseboatwait ends the
  wait, helmportkeep keeps the port.
- `hbdockretry` (docs/2652, own branch) retries a blocked docking footprint in `LeavePort` / `ReturnToPort`: fewer failures
  reach this fix; the rest are repaired here.
- docs/853 (`houseboatlegmemo`, `houseboatgangwayrescue`) and `stuckhbskip` hook route and stuck-check code, not these Runs.
  No other ts3fixes hook on `Helm.AbandonPort.Run` / `Helm.MoveToPort.Run` (checked upstream/main and origin fix branches).

## 4. Proof

Forced repro `helmportkeep-force` (agent step `helmportkeep_force`), queue `tools/harness/queues/force-helmportkeep-1222.json`:
a household Sim of a Docked houseboat (Baseline-IP-Spring) gets EA's freeze and EA's Helm.AbandonPort, and the exit reason
while `LeavePort` waits. Off: port gone, would 108014 up. On: port kept, 108012 up, errors 0. Not run yet.

Larger or streamed worlds: per-call, no world scan, no fixed sizes.
