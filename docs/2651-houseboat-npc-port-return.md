# 2651. An NPC houseboat at sea returns to port when its daily move roll wins but no port is free (`hbnpcportreturn`)

2026-12-22, branch `fix/hbnpcportreturn`. Built from code, default ON, NOT RUN in game. Small effect (one day per case).

## 1. What EA does [verified, decompiled `Sims3.Gameplay.Objects.Island` Houseboat / Helm]

- `Houseboat.NpcMovePortCallback` (daily alarm, households that are not the active one): `flag` = boat StationaryAtSea,
  `flag2` = roll of `kNpcMovePortDailyChance` (0.15). It picks a random young-adult-or-older household Sim aboard, then:
  if `flag2`, push `Helm.MoveToPort` to `Helm.GetRandomValidPortForHousehold` when that is not null; **else if** `flag`, push
  `Helm.ReturnToPort` (`PushSimToReturnHouseboatToPort`).
- `GetValidPortsForHousehold` leaves out the boat's own port and every port whose gangway names a houseboat. On a world with
  few ports, all taken, the list is empty.

So a boat at sea whose roll wins while no other port is free gets no order at all; EA's own at-sea branch (go home) is skipped
for that day. The same happens when the MoveToPort push is refused.

## 2. Fix (`HbNpcPortReturn.cs`)

`Houseboat.NpcMovePortCallback` is swapped (stub `CallbackOrig` holds EA's body, which runs first and unchanged: alarm re-arm,
roll, pushes). After it, when the boat was StationaryAtSea with a port before, still is, its household is not the active one,
and none of EA's pick list (household Sims, young adult or older, on the boat's lot) has a Move To Port or Return To Port
queued, the hook calls EA's `PushSimToReturnHouseboatToPort` for one of them (EA's random pick). That is EA's at-sea branch,
run in the one case EA's `else` skips. NPC households only (EA's own early return for the active household); the push is EA's
(NonCriticalNPCBehavior, cancellable).

The hook goes in only when the switch is on at load; flipped off at runtime it pushes nothing and counts "would".
Default ON (water / boats rule 12-22). Counters 28710-28713: pushed, would, errors, EA's push refused.
`HbNpcPortReturnCheck run|result`.

## 3. Overlap

- `CloudedHbSail.cs` (docs/370 clouded houseboats, on origin `fix/clouded-*` branches, not on upstream/main) also swaps
  `NpcMovePortCallback`. Two swaps chain (Fixes.Patch: the later hook's stub receives the earlier hook's body), so both run;
  this hook only adds a push after the whole chain when the boat is still at sea with nothing queued, so it never doubles a
  push the clouded hook made (a queued port order stops it).
- docs/711 `houseboatwait` / `houseboathelmend` act on the pushed `ReturnToPort` once it runs (helm waits); they do not touch
  this callback. docs/853 and `stuckhbskip` hook other methods. `helmportkeep` (docs/2650) and `hbdockretry` (docs/2652) are
  separate branches on other methods.

## 4. Proof

Forced repro `hbnpcportreturn-force` (agent step `hbnpcportreturn_force`), queue
`tools/harness/queues/force-hbnpcportreturn-1222.json`: an NPC boat at sea (sent out by EA's own autopilot if needed), every
other port's gangway made to name it (undone after), EA's callback called until the roll wins. Off: nothing queued, would
28711. On: Return To Port queued, 28710. Not run yet.

Larger or streamed worlds: per boat, once a day, no world scan, no fixed sizes.
