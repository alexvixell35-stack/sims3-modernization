# 12251. Moodlets, part 4: fleas, the electric Singed and a bolt under a roof (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/Moodlets4.cs`, checks in `Moodlets4Checks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. All code claims are [verified, decompiled] unless marked otherwise; no player report
is known for any of them. No number is ours, and no tuning value changes.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `fleawash` | on | 115220 / 115221 / 115222 | fleas are washed off in the sonic shower and the Routine Machine too |
| `singedtwin` | on | 115223 / 115224 / 115225 | the Singed that comes from electricity ends where the one from fire ends |
| `magnetroof` | on | 115226 / 115227 / 115228 | no bolt from Lightning Magnet indoors |

115229-115249 are spare.

## fleawash

- Cause: the sonic shower (Into the Future) and the Routine Machine (Store) wash a Sim without removing his fleas. The shower, the outdoor shower, the dance shower, the bathtub, the all-in-one bathroom, the sponge bath at the sink and the sauna all remove them.
- When: A Sim caught fleas from a pet and uses one of the two. He is clean and itches on, for up to 2160 minutes.
- Fix: after a full sonic shower (both kinds) and when the machine's shower has filled Hygiene, `GotFleasHuman` is removed. A wash that was stopped leaves the fleas, as in EA's shower. A sonic shower that is cancelled during its closing animation also leaves them.

## singedtwin

- Cause: EA has two Singed moodlets, from fire and from electricity, with the same outfit and the same -40, both without a time limit. Showers, pools, school and the car remove both. The makeover of the magic mirror, the shirt of the university kit and the change to a werewolf remove only the one from fire.
- When: A Sim shocked by a repair takes a makeover, stands there in new clothes, and is still Singed until he washes. A werewolf keeps it too, and goes back to the singed clothes after the change.
- Fix: in these places (the werewolf change also during a practice fight) the second one is removed as well. A werewolf changes back to his earlier outfit first, as EA does for fire, but only when he wears the singed outfit at that moment. In any other outfit nothing is changed.

## magnetroof

- Cause: Lightning Magnet asks whether the Sim is outside only when it queues the bolt. The bolt runs after the current action, which can end indoors. A Sim in a rabbit hole also counts as outside.
- When: A Sim with Lightning Magnet (Seasons) goes inside, and the bolt hits him in the living room. Or bolts collect while he is at work and strike when he comes out.
- Fix: EA's queue asks the bolt's own test twice: when it is added and right before it runs. That test now says no while the Sim is in a room or in a rabbit hole. The bolt is dropped without a sign, and the moodlet's next try comes after EA's 30 minutes as before.

Hook points: `SonicShower.GrantCleansingBuffs`, `RoutineMachine.TeleportBase.SatisfyHygieneDelegate`; `MagicalMakeover.ChangeOutfitCB`,
`GetUniversitySwag.GenerateMakeoverUniform` (EA removes Singed a moment later inside `Run`; none of the hooks sits on a method that
waits), `ApplyWerewolfFormEffects` of `TransformationBase` and `PracticeFight`; `Lightning.Definition.Test`.

## Evidence

- **Plumbots and pets are not affected by `fleawash`.** EA's code gives `GotFleasHuman` only to humans who are no robots, so a Plumbot or SimBot has nothing to remove. The fleas of a pet are another moodlet (`GotFleasPet`), which the hook does not touch.
- **The rabbit hole question.** EA puts a Sim who goes in at the building's own position (only the Eiffel Tower has another place). A building that stands on open ground is therefore room 0, the number EA takes for outside. This follows from the code; the number itself comes from the engine and was not read in a running game. The repro prints it.
- **More than one bolt can wait.** EA's queue does not look for a second one of the same kind here, and the try comes every 30 minutes with a chance of 10 %. A long shift can collect several. The fix stops this for rabbit holes and rooms. For a long action outside it stays as it is.
- **Whose code runs.** simler90's core changes none of the hooked methods (docs/data/mod-method-diff.csv), so its players have all three faults too.

## Overlap

- #1476 (`lightningrearm`) starts the alarm of Lightning Magnet again after a reset. `magnetroof` changes only whether the bolt may be queued and run. No shared method.
- #1671 (`mirrormakeover`) corrects what a makeover pays. #1640 and #1180 hook the werewolf change in other methods (`Run`, the wait for the outfit). No shared method.
- #1625 (`robotrepairshock`) keeps robots from getting the electric Singed. `singedtwin` ends it for those who have it.
- #1929 and #1930 are about other moodlets. No shared method.

## Looked at and left alone

- **Who reacts to a singed Sim** (only service Sims do): not built here, EA's intent is unclear; #1116 has it as `singedreact`.
- **The ice spell** removes only the Singed from fire. Left alone: it puts a fire out, and a shock is none.
- **The change to a robot** (the Bot Fan trait) has the same line for fire only. Left alone: EA refuses that change to a Sim with either moodlet, so the line is hardly ever reached.
- **Torched and the dystopia's repair** remove only the one from fire for a purpose of their own. Left alone.
- **Garlic Breath** stays after a sonic shower and a bath, and goes in the other showers. For the bath that may be meant. Left alone.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1223`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

- `fleawash-force`: A townsperson with fleas goes through EA's own steps: a sonic shower that was stopped, a full one, and the last step of the machine's shower. Control: a stopped shower and a pet's own fleas stay as they are.
- `singedtwin-force`: A townsperson gets the electric Singed. EA's own steps of the mirror, the kit and the werewolf change run. Controls: the one from fire goes in both arms, and a Sim in sleepwear stays in sleepwear.
- `magnetroof-force`: The bolt's own test is asked for a Sim in a room, one in a rabbit hole and one outside. Control: outside it may strike in both arms.

What the repros do not cover:

- `fleawash`: the steps are called directly. No Sim walks into a shower. Without a Routine Machine in the world its step ends right after the part that is tested. No Plumbot is used, and "none here" is printed when there is no pet.
- `singedtwin`: the steps are called directly, without animations. The werewolf step runs on a Sim who is no werewolf and ends after the part that is tested. The practice fight is not run; it uses the same function. Without University Life the kit reports "none here".
- `magnetroof`: only the test is asked. No bolt is queued and none strikes. "none here" is printed when nobody is in a rabbit hole; that part is then not shown.
