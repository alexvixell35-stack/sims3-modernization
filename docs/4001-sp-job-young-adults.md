# 4001. Story progression jobs skip young adults (spjobya, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `spjobya` (tuning `kSpJobYa`), default ON (EA bug fix).
Source `mods/ts3fixes/src/SpJobYa.cs`, check `Fixes.SpJobYaCheck run|result` (`SpJobYaChecks.cs`).

## The bug

- [verified, decompiled `GetJob`, `LeaveJob`] The factories build "Get Job (Adult)", "Quit Job (Adult)" and
  "Get Fired (Adult)" with the age `CASAgeGenderFlags.Adult`. Each action's `SimSearchContext.IsValid` tests
  `(sim.Age & age) != 0`, so a young adult never matches.
- [verified, decompiled `Demographics.AdultEmploymentRate`] The demographic behind these keys ("Adult_Employment")
  counts `YoungAdult | Adult`, both in its value and in the changes it predicts for an action.
- Result: story progression never gives an unemployed NPC young adult a job, and never makes an employed one quit or
  get fired. NPC young adults enter the job market only when they age up, and the hires the employment error asks for
  all go to adults. There is no "(Young Adult)" key that could cover them.
- [verified, decompiled simler90 core mod copy] The core mod's factories pass the same value (32 = Adult). Its
  `GetJob+SimSearchContext.IsValid` and `ChooseRandomCareer` are its own; they are not touched (see Fix).

## Fix

A swap of `CreateAction` on `GetJob+Factory` and `LeaveJob+Factory` (the same IL in EA's assembly and in simler90's).
For the three Adult keys it builds the action through EA's own constructor with `YoungAdult | Adult`, the stages EA's
demographic counts. Every other key goes to EA's factory unchanged, and so does any key while the runtime switch is off.

- The Sim search, the career choice and `Execute` stay EA's (or the core mod's, which then runs with the wider age).
- The active and travel households stay excluded by EA's selector; protected Sims too (these are minor actions, as in EA).
- No EA tuning value changes. The game stays the same, with young adults now part of NPC employment.
- Cost: one constructor call through reflection per Adult-key action built (about 10 per story round).
- Unbounded worlds: no change to the search; nothing tied to world size.

## Counters

| Slot | Meaning |
|------|---------|
| 37610 | would: an Adult key built with EA's Adult-only age (runtime switch off) |
| 37611 | fixed: built with YoungAdult or Adult |
| 37612 | errors (EA's factory used) |
| 37613 | of 37611, actions that picked a young adult |

## Proof status

Forced repro `spjobya-force`, queue `tools/harness/queues/force-spjobya-1222.json`. The agent step `spjobya_force` calls
EA's two factories (the call `StoryProgressionService.CreateActionInternal` makes) up to 300 times per key and reads the
Sim each built action picked; nothing is executed. Off must show no young adult picked and `would` 37610 up, on must show
a young adult picked, `fixed` 37611 and 37613 up, errors 37612 at 0. Built from code, not yet run in game.
