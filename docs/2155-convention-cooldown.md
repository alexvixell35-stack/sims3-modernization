# 2155. Convention cooldown stuck after a trip (`conventioncooldown`, `conventioncooldownhh`)

Built 2026-12-19 from static code (ilspycmd, Roslyn sib-shapes scan of the Showtime code). Built, not run in game. Both switches default off.

## Bug [verified, decompiled]

`FortuneTellerCareer.OnConventionCompleted` (Supernatural, Scam Artist top level) and `GameDeveloperCareer.OnConventionCompleted`
set a saved career flag (`mPsychicConventionOnCooldown`, `mGameConventionOnCooldown`) and add a 2-day `AlwaysPersisted` alarm with
`OwnerSim.AddAlarm`. The Sim object owns that alarm (`GameObject.AddAlarm` uses `AlarmManager.Global` for a Sim). Its callback,
`CompletePsychicConventionCooldown` / `CompleteGameConventionCooldown`, is the only code that clears the flag.

`AlarmManager.OnDispose` drops every alarm of a disposed object, but the career outlives the Sim object.
`GameStates.ImportTravellingHousehold` destroys the household's Sims and builds them again on the return from a trip, so a
trip (or any other re-creation of the Sim object) inside the 2 days leaves the flag true with no alarm to clear it.

The show venue's "Hold Psychic Convention" and "Hold Game Convention" (`ShowVenue+HoldPsychicConvention`,
`ShowVenue+HoldGameConvention`) read the flag in `Definition.Test` and `BeforeEnteringRabbitHole`. From then on they stay
greyed out with "on cooldown" for the rest of the save.

## Fix

The two getters (`PsychicConventionOnCooldown`, `GameConventionOnCooldown`) run EA's body. When it returns true, the fix reads
the owner Sim object's pending alarms in `AlarmManager.Global` (its owner index). If none of them has this career's
`Complete*ConventionCooldown` as its callback, EA's own callback runs, which clears the flag, and the getter returns false. A
cooldown that still has its alarm is untouched. Anything unknown keeps EA's value: an owner Sim that is not instantiated, or an
alarm table that cannot be read. Rule: `ConventionCooldownCore.Stale`.

A stale flag is cleared when it is next read, so a trip ends the remaining cooldown at once. EA keeps no start time, so the
remaining time cannot be restored.

The flag is saved career data, and only player Sims hold conventions. So `conventioncooldown` alone changes only Sims outside
the household; `conventioncooldownhh` adds household Sims (CLAUDE.md, save-data exemption).

Counters (`fixes-10950`): [10950] stale cooldowns cleared, [10951] stale cooldowns left (switch off or Sim out of scope),
[10952] errors. `kCounterSlots` 11000.

## Checks

- `node tools/selftest/conventioncooldown/run.ts`: 10/10, with EA keeping the flag as the mutant.
- In game, not run yet. Repro: a Scam Artist (Fortune Teller level 10) holds a psychic convention, the household travels
  within 2 sim days and comes back. With the switches off, the interaction stays greyed "on cooldown" for good. With both on,
  it is available and 10950 is +1. The Game Developer version is the same.

## Sibling (not built, Late Night)

`CelebrityManager.SetDeflectScandalCooldown` keeps the handle of an `OwnerSim` alarm, and `CanDeflectScandal()` tests that
handle against `kInvalidHandle`. The same disposal leaves a handle with no alarm behind it, so Deflect Scandal stays greyed out
for good. A fix would treat a handle that is missing from `AlarmManager.Global` as invalid. `celebalarmnull` (docs/588, Batch588Logic.cs) covers
a different throw in the same method.
