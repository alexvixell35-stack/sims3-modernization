# 12654. The game's pose cache also for objects (`[ObjectPoseCache]`, 2026-12-31)

Status: **compared and run in game (2026-12-31), default on.** Native only (`ts3native.asi`). Effect on the frame rate: not measured.

## What costs time [verified disassembly, Steam 1.67]

For every animated model on screen `0x9420E0` works out the pose of the skeleton on every drawn frame: it runs the whole animation tree
for one or two simulation ticks and blends the two. Ticks come about 30 times a second, frames more often, so the same tree gives the same
pose several times in a row.

The game has a cache for this: two slots with a pose and its tick in the rig instance (`+0x10`, `+0x18`; read `0x573DA0`, store
`0x573E20`). It is used only for a record with flag 2, and `0x93F920` sets that flag (at `0x93FA74`) only when the owner is a Sim. Doors,
cars, appliances and every other animated object are worked out again on each frame.

## What changes

`native/ts3native/objpose.cpp`: the decision at `0x93FA59` also gives flag 2 to objects, when nothing in their pose depends on the clock or
keeps a state between two calls:

- the record state has none of bit 31 (the game's own rule for Sims), `0x1000` (a node that reads the clock) and `0x400` (IK nodes of Sims);
- no track says that it can't be cached (the game's own test `0x582870`);
- the skeleton has no chest bone (that bone gets the breathing, which reads the clock);
- the tree has no steering node (`0x73BB514`, evaluated by `0x55E4E0`): the wheel, the rudder and the lean of a vehicle turn by the time
  since the last evaluation, so they need every frame. Its only builder adds it at `0x56EED8`, just before the decision.

For Sims nothing changes. For objects the slots are also emptied when the same instance gets another skeleton, and each of the two records
of a frame needs the flag itself.

| Key | Values |
|---|---|
| `Enabled` | 1 on (default), 0 the game's behaviour, 2 every pose is worked out again and compared, Sims as control group |
| `MaxObjects` | how many objects may hold poses at the same time (256; at most 2048). Two poses of 14 KB each, freed with the object |

When any of the checked bytes or call targets differ, nothing is installed. Apex Radiance 5.0.0-beta.4 has no patch at these addresses (read in its source).

## Tests

- `objpose-test.h` (`TestObjectPoseCache`): the decision, the table of instances and the comparison.
- In game, below.

## Result (2026-12-31, Isla Paradiso, one run each, build with other modules)

| Run | What | From the cache | Worked out | Different |
|---|---|---|---|---|
| ar-ef7, 12 minutes, without Apex | `Enabled=2`, compared | 933,285 | 136,720 | 0 |
| ar-ef11, 17 minutes, with Apex 5.0.0-beta.4 | `Enabled=1` | 1,202,845 | 331,394 | not compared |
| ar-op1, 12 minutes, with Apex 5.0.0-beta.4, **final form** | `Enabled=2`, compared | 1,099,692 | 372,586 | 0 |

The first two runs were made before the steering rule was added, with `MaxObjects=512`. ar-op1 is this version: the steering rule refused
8,890 of 720,021 object records, and at most 203 of 256 objects held poses.

- In 3,815 of the 933,285 poses (ar-op1: 10,189 of 1,099,692) only the unused fourth number of a position or scale differed.
- The other refusal rules never applied in any run and are covered by the selftest only.
- The control group shows that the comparison finds differences: 3,655 of 23,777 Sim poses, which breathe with the clock, were different
  (ar-op1: 8,658 of 106,612).
- Working out the 933,285 poses again took 24.5 G cycles, about 1 % of one processor core over the run. That is what `Enabled=1` saves.
- In the first two runs at most 193 objects held poses at the same time (about 5 MB), below the default limit of 256 (7 MB).

Not measured: the frame rate, other towns.
