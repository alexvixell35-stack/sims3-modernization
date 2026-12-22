# 11502. nearvenue leaves the player's place alone (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/NearVenue.cs`, checks in `NearVenueChecks.cs`. Part of the hook of
`nearvenue`; the switch is asked at each score. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

- `kNvMinFactor` is ours (0.1). EA's 2000 is in `MetaAutonomyTuning.GetIntensity`, for the lot of the selected Sim.
- The lists: `nearvenue` keeps, per Sim and kind of venue, the open lots and their weights. It kept the last four. A town has more kinds than that and the lots come in mixed order, so in the old runs nearly every question built its list anew: 385 lists for 401 questions, 263 for 264 (counters 1440 and 1431). Each list walks over all lots and asks EA's opening test.
- Now the lists of the running search are kept: same Sim, same place, within one sim-minute. 102033 counts the lists used again. The answers are the same, except that a venue which opens or closes within that minute is seen up to a minute later. No switch: a rewrite of our own code.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `nearvenueplayer` | on | 102030 / 102031 / 102032 | the lot where a Sim of the household is, or goes to, never loses pull because another lot of its kind is nearer |

102033-102039 are spare.

## nearvenueplayer

- Cause: a fault of ours: nearvenue makes the place where the player is less attractive. EA gives the lot of the selected Sim a pull of 2000 so that it fills up; nearvenue multiplies it by distance against lots of the same kind, down to a tenth.
- When: The family goes to the far park and the townies fill the near one.
- Fix: such a lot keeps EA's score when the factor would lower it. A Sim of the household counts by EA's own test, `IsActorHereOrComingHere`. Other lots keep their factor, and a raise stays a raise.

## Overlap

- `nightlifestay` (fix/nighttown1222) hooks the same method; the hooks stack.
- simler90's core mod leaves this method as EA has it.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
