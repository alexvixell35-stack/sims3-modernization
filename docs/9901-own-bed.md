# 9901. Own bed, own side, last night's bed (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/OwnBed.cs`, checks in `OwnBedChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

How EA does it (shipped values):

- `EnterSleeping.Route` and `EnterRelaxing.Route` prefer `GetPartClosestToHit()`: the place the player clicked, or without a click the place of the Sim. `PlanToUnusedPart` gives the preferred side weight 1000 and the other 500. The fix sits in `PlanToUnusedPart`, which plans and never waits.
- `BedSleep.BedSleepScoringFunction` serves sleep, nap, relax and vibrate: own bed 1, a free side 0.9, all sides owned by others 0.2, with a bonus for couples and 0.7 for singles in a bed for two.
- `BedSleepTest` and the test of `BedNap` let a Sim choose a bed by himself only when a side is free or his own.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `ownbedside` | on | 86020 / 86021 / 86022 | in a double bed a Sim lies on his own side, not on the one he happens to stand next to |
| `otherownerbed` | on | 86023 / 86024 / 86025 | the free half of somebody else's bed is rated as somebody else's bed |
| `borrowbed` | on | 86026 / 86027 / 86028 | a Tired or Exhausted Sim without a usable bed may take an empty one of his own family |
| `lastnightbed` | on | 86029 / 86030 / 86031 | a Sim without a bed of his own goes back to the one he slept in last night |

86032-86039 are spare.

## ownbedside

- Cause: when a Sim goes to bed by himself EA takes the side next to him; who owns which side is known and never asked.
- When: Every couple, every night. The first one in takes the side by the door, whoever owns it, and the other walks round the bed. The sides change from night to night.
- Fix: the side the Sim owns becomes the preferred one when it is free. If he owns none in this bed, a free side without an owner goes before one that belongs to somebody. It is only the preferred side: when it cannot be reached (a bed against the wall) EA still takes the other. When the player clicked a side, that side stays. The same for relaxing and napping.

## otherownerbed

- Cause: EA has a low value for beds of other Sims (shipped 0.2), but uses it only when every side has an owner; with one free side the bed counts as free (0.9).
- When: Overnight guests, roommates, brothers and sisters. A single host owns one side of his double bed; a guest picks the free half when it is nearer than the guest bed, and the host then has to sleep elsewhere.
- Fix: when one side is free and the other belongs to somebody who is not the Sim, his partner or his love, EA's own value for beds of others is used. The bed is still possible when nothing else is free. A Sim who owns a side, or whose partner does, is rated as before. Tents stay as they are.

## borrowbed

- Cause: EA's test refuses every bed whose sides all have an owner, so EA's own value for such beds (0.2) is never used outside a wild party, and a Sim falls asleep on the floor beside an empty bed.
- When: A new member of the family, or fewer beds than Sims because one works at night. Also a single bed that belongs to his own partner.
- Fix: EA's test is asked once more as if the bed had no owner, when all of this is true: the bed is at the Sim's home, every side belongs to his household or his partner, it is empty, nobody is on the way to it, he is Tired or Exhausted, and he has no bed of his own that he can use. Everything else EA asks still counts. EA rates such a bed lowest, so any free bed goes first. A stranger's or a butler's bed is never taken, and autonomy leaves out locked rooms and rooms somebody uses in private before it asks. The owner may come home to a taken bed; that is why it takes a Tired Sim.

## lastnightbed

- Cause: a Sim who goes to bed by himself never gets to own the bed, so every evening he picks again by distance.
- When: Every household whose Sims were never told to sleep in a certain bed: they change beds, and rooms, from night to night.
- Fix: for a Sim without a bed of his own, last night's bed is rated with EA's value for a bed of one's own (1), and the other free beds with EA's value for beds of others (0.2), as long as last night's bed is still there, has a free side, has no owner by now and he can share it. If it cannot be reached, another one is taken. A Sim whose partner already lies in another bed goes there, as EA has it. The bed is remembered until the game is closed and is not saved, so the save file does not change; the first night after loading is EA's choice.

## Overlap

- docs/data/mod-method-diff.csv: simler90's core mod replaces `EnterSleeping.Route`, `EnterRelaxing.Route` and `BedSleepScoringFunction`; its two routes ask who owns a side. All four fixes work on top of it. `ownbedside` acts one level below, in `PlanToUnusedPart`: when that mod already picked the Sim's own side, there is nothing left to change. The two score fixes multiply whatever score the mod gives. A player with that mod sees the same as a player without it: own side, own bed, last night's bed.
- `spbedfit` (docs/4003 on its branch) and `petsleepnear` deal with other beds and other methods.
- docs/543 and docs/597 (shared beds) act after the side is chosen.

## Looked at and left alone

- Hot tub seats and looking for monsters under the bed ask for the nearest part too. Nobody owns a seat, and a parent who checks the bed should go to the near side.
- Bunk beds, single beds: both sides belong to the same Sim.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

## Install order of the score hook (2026-12-23)

`BedSleep.BedSleepScoringFunction` is a `[ScoringFunction]`. EA's `Autonomy.FindAllScoringFunctions` binds every such method to a delegate during the
start-up event [verified, decompiled], and EA's handler for that event runs before ours. The hook used to go in from `ApplyTuned`,
after that, and `Patch` refused it in every logged load ("already compiled", 3 of 3 on 12-22): that part of otherownerbed and lastnightbed did nothing.
It now goes in from `Apply` (static constructor, before the event), as main's wish delegate hooks do; those were accepted in
every logged load. `ApplyTuned` arms it when a switch is on. Not run in game since this change; the applied log must say `BedSleepScoringFunction: ok`.
