# 6600. Vampire skill gain modifiers (vampsleepyskill, vampnightskill, vampnightlate, 2026-12-22)

Status: the three repairs passed in game (21 and 22 Dec 2026, 1 Jan 2027); the clash with `darkisnight` is NOT RUN. Source `mods/ts3fixes/src/VampSkill.cs`, checks in `VampSkillChecks.cs`. Each fix has its
own switch. A swap is installed, with an original stub, only when its switch is on at load. No tuning value changes and no player
order is touched. They apply to all Sims (docs/1024).

| Switch | Tuning | Default | Counters (would / fixed / errors) |
|---|---|---|---|
| `vampsleepyskill` | `kVampSleepySkill` | on | 55000 / 55001 / 55002 |
| `vampnightskill` | `kVampNightSkill` | on | 55003 / 55004 / 55005 |
| `vampnightlate` | `kVampNightLate` | on | 55006 / 55007 / 55008 |

55009-55019 are spare. All code claims below are [verified, decompiled].

`SkillManager.mSkillModifiers` holds one sum per skill. It is saved and exported, and nothing records who added what. The gain factor
is 1 plus that sum (and other bonuses), never below 0, so a leftover of -1 or lower stops all gain in the skill. Three places change
it for a vampire and do not take back exactly what they gave.

## vampsleepyskill

`BuffSleepy` ("Slow" for a vampire) adds -3 to five skill categories when the Sim is a vampire **and** young adult or older. The
removal takes -3 back from any vampire.

| Case | EA leaves |
|---|---|
| The vampire is cured while Slow | -3: no gain in those skills for good |
| A Sleepy Sim is turned | +3 |
| A vampire child or teen sleeps it off | +3 every time, without limit |

Fix: the moodlet takes back its share only if it added one. EA writes the Slow name on the instance (`mBuffName`) in exactly the branch
that adds the share, and that field is saved, so it also holds for a moodlet that is already in a save.

## vampnightskill

`SunsetCallback` adds +1 in five categories and sets `mAppliedNightBenefits`; `SunriseCallback` takes it back if the flag is set. Three
paths break the pair:

- **Export.** `SkillManager.ExportContent` does not read the flag. It takes the share off if the Sim has Vampiric Vigor, or for an
  uninstantiated vampire if it is night. It changes the living Sim and does not put the share back. After a library save at night the
  vampire is at -1 from sunrise: no skill gain by day. Each further save at night takes 1 more. A sleeping vampire has no Vigor
  moodlet, and a trip removes all moodlets first, so there the +1 is written to the copy.
- **A Sim made again in the same night** gets `SunsetCallback` a second time, and one sunrise.
- **Return from a trip.** `MergeTravelData` replaces the home table while the home flag can still be set from the departure.

Fix: the share in the table always equals the flag.

- An export writes from a copy of the table without the night share, and without the Slow share of a moodlet that is not exported.
  The living Sim's table is not touched.
- `SetupInstantiatedSim` takes a share that is still applied back before EA gives it again.
- After `MergeTravelData` a set flag gets its share if it is still night, or else is cleared.

## vampnightlate

`SunsetCallback` gives no night benefits while Too Much Sun is on. The moodlet lasts 48 hours, so it often ends at night, and nothing
looks again until the next sunset. Fix: one sim minute after it ends at night, EA's own `SunsetCallback` runs for a living adult
vampire without night benefits. The minute keeps the moodlet list unchanged while EA is removing from it.

**Clash with `darkisnight` (PR #2419).** All three places that ask for the night here (export, return from a trip, end of Too Much Sun) use the world's fixed sunset and sunrise, the
hours of the two alarms, and not `SimClock.IsNightTime`. With `darkisnight` (docs/12702) that one also says yes in the dark hours of a winter
day, and the share would be given twice. The plain repairs were run in game with these hours on 1 Jan 2027 (solo-1655w); the dark winter
morning with both fixes in one build was not.

## Existing saves

Not repaired. A leftover -3, -1 or +1 cannot be told from a real bonus with certainty: traits, moodlets, skill challenges and
rewards add to the same sum. The fixes stop new ones.

## Siblings checked

| Place | Result |
|---|---|
| `OnRemoval` in every `Buff*.cs` that tests the Sim's state next to a modifier change | `BuffSoaked`, `BuffOnFire` are clean; `BuffEnsorcelled` is known from the earlier occult hunt. |
| `BuffEmbracingTheFuture` | Adds +0.5 to the Future skill only if the modifier is at most 1, but always takes it back. It needs a Future bonus above 1 first, and no EA path to that was found. Not built. |
| Other moodlets with a skill share and a library save | The copy keeps the share of the running moodlet, because the moodlet is not exported. Not vampire code; a follow-up. |

## Works with

- `spoccultremove`, `vampcuretrait` and `curebite` change who is cured, not these modifiers.
- simler90's core mod replaces `BuffSleepy.OnRemoval` (no removal for vampire children and teens) and `OccultVampire.SunsetCallback` (no
  second bonus while the flag is set). Both hooks wrap whichever body is installed; the cure, export and trip cases are not covered there.
- `dyingbite` (docs/6100) and `moodferalgate` (docs/5201) share no method with this file.

## Proof status

Forced repros `<switch>-force`, each with queue `force-<switch>-1222` and agent step `<switch>_force`, all on an NPC that is made a
vampire for the test. The reading is EA's Painting gain modifier against its value at setup.

| Repro | What it does | Off | On |
|---|---|---|---|
| `vampsleepyskill-force` | Sleepy on, cure, Sleepy off | -3 | 0 |
| `vampnightskill-force` | sunset step, skill export into memory, sunrise step | -1 | 0 |
| `vampnightskill-dark-force` | dark winter morning after the fixed sunrise, the vampire without its body: two exports, without and with the night share | the left share is written | nothing is written |
| `vampnightlate-force` | at 23:00, Too Much Sun ends | no night benefits | night benefits |

`undo` cures the NPC and puts its modifier table back.

`vampnightskill-dark-force` (2 Jan 2027, no queue of its own, needs Seasons) is the combined case. Its line says whether `darkisnight` is in the
build and on. Only with both in the build is the clash tested: `IsNightTime True, fixed hours False` and `by day 0`. An export that went by
`IsNightTime` would write `by day 1` there. With this fix alone the line says `IsNightTime False` and the same export is tested without the
clash. The body is taken away for the export only, by clearing `SimDescription.mSim` inside the step. Not yet run in game.
