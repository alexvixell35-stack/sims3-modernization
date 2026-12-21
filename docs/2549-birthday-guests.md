# 2549. Birthday party guests due to age up are never birthday Sims (bdayguests, 2026-12-21)

Status: built from code, NOT RUN in game. Switch `bdayguests` (tuning `kBdayGuests`), default ON: it restores EA's intended behavior. Source
`mods/ts3fixes/src/BdayGuests.cs`, check `Fixes.BdayGuestsCheck run|result` (`BdayGuestsChecks.cs`).

## EA bug

- [verified, decompiled `BirthdayParty`] the constructor calls `FindBirthdaySims` and `SetBirthdayTopic`.
  `FindBirthdaySims` loops `Host.Household.Sims`, then `Guests`, adding each Sim whose `SimDescription.IsDueToAgeUp()`
  is true to `mBirthdaySims`; `SetBirthdayTopic` gives each of them the "Birthday" active topic.
- [verified, decompiled `HostedSituation` / `HouseParty`] at construction `Guests` (`List<Sim>`) is empty: the
  `HostedSituation` constructor stores only `GuestDescriptions`, and the only `Guests.Add` in `HouseParty` is in
  `Prepare.TimeToInviteGuests`, which runs later (alarm before the start time). Nothing adds guests to `mBirthdaySims`
  afterwards.
- Effect [verified code, inferred play]: a guest whose birthday is due at the party gets no Birthday topic (the guests'
  Announce Birthday and Birthday Congratulations socials need it), and `BirthdaySims.Contains` is false for them (a dream
  and promise check and a challenge read it).

## Fix

A swap of `HouseParty.Prepare.TimeToInviteGuests` (method-body swap with an original stub). After EA's body, when the
party is a `BirthdayParty`, EA's own guest loop runs on the guests now in `Guests`: a guest not yet in `mBirthdaySims`
whose `IsDueToAgeUp()` is true is added and gets `ActiveTopic.AddToSim(sim, "Birthday")`, the call `SetBirthdayTopic`
makes. EA's test is used unchanged, elders included (EA's constructor tests household elders the same way).

- Scope: all Sims (EA logic that never ran; no teleport, fake or save change beyond what EA itself writes for household
  birthday Sims).
- Cost: the hook goes in only when the switch is on at load; one pass over the guest list per party.
- Unbounded worlds: per-party work only.

## Counters

| Slot | Meaning |
|------|---------|
| 13478 | guests made birthday Sims |
| 13479 | errors |

## Proof status

Not run in game. Offline: build and the source checks. Force test to run later: make a guest due
(`AgingYearsPassedSinceLastTransition` = stage length by reflection), throw a birthday party with that guest invited and
let the invite step run. `BdayGuestsCheck run`: off, 1 guest due but not a birthday Sim; on, 0, 13478 counts 1, and the
guest has the Birthday topic.

## Overlap

`birthdayagerecord` (docs/615 §3) fixes `BirthdayParty.OnAgeTransition`, a different defect in the same class. Nothing
found in NRaas or the third-party core mod for this loop.
