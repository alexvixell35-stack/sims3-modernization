# 2131. A baby animal nearby stops every streak (streakpets, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `streakpets` (tuning `kStreakPets`), default ON because it restores EA's
intended behavior. Source `mods/ts3fixes/src/StreakPets.cs`, check `Fixes.StreakPetsCheck run|result`
(`StreakPetsChecks.cs`), forced repro `streakpets-force` (queue `tools/harness/queues/force-streakpets-1222.json`).

**Gameplay change, stated plainly:** with the switch on, a Sim can streak with a puppy, kitten or foal around. A human
child or teen within the radius still stops the streak, exactly as EA wrote it.

## What EA's code does

- [verified, decompiled `Sims3.Gameplay.Actors.Sim+Streak`] `Run` starts with a world query for every Sim object within
  `kRadiusToCheckForTeens` (tunable, shipped 40 m) around the actor. At the first one whose description is teen or below, the actor
  plays the Inappropriate reaction at it and `Run` returns true: no outfit change, no Streaker moodlet, no message.
- [verified] That world query returns animals, and a puppy, kitten or foal has the Child age, so it is "teen or below".
- [verified] The other kid checks of the same interaction are human-only: the Definition's Test and the streak loop use
  `Lot.IsTeenOrYoungerOnLot` (the lot's human Sim list) and the `CheckForChild` broadcaster uses EA's default (human)
  reaction filter. So the Test offers the interaction with a puppy on the lot and only `Run` refuses, silently.
- [verified, decompiled `SocialTest.FindATeenOrBelowWithinRadius`] The nude-sketch kid check has the same hole, smaller:
  its same-lot part reads the lot's human Sim list, its "outside, other lot" part uses the world query, so an animal that
  is outside and not on the asked lot counts as a kid.

In play: a household with a puppy, kitten or foal (or a neighbour's, or a stray within 40 m) can never streak; the Sim
just plays a disapproving reaction at the animal.

## Fix

- `Sim+Streak.Run` (body swap with a stub): before EA's body the hook runs the same query. When the only teen-or-below
  Sims in the radius are animals, EA's own `Run` runs with its radius field shrunk to nothing for that call, so its kid
  loop finds nothing and the streak goes on by EA's code. The field is read once, in the first statement of `Run`, before
  anything can yield; the hook sets it before every call (EA's value when there is a human kid or no kid at all) and puts
  EA's value back when `Run` returns, so no other reader depends on it. No EA tuning value changes: the tunable keeps its
  value for every human case.
- `SocialTest.FindATeenOrBelowWithinRadius`: when EA's pick is an animal, the first human that EA's own rule for that part
  of its list accepts (teen or below, valid object, outside, not on the asked lot) is returned instead, or null.
- Applies to all Sims. It never blocks or redirects a player order: it only removes a silent refusal.
- The hooks go in only when the switch is on at load. With the switch flipped off at run time the hooks keep EA's result
  and count the case as "would".

## Counters

| slot | meaning |
|---|---|
| 28600 | would: only baby animals in the radius, runtime switch off, EA's refusal kept |
| 28601 | fixed: the streak (or the sketch check) was let through |
| 28602 | errors |
| 28603 | spare |

## Forced repro

`streakpets-force` (agent step `streakpets_force`, `mods/ts3agent/src/plugin/Handlers/ForceStreakPetsHandlers.cs`):
setup picks a grown human Sim on a normal lot with no human kid on the lot or within EA's radius (read from the tunable; the first version used 30 m, so a
kid at 35 m would have voided the arm) and makes sure a baby animal is within it (a puppy made with EA's `GeneticsPet.MakeRandomPet` in a townie household if none is there); trigger queues
EA's own `Sim.Streak` on that Sim; read reports the counter deltas. Off arm: would 28600 up, verdict BROKEN. On arm: fixed
28601 up, verdict FIXED. Errors 0. Not run yet.

## Siblings looked at

- `Pool.CanSkinnyDipAtLocation` reads the lot's human Sim list: no hole.
- `Lot.IsTeenOrYoungerOnLot`: human list, no hole.
- A larger or streamed world changes nothing here: the work is one radius query per streak.
