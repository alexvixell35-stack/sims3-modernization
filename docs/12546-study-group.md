# 12546. "Create Study Group" offers Sims who are already in a group (2026-12-27)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/StudyGroupPick.cs`, check in `StudyGroupPickChecks.cs`.
Code claims are [verified, decompiled] (`Sim.CreateStudyGroup`, `Sim.CreateStudyGroupSocial`, `GroupingSituation`). Mutation run: skipped (small fix).

| Switch | Default | Counters | What it does |
|---|---|---|---|
| `studygrouppick` | on | would 120523, fixed 120524, errors 120525 | the window offers only Sims who can come, and at most as many as fit |

## Cause

- `Sim.CreateStudyGroup.GetPotentialGroupStudySims` lists the students on the lot whom the Sim knows. The social version of the same action, `CreateStudyGroupSocial`, has the same conditions and two more: the other Sim is in no grouping situation, and `CanBeSocializedWith`.
- `GroupingSituation.AddParticpant` looks only at its own list. A Sim who is out with friends or on a date is then in two groups, and `GetSituationOfType` answers with one of them only.
- The window takes `sNumberOfSimsForGroupStudy` guests (8 in the code). A group holds `kMaxNumberSims` (8) with its leader. Nothing on the way asks `MaxGroupSizedReached`, so nine are possible.

## Fix

- One hook, on the list: EA's method runs first, then Sims who fail one of those two tests are taken out. If nobody is left, EA's own "no Sims for a study group" message comes.
- The same hook sets the window's maximum to the smaller of EA's value and `kMaxNumberSims` less the leader, which is what EA's group invitations on the phone use. The value is not saved; with the switch off it goes back before the next window.
- The list has one caller, "Create Study Group", which opens the window straight after it, with no yield between. Dates, outings and other groups are made elsewhere and stay as they are.
- A leader who is in a group already never sees the window (EA's test and `Run` both refuse), so no member of his own group is taken off a list he could use.
- `fixed` counts lists from which a Sim was taken, not the lowered maximum.

## Not covered

- Sims who are in two groups already, for example in an old save.
- The other ways into a group (asking a Sim, phone, trick or treat).

## Test

Repro `studygrouppick-force`, queue `tools/harness/queues/force-studygrouppick-1227.json` (Baseline-BP-Spring). Four townspeople are put on the active lot's list of Sims for one call, as students the active Sim knows: two in a scratch group, one with socials disabled, one free. No window opens; everything is put back in the same command.

- off: 2 of 2 grouped, 1 of 1 without socials and the free one offered: `verdict: BROKEN`
- on: only the free one offered, and window plus leader fit the group: `verdict: FIXED`
