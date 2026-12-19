# 2141: the time portal intro retries when there is no active home lot (portalintroretry)

Status: built 2026-12-19 from code (ilspycmd), offline self-check, not run in game. Default off.
Switches: `portalintroretry` (`kPortalIntroRetry`) and `portalintroretryhh` (`kPortalIntroRetryHh`); both must be on.
Code: `mods/ts3fixes/src/PortalIntroRetry.cs`, rule `PortalIntroRetryCore.cs`, self-check `tools/selftest/portalintroretry`.
Counters: [10710] intro retries armed, [10711] errors (EA's body ran). Slots 10712-10719 spare.

## Bug [verified, Sims3GameplayObjects `TimePortal`]

The Into the Future intro (the portal that lands at the active household's mailbox) runs from a non-persisted alarm:
`PostWorldInit` arms `SetupIntroAlarm`; while `CanRunIntroSpawn` is false it re-arms itself every 10 sim-minutes, and
when it is true it queues `TrySpawnTimePortal`. That method:

1. calls `ClearIntroAlarm()` (the retry alarm is gone);
2. marks the intro done if a portal is already on the active home lot, or re-arms if the intro may not run yet;
3. creates the portal out of world, then reads `Sim.ActiveActor?.LotHome` and **returns when it is null**.

At step 3 nothing is re-armed and `sPortalIntroCompleted` stays false, so the intro does not come back until the
next world load, and the new portal object is left out of world. Reach: the alarm fires while there is no active Sim
or no active home lot (for example during a household switch). Found in the docs/572 EP11 pass ("portal intro
stopping for the session"), parked there.

## Fix

With both switches on, before EA's body: when no portal is on the active home lot, the intro may run, and there is no
active home lot (exactly the case where EA would reach step 3's early return), EA's own retry is armed the way
`SetupIntroAlarm` arms it when it cannot spawn yet (`ClearIntroAlarm`, then 10 sim-minutes, "RepeatSpawnPortalAlarm",
`NeverPersisted`, kept in `sRepeatUntilSpawnedAlarm`) and EA's body is skipped, so no portal is created out of world.
In every other case, on a missing member (not patched), or on an error, EA's body runs unchanged. No EA value is
changed; no load-path code is touched.

The portal goes to the active household, so the household switch is needed too.

## Check

Offline: `node tools/selftest/portalintroretry/run.ts` (EA's five branches as cases).
In game (not run): an EP11 save before the intro; make the intro alarm fire with no active Sim (for example the
Debug_SpawnPortalIntro cheat during a household switch). Off: no retry this session; on: counter 10710 and the portal
lands 10 sim-minutes after a household is active again.
