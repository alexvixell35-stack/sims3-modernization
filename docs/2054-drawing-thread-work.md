# 2054. Work of the drawing thread, spread over frames

Status: seven modules of `ts3native`, all on by default, each with a runtime switch for `--ab`. Every one was measured in game.

## 1. What is wrong

The thread that draws also builds textures, Sim bodies and light. EA gives that work limits per frame, but several do not hold, and some
work is done again although nothing changed. In a big town with a moving camera, 100 to 140 frames a minute took 28 ms or more.

## 2. Causes and fixes

| Module | Cause | Fix |
|---|---|---|
| `simcompq.cpp` `[SimCompQueue]` | The time limits of four services grow with the game speed: 25 to 50 ms a frame each at ultra | One cap (`MaxMs`) at every speed |
| `texlate.cpp` `[SimCompQueue]` `PackLate`, `LockLate`, `TileSize` | A finished texture is packed on the drawing thread, 6 ms on average and up to 83 ms. Each tile is locked right after its GPU copy, so the thread waits for the GPU | A worker packs. A tile is locked one frame later. Tiles are at least 512 wide |
| `casortmemo.cpp` `[CasSortMemo]` | The triangle order of see-through parts is worked out at every Sim build, 143 to 185 ms in one step | The order is remembered per mesh. A mesh not seen before is sorted by an exact copy of the game's sort that tests four vertices at once: about 1.4 ns a test instead of 29 |
| `rigbudget.cpp` `[RigBudget]` | All light rigs marked as changed are worked out in one frame, 37 ms on average when a lot streams in | `BudgetUs` a frame. The rest stays marked, and a rig about to be drawn is still done first |
| `terrainkeep.cpp` `[TerrainKeep]` | A ground chunk draws its light map again at every change of its detail level, 20 ms a chunk | The map is kept while the lamps that reach the chunk are the same |
| `probelight.cpp` `[ProbeLight]` | A light probe sets the sky to its own hour, which switches every lot lamp in town, twice a probe | The lamps keep their live level during the capture |
| `roomsolve.cpp` `[RoomSolve]` | Every lot has its own light budget, and the clock is read too rarely: single steps of up to 102 ms. The first lighting of the lot in focus gets 30 ms a frame | One limit a frame for all rooms (`CapUs`), `FirstUs` for the first lighting, and the clock is read every 4 texels |

The work and its result stay the same. It is only spread out, or left out when its inputs did not change. `[TerrainKeep] Check=N` draws
every Nth kept chunk all the same and compares both maps: 100 of 100 were equal.

## 3. Measured

Icopolis, about 119 active Sims, ultra speed, moving camera, switches flipped every 2 to 3 minutes in the same run.

| Switch | Off | On |
|---|---|---|
| `simcompq`: frames over 50 ms a minute | 69 | 28 |
| `rigbudget`: frames with 15 ms and more of light update | 100 % | 5 % |
| `texlate`: frames of 30 ms and more a minute | 104 | 49 |
| `terrainkeep`: ground maps, ms a minute | 252 | 160 |
| `roomsolve`: frames of 30 ms and more a minute | 63 | 35 |
| `roomsolve` first lighting: steps of 8 ms and more | 11 of 21 | 3 of 294 |
| `probelight`: time over 16.7 ms in long frames, ms a minute | 1,183 | 962 |

`casortmemo` ran in both arms (its events are rare: a few builds a minute), so it has no A/B number.

## 4. With Apex Radiance

Both sides split the tile readback (`0x5FDC8A`, `0x6082F8`: Apex's "Faster Sim building", our `LockLate`). Ours is installed first, and
Apex leaves a redirected call alone, so only one split runs. The triangle order asks our table before Apex's faster sort.
A mesh that is not in the table goes to our own sort, not to Apex's: Apex runs the game's sort too for its first 16 calls of a session, as
a check, and behind the table those are nearly all the calls (60 to 100 ms each, 8 to 16 in half an hour). `steerro-test` compares our sort
with the game's own code on 60 meshes, `SortCheck=N` the first N in play. All runs in §3 had
Apex Radiance 3.1.1 on.

## 5. Not covered

- What Apex Radiance draws itself, which is now most of a long frame.
- The game's own marks on ground chunks (world edits, dusk): they always draw.
