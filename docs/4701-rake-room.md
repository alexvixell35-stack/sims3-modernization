# 4701. Autonomous rake: Run uses a tile Test promised (rakeroom)

2026-12-22. Built from code; offline checks pass; not yet run in game.

## Bug [verified, decompiled 1.67 LeafPile.AutonomousRake]
- `Test` passes when any leaf tile on the Sim's lot passes `CanLocationBeRakedBySim`:
  - the tile is routable for the Sim;
  - a service Sim is never sent to a public-residential tile of the active household's lot.
- `Run` uses `Rake.GetClosestLeafPuddle`. That function keeps only tiles in the Sim's own room and level, and it checks neither rule.

This causes three failures:
- A Sim indoors (any room but the outdoor room) with leaves outside gets `Test` true and `Run` false. `Run` pushes nothing.
- When the closest tile is unroutable, `Run` pushes a rake that fails its route.
- A service Sim can be sent to a tile that `Test` forbids.

Autonomy keeps no memory of the failure, and the ITUN advertises rake to maids, babysitters and Neat Sims (200 each). So they pick it again and again and do nothing.

## Fix (rakeroom, ON: logic fix, user rule 12-22)
- `Run` keeps EA's tile when it passes `Test`'s rule.
- Otherwise `Run` takes the closest leaf tile on the lot that does pass:
  - same level first, then squared tile distance;
  - at most 30 routability tests.
- The rake itself is EA's `Rake`, pushed the way EA pushes it.
- With no rakeable tile, `Run` returns false as EA does.
- The hook goes in only when the switch is on at load.

Effect on the game: autonomous rakers now rake where EA's `Test` said they could. Player orders are not touched: the player's Rake goes straight to the `Rake` interaction, not this one.

Not changed: the rake continuation (`TryFindNextLeafPuddleAndRoute`) still keeps to the Sim's room and skips the service rule. Once the Sim is outdoors that room is the outdoor room, so it works in practice.

## Counters 41810-41814
| Slot | Meaning |
|---|---|
| 41810 | runs given a rakeable tile EA would not have given (switch on) |
| 41811 | runs where the switch is off and EA's tile is missing or fails the rule while a rakeable one exists (would) |
| 41812 | errors |
| 41813 | runs that kept EA's tile |
| 41814 | runs with no rakeable tile |

## Proof
- Forced repro `rakeroom-force`, queue `force-rakeroom-1222.json`.
- The forced case is the tile choice for a Sim standing in a room with no leaf tile, as for a Sim indoors:
  - EA's `GetClosestLeafPuddle` gives nothing there;
  - the fix gives a rakeable tile.
- The full `Run` push is not forced. Counters 41810 and 41811 show it in natural play.
- Not yet run in game.
