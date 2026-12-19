# 2128: "Meet at" with several invitees, only the first gets the meet-up (`invitemeetall`)

Status (2026-12-19): built from code (decompiled, confirmed with ilspycmd), offline self-check, not run in game.
Switches `invitemeetall` and `invitemeetallhh` (tunings `kInviteMeetAll`, `kInviteMeetAllHh`), both default off.
Counters 10500-10503 (10504-10549 spare).

## Bug

`Phone.CallInviteToLot.OnCallFinished` ("Meet at") makes one `InviteToLotSituation` for each invitee. The situation's
`BothGoToLot.Init` pushes the caller's (SimA's) `GoToLot` only when the caller has no `GoToLot` to that lot yet
(`HasInteractionOfTypeAndTarget`). So only the first situation's arrival callbacks are on the caller's walk.

A situation moves to `MeetUp` only from `BothGoToLot.OnRouteToLotSucceeded`, and only when both Sims are on the lot.
`MeetUp` is the Chat, then `HangingOut`: the short-term desire to socialize and `GroupingSituation.StartGroupingSituation`,
the Late Night group or the date.

For situations 2 to n, the only callback is the invitee's own arrival. An invitee who gets there before the caller finds
the caller missing, and nothing checks again:

- `Pulse` acts only after both arrived (`mHaveBothSimsArrivedAtTheLot`).
- `BothGoToLot.TimeOut` (2 h, or 3.5 h downtown) exits with no message, because both Sims are on the lot.

What the player sees: with two or more invitees, a friend who arrived first never comes over to chat or joins the
group, and the outing quietly ends.

## Fix

After EA's `OnRouteToLotSucceeded` for the caller, every other `InviteToLotSituation` gets EA's own step,
`SetState(new MeetUp(...))`, if it has the same caller and lot, has not exited, still waits in `BothGoToLot`, and has
both Sims on the lot. This is the same step EA takes for the first situation, at the same moment. Nothing runs later
than the caller's arrival, so no order the player gives after arriving is changed. The Chat goes in with
`ForceSituationSpecificInteraction` (AddNext), as EA's own does.

The caller is a player Sim in practice, so `invitemeetallhh` is needed as well. With only `invitemeetall` on, just the
NPC callers are covered. The hook (`ImaHook`, a body swap of `BothGoToLot.OnRouteToLotSucceeded`) installs only when
`invitemeetall` is on at load.

Results differ from EA in one way: such an invitee now gets the meet-up Chat, joins the caller's group (or date), and
falls under the visit `Pulse` checks (too late, motives low, left the lot), exactly like the first invitee.

## Counters

| Slot | Meaning |
|---|---|
| 10500 | sibling situations moved to `MeetUp` |
| 10501 | would move (switch, or the household switch, off) |
| 10502 | errors |
| 10503 | of 10500, with a player Sim |

## Checks

- Offline: `node tools/selftest/invitemeetall/run.ts` (`InviteMeetAllCore.Decide`).
- Harness: repro `invitemeetall-check` (pure decision, off then on).
- Live repro (to do): the player's Sim at home calls "Meet at" with 2 NPC friends to a community lot, and both NPCs
  are moved onto the lot before the caller gets there. Off: the second NPC gets no Chat and no group. On: 10500 rises,
  and both NPCs chat and join.

## Mods

No known overlap. `docs/data/mod-method-diff.csv` has no `InviteToLotSituation` row (simler90 changes
`GroupingSituation.StartGroupingSituation` only), and no NRaas override of these methods is listed.
