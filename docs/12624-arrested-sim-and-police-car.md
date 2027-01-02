# 12624. An arrested Sim is deleted together with the police car (2026-12-31)

Status: proven in game on 2 January 2027 (run multi-28c, Sunset Valley) with the check of section "New check". The first test never had a passenger in the car at the moment it was removed (section "Test attempts"). Source `mods/ts3fixes/src/CopCarRider.cs`, check in `CopCarRiderChecks.cs`. No tuning file changes, nothing new in a save. Mutation run: skipped.

| Switch | Default | Counters (would / let out / errors) |
|---|---|---|
| `copcarrider` | on | 121050-121052 |

## What happens

An arrest at a workplace (`SimArrestSituation`: a Criminal caught at work) or for streaking (`CaughtSituation`) seats the Sim in the police car. When the officer is removed before the car arrives, or his action fails because he is reset, the situation ends, and `Dispose` calls `CopCar.Destroy()`.

`GameObject.Destroy` also destroys every object in the slots of what it removes. The car seats are slots, so the arrested Sim is destroyed with the car. The Sim can be one of the player's own.

The same happens to teens the police bring home after curfew or after a prank (`PoliceSituation.BringTeensHome`): they sit in the police car, and when the situation ends on the way (the officer is removed, or the police service is ended), `PoliceSituation.CleanUp` destroys the car with them in it.

`FreeVacationPickupSituation.Dispose` in the same game lets its passengers out before it removes the car, so EA knew the problem.

## The fix

Before the two `Dispose` methods run, every living passenger who is not the driver gets out (`Car.GetOut`) and is reset, which ends the wait in the car. He stands in the street and goes on with his day; the arrest is over.

Repair (1 Jan 2027): the same is done before `PoliceSituation.CleanUp`, but only for Sims in `PoliceSituation.Teens`. A caught burglar is meant to go away with the car and stays in it. The teen stands by the road, his part in the police situation has ended and his wait in the car is cleared. He is not sent home and not moved there: he goes on with his day, and a teen of the played family takes the player's orders.

Looked at and left alone: when the teens' home cannot be reached by land, `BringTeensHome.OnRouted` destroys the car as well, but in that case nobody gets into it: officer and teens go home by the game's own teleport, so nobody is lost there.

Not changed: a burglar on the ordinary way to the station, cars that take a Sim away on purpose (boarding school, passport trips, moving), and the driver.

How often an officer is reset on such a drive is not known. It has not been seen in a natural run.

## Test attempts (2026-12-31, runs solo-2328a to solo-2328d)

No verdict. The Sim was seated in the police car, but at the moment of the reset the officer was no longer busy with the drive (he ran `ArrestSimInRabbitHole`) and the Sim was out of the car. Four ways to hold the scene in place failed, so the case with a passenger in a car that is removed has not been shown, neither without the fix nor with it.

## New check (2027-01-02)

`copcarrider-force` no longer depends on a drive. Set up by hand: five test Sims, and the two situations, which are made empty and get only their officer, car and passenger. From the game: both police cars, the seats, the wait in the car, and the end of the situations when the officer is removed (`NotifyParticipantDeleted`, `Exit`, `CleanUp`, `Dispose`).

A teen and a grown Sim who is not one of the situation's teens (in place of a burglar) sit in one car, an arrested Sim (`SimArrestSituation`) in the other. Then both officers are removed.

- Switch off: teen and arrested Sim are both expected to be gone with the cars, BROKEN. If only one of them is gone, the answer is WRONG and the test fails.
- Switch on: both stand outside without a wait left, the teen walks at least 2 m on an order, and the grown Sim is gone with the car, FIXED. The goal of that order is more than 4.5 m away; if there is no such place, the answer is SETUP and proves nothing.

`CaughtSituation` (streaking) uses the same code and is not in the check.

### Result (2 January 2027, run multi-28c, Sunset Valley)

| | teen | arrested Sim | burglar |
|---|---|---|---|
| off | gone with the car | gone with the car | gone with the car, as the game means it |
| on | stands outside, no wait left, walked 3 m on an order | stands outside, no wait left | gone with the car, as the game means it |

No errors counted. The officers were removed by the check, a real drive was not seen.
