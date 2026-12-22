# 9501. Guests: let in, called to the table (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/GuestRules.cs`, checks in `GuestRulesChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `invitedletin` | on | 82030 / 82031 / 82032 | a guest the player called over is let in when he arrives |
| `callmealgroup` | on | 82033 / 82034 / 82035 | calling to a meal: family and guests stay on the menu while the cook is in a group, and nobody is called across town |
| `callboxguests` | on | 82036 / 82037 / 82038 | a guest the player called over is buzzed in at the callbox of a high-rise |

82039-82059 are spare.

## invitedletin

- Cause: a phoned guest is greeted only when his call could form a group, and calls for chess, sparring, soccer and play dates never greet at all.
- When: Children, a second guest, a tired guest or one who has to work soon wait at the door until the player clicks Invite In, and leave after two hours.
- Fix: a guest who came because a member of this household phoned (a call or text to come over, a chess, sparring or soccer opponent, a play date the parent agreed to, or a band member called to the house or to a jam) is let in one minute after he rang, when EA has not done so. It runs EA's own "Invite In": he is greeted and comes in to the host. The one who called has to be at home; for the other calls somebody of the household has to be awake there. A guest below EA's own liking for letting somebody in waits as before. EA's patience at the door now counts from his arrival, not from the call. Locked doors stay locked. Not touched: Sims who drop by on their own, foreign visitors, services, daycare children, and houses with a callbox (`callboxguests`).
- Band members (added 2026-12-22): `BandInstrumentSituation.GetMemberToLot` sends each member with `VisitLot` and ends when he has rung. He stood at the door, and an invitation to the jam from there failed in silence after four tries (`kMaxNumJoinJamFailsForNPCs`), since a Sim who is not greeted may not use the instruments. He is now noted as invited, like the other phoned guests.

## callboxguests

- Cause: every visitor of a high-rise stands at the callbox until the player presses "buzz in" on a notice, also one the player has just phoned.
- When: The notice goes away after EA's time for the call, and the invited guest stands in the lobby.
- Fix: when the visitor was called over by somebody of the household (the same calls and the same conditions as `invitedletin`), EA's own step `CallboxPhoneCall.OnBuzzIn` runs at once: "come on up", the buzzer, greeted. Everybody else (friends who drop by, the welcome wagon) keeps the notice.

## callmealgroup

- Cause: a cook who is in a group gets one entry, for the whole group: members at work or at home are called with the priority of an order, and the family cannot be called at all.
- When: After one friend was called over, the family has to be sent to the table one by one, and a group member at the shop crosses the town for a plate.
- Fix: the group entry stays, for the members who are on the lot of the food. When there are others to call, EA's own entries Family, Guests and Everyone stand beside it in the "Call to Meal" menu. Nothing is called by itself.

## Overlap

- `visitgreetalarm` hangs on the same step of the visit and works with it in either order.
- `mealcallgroup` (docs/5700) is the call of a butler or roommate, `storecalltomeal` (docs/2112) covers store foods, which have menus of their own.
- simler90's core mod does not change any of these methods.
- `invitedletin` counts only guests EA did not greet itself within a minute, so the numbers show the clicks that are saved.

## Looked at and left alone

- Sims who drop by, ring, wait and leave when nobody opens: as EA made it.
- A guest who cannot reach the door at all (blocked porch): he is let in, the way in is a routing matter.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
