# 2750. Travel-world roles listen for the player's departure again after a load (rolekillrelisten, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `rolekillrelisten` (tuning `kRoleKillRelisten`), default ON because it restores EA's intended behavior. Source: `mods/ts3fixes/src/RoleKillRelisten.cs`. Counters 28744-28751.

## Cause

[verified, decompiled `RoleTourist`, `RoleExplorer`, `FutureHobo`, `TimeTravelerRole`, `Role`, `GameStates`]

1. Each of the four roles subscribes its private `KillSim` to the static event `GameStates.PreReturnHome` in `StartRole` (role creation and the daily start alarm) and unsubscribes in `EndRole`. `RoleTourist` does so only in a `Vacation` world; the other three always.
2. `KillSim` takes the Sim out of the role and, for a tourist-household Sim, calls `PackUpToMiniSimDescription`, which clears the MiniSim's `Instantiated` flag. It is the only step that packs these Sims when the player's household leaves the world.
3. The role and its active flag are saved. A static event is not, and `Role.OnLoadFixUp` -> `RestoreRoleOnLoad` only re-adds the role-giver interaction.
4. So after loading a save made abroad no active role listens until its next daily start. Travel home before that hour and the foreign Sims stay full Sims in that world's save with `Instantiated` left true. At home EA's readers of the flag skip them: the tourist fill in `RoleManagerTask`, the phone's invite of a foreign friend, and two `SimDescription` / `Relationship` tests.

## Fix

When a world has loaded, every active role of the four types in the `RoleManager` gets its `KillSim` subscribed again exactly as its `StartRole` does (`RoleTourist` only in a `Vacation` world). The delegate is removed first, so a role that already listens is not doubled. No EA method is swapped; the world-load handler is added only when the switch is on at load.

Scope: NPC role Sims of travel worlds. No teleport, no fake, no save change.

## Counters

| Slot | Meaning |
|---|---|
| 28744 | would: switch off, an active role found off the event |
| 28745 | fixed: `KillSim` subscribed again |
| 28746 | errors |
| 28747-28751 | spare |

## Proof status

Not run in game yet. Forced repro `rolekillrelisten-force` (queue `tools/harness/queues/force-rolekillrelisten-1222.json`) is built but not yet run.

The harness cannot travel, so the repro builds the post-load state in the loaded world: a `RoleExplorer` made with EA's own parameterless constructor (never added to the `RoleManager`, no Sim), marked active and not on the event, then the per-role load step and a read of the event's invocation list. Off: stays unsubscribed (would 28744). On: subscribed (fixed 28745), and a second pass neither subscribes nor counts again. The role is taken off the event before the step returns; the event is never fired. The world-load trigger itself and the `RoleTourist` world test are covered by rule rows, not by a live trip.

## Siblings checked

Other `GameStates.PreReturnHome` listeners: `ConsignmentRegister`, `BotShopRegister`, `PotionShopConsignmentRegister` (static `Startup`, run per load), `UniqueObject`, `PostBoxJobBoard` (per-load start-up): fine. `Mailbox`: EA re-subscribes on load but not in the Future world, fixed in docs/2749 (`futuremail`). The Store's `FruitVeggieStand` was not changed (Store content).

## Overlap

None. `roledupslot` (docs/2241) and `RoleNullPurge` are other role fixes and do not touch the event.
