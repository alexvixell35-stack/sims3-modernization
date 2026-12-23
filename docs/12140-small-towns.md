# 12140. Small towns: profession rewards without a city hall, graduation without a school (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/SmallTowns.cs`, checks in `SmallTownsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

The school repro checks two Sims: one nobody plays, on the day after the birthday, who must get the diploma; and a played Sim marked "NoSchool" earlier, who must be planned for the graduation and then get EA's graduation action.

Not covered by the repros: the ceremony itself (the action is cancelled before it starts, so the diploma of the played Sim is not checked), and the new branch in `School.ShowGraduationMessageCallback` for a morning without a school (the test town has one, so EA's own body runs there). Both are read from the code only.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `nocityhallreward` | on | 109700 / 109701 / 109702 | profession rewards are given at once when the town has no city hall |
| `noschoolgraduate` | on | 109703 / 109704 / 109705 | a Sim who went to school graduates also when the town has no school on that day |

109706-109729 are spare.

## nocityhallreward

- Cause: the 49 rewards of the 14 professions are handed out only through a city hall. Without one the reward is dropped with no notice and no second try, because it is delivered only when the count is reached exactly.
- When: A Firefighter rescues the second Sim in a town without a city hall: no notice and no trophy. A ceremony is also lost when the city hall is removed between the milestone and the day off.
- Fix: when EA's own lookup finds no city hall, the last step of EA's pick-up and ceremony runs at once: the reward goes into the inventory and the profession's notice is shown. EA has a branch for "no city hall" in that step, but nothing reached it. This also applies on the day of a planned ceremony. With a city hall everything stays as it is.

## noschoolgraduate

- Cause: on the day after the birthday a town without a school marks the Sim as "NoSchool", and EA asks only once. It does not look whether the Sim went to school.
- When: A teen goes to school, the school lot is removed or replaced, and he becomes a young adult: no graduation, no diploma and no entry in the career panel, also after a new school is built.
- Fix: EA keeps the school a Sim aged out of until the diploma is made. A Sim who is marked "NoSchool" and still has that record is sent to EA's graduation: a played Sim with his real grade, at the city hall or in place when there is none, and any other Sim silently, as EA does it. The second test for a school on the morning of the graduation lets these Sims through too. A Sim without a record stays "NoSchool". On a trip it waits until the Sim is home. Sims marked earlier in a save are found at the next day change, as long as the record is still there.

## Overlap

- simler90's core mod replaces `AgingManager.DayPassedCallback`, but none of the four methods swapped here. The swaps sit below it and work with either body.
- No open branch of ours swaps these methods, going by the hook list of 12-22.
- `fix/gradstuck1222` (docs/12301, not merged) swaps `School.GraduateSim`, which `noschoolgraduate` calls for a played Sim. No method is swapped by both. Not tested together.

## Looked at and left alone

- Rewards lost earlier in a save: not given back, and no switch for it. The save keeps how often the milestone was counted, but not whether the reward was received. The city hall may have been there at the time, and the trophy may have been sold, so it is never certain that the Sim did not get it.
- Rewards that already wait in a city hall when that building is removed: still lost. Not looked into.
- The "Hero of the City" moodlet belongs to the ceremony. Without a ceremony it is not given.
- Boarding school: not hit. Those Sims get diploma, moodlets and school name from the boarding school itself, without a school in town. With a school in town EA leaves their graduation value at "None", without one at "NoSchool"; both count as not graduated, and only the check "has not graduated yet" of some wishes and challenges tells them apart.
- The grade of a Sim nobody plays is C for a community school. That is EA's rule for a silent graduation.
- An unplayed classmate who was marked "NoSchool" graduates silently and does not join a played Sim's ceremony.
- The school record is not in EA's export of a Sim. If a trip uses that export, a Sim who comes of age just before or during the trip has no record afterwards and stays "NoSchool". Not tested.
- Combined buildings with a city hall inside: they are found by the same lookup only through the city hall they contain. Not tested in a town with such a building.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
