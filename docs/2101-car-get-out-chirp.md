# 2101: Owned car get-out chirp never made (`carchirp`)

2026-12-19. Static (decompiled code), built, not yet run in game. Switch `carchirp` (tuning `kCarChirp`, default off),
counters 10048-10050, check `Ts3Fixes.Fixes.CarChirpCheck`, repro `car-chirp`. Source: `mods/ts3fixes/src/CarChirp.cs`.

## Bug [verified, decompiled]

- `CarOwnable.Release(bool)` (a Sim gets out and the car is put away) starts `mGetOutChirpSound`, the key-fob chirp each
  model names through `GetOutChirpSoundName` (`veh_keys_car_close_sedan`, `_sports`, `_van`, `_hatch`, ...).
- The sound is made only in `CarOwnable.CreateSound` (called from `OnStartup` and `ImportContent`):
  `if (mGetOutChirpSound == null && !Objects.IsValid(ObjectId))`. The ObjectId test is inverted: a car in the world has a
  valid ObjectId in `OnStartup`, so the sound is never made, `Release` finds null and the chirp never plays.
- EA's own sibling, `Car.CreateSound` (the base class, same name and the same two call sites), tests
  `Objects.IsValid(ObjectId)` and works: car engine sounds play.

Player effect: owned cars never play their lock chirp when the driver gets out (the get-in chirp, made separately in
`PlayChirp`, works).

## Fix

A body swap of `CarOwnable.Release`: with `carchirp` on, when the car's `mGetOutChirpSound` is null and its ObjectId is
valid, make `new ObjectSound(ObjectId, GetOutChirpSoundName)` (what `CreateSound` meant to do), then run EA's body, which
starts it. EA's `Dispose` stops and frees it as before. `Release` is the only reader, so cars loaded before the switch
was read are covered too. Sound only: no Sim, household or save data changes, so there is no `hh` variant.

After EA's body the sound's number (`Sound.mHandle`) is cleared (2027-01-01). The sound object is saved with the car, and at
loading the game starts every saved sound that has a number again (`Sound.PersistPostLoad`), so with the first version every
owned car that had been used once chirped at each load. The object stays, because its finalizer would stop the chirp.

Counters: 10048 chirp sounds made, 10049 numbers cleared after the chirp was started, 10050 errors.

## Check and repro

`CarChirpCheck run`: the make decision with controls (sound already there, invalid ObjectId: left alone), plus a live
count of owned cars in the world without the sound. Off: `verdict: BROKEN`; on: `verdict: FIXED`.
In game: own a car, drive away and back; with the switch on the model's chirp plays as the driver gets out and 10048
rises.

## Mod overlap

None found: NRaas ErrorTrap (`DerefCarOwnable`) and MasterController (`CarOwnableCustomReset`) and simler90's changed
`CarOwnable` methods (`Park`, `DoReset`, `OnRouteFinished`, `OnReservingSimDisposed`) do not touch `CreateSound` or
`Release`.
