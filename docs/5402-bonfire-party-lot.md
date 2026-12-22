# 5402. Bonfire party reactions on the party lot (bonfirepartylot, 2026-12-22)

Status: built from code. No verdict from the game yet (2026-12-22: the test townie had not teleported after 30 s; the step now prefers a townie who already stands on a community lot and polls until it is there). Switch `bonfirepartylot` (tuning `kBonfirePartyLot`), default ON (restores EA's
intent). Source `mods/ts3fixes/src/BonfirePartyLot.cs`, check `Fixes.BonfirePartyLotCheck run|result`.

## Bug

- [verified, decompiled Phone `CallThrowParty` / `CallThrowOffLotParty`] a bonfire party can be thrown at a venue or
  another owned lot; `BonfireParty(partyVenue, host, ...)` keeps that lot as the situation's `Lot`.
- [verified, decompiled `BonfireParty`] `CheckForBonfireOut` looks for bonfires on the party `Lot`, but its reactions act
  on the host's home: `BonfireOutReaction` shows the "bonfire out" balloons to `Host.LotHome.GetSims()`;
  `BonfireOutSimsLeave` and `NoBonfireReaction` call `MakeEveryoneGoHome(Host, null)`, which loops
  `Host.LotHome.GetSims()`.
- Effect for a party away from home: the guests at the venue never react or leave, and the Sims at the host's house
  (household and visitors) are sent home instead; a host without a home lot throws in the alarm callback.
  `JuiceKeggerParty` passes the party lot for the same job, so the party lot is the intent.

## Fix

- Swaps of the three methods. When the party lot is not the host's home lot, the same body runs over `Lot.GetSims()`:
  the same balloons (CoinFlip), the same TNS, the same per-Sim leave rule (`SocialCallback.IsSimValidForLeaving`,
  visit reason `AskedToLeave`, `Sim.MakeSimGoHome(..., Run)`), the same leave alarm and tuning (`kTimeUntilSimsLeaveWhenBonfireOut`).
  At home EA's body runs unchanged.
- No EA tuning value changes. No player orders overridden (EA's own leave rule decides who goes). No save change.

## Siblings

LotHome sweep over party situations: `TailgatingParty`, `MasqueradeBall`, `VictoryParty` and `VideoGameLANParty` use
the same shape but have no callers that run them off the home lot; the rest guard it. Not changed here (follow-ups if a
caller appears).

## Counters

| Slot | Meaning |
|------|---------|
| 46020 | would: switch off, a reaction went to the host's home lot, not the party lot |
| 46021 | fixed: ran on the party lot |
| 46022 | errors |
| 46023 | Sims sent home from the party lot |
| 46024 | host had no home lot |

## Proof status

Forced repro `bonfirepartylot-force`, queue `tools/harness/queues/force-bonfirepartylot-1222.json`: a townie is
teleported to the farthest community lot; each arm builds a bare `BonfireParty` (no constructor: no guests, alarms or
invitations) with the active Sim as host and that lot as party lot and runs `NoBonfireReaction`. Off: the townie stays
(would 46020, BROKEN). On: the townie is sent home (fixed 46021, sent 46023, FIXED). Errors 0. Built from code, not yet
run in game.
