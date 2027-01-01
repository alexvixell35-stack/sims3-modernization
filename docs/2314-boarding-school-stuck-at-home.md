# 2314. A Sim at home who is still enrolled at boarding school

Switch `boardstuck`, on by default. Code: `mods/ts3fixes/src/BoardStuck.cs`.

## What the player sees

A Sim stands at home, but the game still counts them as a boarding school pupil (Generations). They cannot get a job and have no town school.
The phone cannot take them out of the school, because it only offers pupils who are away. A birthday does not help either. If the school had
taken their inventory, it stays gone. Players report this on the EA forums.

## Cause

EA frees a pupil only when they are away: the phone call and the age-up both look for pupils without a body in the world. The job checks
(`Career.FindJobTest`, the rabbit hole's job test), `SimDescription.AssignSchool` and trips refuse everybody who is enrolled. So a pupil who is
at home has no way out.

How a pupil gets into this state in normal play is not known. The code shows the dead end, not the way in. `boardreload` (#2364) covers one
possible way, a save while the school's car is under way.

## Fix

After a world load, the fix looks for Sims who are at home, enrolled, and not being picked up. They count as stuck when the school already took
their inventory, or when no pick-up is scheduled any more. Half a sim hour later they are taken out of the school with EA's own call. EA's call
destroys what the Sim carries before it gives back the stored things, so what they carry goes into the family inventory first. Children and
teens get a town school. A pupil who still waits for the car keeps the place. The fee is not paid back.

## Test

`boardstuck-force`, Steam 1.67, NRaas mods and simler90's core loaded. The state is made by the test. Each half saves and loads the game.

| Sim at home | off, after a load | on, after a load |
|---|---|---|
| teen, no pick-up scheduled | at boarding school, no town school | town school |
| grown-up, the school has their inventory | at boarding school, no job possible, stored item missing | free, may look for a job, stored item back, newer item in the family inventory |
| teen, pick-up tomorrow | at boarding school | at boarding school |
