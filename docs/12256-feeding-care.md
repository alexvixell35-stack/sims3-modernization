# 12256: the social worker and hunger at school

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/FeedingCare.cs`, checks `FeedingCareChecks.cs`,
repros `ForceFeedingCareHandlers.cs`. No tuning value changes, no numbers of our own. Counters are would / fixed / errors.

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `socialwarnwho` | on | 115370 / 115371 / 115372 | the check after the social worker's warning is about the child or pet that was warned about |
| `teenschoolstarve` | on | 115373 / 115374 / 115375 | a teen does not starve during lessons, as EA already has it for an adult at work |
| `socialsecondlook` | off | 115376 / 115377 / 115378 | the social worker looks again when he arrives |

115379-115399 are spare.

## socialwarnwho

- Cause: `Household.SetSocialWorkerTrigger` warns about one child or pet and starts an alarm (4 hours, 2 with a daycare workday; shipped).
  Until then nobody else gets a warning. `TriggerSocialWorkerForChildAbuse` then asks whether anybody at all is below a limit.
- When: the player is warned about the dog and feeds it. Ten minutes before the time is up a toddler gets hungry. No warning, and the
  social worker is called.
- Fix: the Sim of the warning is remembered. When he is all right at the check and somebody else is below a limit, EA's
  `SetSocialWorkerTrigger` runs for that one: EA's text, EA's time. When he is still below a limit (or again), EA's check runs.
- It is about the Sim, not the need: warned about hunger and now lonely counts as still neglected.
- The memory is not saved. After a load without it EA's check runs. The alarm handle and the time tell a record of another save apart.
- Not changed: once the social worker is called for a child who was warned about, `Init` still takes all children, and the pets too when
  one of them is below its limit at that moment, warned about or not.

## teenschoolstarve

- Cause: `Motive.MotiveDistress` lets nobody starve who is at work and inside the building, but asks `Sim.Occupation` only. A teen's
  school is `Sim.School`. Children never starve (EA's test for teen or older).
- Hunger does fall at school: the shipped entry of `GoToSchoolInRabbitHole` has no output for hunger, so the normal decay runs. EA fills
  hunger half way through the day (`Career.HungerSolverAlarmHandler`), for school as for work. A teen who arrives very hungry gets to the
  end before that.
- What `KillSim` does: it is queued at the highest priority and never looks at hunger again. The school's wait ends only when the stage
  is complete. So, from the code, the teen can also die at the school door in the afternoon, after EA has filled his hunger at noon. Not seen in game.
- Fix: the same rule for `Sim.School` while he is inside. Everything EA tests before that line (pregnant, simbot, on the road) stays EA's.
  After lessons nothing protects him, as after work.
- EA lets an NPC die only while a played Sim is on the same lot (`Sim.CanBeKilled`). So this is about teens of the played household, and other
  teens only while a played Sim is on the school's lot.
- University classes were not looked at: a degree is an `Occupation`, so EA's own line applies to it.

## socialsecondlook (off)

- What EA does: who is taken is decided when the visit is made. The worker then waits, drives, and at the door only looks whether they are
  still children. A child fed while he was on his way is taken.
- **EA may have meant this as a penalty** for letting the four hours pass, so the switch is off.
- With it: at the door EA's own question is asked again, separately for children and pets: one below a limit is enough for all. A group that
  is all right comes off the list and EA's own path for "nobody to take" runs: he scolds an adult and leaves. EA's bubble
  "treated poor" belongs to the taking and does not appear; the talk does. With nobody at home to scold he leaves at once.
- EA stops the aging of everybody on the list when he is called. Those who stay are given back to EA's `AgingManager`.
- The adults keep the moodlet EA gave them for the call.
- Left to EA: pick-ups that are no punishment, a home without teens or adults, a daycare workday on the lot, and a worker who never
  reaches the lot (after three tries EA takes the children from a distance).

## Not built

- `hayscatteragain`: `hayscattertime` (docs/587, `EpBatch5bLogic.cs`, on by default, already released) sets the time back after each pile.

## Overlap

- `daycaresocialnull` and `hhalarmactive` swap the same check. Each calls the one below it, so the order does not matter: they handle a
  daycare child without a Sim and a household that is no longer played, where this fix leaves the check to them.
- `showerpee` swaps `MotiveDistress` too and only acts on the bladder.
- `socialworkeronlot` puts off `RouteToLot.Init`, `socialteen` works inside `VerifyChildren`, `takenaging` gives everybody of the visit
  back to the aging manager at its end (EA's method ignores one it has already).
- simler90's core mod replaces none of the four methods swapped here (docs/data/mod-method-diff.csv). It does change `WaitToRoute.Init`
  and `MoveSimDescriptionToNewHousehold`; its players see the same faults.

## Repros

`socialwarnwho-force`, `teenschoolstarve-force`, `socialsecondlook-force`; queues `force-<switch>-1223`. Nobody is taken away and nobody
dies: the service call and the death order are taken back in the same tick, and `socialsecondlook-force` runs only the second look, on a
visit made for the test. So the way from the door to "he scolds and leaves" is not covered by a repro.

`teenschoolstarve-force` is SIMULATED: a teen gets the marks EA's rule reads (inside a building, a school that is on, a played family) for one call of
EA's `MotiveDistress`. That proves the rule, not a whole school day.

Game runs: 2026-12-23 and 2026-12-24 gave no verdict for it. The test asked `CanBeKilled` of an NPC teen, and EA says no without a played Sim on the lot.
Missing children for the other two are made for the test and taken away again.
