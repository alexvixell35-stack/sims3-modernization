# 6003. Door locks stay closed, rope lists without doubles (doorlocknoopen, vipropedup, 2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/AccessLists.cs`, checks in `AccessListsChecks.cs`. Default ON. No EA tuning value
changes, no Sim is moved and no player order is touched. Applies to all Sims (docs/1024).

| Switch | Tuning | Counters (would / fixed / errors) |
|---|---|---|
| `doorlocknoopen` | `kDoorLockNoOpen` | 49660 / 49661 / 49662 |
| `vipropedup` | `kVipRopeDup` | 49663 / 49664 / 49665 |

Slots 49660-49679 are this block; the rest are spare.

## doorlocknoopen

[verified] `doorlockowner` (docs/582 B4 §1, on) already handles locks whose Sim left. It re-points "Lock for household" to a
resident, prunes "Lock for everyone but...", subscribes the list cleanup again after a load, and resets old locks when a new
family moves in. It also opens some doors to everyone while the lot has not changed hands:
- a "Lock for this Sim" door whose Sim died or moved out;
- a household lock when nobody is left on the lot;
- an owner list that the removal emptied.

EA keeps those closed, and the player never allowed anyone else in.

Fix: unless a household is just moving in, what `doorlockowner` would open stays closed.
- One-Sim and household locks are kept as they are.
- A list is pruned and stays a list. An empty one admits nobody, as in EA.
- A household lock whose owner reference is null becomes "Nobody", because EA's `IsAllowedThrough` throws on it.

**Behaviour change to a shipped fix:** `doorlockowner` opened one-Sim doors on purpose, so that Sims behind them are not
trapped. With this switch such a door stays shut until the player changes the lock, which works as before. Set
`kDoorLockNoOpen` to False for the old behaviour.

When a household moves in, `doorlockowner`'s rule stands: the old family's one-Sim locks and lists reset, and its household
locks pass to the new residents.

## vipropedup

[verified, decompiled] `VelvetRopes.AddVIPToRope` adds an id with no `Contains` test. `AddVIP(allRopes)` also adds to ropes
that already list the Sim, and `RentScheduler` adds every attendee again for each rental. "Show VIPs" then lists the name
twice, and the saved list grows.

Fix: an id already listed is not added. Who may enter does not change.

The trigger battery's `doorlock` step now uses a household lock, because a one-Sim lock no longer changes.

## Checked and not built

`DoorSingleGender.IsAllowedThrough` skips the base door rules (hidden rooms, strays, horses, one-way rooms). `DoorMirror.cs`
gives ts3native a copy of EA's rule for these doors, so a managed-only change would make the two disagree. It needs a native
change too.

## Proof status

Not run in game yet. Forced repros, each with queue `force-<switch>-1222` and agent step `<switch>_force`:

| Repro | Setup | Trigger |
|---|---|---|
| `doorlocknoopen-force` | a door at an NPC home set to Lock for this Sim | that Sim leaves the household (EA's Household.Remove) and is added back |
| `vipropedup-force` | a velvet rope in the world | AddVIPToRope twice with one id |

Expected: off `verdict: BROKEN`, on `verdict: FIXED`, errors 0, switch read back. `undo` restores what the test changed.

Repro built, not yet run in game.
