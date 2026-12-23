# 2058. A save that takes a minute

Status: `[LotPictures]` (`lotpics.cpp`), `[SaveImposter]` (`saveimposter.cpp`) and `[FootprintIndex]` (`footprint.cpp`, docs/25), all on by
default, each with a runtime switch. The job scan of the lock hook (`AsyncBusy`) has no switch: the answer is the same.

## 1. What is wrong

A save on Icopolis (about 119 active Sims, home lot with 6 levels and 29 rooms) took 77 s from the click to the end. The player saw "Saving..." all
the time. 59 s of it were spent before the first byte was written. [measured]

## 2. Causes and fixes

| Part | Cause | Fix |
|---|---|---|
| Lot picture, 59 s | The save takes a picture of the home lot. The picture service first asks for the finest room light (`0xD5A809` -> `0xAE06E0`). Unless the camera is on that lot, this throws away the light it has, and every room starts again. The service then waits until each room has its last of three stages (`0xD5BE2F` -> `0xAE06B0`) | The lot keeps the light it has. The picture waits only until every room has some light (`0xADBBA0`, the game's own test for a lot that streams in) |
| Distant models, 1.1 s | `Lot_Save 0xACB8A0` hands the imposter of each lot to the render thread and waits (`0xACB9A9` -> `0xADAF60`). The render thread takes such a job about once a frame: 122 lots, 122 waits | A lot that did not change (`0xAD9730`) only needs two copies between packages. The thread that saves makes them, with the game's copy functions |
| Footprints, 1.0 s | Each floor of each lot walks the footprint map of the whole world (docs/25) | `[FootprintIndex]`: one walk per lot. It was built for docs/25 and is now on |
| Our own lock hook | The sim thread asked all job slots at every game lock it took: 2.3 s of one save with 64 slots, about half with the 32 of this branch [inferred] | "No job" holds until the next job is queued. Another lock than the route lock then goes straight to the game |

Not changed: a lot that changed, a model that is in no package and a copy that fails still go to the render thread.

## 3. The picture

The picture of the home lot shows dark windows in place of lit ones. The rest of it is the same. [measured, both pictures taken from the save files]

## 4. Measured

Icopolis, one machine. [measured]

| | Save 1 | Save 2 |
|---|---|---|
| The game, click to end | 77 s | 52 s |
| of that, waiting for the picture of the home lot | 59 s | 37 s |
| With `[LotPictures]`, click to end | 18 s | 24 s |
| of that, waiting for the picture of the home lot | 0 s | 0 s |

Two loads of the same save, one with the switch off and one with it on. Then the write alone, nine saves in one load with the switch flipped between them:

| `[SaveImposter]` | Distant models of 122 lots | Whole write, mean of four saves |
|---|---|---|
| Off | 1.0 to 1.3 s | 9.4 s |
| On | 0.03 s | 8.7 s |

- `[FootprintIndex] Verify=1` compared 434 floors in each of five saves with the game's own walk. No difference.
- The self-test runs `[SaveImposter]` with fake packages: changed lot, model that stays in its package, missing model, failed copy.

## 5. Not covered

- The picture of the household: 3.6 s at every save. The script builds the model of each Sim, one after another.
- The rest of the write: script objects (about half of it), the copy of the world's packages, compression.
- Lots without a picture: the first save of a world still makes one for each of them.
