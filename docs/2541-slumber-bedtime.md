# 2541. Slumber party bedtime after midnight (slumberbedtime, 2026-12-21)

Status: built from code, NOT RUN in game. Switch `slumberbedtime` (tuning `kSlumberBedtime`), **default ON**: it restores
EA's intended behavior (EA's own bedtime alarm fires when EA's clamp means it to). Source
`mods/ts3fixes/src/SlumberBedtime.cs`, check `Fixes.SlumberBedtimeCheck run|result` (`SlumberBedtimeChecks.cs`).

## What goes wrong

- [verified, decompiled `SlumberParty.OnHappening`] when the first guest arrives, the bedtime alarm is set to
  `Clamp((kHourForSleep - Hours24) * 60 - Minutes60, 0, 1440)` minutes, `kHourForSleep` = 22. The clamp to 0 means
  "already past bedtime: now".
- [verified, decompiled `PartyPickerDialog`] slumber parties may start only between 18:00 and 23:00, so the first guest
  often arrives after midnight. There the subtraction does not wrap: at 00:30 the alarm is 1290 minutes away, at 22:00 the
  next day.
- [verified] `CheckIfGuestsNeedToGoHome` sends guests home the next day after `kHourToGoHome` (7), which comes first. The
  host is never sent to sleep, guests never go to bed, and the stay-the-night bonus or not-enough-beds penalty never
  applies.

## Fix

After EA's `OnHappening`, when `Hours24 < kHourToGoHome` (the party night, after midnight) and EA's formula did not
already give 0, the alarm EA just added is removed and the same alarm (callback `MakeHostStartSleeping`, name, type
`AlwaysPersisted`, owner the party) is added at 0 minutes, which is what EA's clamp gives any arrival from 22:00 to
midnight. EA's tunables are read, not changed. The party picker's 18:00-23:00 window means a Happening before 07:00 can
only be that party night.

Scope: all Sims (EA bug fix; the host, usually a household child or teen, gets EA's own bedtime push). No teleport, fake
or save change beyond EA's own persisted alarm. Cost: one hook, once per slumber party.

## Counters

| Slot | Meaning |
|------|---------|
| 13410 | bedtime alarm moved to now |
| 13411 | errors |

## Proof status

Not run in game. Offline: build, `SlumberBedtimeCheck run` rows, repo self-checks. Forced repro to run later: throw a
slumber party for 23:00 and set the clock so the first guest arrives at 00:15 (or force `OnHappening` at 00:15). Read the
time left on `kBedTimeAlarm`: about 1305 minutes off, 0 on (13410 counts); the host then gets `SlumberPartySleep` and the
guests the go-to-bed push.
