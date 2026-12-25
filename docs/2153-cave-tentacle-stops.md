# 2153. An underwater cave's tentacle stops for good (cavetentacle)

2026-12-19. Static (decompiled C#, ilspycmd), built, default off, **not yet run in game**. Native code untouched. First listed as a lead in docs/582 (Pets and Island Paradise).

## 1. The bugs [verified, decompiled]

`UnderwaterCave.TentacleWaveUpdate` is the cave's own AlwaysPersisted alarm callback (also called from Explore and WooHoo in the cave). It removes its alarm first and adds a new one at the end of every path but one:

- a) When `StateMachineClient.Acquire(..., "UnderwaterCaveIdle", ...)` returns null it returns at once. No alarm is left, and `mTentacleWaveAlarm` keeps the removed handle, which is not `kInvalidHandle`, so `OnStartup` does not add it again either.
- b) The tentacle starts only while `mActorsReferencingMe` is empty. `Explore.AttemptToWarpDestinations` adds the actor to the destination cave's list before the tunnel dialog. When the player declines, EA sets `mDestinationToWarpTo` to null, so `Cleanup`, which removes the actor through that field, never reaches the destination cave. That cave keeps a Sim in its list and never waves again.

## 2. The fix

`cavetentacle` (`kCaveTentacle`, off; `CaveTentacle.cs`):

- `CtWaveHook` around `TentacleWaveUpdate`: when EA's call ends with the handle unchanged (only the early return does that), the alarm is added again with EA's interlude tunables (`kMin/kMaxTentacleWaveInterlude`), EA's callback, name and alarm type.
- `CtWarpHook` around `Explore.AttemptToWarpDestinations`: when the destination was a cave before the call and is null after it (the declined dialog), the actor is removed from that cave's list.

Object state only (EA's own alarm and list), no household or Sim data, so no `hh` twin. Caves already broken in a save keep their stale handle (fixing that would be a load-path change, out of scope).

Counters 10910-10913 (10914 spare): alarms added again / actors dropped / left to EA (off) / errors. Check: `Ts3Fixes.Fixes.CaveTentacleCheck` (decisions with controls, live members).

## 3. Repro

b) Two linked caves on an Isla Paradiso dive lot; Explore the first and decline the first-time tunnel dialog. Switch off: the destination cave never waves again (watch 1-2 sim days). Switch on: it keeps waving. Forced in one command by `cavetentacle-forced` (SIMULATED: EA's `AttemptToWarpDestinations` on two linked caves, its dialogs switched off, so the question answers itself with No, and the far cave's tentacle counted as quiet). a) The acquire failure cannot be forced from script; the rule is covered by the check. Overlap: none found in NRaas, simler90 or zoezoe (ErrorTrap's `DerefUnderwaterCave` only drops destroyed Sims from the list).
