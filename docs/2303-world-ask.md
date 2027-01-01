# 2303. "Is this world installed?" reads every world file again for each world

Status: `[WorldAsk]` (`worldask.cpp`), on by default. Steam 1.67 only. Tested in game (section 3).

## 1. What is slow

`GameUtils.IsWorldInstalled` ends in `0xAAFDA0`. The game keeps two lists for the session: worlds it has found and worlds it has missed. For a
world in neither list it goes through every folder with `.world` files, opens each file, reads which world it is (`0x5A2110`), compares it
with the one asked for and forgets it. [disassembly] On the test PC that is 61 ms for each new world. [measured]

A game with mods asks for many worlds at the first load: NRaas Traveler and others ask for each world they know, EA asks for the home world of
each Sim of another town. In one load (Bridgeport) these questions took about 2.4 s together. [sampled]

## 2. The fix

The two calls `0xAAFEF2` (which world is this file?) and `0xEC1010` (is it installed?) go through two small functions. The first keeps each
world that is read on the way. A miss has read all files, so from then on the kept worlds are the whole answer and no file is opened again.

A world that is added while the game runs is not seen until the next start. The game itself already does not ask again for a world that it
has missed.

Both calls are checked first. When another mod has changed one of them, nothing is written.

## 3. Test

`selftest` (`worldask-test.h`): five files through stand-ins for the game's functions: same answers as the game's way, and no walk after the
first miss.

In game (Steam 1.67), every value of EA's world list and one made-up number, asked at the main menu, once with the switch off and once on:
30 of 30 answers are the same. `world files: all read, 21 worlds`.

In a test build with other fixes, the 29 questions of one fix at the end of a world load took 1,781 ms before and 94 ms after.

## 4. Not covered

- The EA app and disc builds (addresses 0: off there).
