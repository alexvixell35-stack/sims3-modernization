# 12576. The friend count of the friendship wishes, cheap question first (2026-12-28)

Status: proven in game 2026-12-28 (forced run solo-2214d). Source `mods/ts3fixes/src/FriendCountOrder.cs`, check in `FriendCountOrderChecks.cs`. No tuning file changes, nothing new in a save.
Code claims are [verified, decompiled] unless marked. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `friendcountorder` | on | 120633 would / 120634 fixed / 120635 errors / 120636 compared / 120637 differed / 120638 look-ups left out |

## Cause

`DreamsAndPromisesDelegateFunctions.FriendFeedbackCounter` goes through everyone a Sim has a relationship with. For each it first finds the other Sim by id (`SimDescription.GetIMiniSimDescription`, a walk through the households) and works out age and species, and only then asks `AreFriends()`, which is one table look-up. Most acquaintances are not friends.

## Fix

The same people with `AreFriends()` first, straight from the relationship table. The game makes a list and a table of everyone the Sim knows for every count (`GetMiniRelationships`); a number needs neither. Entries of Sims from other towns are left out when the same Sim is in the live table, as the game does. Both conditions must hold in EA's loop too, so the number is the same. A friend whose `Relationship` holds a valid description with a household is taken from there; only the others (Sims of another town, Sims without a household) are looked up by id. Every 64th count is compared with EA's; one that differs ends the shortcut for the session (120637 must stay 0).

`wishcaninelittle` (docs row in `WishContent.cs`) calls the same count and gains too. The Sim index (`simdescindex`, a separate change) makes each look-up cheaper; this one leaves most of them out.

## Test

`friendcountorder-force`: every Sim in town, humans, cats and dogs: the game's number against EA's order worked out by the test, and the time of a count.

First run solo-2214a (Bridgeport, order only): 465 counts, 0 wrong, 87 compared, 0 differed, 352.1 -> 285.8 us a count. The friends' own look-ups were what was left, so those go as well since.

Second run solo-2214c (look-ups left out, list still made): 234 counts, 0 wrong, 230.6 us off and 209.2 us on, measured minutes apart. The list was what was left, so it went too; the test now compares both in 15 small turns of the same moment.

## Result

Run solo-2214d (Bridgeport, 78 Sims, 247 friends), the final version:

| | result |
|---|---|
| forced counts | 234 over 1,278 acquaintances, 0 wrong, look-ups left out 1,269 |
| 15 turns, game and hook one after the other, middle value | 430.2 us and 217.5 us a count, 0 differed |
| compared by the hook itself | 87, 0 differed |
| errors | 0 |
