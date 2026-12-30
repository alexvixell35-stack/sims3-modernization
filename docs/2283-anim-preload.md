# 2283: No clips for actions nobody asked for yet (`[AnimPreload] SkipEntry`)

Status: tested in game on 2026-12-30, default on. ts3native `animpreload.cpp`, `ts3native.ini` `[AnimPreload] SkipEntry`.

## What the player sees

The whole town stands still for 30 to 55 ms each time a bartender goes back to idling behind the bar, and shorter with other actions.

## Cause [verified, disassembly and script samples]

Every action of a Sim asks for a driver of its animation graph (`StateMachineClient.Acquire`, `SACS_AcquireDriver`). While the driver is
made (`0x007672E0`), EA calls `0x00803220` at `0x00767351`. For every entry state of the graph and each of its next states that function
looks up the path and asks the resource loader for all clips on it. The graph of a bartender holds the moves of every drink.

Each request takes the lock of the loader (`0x00729E10`). The loader's own threads take the same lock for every clip that arrives, so the
script thread waits, and with it all Sims.

The clips are not needed. The action asks for its first state right after that. This request (`0x00803212` to `0x00802640`) loads the clips
on its own path and waits for them without stopping the other Sims.

## Fix

The call at `0x00767351` is left out. The other two callers of `0x00803220` keep it: Create a Sim (`0x005E0EF1`) waits for these clips, and
`0x0094E70D` hands out drivers that exist already. `SkipEntry=0` is EA's way, -1 does not install the patch.

## Measured

Icopolis at ultra speed, 26 minutes, both ways taken in turns of one minute in the same run (2026-12-30, simler90's core and the
usual script mods installed):

| | EA's way | `SkipEntry=1` |
|---|---|---|
| drivers made | 25,274 | 26,745 |
| time in the left-out call | 1,460 ms | 0 ms |
| longest single wait | 31.8 ms | - |
| waits of 10 ms or more | 13 | 0 |
| later requests for the own path, per call | 22.9 us | 23.5 us |

The last row shows that the work is not moved to a later place: the requests that follow take as long as before. All actions of the run
played as usual; the run had no crash and no error that names an animation.

The gain is a few short stops less, not more frames per second (60 in both halves, that is the limit set for the run).

The selftest `animpreload` builds the call site in a buffer, and checks that it is patched, switched off and put back, and that foreign
bytes are left alone. The addresses of the EA app and the retail build are not known: there the patch is skipped.

Saves are not touched.
