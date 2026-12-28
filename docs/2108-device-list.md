# 2108: two threads at the graphics device's listener list, results in the game

`[EaCrashFixes] DeviceListLock` (default 1, `devlist.cpp`) comes unchanged from the clouding preview, where it was built on 2026-12-13 and marked "not run in the game" (docs/51 §847). This page has the results, and shows that it is also the cause that docs/678 was looking for.

## The fault

[verified, capstone, Steam 1.67] The graphics device keeps a doubly linked list of listeners at `+0xE4`. Add is `0x610500`, remove is `0x610550`; neither takes a lock. Every `SimBuilder` is a listener: the script thread links it (call at `0x5E44A9`), the main thread takes it out.

Two threads, A and B, add a node at the same time:

1. Both read the same tail T.
2. A writes the tail, then B writes the tail. The list's tail is B.
3. B writes `T.next`, then A writes `T.next`. The forward chain goes from T to A. B is not in it.
4. `Remove(B)` looks along the forward chain, does not find B and does nothing. B is freed. The list's tail still points at it.
5. The next `Add(C)` writes C's address at `B+4`. That memory may belong to something else by now. C is not in the forward chain either.

The list heals when the last node that the forward chain still has is removed. Until then every new listener writes one pointer into the memory of the one before it.

## How often

Counted by the fix's own log line in 250 test runs of builds with it (2026-12-19 to 12-28, several towns):

| | Count |
|---|---|
| Nodes added | 350,366, of these 95,647 on the script thread |
| Nodes removed | 327,799, none on the script thread |
| Two threads at the list at the same moment | 39, in 34 of the 250 runs |
| Damaged list found | 0 |

So about one run in seven has such a moment. Not every one of them breaks the list: it depends on which steps overlap.

This confirms I-1213-2 of docs/51 §847.

## The crash log that names it

docs/678 has the crash of a live visual effect (`cVisualEffect`, 0x280 bytes) whose word at `+4` is a heap address. At that address the second word points back at `effect+4`. docs/678 §7 asked for the first word of that neighbour, which names its class.

A run on 2026-12-28 (Isla Paradiso, a build of main without this fix, `[SwarmGuard]` with its log lines on) shows it:

```
swarm guard: update found effect 576A6840 ...: +0 01042570 +4 676E1514 (want 01042528) +8 01042520
swarm guard:   at 676E1514-4: 00FE46A0 | 14C44C34 576A6844 00000000 00000000 0000001F 0000001F 0000CF00
```

- `0x00FE46A0` is the vtable of `SimBuilder`. `0x1F`, `0x1F` and `0xCF00` at `+0x14`, `+0x18` and `+0x1C` fit its own code (`0x5E25E0` writes them).
- Its `+4` and `+8` are the listener links: next `0x14C44C34`, previous `effect+4`.

A `SimBuilder` was linked behind a listener that had been freed at the address where the effect lives now: step 5 above. The game died in `0x91C2CE`, a call through the same word that the guard does not cover.

This is the case that I-1213-4 describes for another object: whatever takes the freed memory gets the pointer.

## Forced test

A test build (not in this repository) lets two threads add a node at the same moment to a device block of their own, through the game's functions:

| 200,000 rounds of two adds at once | Rounds that lost a node |
|---|---|
| The game's own code | 31,643 (another run: 77,131) |
| With `DeviceListLock` | 0 |

Bridgeport, 2026-12-28, build of main with this file. Then the same game ran on with two crowds of new Sims. The rate says nothing about normal play: the threads are held so that they start together.

## Not covered

- The list of Direct3D objects at `+0xD8` (add `0x610370`, remove `0x610390`) has the same code and no lock either. The same forced test loses a node there too (90,128 of 200,000 rounds). But a test build that logs the threads saw only one thread use that list, so nothing is changed there.
- The loops that tell the listeners about a lost device (`0x610590`, `0x610D69`) read the list without the lock.
- The crash itself was not forced: it needs the race, the free and a new object at the same address.
