# 12325: singing at a karaoke machine teaches the singing skill without the singer career

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/SingingSkill.cs`, checks `SingingSkillChecks.cs`,
repros `ForceSingingSkillHandlers.cs`. No tuning value, no skill data and nothing in the career changes; no numbers of our own, but `singfast` uses
EA's stage speed for karaoke, which is our choice.
Counters are would / fixed / errors.

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `karaokeskill` | on | 117026 / 117027 / 117028 | a Sim who sings alone gets the singing skill first, so that EA's own gain counts |
| `duetskill` | on | 117029 / 117030 / 117031 | the duet gives both singers the singing skill at the rate of EA's "Sing with" order |
| `singfast` | on | 117301 / 117302 / 117303 | both gains run at the speed of EA's stage order; our choice, off = EA's karaoke speed |

117032-117055 are spare.

The report: "you can't increase the skill to sing without your Sim being in the profession. Even with cheats."

## The skill

`SkillNames.Entertainer`: hidden, 10 levels, teen to elder. Its only text is the name, and the name is "Singer Career". It has no
description and no icon. `PerformanceCareer` adds it when a Sim takes the job.

## karaokeskill

- Cause: the shipped tuning of `KaraokeMachine.SingAlone` lists `SkillEntertainer` 10 (steady gain). `Run` adds only the Karaoke skill,
  and `SkillManager.StartSkillGain` does nothing for a skill the Sim does not have.
- Fix: when `StartSingingSolo` has said yes, the skill is added, for ages that EA's `SkillManager.SimCanLearnSkill` allows. EA begins,
  counts and ends the gain itself.
- Robots, service Sims and visitors: as EA does for the Karaoke skill in the same order, nobody is left out. A robot needs the musician
  chip for the order; without the chip that lets robots learn, EA's `AddPoints` refuses the points.

## duetskill

- Cause: the tuning of `SingWith` lists `SkillEntertainer` 10 too, but its `Run` only starts a `Sing` order for both Sims and never
  begins the updates of its own list. `Sing` lists only the Karaoke skill, fun and social. A duet teaches singing to nobody, singers
  in the career included.
- Fix: each singer's `Sing` order gets one more update, with the entry from the loaded `SingWith` tuning, right before EA begins the
  others. It is in the order's own list, so `EndCommodityUpdates` and `Cleanup` end it with the rest: end of the song, cancel, reset,
  partner gone.
- The other values that `SingWith` lists and never uses (fun 40, social 25) are left alone: `Sing` has its own.
- That EA wants the duet to teach singing is read from this list only; both files are marked "First Pass Tuning".

## singfast

- What it does: the singing skill grows at the rate of EA's stage order for singers (`SingerCareer.PerformSong`: 34.8 points an hour in the
  shipped tuning) while a Sim sings at the karaoke machine, alone or in a duet, with or without the career.
- **This is our choice, not EA's.** EA gives karaoke 10 an hour. The speed is EA's stage speed, borrowed for karaoke. `singfast` off brings
  EA's karaoke speed back.
- The rate is read from the loaded tuning per song. If a mod removed that entry, or it is not higher than the karaoke rate, nothing changes.
  The Karaoke skill keeps its own rate.
- Alone: right after EA begins the updates (`StartAudio`, no pause between), EA's own `AlterSkillUpdateMultiplier` raises the multiplier of
  the running update. In a duet `duetskill` begins its update with that multiplier.
- The end: EA keeps the multiplier per order, and `EndSkillUpdate` subtracts entry times multiplier, the same amount that was started. So
  the end of the song, a cancel, a reset and a partner who is gone stop all of it, also when the switch was changed during the song. A
  changed switch counts from the next song on.
- Traits, moodlets and the fairy bonus are applied later, when points are added, so they count once, as before.
- It needs the skill: with `karaokeskill` off, a Sim without it still gets nothing alone; with `duetskill` off, a duet gives nothing.

## How long it takes


Game hours of singing, before traits and moodlets, from the shipped points per level (400, 500, 600, 800, 1000, 1200, 1500, 1800, 2100, 2500):

| Up to level | Points in all | `singfast` off (EA's karaoke, 10 an hour) | `singfast` on (EA's stage speed, 34.8 an hour) |
|---|---|---|---|
| 1 | 400 | 40 | about 11.5 |
| 2 | 900 | 90 | about 26 |
| 3 | 1500 | 150 | about 43 |
| 10 | 12400 | 1240 | about 356 |

One song is three segments of 15 minutes plus its animations.

## Even with cheats

- EA's cheat order "Add Skill Or Set Skill Level" on a Sim (`DEBUG_AddSkillOrSetLevel`) lists the skill, in green because it is hidden,
  as "Singer Career". It adds it to any Sim and sets the level; no step asks for the career.
- That players with cheats on are offered this order in the game was not traced; only the order's own steps were read.
- Nothing lowers it when the Sim joins or leaves the career, or on load. `AddElement` returns the skill the Sim already has, and
  `PerformanceCareer` reads its level.
- The level cannot be seen: hidden skills are not in the skill panel. A switch that shows it was left out, because the skill has no
  icon and no description in the game.

## What else changes

- A Sim who has the skill is drawn a little more to orders that teach it, and to big show venues, which list it.
- EA lists the skill among the fairy skills: a fairy gets more points for the same song.
- No message or sound comes from the skill: EA checks for hidden in each of them. Wishes were not followed up: EA has wish checks that can
  include hidden skills (`DreamsAndPromisesDelegateFunctions.cs`, `HaveASkillLevelStartFunctionHidden` at line 6673, and line 7054), so a wish
  could react to the skill.
- Saves: the skill is EA's own and stays without the mod.

## Repros

`karaokeskill-force` (control: a Sim with the singer career gains with the switch off too), `duetskill-force`,
`singfast-force` (the rate right after the start of the gains, alone and as a duet; control: the rate is 0 after their end), `singcheat-check` (cheat steps to level 3, join the career, leave it). Queues `force-karaokeskill-1223`, `force-duetskill-1223`, `force-singfast-1223`,
`singcheat-check-1223`. The first two run with `singfast` off, at 10 an hour.

Game run of 2026-12-24: `karaokeskill-force` found no room for the machine beside the test Sim, and the queue refused the order "Sing with" in `duetskill-force`. EA offers that order only
when another Sim is on the machine's lot; the test took its two Sims from anywhere (the likely reason). Both tests now sing no song and walk nobody (SIMULATED): EA's own start of the song
at a machine placed in the open, then EA's own start and end of the order's gains; the duet part runs in each singer's own task, because the fix asks who is singing there. They read the
gain rate, not points. The arm with a cancelled duet is gone: EA ends the gains of a cancelled song with the same call. `karaokeskill-force` and `duetskill-force`
passed that way in the next run.

`singfast-force` first let the Sims really sing and never came to a gain; then it put the solo step into the queue under the order "Sing", and that order's own test refuses anything but a
duet (job r39-big01). It now runs in one call without the queue (SIMULATED): EA's start of the song, EA's start and end of the order's gains, and the step of our hook at its place, told who
sings. Job r41-big01: alone, switch off, both singers gained 10 an hour (`verdict: BROKEN`); then EA's hiring for the singer career, only a control of the test, threw on a picked
NPC before the duet part. The test gives nobody a career any more: the speed step does not ask for one. That the hook finds the singer by the running task is not part of this test (`duetskill-force` passed with it). Its arms with a cancel and with the switch going off during the song are gone: read in EA's code, `EndSkillUpdate` takes off what the kept multiplier says.
