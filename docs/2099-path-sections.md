# 2099: a path cut in the wrong place

`[PathSections]` (default 1). File `native/ts3native/pathsections.cpp`. EA-173 of issue #2099.

## The fault

[verified, capstone] A path (`RoutingPath`, vtable `0x010214D8`) is a list of nodes of 0x30 bytes. The number at `+0x28` of a node is its section. `0x0081EEB0` (slot `+0x44`) runs over the nodes, adds up the length and closes gaps in the section numbers, so that they count 0, 1, 2. The portals of the path (list at `+0x170`: doors, stairs) carry a section number too (`+0x58`) and get the new one.

It compares the section of a node with the **new** number of the node before. As long as the numbers have no gap, old and new are the same. After a gap they are not:

| old | EA | right |
|---|---|---|
| 0 0 2 2 2 | 0 0 1 **2 2** | 0 0 1 1 1 |
| 2 2 2 3 3 4 5 | 0 **1 2 3 3 4 5** | 0 0 0 1 1 2 3 |
| 0 3 3 3 7 7 7 | 0 1 **2 3 4 5 6** | 0 1 1 1 2 2 2 |

A portal of section 2 in the first row gets number 1 and stays with one single node, while the rest of its section is now number 2.

(The table is the result of EA's own function, run in an emulator on made-up paths, before and after the patch.)

## Does it happen?

Yes. A counter around the function in ten minutes of normal play (Bridgeport, fast speed): it ran for 122 paths (not every path goes through it), 7 had a gap in the numbers and at least 3 of them were cut (the counter looked at the first 24 nodes of a path). None of the 7 had a portal.

The paths with a gap came from the planner itself (`Route_PlanCommon`, call at `0x00761D0C`), not from a script that edits a route.

Not known: what the player sees. The game script goes by these numbers when it cuts a route or inserts a stop: a toddler that stumbles, the spot where two Sims greet, a game of tag, learning to drive. With a section too many it cuts at another place than it asked for. No Sim was seen doing something odd at such a place.

## Fix

18 bytes at `0x0081EF5D`, the end of the loop. EA stores the new number in the node and keeps the new number for the next comparison (`mov [eax+28h],esi` ... `mov edx,esi`). Now it swaps: the new number goes into the node, the old one is kept (`mov edx,esi; xchg [eax+28h],edx`). The bytes between move up by two. Nothing else changes: a path without a gap gets the same numbers as before.

The patch is written only when the 18 bytes are EA's. Nothing is stored in the save.

## Test

In the game (Bridgeport, 12-27 and 12-28), with every call of the function written to the log:

| run | old sections of the planned path | came out as |
|---|---|---|
| fix off | 0 (14 nodes), 2 (10 nodes and more) | 0, 1 (one node), **2** (the rest): cut |
| fix off | 2 (3 nodes), 3 (19 nodes), 4, 5 | 0, 1, 2 (one node each), 3, 4, 5: cut |
| fix on | 0 (11 nodes), 1 (6 nodes), 3 (7 nodes and more) | 0, 1, 2: whole |

EA's function in the emulator, on the same three paths: the two of the run without the fix come out as in the game, and the third one would have been cut too (0, 1, 2 for one node, 3 for the rest).

Selftest `TestPathSections`: a loop that does what EA's does, with EA's 18 bytes in it, shows the fault, gets the patch and is then right for the rows above, for a path that starts with a gap, for one node and for none.
