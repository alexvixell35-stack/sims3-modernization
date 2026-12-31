# 12628. The bathroom wait knows that family may come in (2026-12-31)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/BathWaitFamily.cs`, check in `BathWaitFamilyChecks.cs`. No tuning file changes, nothing new in a save, no game method hooked.
This is a bug of this project, not of the game. Mutation run: skipped.

| Switch | Default | Counters (held back / free / errors) |
|---|---|---|
| `bathwaitfamily` | on | 121090-121092 |

## What happens

`familybath` (docs/686 §44) lets a household member use the toilet or sink while someone of the family showers or bathes. `bathroomwait` sends a Sim of the played household to the toilet as soon as one is free.

`bathroomwait` has two searches. `BwFree` asks the family rule (`FbOpenFor`). `FpBwPick`, used when the facility planner is on (the default), looked at `RoomLockedByPrivacy` only. A Sim who has to pee was put on the waiting list for a toilet it may use, and stayed there until the shower ended or 180 sim-minutes passed.

The game's own autonomy could still send the Sim in the meantime, so not every such wait was one in play.

## The fix

`FpBwPick` treats the room as open when the family rule opens it, and tells that rule when the Sim is sent (as `BwFree` does). Shy and Never Nude Sims, guests and rooms the player locked stay refused: the rule itself decides that.

## Result (2026-12-31, run solo-2332c)

Not proven after three runs. A family member took a bath in the room with the toilet, but the room was not held for them, so the wait offered the toilet with the switch off as well (verdict SETUP). When the room is held was not settled. Not to be merged on this evidence.
