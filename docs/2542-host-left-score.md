# 2542. Guests left at a party when the host leaves are scored (hostleftscore, 2026-12-21)

Status: built from code, NOT RUN in game. Switch `hostleftscore` (tuning `kHostLeftScore`), **default on**: it makes EA's
own end-of-party path run for guests EA's code skips. Source `mods/ts3fixes/src/HostLeftScore.cs`, check
`Fixes.HostLeftScoreCheck run|result` (`HostLeftScoreChecks.cs`). This is the second half of docs/554 candidate C1.

## The bug

- [verified, decompiled `HouseParty.AllHostsHaveLeft.Init`] When the Pulse finds no host on the party lot, this state
  sends every Sim still in `Guests` home with `Sim.MakeSimGoHome(guest, false)` and then runs `OnStartedPartyFinishes()`,
  `OnOver()` and `Exit()`. It never calls `RemoveGuest`.
- [verified, `HostedSituation.RemoveGuest`, `HouseParty.RemoveGuest`, `HouseParty.OnSimGoingHome`] `RemoveGuest` is
  where a leaving guest is scored (`mNumberOfGuests`, `mPartyMood`, the celebrity count) and where `OnSimGoingHome` applies
  the host liking change, gives the Legendary Host `AwesomeParty` buff, and unpauses or removes the party buffs
  (`OnGoingHomeBuffCleanup`). Every other way a guest leaves goes through it: `HostedSituation.MakeGuestGoHome` is
  `MakeSimGoHome` + `RemoveGuest`, and the end-time path uses `MakeGuestGoHome`.
- [verified, `HouseParty.GetPartyOutcome`] The outcome is `mPartyMood / mNumberOfGuests`. With the guests still there left
  out, the party is scored on the early leavers only: Neutral when there are none, and usually Lame when there are, since
  each early leaver carries `HostedSituation.kPenaltyForEarlyDeparture` (-50).
- [verified, `NpcParty.AllHostsHaveLeft.Init`] NpcParty has the same loop (no `OnOver`); its guests miss the host liking
  change of `NpcParty.OnSimGoingHome`.

In game [inferred from the code]: the host leaves the lot (carpool, a trip to a community lot, a lot change) while guests
are still there. The party ends Neutral or Lame whatever the guests' mood, the guests' liking toward the host does not move,
and they keep the paused party buffs.

## Fix

A body swap of both `AllHostsHaveLeft.Init` methods (prefix, then EA's body). Before EA's body, each Sim still in `Guests`
(a copy, nulls and destroyed Sims left to EA's loop) is sent home the way EA's Init does it (`MakeSimGoHome(guest, false)`)
and then removed with EA's own `RemoveGuest(guest, false)`, the order of EA's `MakeGuestGoHome`. A guest who left `Guests`
in between is skipped. EA's body then finds `Guests` empty and runs its tail unchanged (`OnStartedPartyFinishes`, the
outcome and TNS, `OnOver`, `Exit`), now with every guest scored.

- Not "left early": the party ended for these guests, so `bLeftEarly` is false, as at the end-time path.
- Scope: every party and every Sim. It is EA's own end path; nothing is moved, skipped or faked. Player orders are not
  touched (the go-home push is EA's own).
- Default on: it restores EA's intended behavior (EA logic that never ran made to run, AGENTS.md / user rule 2026-12-21).
- Cost: runs once per party end; the hook goes in only when the switch is on at load.
- Unbounded worlds: per party, nothing tied to world size.
- Not changed: the Pulse can still set AllGuestsHaveLeft and then AllHostsHaveLeft in one pulse (docs/554 C1 first half);
  with this fix the second state scores no one twice because `Guests` is then empty.

## Counters

| Slot | Meaning |
|------|---------|
| 13420 | guests scored at a HouseParty host-left end |
| 13421 | guests scored at an NpcParty host-left end |
| 13422 | errors (EA's Init still runs) |
| 14170 | would: guests EA's Init left unscored with the switch off (14171-14179 spare) |

## Proof status

Built from code, not yet run in game. Forced repro `hostleftscore-force` (queue `tools/harness/queues/force-hostleftscore-1221.json`,
agent step `hostleftscore_force`): a townie HouseParty with 3 guests enters `AllHostsHaveLeft`, first with the switch off,
then on. Off shows mNumberOfGuests 0 and `would` (14170) counts the guests; on scores them all (13420) with errors (13422) 0.
`HostLeftScoreCheck result` writes the `hostleftscore result (switch on|off): ...` line to ts3native.log.

## Overlap

partyoutcome / partymotive (docs/554) are in the same class and chain fine (other methods). The kegleftover branch may also
swap `NpcParty.AllHostsHaveLeft.Init` (to add EA's OnOver); swaps on one method chain, and this prefix only empties
`Guests` before EA's body. NRaas and simler90: no patch of these states found (simler90 changes `HouseParty.OnStartedPartyFinishes`
only).
