# 8305. Refuge Island and resort reviews (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/IslandRest.cs`, checks in `IslandRestChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `refugechain` | on | 70150 / 70151 / 70152 | asking about adventure at the resort desk goes on with the step that is missing |
| `resortnopool` | on | 70153 / 70154 / 70155 | guests of a resort without a pool say so in their reviews |

70156-70179 are spare.

## refugechain

- Cause: the desk always offers step 1 of the way to Refuge Island, and each of the five steps can be done only once.
- When: Drop or lose step 2, 3, 4 or 5: the desk still lets the Sim ask, as EA means it to, but then nothing is offered, and this Sim can never find the island.
- Fix: the desk offers the first step that is not done yet, with EA's own call. For a Sim who has done none it is step 1, as before.

## resortnopool

- Cause: the line "no pool" is asked for only inside the test "has pool objects and pool lanes", so it can never be true there.
- When: A resort without a pool never hears about it from its guests. Text only; the rating does not change.
- Fix: the line is added when the lot has no pool lane, next to the line about the garden that every rating adds.

## Overlap

- docs/data/mod-method-diff.csv lists neither `AskAboutAdventure.OnPostAnimate` nor `ResortManager.AddBulletPoint` for simler90's core mod, and no other branch swaps them.

## Looked at and left alone

- A houseboat that loses its home port without leaving it: `helmportkeep` (open) has it. A Sim who left a group trip and is still called into the boat: `gohereboatlist` has it.
- Changing the size of a houseboat: the old hull and its lot are replaced, so upgrades and furniture go with it. That is EA's trade; the household is moved off and in again correctly.
- Moving off a houseboat that has no port and finds no road spot would ask for a place next to no lot. No case found in which the search for a road spot fails.
- Seasickness: `seasickpaused` has it. Pool slide and diving board: `slideloungerwait` has the endless wait. Sprinklers: `staleflagclear`, `alarmteardown2`, `sprinklerbasement`. Bonfires: `bonfirespice`, `bonfirepartylot`.
- Tan moodlets: the renewal keeps the old moodlet and its start time, so "Bronzed" can be reached. Kiddie pools are not in the game's code.
- The five steps to Refuge Island themselves: triggers, targets and items fit together.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
