# 12624. An arrested Sim is deleted together with the police car (2026-12-31)

Status: built from code, NOT PROVEN: the test never reached the drive (section "Test attempts"). Source `mods/ts3fixes/src/CopCarRider.cs`, check in `CopCarRiderChecks.cs`. No tuning file changes, nothing new in a save. Mutation run: skipped.

| Switch | Default | Counters (would / let out / errors) |
|---|---|---|
| `copcarrider` | on | 121050-121052 |

## What happens

An arrest at a workplace (`SimArrestSituation`: a Criminal caught at work) or for streaking (`CaughtSituation`) seats the Sim in the police car. When the officer is reset or removed before the car arrives, his action fails, the situation ends, and `Dispose` calls `CopCar.Destroy()`.

`GameObject.Destroy` also destroys every object in the slots of what it removes. The car seats are slots, so the arrested Sim is destroyed with the car. The Sim can be one of the player's own.

`FreeVacationPickupSituation.Dispose` in the same game lets its passengers out before it removes the car, so EA knew the problem.

## The fix

Before the two `Dispose` methods run, every living passenger who is not the driver gets out (`Car.GetOut`) and is reset, which ends the wait in the car. He stands in the street and goes on with his day; the arrest is over.

Not changed: cars that take a Sim away on purpose (boarding school, passport trips, moving), and the driver.

How often an officer is reset on such a drive is not known. It has not been seen in a natural run.

## Test attempts (2026-12-31, runs solo-2328a to solo-2328d)

No verdict. The Sim was seated in the police car, but at the moment of the reset the officer was no longer busy with the drive (he ran `ArrestSimInRabbitHole`) and the Sim was out of the car. Four ways to hold the scene in place failed, so the case with a passenger in a car that is removed has not been shown, neither without the fix nor with it.
